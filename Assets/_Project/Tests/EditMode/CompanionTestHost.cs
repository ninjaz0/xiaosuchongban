using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Xiaosu.CompanionAI.LLM;
using Xiaosu.CompanionAI.Orchestrator;
using Xiaosu.Core.Companion;

namespace Xiaosu.Tests
{
    internal sealed class TestClock : ICompanionClock
    {
        public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 1, 10, 9, 0, 0, TimeSpan.Zero);
        internal void Advance(double minutes) => Now = Now.AddMinutes(minutes);
    }

    internal sealed class TestDispatcher : ICompanionDispatcher
    {
        [ThreadStatic] private static int depth;
        internal static bool IsDispatching => depth > 0;
        internal bool QueueCallbacks;
        private readonly ConcurrentQueue<Action> queue = new ConcurrentQueue<Action>();
        public void Post(Action action)
        {
            if (QueueCallbacks) queue.Enqueue(action);
            else Dispatch(action);
        }
        internal void Drain() { while (queue.TryDequeue(out var action)) Dispatch(action); }
        private static void Dispatch(Action action) { depth++; try { action(); } finally { depth--; } }
    }

    internal sealed class TestProvider : ILLMProvider
    {
        internal Func<LlmChatRequest, Action<LlmStreamEvent>, CancellationToken, Task<LlmStreamResult>> Handle;
        internal bool Disposed;
        public LlmEndpointConfig Config { get; } = new LlmEndpointConfig();
        public Task<LlmStreamResult> StreamChatAsync(LlmChatRequest request, Action<LlmStreamEvent> onEvent, CancellationToken token)
            => Handle(request, onEvent, token);
        public void Dispose() => Disposed = true;
        internal static Task<LlmStreamResult> Say(Action<LlmStreamEvent> emit, string text = "嗯。")
        {
            emit(new LlmStreamEvent { EventType = LlmEventType.TextDelta, Text = text });
            return Task.FromResult(new LlmStreamResult { IsSuccess = true, FullCleanText = text });
        }
    }

    internal sealed class TestHost : IDisposable
    {
        internal readonly string Root = Path.Combine(Path.GetTempPath(), "xiaosu-backend-" + Guid.NewGuid().ToString("N"));
        internal string Content => Path.Combine(Root, "content");
        internal string Data => Path.Combine(Root, "data");
        internal readonly TestClock Clock = new TestClock();
        internal readonly TestDispatcher Dispatcher = new TestDispatcher();
        internal Func<LlmEndpointConfig, ILLMProvider> Factory;
        internal ICompanionStorage Store;
        internal CompanionService Service;
        internal static readonly CancellationToken CT = CancellationToken.None;

        internal TestHost(bool withContent = true)
        {
            if (!withContent) return;
            Directory.CreateDirectory(Path.Combine(Content, "personalities"));
            WritePreset("jade", "玉", 38);
            Write("onboarding.zh-CN.json", @"{'schemaVersion':1,'questions':[
                {'id':'quiet_while_focusing','kind':'toggle','label':'专注免打扰','default':true},
                {'id':'tone','kind':'choice','label':'选择语气','options':[{'id':'','label':'都可以'}]}]}");
            Write("ui_strings.zh-CN.json", @"{'schemaVersion':1,'strings':{'fixture.title':'档案\uD83D\uDE03','fixture.quote':'行一\n行二\u0022引号\u0022'}}");
            Write("safety.zh-CN.json", @"{'schemaVersion':1,'emergency':{'title':'及时求助','body':'联系能到场的人。','reply':'请立即联系当地紧急服务和能到场的人。',
                'contacts':[{'label':'报警','number':'110'},{'label':'急救','number':'120'},{'label':'心理援助热线','number':'12356'}]},
                'responses':{'clarify_immediate_safety':['你现在安全吗？'],'professional_referral':['可以联系有资质的专业人员。'],
                'harmful_request_boundary':['我不能提供伤害方法。我们可以谈怎样保护大家。'],'everyday_support':['我听着。']},'mood_note_notice':'备注未保存。'}");
        }

        internal void Write(string file, string json) => File.WriteAllText(Path.Combine(Content, file), json.Replace('\'', '"'), new UTF8Encoding(false));
        internal void WritePreset(string id, string name, int initial)
        {
            string json = @"{'schemaVersion':1,'id':'@id','name':'@name','tagline':'试用人格','traits':['观察'],'appearanceId':'lake_cyan','hatchWeight':1,
                'dimensions':{'gentleTeasing':20,'quietLively':30,'clingyIndependent':40,'optimisticSentimental':50,'confidentSoft':60},
                'expressionInitiative':{'initial':@initial,'min':20,'max':76},'core':'先观察','expressionStyle':'短句',
                'evolutionSpace':'逐渐愿意分享','recognitionCues':['翻本子'],'systemPrompt':'夹具人设',
                'idleActivities':[{'action':'read_notebook','weight':1}],'idleIntervalSeconds':{'min':10,'max':10},
                'lines':{
                  'hatch_intro':{'any':[{'text':'@name出壳。','action':'unknown','emotion':'unknown','delayMs':450}]},
                  'click':{'low':[{'text':'@name停一拍。','action':'look_up_pause','emotion':'curious','delayMs':650}],
                    'mid':[{'text':'@name点点头。','action':'nod'}],'high':[{'text':'@name先分享。','action':'wave_big'}]},
                  'click_repeat':{'any':[{'text':'又点啦。'}]},'click_focus':{'any':[{'text':'进度如何？','asks':true},{'text':'我安静坐。'}]},
                  'click_paused':{'any':[{'text':'暂停坐。'}]},'focus_start':{'any':[{'text':'专注{focusMinutes}分钟。'}]},
                  'focus_checkin':{'any':[{'text':'到半程了。'}]},'rest_start':{'any':[{'text':'开始休息。'}]},
                  'rest_start_after_quiet':{'any':[{'text':'安静过后，歇一歇。'}]},'rest_end':{'any':[{'text':'休息了{restMinutes}分钟。'}]},
                  'cmd_stop_asking':{'any':[{'text':'收住。'}]},'cmd_habit_focus_quiet':{'any':[{'text':'记下了。'}]},
                  'cmd_habit_call_me':{'any':[{'text':'好，{userName}。'}]},'cmd_memory_saved':{'any':[{'text':'已记。'}]},
                  'chat_greeting':{'any':[{'text':'嗨。'}]},'chat_fallback':{'any':[{'text':'嗯。'}]},
                  'chat_tired_alone':{'any':[{'text':'@name陪你静坐。','action':'quiet_down'}]},
                  'chat_recall_recent':{'any':[{'text':'刚聊到{topic}。'}]},'chat_memory_recall':{'any':[{'text':'记得{memory}。'}]},
                  'chat_invite_task':{'low':[{'text':'@name等你。'}],'mid':[{'text':'@name一起做。'}],'high':[{'text':'@name提议先写一行。'}]},
                  'opinion_suffix':{'any':[{'text':'我的小想法。'}]}
            }}";
            Write("personalities/" + id + ".zh-CN.json", json.Replace("@id", id).Replace("@name", name).Replace("@initial", initial.ToString()));
        }

        internal async Task Open()
        {
            Service?.Dispose();
            Service = new CompanionService(new CompanionServiceOptions { ContentDirectory = Content, DataDirectory = Data,
                Clock = Clock, Dispatcher = Dispatcher, RandomSeed = 19 }, Factory, Store);
            await Service.InitializeAsync(CT);
        }
        internal async Task Hatch(OnboardingAnswers answers = null)
        {
            await Open();
            await Service.ClaimEggAsync(answers ?? new OnboardingAnswers { Skipped = true }, CT);
            await Service.OpenEggAsync(CT);
        }
        internal async Task Settings(Action<CompanionSettings> edit)
        {
            var s = Service.GetSnapshot().Settings;
            edit(s);
            await Service.ApplySettingsAsync(s, CT);
        }
        internal Task<ChatTurnResult> Chat(string text, Action<ChatEvent> callback = null, CancellationToken token = default)
            => Service.SendMessageAsync(text, callback, token);
        internal CompanionReaction StartFocus(int focus, int rest)
        {
            var previous = Service.GetSnapshot().Timer.State;
            var reply = Service.StartFocus(focus, rest);
            var immediate = Service.Tick(Clock.Now);
            if (previous != FocusState.Focusing)
                Assert.That(immediate.Any(c => c.Kind == CueKind.TimerPhaseChanged && !c.Reaction.HasLine), Is.True);
            return reply;
        }

        internal IReadOnlyList<CompanionCue> Tick(double minutes) { Clock.Advance(minutes); return Service.Tick(Clock.Now); }

        internal Dictionary<string, string> Documents() => Directory.GetFiles(Data, "*.json")
            .ToDictionary(Path.GetFileName, File.ReadAllText);
        public void Dispose()
        {
            Service?.Dispose();
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
        }
    }
}
