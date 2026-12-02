using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using Xiaosu.Avatar.Graybox;
using Xiaosu.Core.Companion;

namespace Xiaosu.Avatar.Tests
{
    public sealed class GrayboxAvatarTests
    {
        [Test]
        public void ReducedMotionCompletesHatchingExactlyOnceWithoutPetals()
        {
            var root = new GameObject("Reduced hatch test");
            try
            {
                var egg = GrayboxEgg.Create(root.transform, null);
                int openings = 0;
                egg.Open(() => openings++);
                egg.Step(.05f);
                egg.ReducedMotion = true;
                egg.Step(.016f);
                egg.Step(.016f);
                Assert.That(egg.IsDone, Is.True);
                Assert.That(openings, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void StandingBoundsMatchOriginFeetHeightAndOneToOneRatio()
        {
            var root = new GameObject("TestStage");
            GrayboxAvatar avatar = null;
            try
            {
                avatar = GrayboxAvatar.Create(root.transform, null, AppearanceIds.WillowGreen);
                avatar.Step(0f, suppressRandomBlink: true);

                var renderers = avatar.GetComponentsInChildren<MeshRenderer>(includeInactive: false);
                Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(6));
                Assert.That(renderers.Length, Is.LessThanOrEqualTo(12)); // compact welded draw-call budget

                var combined = renderers[0].bounds;
                for (var i = 1; i < renderers.Length; i++) combined.Encapsulate(renderers[i].bounds);

                // Feet sit cleanly at origin y = 0; overall height is ~1.95 units; half-width <= ~0.62
                Assert.That(combined.min.y, Is.InRange(-0.03f, 0.03f));
                Assert.That(combined.max.y, Is.InRange(1.85f, 2.02f));
                Assert.That(combined.extents.x, Is.LessThanOrEqualTo(0.66f));

                // 1:1 head-to-body check: HeadMesh + HairCrown span roughly the upper half (~0.94..1.94)
                var headTransform = avatar.transform.Find("Body/Torso/Head");
                Assert.That(headTransform, Is.Not.Null);
                Assert.That(headTransform.position.y, Is.InRange(0.90f, 1.02f));
            }
            finally
            {
                avatar?.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public async Task SupportsAllFivePalettesExpressionsActionsAndCancellation()
        {
            var root = new GameObject("TestStage");
            GrayboxAvatar avatar = null;
            try
            {
                avatar = GrayboxAvatar.Create(root.transform, null, AppearanceIds.LakeCyan);
                var palettes = new[]
                {
                    AppearanceIds.LakeCyan,
                    AppearanceIds.LotusPink,
                    AppearanceIds.MoonWhite,
                    AppearanceIds.WillowGreen,
                    GrayboxPalette.NeutralResearch
                };

                foreach (var id in palettes)
                {
                    await avatar.LoadAsync(id, CancellationToken.None);
                    Assert.That(avatar.AssetId, Is.EqualTo(id));
                }

                using (var cts = new CancellationTokenSource())
                {
                    cts.Cancel();
                    Assert.ThrowsAsync<TaskCanceledException>(async () =>
                        await avatar.LoadAsync(AppearanceIds.LotusPink, cts.Token));
                }

                foreach (var emo in AvatarEmotions.All)
                {
                    avatar.SetExpression(emo);
                    Assert.That(avatar.CurrentExpression, Is.EqualTo(emo));
                    avatar.Step(0.05f, suppressRandomBlink: true);
                }

                avatar.SetExpression("non_existent_emotion");
                Assert.That(avatar.CurrentExpression, Is.EqualTo(AvatarEmotions.Neutral));

                foreach (var act in AvatarActions.All)
                {
                    avatar.PlayAction(act);
                    Assert.That(avatar.CurrentAction, Is.EqualTo(act));
                    avatar.Step(0.05f, suppressRandomBlink: true);
                }

                // Finite action returns to Idle once completed
                avatar.PlayAction(AvatarActions.Nod);
                Assert.That(avatar.IsBusy, Is.True);
                for (var i = 0; i < 30; i++) avatar.Step(0.08f, suppressRandomBlink: true);
                Assert.That(avatar.CurrentAction, Is.EqualTo(AvatarActions.Idle));
                Assert.That(avatar.IsBusy, Is.False);
            }
            finally
            {
                avatar?.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void HitTestFollowsSilhouetteAndPoseOffsets()
        {
            var root = new GameObject("TestStage");
            GrayboxAvatar avatar = null;
            try
            {
                avatar = GrayboxAvatar.Create(root.transform, null, AppearanceIds.LotusPink);
                avatar.Step(0f, suppressRandomBlink: true);

                // Standing hits: head, side gingham bow, pinafore skirt, shoes
                Assert.That(avatar.HitTest(new Vector3(0f, 1.40f, 0f)), Is.True);
                Assert.That(avatar.HitTest(new Vector3(0.32f, 1.74f, 0f)), Is.True);
                Assert.That(avatar.HitTest(new Vector3(0f, 0.55f, 0f)), Is.True);
                Assert.That(avatar.HitTest(new Vector3(0.11f, 0.05f, 0f)), Is.True);

                // Transparent desktop exterior misses
                Assert.That(avatar.HitTest(new Vector3(0.85f, 1.0f, 0f)), Is.False);
                Assert.That(avatar.HitTest(new Vector3(0f, 2.25f, 0f)), Is.False);
                Assert.That(avatar.HitTest(new Vector3(0.50f, 0.08f, 0f)), Is.False);

                // JumpHappy lifts body upward: point above standing crown becomes hit at peak jump
                avatar.SetTemperament(1.25f, 1.30f);
                avatar.PlayAction(AvatarActions.JumpHappy);
                for (var i = 0; i < 16; i++) avatar.Step(1f / 60f, suppressRandomBlink: true);
                Assert.That(avatar.HitTest(new Vector3(0f, 2.08f, 0f)), Is.True);
            }
            finally
            {
                avatar?.Dispose();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void FallsBackCleanlyToSuppliedLitMaterialWhenToonShaderUnavailable()
        {
            var root = new GameObject("TestStage");
            var fallbackShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            var customLit = new Material(fallbackShader);
            GrayboxAvatar avatar = null;
            try
            {
                avatar = GrayboxAvatar.CreateInternal(root.transform, customLit, AppearanceIds.MoonWhite, forceFallback: true);
                Assert.That(avatar.UsingFallbackMaterial, Is.True);

                avatar.SetExpression(AvatarEmotions.Happy);
                avatar.SetMouthOpen(0.6f);
                avatar.Step(0.05f, suppressRandomBlink: true);

                var egg = GrayboxEgg.Create(root.transform, customLit);
                Assert.That(egg.HitTest(new Vector3(0f, 0.75f, 0f)), Is.True);
                var burstFired = false;
                egg.Open(() => burstFired = true);
                for (var i = 0; i < 100; i++) egg.Step(0.02f);
                Assert.That(burstFired, Is.True);
                Object.DestroyImmediate(egg.gameObject);
            }
            finally
            {
                avatar?.Dispose();
                Object.DestroyImmediate(customLit);
                Object.DestroyImmediate(root);
            }
        }
    }
}
