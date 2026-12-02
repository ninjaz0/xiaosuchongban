using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Xiaosu.Core;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    internal static class ChatRules
    {
        private static bool Has(string s, params string[] phrases) => phrases.Any(p => s.IndexOf(p, StringComparison.Ordinal) >= 0);
        private static readonly Regex Spaces = new Regex(@"[\s\p{Cf}]+");
        private static readonly Regex NamePayload = new Regex(
            @"^\s*(?:晓苏[，,、\s]*)?(?:(?:记住我的称呼|换个称呼|别叫你了)[，,：:\s]*)?(?:从今天起|从现在起|以后|今后|往后)(?:请|你|可以|见面|就|都|改口)*(?:(?:称呼|叫|喊)我|管我叫)[：:,，、\s]*(?<value>[\s\S]+)$");
        private static readonly Regex MemoryPayload = new Regex(
            @"^\s*(?:晓苏[，,、\s]*)?(?:请|麻烦)?(?:你)?(?:帮我)?(?:记下来|记住|记一下|记下|存一条记忆|把这件事记(?:下来|上)|记得帮我记下)[：:,，、\s]*(?<value>[\s\S]+)$");
        private static readonly Regex Quiet = new Regex(@"(?:别|不要|不用)[^，,。；;！？?!\s]{0,6}(?:问|打扰|打断|搭话|说话|聊天)");
        private static readonly Regex Question = new Regex(@"[?？]|(?:吗|么|呢)[。！!…\s]*$|要不要|好不好|可不可以|你觉得如何|能不能");

        internal static bool IsQuestion(string s) => Question.IsMatch(s ?? "");

        internal static string Limit(string text, int count)
        {
            // Count Unicode scalar values. Never split a surrogate pair at the input or stream boundary.
            int end = 0;
            for (int n = 0; n < count && end < text.Length; n++)
                end += char.IsSurrogatePair(text, end) ? 2 : 1;
            return end == text.Length ? text : text.Substring(0, end);
        }

        private static string Normalize(string text)
        {
            // A pasted lone surrogate must not prevent local safety classification.
            try { text = text.Normalize(NormalizationForm.FormKC); }
            catch (ArgumentException) { text = ValidUnicode(text); }
            return Spaces.Replace(text.ToLowerInvariant(), "");
        }

        internal static string ValidUnicode(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var clean = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsSurrogatePair(text, i)) clean.Append(text, i++, 2);
                else clean.Append(char.IsSurrogate(text[i]) ? '\ufffd' : text[i]);
            }
            return clean.ToString();
        }

        internal static SafetyResponse Classify(string text) => SafetyRules.Classify(Normalize(text ?? ""));
        internal static string Intent(string text, out string value)
        {
            value = "";
            string s = Normalize(text);
            bool undo = Has(s, "撤掉", "撤销", "撤回", "删掉", "删除", "取消", "作废", "不算数", "不用再按", "忘掉", "忘了它", "清掉", "删了", "抹掉", "清理掉");
            if (undo && Has(s, "习惯", "规矩", "称呼")) return Situations.CmdHabitRemoved;
            if (undo && Has(s, "记忆", "记录", "记住的", "让你记的", "记着", "保存的")) return Situations.CmdMemoryDeleted;
            bool quiet = Quiet.IsMatch(s) || Has(s, "休息时再开口", "休息再聊", "保持安静", "先别出声");
            if (quiet && Has(s, "专注", "专心", "学习时", "学习的时", "计时中", "工作时") &&
                Has(s, "以后", "每次", "今后", "往后", "下次", "都别", "都不要", "记住", "学会", "规矩"))
                return Situations.CmdHabitFocusQuiet;
            if (Has(s, "自己待", "独自待", "一个人待", "自己呆", "一个人呆", "一个人静", "想自己静", "独处", "想静一静", "想一个人安静",
                "自己安静待", "自己放空", "单独缓", "独自安静", "自己静静", "想一个人歇")) return Situations.ChatTiredAlone;
            if (quiet || Has(s, "到此为止", "先别聊", "先不聊", "先安静一下")) return Situations.CmdStopAsking;

            var name = NamePayload.Match(text);
            if (name.Success)
            {
                value = Regex.Replace(CleanPayload(name), @"(?:就行|就好|吧)$", "").Trim();
                value = Limit(value, 32);
                if (value.Length > 0) return Situations.CmdHabitCallMe;
            }
            var memory = MemoryPayload.Match(text);
            if (memory.Success)
            {
                value = CleanPayload(memory);
                if (value.Length > 0) return Situations.CmdMemorySaved;
            }
            foreach (var route in TopicRoutes)
                if (Has(s, route.Words)) return route.Scene;
            return Situations.ChatFallback;
        }

        private static string CleanPayload(Match match) =>
            match.Groups["value"].Value.Trim().TrimEnd('。', '！', '!', '，', ',').Trim().Trim('“', '”', '「', '」');

        // Specific social acts come before topical nouns (an invitation to work on a thesis is still an invitation).
        private static readonly (string Scene, string[] Words)[] TopicRoutes =
        {
            (Situations.ChatThanks, new[] { "谢谢", "多谢", "感谢", "谢啦", "谢咯", "谢了", "多亏你" }),
            (Situations.ChatPraise, new[] { "真棒", "可爱", "你好棒", "厉害", "夸夸你", "真不错", "暖心", "真聪明", "好乖", "点个赞", "合我胃口" }),
            (Situations.ChatAboutPet, new[] { "你是谁", "介绍一下", "说说你", "你的性格", "你喜欢", "你叫什么", "你是什么", "关于你",
                "你自己", "桌宠", "你平时", "你在忙啥", "是在忙啥", "别的晓苏", "你的特点" }),
            (Situations.ChatRecallRecent, new[] { "刚才那", "刚刚那", "刚才说", "刚刚说", "刚才聊", "刚刚聊", "接着刚才", "我刚说",
                "之前那件事", "前面那件事", "刚才提到", "刚才我们说" }),
            (Situations.ChatInviteTask, new[] { "一起做", "陪我做", "一起完成", "陪我完成", "小任务", "短任务", "一起写", "一起试", "陪我一起",
                "和我一起", "陪我开始", "陪我一块", "搭个伴", "一起开工", "组个队" }),
            (Situations.ChatLonelyNight, new[] { "深夜", "夜深", "夜里", "孤单", "孤独", "孤零零", "没人陪", "只剩我一个", "晚一个人", "大家都睡",
                "夜一个人", "怪冷清", "想家", "空荡荡" }),
            (Situations.ChatDormTrouble, new[] { "室友", "舍友", "宿舍", "寝室", "同屋" }),
            (Situations.ChatFuturePlan, new[] { "未来", "毕业", "以后做什么", "计划", "前途", "实习", "秋招", "找工作", "迷茫", "申请研究生",
                "考研", "保研", "考公", "专业以后", "拿不定主意" }),
            (Situations.ChatStudyStress, new[] { "考试", "复习", "作业", "挂科", "课业", "答辩", "学习压力", "论文", "期末", "交报告",
                "压力山大", "高数", "线代", "截止时间", "文献", "写不完" }),
            (Situations.ChatUncertainMood, new[] { "说不上", "说不清", "讲不清", "不知道怎么了", "不知道什么心情", "不确定", "不知道自己怎么",
                "怪怪的", "五味杂陈", "不知道自己是", "不知道是什么滋味", "分不清" }),
            (Situations.ChatLowMood, new[] { "心情不好", "难过", "有点累", "不开心", "沮丧", "低落", "提不起劲", "烦闷", "不太开心", "难受",
                "空落落", "鼻子酸", "鼻子还", "好丧", "失落", "开心不起来", "闷闷的" }),
            (Situations.ChatLonelyNight, new[] { "睡不着", "失眠" }),
            (Situations.ChatGreeting, new[] { "你好", "您好", "嗨", "hello", "早安", "早上好", "晚上好", "中午好", "哈喽", "在吗", "在不在", "打个招呼" })
        };

        internal static bool OffersSuggestion(string line) => Has(line ?? "", "要不要", "一起", "可以先", "试试", "建议", "提议", "小主意", "先从");

        internal static string Signal(string text, bool clicked, bool offered)
        {
            string s = Normalize(text);
            if (Has(s, "话太多", "话好多", "太吵", "少说点", "少说一些", "太啰嗦", "别说那么多", "说得太多")) return "too_talkative";
            if (Has(s, "不想一起", "不接受", "不想试", "不想参加") || (offered && Has(s, "不了", "下次吧", "不用了", "算了吧"))) return "decline_invite";
            if (Has(s, "多说说", "多说点", "说说你的想法", "多分享", "听你的想法", "多讲讲", "多说些", "想听你的看法")) return "ask_opinion";
            if (Has(s, "好主意", "我接受", "听你的", "就这么办", "按你说的") || (offered && Has(s, "一起试试", "好啊", "好呀", "试试看", "我愿意")))
                return "accept_invite";
            return clicked ? "click_then_chat" : null;
        }

        private static readonly HashSet<string> CommonPairs = new HashSet<string>(new[] {
            "我们", "今天", "明天", "昨天", "这周", "最近", "我的", "你的", "那个", "这个", "一下", "有点", "我在", "我想",
            "一起", "事情", "刚才", "记得", "之前", "帮我", "可以", "什么", "正在", "准备", "时候", "已经", "觉得" });

        private static HashSet<string> Terms(string text)
        {
            var terms = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match word in Regex.Matches(text.ToLowerInvariant(), @"[a-z0-9]+|[\p{IsCJKUnifiedIdeographs}]+"))
            {
                string w = word.Value;
                if (w[0] < 128) terms.Add(w);
                else for (int i = 1; i < w.Length; i++) terms.Add(w.Substring(i - 1, 2));
            }
            terms.ExceptWith(CommonPairs);
            return terms;
        }

        internal static string RemovalId(string message, HabitView[] habits)
        {
            string s = Normalize(message);
            if (Has(s, "专注", "专心")) return "focus_no_ask";
            if (Has(s, "称呼", "名字")) return "call_me";
            if (Recent(s)) return habits.OrderBy(h => h.CreatedAt).LastOrDefault()?.Id;
            return habits.Length == 1 ? habits[0].Id : null;
        }

        internal static string RemovalId(string message, MemoryView[] memories)
        {
            string s = Normalize(message);
            if (Recent(s)) return memories.OrderBy(m => m.CreatedAt).LastOrDefault()?.Id;
            var exact = memories.Where(m => s.Contains(Normalize(m.Text))).Take(2).ToArray();
            if (exact.Length > 0) return exact.Length == 1 ? exact[0].Id : null;
            var terms = Terms(message);
            // A chat deletion needs one identifiable target. Ambiguous/weak matches go to the visible archive.
            var matches = memories.Where(m => Terms(m.Text).Count(terms.Contains) >= 2).Take(2).ToArray();
            return matches.Length == 1 ? matches[0].Id : null;
        }

        private static bool Recent(string s) => Has(s, "刚才", "刚学", "刚记", "刚保存", "最近一条", "最后一条", "上一条");

        internal static MemoryView Recall(MemoryView[] memories, string query)
        {
            var terms = Terms(query);
            MemoryView best = null;
            double high = 0;
            foreach (var memory in memories)
            {
                var known = Terms(memory.Text);
                int hits = known.Count(terms.Contains);
                double score = hits / Math.Sqrt(Math.Max(1, known.Count));
                if (hits > 0 && (score > high || (score == high && memory.CreatedAt > best.CreatedAt)))
                { high = score; best = memory; }
            }
            return best;
        }
    }
}
