using System.Collections.Generic;
using System.IO;
using SRTP.Tour.Exhibits;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SRTP.Tour.Editor.Exhibits
{
    /// <summary>
    /// 互动展品效果图（2026-10-19）：在编辑器里用场景的环境光和 ExhibitLighting 的主光离屏渲染，
    /// 输出 DevScreenshots/互动展品/&lt;site&gt;/&lt;label&gt;_{front,45,panel}.png（1600×1000，4× MSAA）。
    /// - front：正面略俯视 10°；45：左前方 40°、俯视 22°；
    /// - panel：模拟头显：相机在原点朝 +Z，2 m 处 ExhibitLayout.PanelSize 的深蓝面板（含标题条和按钮行示意），模型按 ExhibitLayout 摆放（spec §5.2）。
    /// 临时物体都是 HideAndDontSave，渲染完删掉；场景原有平行光的 cullingMask 临时排除第 29 层，结束后还原，不标脏场景。
    /// </summary>
    public static class ExhibitPreview
    {
        public const int Width = 1600, Height = 1000;
        public static readonly Color StudioBackground = new Color(0.76f, 0.79f, 0.82f);
        public static readonly Color PassthroughBackground = new Color(0.46f, 0.48f, 0.47f);
        public static readonly Color PanelColor = new Color(0.059f, 0.118f, 0.2f);
        public static readonly Color GoldColor = new Color(0.851f, 0.643f, 0.255f);
        public static readonly Vector3 PanelCenter = new Vector3(0f, -0.1f + ExhibitLayout.PanelRaise, 2f);

        public static string Folder(string site)
        {
            return "DevScreenshots/互动展品/" + site;
        }

        /// <summary>渲染三张效果图，返回文件路径（相对项目）。root 可以是预制体资产或场景物体，不会被修改。</summary>
        public static string[] Render(GameObject root, string site, string label)
        {
            var paths = new List<string>();
            var temps = new List<Object>();
            var sceneLights = new List<KeyValuePair<Light, int>>();
            bool wasDirty = EditorSceneManager.GetActiveScene().isDirty;
            try
            {
                foreach (var light in Object.FindObjectsOfType<Light>())
                {
                    sceneLights.Add(new KeyValuePair<Light, int>(light, light.cullingMask));
                    light.cullingMask &= ~ExhibitLighting.LayerMask;
                }
                var model = Spawn(root, temps);
                var bounds = Bounds(model);
                var stage = Hidden("PreviewStage", temps);
                model.transform.SetParent(stage.transform, false);
                var keyGo = Hidden("PreviewKeyLight", temps);
                keyGo.transform.SetParent(stage.transform, false);
                keyGo.transform.localRotation = Quaternion.Euler(ExhibitLighting.KeyEuler);
                ExhibitLighting.Configure(keyGo.AddComponent<Light>());
                ExhibitLighting.Enter();

                Directory.CreateDirectory(Folder(site));
                // 展品本地 -Z 朝向观看者：舞台旋转 180° 后，从世界 -Z 看过去就是正面……这里直接让相机站在展品 -Z 一侧。
                paths.Add(Shoot(temps, Folder(site) + "/" + label + "_front.png", bounds, Quaternion.Euler(10f, 0f, 0f) * Vector3.back, 30f, StudioBackground));
                paths.Add(Shoot(temps, Folder(site) + "/" + label + "_45.png", bounds, Quaternion.Euler(22f, -40f, 0f) * Vector3.back, 30f, StudioBackground));

                // 面板图：模型放到头显里的位置（ExhibitLayout：距离 1.9 m、底座顶面比面板中心低 0.12 m、前倾 20°），背后 2 m 处深蓝面板。
                Vector3 stagePosition;
                Quaternion stageRotation;
                ExhibitLayout.Pose(Vector3.zero, PanelCenter, Vector3.up, out stagePosition, out stageRotation);
                stage.transform.SetPositionAndRotation(stagePosition, stageRotation);
                stage.transform.localScale = Vector3.one * ExhibitLayout.Scale;
                model.transform.localPosition = Vector3.zero; // 预制体约定：原点在底座顶面中心
                var panelSize = ExhibitLayout.PanelSize / 1000f;
                var panel = Quad("PreviewPanel", panelSize, PanelColor, temps);
                panel.transform.position = PanelCenter;
                var header = Quad("PreviewHeader", new Vector2(panelSize.x, 0.08f), GoldColor, temps);
                header.transform.position = PanelCenter + new Vector3(0f, panelSize.y / 2f - 0.04f, -0.001f);
                // 下部按钮行的位置示意（灰色条）：按钮在 Canvas 上，模型不能挡住它们。
                var buttons = Quad("PreviewButtons", new Vector2(0.9f, 0.076f), new Color(0.14f, 0.25f, 0.42f), temps);
                buttons.transform.position = PanelCenter + new Vector3(0f, -panelSize.y / 2f + 0.07f, -0.001f);
                paths.Add(ShootFrom(temps, Folder(site) + "/" + label + "_panel.png", Vector3.zero, Quaternion.LookRotation(PanelCenter), 40f, PassthroughBackground, ~0));
            }
            finally
            {
                ExhibitLighting.Exit();
                foreach (var pair in sceneLights) if (pair.Key != null) pair.Key.cullingMask = pair.Value;
                foreach (var o in temps) if (o != null) Object.DestroyImmediate(o);
                if (!wasDirty && EditorSceneManager.GetActiveScene().isDirty) Debug.LogWarning("[ExhibitPreview] 渲染后场景被标脏（临时物体已删除，内容没有变化）。");
            }
            return paths.ToArray();
        }

        static GameObject Hidden(string name, List<Object> temps)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            temps.Add(go);
            return go;
        }

        static GameObject Spawn(GameObject root, List<Object> temps)
        {
            var copy = Object.Instantiate(root);
            copy.hideFlags = HideFlags.HideAndDontSave;
            foreach (var t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
            copy.transform.position = Vector3.zero;
            copy.transform.rotation = Quaternion.identity;
            ExhibitLighting.SetLayerRecursively(copy);
            temps.Add(copy);
            return copy;
        }

        static Bounds Bounds(GameObject go)
        {
            var bounds = new Bounds();
            bool hasMesh = false;
            foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) continue;
                if (hasMesh) bounds.Encapsulate(renderer.bounds);
                else bounds = renderer.bounds;
                hasMesh = true;
            }
            return hasMesh ? bounds : new Bounds(go.transform.position, Vector3.one * 0.5f);
        }

        static GameObject Quad(string name, Vector2 size, Color color, List<Object> temps)
        {
            var go = Hidden(name, temps);
            var mesh = ExhibitMeshKit.Quad(size).ToMesh(name);
            mesh.hideFlags = HideFlags.HideAndDontSave;
            temps.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var material = new Material(Shader.Find("Unlit/Color")) { hideFlags = HideFlags.HideAndDontSave, color = color };
            temps.Add(material);
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            go.layer = ExhibitLighting.Layer;
            return go;
        }

        static string Shoot(List<Object> temps, string path, Bounds bounds, Vector3 direction, float fov, Color background)
        {
            float radius = bounds.extents.magnitude;
            float distance = radius / Mathf.Sin(fov * 0.5f * Mathf.Deg2Rad) * 0.92f;
            var position = bounds.center + direction.normalized * distance;
            return ShootFrom(temps, path, position, Quaternion.LookRotation(bounds.center - position), fov, background, ExhibitLighting.LayerMask);
        }

        static string ShootFrom(List<Object> temps, string path, Vector3 position, Quaternion rotation, float fov, Color background, int mask)
        {
            var go = Hidden("PreviewCamera", temps);
            go.transform.SetPositionAndRotation(position, rotation);
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.cullingMask = mask & ExhibitLighting.LayerMask;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 20f;
            cam.aspect = (float)Width / Height;
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4, hideFlags = HideFlags.HideAndDontSave };
            temps.Add(rt);
            cam.targetTexture = rt;
            cam.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
            temps.Add(tex);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            return path;
        }
    }
}
