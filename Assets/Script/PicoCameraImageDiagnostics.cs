using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using Unity.XR.PXR;

public sealed class PicoCameraImageDiagnostics : MonoBehaviour
{
    // Diagnostic build: probe only the OpenXR Camera Image path. The legacy
    // texture path and Enterprise capture path are deliberately not touched.
    // Disabled in normal builds: PXR_Loader does not publish the OpenXR
    // instance expected by PXR_CameraImage, and probing it cannot provide
    // usable frames. Keep this component as an opt-in diagnostic only.
    // [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        Debug.Log("[PicoCameraDiag] Install entry");
        if (FindObjectOfType<PicoCameraImageDiagnostics>() != null) return;
        var go = new GameObject("PICO Camera Image Diagnostics");
        DontDestroyOnLoad(go);
        go.AddComponent<PicoCameraImageDiagnostics>();
        Debug.Log("[PicoCameraDiag] component installed");
    }

    private IEnumerator Start()
    {
        Debug.Log("[PicoCameraDiag] Start coroutine entered");
        // A non-null loader only proves that loader initialization completed;
        // the native OpenXR session may still be unavailable. Keep probing the
        // harmless enumeration call until the runtime publishes camera IDs.
        float deadline = Time.realtimeSinceStartup + 60f;
        int attempt = 0;
        while (Time.realtimeSinceStartup < deadline)
        {
            var settings = XRGeneralSettings.Instance;
            var manager = settings != null ? settings.Manager : null;
            var loader = manager != null ? manager.activeLoader : null;
            var picoManager = FindObjectOfType<PXR_Manager>();
            // Call the wrapper even while XR Management reports no active
            // loader. PICO's native plug-in owns the OpenXR handles and this
            // lets us distinguish "Unity loader is not reported" from "the
            // native camera extension has no valid instance/session".
            if (picoManager != null)
            {
                XrCameraIdPICO[] ids = null;
                PxrResult result;
                try
                {
                    result = PXR_CameraImage.GetAvailableCameras(out ids);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[PicoCameraDiag] enumeration exception attempt={attempt}: {ex.GetType().Name}: {ex.Message}");
                    yield break;
                }

                Debug.Log($"[PicoCameraDiag] session probe attempt={attempt} loader={(loader == null ? "null" : loader.GetType().FullName)} deviceActive={XRSettings.isDeviceActive} result={result} ids={(ids == null ? "null" : string.Join(",", ids))}");
                if (result == PxrResult.SUCCESS && ids != null && ids.Length > 0)
                {
                    Debug.Log("[PicoCameraDiag] OpenXR Camera Image enumeration is ready.");
                    yield return Probe(ids[0]);
                    yield break;
                }
            }
            else if (attempt % 5 == 0)
            {
                Debug.Log($"[PicoCameraDiag] waiting attempt={attempt} loader={(loader == null ? "null" : loader.GetType().FullName)} pxrManager={(picoManager != null)} deviceActive={XRSettings.isDeviceActive}");
            }

            attempt++;
            yield return new WaitForSeconds(1f);
        }
        Debug.LogError("[PicoCameraDiag] OpenXR Camera Image did not become available within 60 seconds.");
    }

    private IEnumerator Probe(XrCameraIdPICO cameraId)
    {
        Debug.Log($"[PicoCameraDiag] === probe cameraId={cameraId} ===");
        XrCameraIdPICO[] ids;
        var availableResult = PXR_CameraImage.GetAvailableCameras(out ids);
        Debug.Log($"[PicoCameraDiag] GetAvailableCameras result={availableResult}; ids={(ids == null ? "null" : string.Join(",", ids))}");
        if (ids == null || Array.IndexOf(ids, cameraId) < 0) yield break;

        XrCameraFacingPICO facing; XrCameraPositionPICO position; XrCameraTypePICO type;
        var rf = PXR_CameraImage.GetCameraFacingProperties(cameraId, out facing);
        var rp = PXR_CameraImage.GetCameraPositionProperties(cameraId, out position);
        var rt = PXR_CameraImage.GetCameraCameraTypeProperties(cameraId, out type);
        Debug.Log($"[PicoCameraDiag] properties facing={facing}({rf}) position={position}({rp}) type={type}({rt})");

        XrCameraImageFormatPICO[] formats; XrCameraImageFpsPICO[] fps; XrCameraDataTransferTypePICO[] transfers; PxrExtent2Di[] resolutions;
        var r1 = PXR_CameraImage.GetCameraImageFormatCapability(cameraId, out formats);
        var r2 = PXR_CameraImage.GetCameraImageFpsCapability(cameraId, out fps);
        var r3 = PXR_CameraImage.GetCameraDataTransferTypeCapability(cameraId, out transfers);
        var r4 = PXR_CameraImage.GetCameraImageResolutionCapability(cameraId, out resolutions);
        Debug.Log($"[PicoCameraDiag] capabilities formats={r1}:{(formats == null ? "null" : string.Join(",", formats))} fps={r2}:{(fps == null ? "null" : string.Join(",", fps))} transfer={r3}:{(transfers == null ? "null" : string.Join(",", transfers))} resolutions={r4}:{(resolutions == null ? "null" : string.Join(",", Array.ConvertAll(resolutions, x => x.width + "x" + x.height)))}");

        var createTask = PXR_CameraImage.CreateCameraDeviceAsync(cameraId);
        while (!createTask.IsCompleted) yield return null;
        var createResult = createTask.Result;
        Debug.Log($"[PicoCameraDiag] CreateCameraDeviceAsync result={createResult}");
        if (createResult != PxrResult.SUCCESS) yield break;

        var resolution = resolutions != null && resolutions.Length > 0 ? resolutions[0] : new PxrExtent2Di { width = 640, height = 480 };
        var sessionTask = PXR_CameraImage.CreateCameraCaptureSessionAsync(cameraId, (int)resolution.width, (int)resolution.height, XrCameraImageFpsPICO.XR_CAMERA_IMAGE_FPS_30_PICO, XrCameraImageFormatPICO.XR_CAMERA_IMAGE_FORMAT_RGBA_8888_PICO, XrCameraDataTransferTypePICO.XR_CAMERA_DATA_TRANSFER_TYPE_RAW_BUFFER_PICO, XrCameraModelPICO.XR_CAMERA_MODEL_PINHOLE_PICO);
        while (!sessionTask.IsCompleted) yield return null;
        var sessionResult = sessionTask.Result;
        Debug.Log($"[PicoCameraDiag] CreateCameraCaptureSessionAsync result={sessionResult}");
        if (sessionResult != PxrResult.SUCCESS) { PXR_CameraImage.DestroyCameraDevice(cameraId); yield break; }

        Debug.Log($"[PicoCameraDiag] BeginCameraCapture result={PXR_CameraImage.BeginCameraCapture(cameraId)}");
        long lastTime = 0;
        for (int i = 0; i < 10; i++)
        {
            yield return new WaitForSeconds(0.2f);
            ulong imageId; long captureTime;
            var ar = PXR_CameraImage.AcquireCameraImage(cameraId, lastTime, out imageId, out captureTime);
            Debug.Log($"[PicoCameraDiag] frame={i} acquire={ar} imageId={imageId} captureTime={captureTime}");
            if (ar == PxrResult.SUCCESS)
            {
                XrCameraImageDataRawBuffer data; var dr = PXR_CameraImage.GetCameraImageData(cameraId, imageId, out data);
                Debug.Log($"[PicoCameraDiag] frame={i} data={dr} {data.width}x{data.height} stride={data.stride} bpp={data.bytesPerPixel} size={data.bufferSize}");
                PXR_CameraImage.ReleaseCameraImage(cameraId, imageId); lastTime = captureTime;
            }
        }
        Debug.Log($"[PicoCameraDiag] cleanup end={PXR_CameraImage.EndCameraCapture(cameraId)} session={PXR_CameraImage.DestroyCameraCaptureSession(cameraId)} device={PXR_CameraImage.DestroyCameraDevice(cameraId)}");
    }
}
