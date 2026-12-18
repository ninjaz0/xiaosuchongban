using System.Collections.Generic;
using NUnit.Framework;
using Xiaosu.Avatar;
using Xiaosu.Platform;

namespace Xiaosu.Tests
{
    public sealed class AvatarPresentationTests
    {
        [Test]
        public void StageControllerFollowsEggHatchCharacterAndCancel()
        {
            var controller = new AvatarStageController();
            var stages = new List<AvatarStage>();
            controller.Changed += stages.Add;

            Assert.That(controller.Stage, Is.EqualTo(AvatarStage.Egg));
            Assert.That(controller.CompleteHatch(), Is.False);
            Assert.That(controller.CancelHatch(), Is.False);

            Assert.That(controller.BeginHatch(), Is.True);
            Assert.That(controller.Stage, Is.EqualTo(AvatarStage.Hatching));
            Assert.That(controller.BeginHatch(), Is.False);

            Assert.That(controller.CancelHatch(), Is.True);
            Assert.That(controller.Stage, Is.EqualTo(AvatarStage.Egg));

            Assert.That(controller.BeginHatch(), Is.True);
            Assert.That(controller.CompleteHatch(), Is.True);
            Assert.That(controller.Stage, Is.EqualTo(AvatarStage.Character));

            controller.ShowEgg();
            Assert.That(controller.Stage, Is.EqualTo(AvatarStage.Egg));
            Assert.That(stages, Is.EqualTo(new[]
            {
                AvatarStage.Hatching, AvatarStage.Egg,
                AvatarStage.Hatching, AvatarStage.Character,
                AvatarStage.Egg
            }));
        }

        [Test]
        public void ExpressionCatalogWhitelistsIdsAndClampsWeights()
        {
            AvatarExpressionCatalog catalog = AvatarExpressionCatalog.CreateDefault();

            AvatarExpressionTarget happy;
            Assert.That(catalog.TryResolve("HAPPY", out happy), Is.True);
            Assert.That(happy.TargetExpression, Is.EqualTo("happy"));
            Assert.That(happy.Weight, Is.EqualTo(1f));

            AvatarExpressionTarget shy;
            Assert.That(catalog.TryResolve("shy", out shy), Is.True);
            Assert.That(shy.Weight, Is.InRange(0f, 1f));

            AvatarExpressionTarget unknown;
            Assert.That(catalog.TryResolve("dance", out unknown), Is.False);
            Assert.That(catalog.TryResolve(null, out unknown), Is.False);
            Assert.That(catalog.Ids, Does.Contain("neutral"));
            Assert.That(catalog.Ids, Does.Contain("happy"));
        }

        [Test]
        public void ActionCatalogSeparatesChatAndQuietActions()
        {
            AvatarActionCatalog catalog = AvatarActionCatalog.CreateDefault();

            Assert.That(catalog.ChatIds, Does.Contain("nod"));
            Assert.That(catalog.ChatIds, Does.Contain("wave"));
            Assert.That(catalog.QuietIds, Does.Contain("tilt_head"));
            Assert.That(catalog.QuietIds, Does.Not.Contain("wave"));

            AvatarActionDefinition definition;
            Assert.That(catalog.TryResolve("wave", out definition), Is.True);
            Assert.That(definition.Role, Is.EqualTo(AvatarActionRole.Chat));
            Assert.That(catalog.TryResolve("unknown", out definition), Is.False);
        }

        [Test]
        public void ActionEvaluatorStartsAndEndsAtZeroWithPeakInside()
        {
            var wave = new AvatarActionDefinition(
                "wave", AvatarActionRole.Chat, AvatarActionKind.Wave, 1.2f, 60f);

            AvatarPose start = AvatarActionEvaluator.Evaluate(wave, 0f);
            AvatarPose end = AvatarActionEvaluator.Evaluate(wave, 1.2f);
            Assert.That(start.RightArmRaiseDeg, Is.EqualTo(0f));
            Assert.That(end.RightArmRaiseDeg, Is.EqualTo(0f));

            float maxRaise = 0f;
            for (int i = 1; i < 120; i++)
            {
                AvatarPose pose = AvatarActionEvaluator.Evaluate(wave, 1.2f * i / 120f);
                if (pose.RightArmRaiseDeg > maxRaise) maxRaise = pose.RightArmRaiseDeg;
            }

            Assert.That(maxRaise, Is.GreaterThan(50f));
            Assert.That(maxRaise, Is.LessThanOrEqualTo(60.01f));

            var hop = new AvatarActionDefinition(
                "hop", AvatarActionRole.Chat, AvatarActionKind.Hop, 0.5f, 4f);
            AvatarPose hopPeak = AvatarActionEvaluator.Evaluate(hop, 0.25f);
            Assert.That(hopPeak.RootLiftNorm, Is.EqualTo(1f).Within(0.001f));

            var doze = new AvatarActionDefinition(
                "doze", AvatarActionRole.Quiet, AvatarActionKind.Doze, 3f, 14f);
            AvatarPose dozePeak = AvatarActionEvaluator.Evaluate(doze, 1.5f);
            Assert.That(dozePeak.HeadPitchDeg, Is.EqualTo(14f).Within(0.001f));
            Assert.That(dozePeak.EyeBlink, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void VowelMixerClampsWeightsAndMapsToVrmPresets()
        {
            var mixer = new AvatarVowelMixer();
            Assert.That(mixer.HasActiveVowel, Is.False);

            mixer.SetWeight(AvatarVowel.A, 2f);
            mixer.SetWeight(AvatarVowel.I, -1f);
            mixer.SetWeight(AvatarVowel.O, 0.6f);

            Assert.That(mixer.GetWeight(AvatarVowel.A), Is.EqualTo(1f));
            Assert.That(mixer.GetWeight(AvatarVowel.I), Is.EqualTo(0f));
            Assert.That(mixer.HasActiveVowel, Is.True);
            Assert.That(mixer.DominantVowel, Is.EqualTo(AvatarVowel.A));

            Assert.That(AvatarVowelMixer.ExpressionPresetName(AvatarVowel.A), Is.EqualTo("aa"));
            Assert.That(AvatarVowelMixer.ExpressionPresetName(AvatarVowel.I), Is.EqualTo("ih"));
            Assert.That(AvatarVowelMixer.ExpressionPresetName(AvatarVowel.U), Is.EqualTo("ou"));
            Assert.That(AvatarVowelMixer.ExpressionPresetName(AvatarVowel.E), Is.EqualTo("ee"));
            Assert.That(AvatarVowelMixer.ExpressionPresetName(AvatarVowel.O), Is.EqualTo("oh"));

            mixer.Reset();
            Assert.That(mixer.HasActiveVowel, Is.False);
            Assert.That(mixer.GetWeight(AvatarVowel.O), Is.EqualTo(0f));
        }

        [Test]
        public void HitRegionUnionsClampedRectsAndRejectsOutsidePoints()
        {
            var region = new AvatarHitRegion();
            region.AddRect(0.2f, 0.3f, 0.6f, 0.8f);
            region.AddRect(-0.2f, 0.1f, 0.1f, 0.2f); // clamped to [0,0.1] x [0.1,0.2]
            region.AddRect(0.9f, 0.9f, 1.2f, 1.2f); // clamped to [0.9,1] x [0.9,1]
            region.AddRect(0.5f, 0.5f, 0.5f, 0.7f); // empty, ignored
            region.AddRect(1.5f, 1.5f, 2f, 2f);     // fully outside, ignored

            Assert.That(region.Count, Is.EqualTo(3));
            Assert.That(region.Contains(0.4f, 0.5f), Is.True);
            Assert.That(region.Contains(0.05f, 0.15f), Is.True);
            Assert.That(region.Contains(0.95f, 0.95f), Is.True);
            Assert.That(region.Contains(0.7f, 0.5f), Is.False);
            Assert.That(region.Contains(-0.01f, 0.5f), Is.False);
            Assert.That(region.Contains(0.5f, 1.01f), Is.False);

            region.Clear();
            Assert.That(region.Count, Is.EqualTo(0));
            Assert.That(region.Contains(0.4f, 0.5f), Is.False);
        }

        [Test]
        public void IdleSchedulerIsDeterministicSeededAndPausable()
        {
            var quiet = new[] { "tilt_head", "look_around", "doze" };
            var a = new IdleActionScheduler(quiet, 1f, 2f, 1234);
            var b = new IdleActionScheduler(quiet, 1f, 2f, 1234);

            Assert.That(a.TimeUntilNextAction, Is.EqualTo(b.TimeUntilNextAction));
            Assert.That(a.TimeUntilNextAction, Is.InRange(1f, 2f));

            var firedA = new List<string>();
            var firedB = new List<string>();
            for (int i = 0; i < 300; i++)
            {
                string actionA = a.Tick(0.1f);
                string actionB = b.Tick(0.1f);
                if (actionA != null) firedA.Add(actionA);
                if (actionB != null) firedB.Add(actionB);
            }

            Assert.That(firedA.Count, Is.GreaterThan(10));
            Assert.That(firedA, Is.EqualTo(firedB));
            Assert.That(quiet, Does.Contain(firedA[0]));

            a.SetPaused(true);
            float before = a.TimeUntilNextAction;
            for (int i = 0; i < 100; i++) Assert.That(a.Tick(0.5f), Is.Null);
            Assert.That(a.TimeUntilNextAction, Is.EqualTo(before));
        }

        [Test]
        public void GazeMathClampsTargetsAndMovesAtLimitedSpeed()
        {
            AvatarGazeAngles target = AvatarGazeMath.ComputeTarget(5f, -5f, 20f, 10f);
            Assert.That(target.YawDeg, Is.EqualTo(20f));
            Assert.That(target.PitchDeg, Is.EqualTo(-10f));

            var current = new AvatarGazeAngles { YawDeg = 0f, PitchDeg = 0f };
            AvatarGazeAngles stepped = AvatarGazeMath.MoveTowards(current, target, 100f, 0.1f);
            Assert.That(stepped.YawDeg, Is.EqualTo(10f).Within(0.001f));
            Assert.That(stepped.PitchDeg, Is.EqualTo(-10f).Within(0.001f));

            AvatarGazeAngles reached = AvatarGazeMath.MoveTowards(stepped, target, 100f, 1f);
            Assert.That(reached.YawDeg, Is.EqualTo(20f));
            Assert.That(reached.PitchDeg, Is.EqualTo(-10f));
        }

        [Test]
        public void DynamicWindowSettingsResolveWidthHeightAndHitCallback()
        {
            var settings = new DesktopWindowSettings();
            Assert.That(settings.EffectiveWidthDip, Is.EqualTo(200));
            Assert.That(settings.EffectiveHeightDip, Is.EqualTo(200));

            settings.WindowWidthDip = 260;
            settings.WindowHeightDip = 320;
            settings.PetBottomOffsetDip = 301;
            settings.Validate();

            Assert.That(settings.EffectiveWidthDip, Is.EqualTo(260));
            Assert.That(settings.EffectiveHeightDip, Is.EqualTo(320));

            Assert.That(
                DesktopWindowGeometry.PetBottomOffsetPixels(400, 1.25f, settings),
                Is.EqualTo((int)System.Math.Round(301 * 1.25f)));

            var legacy = new DesktopWindowSettings();
            legacy.Validate();
            Assert.That(
                DesktopWindowGeometry.PetBottomOffsetPixels(250, 1f, legacy),
                Is.EqualTo(DesktopWindowGeometry.PetDiscBottomOffset(250, legacy.HitRadiusRatio)));
        }

        [Test]
        public void DynamicHitTestUsesCallbackAndFallsBackToDisc()
        {
            var settings = new DesktopWindowSettings
            {
                HitTestMode = DesktopWindowHitTestMode.Dynamic,
                HitTestClientPixels = (x, y) => x >= 100f && x <= 200f && y >= 50f && y <= 250f
            };
            settings.Validate();

            Assert.That(DesktopWindowGeometry.IsClientPointHit(settings, 260, 320, 150f, 100f), Is.True);
            Assert.That(DesktopWindowGeometry.IsClientPointHit(settings, 260, 320, 50f, 100f), Is.False);
            Assert.That(DesktopWindowGeometry.IsClientPointHit(settings, 260, 320, -1f, 100f), Is.False);
            Assert.That(DesktopWindowGeometry.IsClientPointHit(settings, 260, 320, 260f, 100f), Is.False);

            // Dynamic mode without a callback degrades to the circular disc.
            var noCallback = new DesktopWindowSettings
            {
                HitTestMode = DesktopWindowHitTestMode.Dynamic
            };
            noCallback.Validate();
            Assert.That(DesktopWindowGeometry.IsClientPointHit(noCallback, 200, 200, 100f, 100f), Is.True);
            Assert.That(DesktopWindowGeometry.IsClientPointHit(noCallback, 200, 200, 2f, 2f), Is.False);

            // Disc mode ignores the callback.
            var disc = new DesktopWindowSettings
            {
                HitTestMode = DesktopWindowHitTestMode.Disc,
                HitTestClientPixels = (x, y) => true
            };
            disc.Validate();
            Assert.That(DesktopWindowGeometry.IsClientPointHit(disc, 200, 200, 2f, 2f), Is.False);
            Assert.That(DesktopWindowGeometry.IsClientPointHit(disc, 200, 200, 100f, 100f), Is.True);
        }
    }
}
