#include <VuforiaEngine/VuforiaEngine.h>
#include <android/log.h>
#include <jni.h>
#include <cstring>
#include <cstdint>
#include <dlfcn.h>
#include <map>
#include <mutex>
#include <string>
#include <vector>
#include <time.h>

static const char* TAG = "PicoVuforiaNative";
static VuEngine* g_engine = nullptr;
static JavaVM* g_vm = nullptr;
static std::vector<VuObserver*> g_observers;
static std::mutex g_resultMutex;
static std::string g_targetName;
static int g_poseStatus = 0;
static int g_statusInfo = 0;
static unsigned long long g_stateCount = 0;
// Diagnostics: last pose status per target and the capture->result latency window.
static std::map<std::string, int> g_lastPose;
static long long g_latencySumNs = 0;
static long long g_latencyMaxNs = 0;
static int g_latencyCount = 0;

// Latest observation per target, read by the managed PicoNativeTargetDriver to
// drive the scene's ImageTarget objects.
struct TargetState
{
    int poseStatus = VU_OBSERVATION_POSE_STATUS_NO_POSE;
    int statusInfo = 0;
    float pose[16] = {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
    long long frameTimestamp = 0;
    unsigned long long updates = 0;
};
static std::map<std::string, TargetState> g_targets;
static std::map<std::string, VuObserver*> g_observerByName;

static long long monotonicNs()
{
    timespec ts{};
    clock_gettime(CLOCK_MONOTONIC, &ts);
    return (long long)ts.tv_sec * 1000000000LL + ts.tv_nsec;
}

static bool isTracked(int poseStatus)
{
    return poseStatus == VU_OBSERVATION_POSE_STATUS_TRACKED ||
           poseStatus == VU_OBSERVATION_POSE_STATUS_EXTENDED_TRACKED;
}

// PXR_Loader owns OpenXR itself. PICO's Camera Image module, however, is also
// shipped in libPxrPlatform and expects the OpenXRFeature lifecycle callbacks
// that are normally made only by Unity's OpenXRLoader.  Keep PXR_Loader (it is
// required for PICO passthrough/controllers) and mirror its already-created
// handles into that module. mProgram is a shared_ptr<IProgram>, and its
// concrete object may be either OpenXrProgram or UnityOpenXRProgram. Both
// expose GetXRModel through IProgram's vtable slot at byte offset 312. PICO's
// own PICO_OnInstanceCreate/PICO_OnSessionCreate functions use that same slot,
// then store the handles in XRModel at byte offsets 488/496. Mirroring that
// implementation avoids assuming either concrete IProgram object layout.
extern "C" __attribute__((visibility("default"))) int picoPXRInjectCameraHandles(
    unsigned long long* instanceOut, unsigned long long* sessionOut)
{
    void* library = dlopen("libPxrPlatform.so", RTLD_NOW | RTLD_NOLOAD);
    if (!library) library = dlopen("libPxrPlatform.so", RTLD_NOW);
    if (!library) {
        __android_log_print(ANDROID_LOG_ERROR, TAG, "PXR handle bridge: dlopen failed: %s", dlerror());
        return -1;
    }

    void* sharedPtrSymbol = dlsym(library, "mProgram");
    if (!sharedPtrSymbol) {
        __android_log_print(ANDROID_LOG_ERROR, TAG, "PXR handle bridge: mProgram symbol missing");
        return -2;
    }
    void* programObject = *reinterpret_cast<void**>(sharedPtrSymbol);
    if (!programObject) return -3;

    void** vtable = *reinterpret_cast<void***>(programObject);
    if (!vtable || !vtable[39]) {
        __android_log_print(ANDROID_LOG_ERROR, TAG, "PXR handle bridge: invalid IProgram vtable");
        return -4;
    }
    using GetXRModel = void* (*)(void*);
    void* xrModel = reinterpret_cast<GetXRModel>(vtable[39])(programObject);
    if (!xrModel) {
        __android_log_print(ANDROID_LOG_ERROR, TAG, "PXR handle bridge: GetXRModel returned null");
        return -5;
    }
    const auto* modelBytes = reinterpret_cast<const uint8_t*>(xrModel);
    const uint64_t instance = *reinterpret_cast<const uint64_t*>(modelBytes + 488);
    const uint64_t session = *reinterpret_cast<const uint64_t*>(modelBytes + 496);
    if (instanceOut) *instanceOut = instance;
    if (sessionOut) *sessionOut = session;
    __android_log_print(ANDROID_LOG_INFO, TAG,
        "PXR handle bridge: program=%p xrModel=%p instance=%llu session=%llu",
        programObject, xrModel, (unsigned long long)instance, (unsigned long long)session);
    if (!instance || !session) return 0;

    using Lifecycle = void (*)(uint64_t);
    auto onInstance = reinterpret_cast<Lifecycle>(dlsym(library, "PICO_OnInstanceCreate"));
    auto onSession = reinterpret_cast<Lifecycle>(dlsym(library, "PICO_OnSessionCreate"));
    if (!onInstance || !onSession) return -6;
    onInstance(instance);
    onSession(session);
    __android_log_print(ANDROID_LOG_INFO, TAG, "PXR handle bridge: Camera Image lifecycle injected");
    return 1;
}

static void VU_API_CALL onState(const VuState* state, void*)
{
    ++g_stateCount;
    // Every state delivered to the handler carries the camera frame it was computed from.
    long long frameIndex = -1;
    long long frameTimestamp = 0;
    VuCameraFrame* frame = nullptr;
    if (vuStateHasCameraFrame(state) && vuStateGetCameraFrame(state, &frame) == VU_SUCCESS && frame)
    {
        int64_t value = 0;
        if (vuCameraFrameGetIndex(frame, &value) == VU_SUCCESS) frameIndex = value;
        if (vuCameraFrameGetTimestamp(frame, &value) == VU_SUCCESS) frameTimestamp = value;
    }
    const long long latencyNs = frameTimestamp > 0 ? monotonicNs() - frameTimestamp : -1;
    if (latencyNs >= 0)
    {
        g_latencySumNs += latencyNs;
        g_latencyCount++;
        if (latencyNs > g_latencyMaxNs) g_latencyMaxNs = latencyNs;
    }

    VuObservationList* list = nullptr;
    if (vuObservationListCreate(&list) != VU_SUCCESS || !list) return;
    if (vuStateGetImageTargetObservations(state, list) == VU_SUCCESS)
    {
        int32_t count = 0;
        vuObservationListGetSize(list, &count);
        if (g_stateCount <= 3 || g_stateCount % 60 == 0)
        {
            __android_log_print(ANDROID_LOG_INFO, TAG,
                "state=%llu imageObservations=%d frameIndex=%lld frameTs=%lld captureToResultMs avg=%.1f max=%.1f n=%d",
                g_stateCount, count, frameIndex, frameTimestamp,
                g_latencyCount ? g_latencySumNs / 1e6 / g_latencyCount : -1.0, g_latencyMaxNs / 1e6, g_latencyCount);
            g_latencySumNs = 0; g_latencyMaxNs = 0; g_latencyCount = 0;
        }
        for (int32_t i = 0; i < count; ++i)
        {
            VuObservation* observation = nullptr;
            VuImageTargetObservationTargetInfo target{};
            VuPoseInfo pose{};
            VuImageTargetObservationStatusInfo status{};
            if (vuObservationListGetElement(list, i, &observation) == VU_SUCCESS && observation &&
                vuImageTargetObservationGetTargetInfo(observation, &target) == VU_SUCCESS &&
                vuObservationGetPoseInfo(observation, &pose) == VU_SUCCESS &&
                vuImageTargetObservationGetStatusInfo(observation, &status) == VU_SUCCESS)
            {
                const std::string name = target.name ? target.name : "";
                const int poseStatus = (int)pose.poseStatus;
                std::lock_guard<std::mutex> lock(g_resultMutex);
                TargetState& stateEntry = g_targets[name];
                stateEntry.poseStatus = poseStatus;
                stateEntry.statusInfo = (int)status;
                std::memcpy(stateEntry.pose, pose.pose.data, sizeof(stateEntry.pose));
                stateEntry.frameTimestamp = frameTimestamp;
                stateEntry.updates++;
                auto previous = g_lastPose.find(name);
                const int lastPose = previous == g_lastPose.end() ? (int)VU_OBSERVATION_POSE_STATUS_NO_POSE : previous->second;
                if (lastPose != poseStatus)
                {
                    __android_log_print(ANDROID_LOG_INFO, TAG, "%s name=%s pose %d->%d status=%d state=%llu frameIndex=%lld frameTs=%lld latencyMs=%.1f",
                        isTracked(poseStatus) && !isTracked(lastPose) ? "ACQUIRED" : (!isTracked(poseStatus) && isTracked(lastPose) ? "LOST" : "POSE_CHANGE"),
                        name.c_str(), lastPose, poseStatus, (int)status, g_stateCount, frameIndex, frameTimestamp, latencyNs / 1e6);
                    g_lastPose[name] = poseStatus;
                }
                if (isTracked(poseStatus))
                {
                    // The managed poller reports the most recent tracked target only.
                    g_targetName = name;
                    g_poseStatus = poseStatus;
                    g_statusInfo = (int)status;
                    const float* m = pose.pose.data; // column-major, translation in 12..14
                    __android_log_print(ANDROID_LOG_INFO, TAG, "TARGET name=%s pose=%d status=%d frameIndex=%lld t=%.4f,%.4f,%.4f",
                        name.c_str(), poseStatus, (int)status, frameIndex, m[12], m[13], m[14]);
                }
                else if (name == g_targetName)
                {
                    g_poseStatus = poseStatus;
                    g_statusInfo = (int)status;
                }
            }
        }
    }
    vuObservationListDestroy(list);
}

extern "C" JNIEXPORT jint JNICALL JNI_OnLoad(JavaVM* vm, void*)
{
    g_vm = vm;
    return JNI_VERSION_1_6;
}

extern "C" __attribute__((visibility("default"))) int picoVuforiaNativeStart(
    const char* licenseKey, const char* driverName, const char* databasePath, jobject activity)
{
    if (g_engine || !licenseKey || !driverName || !databasePath || !g_vm || !activity) return -1;
    VuEngineConfigSet* set = nullptr;
    if (vuEngineConfigSetCreate(&set) != VU_SUCCESS) return -2;
    VuLicenseConfig lic = vuLicenseConfigDefault(); lic.key = licenseKey;
    VuDriverConfig drv = vuDriverConfigDefault(); drv.driverName = driverName;
    VuPlatformAndroidConfig platform = vuPlatformAndroidConfigDefault();
    platform.javaVM = g_vm; platform.activity = activity;
    if (vuEngineConfigSetAddLicenseConfig(set, &lic) != VU_SUCCESS ||
        vuEngineConfigSetAddDriverConfig(set, &drv) != VU_SUCCESS ||
        vuEngineConfigSetAddPlatformAndroidConfig(set, &platform) != VU_SUCCESS)
    { vuEngineConfigSetDestroy(set); return -3; }

    VuErrorCode error{};
    VuResult r = vuEngineCreate(&g_engine, set, &error);
    vuEngineConfigSetDestroy(set);
    __android_log_print(ANDROID_LOG_INFO, TAG, "engine create result=%d error=%d db=%s", (int)r, (int)error, databasePath);
    if (r != VU_SUCCESS || !g_engine) { g_engine = nullptr; return error ? -(1000 + (int)error) : -4; }

    VuDatabaseTargetInfoList* targets = nullptr;
    VuDatabaseTargetInfoError dbError{};
    int32_t targetCount = 0;
    if (vuDatabaseTargetInfoListCreate(&targets) != VU_SUCCESS ||
        vuEngineGetDatabaseTargetInfo(g_engine, databasePath, targets, &dbError) != VU_SUCCESS ||
        vuDatabaseTargetInfoListGetSize(targets, &targetCount) != VU_SUCCESS)
    {
        __android_log_print(ANDROID_LOG_ERROR, TAG, "database load FAILED error=%d path=%s", (int)dbError, databasePath);
        if (targets) vuDatabaseTargetInfoListDestroy(targets);
        vuEngineDestroy(g_engine); g_engine = nullptr; return -(2000 + (int)dbError);
    }
    __android_log_print(ANDROID_LOG_INFO, TAG, "database loaded targets=%d", targetCount);
    for (int32_t i = 0; i < targetCount; ++i)
    {
        VuDatabaseTargetInfo info{};
        if (vuDatabaseTargetInfoListGetElement(targets, i, &info) != VU_SUCCESS ||
            info.observerType != VU_OBSERVER_IMAGE_TARGET_TYPE || !info.name) continue;
        VuImageTargetConfig cfg = vuImageTargetConfigDefault();
        cfg.databasePath = databasePath; cfg.targetName = info.name; cfg.activate = VU_TRUE;
        VuObserver* observer = nullptr;
        VuImageTargetCreationError createError{};
        VuResult created = vuEngineCreateImageTargetObserver(g_engine, &observer, &cfg, &createError);
        __android_log_print(created == VU_SUCCESS ? ANDROID_LOG_INFO : ANDROID_LOG_ERROR, TAG,
            "observer name=%s result=%d error=%d", info.name, (int)created, (int)createError);
        if (created == VU_SUCCESS && observer)
        {
            g_observers.push_back(observer);
            g_observerByName[info.name] = observer;
        }
    }
    vuDatabaseTargetInfoListDestroy(targets);
    vuEngineSetMaximumSimultaneousTrackedImages(g_engine, 2);
    vuEngineRegisterStateHandler(g_engine, onState, nullptr);
    r = vuEngineStart(g_engine);
    __android_log_print(ANDROID_LOG_INFO, TAG, "engine start result=%d observers=%zu", (int)r, g_observers.size());
    return (int)r;
}

extern "C" __attribute__((visibility("default"))) int picoVuforiaGetLatestTarget(
    char* name, int nameCapacity, int* poseStatus, int* statusInfo)
{
    std::lock_guard<std::mutex> lock(g_resultMutex);
    if (g_targetName.empty()) return 0;
    if (name && nameCapacity > 0)
    {
        std::strncpy(name, g_targetName.c_str(), (size_t)nameCapacity - 1);
        name[nameCapacity - 1] = 0;
    }
    if (poseStatus) *poseStatus = g_poseStatus;
    if (statusInfo) *statusInfo = g_statusInfo;
    return 1;
}

// Latest observation of one database target. pose16 receives the column-major
// OpenGL pose (x right, y up, z towards the viewer) in camera space.
extern "C" __attribute__((visibility("default"))) int picoVuforiaGetTargetPose(
    const char* name, int* poseStatus, int* statusInfo, float* pose16,
    long long* frameTimestamp, unsigned long long* updates)
{
    if (!name) return 0;
    std::lock_guard<std::mutex> lock(g_resultMutex);
    auto entry = g_targets.find(name);
    if (entry == g_targets.end()) return 0;
    if (poseStatus) *poseStatus = entry->second.poseStatus;
    if (statusInfo) *statusInfo = entry->second.statusInfo;
    if (pose16) std::memcpy(pose16, entry->second.pose, sizeof(entry->second.pose));
    if (frameTimestamp) *frameTimestamp = entry->second.frameTimestamp;
    if (updates) *updates = entry->second.updates;
    return 1;
}

// Scales a database target so its width equals the physical width in metres;
// observation poses are then reported in metres.
extern "C" __attribute__((visibility("default"))) int picoVuforiaSetTargetWidth(const char* name, float widthMeters)
{
    if (!name || widthMeters <= 0.f) return 0;
    auto entry = g_observerByName.find(name);
    if (entry == g_observerByName.end()) return 0;
    VuVector2F size{};
    if (vuImageTargetObserverGetTargetSize(entry->second, &size) != VU_SUCCESS || size.data[0] <= 0.f) return -1;
    const float scale = widthMeters / size.data[0];
    const VuResult result = vuImageTargetObserverSetTargetScale(entry->second, scale);
    __android_log_print(ANDROID_LOG_INFO, TAG, "target width name=%s dbSize=%.3fx%.3f width=%.3f scale=%.4f result=%d",
        name, size.data[0], size.data[1], widthMeters, scale, (int)result);
    return result == VU_SUCCESS ? 1 : -2;
}

extern "C" __attribute__((visibility("default"))) void picoVuforiaNativeStop()
{
    if (!g_engine) return;
    vuEngineRegisterStateHandler(g_engine, nullptr, nullptr);
    vuEngineStop(g_engine);
    vuEngineDestroyObservers(g_engine);
    g_observers.clear();
    vuEngineDestroy(g_engine); g_engine = nullptr;
    std::lock_guard<std::mutex> lock(g_resultMutex);
    g_targetName.clear(); g_poseStatus = 0; g_statusInfo = 0; g_stateCount = 0;
    g_lastPose.clear(); g_latencySumNs = 0; g_latencyMaxNs = 0; g_latencyCount = 0;
    g_targets.clear(); g_observerByName.clear();
    __android_log_print(ANDROID_LOG_INFO, TAG, "engine stopped");
}
