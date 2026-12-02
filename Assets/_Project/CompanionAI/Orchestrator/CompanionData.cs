using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    [DataContract]
    internal sealed class EggData
    {
        [DataMember] public DateTimeOffset? ClaimedAt;
        [DataMember] public OnboardingAnswers Answers;
        [DataMember] public HatchedPet Pet;
        [DataMember(EmitDefaultValue = false)] public string SelectedAppearance;

        internal EggData WithAppearance(string appearanceId)
        {
            var copy = (EggData)MemberwiseClone();
            copy.SelectedAppearance = appearanceId == Pet.Appearance ? null : appearanceId;
            return copy;
        }
    }

    [DataContract]
    internal sealed class HatchedPet
    {
        [DataMember(IsRequired = true)] public string CharacterId;
        [DataMember(IsRequired = true)] public string PresetId;
        [DataMember] public string Name;
        [DataMember] public string Tagline;
        [DataMember] public string[] Traits;
        [DataMember] public string Appearance;
        [DataMember(IsRequired = true)] public DateTimeOffset HatchedAt;
        [DataMember(IsRequired = true)] public PersonalityDimensions Dimensions;
        [DataMember] public int Initial;
        [DataMember] public int Min;
        [DataMember] public int Max;

        internal PetIdentity View(DateTimeOffset now, string selectedAppearance = null) => new PetIdentity
        {
            CharacterId = CharacterId, PresetId = PresetId, PresetName = Name, Tagline = Tagline,
            TraitLabels = Traits?.ToArray() ?? Array.Empty<string>(), HatchedAt = HatchedAt,
            AppearanceId = AppearanceIds.IsSelectable(selectedAppearance) ? selectedAppearance : Appearance ?? AppearanceIds.LakeCyan,
            DaysTogether = 1 + Math.Max(0, (now.Date - HatchedAt.ToOffset(now.Offset).Date).Days)
        };
    }

    [DataContract]
    internal sealed class GrowthData
    {
        [DataMember] public string CharacterId;
        [DataMember] public int Current;
        [DataMember] public int ResearchDays;
        [DataMember] public EvolutionEvidence[] Evidence = Array.Empty<EvolutionEvidence>();

        internal static GrowthData For(HatchedPet pet) => new GrowthData
        {
            CharacterId = pet?.CharacterId, Current = pet?.Initial ?? 0
        };
    }

    // Published instances and their members are never edited in place. A failed save leaves the previous view intact.
    internal sealed class CompanionData
    {
        internal const string EggFile = "egg.json", GrowthFile = "personality.json", SettingsFile = "settings.json",
            HabitsFile = "habits.json", MemoriesFile = "memories.json", MoodsFile = "moods.json";
        internal static readonly string[] FileNames = { EggFile, GrowthFile, SettingsFile, HabitsFile, MemoriesFile, MoodsFile };

        internal EggData Egg = new EggData();
        internal GrowthData Growth = new GrowthData();
        internal CompanionSettings Settings = new CompanionSettings();
        internal HabitView[] Habits = Array.Empty<HabitView>();
        internal MemoryView[] Memories = Array.Empty<MemoryView>();
        internal MoodEntryView[] Moods = Array.Empty<MoodEntryView>();

        internal CompanionData Fork() => (CompanionData)MemberwiseClone();

        internal static CompanionData Load(ICompanionStorage store, List<string> notices, CancellationToken token)
        {
            var data = new CompanionData();
            T Read<T>(string file, T fallback, Func<T, bool> valid) where T : class
            {
                try
                {
                    var json = store.Read(file, token);
                    if (json == null) return fallback;
                    var item = CompanionJson.Decode<DataFile<T>>(json).Data;
                    if (item == null || !valid(item)) throw CompanionJson.Invalid();
                    return item;
                }
                catch (FormatException)
                {
                    store.BackUpCorrupt(file, token);
                    notices.Add(file + " 已备份并恢复默认值。");
                    return fallback;
                }
            }
            data.Egg = Read(EggFile, data.Egg, e => (!e.ClaimedAt.HasValue || e.Answers != null) &&
                (e.Pet == null || (e.ClaimedAt.HasValue && !string.IsNullOrEmpty(e.Pet.CharacterId) &&
                !string.IsNullOrEmpty(e.Pet.PresetId) && e.Pet.Dimensions != null && e.Pet.Min >= 0 &&
                e.Pet.Min <= e.Pet.Initial && e.Pet.Initial <= e.Pet.Max && e.Pet.Max <= 100)));
            var pet = data.Egg.Pet;
            data.Settings = Read(SettingsFile, data.Settings, s => Enum.IsDefined(typeof(LlmMode), s.LlmMode) &&
                Enum.IsDefined(typeof(EvolutionMode), s.EvolutionMode) && s.FocusMinutes > 0 && s.RestMinutes > 0);
            data.Growth = Read(GrowthFile, GrowthData.For(pet), g => g.Evidence != null && g.Evidence.All(e => e != null && e.Delta >= -3 && e.Delta <= 3 && !string.IsNullOrEmpty(e.SignalId)) &&
                g.ResearchDays >= 0 && g.ResearchDays <= 100000 && (pet == null || (g.CharacterId == pet.CharacterId &&
                g.Current >= pet.Min && g.Current <= pet.Max)));
            data.Habits = Read(HabitsFile, data.Habits, items => items.All(h => h != null && !string.IsNullOrEmpty(h.Id)));
            data.Memories = Read(MemoriesFile, data.Memories, items => items.All(m => m != null && !string.IsNullOrEmpty(m.Id) && m.Text != null));
            data.Moods = Read(MoodsFile, data.Moods, items => items.All(m => m != null && !string.IsNullOrEmpty(m.Id) && MoodIds.All.Contains(m.MoodId)));
            if (pet == null)
            {
                data.Growth = GrowthData.For(null);
                data.Habits = Array.Empty<HabitView>();
                data.Memories = Array.Empty<MemoryView>();
                data.Moods = Array.Empty<MoodEntryView>();
            }
            return data;
        }

        internal void SaveChanges(CompanionData old, ICompanionStorage store, CancellationToken token, bool reset, bool writeAll = false)
        {
            var files = new Dictionary<string, string>();
            void Add<T>(string file, T before, T after) where T : class
            {
                token.ThrowIfCancellationRequested();
                if (reset || writeAll || before != after) files.Add(file, CompanionJson.Encode(new DataFile<T> { Data = after }));
            }
            Add(EggFile, old.Egg, Egg);
            Add(GrowthFile, old.Growth, Growth);
            Add(SettingsFile, old.Settings, Settings);
            Add(HabitsFile, old.Habits, Habits);
            Add(MemoriesFile, old.Memories, Memories);
            Add(MoodsFile, old.Moods, Moods);
            if (files.Count != 0) store.Commit(files, reset, token);
        }

        internal static HabitView Copy(HabitView h) => new HabitView { Id = h.Id, Trigger = h.Trigger,
            TriggerLabel = h.TriggerLabel, Behavior = h.Behavior, Source = h.Source, CreatedAt = h.CreatedAt };
        internal static MemoryView Copy(MemoryView m) => new MemoryView { Id = m.Id, Text = m.Text,
            TimesRecalled = m.TimesRecalled, CreatedAt = m.CreatedAt };
        internal static MoodEntryView Copy(MoodEntryView m) => new MoodEntryView { Id = m.Id, MoodId = m.MoodId,
            MoodLabel = m.MoodLabel, Note = m.Note, CreatedAt = m.CreatedAt };
        internal static EvolutionEvidence Copy(EvolutionEvidence e) => new EvolutionEvidence { At = e.At,
            SignalId = e.SignalId, Scene = e.Scene, Label = e.Label, Delta = e.Delta, Applied = e.Applied };
    }
}
