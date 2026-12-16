using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Unity.XR.PICO.TOBSupport;
using UnityEngine;

/// Diagnostic-only probe of the PICO 4 Ultra Enterprise capture API
/// (PXR_Enterprise *for4U, backed by pxrcaptureservice). It starts only after
/// the OpenXR Camera Image path has failed, so the two paths never hold the
/// RGB cameras at the same time, and it never feeds Vuforia. It answers one
/// question with device evidence: does this firmware deliver RGB frames
/// through the Enterprise interface? Logs use the [PicoEntCamProbe] tag.
public sealed class PicoEnterpriseCameraProbe : MonoBehaviour
{
    private const string Tag = "[PicoEntCamProbe]";
    private const int Width = 2048;
    private const int Height = 1536;
    private const float OpenTimeoutSeconds = 10f;
    private const float CaptureSeconds = 15f;

    private static bool launched;

    private byte[] frameBuffer;
    private GCHandle bufferHandle;
    private int openState = -1; // -1 pending, 0 failed, 1 opened
    private int callbackFrames;
    private long lastTimestamp;
    private long lastDataSize;
    private bool cameraOpen;

    public static void RunAfterOpenXrFailure(GameObject host, string reason)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (launched || host == null) return;
        launched = true;
        Debug.Log($"{Tag} OpenXR Camera Image path failed ({reason}); probing the Enterprise capture API.");
        host.AddComponent<PicoEnterpriseCameraProbe>();
#endif
    }

    private IEnumerator Start()
    {
        // Give the OpenXR camera cleanup a moment before another client opens the cameras.
        yield return new WaitForSeconds(1f);

        PXR_Enterprise.Configurefor4U(new Dictionary<string, string>
        {
            { PXRCapture.KEY_OUTPUT_CAMERA_RAW_DATA, PXRCapture.VALUE_FALSE }
        });
        Log("Configurefor4U output-camera-raw-data=0");

        // Close() must run even when the open callback never arrives.
        cameraOpen = true;
        PXR_Enterprise.OpenCameraAsyncfor4U(ok => Interlocked.Exchange(ref openState, ok ? 1 : 0),
            new Dictionary<string, string>
            {
                { PXRCapture.KEY_MCTF, PXRCapture.VALUE_FALSE },
                { PXRCapture.KEY_EIS, PXRCapture.VALUE_FALSE },
                { PXRCapture.KEY_MFNR, PXRCapture.VALUE_FALSE }
            });
        float deadline = Time.realtimeSinceStartup + OpenTimeoutSeconds;
        while (Volatile.Read(ref openState) < 0 && Time.realtimeSinceStartup < deadline) yield return null;
        int opened = Volatile.Read(ref openState);
        Log($"OpenCameraAsyncfor4U callback={(opened < 0 ? "timeout" : (opened == 1 ? "opened" : "failed"))}");
        if (opened != 1)
        {
            LogError($"VERDICT enterpriseCapture=FAIL reason=camera not opened ({(opened < 0 ? "timeout" : "callback false")})");
            Close();
            yield break;
        }

        RGBCameraParamsNew p = PXR_Enterprise.GetCameraParametersNewfor4U(Width, Height);
        Log($"camera params {Width}x{Height} fx={p.fx} fy={p.fy} cx={p.cx} cy={p.cy} leftPos={p.l_pos} rightPos={p.r_pos}");

        frameBuffer = new byte[Width * Height * 4];
        bufferHandle = GCHandle.Alloc(frameBuffer, GCHandleType.Pinned);
        IntPtr data = bufferHandle.AddrOfPinnedObject();
        PXR_Enterprise.SetCameraFrameBufferfor4U(Width, Height, ref data, OnFrame);
        bool started = PXR_Enterprise.StartGetImageDatafor4U(PXRCaptureRenderMode.PXRCapture_RenderMode_LEFT, Width, Height);
        Log($"StartGetImageDatafor4U mode=LEFT {Width}x{Height} result={started} buffer=0x{data.ToInt64():X} bufferSize={frameBuffer.Length}");

        int previous = 0;
        float end = Time.realtimeSinceStartup + CaptureSeconds;
        while (Time.realtimeSinceStartup < end)
        {
            yield return new WaitForSeconds(1f);
            int frames = Volatile.Read(ref callbackFrames);
            Log($"frames={frames} perSecond={frames - previous} lastDataSize={Interlocked.Read(ref lastDataSize)} lastTimestamp={Interlocked.Read(ref lastTimestamp)} contentSampleMax={SampleMax()}");
            previous = frames;
        }

        int total = Volatile.Read(ref callbackFrames);
        int sampleMax = SampleMax();
        string verdict = total > 0 && sampleMax > 0 ? "PASS" : "FAIL";
        string message = $"VERDICT enterpriseCapture={verdict} frames={total} in {CaptureSeconds}s lastDataSize={Interlocked.Read(ref lastDataSize)} contentSampleMax={sampleMax}";
        if (verdict == "PASS") Log(message); else LogError(message);
        Close();
    }

    // Invoked on the capture library thread: only counters and a short log.
    private void OnFrame(Frame frame)
    {
        int count = Interlocked.Increment(ref callbackFrames);
        Interlocked.Exchange(ref lastTimestamp, unchecked((long)frame.timestamp));
        Interlocked.Exchange(ref lastDataSize, frame.datasize);
        if (count <= 3)
            Debug.Log($"{Tag} frame callback #{count} {frame.width}x{frame.height} datasize={frame.datasize} timestamp={frame.timestamp} data=0x{frame.data.ToInt64():X} status={frame.status}");
    }

    private int SampleMax()
    {
        if (frameBuffer == null) return 0;
        int max = 0;
        int step = Math.Max(1, frameBuffer.Length / 64);
        for (int i = 0; i < frameBuffer.Length; i += step)
            if (frameBuffer[i] > max) max = frameBuffer[i];
        return max;
    }

    private void Close()
    {
        if (cameraOpen)
        {
            Log($"CloseCamerafor4U result={PXR_Enterprise.CloseCamerafor4U()}");
            cameraOpen = false;
        }
        if (bufferHandle.IsAllocated) bufferHandle.Free();
    }

    private void OnDestroy() => Close();

    private static void Log(string message) => Debug.Log($"{Tag} {message}");

    private static void LogError(string message) => Debug.LogError($"{Tag} {message}");
}
