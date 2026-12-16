using System;
using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// 识别用的小图：左上原点、RGB 交错，长边不超过 maxLong（按区域平均缩小，不放大）。
    /// CapturedAt 是收到帧时的 ResearchClock.Now；SourceWidth/SourceHeight 是相机原图尺寸（投影要用）。
    /// From / Gray 是纯计算，可在任何线程；EncodeJpeg 用到 Texture2D，只能在主线程。
    /// </summary>
    public sealed class FrameSnapshot
    {
        public byte[] Rgb;
        public int Width, Height;
        public int SourceWidth, SourceHeight;
        public double CapturedAt;
        public Vector3 HeadPosition;
        public Quaternion HeadRotation;

        public static FrameSnapshot From(CameraFrame f, int maxLong = 640)
        {
            int sw = f.Width, sh = f.Height;
            float scale = Mathf.Min(1f, maxLong / (float)Mathf.Max(sw, sh));
            int w = Mathf.Max(1, Mathf.RoundToInt(sw * scale)), h = Mathf.Max(1, Mathf.RoundToInt(sh * scale));
            int[] x0 = Ranges(sw, w), y0 = Ranges(sh, h);
            var rgb = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int ty = y0[y]; ty < y0[y + 1]; ty++)
                    {
                        // 快照第 ty 行（从上往下）在自下而上的缓冲区里是第 sh-1-ty 行
                        int row = f.BottomUp ? sh - 1 - ty : ty;
                        int i = (row * sw + x0[x]) * 4;
                        for (int tx = x0[x]; tx < x0[x + 1]; tx++, i += 4)
                        {
                            r += f.Rgba[i]; g += f.Rgba[i + 1]; b += f.Rgba[i + 2]; n++;
                        }
                    }
                    int o = (y * w + x) * 3;
                    rgb[o] = (byte)((r + n / 2) / n);
                    rgb[o + 1] = (byte)((g + n / 2) / n);
                    rgb[o + 2] = (byte)((b + n / 2) / n);
                }
            }
            return new FrameSnapshot
            {
                Rgb = rgb, Width = w, Height = h, SourceWidth = sw, SourceHeight = sh,
                CapturedAt = f.ReceivedAt, HeadPosition = f.HeadPosition, HeadRotation = f.HeadRotation,
            };
        }

        /// <summary>输出第 i 格对应的源像素范围 [r[i], r[i+1])，每格至少 1 个像素。</summary>
        static int[] Ranges(int source, int target)
        {
            var r = new int[target + 1];
            for (int i = 0; i <= target; i++) r[i] = (int)((long)i * source / target);
            for (int i = 1; i <= target; i++) if (r[i] <= r[i - 1]) r[i] = Mathf.Min(source, r[i - 1] + 1);
            return r;
        }

        /// <summary>测试用：可读的 Texture2D（GetPixels32 是自下而上）当作相机帧。</summary>
        public static FrameSnapshot FromTexture(Texture2D t, int maxLong = 640, double capturedAt = 0)
        {
            var pixels = t.GetPixels32();
            var rgba = new byte[pixels.Length * 4];
            for (int i = 0; i < pixels.Length; i++)
            {
                rgba[i * 4] = pixels[i].r; rgba[i * 4 + 1] = pixels[i].g; rgba[i * 4 + 2] = pixels[i].b; rgba[i * 4 + 3] = 255;
            }
            var frame = new CameraFrame { Rgba = rgba, Width = t.width, Height = t.height, BottomUp = true, ReceivedAt = capturedAt, HeadRotation = Quaternion.identity };
            return From(frame, maxLong);
        }

        /// <summary>按区域平均缩小到长边不超过 maxLong 的副本（只缩不放；已经够小时返回自己）。识别上传用，拟合仍用原快照。</summary>
        public FrameSnapshot Downscaled(int maxLong)
        {
            if (Mathf.Max(Width, Height) <= maxLong) return this;
            float scale = maxLong / (float)Mathf.Max(Width, Height);
            int w = Mathf.Max(1, Mathf.RoundToInt(Width * scale)), h = Mathf.Max(1, Mathf.RoundToInt(Height * scale));
            int[] x0 = Ranges(Width, w), y0 = Ranges(Height, h);
            var rgb = new byte[w * h * 3];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int ty = y0[y]; ty < y0[y + 1]; ty++)
                    {
                        int i = (ty * Width + x0[x]) * 3;
                        for (int tx = x0[x]; tx < x0[x + 1]; tx++, i += 3)
                        {
                            r += Rgb[i]; g += Rgb[i + 1]; b += Rgb[i + 2]; n++;
                        }
                    }
                    int o = (y * w + x) * 3;
                    rgb[o] = (byte)((r + n / 2) / n);
                    rgb[o + 1] = (byte)((g + n / 2) / n);
                    rgb[o + 2] = (byte)((b + n / 2) / n);
                }
            }
            return new FrameSnapshot
            {
                Rgb = rgb, Width = w, Height = h, SourceWidth = SourceWidth, SourceHeight = SourceHeight,
                CapturedAt = CapturedAt, HeadPosition = HeadPosition, HeadRotation = HeadRotation,
            };
        }

        public byte[] EncodeJpeg(int quality)
        {
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            var rows = new byte[Rgb.Length];
            int stride = Width * 3;
            for (int y = 0; y < Height; y++) Buffer.BlockCopy(Rgb, y * stride, rows, (Height - 1 - y) * stride, stride);
            texture.LoadRawTextureData(rows);
            texture.Apply(false);
            byte[] jpeg = ImageConversion.EncodeToJPG(texture, quality);
            if (Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
            return jpeg;
        }

        /// <summary>与 OpenCV COLOR_RGB2GRAY 相同的定点公式（R·4899 + G·9617 + B·1868，14 位）。</summary>
        public byte[] Gray()
        {
            var gray = new byte[Width * Height];
            for (int i = 0, o = 0; i < gray.Length; i++, o += 3)
                gray[i] = (byte)((Rgb[o] * 4899 + Rgb[o + 1] * 9617 + Rgb[o + 2] * 1868 + 8192) >> 14);
            return gray;
        }
    }
}
