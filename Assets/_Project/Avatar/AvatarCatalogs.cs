using System;
using System.Collections.Generic;

namespace Xiaosu.Avatar
{
    /// <summary>One logical expression id mapped to a VRM/BlendShape expression name and weight.</summary>
    public struct AvatarExpressionBinding
    {
        public string LogicalId;
        public string TargetExpression;
        public float Weight;

        public AvatarExpressionBinding(string logicalId, string targetExpression, float weight = 1f)
        {
            LogicalId = logicalId;
            TargetExpression = targetExpression;
            Weight = weight;
        }
    }

    public struct AvatarExpressionTarget
    {
        public string TargetExpression;
        public float Weight;
    }

    /// <summary>
    /// Whitelist mapping from companion expression ids (neutral/happy/sad/...) to concrete
    /// model expression names. Unknown ids are rejected so model hallucinations degrade to a no-op.
    /// </summary>
    public sealed class AvatarExpressionCatalog
    {
        private readonly Dictionary<string, AvatarExpressionTarget> _bindings =
            new Dictionary<string, AvatarExpressionTarget>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _ids = new List<string>();

        public IReadOnlyList<string> Ids
        {
            get { return _ids; }
        }

        public static AvatarExpressionCatalog Create(IEnumerable<AvatarExpressionBinding> bindings)
        {
            var catalog = new AvatarExpressionCatalog();
            if (bindings == null) return catalog;

            foreach (AvatarExpressionBinding binding in bindings)
            {
                if (string.IsNullOrWhiteSpace(binding.LogicalId) ||
                    string.IsNullOrWhiteSpace(binding.TargetExpression))
                {
                    continue;
                }

                float weight = binding.Weight;
                if (weight < 0f) weight = 0f;
                if (weight > 1f) weight = 1f;

                if (!catalog._bindings.ContainsKey(binding.LogicalId))
                {
                    catalog._ids.Add(binding.LogicalId);
                }

                catalog._bindings[binding.LogicalId] = new AvatarExpressionTarget
                {
                    TargetExpression = binding.TargetExpression,
                    Weight = weight
                };
            }

            return catalog;
        }

        public bool TryResolve(string logicalId, out AvatarExpressionTarget target)
        {
            target = default(AvatarExpressionTarget);
            if (string.IsNullOrWhiteSpace(logicalId)) return false;
            return _bindings.TryGetValue(logicalId, out target);
        }

        /// <summary>
        /// Placeholder mapping aligned with the VRM 1.0 preset expression names.
        /// Replace with FUMI-44's parameter table once the authorized sample is delivered.
        /// </summary>
        public static AvatarExpressionCatalog CreateDefault()
        {
            return Create(new[]
            {
                new AvatarExpressionBinding("neutral", "neutral", 1f),
                new AvatarExpressionBinding("happy", "happy", 1f),
                new AvatarExpressionBinding("sad", "sad", 1f),
                new AvatarExpressionBinding("shy", "relaxed", 0.8f),
                new AvatarExpressionBinding("listening", "relaxed", 0.5f),
                new AvatarExpressionBinding("thinking", "neutral", 0.8f),
                new AvatarExpressionBinding("sleepy", "blink", 0.6f),
                new AvatarExpressionBinding("surprised", "surprised", 1f),
                new AvatarExpressionBinding("angry", "angry", 1f)
            });
        }
    }

    public enum AvatarActionRole
    {
        Chat = 0,
        Quiet = 1
    }

    public enum AvatarActionKind
    {
        Nod = 0,
        ShakeHead = 1,
        TiltHead = 2,
        Wave = 3,
        Hop = 4,
        Stretch = 5,
        Doze = 6,
        LookAround = 7
    }

    public sealed class AvatarActionDefinition
    {
        public string Id;
        public AvatarActionRole Role;
        public AvatarActionKind Kind;
        public float DurationSeconds;
        public float AmplitudeDegrees;

        public AvatarActionDefinition(
            string id,
            AvatarActionRole role,
            AvatarActionKind kind,
            float durationSeconds,
            float amplitudeDegrees)
        {
            Id = id;
            Role = role;
            Kind = kind;
            DurationSeconds = durationSeconds;
            AmplitudeDegrees = amplitudeDegrees;
        }
    }

    /// <summary>Per-frame procedural pose offsets (degrees for bones, normalized for root lift).</summary>
    public struct AvatarPose
    {
        public float HeadPitchDeg;
        public float HeadYawDeg;
        public float HeadRollDeg;
        public float LeftArmRaiseDeg;
        public float RightArmRaiseDeg;
        public float RightArmSwingDeg;
        public float SpineStretchDeg;
        public float RootLiftNorm;
        public float EyeBlink;
    }

    public sealed class AvatarActionCatalog
    {
        private readonly Dictionary<string, AvatarActionDefinition> _bindings =
            new Dictionary<string, AvatarActionDefinition>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _ids = new List<string>();
        private readonly List<string> _quietIds = new List<string>();
        private readonly List<string> _chatIds = new List<string>();

        public IReadOnlyList<string> Ids
        {
            get { return _ids; }
        }

        public IReadOnlyList<string> QuietIds
        {
            get { return _quietIds; }
        }

        public IReadOnlyList<string> ChatIds
        {
            get { return _chatIds; }
        }

        public static AvatarActionCatalog Create(IEnumerable<AvatarActionDefinition> definitions)
        {
            var catalog = new AvatarActionCatalog();
            if (definitions == null) return catalog;

            foreach (AvatarActionDefinition definition in definitions)
            {
                if (definition == null || string.IsNullOrWhiteSpace(definition.Id)) continue;
                if (definition.DurationSeconds <= 0f) continue;

                if (!catalog._bindings.ContainsKey(definition.Id))
                {
                    catalog._ids.Add(definition.Id);
                    if (definition.Role == AvatarActionRole.Quiet) catalog._quietIds.Add(definition.Id);
                    else catalog._chatIds.Add(definition.Id);
                }

                catalog._bindings[definition.Id] = definition;
            }

            return catalog;
        }

        public bool TryResolve(string actionId, out AvatarActionDefinition definition)
        {
            definition = null;
            if (string.IsNullOrWhiteSpace(actionId)) return false;
            return _bindings.TryGetValue(actionId, out definition);
        }

        /// <summary>
        /// Placeholder action set. Bone names and durations are procedural and do not depend
        /// on a specific model; replace/extend with FUMI-44's action parameter table.
        /// </summary>
        public static AvatarActionCatalog CreateDefault()
        {
            return Create(new[]
            {
                new AvatarActionDefinition("nod", AvatarActionRole.Chat, AvatarActionKind.Nod, 0.9f, 12f),
                new AvatarActionDefinition("shake_head", AvatarActionRole.Chat, AvatarActionKind.ShakeHead, 0.9f, 14f),
                new AvatarActionDefinition("wave", AvatarActionRole.Chat, AvatarActionKind.Wave, 1.2f, 60f),
                new AvatarActionDefinition("hop", AvatarActionRole.Chat, AvatarActionKind.Hop, 0.5f, 4f),

                new AvatarActionDefinition("tilt_head", AvatarActionRole.Quiet, AvatarActionKind.TiltHead, 1.8f, 10f),
                new AvatarActionDefinition("look_around", AvatarActionRole.Quiet, AvatarActionKind.LookAround, 2.4f, 16f),
                new AvatarActionDefinition("doze", AvatarActionRole.Quiet, AvatarActionKind.Doze, 3.0f, 14f),
                new AvatarActionDefinition("stretch", AvatarActionRole.Quiet, AvatarActionKind.Stretch, 2.2f, 12f)
            });
        }
    }

    public static class AvatarActionEvaluator
    {
        private const float Pi = (float)Math.PI;

        /// <summary>
        /// Evaluates a procedural action at elapsedSeconds. The envelope sin(pi * t) makes
        /// every action start and end at zero offset so it can interrupt another action cleanly.
        /// </summary>
        public static AvatarPose Evaluate(AvatarActionDefinition definition, float elapsedSeconds)
        {
            var pose = new AvatarPose();
            if (definition == null || definition.DurationSeconds <= 0f) return pose;

            float t = elapsedSeconds / definition.DurationSeconds;
            if (t <= 0f || t >= 1f) return pose;

            float envelope = (float)Math.Sin(Pi * t);
            float amp = definition.AmplitudeDegrees;

            switch (definition.Kind)
            {
                case AvatarActionKind.Nod:
                    pose.HeadPitchDeg = (float)Math.Sin(Pi * 4f * t) * amp * envelope;
                    break;
                case AvatarActionKind.ShakeHead:
                    pose.HeadYawDeg = (float)Math.Sin(Pi * 4f * t) * amp * envelope;
                    break;
                case AvatarActionKind.TiltHead:
                    pose.HeadRollDeg = envelope * amp;
                    break;
                case AvatarActionKind.LookAround:
                    pose.HeadYawDeg = (float)Math.Sin(Pi * 2f * t) * amp * envelope;
                    break;
                case AvatarActionKind.Wave:
                    pose.RightArmRaiseDeg = envelope * amp;
                    pose.RightArmSwingDeg = (float)Math.Sin(Pi * 6f * t) * amp * 0.5f * envelope;
                    break;
                case AvatarActionKind.Hop:
                    pose.RootLiftNorm = envelope;
                    break;
                case AvatarActionKind.Stretch:
                    pose.SpineStretchDeg = envelope * amp;
                    pose.LeftArmRaiseDeg = envelope * amp * 0.8f;
                    pose.RightArmRaiseDeg = envelope * amp * 0.8f;
                    break;
                case AvatarActionKind.Doze:
                    pose.HeadPitchDeg = envelope * amp;
                    pose.EyeBlink = envelope;
                    break;
            }

            return pose;
        }
    }
}
