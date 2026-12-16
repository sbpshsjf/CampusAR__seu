#include <VuforiaEngine/Driver/Driver.h>
#include <android/log.h>
#include <cstring>
#include <mutex>
#include <vector>
#include <time.h>

using namespace VuforiaDriver;
static const char* TAG = "PicoVuforiaDriver";

class PicoExternalCamera final : public ExternalCamera {
public:
    bool open() override { __android_log_print(ANDROID_LOG_INFO,TAG,"ExternalCamera open"); return true; }
    bool close() override { __android_log_print(ANDROID_LOG_INFO,TAG,"ExternalCamera close"); return true; }
    bool start(CameraMode mode, CameraCallback* callback) override {
        std::lock_guard<std::mutex> lock(mu_);
        mode_ = mode; callback_ = callback;
        __android_log_print(ANDROID_LOG_INFO,TAG,"ExternalCamera start %ux%u %u fps format=%d", mode.width, mode.height, mode.fps, (int)mode.format);
        return callback_ != nullptr;
    }
    bool stop() override { std::lock_guard<std::mutex> lock(mu_); callback_ = nullptr; __android_log_print(ANDROID_LOG_INFO,TAG,"ExternalCamera stop"); return true; }
    uint32_t getNumSupportedCameraModes() override { return 1; }
    bool getSupportedCameraMode(uint32_t index, CameraMode* mode) override {
        if (!mode || index != 0) return false;
        mode->width=2048; mode->height=1536; mode->fps=30; mode->format=PixelFormat::RGBA8888; return true;
    }
    bool supportsExposureMode(ExposureMode) override { return false; }
    ExposureMode getExposureMode() override { return ExposureMode::UNKNOWN; }
    bool setExposureMode(ExposureMode) override { return false; }
    bool supportsExposureValue() override { return false; }
    uint64_t getExposureValueMin() override { return 0; }
    uint64_t getExposureValueMax() override { return 0; }
    uint64_t getExposureValue() override { return 0; }
    bool setExposureValue(uint64_t) override { return false; }
    bool supportsFocusMode(FocusMode) override { return false; }
    FocusMode getFocusMode() override { return FocusMode::UNKNOWN; }
    bool setFocusMode(FocusMode) override { return false; }
    bool supportsFocusValue() override { return false; }
    float getFocusValueMin() override { return 0; }
    float getFocusValueMax() override { return 0; }
    float getFocusValue() override { return 0; }
    bool setFocusValue(float) override { return false; }
    bool processFramesOnThread() override { return true; }

    void setFlipVertical(bool flip) { std::lock_guard<std::mutex> lock(mu_); flipVertical_ = flip; }
    void setIntrinsics(float fx, float fy, float cx, float cy) {
        std::lock_guard<std::mutex> lock(mu_);
        intrinsics_ = CameraIntrinsics{};
        intrinsics_.focalLengthX = fx; intrinsics_.focalLengthY = fy;
        intrinsics_.principalPointX = cx; intrinsics_.principalPointY = cy;
    }
    void stats(uint64_t* received, uint64_t* delivered, uint64_t* dropped) {
        std::lock_guard<std::mutex> lock(mu_);
        if (received) *received = received_;
        if (delivered) *delivered = delivered_;
        if (dropped) *dropped = dropped_;
    }

    // PICO Camera Image buffers are stored bottom-up (row 0 is the bottom of the
    // picture). Vuforia expects row 0 at the top and a vertical flip cannot be
    // expressed through the Driver API, so rows are reversed before delivery.
    void submit(const uint8_t* data, uint32_t size, uint32_t width, uint32_t height, uint64_t timestamp) {
        std::lock_guard<std::mutex> lock(mu_);
        ++received_;
        const uint32_t stride = width * 4;
        if (!callback_ || !data || size < stride * height) { ++dropped_; return; }
        const uint8_t* pixels = data;
        if (flipVertical_) {
            flipped_.resize((size_t)stride * height);
            for (uint32_t row = 0; row < height; ++row)
                std::memcpy(flipped_.data() + (size_t)row * stride, data + (size_t)(height - 1 - row) * stride, stride);
            pixels = flipped_.data();
        }
        frame_.timestamp = timestamp;
        frame_.exposureTime = 0;
        frame_.buffer = const_cast<uint8_t*>(pixels);
        frame_.bufferSize = stride * height;
        frame_.index++;
        frame_.width = width; frame_.height = height; frame_.stride = stride;
        frame_.format = PixelFormat::RGBA8888;
        frame_.intrinsics = intrinsics_;
        if (flipVertical_ && intrinsics_.principalPointY > 0.f)
            frame_.intrinsics.principalPointY = (float)(height - 1) - intrinsics_.principalPointY;
        callback_->onNewCameraFrame(&frame_);
        ++delivered_;
        if (delivered_ <= 3 || delivered_ % 300 == 0)
            __android_log_print(ANDROID_LOG_INFO,TAG,"delivered=%llu received=%llu dropped=%llu %ux%u flip=%d fx=%.1f fy=%.1f cx=%.1f cy=%.1f ts=%llu",
                (unsigned long long)delivered_, (unsigned long long)received_, (unsigned long long)dropped_, width, height, flipVertical_ ? 1 : 0,
                frame_.intrinsics.focalLengthX, frame_.intrinsics.focalLengthY, frame_.intrinsics.principalPointX, frame_.intrinsics.principalPointY,
                (unsigned long long)timestamp);
    }
private:
    CameraMode mode_{}; CameraCallback* callback_{nullptr};
    CameraFrame frame_{}; std::mutex mu_;
    CameraIntrinsics intrinsics_{};
    std::vector<uint8_t> flipped_;
    bool flipVertical_{true};
    uint64_t received_{0}, delivered_{0}, dropped_{0};
};

class PicoDriver final : public Driver {
public:
    ExternalCamera* createExternalCamera() override { return camera_ ? nullptr : (camera_=new PicoExternalCamera()); }
    void destroyExternalCamera(ExternalCamera* c) override { if (c == camera_) { delete camera_; camera_=nullptr; } }
    void submit(const uint8_t* d, uint32_t s, uint32_t w, uint32_t h, uint64_t t) { if (camera_) camera_->submit(d,s,w,h,t); else ++droppedNoCamera_; }
    PicoExternalCamera* camera() { return camera_; }
    uint64_t droppedNoCamera() const { return droppedNoCamera_; }
private: PicoExternalCamera* camera_{nullptr}; uint64_t droppedNoCamera_{0};
};

extern "C" VUFORIA_DRIVER_API_EXPORT uint32_t vuforiaDriver_getAPIVersion() { return VUFORIA_DRIVER_API_VERSION; }
extern "C" VUFORIA_DRIVER_API_EXPORT uint32_t vuforiaDriver_getLibraryVersion(char* out, const uint32_t maxLen) {
    const char* s="PicoVuforiaDriver-0.2"; if (!out || maxLen==0) return 0; std::strncpy(out,s,maxLen-1); out[maxLen-1]=0; return (uint32_t)std::strlen(out)+1;
}
static PicoDriver* g_driver = nullptr;
extern "C" VUFORIA_DRIVER_API_EXPORT Driver* vuforiaDriver_init(PlatformData*, void*) { __android_log_print(ANDROID_LOG_INFO,TAG,"driver init"); return g_driver = new PicoDriver(); }
extern "C" VUFORIA_DRIVER_API_EXPORT void vuforiaDriver_deinit(Driver* d) { __android_log_print(ANDROID_LOG_INFO,TAG,"driver deinit"); if (d == g_driver) { delete g_driver; g_driver=nullptr; } }

// Called by the Android/PICO bridge. The buffer remains owned by the caller
// and is consumed synchronously by the Vuforia callback.
extern "C" VUFORIA_DRIVER_API_EXPORT void picoVuforiaSubmitRgba(const uint8_t* data, uint32_t size, uint32_t width, uint32_t height, uint64_t timestamp) {
    if (g_driver) g_driver->submit(data,size,width,height,timestamp);
}

extern "C" VUFORIA_DRIVER_API_EXPORT int picoVuforiaSetFrameOptions(int flipVertical) {
    if (!g_driver || !g_driver->camera()) return 0;
    g_driver->camera()->setFlipVertical(flipVertical != 0);
    __android_log_print(ANDROID_LOG_INFO,TAG,"frame options flipVertical=%d", flipVertical);
    return 1;
}

extern "C" VUFORIA_DRIVER_API_EXPORT int picoVuforiaSetIntrinsics(float fx, float fy, float cx, float cy) {
    if (!g_driver || !g_driver->camera()) return 0;
    g_driver->camera()->setIntrinsics(fx, fy, cx, cy);
    __android_log_print(ANDROID_LOG_INFO,TAG,"intrinsics fx=%.3f fy=%.3f cx=%.3f cy=%.3f", fx, fy, cx, cy);
    return 1;
}

extern "C" VUFORIA_DRIVER_API_EXPORT int picoVuforiaGetDriverStats(uint64_t* received, uint64_t* delivered, uint64_t* dropped) {
    if (!g_driver || !g_driver->camera()) { if (received) *received = 0; if (delivered) *delivered = 0; if (dropped) *dropped = g_driver ? g_driver->droppedNoCamera() : 0; return 0; }
    g_driver->camera()->stats(received, delivered, dropped);
    return 1;
}
