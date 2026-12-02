using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    public sealed partial class CompanionService
    {
        private FocusState focus;
        private DateTimeOffset phaseStart, phaseEnd, nextIdle;
        private int focusLength, restLength, manualPhaseChanges;
        private bool checkedHalf;
        private DateTimeOffset? lastProactive, lastClick;
        private readonly Queue<DateTimeOffset> clicks = new Queue<DateTimeOffset>();
        private static readonly Regex Placeholder = new Regex(@"{(userName|memory|topic|focusMinutes|restMinutes|habit)}");

        private static int Minutes(int duration) => Math.Max(1, Math.Min(1440, duration));
        private FocusTimerView TimerView() => new FocusTimerView { State = focus,
            PhaseEndsAt = focus == FocusState.Idle ? (DateTimeOffset?)null : phaseEnd,
            FocusMinutes = focus == FocusState.Idle ? data.Settings.FocusMinutes : focusLength,
            RestMinutes = focus == FocusState.Idle ? data.Settings.RestMinutes : restLength };

        private CompanionReaction Reaction(string scene, bool quiet = false, string memory = "", string topic = "", string habit = "")
        {
            if (CurrentPhase != CompanionPhase.Companion || Emergency) return CompanionReaction.None;
            quiet |= stopAsking || (focus == FocusState.Focusing && scene != Situations.FocusCheckin) || data.Settings.Paused;
            string tier = InitiativeTiers.FromValue(Initiative);
            var line = Persona.ChooseLine(scene, tier, quiet, random) ?? FallbackContent.Persona.ChooseLine(scene, tier, quiet, random);
            if (line == null) return new CompanionReaction { ActionId = AvatarActions.Idle, EmotionId = AvatarEmotions.Neutral };
            var timer = TimerView();
            string rendered = Placeholder.Replace(line.text, match => match.Groups[1].Value switch {
                "userName" => data.Habits.FirstOrDefault(h => h.Id == "call_me")?.Behavior ?? "你",
                "memory" => memory, "topic" => topic, "habit" => habit,
                "focusMinutes" => timer.FocusMinutes.ToString(), "restMinutes" => timer.RestMinutes.ToString(), _ => "" });
            if (quiet && ChatRules.IsQuestion(rendered)) rendered = "嗯，我在。";
            return line.Reaction(rendered);
        }

        public CompanionReaction OnAppResumed() { lock (gate) { EnsureAlive(); return data.Settings.Paused ? CompanionReaction.None : Reaction(Situations.WelcomeBack); } }
        public CompanionReaction OnQuitRequested() { lock (gate) { EnsureAlive(); return Reaction(Situations.Goodbye); } }
        public CompanionReaction OnPetDragStarted() { lock (gate) { EnsureAlive(); return Reaction(Situations.DragStart); } }
        public CompanionReaction OnPetDropped(PetDropInfo info)
        { lock (gate) { EnsureAlive(); return Reaction(info?.AttachedToWindow == true ? Situations.AttachWindow : Situations.DropDesktop); } }
        public CompanionReaction OnAttachedWindowLost(WindowLossReason reason)
        { lock (gate) { EnsureAlive(); return Reaction(Situations.WindowLost); } }
        public CompanionReaction OnPetClicked()
        {
            lock (gate)
            {
                EnsureAlive();
                if (Emergency || data.Egg.Pet == null) return CompanionReaction.None;
                DateTimeOffset now = clock.Now;
                while (clicks.Count > 0 && (now - clicks.Peek()).TotalSeconds > 4) clicks.Dequeue();
                clicks.Enqueue(now);
                if (clicks.Count > 3) clicks.Dequeue();
                lastClick = now;
                var reply = Reaction(data.Settings.Paused ? Situations.ClickPaused : focus == FocusState.Focusing ? Situations.ClickFocus :
                    clicks.Count >= 3 ? Situations.ClickRepeat : Situations.Click);
                lastOffered = ChatRules.OffersSuggestion(reply.Line);
                return reply;
            }
        }

        public CompanionReaction StartFocus(int focusMinutes, int restMinutes)
        {
            CompanionReaction reply;
            lock (gate)
            {
                EnsureAlive();
                if (data.Egg.Pet == null) return CompanionReaction.None;
                focusLength = Minutes(focusMinutes);
                restLength = Minutes(restMinutes);
                phaseStart = clock.Now;
                phaseEnd = phaseStart.AddMinutes(focusLength);
                checkedHalf = false;
                if (focus != FocusState.Focusing) manualPhaseChanges++;
                focus = FocusState.Focusing;
                reply = Reaction(Situations.FocusStart, true);
            }
            Publish();
            return reply;
        }

        public CompanionReaction StopFocus()
        {
            CompanionReaction reply;
            lock (gate)
            {
                EnsureAlive();
                if (focus != FocusState.Idle) manualPhaseChanges++;
                focus = FocusState.Idle;
                reply = Reaction(Situations.FocusStop, true);
            }
            Publish();
            return reply;
        }

        private void ScheduleIdle(DateTimeOffset now)
        {
            var bounds = Persona.idleIntervalSeconds;
            int liveliness = data.Egg.Pet?.Dimensions.QuietLively ?? Persona.dimensions.quietLively;
            double position = (random.NextDouble() + 1 - liveliness / 100d) / 2;
            nextIdle = now.AddSeconds(bounds.min + (bounds.max - (double)bounds.min) * position);
        }

        // The end of a user-set focus or rest phase is the agreed moment (CTRL-01) and always may speak.
        // Only the optional mid-focus check-in keeps a two-minute gap after any other proactive line.
        private CompanionReaction TimerReaction(string scene, string reason, DateTimeOffset now, bool allow, bool spaced = false)
        {
            bool speak = allow && data.Settings.ProactiveEnabled && !data.Settings.Paused && !Emergency && activeTurn == null &&
                (!spaced || !lastProactive.HasValue || (now - lastProactive.Value).TotalMinutes >= 2);
            if (!speak) return new CompanionReaction { ActionId = Emergency || data.Settings.Paused ? "" : AvatarActions.Nod };
            var reply = Reaction(scene);
            if (reply.HasLine)
            {
                lastOffered = ChatRules.OffersSuggestion(reply.Line);
                reply.IsProactive = true;
                reply.ReasonNote = reason;
                lastProactive = now;
            }
            return reply;
        }

        public IReadOnlyList<CompanionCue> Tick(DateTimeOffset now)
        {
            List<CompanionCue> cues = null;
            bool changed = false;
            void Add(CueKind kind, CompanionReaction reaction)
            {
                cues ??= new List<CompanionCue>(2);
                cues.Add(new CompanionCue { Kind = kind, Reaction = reaction });
            }
            lock (gate)
            {
                EnsureAlive();
                if (data.Egg.Pet == null) return Array.Empty<CompanionCue>();
                // The immediate confirmation was returned to the caller of StartFocus/StopFocus.
                while (manualPhaseChanges > 0)
                {
                    Add(CueKind.TimerPhaseChanged, new CompanionReaction { ActionId = Emergency || data.Settings.Paused ? "" : AvatarActions.Nod });
                    manualPhaseChanges--;
                }
                if (focus == FocusState.Focusing && now >= phaseEnd)
                {
                    focus = FocusState.Resting;
                    phaseStart = phaseEnd;
                    phaseEnd = phaseStart.AddMinutes(restLength);
                    changed = true;
                    Add(CueKind.TimerPhaseChanged, TimerReaction(HasFocusHabit ? Situations.RestStartAfterQuiet : Situations.RestStart,
                        "你设定的专注计时结束了。", now, now < phaseEnd));
                }
                if (focus == FocusState.Resting && now >= phaseEnd)
                {
                    // Expand the completed timer's placeholders before returning to the idle settings.
                    var reply = TimerReaction(Situations.RestEnd, "你设定的休息计时结束了。", now, true);
                    focus = FocusState.Idle;
                    changed = true;
                    Add(CueKind.TimerPhaseChanged, reply);
                }
                if (focus == FocusState.Focusing && !checkedHalf && now >= phaseStart.AddMinutes(focusLength / 2d))
                {
                    checkedHalf = true;
                    var reply = TimerReaction(Situations.FocusCheckin, "你设定的专注时间已经过半。", now,
                        !stopAsking && !data.Settings.QuietWhileFocusing && !HasFocusHabit, spaced: true);
                    if (reply.HasLine) Add(CueKind.Proactive, reply);
                }
                if (now >= nextIdle)
                {
                    ScheduleIdle(now);
                    if (cues == null && !data.Settings.Paused && !Emergency && activeTurn == null)
                    {
                        string action = Preset.Draw(Persona.idleActivities, a => a.weight, random).action;
                        Add(CueKind.IdleActivity, new CompanionReaction {
                            ActionId = AvatarActions.All.Contains(action) ? action : AvatarActions.Idle });
                    }
                }
            }
            if (changed) Publish();
            return (IReadOnlyList<CompanionCue>)cues ?? Array.Empty<CompanionCue>();
        }
    }
}
