using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xiaosu.Core;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    public sealed partial class CompanionService
    {
        public Task RemoveHabitAsync(string habitId, CancellationToken cancellationToken) => Forget(habitId, true, cancellationToken);
        public Task DeleteMemoryAsync(string memoryId, CancellationToken cancellationToken) => Forget(memoryId, false, cancellationToken);

        private async Task Forget(string id, bool habit, CancellationToken cancellationToken)
        {
            var interrupted = await Work(token =>
            {
                if (!RemoveRecord(id, habit, token)) return null;
                return DetachTurn();
            }, cancellationToken).ConfigureAwait(false);
            interrupted?.Cancel();
        }

        private bool RemoveRecord(string id, bool habit, CancellationToken token)
        {
            var next = data.Fork();
            if (habit && data.Habits.Any(h => h.Id == id)) next.Habits = data.Habits.Where(h => h.Id != id).ToArray();
            else if (!habit && data.Memories.Any(m => m.Id == id)) next.Memories = data.Memories.Where(m => m.Id != id).ToArray();
            else return false;
            Save(next, token);
            // Previous replies can paraphrase a deleted item. Drop the entire short context.
            history.Clear();
            lastOffered = false;
            return true;
        }

        public async Task<MoodEntryResult> AddMoodEntryAsync(string moodId, string note, CancellationToken cancellationToken)
        {
            ChatDelivery interrupted = null;
            var result = new MoodEntryResult();
            try
            {
                return await Work(token =>
                {
                    var level = ChatRules.Classify(note);
                    if (level != SafetyResponse.EverydaySupport)
                    {
                        var safety = content.Safety.Notice(level, random, out _);
                        result.SafetyNotice = CopyNotice(safety);
                        if (safety.PausesPerformance || !Emergency) activeNotice = safety;
                        if (safety.PausesPerformance) { interrupted = DetachTurn(); lastClick = null; }
                        note = "";
                    }
                    if (data.Egg.Pet == null) return result;
                    int index = Array.IndexOf(MoodIds.All, moodId);
                    if (index < 0) throw new ArgumentException("请选择列表中的心情。", nameof(moodId));
                    string[] labels = { "平静", "开心", "自豪", "疲惫", "焦虑", "难过", "生气", "孤单" };
                    var entry = new MoodEntryView { Id = Guid.NewGuid().ToString("N"), MoodId = moodId,
                        MoodLabel = content.Get("mood.label." + moodId, labels[index]), CreatedAt = clock.Now,
                        Note = ChatRules.ValidUnicode(note?.Trim() ?? "") };
                    var next = data.Fork();
                    next.Moods = data.Moods.Append(entry).ToArray();
                    Save(next, token);
                    result.Saved = true;
                    result.Entry = CompanionData.Copy(entry);
                    if (result.SafetyNotice != null)
                    {
                        result.SafetyNotice.Body += "\n" + content.Safety.mood_note_notice;
                        if (activeNotice?.Id == result.SafetyNotice.Id) activeNotice.Body = result.SafetyNotice.Body;
                    }
                    return result;
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (System.IO.IOException) when (result.SafetyNotice != null)
            {
                // Storage failure must never hide the immediate safety response.
                return result;
            }
            finally { interrupted?.Cancel(); }
        }

        public Task DeleteMoodEntryAsync(string entryId, CancellationToken cancellationToken) => Work(token =>
        {
            if (!data.Moods.Any(m => m.Id == entryId)) return false;
            var next = data.Fork();
            next.Moods = data.Moods.Where(m => m.Id != entryId).ToArray();
            Save(next, token);
            return true;
        }, cancellationToken);

        public RestartImpact DescribeRestartImpact()
        {
            lock (gate)
            {
                EnsureAlive();
                var pet = data.Egg.Pet?.View(clock.Now);
                return new RestartImpact { PetSummary = pet?.PresetName ?? "还没有开蛋", DaysTogether = pet?.DaysTogether ?? 0,
                    HabitCount = data.Habits.Length, MemoryCount = data.Memories.Length, MoodEntryCount = data.Moods.Length,
                    WillBeDeleted = new[] { "领蛋和角色档案", "人格演进与证据", "后天习惯", "共同记忆", "心情记录", "相处边界和专注计时" },
                    WillBeKept = new[] { "模型配置", "显示大小", "窗口置顶设置" } };
            }
        }

        public async Task RestartAsync(CancellationToken cancellationToken)
        {
            var interrupted = await Work(token =>
            {
                var old = data.Settings;
                var next = new CompanionData { Settings = new CompanionSettings { LlmMode = old.LlmMode,
                    LocalBaseUrl = old.LocalBaseUrl, LocalModel = old.LocalModel, CloudBaseUrl = old.CloudBaseUrl,
                    CloudModel = old.CloudModel, AvatarScale = old.AvatarScale, AlwaysOnTop = old.AlwaysOnTop } };
                Save(next, token, reset: true);
                history.Clear();
                clicks.Clear();
                focus = FocusState.Idle;
                manualPhaseChanges = 0;
                activeNotice = null;
                stopAsking = lastOffered = false;
                lastClick = lastProactive = null;
                model = ModelGateway.Status(next.Settings);
                return DetachTurn();
            }, cancellationToken).ConfigureAwait(false);
            interrupted?.Cancel();
        }

        private static readonly Dictionary<string, string> SignalLabels = new Dictionary<string, string>
        {
            ["accept_invite"] = "接受提议或邀请", ["ask_opinion"] = "希望听更多想法", ["click_then_chat"] = "点击后继续聊天",
            ["decline_invite"] = "婉拒邀请", ["too_talkative"] = "希望少说一些"
        };

        private void AddSignal(CompanionData next, string signal, string scene, int researchDays)
        {
            var old = next.Growth;
            var pet = next.Egg.Pet;
            DateTimeOffset at = clock.Now.AddDays(researchDays);
            if (old.Evidence.Length > 0 && at < old.Evidence[old.Evidence.Length - 1].At)
                at = old.Evidence[old.Evidence.Length - 1].At;
            int step = signal == "decline_invite" || signal == "too_talkative" ? -3 : signal == "click_then_chat" ? 1 : 3;
            bool evolving = next.Settings.EvolutionMode == EvolutionMode.Evolving;
            int delta = step;
            if (evolving)
            {
                // Each remaining suffix can become tomorrow's 24-hour window as older, opposite-sign signals expire.
                int sum = 0, lowest = 0, highest = 0;
                foreach (var group in old.Evidence.Where(e => e.Applied && e.At > at.AddDays(-1) && e.At <= at)
                    .GroupBy(e => e.At).OrderByDescending(g => g.Key))
                {
                    sum += group.Sum(e => e.Delta);
                    lowest = Math.Min(lowest, sum);
                    highest = Math.Max(highest, sum);
                }
                delta = Math.Max(-12 - lowest, Math.Min(12 - highest, step));
                delta = Math.Max(pet.Min - old.Current, Math.Min(pet.Max - old.Current, delta));
            }
            var evidence = new EvolutionEvidence { SignalId = signal, Label = SignalLabels[signal], At = at,
                Scene = scene, Delta = delta, Applied = evolving && delta != 0 };
            next.Growth = new GrowthData { CharacterId = pet.CharacterId, ResearchDays = researchDays,
                Current = old.Current + (evidence.Applied ? delta : 0), Evidence = old.Evidence.Append(evidence).ToArray() };
        }

        public EvolutionReport GetEvolutionReport()
        {
            lock (gate)
            {
                var pet = data.Egg.Pet;
                return new EvolutionReport { Mode = data.Settings.EvolutionMode, Initial = pet?.Initial ?? 0, Current = Initiative,
                    Min = pet?.Min ?? 0, Max = pet?.Max ?? 0, CurrentTier = InitiativeTiers.FromValue(Initiative),
                    InitialTier = InitiativeTiers.FromValue(pet?.Initial ?? 0), Evidence = data.Growth.Evidence.Select(CompanionData.Copy).ToArray() };
            }
        }

        public Task<EvolutionReport> SimulateResearchDayAsync(bool positive, CancellationToken cancellationToken) => Work(token =>
        {
            if (data.Egg.Pet == null || Emergency) return GetEvolutionReport();
            var next = data.Fork();
            int day = next.Growth.ResearchDays + 1;
            if (day > 100000) throw new InvalidOperationException("已达到模拟日期上限。");
            string[] signals = positive ? new[] { "accept_invite", "ask_opinion", "click_then_chat" } : new[] { "decline_invite", "too_talkative" };
            for (int i = 0; i < 6; i++) AddSignal(next, signals[i % signals.Length], "research_day", day);
            Save(next, token);
            return GetEvolutionReport();
        }, cancellationToken);
    }
}
