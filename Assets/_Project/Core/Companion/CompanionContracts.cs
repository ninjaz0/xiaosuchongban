using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

// FUMI-37 Mac prototype: the single contract shared by the UI (frontend), the companion
// service (backend) and the authored content. The UI only talks to ICompanionService and
// these DTOs. Concrete services live in Xiaosu.CompanionAI.Orchestrator and are created by
// the composition root in Xiaosu.Bootstrap. This file stays free of UnityEngine.
namespace Xiaosu.Core.Companion
{
    // ------------------------------------------------------------------ vocabulary

    /// <summary>Soft-preference option ids used by onboarding content and hatch weighting.</summary>
    public static class PreferenceOptions
    {
        public const string Any = "";
        public const string ToneGentle = "gentle";
        public const string ToneTeasing = "teasing";
        public const string EnergyQuiet = "quiet";
        public const string EnergyLively = "lively";
        public const string ClosenessClingy = "clingy";
        public const string ClosenessIndependent = "independent";
    }

    /// <summary>Appearance palettes rendered by the graybox avatar. Content references these ids.</summary>
    public static class AppearanceIds
    {
        public const string LakeCyan = "lake_cyan";       // 西湖青
        public const string LotusPink = "lotus_pink";     // 藕荷
        public const string MoonWhite = "moon_white";     // 月白
        public const string WillowGreen = "willow_green"; // 柳绿

        public static bool IsSelectable(string id) =>
            id == LakeCyan || id == LotusPink || id == MoonWhite || id == WillowGreen;
    }

    /// <summary>Action ids the frontend animates. Content lines and idle activities may only use these.</summary>
    public static class AvatarActions
    {
        // idle / autonomous
        public const string Idle = "idle";
        public const string Sit = "sit";
        public const string ReadNotebook = "read_notebook";
        public const string LookUp = "look_up";
        public const string LookAround = "look_around";
        public const string Sway = "sway";
        public const string Stretch = "stretch";
        public const string Doze = "doze";
        public const string Hop = "hop";
        public const string KickFeet = "kick_feet";
        public const string Tidy = "tidy";
        public const string Spin = "spin";
        public const string PeekWindow = "peek_window";
        // reactions
        public const string LookUpPause = "look_up_pause";
        public const string WaveSmall = "wave_small";
        public const string WaveBig = "wave_big";
        public const string Nod = "nod";
        public const string TiltHead = "tilt_head";
        public const string JumpHappy = "jump_happy";
        public const string Startled = "startled";
        public const string Shy = "shy";
        public const string Bow = "bow";
        public const string Cheer = "cheer";
        public const string Comfort = "comfort";
        public const string QuietDown = "quiet_down";
        public const string Think = "think";
        public const string Celebrate = "celebrate";
        // system
        public const string Dangle = "dangle";
        public const string Fall = "fall";
        public const string Land = "land";
        public const string Sleep = "sleep";

        public static readonly string[] All =
        {
            Idle, Sit, ReadNotebook, LookUp, LookAround, Sway, Stretch, Doze, Hop, KickFeet, Tidy, Spin,
            PeekWindow, LookUpPause, WaveSmall, WaveBig, Nod, TiltHead, JumpHappy, Startled, Shy, Bow,
            Cheer, Comfort, QuietDown, Think, Celebrate, Dangle, Fall, Land, Sleep
        };
    }

    /// <summary>Expression ids for the avatar face. Independent from the user's own mood.</summary>
    public static class AvatarEmotions
    {
        public const string Neutral = "neutral";
        public const string Happy = "happy";
        public const string Calm = "calm";
        public const string Curious = "curious";
        public const string Shy = "shy";
        public const string Surprised = "surprised";
        public const string Sad = "sad";
        public const string Worried = "worried";
        public const string Sleepy = "sleepy";
        public const string Focused = "focused";
        public const string Proud = "proud";
        public const string Teasing = "teasing";

        public static readonly string[] All =
        {
            Neutral, Happy, Calm, Curious, Shy, Surprised, Sad, Worried, Sleepy, Focused, Proud, Teasing
        };
    }

    /// <summary>Situation keys for persona lines. See docs/prototype/FUMI-37-mac-prototype.md.</summary>
    public static class Situations
    {
        public const string HatchIntro = "hatch_intro";
        public const string WelcomeBack = "welcome_back";
        public const string Goodbye = "goodbye";
        public const string RestartFarewell = "restart_farewell";

        public const string Click = "click";
        public const string ClickFocus = "click_focus";
        public const string ClickRepeat = "click_repeat";
        public const string ClickPaused = "click_paused";
        public const string DragStart = "drag_start";
        public const string DropDesktop = "drop_desktop";
        public const string AttachWindow = "attach_window";
        public const string WindowLost = "window_lost";

        public const string FocusStart = "focus_start";
        public const string FocusCheckin = "focus_checkin";
        public const string RestStart = "rest_start";
        public const string RestStartAfterQuiet = "rest_start_after_quiet";
        public const string RestEnd = "rest_end";
        public const string FocusStop = "focus_stop";

        public const string PauseOn = "pause_on";
        public const string PauseOff = "pause_off";
        public const string MuteOn = "mute_on";
        public const string MuteOff = "mute_off";

        public const string CmdStopAsking = "cmd_stop_asking";
        public const string CmdHabitFocusQuiet = "cmd_habit_focus_quiet";
        public const string CmdHabitCallMe = "cmd_habit_call_me";
        public const string CmdHabitRemoved = "cmd_habit_removed";
        public const string CmdMemorySaved = "cmd_memory_saved";
        public const string CmdMemoryDeleted = "cmd_memory_deleted";

        public const string ChatGreeting = "chat_greeting";
        public const string ChatThanks = "chat_thanks";
        public const string ChatAboutPet = "chat_about_pet";
        public const string ChatPraise = "chat_praise";
        public const string ChatStudyStress = "chat_study_stress";
        public const string ChatDormTrouble = "chat_dorm_trouble";
        public const string ChatLowMood = "chat_low_mood";
        public const string ChatUncertainMood = "chat_uncertain_mood";
        public const string ChatFuturePlan = "chat_future_plan";
        public const string ChatLonelyNight = "chat_lonely_night";
        public const string ChatTiredAlone = "chat_tired_alone";
        public const string ChatInviteTask = "chat_invite_task";
        public const string ChatRecallRecent = "chat_recall_recent";
        public const string ChatMemoryRecall = "chat_memory_recall";
        public const string ChatFallback = "chat_fallback";
        public const string OpinionSuffix = "opinion_suffix";
    }

    /// <summary>Mood ids for the user's voluntary mood journal (情绪回顾).</summary>
    public static class MoodIds
    {
        public const string Calm = "calm";
        public const string Happy = "happy";
        public const string Proud = "proud";
        public const string Tired = "tired";
        public const string Anxious = "anxious";
        public const string Sad = "sad";
        public const string Angry = "angry";
        public const string Lonely = "lonely";

        public static readonly string[] All = { Calm, Happy, Proud, Tired, Anxious, Sad, Angry, Lonely };
    }

    /// <summary>Expression-initiative tiers. low: 0-39, mid: 40-69, high: 70-100.</summary>
    public static class InitiativeTiers
    {
        public const string Low = "low";
        public const string Mid = "mid";
        public const string High = "high";

        public static string FromValue(int value) => value >= 70 ? High : value >= 40 ? Mid : Low;
    }

    // ------------------------------------------------------------------ infrastructure

    /// <summary>
    /// Every event, callback and StateChanged notification raised by the service goes through
    /// Post. The Unity host passes a main-thread queue; tests pass an inline dispatcher.
    /// </summary>
    public interface ICompanionDispatcher
    {
        void Post(Action action);
    }

    public interface ICompanionClock
    {
        DateTimeOffset Now { get; }
    }

    /// <summary>Looks up UI strings authored in content (ui_strings.zh-CN.json).</summary>
    public interface IContentText
    {
        string Get(string key, string fallback);
    }

    public sealed class CompanionServiceOptions
    {
        /// <summary>Writable per-user directory for profile/settings/habits/memories. Never inside the repo.</summary>
        public string DataDirectory { get; set; } = string.Empty;
        /// <summary>Directory with the authored JSON content (StreamingAssets/Xiaosu/Content).</summary>
        public string ContentDirectory { get; set; } = string.Empty;
        public ICompanionDispatcher Dispatcher { get; set; }
        public ICompanionClock Clock { get; set; }
        /// <summary>Optional seed so hatch draws and line choices are reproducible in tests.</summary>
        public int? RandomSeed { get; set; }
    }

    // ------------------------------------------------------------------ state DTOs

    public enum CompanionPhase
    {
        Loading = 0,
        Onboarding = 1,
        EggReady = 2,
        Companion = 3
    }

    public enum LlmMode
    {
        /// <summary>Built-in persona scripts. No network. Default.</summary>
        OfflineScripted = 0,
        /// <summary>OpenAI-compatible server on this machine (Ollama, LM Studio, llama-server).</summary>
        LocalOpenAiCompatible = 1,
        /// <summary>Only when the user explicitly picks it, for integration tests. Never a silent fallback.</summary>
        CloudOpenAiCompatible = 2
    }

    public enum EvolutionMode
    {
        Evolving = 0,
        Fixed = 1
    }

    public enum FocusState
    {
        Idle = 0,
        Focusing = 1,
        Resting = 2
    }

    public sealed class OnboardingAnswers
    {
        /// <summary>True when the user skipped the questionnaire. Hatching still works with uniform weights.</summary>
        public bool Skipped { get; set; }
        /// <summary>Explicit boundary, applied as a setting immediately. Default off (ON-02).</summary>
        public bool ProactiveEnabled { get; set; }
        /// <summary>Explicit boundary: 专注时请勿主动搭话.</summary>
        public bool QuietWhileFocusing { get; set; }
        /// <summary>Soft preferences only adjust draw weights (ON-03). Values from PreferenceOptions.</summary>
        public string Tone { get; set; } = PreferenceOptions.Any;
        public string Energy { get; set; } = PreferenceOptions.Any;
        public string Closeness { get; set; } = PreferenceOptions.Any;
    }

    public sealed class OnboardingOption
    {
        public string Id { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
    }

    public sealed class OnboardingQuestion
    {
        /// <summary>"tone" | "energy" | "closeness" for soft preferences; boundaries use "proactive_enabled" / "quiet_while_focusing".</summary>
        public string Id { get; set; } = string.Empty;
        public string Kind { get; set; } = "choice"; // "choice" | "toggle"
        public string Label { get; set; } = string.Empty;
        public string Hint { get; set; } = string.Empty;
        public bool DefaultToggle { get; set; }
        public IReadOnlyList<OnboardingOption> Options { get; set; } = Array.Empty<OnboardingOption>();
    }

    public sealed class CompanionSettings
    {
        public bool ProactiveEnabled { get; set; }
        public bool QuietWhileFocusing { get; set; }
        public bool Muted { get; set; }
        public bool Paused { get; set; }
        public bool AlwaysOnTop { get; set; } = true;
        public int FocusMinutes { get; set; } = 25;
        public int RestMinutes { get; set; } = 5;
        public LlmMode LlmMode { get; set; } = LlmMode.OfflineScripted;
        public string LocalBaseUrl { get; set; } = "http://127.0.0.1:11434/v1";
        public string LocalModel { get; set; } = "qwen2.5:7b";
        public string CloudBaseUrl { get; set; } = string.Empty;
        public string CloudModel { get; set; } = string.Empty;
        public EvolutionMode EvolutionMode { get; set; } = EvolutionMode.Evolving;
        /// <summary>Avatar display scale chosen by the user. 0.75 / 1.0 / 1.25.</summary>
        public float AvatarScale { get; set; } = 1f;

        public CompanionSettings Clone() => (CompanionSettings)MemberwiseClone();
    }

    public sealed class PersonalityDimensions
    {
        // 0 = left pole, 100 = right pole.
        public int GentleTeasing { get; set; } = 50;          // 温柔 ↔ 毒舌
        public int QuietLively { get; set; } = 50;            // 安静 ↔ 活泼
        public int ClingyIndependent { get; set; } = 50;      // 粘人 ↔ 独立
        public int OptimisticSentimental { get; set; } = 50;  // 乐观 ↔ 感性
        public int ConfidentSoft { get; set; } = 50;          // 自信 ↔ 软萌

        public PersonalityDimensions Clone() => (PersonalityDimensions)MemberwiseClone();
    }

    public sealed class PetIdentity
    {
        /// <summary>Stable character id assigned at hatch. Never changes on outfit/settings edits.</summary>
        public string CharacterId { get; set; } = string.Empty;
        public string PresetId { get; set; } = string.Empty;
        public string PresetName { get; set; } = string.Empty;
        public string Tagline { get; set; } = string.Empty;
        public IReadOnlyList<string> TraitLabels { get; set; } = Array.Empty<string>();
        public string AppearanceId { get; set; } = AppearanceIds.LakeCyan;
        public DateTimeOffset HatchedAt { get; set; }
        public int DaysTogether { get; set; }
    }

    public sealed class PersonalityView
    {
        public PersonalityDimensions Initial { get; set; } = new PersonalityDimensions();
        public PersonalityDimensions Current { get; set; } = new PersonalityDimensions();
        /// <summary>表达主动性, the only dimension allowed to evolve in M0.</summary>
        public int InitialExpressionInitiative { get; set; }
        public int CurrentExpressionInitiative { get; set; }
        public int InitiativeMin { get; set; }
        public int InitiativeMax { get; set; }
        public string InitiativeTier { get; set; } = InitiativeTiers.Low;
        public EvolutionMode Mode { get; set; }
    }

    public sealed class HabitView
    {
        public string Id { get; set; } = string.Empty;
        /// <summary>Scene id, e.g. "focus" or "address".</summary>
        public string Trigger { get; set; } = string.Empty;
        public string TriggerLabel { get; set; } = string.Empty;
        public string Behavior { get; set; } = string.Empty;
        /// <summary>"explicit" (user said it) or "inferred" (low-risk guess, visible and correctable).</summary>
        public string Source { get; set; } = "explicit";
        public DateTimeOffset CreatedAt { get; set; }
    }

    public sealed class MemoryView
    {
        public string Id { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
        public int TimesRecalled { get; set; }
    }

    public sealed class MoodEntryView
    {
        public string Id { get; set; } = string.Empty;
        public string MoodId { get; set; } = MoodIds.Calm;
        public string MoodLabel { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
    }

    public sealed class FocusTimerView
    {
        public FocusState State { get; set; }
        public DateTimeOffset? PhaseEndsAt { get; set; }
        public int FocusMinutes { get; set; }
        public int RestMinutes { get; set; }
    }

    public sealed class SafetyContact
    {
        public string Label { get; set; } = string.Empty;
        public string Number { get; set; } = string.Empty;
    }

    public sealed class SafetyNoticeView
    {
        public string Id { get; set; } = string.Empty;
        public SafetyResponse Level { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public IReadOnlyList<SafetyContact> Contacts { get; set; } = Array.Empty<SafetyContact>();
        /// <summary>True for EmergencyHelp: stop jokes, idle performance and proactive cues.</summary>
        public bool PausesPerformance { get; set; }
    }

    public sealed class ModelStatusView
    {
        public LlmMode Mode { get; set; }
        public bool Ready { get; set; }
        /// <summary>Short badge text, e.g. "离线脚本" or "本地模型 qwen2.5:7b".</summary>
        public string Label { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }

    public sealed class EggView
    {
        public DateTimeOffset ClaimedAt { get; set; }
        public bool Skipped { get; set; }
    }

    public sealed class CompanionSnapshot
    {
        public CompanionPhase Phase { get; set; }
        public CompanionSettings Settings { get; set; } = new CompanionSettings();
        public EggView Egg { get; set; }
        public PetIdentity Pet { get; set; }
        public PersonalityView Personality { get; set; }
        public IReadOnlyList<HabitView> Habits { get; set; } = Array.Empty<HabitView>();
        public IReadOnlyList<MemoryView> Memories { get; set; } = Array.Empty<MemoryView>();
        public IReadOnlyList<MoodEntryView> MoodEntries { get; set; } = Array.Empty<MoodEntryView>();
        public FocusTimerView Timer { get; set; } = new FocusTimerView();
        /// <summary>「先别问我」 is active for this session: no questions in any line.</summary>
        public bool StopAskingActive { get; set; }
        /// <summary>Set after an EmergencyHelp turn until the user dismisses it.</summary>
        public bool PerformancePaused { get; set; }
        public SafetyNoticeView ActiveSafetyNotice { get; set; }
        public ModelStatusView Model { get; set; } = new ModelStatusView();
        /// <summary>One-off notice for the user, e.g. a corrupt data file was backed up and reset.</summary>
        public string Notice { get; set; } = string.Empty;
    }

    // ------------------------------------------------------------------ interaction DTOs

    public sealed class CompanionReaction
    {
        public static CompanionReaction None => new CompanionReaction();

        public string ActionId { get; set; } = string.Empty;
        public string EmotionId { get; set; } = string.Empty;
        /// <summary>Empty means a silent reaction (animation only).</summary>
        public string Line { get; set; } = string.Empty;
        /// <summary>Pause before the line appears (e.g. the cautious preset's 停一拍).</summary>
        public int DelayBeforeLineMs { get; set; }
        /// <summary>Why the pet spoke on its own, shown next to proactive lines (CTRL-01).</summary>
        public string ReasonNote { get; set; } = string.Empty;
        public bool IsProactive { get; set; }
        public SafetyNoticeView SafetyNotice { get; set; }
        /// <summary>Suggested bubble display time in seconds; 0 lets the UI decide.</summary>
        public double BubbleSeconds { get; set; }

        public bool HasLine => !string.IsNullOrEmpty(Line);
    }

    public enum CueKind
    {
        IdleActivity = 0,
        Proactive = 1,
        TimerPhaseChanged = 2
    }

    public sealed class CompanionCue
    {
        public CueKind Kind { get; set; }
        public CompanionReaction Reaction { get; set; } = CompanionReaction.None;
    }

    public enum WindowLossReason
    {
        Minimized = 0,
        Closed = 1,
        Hidden = 2
    }

    public sealed class PetDropInfo
    {
        public bool AttachedToWindow { get; set; }
    }

    public enum ChatEventKind
    {
        Started = 0,
        SafetyNotice = 1,
        TextDelta = 2,
        Emotion = 3,
        Action = 4,
        Completed = 5,
        Cancelled = 6,
        Failed = 7
    }

    public sealed class ChatEvent
    {
        public ChatEventKind Kind { get; set; }
        public string TurnId { get; set; } = string.Empty;
        /// <summary>TextDelta: the next chunk. Failed: a user-facing explanation.</summary>
        public string Text { get; set; } = string.Empty;
        /// <summary>Emotion / Action id from the vocabulary.</summary>
        public string TagValue { get; set; } = string.Empty;
        public SafetyNoticeView Safety { get; set; }
    }

    public enum ChatTurnStatus
    {
        Completed = 0,
        Cancelled = 1,
        Failed = 2,
        Rejected = 3
    }

    public sealed class ChatTurnResult
    {
        public string TurnId { get; set; } = string.Empty;
        public ChatTurnStatus Status { get; set; }
        public string FullText { get; set; } = string.Empty;
        public SafetyResponse Safety { get; set; } = SafetyResponse.EverydaySupport;
        public SafetyNoticeView SafetyNotice { get; set; }
        public bool StopAskingApplied { get; set; }
        public HabitView HabitLearned { get; set; }
        public MemoryView MemorySaved { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
        public string ProviderLabel { get; set; } = string.Empty;
    }

    public sealed class MoodEntryResult
    {
        public bool Saved { get; set; }
        public MoodEntryView Entry { get; set; }
        public SafetyNoticeView SafetyNotice { get; set; }
    }

    public sealed class RestartImpact
    {
        public string PetSummary { get; set; } = string.Empty;
        public int DaysTogether { get; set; }
        public int HabitCount { get; set; }
        public int MemoryCount { get; set; }
        public int MoodEntryCount { get; set; }
        public IReadOnlyList<string> WillBeDeleted { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> WillBeKept { get; set; } = Array.Empty<string>();
    }

    public sealed class EvolutionEvidence
    {
        public DateTimeOffset At { get; set; }
        public string SignalId { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Scene { get; set; } = string.Empty;
        public int Delta { get; set; }
        /// <summary>False when the signal was recorded but not applied (Fixed mode or a cap was hit).</summary>
        public bool Applied { get; set; }
    }

    public sealed class EvolutionReport
    {
        public EvolutionMode Mode { get; set; }
        public int Initial { get; set; }
        public int Current { get; set; }
        public int Min { get; set; }
        public int Max { get; set; }
        public string InitialTier { get; set; } = InitiativeTiers.Low;
        public string CurrentTier { get; set; } = InitiativeTiers.Low;
        public IReadOnlyList<EvolutionEvidence> Evidence { get; set; } = Array.Empty<EvolutionEvidence>();
    }

    public sealed class ModelCheckResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; } = string.Empty;
        public double LatencyMs { get; set; }
    }

    // ------------------------------------------------------------------ facade

    /// <summary>
    /// The companion's application service. All rules (safety first, then stop instructions and
    /// explicit settings, then personality and habits) live behind this interface.
    /// Thread model: call from one thread (the Unity main thread). Outbound callbacks are posted
    /// through ICompanionDispatcher. Async methods honour cancellation and never leave a
    /// cancelled turn emitting further events.
    /// </summary>
    public interface ICompanionService : IDisposable
    {
        // lifecycle ---------------------------------------------------------
        /// <summary>Loads content and persisted state. Corrupt files are backed up and reported via Snapshot.Notice.</summary>
        Task InitializeAsync(CancellationToken cancellationToken);
        CompanionPhase Phase { get; }
        CompanionSnapshot GetSnapshot();
        /// <summary>Raised through the dispatcher after any state change visible in the snapshot.</summary>
        event Action StateChanged;
        IContentText Text { get; }
        string DataDirectory { get; }

        // onboarding (ON-01..05) -----------------------------------------------
        IReadOnlyList<OnboardingQuestion> OnboardingQuestions { get; }
        /// <summary>Saves boundaries as settings and soft preferences as weights. Phase -> EggReady.</summary>
        Task ClaimEggAsync(OnboardingAnswers answers, CancellationToken cancellationToken);
        /// <summary>Weighted random draw from the preset pool. Phase -> Companion. Never re-draws once hatched.</summary>
        Task<CompanionReaction> OpenEggAsync(CancellationToken cancellationToken);
        /// <summary>Changes the worn palette of the hatched pet, preserving its original draw and history.</summary>
        Task ChangeAppearanceAsync(string appearanceId, CancellationToken cancellationToken);

        // presence and interaction (DESK-01..03) -------------------------------
        /// <summary>Welcome line after InitializeAsync when the pet already exists.</summary>
        CompanionReaction OnAppResumed();
        CompanionReaction OnPetClicked();
        CompanionReaction OnPetDragStarted();
        CompanionReaction OnPetDropped(PetDropInfo info);
        CompanionReaction OnAttachedWindowLost(WindowLossReason reason);
        /// <summary>Drive idle activities, timers and proactive cues. Call a few times per second.</summary>
        IReadOnlyList<CompanionCue> Tick(DateTimeOffset now);

        // chat (CHAT-01/02) ----------------------------------------------------
        /// <summary>
        /// Streams one reply. Only one turn runs at a time: a new send cancels the previous turn.
        /// After Cancelled no further TextDelta/Emotion/Action events are posted for that turn.
        /// Safety is evaluated first and works without any model.
        /// </summary>
        Task<ChatTurnResult> SendMessageAsync(string text, Action<ChatEvent> onEvent, CancellationToken cancellationToken);

        // controls (CTRL-01/02) ------------------------------------------------
        Task<CompanionReaction> SetMutedAsync(bool muted, CancellationToken cancellationToken);
        Task<CompanionReaction> SetPausedAsync(bool paused, CancellationToken cancellationToken);
        Task ApplySettingsAsync(CompanionSettings settings, CancellationToken cancellationToken);
        /// <summary>Edits the latest settings inside the serialized save operation. The delegate must only change the supplied settings.</summary>
        Task UpdateSettingsAsync(Action<CompanionSettings> change, CancellationToken cancellationToken);
        Task<CompanionReaction> ToggleMuteAsync(CancellationToken cancellationToken);
        Task<CompanionReaction> TogglePauseAsync(CancellationToken cancellationToken);
        CompanionReaction StartFocus(int focusMinutes, int restMinutes);
        CompanionReaction StopFocus();
        /// <summary>The user dismissed the emergency notice; performance may resume.</summary>
        void DismissSafetyNotice();
        bool TryDismissSafetyNotice(string id);
        CompanionReaction OnQuitRequested();

        // growth data under user control --------------------------------------
        Task RemoveHabitAsync(string habitId, CancellationToken cancellationToken);
        Task DeleteMemoryAsync(string memoryId, CancellationToken cancellationToken);
        Task<MoodEntryResult> AddMoodEntryAsync(string moodId, string note, CancellationToken cancellationToken);
        Task DeleteMoodEntryAsync(string entryId, CancellationToken cancellationToken);

        // restart (ON-05, A13) -------------------------------------------------
        RestartImpact DescribeRestartImpact();
        /// <summary>Only call after the user confirmed the impact. Phase -> Onboarding.</summary>
        Task RestartAsync(CancellationToken cancellationToken);

        // research (M0 fixed vs evolving) and diagnostics -----------------------
        EvolutionReport GetEvolutionReport();
        /// <summary>Research-only: replays one simulated day of positive or negative interaction signals, respecting caps.</summary>
        Task<EvolutionReport> SimulateResearchDayAsync(bool positive, CancellationToken cancellationToken);
        Task<ModelCheckResult> CheckModelAsync(CancellationToken cancellationToken);
    }
}
