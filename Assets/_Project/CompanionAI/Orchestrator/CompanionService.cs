using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xiaosu.CompanionAI.LLM;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    public sealed partial class CompanionService : ICompanionService
    {
        private sealed class WallClock : ICompanionClock { public DateTimeOffset Now => DateTimeOffset.Now; }

        private readonly object gate = new object();
        private readonly ICompanionDispatcher dispatcher;
        private readonly ICompanionClock clock;
        private readonly Random random;
        private readonly ICompanionStorage storage;
        private readonly ModelGateway models;
        private readonly string contentDirectory;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private CompanionContent content = new CompanionContent();
        private CompanionData data = new CompanionData();
        private ModelStatusView model = ModelGateway.Status(new CompanionSettings());
        private SafetyNoticeView activeNotice;
        private string notice = "";
        private bool initialized, storageReady, stopAsking;
        private volatile bool disposed;
        private int disposeStarted;

        public CompanionService(CompanionServiceOptions options) : this(options, null, null) { }

        /// <summary>The service owns the store and each provider returned by the factory. Null selects the production implementation.</summary>
        public CompanionService(CompanionServiceOptions options, Func<LlmEndpointConfig, ILLMProvider> providerFactory,
            ICompanionStorage storage)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(options.DataDirectory)) throw new ArgumentException("请指定档案目录。", nameof(options));
            DataDirectory = Path.GetFullPath(options.DataDirectory);
            contentDirectory = options.ContentDirectory;
            dispatcher = options.Dispatcher ?? throw new ArgumentException("请提供主线程 dispatcher。", nameof(options));
            clock = options.Clock ?? new WallClock();
            random = options.RandomSeed.HasValue ? new Random(options.RandomSeed.Value) : new Random();
            this.storage = storage ?? new CompanionFileStorage(DataDirectory);
            models = new ModelGateway(providerFactory);
        }

        public string DataDirectory { get; }
        public event Action StateChanged;
        public IContentText Text { get { lock (gate) return content; } }
        public IReadOnlyList<OnboardingQuestion> OnboardingQuestions
        { get { lock (gate) return content.Questions.Select(q => q.View()).ToArray(); } }
        public CompanionPhase Phase { get { lock (gate) return CurrentPhase; } }
        private CompanionPhase CurrentPhase => !initialized ? CompanionPhase.Loading : data.Egg.Pet != null ?
            CompanionPhase.Companion : data.Egg.ClaimedAt.HasValue ? CompanionPhase.EggReady : CompanionPhase.Onboarding;
        private Preset Persona => content.Lookup(data.Egg.Pet?.PresetId);
        private int Initiative => data.Settings.EvolutionMode == EvolutionMode.Fixed ? data.Egg.Pet?.Initial ?? 0 : data.Growth.Current;
        private bool Emergency => activeNotice?.PausesPerformance == true;
        private bool HasFocusHabit => data.Habits.Any(h => h.Id == "focus_no_ask");

        public Task InitializeAsync(CancellationToken cancellationToken) => Work(token =>
        {
            if (initialized && storageReady) return false;
            var notices = new List<string>();
            var loadedContent = CompanionContent.Load(contentDirectory, notices, token);
            try
            {
                storage.Open(token);
                data = CompanionData.Load(storage, notices, token);
                storageReady = true;
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                storageReady = false;
                notices.Add("暂时无法打开本地档案。请检查目录权限，或关闭正在使用它的另一个实例后重试。");
            }
            content = loadedContent;
            if (data.Egg.Pet != null && !content.Presets.Any(p => p.id == data.Egg.Pet.PresetId))
                notices.Add("原人格的文案暂缺，已保留开蛋档案并使用内置台词。");
            notice = string.Join(" ", notices);
            initialized = true;
            model = ModelGateway.Status(data.Settings);
            ScheduleIdle(clock.Now);
            return true;
        }, cancellationToken);

        private void EnsureAlive()
        {
            if (disposed) throw new ObjectDisposedException(nameof(CompanionService));
        }

        private CancellationTokenSource Link(CancellationToken token)
        {
            lock (gate) { EnsureAlive(); return CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token); }
        }

        private void Publish() => dispatcher.Post(() => { if (!disposed) StateChanged?.Invoke(); });

        private static bool IsStorageFailure(Exception ex) => ex is IOException || ex is UnauthorizedAccessException;

        // Keep disk work off the Unity thread. All read/modify/write operations share the same lock as Tick and snapshots.
        private async Task<T> Work<T>(Func<CancellationToken, T> operation, CancellationToken token, bool notify = true)
        {
            using var linked = Link(token);
            try
            {
                var result = await Task.Run(() =>
                {
                    lock (gate)
                    {
                        linked.Token.ThrowIfCancellationRequested();
                        EnsureAlive();
                        return operation(linked.Token);
                    }
                }, linked.Token).ConfigureAwait(false);
                if (notify) Publish();
                return result;
            }
            catch (Exception ex) when (IsStorageFailure(ex))
            {
                const string message = "未能保存本地档案，请检查磁盘空间和目录权限后重新打开。";
                lock (gate) notice = message;
                Publish();
                throw new IOException(message);
            }
        }

        private void Save(CompanionData next, CancellationToken token, bool reset = false, bool writeAll = false)
        {
            if (!initialized || !storageReady) throw new IOException("本地档案尚未就绪。");
            next.SaveChanges(data, storage, token, reset, writeAll);
            data = next;
        }

        public CompanionSnapshot GetSnapshot()
        {
            lock (gate)
            {
                var pet = data.Egg.Pet;
                return new CompanionSnapshot {
                    Phase = CurrentPhase, Settings = data.Settings.Clone(), Notice = notice,
                    Egg = data.Egg.ClaimedAt.HasValue ? new EggView { ClaimedAt = data.Egg.ClaimedAt.Value, Skipped = data.Egg.Answers.Skipped } : null,
                    Pet = pet?.View(clock.Now, data.Egg.SelectedAppearance), Personality = pet == null ? null : new PersonalityView {
                        Initial = pet.Dimensions.Clone(), Current = pet.Dimensions.Clone(), Mode = data.Settings.EvolutionMode,
                        InitialExpressionInitiative = pet.Initial, CurrentExpressionInitiative = Initiative,
                        InitiativeMin = pet.Min, InitiativeMax = pet.Max, InitiativeTier = InitiativeTiers.FromValue(Initiative) },
                    Habits = data.Habits.Select(CompanionData.Copy).ToArray(), Memories = data.Memories.Select(CompanionData.Copy).ToArray(),
                    MoodEntries = data.Moods.Select(CompanionData.Copy).ToArray(), Timer = TimerView(),
                    StopAskingActive = stopAsking, PerformancePaused = Emergency, ActiveSafetyNotice = CopyNotice(activeNotice),
                    Model = new ModelStatusView { Mode = model.Mode, Ready = model.Ready, Label = model.Label, Message = model.Message }
                };
            }
        }

        private static SafetyNoticeView CopyNotice(SafetyNoticeView n) => n == null ? null : new SafetyNoticeView {
            Id = n.Id, Level = n.Level, Title = n.Title, Body = n.Body, PausesPerformance = n.PausesPerformance,
            Contacts = n.Contacts.Select(c => new SafetyContact { Label = c.Label, Number = c.Number }).ToArray() };

        public Task ClaimEggAsync(OnboardingAnswers answers, CancellationToken cancellationToken)
        {
            answers ??= new OnboardingAnswers { Skipped = true };
            var copy = new OnboardingAnswers { Skipped = answers.Skipped, ProactiveEnabled = answers.ProactiveEnabled,
                QuietWhileFocusing = answers.QuietWhileFocusing,
                Tone = Option(answers.Tone, PreferenceOptions.ToneGentle, PreferenceOptions.ToneTeasing),
                Energy = Option(answers.Energy, PreferenceOptions.EnergyQuiet, PreferenceOptions.EnergyLively),
                Closeness = Option(answers.Closeness, PreferenceOptions.ClosenessClingy, PreferenceOptions.ClosenessIndependent) };
            return Work(token =>
            {
                if (data.Egg.ClaimedAt.HasValue) return false;
                var next = data.Fork();
                next.Egg = new EggData { ClaimedAt = clock.Now, Answers = copy };
                next.Settings = data.Settings.Clone();
                next.Settings.ProactiveEnabled = copy.ProactiveEnabled;
                next.Settings.QuietWhileFocusing = copy.QuietWhileFocusing;
                Save(next, token);
                return true;
            }, cancellationToken);
        }
        private static string Option(string value, string left, string right) => value == left || value == right ? value : PreferenceOptions.Any;

        public Task<CompanionReaction> OpenEggAsync(CancellationToken cancellationToken) => Work(token =>
        {
            if (data.Egg.Pet != null) return CompanionReaction.None;
            if (CurrentPhase != CompanionPhase.EggReady) throw new InvalidOperationException("请先领蛋。");
            var preset = Preset.Draw(content.Presets, p => p.HatchWeight(data.Egg.Answers), random);
            var next = data.Fork();
            next.Egg = new EggData { Answers = data.Egg.Answers, ClaimedAt = data.Egg.ClaimedAt, Pet = preset.Hatch(clock.Now) };
            next.Growth = GrowthData.For(next.Egg.Pet);
            // Opening after recovery of a damaged identity must not inherit another pet's records.
            Save(next, token, writeAll: true);
            ScheduleIdle(clock.Now);
            return Reaction(Situations.HatchIntro);
        }, cancellationToken);

        public Task ChangeAppearanceAsync(string appearanceId, CancellationToken cancellationToken) => Work(token =>
        {
            if (!AppearanceIds.IsSelectable(appearanceId)) throw new ArgumentException("请选择已有配色。", nameof(appearanceId));
            var egg = data.Egg;
            if (egg.Pet == null) throw new InvalidOperationException("请先开蛋。");
            if ((egg.SelectedAppearance ?? egg.Pet.Appearance) == appearanceId) return false;
            var next = data.Fork();
            next.Egg = egg.WithAppearance(appearanceId);
            Save(next, token);
            return true;
        }, cancellationToken);

        public Task ApplySettingsAsync(CompanionSettings settings, CancellationToken cancellationToken)
        {
            var copy = settings?.Clone() ?? throw new ArgumentNullException(nameof(settings));
            return ChangeSettings(_ => copy, cancellationToken);
        }

        public Task UpdateSettingsAsync(Action<CompanionSettings> change, CancellationToken cancellationToken)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            return ChangeSettings(current => { change(current); return current; }, cancellationToken);
        }

        private async Task ChangeSettings(Func<CompanionSettings, CompanionSettings> update, CancellationToken cancellationToken)
        {
            CancellationTokenSource oldCheck = null;
            var interrupted = await Work(token =>
            {
                var copy = update(data.Settings.Clone());
                ModelGateway.ValidateSettings(copy);
                copy.FocusMinutes = Minutes(copy.FocusMinutes);
                copy.RestMinutes = Minutes(copy.RestMinutes);
                copy.AvatarScale = copy.AvatarScale < .875f ? .75f : copy.AvatarScale > 1.125f ? 1.25f : 1f;
                var next = data.Fork();
                bool changedModel = !ModelGateway.SameEndpoint(data.Settings, copy);
                next.Settings = copy;
                Save(next, token);
                if (!changedModel) return null;
                model = ModelGateway.Status(copy);
                oldCheck = activeCheck;
                activeCheck = null;
                return DetachTurn();
            }, cancellationToken).ConfigureAwait(false);
            interrupted?.Cancel();
            CancelCheck(oldCheck);
        }

        private Task<CompanionReaction> SetControl(bool? requested, bool pause, CancellationToken token) => Work(ct =>
        {
            var next = data.Fork();
            next.Settings = data.Settings.Clone();
            bool value = requested ?? !(pause ? next.Settings.Paused : next.Settings.Muted);
            if (pause) next.Settings.Paused = value;
            else next.Settings.Muted = value;
            Save(next, ct);
            if (pause) ScheduleIdle(clock.Now);
            return Reaction(pause ? (value ? Situations.PauseOn : Situations.PauseOff) : (value ? Situations.MuteOn : Situations.MuteOff));
        }, token);

        public Task<CompanionReaction> ToggleMuteAsync(CancellationToken token) => SetControl(null, false, token);
        public Task<CompanionReaction> TogglePauseAsync(CancellationToken token) => SetControl(null, true, token);

        public Task<CompanionReaction> SetMutedAsync(bool muted, CancellationToken cancellationToken) => SetControl(muted, false, cancellationToken);
        public Task<CompanionReaction> SetPausedAsync(bool paused, CancellationToken cancellationToken) => SetControl(paused, true, cancellationToken);

        public bool TryDismissSafetyNotice(string id)
        {
            lock (gate)
            {
                EnsureAlive();
                if (string.IsNullOrEmpty(id) || activeNotice?.Id != id) return false;
                activeNotice = null;
                ScheduleIdle(clock.Now);
            }
            Publish();
            return true;
        }

        public void DismissSafetyNotice()
        {
            lock (gate) { EnsureAlive(); activeNotice = null; ScheduleIdle(clock.Now); }
            Publish();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposeStarted, 1) != 0) return;
            disposed = true;
            // Signal cancellation before waiting for an I/O operation which may currently own the state lock.
            try { lifetime.Cancel(); }
            finally
            {
                lock (gate)
                {
                    DetachTurn();
                    history.Clear();
                    StateChanged = null;
                }
                models.Dispose();
                storage.Dispose();
                lifetime.Dispose();
            }
        }
    }
}
