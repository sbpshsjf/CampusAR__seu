using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using UnityEngine.Android;
using Unity.XR.PXR;
using SRTP.Tour.Recognition;

/// Feeds PICO Camera Image RGBA frames to Vuforia's external-camera driver.
/// PXR_Loader remains active; the native host mirrors its live OpenXR handles
/// into PICO's Camera Image feature before capture starts.
/// Every stage logs under [PicoRgbDiag] (item1..item9 match the device test
/// checklist) so one headset run records the whole chain from the camera
/// permission to the frames handed to the Vuforia driver.
public sealed class PicoVuforiaRgbaBridge : MonoBehaviour
{
    [DllImport("PicoVuforiaDriver", EntryPoint = "picoVuforiaSubmitRgba")]
    private static extern void SubmitRgba(IntPtr data, uint size, uint width, uint height, ulong timestamp);

    [DllImport("PicoVuforiaHost", EntryPoint = "picoPXRInjectCameraHandles")]
    private static extern int InjectCameraHandles(out ulong instance, out ulong session);

    [DllImport("PicoVuforiaDriver", EntryPoint = "picoVuforiaSetFrameOptions")]
    private static extern int SetDriverFrameOptions(int flipVertical);

    [DllImport("PicoVuforiaDriver", EntryPoint = "picoVuforiaSetIntrinsics")]
    private static extern int SetDriverIntrinsics(float fx, float fy, float cx, float cy);

    [DllImport("PicoVuforiaDriver", EntryPoint = "picoVuforiaGetDriverStats")]
    private static extern int GetDriverStats(out ulong received, out ulong delivered, out ulong dropped);

    private const string Tag = "[PicoRgbDiag]";
    private const float SummaryInterval = 2f;
    // Items 6-8 must show non-empty frames within this window after
    // BeginCameraCapture, otherwise the camera path is reported as failed.
    private const float FrameVerdictSeconds = 20f;
    // At 30 fps consecutive frames are ~33 ms apart; a larger step means the
    // runtime skipped at least one frame.
    private const long FrameGapNs = 50000000L;
    // Writes two raw 12 MB frames per launch to persistentDataPath when enabled;
    // used to verify PICO's bottom-up row order. Keep off in normal builds.
    private static readonly bool DumpDiagnosticFrames = false;
    // When the activity pauses, PICO's runtime (libpxrruntime.so, XRRuntime 2.2.0)
    // pauses a previewing camera itself: it stops the preview but keeps the
    // preview surface, and on resume it reopens, reconfigures and restarts the
    // preview with that surface. If the reconfigure fails, which happened every
    // time the guardian or the see-through settings page took focus while the
    // see-through service was switching camera streams, the camera stays OPENED
    // and the kept surface is never released. From then on BeginCameraCapture
    // fails with "StartPreviewingInternal failed, camera surface is not null"
    // even after destroying and recreating the device, and AcquireCameraImage
    // reports NO_UPDATE for good (field and indoor tests, 2026-10-14).
    // So the bridge ends its own capture in onActivityPrePaused, which Android
    // calls before the runtime's onActivityPaused hook: EndCameraCapture on a
    // previewing camera releases the surface, and the runtime has nothing left
    // to pause. The capture is opened again after the app resumes.
    // As a backstop, after frames have flowed once, this much running time
    // without a frame also rebuilds the capture.
    private const float StallRecoverSeconds = 3f;
    // Coroutines freeze while the app is paused; capping each step keeps paused
    // time out of the stall clock.
    private const float StallStepCapSeconds = 0.1f;
    // Reopening right after a resume can collide with the see-through service
    // reconfiguring the cameras, so failed attempts are retried, quickly at
    // first and then slowly so a camera that stays unavailable is not hammered.
    private const int RecoverFastAttempts = 5;
    private const float RecoverFastRetrySeconds = 1f;
    private const float RecoverSlowRetrySeconds = 5f;
    // Unity keeps running for a moment after onActivityPrePaused, and an open
    // started then is paused half-way by the runtime and its result never
    // arrives (v19b test, 2026-10-14). So reopening waits for
    // onActivityPostResumed plus this settle time, and gives up on an open step
    // that has not completed after OpenStepTimeoutSeconds.
    private const float ResumeSettleSeconds = 0.5f;
    private const float OpenStepTimeoutSeconds = 5f;

    private bool running;
    private bool deviceCreated;
    private bool sessionCreated;
    private bool vuforiaRunning;
    private bool verdictLogged;
    private XrCameraIdPICO cameraId;
    private int frameCount;
    private long lastCaptureTime;

    private string stage = "idle";
    private float captureStartTime = -1f;
    private long acquireCalls;
    private long acquireSuccess;
    private long getCalls;
    private long nonEmptyFrames;
    private long zeroContentFrames;
    private long submittedFrames;
    private long duplicateFrames;
    private long frameGaps;
    private int currentRun;
    private int longestRun;
    private int windowFrames;
    private float stallSeconds;
    private int recoveries;
    // The pause hook runs on the Android UI thread; this lock keeps it from
    // tearing the capture down while the main thread uses a camera image.
    private readonly object cameraLock = new object();
    // Set by the pause hook after it released the capture; the main loop
    // reopens it when the app runs again.
    private volatile bool releasedForPause;
    // Bumped by every pause-hook teardown so an OpenCapture that was waiting
    // on the runtime can tell its device or session is gone.
    private volatile int captureGeneration;
    // Kept by the pause hook on the UI thread: false from onActivityPrePaused
    // until onActivityPostResumed. Stays true when no hook is registered.
    private volatile bool activityResumed = true;
    private long resumedAtTimestamp;
    private volatile bool opening;
    private PauseHook pauseHook;
    private AndroidJavaObject hookedActivity;
    private IntPtr lastBuffer;
    private uint lastBufferSize;
    private uint lastWidth;
    private uint lastHeight;
    private uint lastStride;
    private PxrResult lastAcquireResult = PxrResult.Unknown;
    private PxrResult lastGetResult = PxrResult.Unknown;
    private readonly Dictionary<PxrResult, long> acquireResults = new Dictionary<PxrResult, long>();
    private readonly Dictionary<PxrResult, long> getResults = new Dictionary<PxrResult, long>();
    private bool captureOnly;
    private readonly List<Action<CameraFrame>> frameRequests = new List<Action<CameraFrame>>();
    // Filled under the camera lock when a frame was requested, delivered after it.
    private CameraFrame copiedFrame;

    public void StartCapture(bool vuforiaStarted = true)
    {
        vuforiaRunning = vuforiaStarted;
        if (!running) StartCoroutine(StartAndPump());
    }

    // Capture-only mode for landmark recognition (2026-10-22): the same capture,
    // pause release and stall recovery, but frames are not handed to the Vuforia
    // driver; callers take single frames with RequestFrame.
    public void StartCaptureOnly()
    {
        captureOnly = true;
        StartCapture(false);
    }

    public bool CaptureRunning => running && stage == "capturing";

    // The next frame is copied (rows as PICO delivers them, bottom-up) and passed
    // to onFrame on the main thread, outside the camera lock.
    public void RequestFrame(Action<CameraFrame> onFrame)
    {
        if (onFrame != null) frameRequests.Add(onFrame);
    }

    private IEnumerator StartAndPump()
    {
        running = true;
        StartCoroutine(SummaryLoop());
        Log($"diagnostics start vuforiaRunning={vuforiaRunning} device={SystemInfo.deviceModel} os={SystemInfo.operatingSystem}");

        stage = "permission";
        bool granted = Permission.HasUserAuthorizedPermission(Permission.Camera);
        Log($"item1 cameraPermission android.permission.CAMERA granted={granted}");
        if (!granted)
        {
            string answer = null;
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => answer = "granted";
            callbacks.PermissionDenied += _ => answer = "denied";
            callbacks.PermissionDeniedAndDontAskAgain += _ => answer = "deniedDontAskAgain";
            Permission.RequestUserPermission(Permission.Camera, callbacks);
            float deadline = Time.realtimeSinceStartup + 15f;
            while (answer == null && Time.realtimeSinceStartup < deadline) yield return null;
            Log($"item1 cameraPermission request result={answer ?? "timeout"} granted={Permission.HasUserAuthorizedPermission(Permission.Camera)}");
        }

        // With use.pxr.sdk=1 the PICO plugin owns the OpenXR instance and session,
        // so the Camera Image API should work on its own. Probe it first and only
        // fall back to mirroring handles through libPxrPlatform internals when the
        // API still reports that it has no instance.
        stage = "enumerate";
        XrCameraIdPICO[] cameras = null;
        PxrResult enumerate = PxrResult.Unknown;
        const int ProbeAttempts = 30;
        for (int attempt = 1; attempt <= ProbeAttempts && running; attempt++)
        {
            enumerate = PXR_CameraImage.GetAvailableCameras(out cameras);
            bool found = enumerate == PxrResult.SUCCESS && cameras != null && cameras.Length > 0;
            if (attempt <= 3 || found || attempt == ProbeAttempts)
                Log($"item2 enumerate attempt={attempt} result={Code(enumerate)} count={(cameras == null ? 0 : cameras.Length)} ids={(cameras == null ? "null" : string.Join(",", cameras))}");
            if (found) break;
            yield return new WaitForSeconds(0.5f);
        }

        if (enumerate == PxrResult.ERROR_HANDLE_INVALID && running)
        {
            stage = "handles";
            LogError("Camera Image API has no OpenXR instance; falling back to handle injection.");
            int injectResult = 0;
            for (int attempt = 1; attempt <= 20 && running; attempt++)
            {
                ulong instance = 0;
                ulong session = 0;
                try { injectResult = InjectCameraHandles(out instance, out session); }
                catch (Exception ex)
                {
                    LogError($"handle injection exception: {ex}");
                    break;
                }
                Log($"handle injection attempt={attempt} result={injectResult} instance={instance} session={session}");
                if (injectResult == 1) break;
                yield return new WaitForSeconds(0.5f);
            }
            stage = "enumerate";
            for (int attempt = 1; attempt <= 10 && running; attempt++)
            {
                enumerate = PXR_CameraImage.GetAvailableCameras(out cameras);
                Log($"item2 enumerate (after injection) attempt={attempt} result={Code(enumerate)} count={(cameras == null ? 0 : cameras.Length)} ids={(cameras == null ? "null" : string.Join(",", cameras))}");
                if (enumerate == PxrResult.SUCCESS && cameras != null && cameras.Length > 0) break;
                yield return new WaitForSeconds(0.5f);
            }
        }

        if (enumerate != PxrResult.SUCCESS || cameras == null || cameras.Length == 0)
        {
            Fail($"no PICO RGB camera enumerated (GetAvailableCameras={Code(enumerate)})");
            yield break;
        }
        foreach (var id in cameras) LogCameraProperties(id);

        stage = "capabilities";
        cameraId = Array.IndexOf(cameras, XrCameraIdPICO.XR_CAMERA_ID_RGB_LEFT_PICO) >= 0
            ? XrCameraIdPICO.XR_CAMERA_ID_RGB_LEFT_PICO : cameras[0];
        PxrExtent2Di[] resolutions = LogCapabilities(cameraId);
        PxrExtent2Di resolution = SelectResolution(resolutions);
        const XrCameraImageFormatPICO format = XrCameraImageFormatPICO.XR_CAMERA_IMAGE_FORMAT_RGBA_8888_PICO;
        const XrCameraImageFpsPICO fps = XrCameraImageFpsPICO.XR_CAMERA_IMAGE_FPS_30_PICO;
        Log($"item3 selected camera={cameraId} resolution={resolution.width}x{resolution.height} format={format} fps={fps} transfer=RAW_BUFFER model=PINHOLE");

        string failure = null;
        yield return OpenCapture(resolution, format, fps, result => failure = result);
        if (!running) yield break;
        if (failure != null) { Fail(failure); yield break; }
        RegisterPauseHook();

        stage = "capturing";
        captureStartTime = Time.realtimeSinceStartup;
        while (running)
        {
            if (releasedForPause)
            {
                if (!ReadyToReopen()) { yield return null; continue; }
                yield return RecoverCapture(resolution, format, fps, "app resumed after the pause hook released the capture");
                stallSeconds = 0f;
                yield return null;
                continue;
            }
            bool gotFrame = PumpOnce();
            if (!verdictLogged && Time.realtimeSinceStartup - captureStartTime > FrameVerdictSeconds)
            {
                if (nonEmptyFrames > 0 && zeroContentFrames < nonEmptyFrames) LogVerdict(true, "non-empty frames are arriving");
                else Fail($"no usable frame within {FrameVerdictSeconds}s after BeginCameraCapture");
            }
            if (gotFrame) stallSeconds = 0f;
            else if (frameCount > 0)
            {
                stallSeconds += Mathf.Min(Time.unscaledDeltaTime, StallStepCapSeconds);
                if (running && stallSeconds >= StallRecoverSeconds)
                {
                    yield return RecoverCapture(resolution, format, fps,
                        $"no frame for {StallRecoverSeconds:0.#}s of running time (lastAcquire={Code(lastAcquireResult)})");
                    stallSeconds = 0f;
                }
            }
            yield return null;
        }
    }

    // Creates the camera device and capture session and begins capture. The first
    // start and every recovery use this path; `done` receives null on success or
    // the failing call, and is not called if capture was stopped meanwhile. If the
    // pause hook tears the capture down while this waits on the runtime, the
    // attempt reports a failure and the caller cleans up and retries.
    private IEnumerator OpenCapture(PxrExtent2Di resolution, XrCameraImageFormatPICO format,
        XrCameraImageFpsPICO fps, Action<string> done)
    {
        opening = true;
        string failure = null;
        bool finished = false;
        yield return OpenCaptureSteps(resolution, format, fps, result => { failure = result; finished = true; });
        opening = false;
        if (finished) done(failure);
    }

    private IEnumerator OpenCaptureSteps(PxrExtent2Di resolution, XrCameraImageFormatPICO format,
        XrCameraImageFpsPICO fps, Action<string> done)
    {
        int generation = captureGeneration;
        stage = "createDevice";
        var deviceTask = PXR_CameraImage.CreateCameraDeviceAsync(cameraId);
        float deadline = Time.realtimeSinceStartup + OpenStepTimeoutSeconds;
        while (running && !deviceTask.IsCompleted && Time.realtimeSinceStartup < deadline && generation == captureGeneration)
            yield return null;
        if (!running) yield break;
        if (!deviceTask.IsCompleted)
        {
            // Marked as created so Cleanup destroys whatever the runtime half-opened.
            lock (cameraLock) deviceCreated = true;
            done(generation != captureGeneration ? "released by the pause hook while opening"
                : $"CreateCameraDevice did not complete within {OpenStepTimeoutSeconds:0}s");
            yield break;
        }
        PxrResult deviceResult = deviceTask.IsFaulted || deviceTask.IsCanceled ? PxrResult.Unknown : deviceTask.Result;
        Log($"item4 CreateCameraDevice result={Code(deviceResult)} taskStatus={deviceTask.Status}");
        if (deviceResult != PxrResult.SUCCESS) { done($"CreateCameraDevice={Code(deviceResult)}"); yield break; }
        lock (cameraLock) deviceCreated = true;
        if (generation != captureGeneration) { done("released by the pause hook while opening"); yield break; }

        stage = "createSession";
        var captureTask = PXR_CameraImage.CreateCameraCaptureSessionAsync(
            cameraId, (int)resolution.width, (int)resolution.height, fps, format,
            XrCameraDataTransferTypePICO.XR_CAMERA_DATA_TRANSFER_TYPE_RAW_BUFFER_PICO,
            XrCameraModelPICO.XR_CAMERA_MODEL_PINHOLE_PICO);
        deadline = Time.realtimeSinceStartup + OpenStepTimeoutSeconds;
        while (running && !captureTask.IsCompleted && Time.realtimeSinceStartup < deadline && generation == captureGeneration)
            yield return null;
        if (!running) yield break;
        if (!captureTask.IsCompleted)
        {
            lock (cameraLock) sessionCreated = true;
            done(generation != captureGeneration ? "released by the pause hook while opening"
                : $"CreateCameraCaptureSession did not complete within {OpenStepTimeoutSeconds:0}s");
            yield break;
        }
        PxrResult captureResult = captureTask.IsFaulted || captureTask.IsCanceled ? PxrResult.Unknown : captureTask.Result;
        Log($"item4 CreateCameraCaptureSession result={Code(captureResult)} taskStatus={captureTask.Status}");
        if (captureResult != PxrResult.SUCCESS) { done($"CreateCameraCaptureSession={Code(captureResult)}"); yield break; }
        lock (cameraLock) sessionCreated = true;
        if (generation != captureGeneration) { done("released by the pause hook while opening"); yield break; }

        stage = "beginCapture";
        string beginFailure = null;
        lock (cameraLock)
        {
            if (generation != captureGeneration) beginFailure = "released by the pause hook while opening";
            else
            {
                PxrResult begin = PXR_CameraImage.BeginCameraCapture(cameraId);
                Log($"item4 BeginCameraCapture result={Code(begin)}");
                if (begin != PxrResult.SUCCESS) beginFailure = $"BeginCameraCapture={Code(begin)}";
            }
        }
        if (beginFailure != null) { done(beginFailure); yield break; }
        ConfigureDriver(cameraId, !captureOnly);
        done(null);
    }

    // Tears the capture down and opens it again, retrying until it succeeds or
    // capture is stopped. lastCaptureTime is cleared so the new session's first
    // image is accepted whatever its timestamp.
    private IEnumerator RecoverCapture(PxrExtent2Di resolution, XrCameraImageFormatPICO format,
        XrCameraImageFpsPICO fps, string reason)
    {
        recoveries++;
        Log($"RECOVER #{recoveries} {reason}; reopening the capture after {frameCount} frames");
        for (int attempt = 1; running; attempt++)
        {
            while (running && !ReadyToReopen()) yield return null;
            if (!running) yield break;
            releasedForPause = false;
            Cleanup();
            lastCaptureTime = 0;
            currentRun = 0;
            string failure = null;
            yield return OpenCapture(resolution, format, fps, result => failure = result);
            if (!running) yield break;
            if (failure == null)
            {
                stage = "capturing";
                Log($"RECOVER #{recoveries} capture reopened on attempt {attempt}");
                yield break;
            }
            float delay = attempt < RecoverFastAttempts ? RecoverFastRetrySeconds : RecoverSlowRetrySeconds;
            LogError($"RECOVER #{recoveries} attempt {attempt} failed: {failure}; retrying in {delay:0.#}s");
            yield return new WaitForSecondsRealtime(delay);
        }
    }

    // Runs on the Android UI thread from onActivityPrePaused, before PICO's
    // runtime pauses the camera in its own onActivityPaused hook (see the comment
    // on StallRecoverSeconds). Ending the capture here releases the runtime's
    // preview surface, so there is nothing for its resume to get stuck on.
    private void ReleaseBeforePause()
    {
        activityResumed = false;
        lock (cameraLock)
        {
            if (!running) return;
            bool held = deviceCreated || sessionCreated;
            if (!held && !opening) return;
            captureGeneration++;
            Log(held ? "pause hook: releasing the capture before the runtime pauses the camera"
                     : "pause hook: an open is in flight; it is redone after the app resumes");
            Cleanup();
            releasedForPause = true;
        }
    }

    // UI thread, from onActivityPostResumed.
    private void MarkResumed()
    {
        System.Threading.Interlocked.Exchange(ref resumedAtTimestamp, System.Diagnostics.Stopwatch.GetTimestamp());
        activityResumed = true;
    }

    // True once the activity has been resumed for ResumeSettleSeconds.
    private bool ReadyToReopen()
    {
        if (!activityResumed) return false;
        long since = System.Diagnostics.Stopwatch.GetTimestamp() - System.Threading.Interlocked.Read(ref resumedAtTimestamp);
        return since >= (long)(ResumeSettleSeconds * System.Diagnostics.Stopwatch.Frequency);
    }

    // Registers the pause hook on the current activity (API 29+, so only this
    // activity's lifecycle is observed). Without it the stall backstop still runs.
    private void RegisterPauseHook()
    {
        if (pauseHook != null || Application.platform != RuntimePlatform.Android) return;
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                hookedActivity = player.GetStatic<AndroidJavaObject>("currentActivity");
            pauseHook = new PauseHook(this);
            hookedActivity.Call("registerActivityLifecycleCallbacks", pauseHook);
            Log("pause hook registered (onActivityPrePaused / onActivityPostResumed)");
        }
        catch (Exception ex)
        {
            pauseHook = null;
            LogError($"pause hook registration failed, relying on the stall backstop: {ex.Message}");
        }
    }

    private void UnregisterPauseHook()
    {
        if (pauseHook == null) return;
        try { hookedActivity?.Call("unregisterActivityLifecycleCallbacks", pauseHook); }
        catch (Exception ex) { LogError($"pause hook unregistration failed: {ex.Message}"); }
        pauseHook = null;
        hookedActivity?.Dispose();
        hookedActivity = null;
    }

    // ActivityLifecycleCallbacks proxy. Every interface method (including the
    // API 29 pre/post defaults) arrives through Invoke, so overriding it answers
    // all of them without one stub per method; equals/hashCode/toString go to
    // the base class.
    [UnityEngine.Scripting.Preserve]
    private sealed class PauseHook : AndroidJavaProxy
    {
        private readonly PicoVuforiaRgbaBridge owner;

        public PauseHook(PicoVuforiaRgbaBridge owner)
            : base("android.app.Application$ActivityLifecycleCallbacks")
        {
            this.owner = owner;
        }

        [UnityEngine.Scripting.Preserve]
        public override AndroidJavaObject Invoke(string methodName, AndroidJavaObject[] javaArgs)
        {
            if (!methodName.StartsWith("onActivity", StringComparison.Ordinal))
                return base.Invoke(methodName, javaArgs);
            try
            {
                if (methodName == "onActivityPrePaused") owner.ReleaseBeforePause();
                else if (methodName == "onActivityPostResumed") owner.MarkResumed();
            }
            catch (Exception ex) { LogError($"pause hook failed: {ex}"); }
            // The base implementation disposes the argument wrappers too.
            if (javaArgs != null) foreach (var arg in javaArgs) arg?.Dispose();
            return null;
        }
    }

    // Returns true when a frame arrived (and, unless capture-only, was handed to
    // the Vuforia driver).
    private bool PumpOnce()
    {
        bool gotFrame;
        lock (cameraLock)
        {
            if (!sessionCreated) return false;
            gotFrame = PumpLocked();
        }
        if (copiedFrame.Rgba != null) DeliverCopiedFrame();
        return gotFrame;
    }

    private void CopyFrame(XrCameraImageDataRawBuffer image, long captureTime)
    {
        int width = (int)image.width, height = (int)image.height, row = width * 4;
        int stride = image.stride >= row ? (int)image.stride : row;
        if ((long)stride * (height - 1) + row > image.bufferSize) return;
        var rgba = new byte[row * height];
        for (int y = 0; y < height; y++)
            Marshal.Copy(IntPtr.Add(image.buffer, y * stride), rgba, y * row, row);
        HeadPose.TryGet(out Vector3 headPosition, out Quaternion headRotation);
        copiedFrame = new CameraFrame
        {
            Rgba = rgba, Width = width, Height = height, BottomUp = true, CaptureTimeNs = captureTime,
            ReceivedAt = SRTP.Tour.Research.ResearchClock.Now, HeadPosition = headPosition, HeadRotation = headRotation,
        };
    }

    private void DeliverCopiedFrame()
    {
        var frame = copiedFrame;
        copiedFrame = default(CameraFrame);
        var callbacks = frameRequests.ToArray();
        frameRequests.Clear();
        foreach (var callback in callbacks)
        {
            try { callback(frame); }
            catch (Exception ex) { LogError($"frame request callback failed: {ex}"); }
        }
    }

    private bool PumpLocked()
    {
        acquireCalls++;
        PxrResult acquire = PXR_CameraImage.AcquireCameraImage(cameraId, lastCaptureTime, out ulong imageId, out long captureTime);
        Count(acquireResults, acquire);
        if (acquireCalls <= 20 || acquire != lastAcquireResult)
            Log($"item5 acquire call={acquireCalls} result={Code(acquire)} imageId={imageId} captureTime={captureTime}");
        lastAcquireResult = acquire;
        if (acquire != PxrResult.SUCCESS) return false;

        bool submitted = false;
        acquireSuccess++;
        getCalls++;
        PxrResult dataResult = PXR_CameraImage.GetCameraImageData(cameraId, imageId, out XrCameraImageDataRawBuffer image);
        Count(getResults, dataResult);
        if (getCalls <= 20 || dataResult != lastGetResult)
            Log($"item6 get call={getCalls} result={Code(dataResult)} buffer=0x{image.buffer.ToInt64():X} bufferSize={image.bufferSize}");
        lastGetResult = dataResult;

        if (dataResult == PxrResult.SUCCESS && image.buffer != IntPtr.Zero && image.bufferSize > 0)
        {
            nonEmptyFrames++;
            int sampleMax;
            long sampleSum = SampleBuffer(image.buffer, image.bufferSize, out sampleMax);
            if (sampleMax == 0) zeroContentFrames++;
            if (lastCaptureTime != 0)
            {
                long delta = captureTime - lastCaptureTime;
                if (delta <= 0) duplicateFrames++;
                else if (delta > FrameGapNs) { frameGaps++; currentRun = 0; }
            }
            currentRun++;
            if (currentRun > longestRun) longestRun = currentRun;
            frameCount++;
            windowFrames++;
            lastBuffer = image.buffer;
            lastBufferSize = image.bufferSize;
            lastWidth = image.width;
            lastHeight = image.height;
            lastStride = image.stride;
            if (frameCount <= 5 || frameCount % 60 == 0)
                Log($"item7 frame={frameCount} buffer=0x{image.buffer.ToInt64():X} bufferSize={image.bufferSize} image={image.width}x{image.height} stride={image.stride} bpp={image.bytesPerPixel} pixelStride={image.pixelStride} sampleSum={sampleSum} sampleMax={sampleMax} captureTime={captureTime}");
            if (DumpDiagnosticFrames && (frameCount == 30 || frameCount == 375))
                DumpFrame(image, captureTime);
            if (frameRequests.Count > 0) CopyFrame(image, captureTime);
            if (!captureOnly)
            {
                SubmitRgba(image.buffer, image.bufferSize, image.width, image.height, unchecked((ulong)captureTime));
                submittedFrames++;
                if (submittedFrames <= 3 || submittedFrames % 60 == 0)
                    Log($"item9 submittedToDriver={submittedFrames} vuforiaRunning={vuforiaRunning}");
            }
            submitted = true;
            lastCaptureTime = captureTime;
        }
        else
        {
            currentRun = 0;
        }
        PXR_CameraImage.ReleaseCameraImage(cameraId, imageId);
        return submitted;
    }

    private IEnumerator SummaryLoop()
    {
        while (running)
        {
            yield return new WaitForSeconds(SummaryInterval);
            if (running) Log(SummaryText());
        }
    }

    private string SummaryText()
    {
        float fps = windowFrames / SummaryInterval;
        windowFrames = 0;
        ulong received = 0, delivered = 0, dropped = 0;
        if (!captureOnly)
            try { GetDriverStats(out received, out delivered, out dropped); }
            catch (Exception) { }
        return $"SUMMARY stage={stage} acquireCalls={acquireCalls} acquireSuccess={acquireSuccess} acquireCodes={Histogram(acquireResults)} " +
               $"getCalls={getCalls} getCodes={Histogram(getResults)} nonEmptyFrames={nonEmptyFrames} zeroContentFrames={zeroContentFrames} " +
               $"item8 frames={frameCount} fps={fps:0.0} longestRun={longestRun} gaps={frameGaps} duplicates={duplicateFrames} " +
               $"item9 submitted={submittedFrames} item10 driverReceived={received} driverDelivered={delivered} driverDropped={dropped} " +
               $"lastBuffer=0x{lastBuffer.ToInt64():X}/{lastBufferSize} lastImage={lastWidth}x{lastHeight} stride={lastStride} recoveries={recoveries}";
    }

    private void LogCameraProperties(XrCameraIdPICO id)
    {
        PxrResult rf = PXR_CameraImage.GetCameraFacingProperties(id, out XrCameraFacingPICO facing);
        PxrResult rp = PXR_CameraImage.GetCameraPositionProperties(id, out XrCameraPositionPICO position);
        PxrResult rt = PXR_CameraImage.GetCameraCameraTypeProperties(id, out XrCameraTypePICO type);
        Log($"item2 camera={id}({(int)id}) type={type}({Code(rt)}) position={position}({Code(rp)}) facing={facing}({Code(rf)})");
    }

    // PICO delivers bottom-up RGBA rows (verified from a dumped frame), so the
    // driver flips them before Vuforia; it also forwards PICO's calibration
    // instead of leaving the Vuforia frame intrinsics at zero. Capture-only mode
    // logs the calibration and leaves the driver alone.
    private static void ConfigureDriver(XrCameraIdPICO id, bool toDriver)
    {
        PxrResult ri = PXR_CameraImage.GetCameraIntrinsics(id, out XrCameraIntrinsics intrinsics);
        PxrResult re = PXR_CameraImage.GetCameraExtrinsics(id, out XrCameraExtrinsics extrinsics);
        Log($"item3 intrinsics camera={id} result={Code(ri)} focal={intrinsics.focalLength.X:0.###},{intrinsics.focalLength.Y:0.###} principal={intrinsics.principalPoint.X:0.###},{intrinsics.principalPoint.Y:0.###} fov={intrinsics.fov.X:0.###},{intrinsics.fov.Y:0.###}");
        Log($"item3 extrinsics camera={id} result={Code(re)} position={extrinsics.pose.Position.X:0.####},{extrinsics.pose.Position.Y:0.####},{extrinsics.pose.Position.Z:0.####} orientation={extrinsics.pose.Orientation.X:0.####},{extrinsics.pose.Orientation.Y:0.####},{extrinsics.pose.Orientation.Z:0.####},{extrinsics.pose.Orientation.W:0.####}");
        if (!toDriver) return;
        int flip = SetDriverFrameOptions(1);
        int calibrated = ri == PxrResult.SUCCESS
            ? SetDriverIntrinsics(intrinsics.focalLength.X, intrinsics.focalLength.Y, intrinsics.principalPoint.X, intrinsics.principalPoint.Y)
            : 0;
        Log($"driver configured flipVertical={flip} intrinsicsApplied={calibrated}");
    }

    // Writes the buffer exactly as PICO returns it (row 0 first) so orientation,
    // colour order and exposure can be checked off-device.
    private static void DumpFrame(XrCameraImageDataRawBuffer image, long captureTime)
    {
        try
        {
            var bytes = new byte[image.bufferSize];
            Marshal.Copy(image.buffer, bytes, 0, bytes.Length);
            string path = System.IO.Path.Combine(Application.persistentDataPath,
                $"rgbdiag_{image.width}x{image.height}_s{image.stride}_{captureTime}.rgba");
            System.IO.File.WriteAllBytes(path, bytes);
            Log($"frame dump path={path} bytes={bytes.Length}");
        }
        catch (Exception ex)
        {
            LogError($"frame dump failed: {ex.Message}");
        }
    }

    private PxrExtent2Di[] LogCapabilities(XrCameraIdPICO id)
    {
        PxrResult r1 = PXR_CameraImage.GetCameraImageFormatCapability(id, out XrCameraImageFormatPICO[] formats);
        PxrResult r2 = PXR_CameraImage.GetCameraImageFpsCapability(id, out XrCameraImageFpsPICO[] fpsValues);
        PxrResult r3 = PXR_CameraImage.GetCameraDataTransferTypeCapability(id, out XrCameraDataTransferTypePICO[] transfers);
        PxrResult r4 = PXR_CameraImage.GetCameraCameraModelCapability(id, out XrCameraModelPICO[] models);
        PxrResult r5 = PXR_CameraImage.GetCameraImageResolutionCapability(id, out PxrExtent2Di[] resolutions);
        Log($"item3 capabilities camera={id} formats={Code(r1)}:{Join(formats)} fps={Code(r2)}:{Join(fpsValues)} " +
            $"transfer={Code(r3)}:{Join(transfers)} models={Code(r4)}:{Join(models)} " +
            $"resolutions={Code(r5)}:{(resolutions == null ? "null" : string.Join(",", Array.ConvertAll(resolutions, x => x.width + "x" + x.height)))}");
        return resolutions;
    }

    private void Fail(string reason)
    {
        Log(SummaryText());
        LogVerdict(false, reason);
        Cleanup();
        running = false;
        PicoEnterpriseCameraProbe.RunAfterOpenXrFailure(gameObject, reason);
    }

    private void LogVerdict(bool framesOk, string reason)
    {
        if (verdictLogged) return;
        verdictLogged = true;
        string message = $"VERDICT items6-8={(framesOk ? "PASS" : "FAIL")} stage={stage} reason={reason} " +
                         $"acquireCodes={Histogram(acquireResults)} getCodes={Histogram(getResults)} frames={frameCount} submitted={submittedFrames}";
        if (framesOk) Log(message); else LogError(message);
    }

    // Samples 64 bytes spread over the buffer: an all-zero sample means the
    // runtime returned a buffer without image content.
    private static long SampleBuffer(IntPtr buffer, uint size, out int max)
    {
        max = 0;
        long sum = 0;
        const int samples = 64;
        long step = Math.Max(1L, (long)size / samples);
        for (long offset = 0; offset < size; offset += step)
        {
            int value = Marshal.ReadByte(buffer, (int)offset);
            sum += value;
            if (value > max) max = value;
        }
        return sum;
    }

    private static PxrExtent2Di SelectResolution(PxrExtent2Di[] resolutions)
    {
        var selected = new PxrExtent2Di { width = 2048, height = 1536 };
        if (resolutions == null || resolutions.Length == 0) return selected;
        selected = resolutions[0];
        foreach (var candidate in resolutions)
        {
            if (candidate.width == 2048 && candidate.height == 1536) return candidate;
            if ((long)candidate.width * candidate.height > (long)selected.width * selected.height)
                selected = candidate;
        }
        return selected;
    }

    private static void Count(Dictionary<PxrResult, long> histogram, PxrResult result)
    {
        histogram.TryGetValue(result, out long count);
        histogram[result] = count + 1;
    }

    private static string Histogram(Dictionary<PxrResult, long> histogram)
    {
        if (histogram.Count == 0) return "{}";
        var sb = new StringBuilder("{");
        foreach (var pair in histogram) sb.Append(Code(pair.Key)).Append(':').Append(pair.Value).Append(' ');
        sb[sb.Length - 1] = '}';
        return sb.ToString();
    }

    private static string Code(PxrResult result) => $"{result}({(int)result})";

    private static string Join<T>(T[] values) => values == null ? "null" : string.Join(",", values);

    private static void Log(string message) => Debug.Log($"{Tag} {message}");

    private static void LogError(string message) => Debug.LogError($"{Tag} {message}");

    public void StopCapture()
    {
        UnregisterPauseHook();
        if (!running && !deviceCreated) return;
        running = false;
        Cleanup();
    }

    private void Cleanup()
    {
        lock (cameraLock)
        {
            if (sessionCreated)
            {
                Log($"EndCameraCapture={Code(PXR_CameraImage.EndCameraCapture(cameraId))}");
                Log($"DestroyCaptureSession={Code(PXR_CameraImage.DestroyCameraCaptureSession(cameraId))}");
                sessionCreated = false;
            }
            if (deviceCreated)
            {
                Log($"DestroyCameraDevice={Code(PXR_CameraImage.DestroyCameraDevice(cameraId))}");
                deviceCreated = false;
            }
        }
    }

    private void OnDestroy() => StopCapture();
}
