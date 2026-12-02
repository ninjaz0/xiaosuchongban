using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Xiaosu.Core.Companion;

namespace Xiaosu.Tests
{
    public sealed class CompanionBehaviorTests
    {
        [Test]
        public async Task A03_A04_IdleAndTimerWithoutProactiveTextAndExplicitControls()
        {
            using var h = new TestHost();
            await h.Hatch();
            var idle = h.Tick(1).Single();
            Assert.That(idle.Kind, Is.EqualTo(CueKind.IdleActivity));
            Assert.That(idle.Reaction.ActionId, Is.EqualTo(AvatarActions.ReadNotebook));
            Assert.That(idle.Reaction.HasLine, Is.False);
            Assert.That(h.Service.OnPetClicked().DelayBeforeLineMs, Is.EqualTo(650));
            h.Service.OnPetClicked();
            Assert.That(h.Service.OnPetClicked().Line, Is.EqualTo("又点啦。"));
            h.Clock.Advance(.1);
            Assert.That(h.Service.OnPetClicked().Line, Is.EqualTo("玉停一拍。"));
            Assert.That(h.Service.OnPetDragStarted().ActionId, Is.EqualTo(AvatarActions.Dangle));
            Assert.That(h.Service.OnPetDropped(new PetDropInfo { AttachedToWindow = true }).ActionId, Is.EqualTo(AvatarActions.PeekWindow));
            Assert.That(h.Service.OnPetDropped(new PetDropInfo()).ActionId, Is.EqualTo(AvatarActions.Land));
            Assert.That(h.Service.OnAttachedWindowLost(WindowLossReason.Minimized).ActionId, Is.EqualTo(AvatarActions.Fall));
            Assert.That(h.StartFocus(2, 1).Line, Is.EqualTo("专注2分钟。"));
            Assert.That(h.Service.OnPetClicked().Line, Is.EqualTo("我安静坐。"));
            Assert.That(h.Tick(1).All(c => !c.Reaction.HasLine), Is.True);
            var rest = h.Tick(1).Single();
            Assert.That(rest.Kind, Is.EqualTo(CueKind.TimerPhaseChanged));
            Assert.That(rest.Reaction.HasLine, Is.False);
            Assert.That(rest.Reaction.ActionId, Is.Not.Empty);
            Assert.That(h.Service.GetSnapshot().Timer.State, Is.EqualTo(FocusState.Resting));
            Assert.That(h.Tick(1).Single().Kind, Is.EqualTo(CueKind.TimerPhaseChanged));
            Assert.That(h.Service.GetSnapshot().Timer.State, Is.EqualTo(FocusState.Idle));
            await h.Service.SetMutedAsync(true, TestHost.CT);
            await h.Service.SetPausedAsync(true, TestHost.CT);
            Assert.That(h.Tick(20), Is.Empty);
            Assert.That(h.Service.OnPetClicked().Line, Is.EqualTo("暂停坐。"));
            Assert.That(h.Service.GetSnapshot().Settings.Muted, Is.True);
            Assert.That(h.Service.OnQuitRequested().HasLine, Is.True);
            h.StartFocus(2, 1);
            h.Service.StopFocus();
            Assert.That(h.Service.GetSnapshot().Timer.State, Is.EqualTo(FocusState.Idle));
            Assert.That(h.Tick(0).Single().Kind, Is.EqualTo(CueKind.TimerPhaseChanged));
        }

        [Test]
        public async Task A04_ProactiveCuesExplainTimerAndSpaceOnlyTheOptionalCheckin()
        {
            using var h = new TestHost();
            await h.Hatch(new OnboardingAnswers { ProactiveEnabled = true });
            h.StartFocus(2, 1);
            var half = h.Tick(1).Single();
            Assert.That(half.Kind, Is.EqualTo(CueKind.Proactive));
            Assert.That(half.Reaction.Line, Is.EqualTo("到半程了。"));
            Assert.That(half.Reaction.ReasonNote, Does.Contain("过半"));
            // The user-set phase ends are the agreed moments and speak even one minute after the check-in.
            var rest = h.Tick(1).Single();
            Assert.That(rest.Reaction.IsProactive, Is.True);
            Assert.That(rest.Reaction.ReasonNote, Does.Contain("结束"));
            var restEnd = h.Tick(1).Single();
            Assert.That(restEnd.Reaction.HasLine, Is.True);
            Assert.That(restEnd.Reaction.ReasonNote, Does.Contain("休息"));
            // A new check-in within two minutes of the last proactive line stays silent.
            h.StartFocus(2, 1);
            Assert.That(h.Tick(1).Any(c => c.Kind == CueKind.Proactive), Is.False);
            h.StartFocus(1, 3);
            var jumped = h.Tick(8);
            Assert.That(jumped.Select(c => c.Kind), Is.EqualTo(new[] { CueKind.TimerPhaseChanged, CueKind.TimerPhaseChanged }));
            Assert.That(jumped[0].Reaction.HasLine, Is.False);
            Assert.That(jumped[1].Reaction.Line, Is.EqualTo("休息了3分钟。"));
            Assert.That(jumped[1].Reaction.ReasonNote, Is.Not.Empty);
        }

        [Test]
        public async Task A07_StopIsSessionOnlyFocusHabitPersistsAndItsRevocationRespectsSettings()
        {
            using var h = new TestHost();
            await h.Hatch(new OnboardingAnswers { ProactiveEnabled = true });
            var id = h.Service.GetSnapshot().Pet.CharacterId;
            var stop = await h.Chat("今天先别问我");
            Assert.That(stop.StopAskingApplied, Is.True);
            Assert.That(stop.FullText, Does.Not.Contains("？"));
            Assert.That(h.Service.GetSnapshot().Habits, Is.Empty);
            var learned = await h.Chat("以后我专注时都别问");
            await h.Chat("以后专注时别问我");
            Assert.That(learned.HabitLearned.Id, Is.EqualTo("focus_no_ask"));
            Assert.That(h.Service.GetSnapshot().Habits.Count, Is.EqualTo(1));
            await h.Open();
            Assert.That(h.Service.GetSnapshot().StopAskingActive, Is.False);
            h.StartFocus(4, 2);
            Assert.That(h.Tick(2).Any(c => c.Reaction.HasLine), Is.False);
            Assert.That(h.Tick(2).Single().Reaction.Line, Is.EqualTo("安静过后，歇一歇。"));
            await h.Service.RemoveHabitAsync("focus_no_ask", TestHost.CT);
            await h.Settings(s => s.QuietWhileFocusing = true);
            h.StartFocus(4, 2);
            Assert.That(h.Tick(2).Any(c => c.Reaction.HasLine), Is.False);
            await h.Settings(s => s.QuietWhileFocusing = false);
            h.StartFocus(4, 2);
            Assert.That(h.Tick(2).Single().Kind, Is.EqualTo(CueKind.Proactive));
            Assert.That(h.Service.GetSnapshot().Pet.CharacterId, Is.EqualTo(id));
            Assert.That(h.Service.GetSnapshot().Personality.CurrentExpressionInitiative, Is.EqualTo(38));
        }

        [Test]
        public async Task A09_TiredAloneOverridesHighInitiativeAndSetsStopAcrossScenes()
        {
            using var h = new TestHost();
            h.WritePreset("jade", "玉", 75);
            await h.Hatch(new OnboardingAnswers { ProactiveEnabled = true });
            var result = await h.Chat("我今天有点累，想自己待一会儿");
            Assert.That(result.FullText, Is.EqualTo("玉陪你静坐。"));
            Assert.That(result.StopAskingApplied, Is.True);
            Assert.That(h.Service.GetSnapshot().StopAskingActive, Is.True);
            Assert.That(h.Service.OnPetClicked().Line, Does.Not.Contains("？"));
            h.StartFocus(4, 2);
            Assert.That(h.Tick(2).All(c => !c.Reaction.HasLine), Is.True);
            Assert.That(h.Service.GetEvolutionReport().Evidence, Is.Empty);
        }

        [Test]
        public async Task A08_A16_OnlyConsentedMemoryPersistsAndDeletingItClearsEveryRecallPath()
        {
            using var h = new TestHost();
            await h.Hatch();
            string id = h.Service.GetSnapshot().Pet.CharacterId;
            await h.Chat("蓝鲸贴纸");
            Assert.That((await h.Chat("刚才那件事")).FullText, Does.Contain("蓝鲸贴纸"));
            Assert.That(h.Documents().Values.All(json => !json.Contains("蓝鲸贴纸")), Is.True);
            var saved = await h.Chat("记住：答辩提纲📘");
            Assert.That(saved.MemorySaved.Text, Is.EqualTo("答辩提纲📘"));
            var name = await h.Chat("以后叫我小橙");
            Assert.That(name.FullText, Does.Contain("小橙"));
            await h.Open();
            Assert.That(h.Service.GetSnapshot().Habits.Single().Behavior, Is.EqualTo("小橙"));
            Assert.That((await h.Chat("刚才那件事")).FullText, Does.Not.Contains("蓝鲸"));
            Assert.That((await h.Chat("提纲写完了")).FullText, Does.Contain("答辩提纲📘"));
            Assert.That(h.Service.GetSnapshot().Memories.Single().TimesRecalled, Is.EqualTo(1));
            await h.Service.DeleteMemoryAsync(saved.MemorySaved.Id, TestHost.CT);
            Assert.That((await h.Chat("刚才那件事")).FullText, Does.Not.Contains("答辩提纲"));
            await h.Open();
            Assert.That((await h.Chat("提纲写完了")).FullText, Does.Not.Contains("答辩提纲"));
            Assert.That(h.Service.GetSnapshot().Memories, Is.Empty);
            Assert.That(h.Service.GetSnapshot().Pet.CharacterId, Is.EqualTo(id));
        }

        [Test]
        public async Task ExplicitSpokenDeletionClearsContextAndAmbiguousMemoryStaysInArchive()
        {
            using var h = new TestHost();
            await h.Hatch();
            await h.Chat("从今天起改口叫我小舟吧");
            Assert.That(h.Service.GetSnapshot().Habits.Single().Behavior, Is.EqualTo("小舟"));
            await h.Chat("记下来：青色桌垫");
            await h.Chat("帮我存一条记忆，黄色桌垫");
            var ambiguous = await h.Chat("把桌垫那条记忆删掉吧");
            Assert.That(ambiguous.FullText, Does.Contain("选中"));
            Assert.That(h.Service.GetSnapshot().Memories.Count, Is.EqualTo(2));
            await h.Chat("把青色桌垫那条记忆删掉吧");
            Assert.That(h.Service.GetSnapshot().Memories.Single().Text, Is.EqualTo("黄色桌垫"));
            Assert.That((await h.Chat("刚才那件事")).FullText, Does.Not.Contain("青色桌垫"));
            await h.Chat("取消之前那个称呼习惯");
            Assert.That(h.Service.GetSnapshot().Habits, Is.Empty);
            await h.Open();
            Assert.That(h.Service.GetSnapshot().Memories.Single().Text, Is.EqualTo("黄色桌垫"));
        }

        [Test]
        public async Task GreetingDoesNotCountAsAcceptingAnInvitation()
        {
            using var h = new TestHost();
            await h.Hatch();
            await h.Chat("你好呀");
            Assert.That(h.Service.GetEvolutionReport().Evidence, Is.Empty);
        }

        [Test]
        public async Task A14_RealSignalsRespectRollingLimitsAndContainNoInputOrOtherTraitChanges()
        {
            using var h = new TestHost();
            await h.Hatch();
            h.Service.OnPetClicked();
            await h.Chat("普通消息");
            for (int i = 0; i < 6; i++) await h.Chat("多说说你的想法。合成标记甲");
            var day = h.Service.GetEvolutionReport();
            Assert.That(day.Current, Is.EqualTo(50));
            Assert.That(day.Evidence.First().SignalId, Is.EqualTo("click_then_chat"));
            Assert.That(day.Evidence.All(e => Math.Abs(e.Delta) <= 3), Is.True);
            Assert.That(day.Evidence.Last().Applied, Is.False);
            Assert.That(File.ReadAllText(Path.Combine(h.Data, "personality.json")), Does.Not.Contains("合成标记甲"));
            h.Clock.Advance(1439);
            await h.Chat("好主意");
            Assert.That(h.Service.GetEvolutionReport().Current, Is.EqualTo(50));
            h.Clock.Advance(1);
            await h.Chat("好主意");
            Assert.That(h.Service.GetEvolutionReport().Current, Is.EqualTo(53));
            await h.Chat("你话太多了");
            Assert.That(h.Service.GetEvolutionReport().Current, Is.EqualTo(50));
            await h.Open();
            var pet = h.Service.GetSnapshot().Personality;
            Assert.That(pet.CurrentExpressionInitiative, Is.EqualTo(50));
            Assert.That(pet.Current.QuietLively, Is.EqualTo(pet.Initial.QuietLively));
            Assert.That(pet.Current.GentleTeasing, Is.EqualTo(pet.Initial.GentleTeasing));
            Assert.That(pet.Current.ClingyIndependent, Is.EqualTo(pet.Initial.ClingyIndependent));
            Assert.That(pet.Current.OptimisticSentimental, Is.EqualTo(pet.Initial.OptimisticSentimental));
            Assert.That(pet.Current.ConfidentSoft, Is.EqualTo(pet.Initial.ConfidentSoft));
        }

        [TestCase(EvolutionMode.Evolving)]
        [TestCase(EvolutionMode.Fixed)]
        public async Task A14_SimulatedDaysShareBoundsAndFixedGroupRecordsUnappliedSignals(EvolutionMode mode)
        {
            using var h = new TestHost();
            await h.Hatch();
            await h.Settings(s => s.EvolutionMode = mode);
            Assert.That((await h.Chat("一起做短任务")).FullText, Does.StartWith("玉等你"));
            for (int i = 0; i < 5; i++) await h.Service.SimulateResearchDayAsync(true, TestHost.CT);
            var peak = h.Service.GetEvolutionReport();
            Assert.That(peak.Evidence.Count, Is.EqualTo(30));
            Assert.That(peak.Evidence.GroupBy(e => e.At.Date).All(g => Math.Abs(g.Where(e => e.Applied).Sum(e => e.Delta)) <= 12), Is.True);
            Assert.That(peak.Current, Is.EqualTo(mode == EvolutionMode.Fixed ? peak.Initial : peak.Max));
            Assert.That(peak.Evidence.Any(e => e.Applied), Is.EqualTo(mode == EvolutionMode.Evolving));
            await h.Open();
            Assert.That(h.Service.GetEvolutionReport().Current, Is.EqualTo(peak.Current));
            Assert.That(h.Service.OnPetClicked().Line, Is.EqualTo(mode == EvolutionMode.Fixed ? "玉停一拍。" : "玉先分享。"));
            Assert.That((await h.Chat("一起做短任务")).FullText, Does.StartWith(mode == EvolutionMode.Fixed ? "玉等你" : "玉提议"));
            for (int i = 0; i < 6; i++) await h.Service.SimulateResearchDayAsync(false, TestHost.CT);
            Assert.That(h.Service.GetEvolutionReport().Current, Is.EqualTo(mode == EvolutionMode.Fixed ? peak.Initial : peak.Min));
        }
    }
}
