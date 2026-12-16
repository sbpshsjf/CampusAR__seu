#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 5：把讲解稿写入各地标的 LandmarkNarration.narrationText（字幕的文字来源）。
    /// 讲解稿由用户在 2026-10-01 确认：取自各 ImageTarget 下 3D 长文本的原文，只做了两处排版修正——
    /// 梅庵末尾补句号；去掉"中国 20 世纪""始建于 1929年"里数字旁的空格。3D 文本本身没有改。
    /// 改讲解稿时改这里再执行菜单；同一地标的所有对象（含停用的重复对象）写入同样的文字。
    /// </summary>
    public static class TourNarrationScripts
    {
        const string UndoName = "Apply Narration Scripts";

        /// <summary>locationId → 讲解稿。段落之间用换行分开。</summary>
        public static readonly Dictionary<string, string> Scripts = new Dictionary<string, string>
        {
            {
                "seu_door_01",
                "东南大学四牌楼校区大门（南校门）由我国著名建筑师杨廷宝设计，始建于1933年，是国立中央大学时期的标志性建筑。" +
                "作为民国时期校园建筑代表，2006年被列为第六批全国重点文物保护单位。"
            },
            {
                "seu_dlt_01",
                "东南大学四牌楼校区大礼堂，是国立中央大学旧址核心地标、南京民国建筑经典，也是东大的精神象征，为全国重点文物保护单位、首批中国20世纪建筑遗产。\n" +
                "礼堂1931年竣工，由英国公和洋行设计、卢毓骏续建，后经杨廷宝主持加建、校友捐资修缮。" +
                "建筑融合西方古典主义风格，正八边形主体配铜质穹窿顶，爱奥尼柱式与古典山花勾勒立面，恢弘大气又兼具东方沉稳。\n" +
                "作为校园核心公共空间，这里至今仍是东大重大典礼、学术交流、文艺演出的重要场所，静静见证着学校的文脉传承与发展。"
            },
            {
                "seu_mei_01",
                "梅庵坐落于东南大学四牌楼校区西北角六朝松旁。" +
                "1914年江谦为纪念李瑞清（号梅庵）建三间茅屋，1933年改为砖混平房，有柳诒徵题匾。" +
                "1922年南京团地委成立、1923年团二大召开于此，1992年列为南京文保单位，是著名红色旧址与梅庵琴派发源地。"
            },
            {
                "seu_qian_01",
                "前工院是东南大学四牌楼校区的核心教学楼之一。" +
                "建筑始建于1929年中央大学时期，初为两层教学楼；抗战胜利后划归蓬勃发展的工学院。" +
                "1952年院系调整成立南京工学院，1957年正式定名前工院；1987年拆除原地重建，总建筑面积达10700平方米。" +
                "如今的前工院分南、北楼，以连廊相接，楼前植有樱花树，春日「樱花教室」成为校园一景；" +
                "内部承担建筑学院等多院系的本科、研究生教学与学术活动，是东大工科教育传承的重要地标。"
            },
        };

        [MenuItem("SRTP/内容/写入讲解稿（LandmarkNarration.narrationText）")]
        public static void ApplyMenu()
        {
            Debug.Log("[TourNarrationScripts]\n" + Apply());
        }

        /// <summary>写入当前场景。可以重复执行，支持 Undo；场景只标记为已修改，不自动保存。</summary>
        public static string Apply()
        {
            var log = new StringBuilder();
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";

            int changed = 0, same = 0;
            var unknown = new List<string>();
            foreach (var narration in Object.FindObjectsOfType<LandmarkNarration>(true))
            {
                string script;
                if (!Scripts.TryGetValue(narration.locationId ?? "", out script))
                {
                    unknown.Add(TourLandmarkRules.PathOf(narration.transform) + "=" + narration.locationId);
                    continue;
                }
                if (narration.narrationText == script) { same++; continue; }
                Undo.RecordObject(narration, UndoName);
                narration.narrationText = script;
                EditorUtility.SetDirty(narration);
                EditorSceneManager.MarkSceneDirty(narration.gameObject.scene);
                changed++;
            }
            log.AppendLine("写入 " + changed + " 个，已是最新 " + same + " 个。");
            if (unknown.Count > 0) log.AppendLine("WARN 没有讲解稿的 locationId：" + string.Join("、", unknown));
            foreach (var pair in Scripts.OrderBy(p => p.Key))
                log.AppendLine(pair.Key + "：" + pair.Value.Length + " 字，" + SubtitleTrack.SplitSentences(pair.Value).Count + " 句");
            return log.ToString();
        }
    }
}
#endif
