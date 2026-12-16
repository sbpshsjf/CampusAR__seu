using System.Linq;
using SRTP.Tour.Cinema;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 影像放映厅面板（任务 10 / VR 影院升级）：挂在既有的 VideoPanel 上，由导航栏「影像」通过 PanelManager 打开。
    ///
    /// - 打开时激活 CinemaStage，遮蔽 AR 透视并进入 3D 影院放映厅；视频和今昔图册均以原生分辨率投到前方 7.2 m 巨幕上，
    ///   面板本身收窄为位于巨幕下沿以下的前排悬浮播控台，不遮挡巨幕画面。
    /// - 统一左右切换：有视频的地标（大礼堂、梅庵、前工院）将「1 段视频 + N 张图册照片」串联，点「上一个 / 下一个」即可在
    ///   视频与各张照片之间连续切换，同时保留顶部「视频 / 图册」快捷标签；没有视频的地标（四牌楼大门）直接切换各张照片。
    /// - 播控台提供「回正视角」（将空间锁定的影厅与巨幕对齐当前水平视线）和「退出影院」（调用 PlayMediaEntry.CloseVideo 恢复 AR）。
    /// - 视频开始播放时，如果讲解正在播，就暂停讲解并记下来；关闭面板时交给 NarrationResumePrompt 问要不要继续讲解。
    ///   浏览图册不打断讲解。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MediaPanel : MonoBehaviour
    {
        public const string TextureName = "TourVideoRT";
        const string PlayIconName = "play_arrow";
        const string PauseIconName = "pause";
        const float ProgressStep = 0.002f;

        public enum Page { None, Video, Gallery }
        public enum VideoState { None, Ready, Loading, Playing, Paused, Ended }

        public UITheme theme;
        public PlayMediaEntry mediaEntry;
        public NarrationResumePrompt resumePrompt;
        public CinemaStage cinemaStage;

        [Header("标题与全局操作行")]
        public GameObject tabs;
        public Button videoTab;
        public Button galleryTab;
        [Tooltip("没有视频时代替标签显示的图标")]
        public Image headerIcon;
        public TMP_Text titleText;
        public Vector2 titlePositionWithTabs = new Vector2(-34f, 148f);
        public Vector2 titleSizeWithTabs = new Vector2(496f, 64f);
        public Vector2 titlePositionAlone = new Vector2(-180f, 148f);
        public Vector2 titleSizeAlone = new Vector2(788f, 64f);
        public Button recenterButton;
        public TMP_Text backgroundModeLabel;

        [Header("统一左右切换")]
        public Button prevItemButton;
        public Graphic prevItemIcon;
        public TMP_Text prevItemLabel;
        public Button nextItemButton;
        public Graphic nextItemIcon;
        public TMP_Text nextItemLabel;

        [Header("视频页")]
        public GameObject videoPage;
        public RawImage videoImage;
        public TMP_Text videoStatusText;
        public Button playButton;
        public Image playIcon;
        public TMP_Text playLabel;
        public Button replayButton;
        public Image replayIcon;
        public TMP_Text replayLabel;
        [Tooltip("进度条的填充部分：左端固定，anchorMax.x = 进度（0～1）")]
        public RectTransform progressFill;
        public TMP_Text timeText;

        [Header("图册页")]
        public GameObject galleryPage;
        public GalleryView gallery;

        [Header("文字")]
        public string videoTitle = "影像";
        public string galleryTitle = "今昔图册";
        public string loadingText = "正在加载视频";
        public string idleText = "点击「播放」观看";
        public string playText = "播放";
        public string pauseText = "暂停";
        public string resumeText = "继续";

        public Page CurrentPage { get; private set; }
        public string LocationId { get; private set; } = "";
        public string LandmarkName { get; private set; } = "";
        public VideoClip Clip { get { return clip; } }
        public VideoPlayer Player { get { return player; } }
        /// <summary>当前的视频画面；没有在用时为 null（面板关闭后一定为 null）。</summary>
        public RenderTexture Texture { get { return texture; } }
        /// <summary>这次打开面板后，视频暂停了正在播放的讲解。</summary>
        public bool PausedNarration { get; private set; }
        /// <summary>进度条当前显示的进度（0～1）。</summary>
        public float Progress { get; private set; }

        /// <summary>累计开始播放、创建和释放画面的次数，给一键回归用。</summary>
        public static int VideoStartTotal { get; private set; }
        public static int TextureCreateTotal { get; private set; }
        public static int TextureReleaseTotal { get; private set; }

        VideoPlayer player;
        VideoClip clip;
        RenderTexture texture;
        bool playRequested;
        bool ended;
        Sprite playSprite;
        Sprite pauseSprite;
        bool buttonsShown;
        VideoState shownState;
        int shownElapsed = -1;
        int shownTotal = -1;
        int albumPhotoCount;

        public VideoState State
        {
            get
            {
                if (clip == null || player == null) return VideoState.None;
                if (ended) return VideoState.Ended;
                if (player.isPaused) return VideoState.Paused;
                bool started = player.isPrepared && player.frame >= 0;
                if (player.isPlaying) return started ? VideoState.Playing : VideoState.Loading;
                if (playRequested) return VideoState.Loading;
                return VideoState.Ready;
            }
        }

        CinemaStage ResolveStage()
        {
            if (cinemaStage == null)
                cinemaStage = CinemaStage.Instance != null ? CinemaStage.Instance : FindObjectsOfType<CinemaStage>(true).FirstOrDefault();
            return cinemaStage;
        }

        void OnEnable()
        {
            if (theme != null)
            {
                playSprite = theme.FindIcon(PlayIconName);
                pauseSprite = theme.FindIcon(PauseIconName);
            }
            var stage = ResolveStage();
            if (stage != null) stage.Enter();
            RefreshBackgroundMode();
            if (gallery != null)
            {
                gallery.renderOnCinemaScreen = stage != null;
                gallery.Changed -= OnGalleryChanged;
                gallery.Changed += OnGalleryChanged;
                gallery.PrevFromFirstRequested -= OnGalleryPrevFromFirst;
                gallery.PrevFromFirstRequested += OnGalleryPrevFromFirst;
            }

            player = mediaEntry != null ? mediaEntry.videoPlayer : null;
            if (player != null)
            {
                player.playOnAwake = false;
                player.loopPointReached -= OnLoopPointReached;
                player.loopPointReached += OnLoopPointReached;
            }
            PausedNarration = false;
            buttonsShown = false;
            shownElapsed = shownTotal = -1;
            if (resumePrompt != null) resumePrompt.Cancel();
            Configure(CurrentLocation(), true);
        }

        void OnDisable()
        {
            bool offer = PausedNarration && NarrationPlayback.State == NarrationState.Paused;
            if (gallery != null)
            {
                gallery.Changed -= OnGalleryChanged;
                gallery.PrevFromFirstRequested -= OnGalleryPrevFromFirst;
            }
            if (cinemaStage != null) cinemaStage.ClearScreen();
            ReleaseVideo();
            if (gallery != null) gallery.Unload();
            if (player != null) player.loopPointReached -= OnLoopPointReached;
            if (cinemaStage != null) cinemaStage.Exit();
            CurrentPage = Page.None;
            PausedNarration = false;
            if (offer && resumePrompt != null && resumePrompt.isActiveAndEnabled) resumePrompt.Offer();
        }

        void OnDestroy()
        {
            if (cinemaStage != null) cinemaStage.ClearScreen();
            ReleaseVideo();
        }

        void Update()
        {
            // 面板开着时识别到另一个地标：换成那个地标的内容。被暂停的讲解属于上一个地标，不再提示继续。
            string id = AppContext.I != null ? AppContext.I.CurrentLocationId ?? "" : "";
            if (id.Length > 0 && id != LocationId)
            {
                PausedNarration = false;
                Configure(id, false);
            }
        }

        void LateUpdate()
        {
            Refresh();
            SyncCinemaScreen();
        }

        // ------------------------------------------------------------ 按钮

        public void OnVideoTabClicked()
        {
            if (clip != null) ShowPage(Page.Video);
        }

        public void OnGalleryTabClicked()
        {
            ShowPage(Page.Gallery);
        }

        /// <summary>统一「上一个」：在图册第 2..N 张往前翻，在图册第 1 张且有视频时回到视频页。</summary>
        public void OnPrevItemClicked()
        {
            if (CurrentPage == Page.Gallery && gallery != null)
                gallery.OnPrevClicked();
        }

        /// <summary>统一「下一个」：在视频页切到图册第 1 张（暂停视频），在图册页往后翻。</summary>
        public void OnNextItemClicked()
        {
            if (CurrentPage == Page.Video)
            {
                if (albumPhotoCount > 0) ShowPage(Page.Gallery);
            }
            else if (CurrentPage == Page.Gallery && gallery != null)
            {
                gallery.OnNextClicked();
            }
        }

        /// <summary>「回正视角」：对齐影院与巨幕到当前头显水平视线。</summary>
        public void OnRecenterClicked()
        {
            var stage = ResolveStage();
            if (stage != null) stage.Recenter();
        }

        public void OnBackgroundModeClicked()
        {
            if (cinemaStage == null || !cinemaStage.Active) return;
            cinemaStage.SetPassthrough(!cinemaStage.Passthrough);
            RefreshBackgroundMode();
        }

        void RefreshBackgroundMode()
        {
            if (backgroundModeLabel != null)
                backgroundModeLabel.text = cinemaStage != null && cinemaStage.Passthrough ? "沉浸模式" : "透视模式";
        }

        void OnGalleryPrevFromFirst()
        {
            if (clip != null) ShowPage(Page.Video);
        }

        void OnGalleryChanged()
        {
            SyncCinemaScreen();
            RefreshNavColors();
        }

        /// <summary>"播放 / 暂停 / 继续"。</summary>
        public void OnPlayClicked()
        {
            switch (State)
            {
                case VideoState.Playing:
                case VideoState.Loading:
                    player.Pause();
                    playRequested = false;
                    break;
                case VideoState.Paused:
                    PauseNarrationForVideo();
                    player.Play();
                    playRequested = true;
                    break;
                case VideoState.Ready:
                case VideoState.Ended:
                    StartVideo(true);
                    break;
            }
            Refresh();
            SyncCinemaScreen();
        }

        public void OnReplayClicked()
        {
            StartVideo(true);
            Refresh();
            SyncCinemaScreen();
        }

        // ------------------------------------------------------------ 内容

        static string CurrentLocation()
        {
            var context = AppContext.I;
            return context != null && !string.IsNullOrEmpty(context.CurrentLocationId) ? context.CurrentLocationId : "";
        }

        /// <summary>按地标换内容：有视频进视频页（autoPlay 时开始播放），没有视频进图册页。</summary>
        void Configure(string locationId, bool autoPlay)
        {
            var data = mediaEntry != null ? mediaEntry.CurrentData : null;
            if (string.IsNullOrEmpty(locationId) && data != null) locationId = data.locationId;
            LocationId = locationId ?? "";
            bool matches = data != null && data.locationId == LocationId;

            StopVideo();
            clip = matches ? data.videoClip : null;
            LandmarkName = matches && !string.IsNullOrEmpty(data.landmarkName) ? data.landmarkName
                : AppContext.I != null ? AppContext.I.CurrentLandmarkName ?? "" : "";

            var bank = GalleryBank.Load();
            var album = bank != null ? bank.Find(LocationId) : null;
            albumPhotoCount = album != null && album.photos != null ? album.photos.Count : 0;

            bool hasVideo = clip != null;
            if (gallery != null) gallery.allowPrevBeforeFirst = hasVideo;
            if (tabs != null) tabs.SetActive(hasVideo);
            if (headerIcon != null) headerIcon.gameObject.SetActive(!hasVideo);
            if (titleText != null)
            {
                titleText.rectTransform.anchoredPosition = hasVideo ? titlePositionWithTabs : titlePositionAlone;
                titleText.rectTransform.sizeDelta = hasVideo ? titleSizeWithTabs : titleSizeAlone;
            }

            if (hasVideo)
            {
                ShowPage(Page.Video);
                if (autoPlay) StartVideo(true);
            }
            else
            {
                ReleaseVideo();
                ShowPage(Page.Gallery);
            }
        }

        void ShowPage(Page page)
        {
            CurrentPage = page;
            // 切到图册时视频暂停；回到视频页不自动续播，按「继续」接着看。
            if (page != Page.Video && player != null && (player.isPlaying || playRequested))
            {
                player.Pause();
                playRequested = false;
            }
            if (videoPage != null) videoPage.SetActive(page == Page.Video);
            if (galleryPage != null) galleryPage.SetActive(page == Page.Gallery);
            if (page == Page.Gallery && gallery != null)
            {
                gallery.allowPrevBeforeFirst = clip != null;
                gallery.Show(LocationId);
            }
            else if (page == Page.Video)
            {
                if (prevItemButton != null) prevItemButton.interactable = false;
                if (nextItemButton != null) nextItemButton.interactable = albumPhotoCount > 0;
            }
            StyleTab(videoTab, page == Page.Video);
            StyleTab(galleryTab, page == Page.Gallery);
            if (titleText != null)
            {
                string suffix = page == Page.Video ? videoTitle : galleryTitle;
                titleText.text = string.IsNullOrEmpty(LandmarkName) ? suffix : LandmarkName + " · " + suffix;
            }
            buttonsShown = false;
            Refresh();
            RefreshNavColors();
            SyncCinemaScreen();
        }

        void SyncCinemaScreen()
        {
            var stage = cinemaStage;
            if (stage == null) return;
            if (CurrentPage == Page.Video)
            {
                var state = State;
                stage.SetVideoPlaying(state == VideoState.Playing || state == VideoState.Loading);
                bool hasFrame = texture != null && clip != null &&
                                (state == VideoState.Playing || state == VideoState.Paused || state == VideoState.Ended || state == VideoState.Ready || state == VideoState.Loading);
                stage.SetScreenTexture(texture, hasFrame);
            }
            else if (CurrentPage == Page.Gallery)
            {
                stage.SetVideoPlaying(false);
                if (gallery != null && !gallery.IsUnloading && gallery.CurrentTexture != null)
                    stage.SetScreenTexture(gallery.CurrentTexture, true);
                else
                    stage.ClearScreen();
            }
            else
            {
                stage.SetVideoPlaying(false);
                stage.ClearScreen();
            }
        }

        // ------------------------------------------------------------ 视频

        void StartVideo(bool fromStart)
        {
            if (clip == null || player == null) return;
            EnsureTexture();
            if (player.clip != clip) player.clip = clip;
            if (fromStart && (player.isPlaying || player.isPaused || player.isPrepared))
            {
                player.Stop();
                ClearTexture();
            }
            ended = false;
            PauseNarrationForVideo();
            player.Play();
            playRequested = true;
            VideoStartTotal++;
            Debug.Log("[MediaPanel] 播放视频：" + LandmarkName + "（" + clip.name + "）");
        }

        /// <summary>视频有自己的声音：开始或继续播放时，暂停正在播放的讲解。</summary>
        void PauseNarrationForVideo()
        {
            if (NarrationPlayback.State != NarrationState.Playing) return;
            NarrationPlayback.Pause();
            PausedNarration = true;
        }

        void OnLoopPointReached(VideoPlayer source)
        {
            if (source != player || source.isLooping) return;
            ended = true;
            playRequested = false;
        }

        /// <summary>停下当前视频，画面清成黑色，保留 RenderTexture（换地标时用）。</summary>
        void StopVideo()
        {
            if (player != null && (player.isPlaying || player.isPaused || player.isPrepared)) player.Stop();
            playRequested = false;
            ended = false;
            ClearTexture();
        }

        /// <summary>按视频原生尺寸创建画面（默认 1280×720，兼容更高清尺寸），接到 VideoPlayer 和巨幕上。</summary>
        void EnsureTexture()
        {
            int width = clip != null && clip.width > 0 ? (int)clip.width : 1280;
            int height = clip != null && clip.height > 0 ? (int)clip.height : 720;
            if (texture != null && (texture.width != width || texture.height != height)) ReleaseTexture();
            if (texture == null)
            {
                // ARGB32、非 sRGB、不带深度、不生成 mipmap，保证原生像素直出无降采样模糊。
                texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                {
                    name = TextureName,
                    useMipMap = false,
                    autoGenerateMips = false,
                    filterMode = FilterMode.Bilinear,
                    anisoLevel = 4,
                    wrapMode = TextureWrapMode.Clamp,
                };
                texture.Create();
                ClearTexture();
                TextureCreateTotal++;
            }
            if (player != null) player.targetTexture = texture;
            if (videoImage != null)
            {
                videoImage.texture = texture;
                videoImage.enabled = cinemaStage == null; // 有影院巨幕时由 3D 巨幕渲染，面板不再重复画一层
            }
            SyncCinemaScreen();
        }

        void ClearTexture()
        {
            if (texture == null) return;
            var previous = RenderTexture.active;
            RenderTexture.active = texture;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = previous;
        }

        /// <summary>停止播放并释放画面。关闭面板时调用。</summary>
        void ReleaseVideo()
        {
            playRequested = false;
            ended = false;
            if (player != null && (player.isPlaying || player.isPaused || player.isPrepared)) player.Stop();
            ReleaseTexture();
        }

        void ReleaseTexture()
        {
            if (cinemaStage != null && cinemaStage.CurrentTexture == texture) cinemaStage.ClearScreen();
            if (player != null && player.targetTexture == texture) player.targetTexture = null;
            if (videoImage != null)
            {
                videoImage.texture = null;
                videoImage.enabled = false;
            }
            if (texture == null) return;
            texture.Release();
            Destroy(texture);
            texture = null;
            TextureReleaseTotal++;
        }

        // ------------------------------------------------------------ 显示

        void Refresh()
        {
            RefreshNavColors();
            if (CurrentPage != Page.Video) return;
            var state = State;
            float length = clip != null ? (float)clip.length : 0f;
            float time = state == VideoState.Ended ? length
                : state == VideoState.Playing || state == VideoState.Paused ? (float)player.time : 0f;
            float progress = length > 0f ? Mathf.Clamp01(time / length) : 0f;
            if (progress <= 0f || progress >= 1f || Mathf.Abs(progress - Progress) >= ProgressStep) Progress = progress;
            if (progressFill != null && !Mathf.Approximately(progressFill.anchorMax.x, Progress))
                progressFill.anchorMax = new Vector2(Progress, progressFill.anchorMax.y);
            int elapsed = Mathf.FloorToInt(time);
            int total = Mathf.FloorToInt(length);
            if (timeText != null && (elapsed != shownElapsed || total != shownTotal))
            {
                shownElapsed = elapsed;
                shownTotal = total;
                timeText.text = Clock(elapsed) + " / " + Clock(total);
            }

            if (videoStatusText != null)
            {
                string status = state == VideoState.Loading ? loadingText : state == VideoState.Ready ? idleText : "";
                if (videoStatusText.text != status) videoStatusText.text = status;
            }

            if (buttonsShown && state == shownState) return;
            buttonsShown = true;
            shownState = state;
            bool playable = state != VideoState.None;
            bool running = state == VideoState.Playing || state == VideoState.Loading;
            if (playButton != null) playButton.interactable = playable;
            if (replayButton != null) replayButton.interactable = playable;
            if (playLabel != null) playLabel.text = running ? pauseText : state == VideoState.Paused ? resumeText : playText;
            var sprite = running ? pauseSprite : playSprite;
            if (playIcon != null && sprite != null) playIcon.sprite = sprite;
            if (theme == null) return;
            Color disabled = theme.secondaryTextColor;
            disabled.a = 0.45f;
            SetContentColor(playLabel, playIcon, playable ? theme.primaryButton.label : disabled);
            SetContentColor(replayLabel, replayIcon, playable ? theme.secondaryButton.label : disabled);
        }

        void RefreshNavColors()
        {
            if (CurrentPage == Page.Video)
            {
                if (prevItemButton != null && prevItemButton.interactable) prevItemButton.interactable = false;
                bool canNext = albumPhotoCount > 0;
                if (nextItemButton != null && nextItemButton.interactable != canNext) nextItemButton.interactable = canNext;
            }
            if (theme == null) return;
            Color disabled = theme.secondaryTextColor;
            disabled.a = 0.45f;
            if (prevItemButton != null)
                SetContentColor(prevItemLabel, prevItemIcon, prevItemButton.interactable ? theme.secondaryButton.label : disabled);
            if (nextItemButton != null)
                SetContentColor(nextItemLabel, nextItemIcon, nextItemButton.interactable ? theme.secondaryButton.label : disabled);
        }

        void StyleTab(Button tab, bool active)
        {
            if (tab == null || theme == null) return;
            var colors = active ? theme.primaryButton : theme.secondaryButton;
            tab.colors = theme.MakeColorBlock(colors, tab.colors);
            foreach (var label in tab.GetComponentsInChildren<TMP_Text>(true)) label.color = colors.label;
            foreach (var image in tab.GetComponentsInChildren<Image>(true))
                if (image.gameObject != tab.gameObject) image.color = colors.label;
        }

        static void SetContentColor(TMP_Text label, Graphic icon, Color color)
        {
            if (label != null) label.color = color;
            if (icon != null) icon.color = color;
        }

        static string Clock(int seconds)
        {
            return (seconds / 60) + ":" + (seconds % 60).ToString("00");
        }
    }
}
