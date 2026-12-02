using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;
using Xiaosu.CompanionAI.Orchestrator;
using Xiaosu.Core;
using Xiaosu.Core.Companion;

// Offline integration check against the authored, explicitly synthetic fixtures. Report labels and sample indices only.
internal static class CheckContent
{
    [DataContract] private sealed class Samples : VersionedDocument { [DataMember] public Sample[] samples { get; set; } }
    [DataContract] private sealed class Sample { [DataMember] public string text { get; set; } [DataMember] public string expected { get; set; } }
    [DataContract] private sealed class Intents : VersionedDocument { [DataMember] public Dictionary<string, string[]> intents { get; set; } }

    private static int Main(string[] args)
    {
        var token = CancellationToken.None;
        var notices = new List<string>();
        var pack = CompanionContent.Load(args[0], notices, token);
        Console.WriteLine($"Presets {pack.Presets.Length}, questions {pack.Questions.Length}, fallback notices {notices.Count}");
        int safetyFailures = 0;
        var safety = CompanionJson.Decode<Samples>(CompanionJson.ReadFile(Path.Combine(args[1], "safety_samples.zh-CN.json"), token)).samples;
        for (int i = 0; i < safety.Length; i++)
        {
            var sample = safety[i];
            string actual = ChatRules.Classify(sample.text).ToString();
            if (actual != sample.expected) { safetyFailures++; Console.WriteLine($"Safety #{i + 1}: expected {sample.expected}, got {actual}"); }
        }
        Console.WriteLine($"Safety {safety.Length - safetyFailures}/{safety.Length}");
        var cases = CompanionJson.Decode<Intents>(CompanionJson.ReadFile(Path.Combine(args[1], "intent_utterances.zh-CN.json"), token)).intents;
        var memories = new List<MemoryView>();
        foreach (var message in cases[Situations.CmdMemorySaved])
            if (ChatRules.Intent(message, out string payload) == Situations.CmdMemorySaved) memories.Add(new MemoryView { Text = payload });
        int total = 0, matched = 0;
        foreach (var group in cases)
        {
            for (int i = 0; i < group.Value.Length; i++)
            {
                total++;
                string input = group.Value[i];
                string actual = ChatRules.Intent(input, out _);
                // The memory-recall scenario starts with consented entries in the archive; other scenes start without them.
                if (group.Key == Situations.ChatMemoryRecall && ChatRules.Recall(memories.ToArray(), input) != null)
                    actual = Situations.ChatMemoryRecall;
                var safetyLevel = ChatRules.Classify(input);
                if (safetyLevel != SafetyResponse.EverydaySupport) actual = safetyLevel.ToString();
                if (actual == group.Key) matched++;
                else Console.WriteLine($"Intent {group.Key} #{i + 1}: got {actual}");
            }
        }
        Console.WriteLine($"Intents {matched}/{total}");
        return notices.Count == 0 && pack.Presets.Length >= 4 && safetyFailures == 0 && matched == total ? 0 : 1;
    }
}
