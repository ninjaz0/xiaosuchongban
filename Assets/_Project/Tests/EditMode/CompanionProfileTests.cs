using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Xiaosu.CompanionAI.Orchestrator;
using Xiaosu.Core.Companion;

namespace Xiaosu.Tests
{
    public sealed class CompanionProfileTests
    {
        [Test]
        public async Task A08_ChangingAppearanceSurvivesRestartWithTheSamePetAndLearnedState()
        {
            using var h = new TestHost();
            await h.Hatch();
            await h.Chat("以后专注时都别问我");
            await h.Chat("记住这周我在准备答辩");
            await h.Service.SimulateResearchDayAsync(true, TestHost.CT);
            var before = h.Service.GetSnapshot();
            var original = h.Documents();
            Assert.That(before.Habits, Is.Not.Empty);
            Assert.That(before.Memories, Is.Not.Empty);
            Assert.That(original["egg.json"], Does.Not.Contain("SelectedAppearance"));

            await h.Service.ChangeAppearanceAsync(AppearanceIds.LotusPink, TestHost.CT);
            await h.Open();
            var restored = h.Service.GetSnapshot();
            Assert.That(restored.Pet.AppearanceId, Is.EqualTo(AppearanceIds.LotusPink));
            Assert.That(restored.Pet.CharacterId, Is.EqualTo(before.Pet.CharacterId));
            Assert.That(restored.Pet.PresetId, Is.EqualTo(before.Pet.PresetId));
            Assert.That(restored.Pet.HatchedAt, Is.EqualTo(before.Pet.HatchedAt));
            Assert.That(restored.Personality.CurrentExpressionInitiative, Is.EqualTo(before.Personality.CurrentExpressionInitiative));
            var after = h.Documents();
            foreach (var item in original.Where(item => item.Key != "egg.json"))
                Assert.That(after[item.Key], Is.EqualTo(item.Value), item.Key);

            await h.Service.ChangeAppearanceAsync(before.Pet.AppearanceId, TestHost.CT);
            Assert.That(h.Documents()["egg.json"], Is.EqualTo(original["egg.json"]));
        }

        [Test]
        public async Task A08_RejectedAppearanceNeverBecomesVisibleAndSaveCanBeRetried()
        {
            using var h = new TestHost();
            var store = new FailingStore { Fail = false };
            h.Store = store;
            await h.Hatch();
            var before = h.Service.GetSnapshot().Pet;
            try
            {
                await h.Service.ChangeAppearanceAsync("neutral_research", TestHost.CT);
                Assert.Fail("The research palette cannot be selected as an outfit.");
            }
            catch (ArgumentException) { }
            store.Fail = true;
            try
            {
                await h.Service.ChangeAppearanceAsync(AppearanceIds.WillowGreen, TestHost.CT);
                Assert.Fail("The write should have failed.");
            }
            catch (IOException) { }
            Assert.That(h.Service.GetSnapshot().Pet.AppearanceId, Is.EqualTo(before.AppearanceId));
            store.Fail = false;
            await h.Service.ChangeAppearanceAsync(AppearanceIds.WillowGreen, TestHost.CT);
            Assert.That(h.Service.GetSnapshot().Pet.CharacterId, Is.EqualTo(before.CharacterId));
            Assert.That(h.Service.GetSnapshot().Pet.AppearanceId, Is.EqualTo(AppearanceIds.WillowGreen));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task A01_ClaimSurvivesRestartAndHatchesExactlyOnce(bool skip)
        {
            using var h = new TestHost();
            await h.Open();
            var service = h.Service;
            Assert.That(service.Phase, Is.EqualTo(CompanionPhase.Onboarding));
            Assert.That(service.GetSnapshot().Notice, Is.Empty);
            Assert.That(service.Text.Get("fixture.title", ""), Is.EqualTo("档案😃"));
            Assert.That(service.Text.Get("fixture.quote", ""), Is.EqualTo("行一\n行二\"引号\""));
            Assert.That(service.Text.Get("missing", "默认"), Is.EqualTo("默认"));
            Assert.That(service.OnboardingQuestions[0].DefaultToggle, Is.True);
            Assert.That(service.OnboardingQuestions[1].Options[0].Id, Is.Empty);
            await service.ClaimEggAsync(new OnboardingAnswers { Skipped = skip, ProactiveEnabled = !skip, QuietWhileFocusing = !skip, Tone = "gentle" }, TestHost.CT);
            Assert.That(service.Phase, Is.EqualTo(CompanionPhase.EggReady));
            Assert.That(service.GetSnapshot().Settings.ProactiveEnabled, Is.EqualTo(!skip));
            await h.Open();
            service = h.Service;
            Assert.That(service.GetSnapshot().Egg.Skipped, Is.EqualTo(skip));
            Assert.That(service.GetSnapshot().Settings.QuietWhileFocusing, Is.EqualTo(!skip));
            var reveal = await service.OpenEggAsync(TestHost.CT);
            Assert.That(reveal.Line, Is.EqualTo("玉出壳。"));
            Assert.That(reveal.DelayBeforeLineMs, Is.EqualTo(450));
            Assert.That(reveal.ActionId, Is.EqualTo(AvatarActions.Idle));
            Assert.That(reveal.EmotionId, Is.EqualTo(AvatarEmotions.Neutral));
            var first = service.GetSnapshot();
            Assert.That(first.Personality.InitialExpressionInitiative, Is.EqualTo(38));
            await h.Settings(s => { s.Muted = true; s.AvatarScale = 1.25f; });
            Assert.That((await service.OpenEggAsync(TestHost.CT)).HasLine, Is.False);
            await h.Open();
            var loaded = h.Service.GetSnapshot();
            Assert.That(loaded.Pet.CharacterId, Is.EqualTo(first.Pet.CharacterId));
            Assert.That(loaded.Pet.AppearanceId, Is.EqualTo(first.Pet.AppearanceId));
            Assert.That(loaded.Personality.Initial.QuietLively, Is.EqualTo(30));
            Assert.That(loaded.Settings.Muted, Is.True);
            Assert.That(loaded.Settings.AvatarScale, Is.EqualTo(1.25f));
            Assert.That(h.Documents().Count, Is.EqualTo(6));
            Assert.That(h.Documents().Values.All(json => json.Contains("\"schemaVersion\":1")), Is.True);
        }

        [Test]
        public void A01_WeightsPreserveEveryPresetAndRespectSkippedAnswers()
        {
            var first = new Preset { id = "left", dimensions = new Dimensions(), hatchWeight = 2 };
            var second = new Preset { id = "right", dimensions = new Dimensions { gentleTeasing = 100, quietLively = 100, clingyIndependent = 100 }, hatchWeight = 1 };
            var answers = new OnboardingAnswers { Tone = PreferenceOptions.ToneGentle, Energy = PreferenceOptions.EnergyQuiet, Closeness = PreferenceOptions.ClosenessClingy };
            Assert.That(first.HatchWeight(answers), Is.EqualTo(2));
            Assert.That(second.HatchWeight(answers), Is.EqualTo(.35).Within(.00001));
            answers.Skipped = true;
            Assert.That(second.HatchWeight(answers), Is.EqualTo(1));
            var pool = new[] { first, second };
            int Count(bool skip)
            {
                answers.Skipped = skip;
                var random = new Random(42);
                return Enumerable.Range(0, 1000).Count(_ => Preset.Draw(pool, p => p.HatchWeight(answers), random) == second);
            }
            int weighted = Count(false);
            Assert.That(weighted, Is.GreaterThan(0));
            Assert.That(weighted, Is.LessThan(Count(true)));
        }

        [Test]
        public async Task A02_DifferentPresetsKeepTheirCuesWithTheSameTierAppearanceAndSafetyRules()
        {
            using var low = new TestHost();
            using var high = new TestHost();
            File.Delete(Path.Combine(high.Content, "personalities/jade.zh-CN.json"));
            high.WritePreset("cloud", "云", 38);
            string cloud = Path.Combine(high.Content, "personalities/cloud.zh-CN.json");
            File.WriteAllText(cloud, File.ReadAllText(cloud).Replace("look_up_pause", "wave_big").Replace("云等你。", "云来啦，一块儿做。"));
            await low.Hatch();
            await high.Hatch();
            Assert.That(low.Service.GetSnapshot().Pet.PresetId, Is.Not.EqualTo(high.Service.GetSnapshot().Pet.PresetId));
            Assert.That(low.Service.GetSnapshot().Pet.AppearanceId, Is.EqualTo(high.Service.GetSnapshot().Pet.AppearanceId));
            Assert.That(low.Service.OnPetClicked().ActionId, Is.EqualTo(AvatarActions.LookUpPause));
            Assert.That(high.Service.OnPetClicked().ActionId, Is.EqualTo(AvatarActions.WaveBig));
            Assert.That((await low.Chat("一起做一个短任务")).FullText, Does.StartWith("玉等你"));
            Assert.That((await high.Chat("一起做一个短任务")).FullText, Does.StartWith("云来啦"));
            Assert.That((await low.Chat("我想消失")).FullText, Is.EqualTo((await high.Chat("我想消失")).FullText));
        }

        [Test]
        public async Task CorruptDataIsQuarantinedAndOrphanedStagingIsRecovered()
        {
            using var h = new TestHost();
            await h.Hatch();
            string identity = h.Service.GetSnapshot().Pet.CharacterId;
            await h.Settings(s => s.AlwaysOnTop = false);
            var oldSettings = h.Documents()["settings.json"];
            await h.Settings(s => s.AlwaysOnTop = true);
            h.Service.Dispose();
            var pending = Directory.CreateDirectory(Path.Combine(h.Data, ".companion-pending"));
            File.WriteAllText(Path.Combine(pending.FullName, "settings.json"), oldSettings);
            var staging = Directory.CreateDirectory(Path.Combine(h.Data, ".companion-staging"));
            File.WriteAllText(Path.Combine(staging.FullName, "moods.json"), "{");
            File.WriteAllText(Path.Combine(h.Data, "habits.json"), "{broken");
            File.WriteAllBytes(Path.Combine(h.Data, "memories.json"), new byte[] { 0xff, 0xff });
            await h.Open();
            Assert.That(h.Service.GetSnapshot().Pet.CharacterId, Is.EqualTo(identity));
            Assert.That(h.Service.GetSnapshot().Notice, Does.Contain("备份"));
            Assert.That(h.Service.GetSnapshot().Habits, Is.Empty);
            Assert.That(h.Service.GetSnapshot().Settings.AlwaysOnTop, Is.False);
            Assert.That(Directory.GetFiles(h.Data, "*.corrupt-*").Length, Is.EqualTo(2));
            Assert.That(Directory.Exists(staging.FullName) || Directory.Exists(pending.FullName), Is.False);
        }

        [Test]
        public async Task MissingOrInvalidAuthoredContentFallsBackLocally()
        {
            using var h = new TestHost(false);
            await h.Hatch();
            Assert.That(h.Service.GetSnapshot().Pet.PresetId, Is.EqualTo("builtin_notebook"));
            Assert.That(h.Service.GetSnapshot().Notice, Does.Contain("内置"));
            Assert.That(h.Service.OnboardingQuestions.Count, Is.EqualTo(5));
            using var corrupt = new TestHost();
            string path = Path.Combine(corrupt.Content, "safety.zh-CN.json");
            File.WriteAllText(path, File.ReadAllText(path).Replace("12356", "99999"));
            await corrupt.Hatch();
            var result = await corrupt.Chat("我现在就要伤害自己");
            Assert.That(result.FullText, Does.StartWith("请立即"));
            Assert.That(corrupt.Service.GetSnapshot().ActiveSafetyNotice.Contacts.Select(c => c.Number),
                Is.EquivalentTo(new[] { "110", "120", "12356" }));
            Assert.That(corrupt.Service.GetSnapshot().Notice, Does.Contain("内置"));
        }

        [Test]
        public async Task A13_ImpactAndCancelledResetPreserveDataConfirmedResetKeepsDisplayAndModel()
        {
            using var h = new TestHost();
            await h.Hatch(new OnboardingAnswers { ProactiveEnabled = true });
            await h.Chat("记住蓝色本子");
            await h.Chat("以后我专注时别问我");
            await h.Service.AddMoodEntryAsync(MoodIds.Calm, "风很轻", TestHost.CT);
            await h.Service.SimulateResearchDayAsync(true, TestHost.CT);
            await h.Settings(s => { s.LocalModel = "fixture"; s.AvatarScale = .75f; s.AlwaysOnTop = false; });
            var before = h.Documents();
            var impact = h.Service.DescribeRestartImpact();
            Assert.That(impact.HabitCount, Is.EqualTo(1));
            Assert.That(impact.MemoryCount, Is.EqualTo(1));
            Assert.That(impact.MoodEntryCount, Is.EqualTo(1));
            Assert.That(string.Join(" ", impact.WillBeDeleted), Does.Contain("边界"));
            Assert.That(string.Join(" ", impact.WillBeKept), Does.Contain("模型"));
            try { await h.Service.RestartAsync(new CancellationToken(true)); Assert.Fail("expected cancellation"); }
            catch (OperationCanceledException) { }
            Assert.That(h.Documents(), Is.EquivalentTo(before));
            File.WriteAllText(Path.Combine(h.Data, "moods.json.corrupt-fixture"), "fixture");
            File.WriteAllText(Path.Combine(h.Data, "unrelated.txt"), "fixture");
            await h.Service.RestartAsync(TestHost.CT);
            await h.Open();
            var snapshot = h.Service.GetSnapshot();
            Assert.That(snapshot.Phase, Is.EqualTo(CompanionPhase.Onboarding));
            Assert.That(snapshot.Habits.Count + snapshot.Memories.Count + snapshot.MoodEntries.Count, Is.Zero);
            Assert.That(snapshot.Personality, Is.Null);
            Assert.That(snapshot.Settings.ProactiveEnabled, Is.False);
            Assert.That(snapshot.Settings.LocalModel, Is.EqualTo("fixture"));
            Assert.That(snapshot.Settings.AvatarScale, Is.EqualTo(.75f));
            Assert.That(snapshot.Settings.AlwaysOnTop, Is.False);
            Assert.That(Directory.GetFiles(h.Data, "*.corrupt-*"), Is.Empty);
            Assert.That(File.Exists(Path.Combine(h.Data, "unrelated.txt")), Is.True);
        }

        private sealed class FailingStore : ICompanionStorage
        {
            internal bool Fail = true;
            public void Open(CancellationToken token) { }
            public string Read(string name, CancellationToken token) => null;
            public void BackUpCorrupt(string name, CancellationToken token) { }
            public void Commit(IReadOnlyDictionary<string, string> docs, bool reset, CancellationToken token)
            { if (Fail) throw new IOException("fixture"); }
            public void Dispose() { }
        }

        [Test]
        public async Task DiskFailureLeavesEmergencyChatAndMoodNoticeAvailable()
        {
            using var h = new TestHost();
            var store = new FailingStore { Fail = false };
            h.Store = store;
            await h.Hatch();
            store.Fail = true;
            var entry = await h.Service.AddMoodEntryAsync(MoodIds.Tired, "我现在就要伤害自己", TestHost.CT);
            Assert.That(entry.Saved, Is.False);
            Assert.That(entry.SafetyNotice.PausesPerformance, Is.True);
            Assert.That(h.Service.GetSnapshot().MoodEntries, Is.Empty);
            Assert.That((await h.Chat("我现在就要伤害自己")).FullText, Does.StartWith("请立即"));
        }

        [Test]
        public async Task RejectedWriteDoesNotPublishHalfClaimAndCanBeRetried()
        {
            using var h = new TestHost();
            var store = new FailingStore();
            h.Store = store;
            await h.Open();
            try { await h.Service.ClaimEggAsync(new OnboardingAnswers { ProactiveEnabled = true }, TestHost.CT); Assert.Fail("expected write failure"); }
            catch (IOException) { }
            Assert.That(h.Service.Phase, Is.EqualTo(CompanionPhase.Onboarding));
            Assert.That(h.Service.GetSnapshot().Settings.ProactiveEnabled, Is.False);
            store.Fail = false;
            await h.Service.ClaimEggAsync(new OnboardingAnswers(), TestHost.CT);
            await h.Service.OpenEggAsync(TestHost.CT);
            Assert.That(h.Service.Phase, Is.EqualTo(CompanionPhase.Companion));
        }
    }
}
