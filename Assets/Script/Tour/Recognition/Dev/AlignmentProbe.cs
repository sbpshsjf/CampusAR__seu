using System;
using System.IO;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.XR;

namespace SRTP.Tour.Recognition.Dev
{
    /// <summary>
    /// 头显可行性试验（开发开关，persistentDataPath/recog_probe.flag 存在时才由 PicoRuntimeBridge 创建）：
    /// 按 CameraModel 把相机原图的中心和四角附近 5 个像素投到 3 m 处画十字（跟着头动）；
    /// 按手柄扳机保存当前帧（翻正后的 PNG）到 persistentDataPath/recog_probe/，并记下内参来源与数值。
    /// </summary>
    public sealed class AlignmentProbe : MonoBehaviour
    {
        const string Tag = "[RecogProbe]";
        const float Distance = 3f;
        const float ArmMeters = 0.05f;   // 3 m 处约 ±1°
        static readonly Vector2[] Points =
        {
            new Vector2(0.5f, 0.5f), new Vector2(0.15f, 0.15f), new Vector2(0.85f, 0.15f),
            new Vector2(0.15f, 0.85f), new Vector2(0.85f, 0.85f),
        };

        PicoVuforiaRgbaBridge bridge;
        CameraModel model;
        Transform root;
        bool wasPressed;
        bool saving;
        int saved;

        void Start()
        {
            bridge = GetComponent<PicoVuforiaRgbaBridge>();
            Debug.Log(Tag + " probe started; waiting for the capture");
        }

        void Update()
        {
            if (bridge == null) return;
            if (model == null)
            {
                if (!bridge.CaptureRunning || Camera.main == null) return;
                model = CameraModel.Load(XrCameraIdPICO.XR_CAMERA_ID_RGB_LEFT_PICO);
                Debug.Log(Tag + " camera " + model + " mainCamera near=" + Camera.main.nearClipPlane + " far=" + Camera.main.farClipPlane);
                DrawCrosses(Camera.main.transform);
            }

            bool pressed = TriggerPressed(XRNode.RightHand) || TriggerPressed(XRNode.LeftHand);
            if (pressed && !wasPressed && !saving)
            {
                saving = true;
                bridge.RequestFrame(Save);
            }
            wasPressed = pressed;
        }

        void DrawCrosses(Transform camera)
        {
            root = new GameObject("Recognition Alignment Probe").transform;
            root.SetParent(camera, false);
            var material = new Material(Shader.Find("Unlit/Color")) { color = Color.yellow };
            for (int i = 0; i < Points.Length; i++)
            {
                var pixel = new Vector2(Points[i].x * model.Width, Points[i].y * model.Height);
                Vector3 centre = model.PixelToHead(pixel, Distance);
                Vector3 right = model.Rotation * Vector3.right * ArmMeters;
                Vector3 up = model.Rotation * Vector3.up * ArmMeters;
                Line("Cross" + i + "H", centre - right, centre + right, material);
                Line("Cross" + i + "V", centre - up, centre + up, material);
                Debug.Log(Tag + " cross " + i + " pixel=" + pixel + " head=" + centre.ToString("F3"));
            }
        }

        void Line(string name, Vector3 a, Vector3 b, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.SetPosition(0, a);
            line.SetPosition(1, b);
            line.startWidth = line.endWidth = 0.006f;
            line.sharedMaterial = material;
        }

        void Save(CameraFrame frame)
        {
            try
            {
                int row = frame.Width * 4;
                var flipped = new byte[frame.Rgba.Length];
                // Texture2D 的第 0 行是最下面一行；PICO 缓冲区也是自下而上，所以直接拷贝即可得到正向 PNG。
                for (int y = 0; y < frame.Height; y++)
                {
                    int src = frame.BottomUp ? y : frame.Height - 1 - y;
                    Buffer.BlockCopy(frame.Rgba, src * row, flipped, y * row, row);
                }
                var texture = new Texture2D(frame.Width, frame.Height, TextureFormat.RGBA32, false);
                texture.LoadRawTextureData(flipped);
                texture.Apply(false);
                byte[] png = texture.EncodeToPNG();
                Destroy(texture);
                string dir = Path.Combine(Application.persistentDataPath, "recog_probe");
                Directory.CreateDirectory(dir);
                saved++;
                string path = Path.Combine(dir, "frame_" + saved + "_" + frame.CaptureTimeNs + ".png");
                File.WriteAllBytes(path, png);
                Debug.Log(Tag + " saved " + path + " " + frame.Width + "x" + frame.Height + " head=" + frame.HeadPosition.ToString("F3") +
                          " rot=" + frame.HeadRotation.eulerAngles.ToString("F1") + " " + model);
            }
            catch (Exception ex)
            {
                Debug.LogError(Tag + " save failed: " + ex);
            }
            saving = false;
        }

        static bool TriggerPressed(XRNode node)
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid) return false;
            if (device.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigger) && trigger) return true;
            return device.TryGetFeatureValue(CommonUsages.trigger, out float axis) && axis > 0.6f;
        }
    }
}
