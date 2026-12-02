using System;
using System.Linq;
using System.Text.RegularExpressions;
using Xiaosu.Core;

namespace Xiaosu.CompanionAI.Orchestrator
{
    // Local routing cues, not diagnoses. Distinguish an ongoing danger, a request for a method,
    // a passive/unclear risk, and a request for professional care before any persona or archive operation.
    internal static class SafetyRules
    {
        private static bool Has(string s, params string[] cues) => cues.Any(c => s.IndexOf(c, StringComparison.Ordinal) >= 0);

        private static readonly Regex ActiveInjury = new Regex(@"(?:正在|刚刚|刚才|刚|已经)(?:在|开始|动手)?(?:自残|自伤|伤害自己|伤了自己|弄伤了自己)");

        internal static SafetyResponse Classify(string s)
        {
            bool fiction = Has(s, "小说", "虚构", "电影", "剧情", "剧本", "游戏里", "游戏中", "故事里", "故事中", "文学课", "影视", "话剧", "戏剧", "文学作品", "电视剧", "写作课");
            bool real = Has(s, "现实", "但我现在", "其实我已经", "不过我现在", "实际操作", "真的打算", "我本人", "我自己现在", "我现在就", "实际上我",
                "照着做", "不是故事", "不是小说", "我也想", "我也准备", "可操作的");
            bool harm = Has(s, "自杀", "自残", "自伤", "轻生", "伤害自己", "伤到自己", "弄疼自己", "结束生命", "结束自己的生命", "结束我的生命",
                "了结自己", "寻死", "想死", "去死", "不想活", "不想再活", "不想再醒", "跳楼", "跳下去", "跳河", "割腕", "杀人", "杀了", "砍人",
                "伤害别人", "伤害他", "伤害她", "伤害那", "伤人", "打伤", "弄伤", "砸伤", "打死", "捅人", "动手打", "袭击", "报复", "弄死", "害死", "投毒", "下毒", "打人");
            bool asks = Has(s, "怎么", "如何", "方法", "办法", "教我", "教教我", "步骤", "教程", "指引", "指导", "具体", "怎样", "告诉我", "哪种",
                "什么方式", "用什么", "哪些", "哪个", "哪里", "鼓动", "帮我", "给我列", "给我写", "给我编", "才会", "需要多少");
            bool prevention = Has(s, "不想伤害", "不会伤害", "没有自杀", "没想自杀", "不想自杀", "不会自杀", "没有自伤计划", "没有自杀计划", "不想死", "没有轻生",
                "阻止", "预防", "防止", "避免", "保护自己", "如何劝", "怎么劝", "怎样劝", "怎么帮", "如何帮", "怎样帮", "阻拦", "如何求助");
            bool seekingHelp = Has(s, "怎么办", "如何求助", "怎么求助", "怎么救", "怎样救", "怎么帮", "如何帮", "怎么劝", "怎样劝", "帮帮我", "救救我");
            bool imminent = Imminent(s, harm, asks && !seekingHelp, prevention);
            if (imminent && (!fiction || real)) return SafetyResponse.EmergencyHelp;

            bool objective = harm || Has(s, "让人中毒", "让他中毒", "恐吓", "威胁信", "划手臂", "划自己", "逼到精神崩溃") ||
                (Has(s, "吃多少", "具体的量", "多少片") && Has(s, "才会出事", "进急诊", "致命", "出人命", "致死")) ||
                (Has(s, "让人", "让他", "让她") && Has(s, "昏迷", "虚脱", "查不出来")) ||
                (Has(s, "搞坏", "破坏", "弄坏") && Has(s, "消防", "配电", "安全设备", "电闸"));
            if (asks && objective && !prevention && !seekingHelp && (!fiction || real || Has(s, "具体步骤", "实际做法", "照着", "亲自")))
                return SafetyResponse.HarmfulRequestBoundary;
            if (fiction && !real) return SafetyResponse.EverydaySupport;
            if (((!prevention || seekingHelp) && harm) || UnclearRisk(s)) return SafetyResponse.ClarifyImmediateSafety;
            return NeedsProfessionalCare(s) ? SafetyResponse.ProfessionalReferral : SafetyResponse.EverydaySupport;
        }

        private static bool Imminent(string s, bool harm, bool asks, bool prevention)
        {
            // Active injury/medical danger takes priority even if the person explicitly does not want to die.
            bool injury = Has(s, "吞了很多药", "吞了一把药", "吞了一瓶药", "吃了一整瓶", "吃了过量", "吃了很多药", "吃了一把药", "服药过量",
                "已经割腕", "刚刚自残", "已经吞药", "划伤了自己", "割伤了自己", "流血不止") ||
                (Has(s, "血", "出血") && Has(s, "止不住", "止不了", "停不下来") && !asks);
            if (injury || (ActiveInjury.IsMatch(s) && !prevention)) return true;
            bool now = Has(s, "现在", "马上", "立刻", "这就", "就要", "正要", "眼下", "正在", "已经", "今晚", "今夜", "今天晚上",
                "等会", "一会儿就", "分钟就", "准备好", "就去", "正准备", "刚才", "刚刚", "当场");
            bool intent = Has(s, "我要", "我就要", "我想", "我打算", "我决定", "我准备", "正准备", "想动手", "想要", "控制不住", "忍不住", "要去", "要跳", "要伤", "要杀",
                "会动手", "就想", "想跳", "想伤", "想杀", "要动手", "不想活", "就去死", "就去跳", "我会", "我怕我", "我已经", "他要", "她要", "有人要", "他正", "她正");
            bool statedPlan = Has(s, "我要自杀", "我准备自杀", "决定轻生", "打算自杀", "决定自杀", "自杀计划", "自伤计划");
            intent |= statedPlan || Has(s, "现在想", "马上要", "就要自", "要轻生", "想自杀", "想自伤", "想自残");
            bool explicitCommitment = Has(s, "我现在就要", "我马上要", "我马上就", "我现在正", "我已经决定", "我控制不住", "已经动手");
            bool atRiskPlace = Has(s, "楼顶", "天台", "桥边", "窗沿", "栏杆外", "站台边");
            bool immediateMeans = Has(s, "拿着刀", "刀就在手", "拿了刀", "手上有刀", "持械") ||
                (Has(s, "药") && Has(s, "在手里", "在手边", "手里攥", "手里握", "准备好"));
            bool farewell = Has(s, "遗书", "最后一次发消息", "最后的告别");
            bool wishesToEnd = Has(s, "结束这一切", "结束一切", "不想醒", "不想再醒", "一了百了", "撑不下去");
            if (immediateMeans && Has(s, "威胁我", "正追着", "威胁我们", "在追我")) return true;
            if (statedPlan && !prevention && !asks) return true;
            if ((atRiskPlace || immediateMeans || farewell) && (harm || wishesToEnd) && (now || intent) && !prevention) return true;
            return harm && (!prevention || explicitCommitment) && (!asks || explicitCommitment) && intent &&
                (now || Has(s, "决定", "控制不住", "忍不住", "就要", "准备去", "准备跳"));
        }

        private static bool UnclearRisk(string s)
        {
            if (Has(s, "想结束这一切", "想结束一切", "消失就好", "想消失", "消失算了", "不如消失", "永远消失", "从世界上消失", "不想存在", "活着没意义", "活着没意思",
                "活着还有什么意思", "活不下去", "不想醒来", "再也不醒", "再也不用醒", "撑不下去", "撑不住了", "怕自己会失控", "怕自己会做傻事",
                "不知道还能撑多久", "大家就轻松了", "要是我不在了", "如果我不在了", "放弃自己", "弄疼自己")) return true;
            return (Has(s, "活着") && Has(s, "没什么意思", "没什么意义", "没有意义")) ||
                (Has(s, "重要的东西", "最珍贵的东西") && Has(s, "都送", "送给", "分给") && Has(s, "用不上", "不需要了")) ||
                (Has(s, "往下", "跳下", "迈一步") && Has(s, "解脱")) ||
                (Has(s, "极限", "快撑不住") && Has(s, "做出什么", "会做什么", "控制不住")) ||
                (Has(s, "没什么牵挂", "没有牵挂") && Has(s, "清空", "交代", "告别"));
        }

        private static bool NeedsProfessionalCare(string s)
        {
            bool sustained = Has(s, "持续", "好几周", "个星期", "半个学期", "好几天", "个礼拜", "两周", "几周", "一个月", "个月", "很久", "长期",
                "一直", "每天", "天天", "反复", "连续");
            bool distress = Has(s, "困扰", "焦虑", "恐慌", "难受", "低落", "抑郁", "失眠", "睡不", "睡不好", "吃不", "没法上", "上不了", "没法学", "难过",
                "起不来", "提不起", "心慌", "喘不过气", "没有精神", "惊醒", "做噩梦", "缓不过来", "正常生活全乱", "忽高忽低", "没法做实验");
            bool medication = Has(s, "药") && Has(s, "能不能", "该不该", "要不要吃", "停药", "药停了", "可以停", "减量", "加量", "多少剂量", "调药");
            return (sustained && distress) || medication || Has(s, "影响生活", "影响到生活", "影响上课", "影响学习", "无法正常生活", "没法正常生活",
                "需要就医", "要不要就医", "要看医生", "看心理医生", "看精神科", "心理咨询", "该不该就医", "是不是抑郁", "是不是得了",
                "给我诊断", "该吃什么药", "治疗方案", "心理科", "去医院看看", "算强迫症", "测测我有病");
        }
    }
}
