#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SRTP.Tour.Cinema;
using SRTP.Tour.Dev;
using SRTP.Tour.Editor.Cinema;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.Video;
using Vuforia;
using Image = UnityEngine.UI.Image;
using Object = UnityEngine.Object;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 10 的一键回归检查（VR 影院放映厅升级）：
    /// - 静态：图册资源与照片（每个地标 3～6 张、字段齐全、导入设置最大 4096 且 1:1 保留源文件像素分辨率、无 Android 覆盖）、
    ///   3 段视频（≤ 30 MB、H.264、≥ 720p 原生尺寸）、全部文字不缺字、3D 影厅舞台 TourCinemaStage（默认停用、16:9 巨幕、不投阴影）、
    ///   前排悬浮播控台位于巨幕下沿以下、单 Canvas、没有滚动 / 拖动控件、按钮平贴且 ≥ 160×64、装饰图形不接收射线、
    ///   提示条的位置、VideoPlayer 不再引用 RenderTexture 资源且关掉 playOnAwake、导航栏「影像」入口的配置。
    /// - Play Mode：3 段视频在影院巨幕上播放（原生 RenderTexture 直出、画面有内容、帧号前进），关闭后退出影院、RenderTexture 已释放；
    ///   播放 / 暂停 / 继续 / 重播和进度；统一左右切换（视频 ⇄ 图册第 1..N 张连续切换）；空间锁定与「回正视角」；
    ///   打开视频暂停讲解、关闭后「继续讲解」提示条的 6 种情形；大门只有图册、不打断讲解；4 个地标的图册逐张翻页；
    ///   反复开关 10 次贴图内存不持续增长；面板开着时换地标；可点击性。
    /// </summary>
    static class TourTask10Checks
    {
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        const long MaxVideoBytes = 30L * 1024 * 1024;
        const int Cycles = 10;
        const float MaxTextureGrowthMB = 2f;

        static readonly string[,] Targets = { { "seu_door_01", "door8" }, { "seu_dlt_01", "hall11" }, { "seu_mei_01", "mei11" }, { "seu_qian_01", "qian11" } };
        static readonly string[] VideoLocations = { "seu_dlt_01", "seu_mei_01", "seu_qian_01" };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务10 影像与图册", Run);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务10 " + title, problems);
        }

        static void Click(Button button)
        {
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current) { pointerId = UIFeedback.RightPointerId }, ExecuteEvents.pointerClickHandler);
        }

        static void Set(ObserverBehaviour observer, Status status)
        {
            TourTargetSimulator.SetStatus(observer, status, SimDistance, SimWidth);
        }

        static string NameOf(string locationId)
        {
            var landmark = TourLandmarkRules.Landmarks.FirstOrDefault(l => l.LocationId == locationId);
            return landmark != null ? landmark.LandmarkName : locationId;
        }

        static int LiveTextures()
        {
            return Resources.FindObjectsOfTypeAll<RenderTexture>().Count(t => t != null && t.name == MediaPanel.TextureName);
        }

        static Rect CanvasRect(Canvas canvas, RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var a = canvas.transform.InverseTransformPoint(corners[0]);
            var b = canvas.transform.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/影像与图册检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourTask10Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            var body = theme != null ? theme.bodyFont : null;
            var title = theme != null && theme.titleFont != null ? theme.titleFont : body;

            // 1. 图册资源：固定路径、能用 Resources 读到；4 个地标各 3～6 张，字段齐全，照片文件都在
            var problems = new List<string>();
            var bank = Resources.Load<GalleryBank>(GalleryBank.ResourcePath);
            var asset = AssetDatabase.LoadAssetAtPath<GalleryBank>(ApplyMediaPanel.BankPath);
            if (asset == null) problems.Add("没有 " + ApplyMediaPanel.BankPath);
            if (bank == null || bank != asset) problems.Add("Resources.Load(\"" + GalleryBank.ResourcePath + "\") 没有读到这个资源");
            lines.Add(Line(problems.Count == 0, "图册资源 " + ApplyMediaPanel.BankPath + " 能用 Resources 读取", problems));
            if (bank == null) return lines;

            var photoPaths = new List<string>();
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                problems = new List<string>();
                var album = bank.Find(landmark.LocationId);
                int count = 0, historic = 0;
                if (album == null) problems.Add("没有图册");
                else
                {
                    count = album.photos.Count;
                    if (album.landmarkName != landmark.LandmarkName) problems.Add("地标名=" + album.landmarkName);
                    if (count < GalleryBank.MinPhotos || count > GalleryBank.MaxPhotos) problems.Add(count + " 张，应为 " + GalleryBank.MinPhotos + "～" + GalleryBank.MaxPhotos + " 张");
                    string folder = ApplyMediaPanel.GalleryRoot + "/" + landmark.LocationId;
                    var files = AssetDatabase.FindAssets("t:Texture2D", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).ToList();
                    if (files.Count != count) problems.Add(folder + " 里有 " + files.Count + " 张贴图，图册登记 " + count + " 张");
                    for (int i = 0; i < album.photos.Count; i++)
                    {
                        var p = album.photos[i];
                        string at = "第 " + (i + 1) + " 张";
                        if (p == null) { problems.Add(at + "为空"); continue; }
                        if (p.historic) historic++;
                        var texture = Resources.Load<Texture2D>(GalleryBank.PhotoPath(album.locationId, p));
                        if (texture == null) problems.Add(at + "读不到 " + GalleryBank.PhotoPath(album.locationId, p));
                        else photoPaths.Add(AssetDatabase.GetAssetPath(texture));
                        if (string.IsNullOrWhiteSpace(p.year)) problems.Add(at + "没有年代");
                        if (string.IsNullOrWhiteSpace(p.caption)) problems.Add(at + "没有说明");
                        if (string.IsNullOrWhiteSpace(p.source)) problems.Add(at + "没有出处（不明时写「待补充」）");
                        if (string.IsNullOrWhiteSpace(p.originalFile)) problems.Add(at + "没有登记原文件名");
                    }
                    if (historic == 0 || historic == count) problems.Add("没有同时包含旧照和现貌（昔 " + historic + " 张）");
                }
                lines.Add(Line(problems.Count == 0, "图册 " + landmark.LandmarkName + "：" + count + " 张（昔 " + historic + "、今 " + (count - historic) + "），年代、说明、出处齐全", problems));
            }

            // 2. 照片的导入设置：最大 4096、1:1 保留源文件原始像素分辨率不降采样、aniso >= 8、没有改 Android 平台设置
            problems = new List<string>();
            foreach (string path in photoPaths)
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (importer == null || texture == null) { problems.Add(path + " 不是贴图"); continue; }
                if (importer.maxTextureSize != ApplyMediaPanel.MaxPhotoSize) problems.Add(path + " 最大尺寸 " + importer.maxTextureSize);
                int srcW, srcH;
                importer.GetSourceTextureWidthAndHeight(out srcW, out srcH);
                int expectedW = Mathf.Min(srcW, ApplyMediaPanel.MaxPhotoSize);
                int expectedH = Mathf.Min(srcH, ApplyMediaPanel.MaxPhotoSize);
                if (texture.width != expectedW || texture.height != expectedH)
                    problems.Add(path + " 分辨率被降低：导入后 " + texture.width + "×" + texture.height + "，源文件 " + srcW + "×" + srcH);
                if (importer.anisoLevel < 8) problems.Add(path + " anisoLevel=" + importer.anisoLevel);
                if (importer.GetPlatformTextureSettings("Android").overridden) problems.Add(path + " 改了 Android 平台设置");
                if (importer.npotScale != TextureImporterNPOTScale.None) problems.Add(path + " 被缩放到 2 的幂，比例会变");
                if (importer.isReadable) problems.Add(path + " 开了 Read/Write");
            }
            lines.Add(Line(problems.Count == 0 && photoPaths.Count > 0, "照片导入设置：" + photoPaths.Count + " 张最大 " + ApplyMediaPanel.MaxPhotoSize + "、1:1 保留原图分辨率、aniso≥8、没有改 Android 平台设置", problems));

            // 3. 视频：大门没有，其余 3 个地标各 1 段，≤ 30 MB、H.264、原生分辨率 ≥ 1280×720
            problems = new List<string>();
            var clips = new Dictionary<string, VideoClip>();
            foreach (var narration in Object.FindObjectsOfType<LandmarkNarration>(true))
            {
                if (narration == null || string.IsNullOrEmpty(narration.locationId)) continue;
                VideoClip known;
                if (clips.TryGetValue(narration.locationId, out known))
                {
                    if (known != narration.videoClip) problems.Add(narration.locationId + " 的各个对象视频不一致");
                }
                else clips[narration.locationId] = narration.videoClip;
            }
            var details = new List<string>();
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                VideoClip clip;
                clips.TryGetValue(landmark.LocationId, out clip);
                bool expected = VideoLocations.Contains(landmark.LocationId);
                if (!expected)
                {
                    if (clip != null) problems.Add(landmark.LandmarkName + " 不应有视频");
                    continue;
                }
                if (clip == null) { problems.Add(landmark.LandmarkName + " 没有视频"); continue; }
                string path = AssetDatabase.GetAssetPath(clip);
                long bytes = new FileInfo(path).Length;
                if (bytes > MaxVideoBytes) problems.Add(path + " " + (bytes / 1048576f).ToString("0.0") + " MB");
                if (clip.width < 1280 || clip.height < 720) problems.Add(path + " " + clip.width + "×" + clip.height + "，低于 720p");
                if (!IsH264(path)) problems.Add(path + " 不是 H.264（avc1）");
                details.Add(Path.GetFileName(path) + " " + (bytes / 1048576f).ToString("0.0") + " MB " + clip.width + "×" + clip.height + " " + clip.length.ToString("0.0") + " s");
            }
            lines.Add(Line(problems.Count == 0 && details.Count == 3, "视频 3 段，≤ 30 MB、H.264、原生高清：" + string.Join("；", details), problems));

            // 4. 缺字：图册文字（正文字体 Full）、标题和昔 / 今（标题字体）、面板和提示条上的固定文字
            problems = new List<string>();
            var media = Object.FindObjectOfType<MediaPanel>(true);
            var gallery = Object.FindObjectOfType<GalleryView>(true);
            if (body == null || title == null) problems.Add("主题字体缺失");
            else
            {
                var bodyTexts = new List<string>();
                var titleTexts = new List<string>();
                foreach (var album in bank.albums)
                {
                    foreach (var p in album.photos)
                        bodyTexts.AddRange(new[] { p.year, p.note, p.caption, (gallery != null ? gallery.sourcePrefix : "出处：") + p.source });
                    if (media != null)
                    {
                        titleTexts.Add(album.landmarkName + " · " + media.videoTitle);
                        titleTexts.Add(album.landmarkName + " · " + media.galleryTitle);
                    }
                }
                if (gallery != null) { titleTexts.Add(gallery.historicLabel); titleTexts.Add(gallery.modernLabel); bodyTexts.Add(gallery.emptyMessage); }
                if (media != null) bodyTexts.AddRange(new[] { media.loadingText, media.idleText, media.playText, media.pauseText, media.resumeText, "上一个", "下一个", "回正视角", "退出影院", "0123456789:/ " });
                foreach (string text in bodyTexts.Where(t => !string.IsNullOrEmpty(t)).Distinct())
                {
                    uint[] missing;
                    if (!body.HasCharacters(text, out missing)) problems.Add("正文字体缺「" + Chars(missing) + "」：" + text);
                }
                foreach (string text in titleTexts.Where(t => !string.IsNullOrEmpty(t)).Distinct())
                {
                    uint[] missing;
                    if (!title.HasCharacters(text, out missing)) problems.Add("标题字体缺「" + Chars(missing) + "」：" + text);
                }
                var roots = new List<Transform>();
                if (media != null) roots.Add(media.transform);
                var prompt = Object.FindObjectOfType<NarrationResumePrompt>(true);
                if (prompt != null) roots.Add(prompt.transform);
                foreach (var root in roots)
                    foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                    {
                        uint[] missing;
                        if (text.font != null && !string.IsNullOrEmpty(text.text) && !text.font.HasCharacters(text.text, out missing))
                            problems.Add(text.name + " 缺「" + Chars(missing) + "」");
                    }
            }
            lines.Add(Line(problems.Count == 0, "影像放映厅播控台、图册和提示条的文字不缺字", problems));

            // 5. 影院舞台与播控台布局：TourCinemaStage 默认停用、16:9 巨幕、不投阴影；播控台 1360×396、单 Canvas、按钮平贴 ≥ 160×64、装饰不接收射线
            problems = new List<string>();
            var canvases = Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) problems.Add("Canvas 数量 " + canvases.Length);
            var stage = Object.FindObjectsOfType<CinemaStage>(true).FirstOrDefault();
            if (stage == null) problems.Add("没有 TourCinemaStage（CinemaStage）");
            else
            {
                if (stage.gameObject.activeSelf) problems.Add("TourCinemaStage 在场景中应默认停用（打开影像才激活）");
                if (stage.hallRenderer == null || stage.screenRenderer == null) problems.Add("CinemaStage 缺少 hallRenderer 或 screenRenderer");
                else
                {
                    var sf = stage.screenRenderer.GetComponent<MeshFilter>();
                    if (sf == null || sf.sharedMesh == null) problems.Add("巨幕缺少 Mesh");
                    else
                    {
                        var b = sf.sharedMesh.bounds.size;
                        if (Mathf.Abs(b.x - CinemaStage.ScreenChordWidth) > 0.08f || Mathf.Abs(b.y - CinemaStage.ScreenHeight) > 0.05f)
                            problems.Add("巨幕包络尺寸 " + b + " 不等于弧幕弦宽 " + CinemaStage.ScreenChordWidth.ToString("0.00") + "×" + CinemaStage.ScreenHeight);
                    }
                    foreach (var r in stage.GetComponentsInChildren<Renderer>(true))
                        if (r.shadowCastingMode != ShadowCastingMode.Off || r.receiveShadows)
                            problems.Add(r.name + " 开启了阴影");
                }
            }
            if (media == null) problems.Add("没有 MediaPanel");
            else
            {
                var panelRect = (RectTransform)media.transform;
                var size = panelRect.rect.size;
                if (Mathf.Abs(size.x - ApplyMediaPanel.PanelSize.x) > 0.5f || Mathf.Abs(size.y - ApplyMediaPanel.PanelSize.y) > 0.5f)
                    problems.Add("播控台尺寸 " + size + " 应为 " + ApplyMediaPanel.PanelSize);
                if (media.cinemaStage != stage) problems.Add("MediaPanel.cinemaStage 未接线");
                if (media.prevItemButton == null || media.nextItemButton == null || media.recenterButton == null)
                    problems.Add("MediaPanel 缺少上一个 / 下一个 / 回正视角按钮引用");
                var roots = new List<Transform> { media.transform };
                var prompt = Object.FindObjectOfType<NarrationResumePrompt>(true);
                if (prompt != null) roots.Add(prompt.transform); else problems.Add("没有 NarrationResumePrompt");
                foreach (var root in roots)
                {
                    foreach (var forbidden in root.GetComponentsInChildren<Component>(true).Where(x => x is Canvas || x is ScrollRect || x is Slider || x is Scrollbar || x is Dropdown || x is TMP_Dropdown || x is InputField || x is TMP_InputField))
                        problems.Add(forbidden.name + " 有 " + forbidden.GetType().Name);
                    foreach (var button in root.GetComponentsInChildren<Button>(true))
                    {
                        if (!button.gameObject.activeSelf && (button.name == "GalleryPrevButton" || button.name == "GalleryNextButton")) continue;
                        for (var t = button.transform; t != null && t != canvases[0].transform; t = t.parent)
                        {
                            if (t.localRotation != Quaternion.identity || Mathf.Abs(t.localPosition.z) > 0.001f) { problems.Add(button.name + " 或其上级 " + t.name + " 旋转或 z ≠ 0"); break; }
                        }
                        var r = ((RectTransform)button.transform).rect.size;
                        if (r.x < 160f - 0.5f || r.y < 64f - 0.5f) problems.Add(button.name + " " + r + " 小于 160×64");
                    }
                    var targets = new HashSet<Graphic>(root.GetComponentsInChildren<Selectable>(true).Where(s => s.targetGraphic != null).Select(s => s.targetGraphic));
                    var panelGraphic = PanelGraphic(media);
                    foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
                        if (graphic.raycastTarget && !targets.Contains(graphic) && graphic != panelGraphic) problems.Add(graphic.name + " 是装饰却接收射线");
                }
                if (PanelGraphic(media) == null || !PanelGraphic(media).raycastTarget) problems.Add("播控台底图不接收射线");
            }
            lines.Add(Line(problems.Count == 0, "影厅与播控台布局：" + CinemaStage.ScreenWidth.ToString("0.00") + "×" + CinemaStage.ScreenHeight.ToString("0.00") + " m 巨幕（16:9）、播控台 1360×396、单 Canvas、按钮平贴 ≥ 160×64、装饰不接收射线", problems));

            // 6. 位置：播控台完全位于巨幕下沿（Canvas y ≈ -428）以下且在 50° 视场（-932）以内；提示条不压提示文字和导航栏
            problems = new List<string>();
            var canvas = canvases.Length > 0 ? canvases[0] : null;
            var promptComponent = Object.FindObjectOfType<NarrationResumePrompt>(true);
            if (canvas != null && media != null && promptComponent != null && promptComponent.card != null)
            {
                var panel = CanvasRect(canvas, (RectTransform)media.transform);
                var card = CanvasRect(canvas, (RectTransform)promptComponent.card.transform);
                float screenBottomCanvasY = 2000f * (CinemaStage.ScreenCenterY - CinemaStage.ScreenHeight * 0.5f) / CinemaStage.ScreenDistance;
                if (panel.yMax > screenBottomCanvasY + 0.5f)
                    problems.Add("播控台上沿 y=" + panel.yMax.ToString("0") + " 遮挡巨幕下沿 " + screenBottomCanvasY.ToString("0"));
                if (panel.yMin < -900f)
                    problems.Add("播控台下沿 y=" + panel.yMin.ToString("0") + " 过低");
                foreach (var name in new[] { "HintText", "BottomNav" })
                {
                    var other = canvas.transform.Find(name) as RectTransform;
                    if (other != null && card.Overlaps(CanvasRect(canvas, other))) problems.Add("提示条压住 " + name);
                }
                if (card.yMax > -350f) problems.Add("提示条上沿 y=" + card.yMax.ToString("0") + "，进了视野中心 ±350");
                lines.Add(Line(problems.Count == 0, "位置：播控台 y " + panel.yMin.ToString("0") + "～" + panel.yMax.ToString("0") + "（不遮挡巨幕下沿 " + screenBottomCanvasY.ToString("0") + "），提示条 y " + card.yMin.ToString("0") + "～" + card.yMax.ToString("0"), problems));
            }
            else lines.Add(Line(false, "位置", new[] { "缺少 Canvas / MediaPanel / 提示条" }));

            // 7. VideoPlayer 和入口
            problems = new List<string>();
            var player = media != null && media.mediaEntry != null ? media.mediaEntry.videoPlayer : null;
            if (player == null) problems.Add("MediaPanel 没有接到 PlayMediaEntry 的 VideoPlayer");
            else
            {
                if (player.renderMode != VideoRenderMode.RenderTexture) problems.Add("renderMode=" + player.renderMode);
                if (player.targetTexture != null) problems.Add("场景里仍然引用 " + player.targetTexture.name);
                if (player.playOnAwake) problems.Add("playOnAwake 开着：Stop 后改 targetTexture 会自己从头播放");
            }
            if (media != null && media.videoImage != null && media.videoImage.texture != null) problems.Add("RawImage 在场景里引用了 " + media.videoImage.texture.name);
            if (stage != null && stage.screenRenderer != null && stage.screenRenderer.sharedMaterial != null && stage.screenRenderer.sharedMaterial.mainTexture != null)
                problems.Add("巨幕材质在场景里引用了贴图 " + stage.screenRenderer.sharedMaterial.mainTexture.name);
            if (AssetDatabase.LoadAssetAtPath<RenderTexture>("Assets/NewRenderTexture1.renderTexture") == null) problems.Add("Assets/NewRenderTexture1.renderTexture 被删除了（应保留）");
            var manager = Object.FindObjectOfType<PanelManager>(true);
            var entry = manager != null ? manager.entries.FirstOrDefault(e => e.id == PanelManager.MediaId) : null;
            if (entry == null) problems.Add("PanelManager 没有影像入口");
            else
            {
                if (entry.availability != PanelManager.Availability.NeedsLocation) problems.Add("可用条件=" + entry.availability);
                if (media != null && entry.panel != media.gameObject) problems.Add("入口面板不是 VideoPanel");
                if (entry.openButton != null) problems.Add("openButton 应为空（由 PanelManager 直接打开）");
                bool closeVideo = entry.closeButton != null && Enumerable.Range(0, entry.closeButton.onClick.GetPersistentEventCount())
                    .Any(i => entry.closeButton.onClick.GetPersistentTarget(i) is PlayMediaEntry && entry.closeButton.onClick.GetPersistentMethodName(i) == "CloseVideo");
                if (!closeVideo) problems.Add("关闭按钮没有调用 PlayMediaEntry.CloseVideo");
            }
            lines.Add(Line(problems.Count == 0, "VideoPlayer 运行时才接 RenderTexture、playOnAwake 关闭；「影像」识别到地标即可用，退出仍走 PlayMediaEntry.CloseVideo", problems));
            return lines;
        }

        static Graphic PanelGraphic(MediaPanel media)
        {
            return media != null ? media.GetComponent<Graphic>() : null;
        }

        static string Chars(uint[] codes)
        {
            if (codes == null) return "";
            var sb = new StringBuilder();
            foreach (uint code in codes) sb.Append(char.ConvertFromUtf32((int)code));
            return sb.ToString();
        }

        static bool IsH264(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                var buffer = new byte[Math.Min(stream.Length, 4 * 1024 * 1024)];
                int read = stream.Read(buffer, 0, buffer.Length);
                for (int i = 0; i + 4 <= read; i++)
                    if (buffer[i] == 'a' && buffer[i + 1] == 'v' && buffer[i + 2] == 'c' && buffer[i + 3] == '1') return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Play Mode

        sealed class Context
        {
            public PanelManager Manager;
            public TourProgress Progress;
            public MediaPanel Media;
            public CinemaStage Stage;
            public NarrationResumePrompt Prompt;
            public GalleryBank Bank;
            public Canvas Canvas;
            public Button Nav;
            public Button NarrationNav;
            public Button Close;
            public Dictionary<string, ObserverBehaviour> Targets = new Dictionary<string, ObserverBehaviour>();
        }

        static Context Find(List<string> report)
        {
            var observers = TourTargetSimulator.EnabledObservers();
            var c = new Context
            {
                Manager = PanelManager.Instance,
                Progress = TourProgress.Instance,
                Media = Object.FindObjectOfType<MediaPanel>(true),
                Stage = Object.FindObjectsOfType<CinemaStage>(true).FirstOrDefault(),
                Prompt = Object.FindObjectOfType<NarrationResumePrompt>(true),
                Bank = GalleryBank.Load(),
                Canvas = Object.FindObjectOfType<Canvas>(),
            };
            for (int i = 0; i < Targets.GetLength(0); i++)
            {
                var observer = observers.FirstOrDefault(o => o.TargetName == Targets[i, 1]);
                if (observer != null) c.Targets[Targets[i, 0]] = observer;
            }
            if (c.Manager != null)
            {
                var entry = c.Manager.entries.FirstOrDefault(e => e.id == PanelManager.MediaId);
                c.Nav = entry != null ? entry.navButton : null;
                c.Close = entry != null ? entry.closeButton : null;
                var narration = c.Manager.entries.FirstOrDefault(e => e.id == PanelManager.NarrationId);
                c.NarrationNav = narration != null ? narration.navButton : null;
            }
            bool ok = c.Manager != null && c.Progress != null && c.Media != null && c.Stage != null && c.Prompt != null && c.Bank != null && c.Canvas != null
                && c.Nav != null && c.Close != null && c.NarrationNav != null && c.Targets.Count == 4;
            if (c.Media != null && (c.Media.mediaEntry == null || c.Media.mediaEntry.videoPlayer == null)) ok = false;
            if (!ok) report.Add(Line(false, "Play Mode 对象", new[] { "缺少 PanelManager / TourProgress / MediaPanel / CinemaStage / 提示条 / 图册 / 导航按钮 / VideoPlayer / 4 个地标的目标" }));
            return ok ? c : null;
        }

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticChecks());
            var c = Find(report);
            if (c == null) yield break;

            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            foreach (var observer in c.Targets.Values) Set(observer, Status.NO_POSE);
            c.Manager.CloseCurrent();
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            yield return TourEditorRegression.Seconds(0.5);
            string snapshot = JsonUtility.ToJson(c.Progress.Data);

            try
            {
                var steps = Videos(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = CinemaFeatures(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = ResumePrompt(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Galleries(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = SwitchLandmark(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = OpenCloseCycles(c, report);
                while (steps.MoveNext()) yield return steps.Current;
            }
            finally
            {
                if (c.Stage != null) c.Stage.HeadOverride = null;
                c.Manager.CloseCurrent();
                if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
                c.Prompt.Cancel();
                foreach (var observer in c.Targets.Values) Set(observer, Status.NO_POSE);
                File.WriteAllText(TourProgress.FilePath, snapshot);
                c.Progress.Load();
                TourProgress.SuppressPopups = suppressed;
            }
            report.Add(Line(JsonUtility.ToJson(c.Progress.Data) == snapshot, "检查结束后还原游览进度"));
        }

        static IEnumerator OpenVideo(Context c, double timeout = 10)
        {
            Click(c.Nav);
            double end = EditorApplication.timeSinceStartup + timeout;
            while (EditorApplication.timeSinceStartup < end)
            {
                yield return TourEditorRegression.Frames(1);
                var player = c.Media.Player;
                if (c.Media.State == MediaPanel.VideoState.Playing && player != null && player.time > 0.3) break;
            }
        }

        // ---- 3 段视频：影院激活、巨幕直出、画面、控制、退出后恢复 AR 并释放

        static IEnumerator Videos(Context c, List<string> report)
        {
            bool first = true;
            foreach (string loc in VideoLocations)
            {
                var observer = c.Targets[loc];
                string name = NameOf(loc);
                Set(observer, Status.TRACKED);
                yield return TourEditorRegression.Seconds(0.5);
                var problems = new List<string>();
                if (LiveTextures() != 0) problems.Add("打开之前已经有 " + MediaPanel.TextureName);
                int creates = MediaPanel.TextureCreateTotal, releases = MediaPanel.TextureReleaseTotal;

                var steps = OpenVideo(c);
                while (steps.MoveNext()) yield return steps.Current;
                var media = c.Media;
                var stage = c.Stage;
                var player = media.Player;
                var rt = media.Texture;
                float luminance = 0f;
                if (c.Manager.CurrentId != PanelManager.MediaId) problems.Add("影像面板没有打开");
                if (!stage.Active || !stage.gameObject.activeInHierarchy) problems.Add("3D 影院舞台没有激活");
                if (!LandmarkTitleCard.SuppressedByCinema || !AvatarPresenter.SuppressedByCinema) problems.Add("进入影院后没有隐藏 AR 标题牌或数字人");
                if (media.CurrentPage != MediaPanel.Page.Video) problems.Add("没有进视频页：" + media.CurrentPage);
                if (media.State != MediaPanel.VideoState.Playing) problems.Add("10 s 内没有开始播放，状态=" + media.State);
                if (!media.tabs.activeSelf || media.headerIcon.gameObject.activeSelf) problems.Add("有视频时应显示「视频 / 图册」标签");
                if (media.titleText.text != name + " · " + media.videoTitle) problems.Add("标题=" + media.titleText.text);
                if (rt == null || !rt.IsCreated()) problems.Add("没有创建 RenderTexture");
                else
                {
                    if (player.targetTexture != rt) problems.Add("VideoPlayer 没有渲染到它");
                    if (!stage.ScreenActive || stage.CurrentTexture != rt) problems.Add("影院巨幕没有显示视频 RenderTexture");
                    if (media.videoImage.enabled) problems.Add("巨幕模式下播控台上的旧 RawImage 不应启用");
                    if (rt.width != (int)media.Clip.width || rt.height != (int)media.Clip.height) problems.Add("尺寸 " + rt.width + "×" + rt.height + " 与视频原生分辨率不同");
                    luminance = MeanLuminance(rt);
                    if (luminance < 0.02f) problems.Add("画面几乎全黑（平均亮度 " + luminance.ToString("0.000") + "）");
                    long frame = player.frame;
                    yield return TourEditorRegression.Seconds(0.4);
                    if (player.frame <= frame) problems.Add("帧号没有前进：" + frame + " → " + player.frame);
                }
                if (MediaPanel.TextureCreateTotal != creates + 1) problems.Add("创建 RenderTexture " + (MediaPanel.TextureCreateTotal - creates) + " 次");
                report.Add(Line(problems.Count == 0, "影院巨幕视频播放（" + name + "，" + (media.Clip != null ? media.Clip.name : "无") + "）：原生 RenderTexture "
                    + (rt != null ? rt.width + "×" + rt.height : "无") + "，画面平均亮度 " + luminance.ToString("0.00") + "，帧号前进", problems));

                if (first)
                {
                    var controls = Controls(c, report);
                    while (controls.MoveNext()) yield return controls.Current;
                    TourEditorRegression.PanelShot("98_任务10_视频_" + name);
                }
                report.AddRange(TourEditorRegression.CheckButtons("任务10 影像-视频（" + name + "）", media.transform));

                problems = new List<string>();
                Click(c.Close);
                yield return TourEditorRegression.Frames(3);
                if (media.gameObject.activeSelf) problems.Add("播控台没有关上");
                if (stage.Active || stage.gameObject.activeSelf) problems.Add("退出影院后 3D 影厅没有停用");
                if (stage.CurrentTexture != null || stage.ScreenActive) problems.Add("退出影院后巨幕还持有贴图");
                if (LandmarkTitleCard.SuppressedByCinema || AvatarPresenter.SuppressedByCinema) problems.Add("退出影院后没有恢复 AR 标题牌或数字人");
                if (media.Texture != null) problems.Add("MediaPanel 还拿着 RenderTexture");
                if (player.targetTexture != null) problems.Add("VideoPlayer 还引用 " + player.targetTexture.name);
                if (media.videoImage.texture != null) problems.Add("RawImage 还引用贴图");
                if (rt != null) problems.Add("RenderTexture 没有被销毁");
                if (LiveTextures() != 0) problems.Add("还有 " + LiveTextures() + " 个 " + MediaPanel.TextureName);
                if (MediaPanel.TextureReleaseTotal != releases + 1) problems.Add("释放 " + (MediaPanel.TextureReleaseTotal - releases) + " 次");
                yield return TourEditorRegression.Seconds(1.5);
                if (player.isPlaying) problems.Add("关闭 1.5 s 后视频还在播放（后台出声），time=" + player.time.ToString("0.0"));
                report.Add(Line(problems.Count == 0, "退出影院后恢复 AR 且 RenderTexture 已释放（" + name + "）：巨幕与 VideoPlayer 不再引用，视频没有在后台接着播", problems));

                Set(observer, Status.NO_POSE);
                yield return TourEditorRegression.Seconds(0.3);
                first = false;
            }
        }

        // ---- 统一左右切换（视频 ⇄ 图册）与空间锁定 / 回正视角

        static IEnumerator CinemaFeatures(Context c, List<string> report)
        {
            var hall = c.Targets["seu_dlt_01"];
            var media = c.Media;
            var stage = c.Stage;
            Set(hall, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);

            var problems = new List<string>();
            stage.HeadOverride = new Pose(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(0f, 10f, 0f));
            var steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;

            // 1. 视频态下：「上一个」禁用，「下一个」可用 -> 点「下一个」暂停视频并切到图册第 1 张
            if (media.prevItemButton.interactable) problems.Add("视频页「上一个」应禁用");
            if (!media.nextItemButton.interactable) problems.Add("视频页「下一个」应可用（后面有图册照片）");
            Click(media.nextItemButton);
            yield return TourEditorRegression.Frames(3);
            if (media.CurrentPage != MediaPanel.Page.Gallery || media.gallery.PageIndex != 0)
                problems.Add("在视频页点「下一个」后没有切到图册第 1 张：page=" + media.CurrentPage + " idx=" + media.gallery.PageIndex);
            if (media.Player != null && media.Player.isPlaying) problems.Add("切到图册第 1 张后视频没有暂停");
            if (!media.prevItemButton.interactable) problems.Add("有视频的地标在图册第 1 张时「上一个」应可用（可回视频）");

            // 2. 在图册第 1 张点「上一个」 -> 切回视频页
            Click(media.prevItemButton);
            yield return TourEditorRegression.Frames(3);
            if (media.CurrentPage != MediaPanel.Page.Video) problems.Add("在图册第 1 张点「上一个」后没有回到视频页：" + media.CurrentPage);

            // 3. 空间锁定与「回正视角」：头向右转 35° 时影厅相对相机向左转 35°（锁定在原世界方向），点「回正视角」后重新正对相机
            stage.HeadOverride = new Pose(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(0f, 45f, 0f));
            yield return TourEditorRegression.Frames(2);
            float yawOffset = Mathf.Abs(Mathf.DeltaAngle(stage.transform.localEulerAngles.y, -35f));
            if (yawOffset > 1.5f) problems.Add("转头 35° 后影厅没有保持空间锁定：localY=" + stage.transform.localEulerAngles.y.ToString("0.0"));

            int beforeRecenter = stage.RecenterCount;
            Click(media.recenterButton);
            yield return TourEditorRegression.Frames(2);
            if (stage.RecenterCount != beforeRecenter + 1) problems.Add("点「回正视角」计数未增加");
            float afterAngle = Mathf.Abs(Mathf.DeltaAngle(stage.transform.localEulerAngles.y, 0f));
            if (afterAngle > 1.0f) problems.Add("点「回正视角」后巨幕没有回到正前方：localY=" + stage.transform.localEulerAngles.y.ToString("0.0"));

            stage.HeadOverride = null;
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            Set(hall, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(0.3);

            report.Add(Line(problems.Count == 0, "影院交互：视频 ⇄ 图册「上一个 / 下一个」连续切换；转头空间锁定与「回正视角」对齐正前方", problems));
        }

        static IEnumerator Controls(Context c, List<string> report)
        {
            var media = c.Media;
            var player = media.Player;
            var problems = new List<string>();
            yield return TourEditorRegression.Seconds(0.8);
            if (media.Progress <= 0f) problems.Add("播放中进度条没有动");
            string total = ":" + ((int)media.Clip.length % 60).ToString("00");
            if (!media.timeText.text.EndsWith(total)) problems.Add("时间=" + media.timeText.text);
            if (media.playLabel.text != media.pauseText) problems.Add("播放中按钮文字=" + media.playLabel.text);

            Click(media.playButton); // 暂停
            yield return TourEditorRegression.Frames(3);
            double pausedAt = player.time;
            float progress = media.Progress;
            if (media.State != MediaPanel.VideoState.Paused) problems.Add("点「暂停」后状态=" + media.State);
            if (media.playLabel.text != media.resumeText) problems.Add("暂停后按钮文字=" + media.playLabel.text);
            yield return TourEditorRegression.Seconds(0.5);
            if (Math.Abs(player.time - pausedAt) > 0.05) problems.Add("暂停后时间还在走：" + pausedAt.ToString("0.00") + " → " + player.time.ToString("0.00"));
            if (!Mathf.Approximately(progress, media.Progress)) problems.Add("暂停后进度条还在动");

            Click(media.playButton); // 继续
            yield return TourEditorRegression.Seconds(0.6);
            if (media.State != MediaPanel.VideoState.Playing) problems.Add("点「继续」后状态=" + media.State);
            if (player.time <= pausedAt) problems.Add("继续后时间没有往前走");

            Click(media.replayButton); // 重播
            double end = EditorApplication.timeSinceStartup + 6;
            while (EditorApplication.timeSinceStartup < end && !(media.State == MediaPanel.VideoState.Playing && player.time > 0.2)) yield return TourEditorRegression.Frames(1);
            if (media.State != MediaPanel.VideoState.Playing) problems.Add("重播后状态=" + media.State);
            if (player.time > 1.5) problems.Add("重播没有回到开头：time=" + player.time.ToString("0.0"));
            report.Add(Line(problems.Count == 0, "视频控制：进度条和时间随播放更新、「暂停」后时间和进度停住、「继续」接着播、「重播」回到开头", problems));
        }

        static float MeanLuminance(RenderTexture source)
        {
            var small = RenderTexture.GetTemporary(64, 36, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(source, small);
            var previous = RenderTexture.active;
            RenderTexture.active = small;
            var texture = new Texture2D(64, 36, TextureFormat.RGBA32, false, true);
            texture.ReadPixels(new Rect(0, 0, 64, 36), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(small);
            var pixels = texture.GetPixels32();
            Object.Destroy(texture);
            double sum = 0;
            foreach (var p in pixels) sum += (0.2126 * p.r + 0.7152 * p.g + 0.0722 * p.b) / 255.0;
            return (float)(sum / pixels.Length);
        }

        // ---- 讲解与「继续讲解」提示条

        static IEnumerator ResumePrompt(Context c, List<string> report)
        {
            var hall = c.Targets["seu_dlt_01"];
            var media = c.Media;
            var prompt = c.Prompt;
            Set(hall, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);

            var problems = new List<string>();
            int shown = NarrationResumePrompt.ShownCount;
            Click(c.NarrationNav);
            yield return TourEditorRegression.Seconds(0.8);
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("讲解面板打开后讲解没有在播");
            var steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;
            if (NarrationPlayback.State != NarrationState.Ready) problems.Add("从讲解面板切到影像后讲解状态=" + NarrationPlayback.State + "（应已停止）");
            if (media.PausedNarration) problems.Add("讲解已经停了，MediaPanel 却记成暂停了讲解");
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            if (prompt.IsShowing || NarrationResumePrompt.ShownCount != shown) problems.Add("从讲解面板切到影像再关闭，却出现了「继续讲解」提示条");
            report.Add(Line(problems.Count == 0, "从讲解面板切到「影像」：讲解停止（离开讲解面板就停），关闭影像后不出现提示条", problems));
            yield return TourEditorRegression.Seconds(0.3);

            problems = new List<string>();
            shown = NarrationResumePrompt.ShownCount;
            int resumed = NarrationResumePrompt.ResumeCount;
            NarrationPlayback.PlayOrResume();
            yield return TourEditorRegression.Seconds(0.8);
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("打开影像之前讲解没有在播");
            steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;
            if (NarrationPlayback.State != NarrationState.Paused) problems.Add("视频开始后讲解没有暂停：" + NarrationPlayback.State);
            if (!media.PausedNarration) problems.Add("MediaPanel 没有记下暂停了讲解");
            float pausedAt = NarrationManager.Instance.audioSource.time;
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            if (!prompt.IsShowing || !NarrationResumePrompt.Showing) problems.Add("关闭后没有出现提示条");
            if (NarrationResumePrompt.ShownCount != shown + 1) problems.Add("提示条出现 " + (NarrationResumePrompt.ShownCount - shown) + " 次");
            yield return TourEditorRegression.Seconds(0.35);
            TourEditorRegression.PanelShot("98_任务10_继续讲解提示");
            report.AddRange(TourEditorRegression.CheckButtons("任务10 继续讲解提示条"));
            Click(prompt.resumeButton);
            yield return TourEditorRegression.Frames(3);
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("点「继续讲解」后讲解没有播放：" + NarrationPlayback.State);
            else if (NarrationManager.Instance.audioSource.time + 0.05f < pausedAt) problems.Add("继续讲解时从头播了");
            if (prompt.IsShowing) problems.Add("点「继续讲解」后提示条没有消失");
            if (c.Manager.CurrentId != "") problems.Add("「继续讲解」不应打开面板：CurrentId=" + c.Manager.CurrentId);
            if (NarrationResumePrompt.ResumeCount != resumed + 1) problems.Add("继续讲解计数不对");
            report.Add(Line(problems.Count == 0, "讲解在后台播（自动讲解）时打开视频：暂停讲解；关闭后出现「讲解已暂停　继续讲解 / 不用了」；「继续讲解」从暂停处接着播、不开面板", problems));

            problems = new List<string>();
            steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            if (!prompt.IsShowing) problems.Add("第二次关闭后没有出现提示条");
            Click(prompt.dismissButton);
            yield return TourEditorRegression.Frames(3);
            if (prompt.IsShowing) problems.Add("点「不用了」后提示条没有消失");
            if (NarrationPlayback.State != NarrationState.Paused) problems.Add("点「不用了」后讲解状态=" + NarrationPlayback.State);
            report.Add(Line(problems.Count == 0, "「不用了」：提示条消失，讲解保持暂停", problems));

            problems = new List<string>();
            NarrationPlayback.PlayOrResume();
            yield return TourEditorRegression.Frames(3);
            int timeouts = NarrationResumePrompt.TimeoutCount;
            steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            if (!prompt.IsShowing) problems.Add("第三次关闭后没有出现提示条");
            yield return TourEditorRegression.Seconds(prompt.holdSeconds - 1.0);
            if (!prompt.IsShowing) problems.Add("不到 " + prompt.holdSeconds + " s 就消失了");
            yield return TourEditorRegression.Seconds(1.5);
            if (prompt.IsShowing) problems.Add(prompt.holdSeconds + " s 后没有自动消失");
            if (NarrationResumePrompt.TimeoutCount != timeouts + 1) problems.Add("超时计数不对");
            if (NarrationPlayback.State != NarrationState.Paused) problems.Add("超时后讲解状态=" + NarrationPlayback.State);
            report.Add(Line(problems.Count == 0, "不操作 " + prompt.holdSeconds + " s 后提示条自动消失，讲解保持暂停", problems));

            problems = new List<string>();
            NarrationManager.Instance.Stop();
            yield return TourEditorRegression.Frames(2);
            shown = NarrationResumePrompt.ShownCount;
            steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;
            if (media.PausedNarration) problems.Add("讲解没有在播，却记成暂停了讲解");
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            if (prompt.IsShowing || NarrationResumePrompt.ShownCount != shown) problems.Add("讲解没有在播，关闭后却出现了提示条");
            report.Add(Line(problems.Count == 0, "打开视频时讲解没有在播：关闭后不出现提示条", problems));

            problems = new List<string>();
            NarrationPlayback.PlayOrResume();
            yield return TourEditorRegression.Frames(3);
            shown = NarrationResumePrompt.ShownCount;
            steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;
            Click(c.NarrationNav);
            yield return TourEditorRegression.Frames(3);
            if (c.Manager.CurrentId != PanelManager.NarrationId) problems.Add("讲解面板没有打开：CurrentId=" + c.Manager.CurrentId);
            if (prompt.IsShowing || NarrationResumePrompt.ShownCount != shown) problems.Add("打开讲解面板时出现了提示条");
            if (NarrationPlayback.State != NarrationState.Paused) problems.Add("讲解状态=" + NarrationPlayback.State);
            if (LiveTextures() != 0) problems.Add("影像面板被讲解面板顶掉后 RenderTexture 没有释放");
            c.Manager.CloseCurrent();
            NarrationManager.Instance.Stop();
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(Line(problems.Count == 0, "视频暂停讲解后直接点「讲解」：影像面板关闭并释放画面，不出现提示条，讲解面板里是暂停状态", problems));
            Set(hall, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(0.3);

            problems = new List<string>();
            var door = c.Targets["seu_door_01"];
            Set(door, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);
            if (!c.Nav.interactable) problems.Add("识别大门后「影像」不可用");
            NarrationPlayback.PlayOrResume();
            yield return TourEditorRegression.Seconds(0.6);
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("大门讲解没有在播");
            int creates = MediaPanel.TextureCreateTotal;
            Click(c.Nav);
            yield return TourEditorRegression.Seconds(0.5);
            if (c.Manager.CurrentId != PanelManager.MediaId) problems.Add("影像面板没有打开");
            if (media.CurrentPage != MediaPanel.Page.Gallery) problems.Add("没有直接进图册：" + media.CurrentPage);
            if (media.tabs.activeSelf) problems.Add("没有视频，却显示了「视频 / 图册」标签");
            if (!media.headerIcon.gameObject.activeSelf) problems.Add("没有显示图册图标");
            if (media.titleText.text != "四牌楼大门 · " + media.galleryTitle) problems.Add("标题=" + media.titleText.text);
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("只看图册却暂停了讲解：" + NarrationPlayback.State);
            if (MediaPanel.TextureCreateTotal != creates || LiveTextures() != 0 || media.Texture != null) problems.Add("没有视频却创建了 RenderTexture");
            if (media.Player != null && media.Player.isPlaying) problems.Add("VideoPlayer 在播放");
            shown = NarrationResumePrompt.ShownCount;
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            if (NarrationResumePrompt.ShownCount != shown) problems.Add("讲解没被暂停，关闭后却出现了提示条");
            if (NarrationPlayback.State != NarrationState.Playing) problems.Add("关闭图册后讲解状态=" + NarrationPlayback.State);
            NarrationManager.Instance.Stop();
            report.Add(Line(problems.Count == 0, "四牌楼大门：「影像」可用，只有图册（标题行是图标），讲解照常播放，不创建 RenderTexture", problems));
            Set(door, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(0.3);
        }

        // ---- 图册：4 个地标巨幕展示与逐张翻页

        static IEnumerator Galleries(Context c, List<string> report)
        {
            var media = c.Media;
            var gallery = media.gallery;
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                var album = c.Bank.Find(landmark.LocationId);
                var observer = c.Targets[landmark.LocationId];
                var problems = new List<string>();
                Set(observer, Status.TRACKED);
                yield return TourEditorRegression.Seconds(0.5);
                Click(c.Nav);
                yield return TourEditorRegression.Seconds(0.4);
                bool hasVideo = VideoLocations.Contains(landmark.LocationId);
                if (hasVideo)
                {
                    Click(media.galleryTab);
                    yield return TourEditorRegression.Frames(3);
                    if (media.Player != null && media.Player.isPlaying) problems.Add("切到图册后视频没有暂停");
                }
                if (media.CurrentPage != MediaPanel.Page.Gallery) problems.Add("不在图册页：" + media.CurrentPage);
                if (media.titleText.text != landmark.LandmarkName + " · " + media.galleryTitle) problems.Add("标题=" + media.titleText.text);
                if (gallery.LocationId != landmark.LocationId) problems.Add("图册地标=" + gallery.LocationId);
                int n = album != null ? album.photos.Count : 0;
                if (gallery.PageCount != n) problems.Add("读到 " + gallery.PageCount + " 张，图册登记 " + n + " 张");
                if (gallery.LoadedCount != n) problems.Add("载入 " + gallery.LoadedCount + " 张");

                for (int i = 0; i < n && gallery.PageCount == n; i++)
                {
                    CheckPage(c, album, i, hasVideo, problems);
                    if (i == 0)
                    {
                        report.AddRange(TourEditorRegression.CheckButtons("任务10 图册（" + landmark.LandmarkName + "）第 1 张", media.transform));
                        TourEditorRegression.PanelShot("99_任务10_图册_" + landmark.LandmarkName + "_第1张");
                    }
                    if (i == 1 && landmark.LocationId == "seu_door_01") TourEditorRegression.PanelShot("99_任务10_图册_" + landmark.LandmarkName + "_第2张");
                    if (i == n - 1)
                    {
                        report.AddRange(TourEditorRegression.CheckButtons("任务10 图册（" + landmark.LandmarkName + "）最后一张", media.transform));
                        Click(media.nextItemButton); // 已经是最后一张：按钮禁用，点了没有反应
                        yield return TourEditorRegression.Frames(2);
                        if (gallery.PageIndex != n - 1) problems.Add("最后一张再点「下一个」翻到了第 " + (gallery.PageIndex + 1) + " 张");
                        break;
                    }
                    Click(media.nextItemButton);
                    yield return TourEditorRegression.Frames(2);
                    if (gallery.PageIndex != i + 1) problems.Add("第 " + (i + 1) + " 张点「下一个」后在第 " + (gallery.PageIndex + 1) + " 张");
                }
                for (int i = n - 1; i > 0; i--)
                {
                    Click(media.prevItemButton);
                    yield return TourEditorRegression.Frames(2);
                }
                if (gallery.PageIndex != 0) problems.Add("「上一个」没有回到第 1 张：" + (gallery.PageIndex + 1));
                if (gallery.prevButton.interactable != hasVideo) problems.Add("第 1 张时「上一个」可用状态=" + gallery.prevButton.interactable + "（期望 " + hasVideo + "）");

                Click(c.Close);
                yield return TourEditorRegression.Frames(3);
                if (gallery.LoadedCount != 0 || gallery.LocationId != "") problems.Add("关闭后照片没有卸载：" + gallery.LoadedCount + " 张");
                if (c.Stage.CurrentTexture != null) problems.Add("关闭后巨幕还持有图册贴图");
                report.Add(Line(problems.Count == 0, "影院巨幕图册翻页（" + landmark.LandmarkName + "，" + n + " 张）：原生贴图直投巨幕且比例精确，昔 / 今、年代、说明、出处、缩略图高亮齐全，关闭后卸载", problems));
                Set(observer, Status.NO_POSE);
                yield return TourEditorRegression.Seconds(0.3);
            }
        }

        static void CheckPage(Context c, GalleryBank.Album album, int i, bool hasVideo, List<string> problems)
        {
            var gallery = c.Media.gallery;
            var stage = c.Stage;
            var photo = album.photos[i];
            string at = album.landmarkName + "第 " + (i + 1) + " 张：";
            if (gallery.PageIndex != i) { problems.Add(at + "当前是第 " + (gallery.PageIndex + 1) + " 张"); return; }
            var texture = gallery.CurrentTexture;
            if (texture == null || texture.name != photo.file) problems.Add(at + "照片=" + (texture != null ? texture.name : "无"));
            else
            {
                if (!stage.ScreenActive || stage.CurrentTexture != texture) problems.Add(at + "影院巨幕没有显示当前照片贴图");
                float expectedAspect = (float)texture.width / texture.height;
                if (Mathf.Abs(stage.CurrentContentAspect - expectedAspect) > 0.01f)
                    problems.Add(at + "巨幕宽高比=" + stage.CurrentContentAspect.ToString("0.00") + " 期望 " + expectedAspect.ToString("0.00"));
                if (gallery.photo != null && gallery.photo.enabled) problems.Add(at + "巨幕模式下旧面板 RawImage 不应启用");
            }
            if (gallery.eraText.text != (photo.historic ? gallery.historicLabel : gallery.modernLabel)) problems.Add(at + "昔 / 今=" + gallery.eraText.text);
            var badge = photo.historic ? gallery.historicColor : gallery.modernColor;
            if (gallery.eraBadge.color != badge) problems.Add(at + "徽章颜色不对");
            if (gallery.infoText.text != GalleryView.InfoText(photo, c.Media.theme)) problems.Add(at + "信息卡文字=" + gallery.infoText.text);
            if (!gallery.infoText.text.Contains(photo.year) || !gallery.infoText.text.Contains(photo.caption)) problems.Add(at + "信息卡里没有年代或说明");
            if (gallery.sourceText.text != gallery.sourcePrefix + photo.source) problems.Add(at + "出处=" + gallery.sourceText.text);
            if (gallery.pageText.text != (i + 1) + " / " + album.photos.Count) problems.Add(at + "页码=" + gallery.pageText.text);
            bool expectPrev = i > 0 || hasVideo;
            bool expectNext = i < album.photos.Count - 1;
            if (gallery.prevButton.interactable != expectPrev || gallery.nextButton.interactable != expectNext)
                problems.Add(at + "切换按钮可用状态不对（prev=" + gallery.prevButton.interactable + "/" + expectPrev + " next=" + gallery.nextButton.interactable + "/" + expectNext + "）");
            int shown = gallery.thumbnails.Count(t => t != null && t.gameObject.activeSelf);
            if (shown != album.photos.Count) problems.Add(at + "缩略图 " + shown + " 张");
            if (i < gallery.thumbnails.Length && (gallery.thumbnailHighlight == null || !gallery.thumbnailHighlight.gameObject.activeSelf
                || (gallery.thumbnailHighlight.anchoredPosition - gallery.thumbnails[i].rectTransform.anchoredPosition).sqrMagnitude > 0.01f)) problems.Add(at + "缩略图高亮不在当前这张上");

            var info = gallery.infoText;
            var infoRect = info.rectTransform.rect;
            float infoHeight = info.GetPreferredValues(info.text, infoRect.width, 0f).y;
            if (infoHeight > infoRect.height + 0.5f) problems.Add(at + "信息卡放不下：" + infoHeight.ToString("0") + " > " + infoRect.height.ToString("0"));
            var source = gallery.sourceText;
            float sourceWidth = source.GetPreferredValues(source.text).x;
            if (sourceWidth > source.rectTransform.rect.width + 0.5f) problems.Add(at + "出处一行放不下：" + sourceWidth.ToString("0"));
            var title = c.Media.titleText;
            if (title.GetPreferredValues(title.text).x > title.rectTransform.rect.width + 0.5f) problems.Add(at + "标题放不下");
        }

        // ---- 面板开着时换地标

        static IEnumerator SwitchLandmark(Context c, List<string> report)
        {
            var media = c.Media;
            var hall = c.Targets["seu_dlt_01"];
            var mei = c.Targets["seu_mei_01"];
            var door = c.Targets["seu_door_01"];
            var problems = new List<string>();
            Set(hall, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);
            var steps = OpenVideo(c);
            while (steps.MoveNext()) yield return steps.Current;
            var rt = media.Texture;
            Set(hall, Status.NO_POSE);
            Set(mei, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);
            if (media.LocationId != "seu_mei_01") problems.Add("没有换到梅庵：" + media.LocationId);
            if (media.Clip == null || media.Clip.name != "Meian_Video") problems.Add("视频=" + (media.Clip != null ? media.Clip.name : "无"));
            if (media.State != MediaPanel.VideoState.Ready) problems.Add("换地标后应停在开头等点「播放」，状态=" + media.State);
            if (media.videoStatusText.text != media.idleText) problems.Add("画面提示=" + media.videoStatusText.text);
            if (media.titleText.text != "梅庵 · " + media.videoTitle) problems.Add("标题=" + media.titleText.text);
            if (media.Texture != rt || LiveTextures() != 1) problems.Add("换地标时 RenderTexture 应复用（尺寸相同），现有 " + LiveTextures() + " 个");
            Click(media.playButton);
            double end = EditorApplication.timeSinceStartup + 8;
            while (EditorApplication.timeSinceStartup < end && media.State != MediaPanel.VideoState.Playing) yield return TourEditorRegression.Frames(1);
            if (media.State != MediaPanel.VideoState.Playing) problems.Add("点「播放」后没有播放梅庵的视频");
            Set(mei, Status.NO_POSE);
            Set(door, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);
            if (media.CurrentPage != MediaPanel.Page.Gallery || media.tabs.activeSelf) problems.Add("换到大门后应只有图册");
            if (media.gallery.LocationId != "seu_door_01") problems.Add("图册地标=" + media.gallery.LocationId);
            if (media.Texture != null || LiveTextures() != 0) problems.Add("换到没有视频的地标后 RenderTexture 没有释放");
            if (media.Player != null && media.Player.isPlaying) problems.Add("换到大门后视频还在播");
            Click(c.Close);
            yield return TourEditorRegression.Frames(3);
            Set(door, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(0.3);
            report.Add(Line(problems.Count == 0, "面板开着时换地标：大礼堂 → 梅庵换成梅庵的视频（停在开头、复用画面），→ 大门只剩图册并释放画面", problems));
        }

        // ---- 反复开关 10 次

        static IEnumerator OpenCloseCycles(Context c, List<string> report)
        {
            var media = c.Media;
            var hall = c.Targets["seu_dlt_01"];
            Set(hall, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);
            var problems = new List<string>();
            var closedVisible = new List<float>();
            var closedTotal = new List<float>();
            var openVisible = new List<float>();
            var galleryNames = new HashSet<string>(c.Bank.albums.SelectMany(a => a.photos).Select(p => p.file));
            report.Add(TourEditorRegression.PerfLine("任务10 开关之前（识别大礼堂，没有面板）"));
            for (int k = 1; k <= Cycles; k++)
            {
                var steps = OpenVideo(c);
                while (steps.MoveNext()) yield return steps.Current;
                if (media.State != MediaPanel.VideoState.Playing) problems.Add("第 " + k + " 次没有开始播放");
                yield return TourEditorRegression.Seconds(0.3);
                Click(media.galleryTab);
                yield return TourEditorRegression.Frames(2);
                Click(media.nextItemButton);
                Click(media.nextItemButton);
                yield return TourEditorRegression.Frames(2);
                string open = TourEditorRegression.PerfLine("任务10 第 " + k + " 次打开（图册第 3 张，视频暂停）");
                openVisible.Add(VisibleMB(open));
                if (k == 1 || k == Cycles) report.Add(open);

                Click(c.Close);
                yield return TourEditorRegression.Seconds(0.5);
                string closed = TourEditorRegression.PerfLine("任务10 第 " + k + " 次关闭后");
                closedVisible.Add(VisibleMB(closed));
                closedTotal.Add(Texture.currentTextureMemory / 1048576f);
                if (k == 1 || k == Cycles) report.Add(closed);
                if (LiveTextures() != 0) problems.Add("第 " + k + " 次关闭后还有 " + LiveTextures() + " 个 " + MediaPanel.TextureName);
                if (media.gallery.LoadedCount != 0) problems.Add("第 " + k + " 次关闭后图册还有 " + media.gallery.LoadedCount + " 张没卸载");
            }
            int resident = Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t != null && galleryNames.Contains(t.name));
            report.Add("INFO 任务10 开关 " + Cycles + " 次：关闭后全部贴图内存（Texture.currentTextureMemory，MB）" + string.Join(" / ", closedTotal.Select(v => v.ToString("0.0")))
                + "；可见贴图（MB）" + string.Join(" / ", closedVisible.Select(v => v.ToString("0.0"))) + "；打开时可见贴图（MB）" + string.Join(" / ", openVisible.Select(v => v.ToString("0.0")))
                + "；结束时内存里的图册照片 " + resident + " 张");
            float growth = closedTotal.Count == Cycles ? closedTotal[Cycles - 1] - closedTotal[0] : float.MaxValue;
            if (growth > MaxTextureGrowthMB) problems.Add("第 " + Cycles + " 次关闭后比第 1 次多 " + growth.ToString("0.0") + " MB");
            int rising = 0;
            for (int i = 1; i < closedTotal.Count; i++) if (closedTotal[i] > closedTotal[i - 1] + 0.05f) rising++;
            if (rising == closedTotal.Count - 1 && closedTotal.Count > 1) problems.Add("每次关闭后都比上一次多");
            if (closedVisible.Count == Cycles && closedVisible[Cycles - 1] > closedVisible[0] + 0.5f) problems.Add("关闭后的可见贴图第 " + Cycles + " 次比第 1 次多 " + (closedVisible[Cycles - 1] - closedVisible[0]).ToString("0.0") + " MB");
            if (openVisible.Count == Cycles && openVisible[Cycles - 1] > openVisible[0] + 1f) problems.Add("打开时的可见贴图第 " + Cycles + " 次比第 1 次多 " + (openVisible[Cycles - 1] - openVisible[0]).ToString("0.0") + " MB");
            report.Add(Line(problems.Count == 0, "反复开关 " + Cycles + " 次（每次播视频、切图册翻 2 张、关闭）：贴图内存不持续增长（第 " + Cycles + " 次比第 1 次 "
                + (growth >= 0 ? "+" : "") + growth.ToString("0.0") + " MB，上限 " + MaxTextureGrowthMB + " MB），每次关闭后 RenderTexture 和图册照片都已释放", problems));
            Set(hall, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(0.3);
        }

        static float VisibleMB(string perfLine)
        {
            const string key = "visibleTextureMB=";
            int at = perfLine.LastIndexOf(key, StringComparison.Ordinal);
            float value;
            return at >= 0 && float.TryParse(perfLine.Substring(at + key.Length).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : float.NaN;
        }

        internal static IEnumerator RunForStandalone(List<string> report, string shotDir)
        {
            var steps = Run(report);
            while (steps.MoveNext()) yield return steps.Current;

            // 额外拍摄 4 张影院放映厅沉浸效果实拍图供验收检查
            var c = Find(report);
            if (c != null && !string.IsNullOrEmpty(shotDir))
            {
                var hall = c.Targets["seu_dlt_01"];
                Set(hall, Status.TRACKED);
                yield return TourEditorRegression.Seconds(0.4);
                var open = OpenVideo(c);
                while (open.MoveNext()) yield return open.Current;
                if (c.Media.Player != null && c.Media.Player.length > 6.0) c.Media.Player.time = 5.2;
                yield return TourEditorRegression.Seconds(0.5);
                report.Add("INFO SHOT " + TourScreenshot.Capture(shotDir, "01_影院巨幕_视频播放_90度", 90f, 1920, 1080));
                report.Add("INFO SHOT " + TourScreenshot.Capture(shotDir, "02_影院巨幕_视频与播控台_60度", 60f, 1920, 1080));

                // 切到图册第 4 张（夜景大礼堂或会场高清图）拍图册效果
                Click(c.Media.nextItemButton);
                yield return TourEditorRegression.Frames(3);
                Click(c.Media.nextItemButton);
                yield return TourEditorRegression.Frames(3);
                report.Add("INFO SHOT " + TourScreenshot.Capture(shotDir, "03_影院巨幕_今昔图册_90度", 90f, 1920, 1080));

                // 模拟头显向右转头 32°，验证空间锁定与侧墙壁灯/阶梯座椅/帷幕视觉效果
                c.Stage.HeadOverride = new Pose(Vector3.zero, Quaternion.Euler(0f, 0f, 0f));
                c.Stage.Recenter();
                yield return TourEditorRegression.Frames(2);
                c.Stage.HeadOverride = new Pose(Vector3.zero, Quaternion.Euler(0f, 36f, 0f));
                yield return TourEditorRegression.Frames(2);
                report.Add("INFO SHOT " + TourScreenshot.Capture(shotDir, "04_影院空间锁定_转头看木格栅壁灯与座椅_90度", 90f, 1920, 1080));

                // 模拟头显右后转头 154° 微抬头，检查后排阶梯看台、真皮吸音矮墙、中空杯架扶手、高机位放映窗与头顶体积光束
                c.Stage.HeadOverride = new Pose(Vector3.zero, Quaternion.Euler(-14f, 154f, 0f));
                yield return TourEditorRegression.Frames(2);
                report.Add("INFO SHOT " + TourScreenshot.Capture(shotDir, "05_影院回头_后排阶梯与放映光束_90度", 90f, 1920, 1080));

                c.Stage.HeadOverride = null;
                Click(c.Close);
                yield return TourEditorRegression.Frames(3);
                Set(hall, Status.NO_POSE);
                yield return TourEditorRegression.Seconds(0.2);
            }
        }
    }

    public static class CinemaRegressionRunner
    {
        public const string LogPath = "Logs/TourCinemaCheck.txt";
        const string PendingKey = "SRTP.CinemaCheck.Pending";
        static IEnumerator routine;
        static object waiting;
        static bool savedRunInBg;
        static readonly List<string> report = new List<string>();
        static readonly List<string> errors = new List<string>();

        public static bool IsRunning { get { return routine != null || SessionState.GetBool(PendingKey, false); } }

        [MenuItem("SRTP/编辑器回归/只跑影像放映厅检查并截图")]
        public static void StartRun()
        {
            if (IsRunning || EditorApplication.isPlayingOrWillChangePlaymode) return;
            typeof(TourEditorRegression).GetMethod("SaveUserState", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.Invoke(null, null);
            if (File.Exists(LogPath)) File.Delete(LogPath);
            SessionState.SetBool(PendingKey, true);
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (!SessionState.GetBool(PendingKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.playModeStateChanged -= OnState;
                EditorApplication.playModeStateChanged += OnState;
                if (EditorApplication.isPlaying) Begin();
                return;
            }
            SessionState.EraseBool(PendingKey);
            typeof(TourEditorRegression).GetMethod("RestoreUserState", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.Invoke(null, null);
        }

        static void OnState(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingKey, false)) Begin();
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnState;
                Application.runInBackground = savedRunInBg;
                SessionState.EraseBool(PendingKey);
                typeof(TourEditorRegression).GetMethod("RestoreUserState", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)?.Invoke(null, null);
            }
        }

        static void Begin()
        {
            if (routine != null) return;
            savedRunInBg = Application.runInBackground;
            Application.runInBackground = true;
            report.Clear();
            errors.Clear();
            Application.logMessageReceived += OnLog;
            TourProgress.SuppressPopups = true;
            SRTP.Tour.DingdongInteraction.SuppressForTests = true;
            SRTP.Tour.Research.ResearchFlow.UseLegacyForTests();
            waiting = null;
            routine = Steps();
            EditorApplication.update += Tick;
        }

        static void OnLog(string cond, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if ((cond ?? "").IndexOf("GenericJoystickController", StringComparison.OrdinalIgnoreCase) >= 0) return;
            errors.Add(type + ": " + (cond ?? "").Split('\n')[0]);
        }

        static void Tick()
        {
            if (routine == null || !EditorApplication.isPlaying) return;
            try
            {
                if (waiting != null)
                {
                    var wt = waiting.GetType();
                    var uf = wt.GetField("UntilFrame");
                    if (uf != null && Time.frameCount < (int)uf.GetValue(waiting)) return;
                    var us = wt.GetField("Until");
                    if (us != null && EditorApplication.timeSinceStartup < (double)us.GetValue(waiting)) return;
                }
                if (routine.MoveNext()) { waiting = routine.Current; return; }
            }
            catch (Exception e)
            {
                report.Add("FAIL runner exception: " + e.GetType().Name + " " + e.Message);
                Debug.LogException(e);
            }
            Finish();
        }

        static IEnumerator Steps()
        {
            yield return TourEditorRegression.Seconds(4.5);
            string shotDir = TourScreenshot.SessionDir("影院放映厅");
            var t10 = TourTask10Checks.RunForStandalone(report, shotDir);
            while (t10.MoveNext()) yield return t10.Current;

            // 先采规定性能基线（未识别 / 识别 door8 + 答题面板），再跑任务 13 检查验证零退化
            var perfMethod = typeof(TourEditorRegression).GetMethod("Perf", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var observers = TourTargetSimulator.EnabledObservers();
            foreach (var o in observers) TourTargetSimulator.SetStatus(o, Status.NO_POSE, 0.5f, 0.283f);
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(5);
            if (perfMethod != null) report.Add((string)perfMethod.Invoke(null, new object[] { "未识别" }));

            var door = observers.FirstOrDefault(o => o.TargetName == "door8");
            var quiz = Object.FindObjectOfType<QuizChallengeController>(true);
            if (door != null && quiz != null)
            {
                TourTargetSimulator.SetStatus(door, Status.TRACKED, 0.5f, 0.283f);
                yield return TourEditorRegression.Frames(3);
                quiz.StartChallenge();
                yield return TourEditorRegression.Frames(5);
                for (int i = 0; i < 300 && TargetFoundEffect.ActiveCount > 0; i++) yield return TourEditorRegression.Frames(1);
                if (perfMethod != null) report.Add((string)perfMethod.Invoke(null, new object[] { "识别 door8 + 答题面板" }));
                quiz.CloseChallenge();
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, 0.5f, 0.283f);
                yield return TourEditorRegression.Frames(3);
            }

            var t13Method = typeof(TourTask13Checks).GetMethod("Run", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (t13Method != null)
            {
                var t13 = (IEnumerator)t13Method.Invoke(null, new object[] { report });
                while (t13.MoveNext()) yield return t13.Current;
            }
            report.Add(TourLandmarkRules.Line(errors.Count == 0, "Play Mode 全程零非白名单错误（errors=" + errors.Count + "）", errors));
        }

        static void Finish()
        {
            Application.logMessageReceived -= OnLog;
            EditorApplication.update -= Tick;
            routine = null;
            waiting = null;
            TourProgress.SuppressPopups = false;
            SRTP.Tour.DingdongInteraction.SuppressForTests = false;
            int total = report.Count(l => l.StartsWith("PASS ") || l.StartsWith("FAIL "));
            int failed = report.Count(l => l.StartsWith("FAIL "));
            report.Add(failed == 0 ? "RESULT PASS checks=" + total : "RESULT FAIL failed=" + failed + "/" + total);
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogPath, report, new UTF8Encoding(false));
            Debug.Log("[CinemaCheck] " + report[report.Count - 1] + " -> " + LogPath);
            EditorApplication.ExitPlaymode();
        }
    }
}
#endif
