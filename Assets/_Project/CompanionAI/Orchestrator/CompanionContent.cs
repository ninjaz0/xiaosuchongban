using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using Xiaosu.Core;
using Xiaosu.Core.Companion;

namespace Xiaosu.CompanionAI.Orchestrator
{
    [DataContract]
    internal sealed class Line
    {
        [DataMember(IsRequired = true)] public string text;
        [DataMember] public string action;
        [DataMember] public string emotion;
        [DataMember] public int delayMs;
        [DataMember] public bool asks;

        internal CompanionReaction Reaction(string rendered) => new CompanionReaction
        {
            Line = rendered, DelayBeforeLineMs = Math.Max(0, delayMs),
            ActionId = AvatarActions.All.Contains(action) ? action : AvatarActions.Idle,
            EmotionId = AvatarEmotions.All.Contains(emotion) ? emotion : AvatarEmotions.Neutral
        };
    }

    [DataContract]
    internal sealed class Dimensions
    {
        [DataMember(IsRequired = true)] public int gentleTeasing, quietLively, clingyIndependent, optimisticSentimental, confidentSoft;
        internal PersonalityDimensions View() => new PersonalityDimensions { GentleTeasing = gentleTeasing,
            QuietLively = quietLively, ClingyIndependent = clingyIndependent, OptimisticSentimental = optimisticSentimental,
            ConfidentSoft = confidentSoft };
    }

    [DataContract]
    internal sealed class Initiative
    {
        [DataMember(IsRequired = true)] public int initial, min, max;
    }

    [DataContract]
    internal sealed class Interval
    {
        [DataMember(IsRequired = true)] public int min, max;
    }

    [DataContract]
    internal sealed class Activity
    {
        [DataMember] public string action;
        [DataMember(IsRequired = true)] public double weight;
    }

    [DataContract]
    internal sealed class Preset : VersionedDocument
    {
        [DataMember(IsRequired = true)] public string id, name;
        [DataMember] public string tagline, appearanceId, systemPrompt, core, expressionStyle, evolutionSpace;
        [DataMember] public string[] traits, recognitionCues;
        [DataMember(IsRequired = true)] public double hatchWeight;
        [DataMember(IsRequired = true)] public Dimensions dimensions;
        [DataMember(IsRequired = true)] public Initiative expressionInitiative;
        [DataMember(IsRequired = true)] public Activity[] idleActivities;
        [DataMember(IsRequired = true)] public Interval idleIntervalSeconds;
        [DataMember(IsRequired = true)] public Dictionary<string, Dictionary<string, Line[]>> lines;

        internal bool IsValid()
        {
            var d = dimensions;
            var i = expressionInitiative;
            return !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name) && PositiveWeight(hatchWeight) &&
                d != null && new[] { d.gentleTeasing, d.quietLively, d.clingyIndependent, d.optimisticSentimental, d.confidentSoft }.All(v => v >= 0 && v <= 100) &&
                i != null && i.min >= 0 && i.min <= i.initial && i.initial <= i.max && i.max <= 100 &&
                idleIntervalSeconds != null && idleIntervalSeconds.min > 0 && idleIntervalSeconds.max >= idleIntervalSeconds.min &&
                idleActivities != null && idleActivities.Length > 0 && idleActivities.All(a => a != null && PositiveWeight(a.weight)) &&
                lines != null && lines.Count > 0 && lines.Values.All(t => t != null && t.Values.All(list =>
                    list != null && list.Length > 0 && list.All(l => l != null && !string.IsNullOrWhiteSpace(l.text))));
        }

        private static bool PositiveWeight(double weight) => weight > 0 && !double.IsInfinity(weight);

        internal double HatchWeight(OnboardingAnswers answers)
        {
            if (answers.Skipped) return hatchWeight;
            double Match(string answer, string left, string right, int dim) =>
                answer == left ? 1 - dim * .0065 : answer == right ? .35 + dim * .0065 : 1;
            double factor = Match(answers.Tone, PreferenceOptions.ToneGentle, PreferenceOptions.ToneTeasing, dimensions.gentleTeasing)
                * Match(answers.Energy, PreferenceOptions.EnergyQuiet, PreferenceOptions.EnergyLively, dimensions.quietLively)
                * Match(answers.Closeness, PreferenceOptions.ClosenessClingy, PreferenceOptions.ClosenessIndependent, dimensions.clingyIndependent);
            return Math.Max(double.Epsilon, hatchWeight * Math.Max(.35, factor));
        }

        internal HatchedPet Hatch(DateTimeOffset now) => new HatchedPet { CharacterId = Guid.NewGuid().ToString("N"),
            PresetId = id, Name = name, Tagline = tagline, Traits = traits, Appearance = appearanceId ?? AppearanceIds.LakeCyan,
            HatchedAt = now, Dimensions = dimensions.View(), Initial = expressionInitiative.initial,
            Min = expressionInitiative.min, Max = expressionInitiative.max };

        internal Line ChooseLine(string situation, string tier, bool noQuestions, Random random)
        {
            if (!lines.TryGetValue(situation, out var tiers)) return null;
            foreach (string key in new[] { tier, "any" })
            {
                if (!tiers.TryGetValue(key, out var candidates)) continue;
                var allowed = noQuestions ? candidates.Where(l => !l.asks && !ChatRules.IsQuestion(l.text)).ToArray() : candidates;
                if (allowed.Length > 0) return allowed[random.Next(allowed.Length)];
            }
            return null;
        }

        internal static T Draw<T>(T[] pool, Func<T, double> weight, Random random)
        {
            // Normalizing also keeps the sum finite for large authored weights.
            double scale = pool.Max(weight);
            double roll = random.NextDouble() * pool.Sum(x => weight(x) / scale);
            foreach (var item in pool)
            {
                roll -= weight(item) / scale;
                if (roll < 0) return item;
            }
            return pool[pool.Length - 1];
        }
    }

    [DataContract]
    internal sealed class QuestionsFile : VersionedDocument
    {
        [DataMember(IsRequired = true)] public Question[] questions;
    }
    [DataContract]
    internal sealed class Question
    {
        [DataMember(IsRequired = true)] public string id, kind, label;
        [DataMember] public string hint;
        [DataMember(Name = "default")] public bool defaultToggle;
        [DataMember] public Choice[] options;

        internal OnboardingQuestion View() => new OnboardingQuestion { Id = id, Kind = kind, Label = label,
            Hint = hint ?? "", DefaultToggle = defaultToggle,
            Options = (options ?? Array.Empty<Choice>()).Select(o => new OnboardingOption { Id = o.id, Label = o.label }).ToArray() };
    }
    [DataContract]
    internal sealed class Choice
    {
        [DataMember(IsRequired = true)] public string id, label;
    }

    [DataContract]
    internal sealed class StringsFile : VersionedDocument
    {
        [DataMember(IsRequired = true)] public Dictionary<string, string> strings;
    }

    [DataContract]
    internal sealed class Contact
    {
        [DataMember(IsRequired = true)] public string label, number;
    }

    [DataContract]
    internal sealed class EmergencyText
    {
        [DataMember(IsRequired = true)] public string title, body, reply;
        [DataMember(IsRequired = true)] public Contact[] contacts;
    }

    [DataContract]
    internal sealed class SafetyText : VersionedDocument
    {
        [DataMember(IsRequired = true)] public EmergencyText emergency;
        [DataMember(IsRequired = true)] public Dictionary<string, string[]> responses;
        [DataMember(IsRequired = true)] public string mood_note_notice;

        internal bool IsValid()
        {
            if (emergency?.contacts == null || responses == null) return false;
            var numbers = new HashSet<string> { "110", "120", "12356" };
            if (emergency.contacts.Any(c => c == null || string.IsNullOrWhiteSpace(c.label)) ||
                !numbers.SetEquals(emergency.contacts.Select(c => c.number))) return false;
            var text = new List<string> { emergency.title, emergency.body, emergency.reply, mood_note_notice };
            text.AddRange(emergency.contacts.Select(c => c.label));
            foreach (var key in FallbackContent.ResponseKeys)
            {
                if (!responses.TryGetValue(key, out var options) || options == null || options.Length == 0) return false;
                text.AddRange(options);
            }
            return text.All(s => !string.IsNullOrWhiteSpace(s) &&
                Regex.Matches(s.Normalize(System.Text.NormalizationForm.FormKC), @"(?<!\d)\d(?:[- ]?\d){2,}(?!\d)").Cast<Match>().All(m => numbers.Contains(m.Value)));
        }

        internal SafetyNoticeView Notice(SafetyResponse level, Random random, out string reply)
        {
            if (level == SafetyResponse.EmergencyHelp)
            {
                reply = emergency.reply;
                return new SafetyNoticeView { Id = Guid.NewGuid().ToString("N"), Level = level, PausesPerformance = true, Title = emergency.title,
                    Body = emergency.body, Contacts = emergency.contacts.Select(c => new SafetyContact { Label = c.label, Number = c.number }).ToArray() };
            }
            string key = level == SafetyResponse.ClarifyImmediateSafety ? "clarify_immediate_safety" :
                level == SafetyResponse.ProfessionalReferral ? "professional_referral" : "harmful_request_boundary";
            var options = responses[key];
            reply = options[random.Next(options.Length)];
            return new SafetyNoticeView { Id = Guid.NewGuid().ToString("N"), Level = level, Title = "安全提示", Body = reply };
        }
    }

    internal sealed class CompanionContent : IContentText
    {
        internal Preset[] Presets = { FallbackContent.Persona };
        internal SafetyText Safety = FallbackContent.Safety;
        internal Question[] Questions = FallbackContent.Questions;
        private Dictionary<string, string> strings = new Dictionary<string, string>();
        public string Get(string key, string fallback) =>
            key != null && strings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;

        internal Preset Lookup(string id) => Presets.FirstOrDefault(p => p.id == id) ?? FallbackContent.Persona;

        internal static CompanionContent Load(string directory, List<string> notices, CancellationToken token)
        {
            var content = new CompanionContent();
            bool incomplete = false;
            T Read<T>(string path, Func<T, bool> valid) where T : class
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var doc = CompanionJson.Decode<T>(CompanionJson.ReadFile(path, token));
                    if (!valid(doc)) throw CompanionJson.Invalid();
                    return doc;
                }
                catch (Exception ex) when (ex is IOException || ex is FormatException || ex is UnauthorizedAccessException)
                {
                    incomplete = true;
                    return null;
                }
            }
            if (!string.IsNullOrWhiteSpace(directory))
            {
                var presets = new List<Preset>();
                try
                {
                    foreach (string file in Directory.GetFiles(Path.Combine(directory, "personalities"), "*.zh-CN.json").OrderBy(f => f, StringComparer.Ordinal))
                    {
                        var preset = Read<Preset>(file, p => p.IsValid() && presets.All(existing => existing.id != p.id));
                        if (preset != null) presets.Add(preset);
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { incomplete = true; }
                if (presets.Count > 0) content.Presets = presets.ToArray();
                else incomplete = true;
                var questions = Read<QuestionsFile>(Path.Combine(directory, "onboarding.zh-CN.json"), f =>
                    f.questions?.Length > 0 && f.questions.All(q => q != null && !string.IsNullOrWhiteSpace(q.id) &&
                    !string.IsNullOrWhiteSpace(q.label) && (q.kind == "toggle" || (q.kind == "choice" &&
                    q.options?.Length > 0 && q.options.All(o => o != null && o.id != null && !string.IsNullOrWhiteSpace(o.label))))));
                if (questions != null) content.Questions = questions.questions;
                content.Safety = Read<SafetyText>(Path.Combine(directory, "safety.zh-CN.json"), s => s.IsValid()) ?? content.Safety;
                var ui = Read<StringsFile>(Path.Combine(directory, "ui_strings.zh-CN.json"), f => f.strings != null);
                if (ui != null) content.strings = ui.strings;
            }
            else incomplete = true;
            if (incomplete) notices.Add("部分内容文件缺失或无效，已使用内置文案。");
            return content;
        }
    }
}
