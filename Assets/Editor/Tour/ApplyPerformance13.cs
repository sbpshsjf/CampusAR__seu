#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 13：场景内的性能优化（Edit Mode，每一步可以单独执行、可以重复执行，执行后保存场景）。
    /// 1. Directional Light 的阴影设为 None：场景里没有接收阴影的地面，所有内容都已经不投射阴影
    ///    （Play Mode 里 shadowCasters = 0；同一帧 Soft / None 两种设置的截图逐像素相同，见开发日志任务 13 记录）。
    /// 2. 还在投射阴影的渲染器一律关掉 castShadows。不动的：受保护对象（MixedRealityPlayspace、MixedRealityToolkit、Pico_Manager）
    ///    下的渲染器，以及 Vuforia 在每个 ImageTarget 下自动建的编辑器预览（ImageTargetPreviewRoot，Play Mode 里不显示）。
    /// 3. 讲解音频（Assets/Audio 下 4 段 MP3）：Vorbis + Compressed In Memory（原来是 Decompress On Load，载入后约 25 MB），
    ///    质量保持 100%，不改声道和采样率。不用 Streaming：讲解要随时拨进度、暂停继续，压缩载入的行为与原来一致。
    /// 4. 删除 7 个停用的重复目标（用户 2026-10-09 确认）：只删下面列出的路径，并逐个核对"停用、同名目标另有启用对象、没有被外部引用"。
    /// </summary>
    public static class ApplyPerformance13
    {
        public const string LightName = "Directional Light";
        public static readonly string[] ProtectedRoots = { "MixedRealityPlayspace", "MixedRealityToolkit", "Pico_Manager",
            "LeftHand UI Ray", "RightHand UI Ray" }; // 后两个是受保护的 PicoRuntimeBridge.HandRay 在 Play Mode 里建的射线（LineRenderer），不改
        public const string VuforiaPreviewRoot = "ImageTargetPreviewRoot";
        public static readonly string[] NarrationClips = { "Assets/Audio/GateIntro.MP3", "Assets/Audio/HallIntro.MP3", "Assets/Audio/MeiIntro.MP3", "Assets/Audio/QianIntro.MP3" };
        public const AudioClipLoadType NarrationLoadType = AudioClipLoadType.CompressedInMemory;

        /// <summary>任务 13 删除的停用重复目标（任务 6 起保持原样的 7 个）。</summary>
        public static readonly string[] DuplicateTargets =
        {
            "Door/ImageTarget2 (4)", "Door/ImageTarget2 (5)", "Hall/ImageTarget3 (4)", "Hall/ImageTarget3 (5)",
            "MeiAn/ImageTarget4 (4)", "MeiAn/ImageTarget4 (5)", "Qian/ImageTarget5 (5)",
        };

        [MenuItem("SRTP/性能（任务 13）/1. 灯光阴影设为 None")]
        static void LightMenu() { Run(LightShadowsNone); }

        [MenuItem("SRTP/性能（任务 13）/2. 关闭不需要的投影")]
        static void CastMenu() { Run(CastShadowsOff); }

        [MenuItem("SRTP/性能（任务 13）/3. 讲解音频导入设置")]
        static void AudioMenu() { Run(NarrationAudioImport); }

        [MenuItem("SRTP/性能（任务 13）/4. 删除 7 个停用的重复目标")]
        static void DeleteMenu() { Run(DeleteDuplicateTargets); }

        static void Run(Func<StringBuilder, bool> step)
        {
            var log = new StringBuilder();
            step(log);
            Debug.Log("[ApplyPerformance13]\n" + log);
        }

        static bool Guard(StringBuilder log)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { log.AppendLine("Play Mode 下不执行。"); return false; }
            return true;
        }

        static void Save(Scene scene, StringBuilder log)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.AppendLine("已保存场景 " + scene.path);
        }

        public static bool LightShadowsNone(StringBuilder log)
        {
            if (!Guard(log)) return false;
            var scene = SceneManager.GetActiveScene();
            var light = scene.GetRootGameObjects().Where(g => g.name == LightName).Select(g => g.GetComponent<Light>()).FirstOrDefault(l => l != null);
            if (light == null) { log.AppendLine("找不到 " + LightName); return false; }
            if (light.shadows == LightShadows.None) { log.AppendLine(LightName + " 的阴影已经是 None。"); return true; }
            Undo.RecordObject(light, "Light shadows None");
            log.AppendLine(LightName + "：阴影 " + light.shadows + " → None");
            light.shadows = LightShadows.None;
            Save(scene, log);
            return true;
        }

        /// <summary>
        /// 地标互动展品（2026-10-19，用户同意「保留阴影」）：展台舞台下的展品有意投影——只由舞台自己的主光照（只照第 29 层），
        /// 只在展台打开时显示，阴影距离临时 4 m。它们和 Assets/Tour/Exhibits 下的预制体不受「不投射阴影」规则管。
        /// </summary>
        public const string ExhibitStageRoot = "TourExhibitStage", ExhibitPrefabFolder = "Assets/Tour/Exhibits/";

        /// <summary>是否属于"不改"的渲染器：受保护对象之下，或 Vuforia 的编辑器预览，或互动展品的舞台下。</summary>
        public static bool IsExempt(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                if (p.parent == null && ProtectedRoots.Contains(p.name)) return true;
                if (p.parent == null && p.name == ExhibitStageRoot) return true;
                if (p.name == VuforiaPreviewRoot) return true;
            }
            return t.GetComponent<ObserverBehaviour>() != null;
        }

        /// <summary>场景里（含停用对象）还在投射阴影、又不在豁免范围内的渲染器。</summary>
        public static List<Renderer> CastingRenderers(Scene scene)
        {
            return scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true))
                .Where(r => r.shadowCastingMode != ShadowCastingMode.Off && !IsExempt(r.transform)).ToList();
        }

        public static bool CastShadowsOff(StringBuilder log)
        {
            if (!Guard(log)) return false;
            var scene = SceneManager.GetActiveScene();
            var casting = CastingRenderers(scene);
            foreach (var r in casting)
            {
                Undo.RecordObject(r, "Cast shadows off");
                log.AppendLine("  " + TourLandmarkRules.PathOf(r.transform) + "（" + r.GetType().Name + "）：" + r.shadowCastingMode + " → Off");
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            log.AppendLine("关闭投影 " + casting.Count + " 个渲染器。");
            // 本项目的预制体（标题牌、特效、数字人等）：只报告，不在这里改（任务 6、7、9 已经关掉）。
            var prefabs = PrefabsCasting();
            log.AppendLine("Assets/Tour 下仍投射阴影的预制体渲染器：" + (prefabs.Count == 0 ? "无" : string.Join("；", prefabs)));
            if (casting.Count > 0) Save(scene, log);
            return true;
        }

        public static List<string> PrefabsCasting()
        {
            var result = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Tour" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith(ExhibitPrefabFolder)) continue; // 互动展品有意投影（见 ExhibitStageRoot）
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) continue;
                foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
                    if (r.shadowCastingMode != ShadowCastingMode.Off) result.Add(path + ":" + r.name);
            }
            return result;
        }

        public static bool NarrationAudioImport(StringBuilder log)
        {
            if (!Guard(log)) return false;
            foreach (string path in NarrationClips)
            {
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) { log.AppendLine("找不到 " + path); continue; }
                var s = importer.defaultSampleSettings;
                if (s.loadType == NarrationLoadType && s.compressionFormat == AudioCompressionFormat.Vorbis) { log.AppendLine(path + "：已经是 " + s.loadType + " / " + s.compressionFormat); continue; }
                log.AppendLine(path + "：" + s.loadType + " / " + s.compressionFormat + " / 质量 " + s.quality + " → " + NarrationLoadType + " / Vorbis / 质量 " + s.quality);
                s.loadType = NarrationLoadType;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                importer.defaultSampleSettings = s;
                importer.SaveAndReimport();
            }
            return true;
        }

        public static bool DeleteDuplicateTargets(StringBuilder log)
        {
            if (!Guard(log)) return false;
            var scene = SceneManager.GetActiveScene();
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var enabledNames = new HashSet<string>(all.Select(t => t.GetComponent<ImageTargetBehaviour>()).Where(b => b != null && b.gameObject.activeInHierarchy && b.enabled).Select(b => b.TargetName));
            var toDelete = new List<GameObject>();
            foreach (string path in DuplicateTargets)
            {
                var matches = all.Where(t => TourLandmarkRules.PathOf(t) == path).ToList();
                if (matches.Count == 0) { log.AppendLine("  " + path + "：已经不在场景里"); continue; }
                if (matches.Count > 1) { log.AppendLine("FAIL " + path + "：有 " + matches.Count + " 个同路径对象，不删"); return false; }
                var go = matches[0].gameObject;
                var image = go.GetComponent<ImageTargetBehaviour>();
                if (image == null || go.activeSelf) { log.AppendLine("FAIL " + path + "：不是停用的 ImageTarget，不删"); return false; }
                if (!enabledNames.Contains(image.TargetName)) { log.AppendLine("FAIL " + path + "：目标 " + image.TargetName + " 没有其他启用对象，不删"); return false; }
                var incoming = IncomingReferences(all, go.transform);
                if (incoming.Count > 0) { log.AppendLine("FAIL " + path + " 被引用：" + string.Join("；", incoming)); return false; }
                log.AppendLine("  删除 " + path + "（目标 " + image.TargetName + "，" + go.GetComponentsInChildren<Transform>(true).Length + " 个对象）");
                toDelete.Add(go);
            }
            foreach (var go in toDelete) Undo.DestroyObjectImmediate(go);
            log.AppendLine("删除 " + toDelete.Count + " 个停用的重复目标。");
            if (toDelete.Count > 0) Save(scene, log);
            return true;
        }

        /// <summary>子树之外的组件对子树内对象的引用。</summary>
        public static List<string> IncomingReferences(List<Transform> all, Transform root)
        {
            var inside = new HashSet<UnityEngine.Object>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                inside.Add(t.gameObject);
                foreach (var c in t.GetComponents<Component>()) if (c != null) inside.Add(c);
            }
            var result = new List<string>();
            foreach (var t in all)
            {
                if (t == root || t.IsChildOf(root)) continue;
                foreach (var c in t.GetComponents<Component>())
                {
                    if (c == null || c is Transform) continue;
                    var so = new SerializedObject(c);
                    var it = so.GetIterator();
                    while (it.Next(true))
                        if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null && inside.Contains(it.objectReferenceValue))
                            result.Add(TourLandmarkRules.PathOf(t) + "." + c.GetType().Name + "." + it.propertyPath);
                }
            }
            return result;
        }
    }
}
#endif
