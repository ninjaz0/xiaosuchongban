using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Xiaosu.Avatar.Graybox;
using Xiaosu.Core.Companion;

namespace Xiaosu.Avatar.Editor
{
    /// <summary>
    /// Repeatable offscreen Metal PNG atlas generator for FUMI-44.
    /// Instantiates real runtime <see cref="GrayboxAvatar"/> and <see cref="GrayboxEgg"/> objects
    /// in an isolated unsaved scene with the same orthographic camera and key/fill/ambient lighting
    /// as XiaosuDesktopApp, and writes gitignored verification sheets to Logs/FUMI-44-Preview/.
    ///
    /// CLI (real Metal GPU, do NOT pass -nographics):
    ///   /Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity \
    ///     -batchmode -quit -projectPath "$PWD" \
    ///     -executeMethod Xiaosu.Avatar.Editor.AvatarPreviewAtlasGenerator.GenerateAll \
    ///     -logFile "$PWD/Logs/AvatarPreviewAtlas.log"
    /// </summary>
    public static class AvatarPreviewAtlasGenerator
    {
        public const string TemplateMaterialAssetPath = "Assets/_Project/Avatar/Resources/XiaosuAvatarToonTemplate.mat";
        public const string ShaderAssetPath = "Assets/_Project/Avatar/Resources/XiaosuAvatarToon.shader";
        public const string FallbackLitMaterialPath = "Assets/_Project/Avatar/Graybox/Graybox_Lit.mat";
        public const string DefaultOutputRelativeDir = "Logs/FUMI-44-Preview";

        private static readonly string[] AllFivePalettes =
        {
            AppearanceIds.LakeCyan,
            AppearanceIds.LotusPink,
            AppearanceIds.MoonWhite,
            AppearanceIds.WillowGreen,
            GrayboxPalette.NeutralResearch
        };

        private static readonly string[] KeyActionsPart1 =
        {
            AvatarActions.WaveSmall,
            AvatarActions.WaveBig,
            AvatarActions.LookUpPause,
            AvatarActions.Nod,
            AvatarActions.Shy,
            AvatarActions.Think,
            AvatarActions.JumpHappy,
            AvatarActions.ReadNotebook
        };

        private static readonly string[] KeyActionsPart2 =
        {
            AvatarActions.Sit,
            AvatarActions.Doze,
            AvatarActions.Sleep,
            AvatarActions.Dangle,
            AvatarActions.Fall,
            AvatarActions.Celebrate,
            AvatarActions.Spin
        };

        [MenuItem("Xiaosu/Avatar/Ensure Toon Template Material")]
        public static void EnsureToonTemplateMaterial()
        {
            AssetDatabase.ImportAsset(ShaderAssetPath, ImportAssetOptions.ForceUpdate);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderAssetPath);
            if (shader == null)
                throw new InvalidOperationException("Failed to load shader at " + ShaderAssetPath);

            var existing = AssetDatabase.LoadAssetAtPath<Material>(TemplateMaterialAssetPath);
            if (existing == null)
            {
                var mat = new Material(shader) { name = "XiaosuAvatarToonTemplate" };
                AssetDatabase.CreateAsset(mat, TemplateMaterialAssetPath);
                AssetDatabase.SaveAssets();
            }
            else if (existing.shader != shader)
            {
                existing.shader = shader;
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
            }
        }

        [MenuItem("Xiaosu/Avatar/Generate FUMI-44 Preview Atlases")]
        public static void GenerateAll()
        {
            try
            {
                if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                {
                    throw new InvalidOperationException(
                        "GraphicsDeviceType is Null (-nographics). Run without -nographics so Metal renders real shaders.");
                }

                EnsureToonTemplateMaterial();
                var projectRoot = Directory.GetParent(Application.dataPath)!.FullName;
                var outDir = Path.Combine(projectRoot, DefaultOutputRelativeDir);
                Directory.CreateDirectory(outDir);

                var previousScenePath = EditorSceneManager.GetActiveScene().path;
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                var rigRoot = new GameObject("PreviewRig");
                var cam = CreatePreviewCamera(rigRoot.transform);
                SetupDesktopLighting(rigRoot.transform);
                var litMat = AssetDatabase.LoadAssetAtPath<Material>(FallbackLitMaterialPath);

                try
                {
                    Debug.Log($"[FUMI-44 Preview] Rendering on GPU={SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), colorSpace={QualitySettings.activeColorSpace}");

                    RenderPalettesTurnaround(outDir, rigRoot.transform, cam, litMat);
                    RenderExpressionsAndRig(outDir, rigRoot.transform, cam, litMat);
                    RenderKeyActionsPart1(outDir, rigRoot.transform, cam, litMat);
                    RenderKeyActionsPart2(outDir, rigRoot.transform, cam, litMat);
                    RenderAll31ActionsCatalog(outDir, rigRoot.transform, cam, litMat);
                    Render170PtEquivalenceAndAlpha(outDir, rigRoot.transform, cam, litMat);
                    RenderEggSequence(outDir, rigRoot.transform, cam, litMat);

                    Debug.Log("[FUMI-44 Preview] All 7 PNG atlases written to: " + outDir);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(rigRoot);
                    if (!Application.isBatchMode && !string.IsNullOrEmpty(previousScenePath) && File.Exists(previousScenePath))
                    {
                        EditorSceneManager.OpenScene(previousScenePath, OpenSceneMode.Single);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                throw;
            }
        }

        // =====================================================================
        // Sheet 1: 5 Palettes x 4 Turnaround Angles + 1:1 Proportion Guides
        // =====================================================================
        private static void RenderPalettesTurnaround(string outDir, Transform root, Camera cam, Material litMat)
        {
            const int cellW = 340, cellH = 420, cols = 4, rows = 5;
            var atlas = CreateSheet(cols * cellW, rows * cellH, new Color32(244, 241, 236, 255));
            var angles = new[] { 6f, 34f, 90f, 180f };
            var angleNames = new[] { "FRONT 6D", "3/4 34D", "SIDE 90D", "BACK 180D" };

            var avatar = GrayboxAvatar.Create(root, litMat, AppearanceIds.LakeCyan);
            try
            {
                for (var r = 0; r < rows; r++)
                {
                    var palId = AllFivePalettes[r];
                    avatar.LoadAsync(palId, CancellationToken.None).GetAwaiter().GetResult();
                    avatar.PlayAction(AvatarActions.Idle);
                    avatar.SetExpression(AvatarEmotions.Neutral);
                    avatar.Step(0f, suppressRandomBlink: true);

                    for (var c = 0; c < cols; c++)
                    {
                        avatar.transform.localPosition = Vector3.zero;
                        avatar.transform.localRotation = Quaternion.Euler(0f, angles[c], 0f);
                        avatar.transform.localScale = Vector3.one;

                        var raw = CaptureOrtho(cam, cellW, cellH, centerY: 0.98f, orthoHalfHeight: 1.18f);
                        var showGuides = c == 0;
                        BlitOverCard(atlas, raw, c, r, rows, cellW, cellH,
                            bgTop: new Color32(250, 248, 244, 255),
                            bgBot: new Color32(235, 231, 224, 255),
                            drawProportionGuides: showGuides,
                            centerY: 0.98f, orthoHalfHeight: 1.18f,
                            label: $"{ShortPaletteName(palId)}  {angleNames[c]}");
                        UnityEngine.Object.DestroyImmediate(raw);
                    }
                }
            }
            finally
            {
                avatar.Dispose();
            }

            SavePng(atlas, Path.Combine(outDir, "01_palettes_turnaround.png"));
        }

        // =====================================================================
        // Sheet 2: All 12 Expressions + Lip-Sync + Gaze + litMaterial Fallback
        // =====================================================================
        private static void RenderExpressionsAndRig(string outDir, Transform root, Camera cam, Material litMat)
        {
            const int cellW = 320, cellH = 340, cols = 4, rows = 4;
            var atlas = CreateSheet(cols * cellW, rows * cellH, new Color32(244, 241, 236, 255));

            var avatar = GrayboxAvatar.Create(root, litMat, AppearanceIds.WillowGreen);
            try
            {
                avatar.transform.localRotation = Quaternion.Euler(0f, 6f, 0f);
                for (var i = 0; i < 12; i++)
                {
                    var emo = AvatarEmotions.All[i];
                    avatar.SetExpression(emo);
                    avatar.SetMouthOpen(0f);
                    avatar.SetLookTarget(null);
                    avatar.PlayAction(AvatarActions.Idle);
                    avatar.Step(0f, suppressRandomBlink: true);

                    var raw = CaptureOrtho(cam, cellW, cellH, centerY: 1.42f, orthoHalfHeight: 0.62f);
                    BlitOverCard(atlas, raw, i % cols, i / cols, rows, cellW, cellH,
                        new Color32(251, 249, 245, 255), new Color32(236, 232, 225, 255),
                        false, 1.42f, 0.62f, $"EMO: {emo.ToUpperInvariant()}");
                    UnityEngine.Object.DestroyImmediate(raw);
                }

                // Row 3 Cell 0: Talking MouthOpen = 0.45
                avatar.SetExpression(AvatarEmotions.Neutral);
                avatar.SetMouthOpen(0.45f);
                avatar.Step(0f, suppressRandomBlink: true);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 1.42f, 0.62f)))
                {
                    BlitOverCard(atlas, raw.Tex, 0, 3, rows, cellW, cellH,
                        new Color32(251, 249, 245, 255), new Color32(236, 232, 225, 255),
                        false, 1.42f, 0.62f, "TALK MOUTH 0.45");
                }

                // Row 3 Cell 1: Talking MouthOpen = 0.90
                avatar.SetExpression(AvatarEmotions.Calm);
                avatar.SetMouthOpen(0.90f);
                avatar.Step(0f, suppressRandomBlink: true);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 1.42f, 0.62f)))
                {
                    BlitOverCard(atlas, raw.Tex, 1, 3, rows, cellW, cellH,
                        new Color32(251, 249, 245, 255), new Color32(236, 232, 225, 255),
                        false, 1.42f, 0.62f, "TALK MOUTH 0.90");
                }

                // Row 3 Cell 2: Eye Gaze Target Upper-Left
                avatar.SetExpression(AvatarEmotions.Neutral);
                avatar.SetMouthOpen(0f);
                avatar.SetLookTarget(new Vector3(-2.4f, 2.6f, -2f));
                avatar.Step(0f, suppressRandomBlink: true);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 1.42f, 0.62f)))
                {
                    BlitOverCard(atlas, raw.Tex, 2, 3, rows, cellW, cellH,
                        new Color32(251, 249, 245, 255), new Color32(236, 232, 225, 255),
                        false, 1.42f, 0.62f, "GAZE LOOK LEFT-UP");
                }
            }
            finally
            {
                avatar.Dispose();
            }

            // Row 3 Cell 3: Forced URP/Lit Fallback Verification!
            var fallbackAvatar = GrayboxAvatar.CreateInternal(root, litMat, AppearanceIds.LakeCyan, forceFallback: true);
            try
            {
                fallbackAvatar.transform.localRotation = Quaternion.Euler(0f, 6f, 0f);
                fallbackAvatar.SetExpression(AvatarEmotions.Happy);
                fallbackAvatar.Step(0f, suppressRandomBlink: true);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 0.98f, 1.18f)))
                {
                    BlitOverCard(atlas, raw.Tex, 3, 3, rows, cellW, cellH,
                        new Color32(246, 246, 248, 255), new Color32(228, 230, 235, 255),
                        false, 0.98f, 1.18f, "LITMAT FALLBACK");
                }
            }
            finally
            {
                fallbackAvatar.Dispose();
            }

            SavePng(atlas, Path.Combine(outDir, "02_expressions_12_and_face_rig.png"));
        }

        // =====================================================================
        // Sheet 3 & 4: Key Actions Multi-Frame Filmstrips (15 key actions x 4 frames)
        // =====================================================================
        private static void RenderKeyActionsPart1(string outDir, Transform root, Camera cam, Material litMat)
        {
            const int cellW = 280, cellH = 320, cols = 4;
            var rows = KeyActionsPart1.Length;
            var atlas = CreateSheet(cols * cellW, rows * cellH, new Color32(244, 241, 236, 255));

            for (var r = 0; r < rows; r++)
            {
                var act = KeyActionsPart1[r];
                var pal = AllFivePalettes[r % 4];
                RenderActionStripRow(atlas, r, rows, cellW, cellH, root, cam, litMat, act, pal);
            }
            SavePng(atlas, Path.Combine(outDir, "03_key_actions_part1.png"));
        }

        private static void RenderKeyActionsPart2(string outDir, Transform root, Camera cam, Material litMat)
        {
            const int cellW = 280, cellH = 320, cols = 4;
            var rows = KeyActionsPart2.Length + 1; // +1 row for Quiet vs Lively temperament comparison!
            var atlas = CreateSheet(cols * cellW, rows * cellH, new Color32(244, 241, 236, 255));

            for (var r = 0; r < KeyActionsPart2.Length; r++)
            {
                var act = KeyActionsPart2[r];
                var pal = AllFivePalettes[(r + 1) % 4];
                RenderActionStripRow(atlas, r, rows, cellW, cellH, root, cam, litMat, act, pal);
            }

            // Bottom row: Temperament comparison (Quiet vs Lively on wave_big and jump_happy)
            var tempRow = KeyActionsPart2.Length;
            RenderTemperamentCell(atlas, 0, tempRow, rows, cellW, cellH, root, cam, litMat, 0.78f, 0.72f, AvatarActions.WaveBig, "QUIET WAVE_BIG");
            RenderTemperamentCell(atlas, 1, tempRow, rows, cellW, cellH, root, cam, litMat, 1.28f, 1.32f, AvatarActions.WaveBig, "LIVELY WAVE_BIG");
            RenderTemperamentCell(atlas, 2, tempRow, rows, cellW, cellH, root, cam, litMat, 0.78f, 0.72f, AvatarActions.JumpHappy, "QUIET JUMP");
            RenderTemperamentCell(atlas, 3, tempRow, rows, cellW, cellH, root, cam, litMat, 1.28f, 1.32f, AvatarActions.JumpHappy, "LIVELY JUMP");

            SavePng(atlas, Path.Combine(outDir, "04_key_actions_part2.png"));
        }

        private static void RenderActionStripRow(
            Texture2D atlas, int row, int totalRows, int cellW, int cellH,
            Transform root, Camera cam, Material litMat, string actionId, string paletteId)
        {
            var avatar = GrayboxAvatar.Create(root, litMat, paletteId);
            try
            {
                avatar.transform.localRotation = Quaternion.Euler(0f, 8f, 0f);
                avatar.SetExpression(MatchingEmotionForAction(actionId));
                if (actionId == AvatarActions.Dangle) avatar.SetDragVelocity(new Vector2(950f, 0f));
                avatar.PlayAction(actionId);

                var sampleTimes = SampleTimesForAction(actionId);
                var currentT = 0f;
                for (var c = 0; c < 4; c++)
                {
                    var targetT = sampleTimes[c];
                    AdvanceInSteps(avatar, targetT - currentT);
                    currentT = targetT;
                    if (actionId == AvatarActions.Dangle && c == 2) avatar.SetDragVelocity(new Vector2(-950f, 0f));

                    using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, centerY: 1.05f, orthoHalfHeight: 1.36f)))
                    {
                        BlitOverCard(atlas, raw.Tex, c, row, totalRows, cellW, cellH,
                            new Color32(250, 248, 244, 255), new Color32(234, 230, 223, 255),
                            false, 1.05f, 1.36f, $"{actionId.ToUpperInvariant()} {targetT:0.00}S");
                    }
                }
            }
            finally
            {
                avatar.Dispose();
            }
        }

        private static void RenderTemperamentCell(
            Texture2D atlas, int col, int row, int totalRows, int cellW, int cellH,
            Transform root, Camera cam, Material litMat, float tempo, float amp, string act, string label)
        {
            var avatar = GrayboxAvatar.Create(root, litMat, AppearanceIds.LotusPink);
            try
            {
                avatar.transform.localRotation = Quaternion.Euler(0f, 6f, 0f);
                avatar.SetTemperament(tempo, amp);
                avatar.SetExpression(AvatarEmotions.Happy);
                avatar.PlayAction(act);
                AdvanceInSteps(avatar, act == AvatarActions.JumpHappy ? 0.28f / tempo : 0.42f / tempo);

                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 1.02f, 1.28f)))
                {
                    BlitOverCard(atlas, raw.Tex, col, row, totalRows, cellW, cellH,
                        new Color32(250, 246, 248, 255), new Color32(236, 228, 232, 255),
                        false, 1.02f, 1.28f, label);
                }
            }
            finally
            {
                avatar.Dispose();
            }
        }

        // =====================================================================
        // Sheet 5: Complete 31-Action Contract Catalog
        // =====================================================================
        private static void RenderAll31ActionsCatalog(string outDir, Transform root, Camera cam, Material litMat)
        {
            const int cellW = 220, cellH = 260, cols = 8, rows = 4;
            var atlas = CreateSheet(cols * cellW, rows * cellH, new Color32(244, 241, 236, 255));

            for (var i = 0; i < AvatarActions.All.Length; i++)
            {
                var act = AvatarActions.All[i];
                var pal = AllFivePalettes[i % 4];
                var avatar = GrayboxAvatar.Create(root, litMat, pal);
                try
                {
                    avatar.transform.localRotation = Quaternion.Euler(0f, 8f, 0f);
                    avatar.SetExpression(MatchingEmotionForAction(act));
                    if (act == AvatarActions.Dangle) avatar.SetDragVelocity(new Vector2(800f, 0f));
                    avatar.PlayAction(act);
                    var peakT = SampleTimesForAction(act)[1];
                    AdvanceInSteps(avatar, peakT);

                    using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 1.05f, 1.36f)))
                    {
                        BlitOverCard(atlas, raw.Tex, i % cols, i / cols, rows, cellW, cellH,
                            new Color32(250, 248, 244, 255), new Color32(235, 231, 224, 255),
                            false, 1.05f, 1.36f, act.ToUpperInvariant());
                    }
                }
                finally
                {
                    avatar.Dispose();
                }
            }

            SavePng(atlas, Path.Combine(outDir, "05_all_31_actions_catalog.png"));
        }

        // =====================================================================
        // Sheet 6: 170pt Desktop Equivalence (1x 170px & 2x Retina 340px) + Window Alpha Proof
        // =====================================================================
        private static void Render170PtEquivalenceAndAlpha(string outDir, Transform root, Camera cam, Material litMat)
        {
            const int width = 1480, height = 820;
            var atlas = CreateSheet(width, height, new Color32(238, 236, 232, 255));

            // Top Half (y_top = 0..430): Retina 2x 170pt (= 340px tall character) over:
            //   1) Checkerboard (alpha transparency proof)
            //   2) Raw Framebuffer Alpha Channel (black=0, white=1 -> proves zero interior holes!)
            //   3) Light macOS App Window (#F5F6F8) with MoonWhite palette
            //   4) Dark IDE Window (#1C1F26) with WillowGreen palette
            var cardW = 350;
            var cardH = 420;
            // Ortho half-height so 1.95 model height = 340px inside 420px card:
            // 1.95 / (2 * halfH) = 340 / 420 => halfH = 1.95 * 420 / (2 * 340) = 1.2044f
            const float retinaHalfH = 1.95f * 420f / (2f * 340f);

            var avatar = GrayboxAvatar.Create(root, litMat, AppearanceIds.LakeCyan);
            try
            {
                avatar.transform.localRotation = Quaternion.Euler(0f, 6f, 0f);
                avatar.SetExpression(AvatarEmotions.Happy);
                avatar.PlayAction(AvatarActions.WaveSmall);
                AdvanceInSteps(avatar, 0.55f);

                using (var rawCyan = new TempTex(CaptureOrtho(cam, cardW, cardH, 0.975f, retinaHalfH)))
                {
                    BlitCheckerboardCard(atlas, rawCyan.Tex, x0: 20, yTop: 18, "170PT @2X RETINA (340PX) CHECKER");
                    BlitAlphaInspectionCard(atlas, rawCyan.Tex, x0: 385, yTop: 18, "RAW ALPHA CHANNEL (WHITE=1.0)");
                }

                // Light desktop window test with MoonWhite (hardest light-on-light contrast test!)
                avatar.LoadAsync(AppearanceIds.MoonWhite, CancellationToken.None).GetAwaiter().GetResult();
                avatar.SetExpression(AvatarEmotions.Calm);
                avatar.PlayAction(AvatarActions.Idle);
                avatar.Step(0f, suppressRandomBlink: true);
                using (var rawMoon = new TempTex(CaptureOrtho(cam, cardW, cardH, 0.975f, retinaHalfH)))
                {
                    BlitSolidDesktopCard(atlas, rawMoon.Tex, x0: 750, yTop: 18,
                        new Color32(247, 248, 250, 255), new Color32(232, 235, 240, 255),
                        darkText: true, "170PT @2X ON LIGHT WINDOW (MOON)");
                }

                // Dark IDE window test with WillowGreen
                avatar.LoadAsync(AppearanceIds.WillowGreen, CancellationToken.None).GetAwaiter().GetResult();
                avatar.SetExpression(AvatarEmotions.Teasing);
                avatar.PlayAction(AvatarActions.TiltHead);
                AdvanceInSteps(avatar, 0.65f);
                using (var rawDark = new TempTex(CaptureOrtho(cam, cardW, cardH, 0.975f, retinaHalfH)))
                {
                    BlitSolidDesktopCard(atlas, rawDark.Tex, x0: 1115, yTop: 18,
                        new Color32(28, 31, 38, 255), new Color32(22, 24, 30, 255),
                        darkText: false, "170PT @2X ON DARK IDE (WILLOW)");
                }

                // Bottom Half: Actual 1x 170px pixel-exact renders of all 5 palettes + 0.75x (128px) & 1.25x (212px)!
                const int stripW = 200, stripH = 260;
                // 1.95 / (2 * halfH) = 170 / 260 => halfH = 1.95 * 260 / 340 = 1.491f
                const float oneXHalfH = 1.95f * 260f / 340f;

                var expressions1x = new[]
                {
                    AvatarEmotions.Curious, AvatarEmotions.Happy, AvatarEmotions.Calm,
                    AvatarEmotions.Proud, AvatarEmotions.Neutral
                };
                for (var i = 0; i < 5; i++)
                {
                    avatar.LoadAsync(AllFivePalettes[i], CancellationToken.None).GetAwaiter().GetResult();
                    avatar.SetExpression(expressions1x[i]);
                    avatar.PlayAction(i == 1 ? AvatarActions.WaveBig : AvatarActions.Idle);
                    avatar.transform.localScale = Vector3.one;
                    AdvanceInSteps(avatar, i == 1 ? 0.45f : 0.05f);

                    using (var raw1x = new TempTex(CaptureOrtho(cam, stripW, stripH, 0.975f, oneXHalfH)))
                    {
                        var darkBg = (i % 2 == 1);
                        BlitSolidDesktopCard(atlas, raw1x.Tex, x0: 20 + i * 208, yTop: 465,
                            darkBg ? new Color32(36, 40, 48, 255) : new Color32(248, 247, 244, 255),
                            darkBg ? new Color32(28, 31, 38, 255) : new Color32(236, 234, 229, 255),
                            darkText: !darkBg,
                            $"170PX @1X {ShortPaletteName(AllFivePalettes[i])}");
                    }
                }

                // Scale 0.75x (128px) and Scale 1.25x (212px) user settings
                avatar.LoadAsync(AppearanceIds.LotusPink, CancellationToken.None).GetAwaiter().GetResult();
                avatar.SetExpression(AvatarEmotions.Shy);
                avatar.PlayAction(AvatarActions.Shy);
                AdvanceInSteps(avatar, 0.85f);

                avatar.transform.localScale = Vector3.one * 0.75f;
                using (var rawSmall = new TempTex(CaptureOrtho(cam, stripW, stripH, 0.75f, oneXHalfH)))
                {
                    BlitSolidDesktopCard(atlas, rawSmall.Tex, x0: 20 + 5 * 208, yTop: 465,
                        new Color32(248, 247, 244, 255), new Color32(236, 234, 229, 255),
                        darkText: true, "SCALE 0.75X (128PT)");
                }

                avatar.transform.localScale = Vector3.one * 1.25f;
                using (var rawLarge = new TempTex(CaptureOrtho(cam, stripW, stripH, 1.18f, oneXHalfH)))
                {
                    BlitSolidDesktopCard(atlas, rawLarge.Tex, x0: 20 + 6 * 208, yTop: 465,
                        new Color32(36, 40, 48, 255), new Color32(28, 31, 38, 255),
                        darkText: false, "SCALE 1.25X (212PT)");
                }
            }
            finally
            {
                avatar.Dispose();
            }

            SavePng(atlas, Path.Combine(outDir, "06_170pt_equivalence_and_alpha.png"));
        }

        // =====================================================================
        // Sheet 7: Egg & Hatching Sequence
        // =====================================================================
        private static void RenderEggSequence(string outDir, Transform root, Camera cam, Material litMat)
        {
            const int cellW = 300, cellH = 340, cols = 5, rows = 1;
            var atlas = CreateSheet(cols * cellW, rows * cellH, new Color32(244, 241, 236, 255));

            var egg = GrayboxEgg.Create(root, litMat);
            try
            {
                // 0: Idle
                egg.Step(0.1f);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 0.82f, 1.05f)))
                    BlitOverCard(atlas, raw.Tex, 0, 0, 1, cellW, cellH, new Color32(251, 249, 244, 255), new Color32(235, 230, 222, 255), false, 0.82f, 1.05f, "EGG IDLE");

                // 1: Hover
                egg.SetHover(true);
                for (var i = 0; i < 12; i++) egg.Step(0.04f);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 0.82f, 1.05f)))
                    BlitOverCard(atlas, raw.Tex, 1, 0, 1, cellW, cellH, new Color32(251, 249, 244, 255), new Color32(235, 230, 222, 255), false, 0.82f, 1.05f, "EGG HOVER");

                // 2: Cracking Shake (t = 0.85s)
                egg.Open(null);
                AdvanceEgg(egg, 0.85f);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 0.82f, 1.05f)))
                    BlitOverCard(atlas, raw.Tex, 2, 0, 1, cellW, cellH, new Color32(251, 249, 244, 255), new Color32(235, 230, 222, 255), false, 0.82f, 1.05f, "EGG SHAKE 0.85S");

                // 3: Shell Lift / Crack Split (t = 1.32s)
                AdvanceEgg(egg, 0.47f);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 0.82f, 1.05f)))
                    BlitOverCard(atlas, raw.Tex, 3, 0, 1, cellW, cellH, new Color32(251, 249, 244, 255), new Color32(235, 230, 222, 255), false, 0.82f, 1.05f, "EGG CRACK 1.32S");

                // 4: Petal Burst (t = 1.62s)
                AdvanceEgg(egg, 0.30f);
                using (var raw = new TempTex(CaptureOrtho(cam, cellW, cellH, 0.92f, 1.25f)))
                    BlitOverCard(atlas, raw.Tex, 4, 0, 1, cellW, cellH, new Color32(251, 249, 244, 255), new Color32(235, 230, 222, 255), false, 0.92f, 1.25f, "PETAL BURST");
            }
            finally
            {
                if (egg != null && egg.gameObject != null) UnityEngine.Object.DestroyImmediate(egg.gameObject);
            }

            SavePng(atlas, Path.Combine(outDir, "07_egg_and_hatch.png"));
        }

        // =====================================================================
        // Camera, Lighting & Pixel Compositing Helpers
        // =====================================================================
        private static Camera CreatePreviewCamera(Transform parent)
        {
            var go = new GameObject("OffscreenPreviewCamera");
            go.transform.SetParent(parent, false);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 100f;
            cam.transform.position = new Vector3(0f, 1f, -15f);
            cam.transform.rotation = Quaternion.identity;
            return cam;
        }

        private static void SetupDesktopLighting(Transform parent)
        {
            // Matches XiaosuDesktopApp.SetupLighting()
            var key = new GameObject("Key Light").AddComponent<Light>();
            key.transform.SetParent(parent, false);
            key.type = LightType.Directional;
            key.intensity = 1.05f;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.Euler(32f, -28f, 0f);

            var fill = new GameObject("Fill Light").AddComponent<Light>();
            fill.transform.SetParent(parent, false);
            fill.type = LightType.Directional;
            fill.intensity = 0.35f;
            fill.color = new Color(0.85f, 0.92f, 1f);
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(10f, 35f, 0f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            var ambient = new Color(0.58f, 0.58f, 0.62f);
            RenderSettings.ambientLight = ambient;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(ambient);
            RenderSettings.ambientProbe = probe;
        }

        private static Texture2D CaptureOrtho(Camera cam, int width, int height, float centerY, float orthoHalfHeight)
        {
            cam.transform.position = new Vector3(0f, centerY, -15f);
            cam.orthographicSize = orthoHalfHeight;

            var rtDesc = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 24)
            {
                sRGB = true,
                msaaSamples = 4
            };
            var rt = RenderTexture.GetTemporary(rtDesc);
            var prevActive = RenderTexture.active;
            var prevTarget = cam.targetTexture;

            try
            {
                RenderTexture.active = rt;
                GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                cam.targetTexture = rt;
                cam.Render();

                var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0, recalculateMipMaps: false);
                tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return tex;
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static Texture2D CreateSheet(int width, int height, Color32 bg)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);
            var pixels = new Color32[width * height];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = bg;
            tex.SetPixels32(pixels);
            return tex;
        }

        private static void BlitOverCard(
            Texture2D sheet, Texture2D src, int col, int rowFromTop, int totalRows, int cellW, int cellH,
            Color32 bgTop, Color32 bgBot, bool drawProportionGuides, float centerY, float orthoHalfHeight, string label)
        {
            var x0 = col * cellW;
            var y0 = (totalRows - 1 - rowFromTop) * cellH;
            var sheetW = sheet.width;
            var sheetPixels = sheet.GetPixels32();
            var srcPixels = src.GetPixels32();

            const int margin = 6;
            for (var y = 0; y < cellH; y++)
            {
                var insideY = y >= margin && y < cellH - margin;
                var gradT = y / (float)(cellH - 1);
                var bg = Color32.Lerp(bgBot, bgTop, gradT);

                for (var x = 0; x < cellW; x++)
                {
                    var inside = insideY && x >= margin && x < cellW - margin;
                    if (!inside) continue;

                    var border = x == margin || x == cellW - margin - 1 || y == margin || y == cellH - margin - 1;
                    Color32 dst = border ? new Color32(208, 202, 194, 255) : bg;

                    if (drawProportionGuides && !border && (x % 6 < 3))
                    {
                        var worldY = centerY + ((y / (float)cellH) - 0.5f) * 2f * orthoHalfHeight;
                        if (Mathf.Abs(worldY - 0f) < 0.009f || Mathf.Abs(worldY - 0.96f) < 0.009f || Mathf.Abs(worldY - 1.95f) < 0.009f)
                            dst = new Color32(165, 145, 132, 255);
                    }

                    var sp = srcPixels[y * cellW + x];
                    var a = sp.a / 255f;
                    var outCol = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.r * a + dst.r * (1f - a)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.g * a + dst.g * (1f - a)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.b * a + dst.b * (1f - a)), 0, 255),
                        255);
                    sheetPixels[(y0 + y) * sheetW + (x0 + x)] = outCol;
                }
            }

            DrawLabel(sheetPixels, sheetW, sheet.height, x0 + 14, y0 + cellH - 24, label, new Color32(62, 52, 48, 255), scale: 2);
            sheet.SetPixels32(sheetPixels);
        }

        private static void BlitCheckerboardCard(Texture2D sheet, Texture2D src, int x0, int yTop, string label)
        {
            var y0 = sheet.height - yTop - src.height;
            var sheetW = sheet.width;
            var sheetPixels = sheet.GetPixels32();
            var srcPixels = src.GetPixels32();
            var w = src.width;
            var h = src.height;

            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var checker = ((x / 14) + (y / 14)) % 2 == 0
                        ? new Color32(228, 228, 232, 255)
                        : new Color32(194, 196, 202, 255);
                    var sp = srcPixels[y * w + x];
                    var a = sp.a / 255f;
                    sheetPixels[(y0 + y) * sheetW + (x0 + x)] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.r * a + checker.r * (1f - a)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.g * a + checker.g * (1f - a)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.b * a + checker.b * (1f - a)), 0, 255),
                        255);
                }
            }
            DrawLabel(sheetPixels, sheetW, sheet.height, x0 + 10, y0 + h - 20, label, new Color32(40, 38, 44, 255), scale: 2);
            sheet.SetPixels32(sheetPixels);
        }

        private static void BlitAlphaInspectionCard(Texture2D sheet, Texture2D src, int x0, int yTop, string label)
        {
            var y0 = sheet.height - yTop - src.height;
            var sheetW = sheet.width;
            var sheetPixels = sheet.GetPixels32();
            var srcPixels = src.GetPixels32();
            var w = src.width;
            var h = src.height;

            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var a = srcPixels[y * w + x].a;
                    sheetPixels[(y0 + y) * sheetW + (x0 + x)] = new Color32(a, a, a, 255);
                }
            }
            DrawLabel(sheetPixels, sheetW, sheet.height, x0 + 10, y0 + h - 20, label, new Color32(120, 230, 160, 255), scale: 2);
            sheet.SetPixels32(sheetPixels);
        }

        private static void BlitSolidDesktopCard(
            Texture2D sheet, Texture2D src, int x0, int yTop, Color32 bgTop, Color32 bgBot, bool darkText, string label)
        {
            var y0 = sheet.height - yTop - src.height;
            var sheetW = sheet.width;
            var sheetPixels = sheet.GetPixels32();
            var srcPixels = src.GetPixels32();
            var w = src.width;
            var h = src.height;

            for (var y = 0; y < h; y++)
            {
                var bg = Color32.Lerp(bgBot, bgTop, y / (float)(h - 1));
                for (var x = 0; x < w; x++)
                {
                    var sp = srcPixels[y * w + x];
                    var a = sp.a / 255f;
                    sheetPixels[(y0 + y) * sheetW + (x0 + x)] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.r * a + bg.r * (1f - a)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.g * a + bg.g * (1f - a)), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(sp.b * a + bg.b * (1f - a)), 0, 255),
                        255);
                }
            }
            var textCol = darkText ? new Color32(48, 44, 42, 255) : new Color32(236, 238, 244, 255);
            DrawLabel(sheetPixels, sheetW, sheet.height, x0 + 8, y0 + h - 18, label, textCol, scale: w >= 300 ? 2 : 1);
            sheet.SetPixels32(sheetPixels);
        }

        private static void SavePng(Texture2D sheet, string path)
        {
            sheet.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            var bytes = sheet.EncodeToPNG();
            File.WriteAllBytes(path, bytes);
            UnityEngine.Object.DestroyImmediate(sheet);
            Debug.Log($"[FUMI-44 Preview] Wrote {path} ({bytes.Length / 1024} KB)");
        }

        private static void AdvanceInSteps(GrayboxAvatar avatar, float totalSeconds)
        {
            const float step = 1f / 60f;
            var remaining = Mathf.Max(0f, totalSeconds);
            while (remaining > 0.0001f)
            {
                var dt = Mathf.Min(step, remaining);
                avatar.Step(dt, suppressRandomBlink: true);
                remaining -= dt;
            }
            if (totalSeconds <= 0f) avatar.Step(0f, suppressRandomBlink: true);
        }

        private static void AdvanceEgg(GrayboxEgg egg, float totalSeconds)
        {
            const float step = 1f / 60f;
            var remaining = Mathf.Max(0f, totalSeconds);
            while (remaining > 0.0001f)
            {
                var dt = Mathf.Min(step, remaining);
                egg.Step(dt);
                remaining -= dt;
            }
        }

        private static float[] SampleTimesForAction(string act)
        {
            switch (act)
            {
                case AvatarActions.ReadNotebook: return new[] { 0.45f, 1.25f, 2.55f, 6.00f };
                case AvatarActions.Sit:          return new[] { 0.25f, 0.80f, 2.20f, 4.50f };
                case AvatarActions.Doze:         return new[] { 0.35f, 1.10f, 2.40f, 4.20f };
                case AvatarActions.KickFeet:     return new[] { 0.30f, 0.70f, 1.15f, 1.60f };
                case AvatarActions.Sleep:        return new[] { 0.25f, 0.85f, 1.80f, 3.10f };
                case AvatarActions.Dangle:       return new[] { 0.12f, 0.35f, 0.65f, 0.95f };
                case AvatarActions.Fall:         return new[] { 0.08f, 0.22f, 0.38f, 0.54f };
                case AvatarActions.Land:         return new[] { 0.04f, 0.14f, 0.28f, 0.44f };
                case AvatarActions.Startled:     return new[] { 0.08f, 0.24f, 0.44f, 0.66f };
                case AvatarActions.Hop:          return new[] { 0.12f, 0.36f, 0.54f, 0.72f };
                case AvatarActions.Nod:          return new[] { 0.15f, 0.32f, 0.58f, 0.82f };
                case AvatarActions.JumpHappy:    return new[] { 0.16f, 0.32f, 0.60f, 0.88f };
                case AvatarActions.Spin:         return new[] { 0.22f, 0.52f, 0.84f, 1.12f };
                case AvatarActions.Celebrate:    return new[] { 0.22f, 0.52f, 0.88f, 1.35f };
                default:                         return new[] { 0.22f, 0.58f, 0.96f, 1.30f };
            }
        }

        private static string MatchingEmotionForAction(string act)
        {
            switch (act)
            {
                case AvatarActions.WaveSmall:
                case AvatarActions.Bow:
                case AvatarActions.QuietDown:   return AvatarEmotions.Calm;
                case AvatarActions.WaveBig:
                case AvatarActions.JumpHappy:
                case AvatarActions.Cheer:
                case AvatarActions.Hop:
                case AvatarActions.KickFeet:    return AvatarEmotions.Happy;
                case AvatarActions.Celebrate:
                case AvatarActions.Spin:        return AvatarEmotions.Proud;
                case AvatarActions.LookUpPause:
                case AvatarActions.LookUp:
                case AvatarActions.LookAround:
                case AvatarActions.PeekWindow:  return AvatarEmotions.Curious;
                case AvatarActions.Shy:         return AvatarEmotions.Shy;
                case AvatarActions.Think:
                case AvatarActions.ReadNotebook:return AvatarEmotions.Focused;
                case AvatarActions.Doze:
                case AvatarActions.Sleep:       return AvatarEmotions.Sleepy;
                case AvatarActions.Startled:
                case AvatarActions.Dangle:
                case AvatarActions.Fall:        return AvatarEmotions.Surprised;
                case AvatarActions.Comfort:     return AvatarEmotions.Worried;
                case AvatarActions.TiltHead:    return AvatarEmotions.Teasing;
                default:                        return AvatarEmotions.Neutral;
            }
        }

        private static string ShortPaletteName(string id)
        {
            switch (id)
            {
                case AppearanceIds.LakeCyan: return "LAKE_CYAN";
                case AppearanceIds.LotusPink: return "LOTUS_PINK";
                case AppearanceIds.MoonWhite: return "MOON_WHITE";
                case AppearanceIds.WillowGreen: return "WILLOW_GREEN";
                case GrayboxPalette.NeutralResearch: return "NEUTRAL_RES";
                default: return id.ToUpperInvariant();
            }
        }

        private readonly struct TempTex : IDisposable
        {
            public readonly Texture2D Tex;
            public TempTex(Texture2D tex) => Tex = tex;
            public void Dispose()
            {
                if (Tex != null) UnityEngine.Object.DestroyImmediate(Tex);
            }
        }

        // =====================================================================
        // Tiny 5x7 Pixel Bitmap Font for Self-Labeled Verification Sheets
        // =====================================================================
        private static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>
        {
            ['A'] = new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" },
            ['B'] = new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" },
            ['C'] = new[] { "01111", "10000", "10000", "10000", "10000", "10000", "01111" },
            ['D'] = new[] { "11110", "10001", "10001", "10001", "10001", "10001", "11110" },
            ['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },
            ['F'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" },
            ['G'] = new[] { "01111", "10000", "10000", "10111", "10001", "10001", "01111" },
            ['H'] = new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" },
            ['I'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" },
            ['J'] = new[] { "00111", "00010", "00010", "00010", "10010", "10010", "01100" },
            ['K'] = new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" },
            ['L'] = new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" },
            ['M'] = new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" },
            ['N'] = new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" },
            ['O'] = new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" },
            ['P'] = new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" },
            ['Q'] = new[] { "01110", "10001", "10001", "10001", "10101", "10010", "01101" },
            ['R'] = new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" },
            ['S'] = new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" },
            ['T'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" },
            ['U'] = new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" },
            ['V'] = new[] { "10001", "10001", "10001", "10001", "10001", "01010", "00100" },
            ['W'] = new[] { "10001", "10001", "10001", "10101", "10101", "11011", "10001" },
            ['X'] = new[] { "10001", "10001", "01010", "00100", "01010", "10001", "10001" },
            ['Y'] = new[] { "10001", "10001", "01010", "00100", "00100", "00100", "00100" },
            ['Z'] = new[] { "11111", "00001", "00010", "00100", "01000", "10000", "11111" },
            ['0'] = new[] { "01110", "10011", "10101", "10101", "11001", "10001", "01110" },
            ['1'] = new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
            ['2'] = new[] { "01110", "10001", "00001", "00110", "01000", "10000", "11111" },
            ['3'] = new[] { "11110", "00001", "00001", "01110", "00001", "00001", "11110" },
            ['4'] = new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" },
            ['5'] = new[] { "11111", "10000", "10000", "11110", "00001", "00001", "11110" },
            ['6'] = new[] { "01110", "10000", "10000", "11110", "10001", "10001", "01110" },
            ['7'] = new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" },
            ['8'] = new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" },
            ['9'] = new[] { "01110", "10001", "10001", "01111", "00001", "00001", "01110" },
            ['_'] = new[] { "00000", "00000", "00000", "00000", "00000", "00000", "11111" },
            ['-'] = new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" },
            ['.'] = new[] { "00000", "00000", "00000", "00000", "00000", "01100", "01100" },
            [':'] = new[] { "00000", "01100", "01100", "00000", "01100", "01100", "00000" },
            ['/'] = new[] { "00001", "00010", "00010", "00100", "01000", "01000", "10000" },
            ['('] = new[] { "00010", "00100", "01000", "01000", "01000", "00100", "00010" },
            [')'] = new[] { "01000", "00100", "00010", "00010", "00010", "00100", "01000" },
            ['='] = new[] { "00000", "00000", "11111", "00000", "11111", "00000", "00000" },
            ['@'] = new[] { "01110", "10001", "10111", "10101", "10110", "10000", "01111" }
        };

        private static void DrawLabel(Color32[] pixels, int texW, int texH, int x, int yTopBaseline, string text, Color32 color, int scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            var cursorX = x;
            foreach (var rawCh in text)
            {
                var ch = char.ToUpperInvariant(rawCh);
                if (ch == ' ')
                {
                    cursorX += 4 * scale;
                    continue;
                }
                if (!Glyphs.TryGetValue(ch, out var rows))
                {
                    cursorX += 5 * scale;
                    continue;
                }
                for (var ry = 0; ry < 7; ry++)
                {
                    var line = rows[ry];
                    for (var rx = 0; rx < 5; rx++)
                    {
                        if (line[rx] != '1') continue;
                        for (var sy = 0; sy < scale; sy++)
                        {
                            var py = yTopBaseline - ry * scale - sy;
                            if (py < 0 || py >= texH) continue;
                            for (var sx = 0; sx < scale; sx++)
                            {
                                var px = cursorX + rx * scale + sx;
                                if (px >= 0 && px < texW) pixels[py * texW + px] = color;
                            }
                        }
                    }
                }
                cursorX += 6 * scale;
            }
        }
    }
}
