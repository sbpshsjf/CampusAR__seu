#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SRTP.Tour.Research;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 龙铃音色（2026-10-23）：导出 5 段讲解稿和字幕分句，交给电脑上的 gen_narration.py 用龙铃逐句合成、拼接，
    /// 写回原来的音频文件（文件名和 .meta 不变）和 Assets/Resources/Subtitles/&lt;locationId&gt;.json（手工时间点）。
    /// 讲解稿取自 TourNarrationScripts.Scripts（字幕也用这份），练习点取研究配置 research_config.json 的 practice.narrationText。
    /// 分句用 SubtitleTrack.SplitSentences，与运行时字幕完全相同，所以时间点文件的条数和文字必然对得上。
    /// 改了讲解稿后：先执行 TourNarrationScripts 的菜单写进场景，再导出、重新合成。
    /// </summary>
    public static class TourLonglingNarration
    {
        public struct Entry
        {
            public string locationId;
            public string file;
            public string text;
        }

        static readonly string[][] Files =
        {
            new[] { "seu_door_01", "Assets/Audio/GateIntro.MP3" },
            new[] { "seu_dlt_01", "Assets/Audio/HallIntro.MP3" },
            new[] { "seu_mei_01", "Assets/Audio/MeiIntro.MP3" },
            new[] { "seu_qian_01", "Assets/Audio/QianIntro.MP3" },
        };

        /// <summary>5 段讲解：4 个地标 + 练习点（locationId、音频文件、讲解稿）。</summary>
        public static List<Entry> Entries()
        {
            var result = new List<Entry>();
            foreach (var pair in Files) result.Add(new Entry { locationId = pair[0], file = pair[1], text = TourNarrationScripts.Scripts[pair[0]] });
            ResearchConfig.Reload();
            var config = ResearchConfig.Load();
            string practice = config != null && config.Data != null && config.Data.practice != null ? config.Data.practice.narrationText ?? "" : "";
            result.Add(new Entry { locationId = ResearchConfig.PracticePlaceId, file = ApplyResearchUI.PracticeAudioPath, text = practice });
            return result;
        }

        [MenuItem("SRTP/龙铃/导出讲解稿")]
        static void ExportMenu()
        {
            string path = EditorUtility.SaveFilePanel("导出讲解稿", "D:/SRTP_pico_backups", "讲解稿导出", "json");
            if (!string.IsNullOrEmpty(path)) Debug.Log("[TourLonglingNarration] " + Export(path));
        }

        /// <summary>写出 [{ "locationId", "file", "sentences": [...] }, ...]（UTF-8 无 BOM），返回一行摘要。MCP 直接调用。</summary>
        public static string Export(string path)
        {
            var sb = new StringBuilder("[\n");
            var entries = Entries();
            var counts = new List<string>();
            for (int i = 0; i < entries.Count; i++)
            {
                var sentences = SubtitleTrack.SplitSentences(entries[i].text, SubtitleTrack.DefaultDelimiters);
                counts.Add(entries[i].locationId + " " + sentences.Count + " 句");
                sb.Append("  {\"locationId\": ").Append(Quote(entries[i].locationId)).Append(", \"file\": ").Append(Quote(entries[i].file)).Append(", \"sentences\": [");
                sb.Append(string.Join(", ", sentences.Select(Quote).ToArray()));
                sb.Append("]}").Append(i + 1 < entries.Count ? ",\n" : "\n");
            }
            sb.Append("]\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return "导出 " + entries.Count + " 段：" + string.Join("，", counts.ToArray()) + " → " + path;
        }

        static string Quote(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in value ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
#endif
