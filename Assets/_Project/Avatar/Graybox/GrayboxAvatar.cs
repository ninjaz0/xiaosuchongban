using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Xiaosu.Core.Companion;

namespace Xiaosu.Avatar.Graybox
{
    /// <summary>
    /// 1:1 chibi "Strawberry Gardener" (草莓园丁) Xiaosu avatar built from procedural 3D meshes,
    /// a ref-counted painted iris/fallback texture set and a URP Toon + Outline + Face shader.
    /// Model space: feet at the origin, ~1.95 units tall, facing -Z (the camera).
    /// Falls back cleanly to the caller-supplied litMaterial when the custom shader is unavailable.
    /// </summary>
    public sealed class GrayboxAvatar : MonoBehaviour, IAvatarAdapter
    {
        public const float ModelHeight = 1.95f;
        public const float ModelHalfWidth = 0.62f;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int IrisTexId = Shader.PropertyToID("_IrisTex");
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
        private static readonly int FaceEnabledId = Shader.PropertyToID("_FaceEnabled");
        private static readonly int EyeParamsId = Shader.PropertyToID("_EyeParams");
        private static readonly int LookParamsId = Shader.PropertyToID("_LookParams");
        private static readonly int BrowParamsId = Shader.PropertyToID("_BrowParams");
        private static readonly int MouthParamsId = Shader.PropertyToID("_MouthParams");
        private static readonly int BlushParamsId = Shader.PropertyToID("_BlushParams");
        private static readonly int IrisDarkColorId = Shader.PropertyToID("_IrisDarkColor");
        private static readonly int IrisLightColorId = Shader.PropertyToID("_IrisLightColor");
        private static readonly int BrowColorId = Shader.PropertyToID("_BrowColor");
        private static readonly int BlushColorId = Shader.PropertyToID("_BlushColor");
        private static readonly int LineColorId = Shader.PropertyToID("_LineColor");

        private struct Pose
        {
            public Vector3 BodyOffset;
            public Vector3 BodyEuler;
            public Vector3 BodyScale;
            public Vector3 TorsoEuler;
            public Vector3 HeadEuler;
            public Vector3 ArmLEuler;
            public Vector3 ArmREuler;
            public Vector3 LegLEuler;
            public Vector3 LegREuler;
            public float Sit;
            public float Notebook;
            public float EyeClose;
            public float ExtraBlush;
        }

        private struct Face
        {
            public float EyeOpen;
            public float HappyArc;
            public float WinkRight;
            public float IrisScale;
            public float Sparkle;
            public float BrowRaiseL;
            public float BrowRaiseR;
            public float BrowAngleL;
            public float BrowAngleR;
            public float Smile;
            public float MouthOpen;
            public float MouthWidth;
            public float MouthStyle; // 0 = curve/open, 1 = cat omega (w), 2 = shy wavy
            public float Blush;
            public float BlushLines;
            public float LookY;

            public static Face Lerp(in Face a, in Face b, float t) => new Face
            {
                EyeOpen = Mathf.Lerp(a.EyeOpen, b.EyeOpen, t),
                HappyArc = Mathf.Lerp(a.HappyArc, b.HappyArc, t),
                WinkRight = Mathf.Lerp(a.WinkRight, b.WinkRight, t),
                IrisScale = Mathf.Lerp(a.IrisScale, b.IrisScale, t),
                Sparkle = Mathf.Lerp(a.Sparkle, b.Sparkle, t),
                BrowRaiseL = Mathf.Lerp(a.BrowRaiseL, b.BrowRaiseL, t),
                BrowRaiseR = Mathf.Lerp(a.BrowRaiseR, b.BrowRaiseR, t),
                BrowAngleL = Mathf.Lerp(a.BrowAngleL, b.BrowAngleL, t),
                BrowAngleR = Mathf.Lerp(a.BrowAngleR, b.BrowAngleR, t),
                Smile = Mathf.Lerp(a.Smile, b.Smile, t),
                MouthOpen = Mathf.Lerp(a.MouthOpen, b.MouthOpen, t),
                MouthWidth = Mathf.Lerp(a.MouthWidth, b.MouthWidth, t),
                MouthStyle = t < 0.5f ? a.MouthStyle : b.MouthStyle,
                Blush = Mathf.Lerp(a.Blush, b.Blush, t),
                BlushLines = Mathf.Lerp(a.BlushLines, b.BlushLines, t),
                LookY = Mathf.Lerp(a.LookY, b.LookY, t)
            };
        }

        private static readonly Dictionary<string, float> Durations = new Dictionary<string, float>
        {
            { AvatarActions.LookUpPause, 1.7f }, { AvatarActions.WaveSmall, 1.4f }, { AvatarActions.WaveBig, 1.6f },
            { AvatarActions.Nod, 1.0f }, { AvatarActions.TiltHead, 1.5f }, { AvatarActions.JumpHappy, 1.2f },
            { AvatarActions.Startled, 0.8f }, { AvatarActions.Shy, 1.9f }, { AvatarActions.Bow, 1.4f },
            { AvatarActions.Cheer, 1.4f }, { AvatarActions.Comfort, 2.6f }, { AvatarActions.QuietDown, 1.7f },
            { AvatarActions.Think, 2.3f }, { AvatarActions.Celebrate, 1.8f }, { AvatarActions.Sit, 9f },
            { AvatarActions.ReadNotebook, 10f }, { AvatarActions.LookUp, 1.7f }, { AvatarActions.LookAround, 2.6f },
            { AvatarActions.Sway, 3.2f }, { AvatarActions.Stretch, 2.3f }, { AvatarActions.Doze, 9f },
            { AvatarActions.Hop, 0.8f }, { AvatarActions.KickFeet, 7f }, { AvatarActions.Tidy, 3f },
            { AvatarActions.Spin, 1.3f }, { AvatarActions.PeekWindow, 2.6f }, { AvatarActions.Land, 0.5f }
        };

        private static readonly HashSet<string> Looping = new HashSet<string>
        {
            AvatarActions.Dangle, AvatarActions.Fall, AvatarActions.Sleep
        };

        private readonly Color32[] paletteBuffer = new Color32[ChibiSharedResources.PaletteWidth * ChibiSharedResources.PaletteHeight];
        private Material baseMaterial;
        private Material bodyMaterial;
        private Material headMaterial;
        private MaterialPropertyBlock headProps;
        private Texture2D paletteTexture;
        private ChibiResourcesHandle sharedResources;
        private bool hasSharedResources;
        private bool usingFallbackMaterial;
        private bool forceFallbackShader;
        private GrayboxPalette palette;

        private Transform bodyPivot, torsoPivot, headPivot, armL, armR, legL, legR, notebook;
        private Transform sideCurlL, sideCurlR, bowPivot;
        private MeshRenderer headRenderer, notebookRenderer;

        private string action = AvatarActions.Idle;
        private float animClock;
        private float actionTime;
        private float actionDuration;
        private string expression = AvatarEmotions.Neutral;
        private Face face;
        private float tempo = 1f;
        private float amplitude = 1f;
        private float blinkTimer = 2.6f;
        private float blinkPhase;
        private float externalMouth;
        private Vector2 look;
        private Vector2 lookTarget;
        private Vector2 dragVelocity;
        private float sitSmoothed;
        private float notebookSmoothed;
        private Vector3 prevHeadWorldPos;
        private float hairBounceVel;
        private float hairBounceAngle;
        private bool resourcesReleased;
        private bool disposed;

        public string AssetId { get; private set; } = AppearanceIds.LakeCyan;
        public string CurrentAction => action;
        public string CurrentExpression => expression;
        public bool UsingFallbackMaterial => usingFallbackMaterial;

        public static GrayboxAvatar Create(Transform parent, Material litMaterial, string appearanceId) =>
            CreateInternal(parent, litMaterial, appearanceId, forceFallback: false);

        internal static GrayboxAvatar CreateInternal(Transform parent, Material litMaterial, string appearanceId, bool forceFallback)
        {
            var root = new GameObject("Xiaosu (graybox)");
            root.transform.SetParent(parent, false);
            var avatar = root.AddComponent<GrayboxAvatar>();
            avatar.baseMaterial = litMaterial;
            avatar.forceFallbackShader = forceFallback;
            avatar.AssetId = string.IsNullOrEmpty(appearanceId) ? AppearanceIds.LakeCyan : appearanceId;
            avatar.palette = GrayboxPalette.For(avatar.AssetId);
            avatar.face = FaceFor(AvatarEmotions.Neutral);
            avatar.Build();
            avatar.Step(0f, suppressRandomBlink: true);
            return avatar;
        }

        // ------------------------------------------------------------ IAvatarAdapter

        public Task LoadAsync(string assetId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AssetId = string.IsNullOrEmpty(assetId) ? AppearanceIds.LakeCyan : assetId;
            palette = GrayboxPalette.For(AssetId);
            RefreshPaletteMaterials();
            ApplyFaceProperties(1f, poseEyeClose: 0f, extraBlush: 0f);
            return Task.CompletedTask;
        }

        public void SetExpression(string expressionId)
        {
            expression = Array.IndexOf(AvatarEmotions.All, expressionId) >= 0 ? expressionId : AvatarEmotions.Neutral;
        }

        public void PlayAction(string actionId)
        {
            if (string.IsNullOrEmpty(actionId) || Array.IndexOf(AvatarActions.All, actionId) < 0)
                actionId = AvatarActions.Idle;
            action = actionId;
            actionTime = 0f;
            actionDuration = Durations.TryGetValue(actionId, out var seconds) ? seconds / Mathf.Max(0.5f, tempo) : 0f;
            if (actionId == AvatarActions.ReadNotebook || actionId == AvatarActions.Sit || actionId == AvatarActions.Doze ||
                actionId == AvatarActions.KickFeet)
                actionDuration = Durations[actionId]; // long idle loops are not sped up
        }

        public void SetMouthOpen(float normalizedAmount) => externalMouth = Mathf.Clamp01(normalizedAmount);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ReleaseOwnedResources();
            if (this != null && gameObject != null) DestroySafe(gameObject);
        }

        // ------------------------------------------------------------ host controls

        /// <summary>Quiet presets move slower and smaller, lively presets faster and bigger.</summary>
        public void SetTemperament(float newTempo, float newAmplitude)
        {
            tempo = Mathf.Clamp(newTempo, 0.6f, 1.5f);
            amplitude = Mathf.Clamp(newAmplitude, 0.6f, 1.5f);
        }

        /// <summary>Eyes follow a point (world space) a little; pass null to look ahead.</summary>
        public void SetLookTarget(Vector3? worldPoint)
        {
            if (worldPoint == null)
            {
                lookTarget = Vector2.zero;
                return;
            }
            var local = transform.InverseTransformPoint(worldPoint.Value) - new Vector3(0f, 1.35f, 0f);
            lookTarget = new Vector2(Mathf.Clamp(local.x / 3f, -1f, 1f), Mathf.Clamp(local.y / 3f, -1f, 1f));
        }

        public void SetDragVelocity(Vector2 pixelsPerSecond) => dragVelocity = pixelsPerSecond;

        public bool IsBusy => action != AvatarActions.Idle && !Looping.Contains(action);

        /// <summary>True when the world point is on the character (curly bob/bow, pinafore or shoes).</summary>
        public bool HitTest(Vector3 worldPoint)
        {
            var local = transform.InverseTransformPoint(worldPoint);
            if (bodyPivot != null)
            {
                local -= bodyPivot.localPosition;
                local = Quaternion.Inverse(bodyPivot.localRotation) * local;
            }

            // Head + fluffy curly short bob + side gingham ribbon bow
            if (Ellipse(local, 0f, 1.42f, 0.60f, 0.54f)) return true;
            if (Ellipse(local, 0.30f, 1.74f, 0.22f, 0.18f)) return true;

            // Puff-sleeve blouse + flared A-line pinafore skirt
            if (local.y >= 0.23f && local.y <= 0.96f)
            {
                var skirtT = Mathf.InverseLerp(0.23f, 0.60f, local.y);
                var halfW = local.y < 0.60f ? Mathf.Lerp(0.46f, 0.28f, skirtT) : 0.40f;
                if (Mathf.Abs(local.x) <= halfW) return true;
            }

            // Standing or sitting chibi legs & Mary-Jane shoes
            var legHalfW = sitSmoothed > 0.4f ? 0.34f : 0.28f;
            return local.y >= -0.04f && local.y <= 0.42f && Mathf.Abs(local.x) <= legHalfW;
        }

        // ------------------------------------------------------------ build & materials

        private void Build()
        {
            sharedResources = ChibiSharedResources.Acquire();
            hasSharedResources = true;
            headProps = new MaterialPropertyBlock();

            paletteTexture = new Texture2D(
                ChibiSharedResources.PaletteWidth,
                ChibiSharedResources.PaletteHeight,
                TextureFormat.RGBA32,
                mipChain: false,
                linear: false)
            {
                name = "Xiaosu_PaletteRamp",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };

            CreateMaterials();
            RefreshPaletteMaterials();

            var m = sharedResources.Meshes;
            bodyPivot = Pivot("Body", transform, Vector3.zero);

            legL = Pivot("LegL", bodyPivot, new Vector3(-0.115f, 0.38f, 0f));
            legR = Pivot("LegR", bodyPivot, new Vector3(0.115f, 0.38f, 0f));
            AddMeshPart("LegMeshL", legL, m.LegL, bodyMaterial);
            AddMeshPart("LegMeshR", legR, m.LegR, bodyMaterial);

            torsoPivot = Pivot("Torso", bodyPivot, new Vector3(0f, 0.38f, 0f));
            AddMeshPart("TorsoDressMesh", torsoPivot, m.TorsoDress, bodyMaterial);

            armL = Pivot("ArmL", torsoPivot, new Vector3(-0.235f, 0.45f, 0f));
            armR = Pivot("ArmR", torsoPivot, new Vector3(0.235f, 0.45f, 0f));
            AddMeshPart("ArmMeshL", armL, m.ArmL, bodyMaterial);
            AddMeshPart("ArmMeshR", armR, m.ArmR, bodyMaterial);

            notebook = Pivot("Notebook", torsoPivot, new Vector3(0f, 0.22f, -0.34f));
            notebook.localEulerAngles = new Vector3(32f, 0f, 0f);
            notebook.localScale = Vector3.zero;
            notebookRenderer = AddMeshPart("NotebookMesh", notebook, m.Notebook, bodyMaterial);
            notebookRenderer.enabled = false;

            headPivot = Pivot("Head", torsoPivot, new Vector3(0f, 0.57f, 0f));
            headRenderer = AddMeshPart("HeadMesh", headPivot, m.Head, headMaterial);
            AddMeshPart("HairCrownMesh", headPivot, m.HairCrown, bodyMaterial);

            sideCurlL = Pivot("SideCurlL", headPivot, new Vector3(-0.45f, 0.52f, -0.14f));
            sideCurlR = Pivot("SideCurlR", headPivot, new Vector3(0.45f, 0.52f, -0.14f));
            AddMeshPart("SideCurlMeshL", sideCurlL, m.SideCurlL, bodyMaterial);
            AddMeshPart("SideCurlMeshR", sideCurlR, m.SideCurlR, bodyMaterial);

            bowPivot = Pivot("GinghamBow", headPivot, new Vector3(0.33f, 0.79f, -0.40f));
            bowPivot.localEulerAngles = new Vector3(-10f, -30f, -24f);
            bowPivot.localScale = Vector3.one * 1.18f;
            AddMeshPart("GinghamBowMesh", bowPivot, m.HairBow, bodyMaterial);

            prevHeadWorldPos = headPivot.position;
        }

        private void CreateMaterials()
        {
            Shader toonShader = null;
            Material templateMat = null;
            if (!forceFallbackShader)
            {
                templateMat = Resources.Load<Material>("XiaosuAvatarToonTemplate");
                toonShader = templateMat != null ? templateMat.shader : Resources.Load<Shader>("XiaosuAvatarToon");
                if (toonShader == null) toonShader = Shader.Find("Xiaosu/AvatarToon");
            }

            if (toonShader != null && toonShader.isSupported)
            {
                usingFallbackMaterial = false;
                bodyMaterial = templateMat != null ? new Material(templateMat) : new Material(toonShader);
                bodyMaterial.name = "Xiaosu_BodyToon";
                bodyMaterial.SetFloat(FaceEnabledId, 0f);

                headMaterial = templateMat != null ? new Material(templateMat) : new Material(toonShader);
                headMaterial.name = "Xiaosu_HeadToon";
                headMaterial.SetFloat(FaceEnabledId, 1f);
                headMaterial.SetTexture(IrisTexId, sharedResources.IrisTexture);
            }
            else
            {
                usingFallbackMaterial = true;
                var fallbackBase = baseMaterial != null
                    ? baseMaterial
                    : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default"));

                bodyMaterial = new Material(fallbackBase) { name = "Xiaosu_BodyFallbackLit" };
                headMaterial = new Material(fallbackBase) { name = "Xiaosu_HeadFallbackLit" };
                if (baseMaterial == null) DestroySafe(fallbackBase);
            }
        }

        private void RefreshPaletteMaterials()
        {
            if (paletteTexture == null || bodyMaterial == null || headMaterial == null) return;
            ChibiSharedResources.WritePaletteTexture(paletteTexture, paletteBuffer, palette);

            bodyMaterial.color = Color.white;
            if (bodyMaterial.HasProperty(BaseColorId)) bodyMaterial.SetColor(BaseColorId, Color.white);
            if (bodyMaterial.HasProperty(BaseMapId)) bodyMaterial.SetTexture(BaseMapId, paletteTexture);
            if (bodyMaterial.HasProperty("_MainTex")) bodyMaterial.SetTexture("_MainTex", paletteTexture);
            if (bodyMaterial.HasProperty(SmoothnessId)) bodyMaterial.SetFloat(SmoothnessId, 0.18f);

            if (!usingFallbackMaterial)
            {
                bodyMaterial.SetColor(OutlineColorId, palette.Outline);
                bodyMaterial.SetFloat(OutlineWidthId, 0.0130f);

                headMaterial.color = Color.white;
                headMaterial.SetColor(BaseColorId, Color.white);
                headMaterial.SetTexture(BaseMapId, paletteTexture);
                headMaterial.SetTexture(IrisTexId, sharedResources.IrisTexture);
                headMaterial.SetColor(OutlineColorId, palette.Outline);
                headMaterial.SetFloat(OutlineWidthId, 0.0120f);
                headMaterial.SetColor(IrisDarkColorId, palette.IrisDark);
                headMaterial.SetColor(IrisLightColorId, palette.IrisLight);
                headMaterial.SetColor(BrowColorId, Color.Lerp(palette.HairShade, palette.Outline, 0.35f));
                headMaterial.SetColor(BlushColorId, palette.Blush);
                headMaterial.SetColor(LineColorId, Color.Lerp(palette.Outline, Color.black, 0.25f));
            }
            else
            {
                headMaterial.color = Color.white;
                if (headMaterial.HasProperty(BaseColorId)) headMaterial.SetColor(BaseColorId, Color.white);
                if (headMaterial.HasProperty(BaseMapId)) headMaterial.SetTexture(BaseMapId, sharedResources.FallbackFaceAtlas);
                if (headMaterial.HasProperty("_MainTex")) headMaterial.SetTexture("_MainTex", sharedResources.FallbackFaceAtlas);
                if (headMaterial.HasProperty(SmoothnessId)) headMaterial.SetFloat(SmoothnessId, 0.15f);
            }
        }

        private static Transform Pivot(string name, Transform parent, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        private static MeshRenderer AddMeshPart(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        // ------------------------------------------------------------ animation

        private void LateUpdate()
        {
            Step(Mathf.Min(Time.deltaTime, 0.1f), suppressRandomBlink: false);
        }

        /// <summary>
        /// Advances pose, secondary hair bounce and facial expression by <paramref name="dt"/> seconds.
        /// Used identically by runtime LateUpdate and Editor offscreen atlas generation.
        /// </summary>
        public bool ReducedMotion { get; set; }

        public void Step(float dt, bool suppressRandomBlink = false)
        {
            if (bodyPivot == null) return;
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            animClock += dt;
            actionTime += dt;

            if (!Looping.Contains(action) && action != AvatarActions.Idle && actionTime >= actionDuration)
            {
                action = AvatarActions.Idle;
                actionTime = 0f;
            }

            var pose = BasePose(ReducedMotion ? 0 : animClock * tempo);
            if (!ReducedMotion) ApplyAction(ref pose);
            else if (action == AvatarActions.Sit || action == AvatarActions.Sleep) pose.Sit = 1;

            if (dt > 0f)
            {
                sitSmoothed = Mathf.MoveTowards(sitSmoothed, pose.Sit, dt * 3.2f);
                notebookSmoothed = Mathf.MoveTowards(notebookSmoothed, pose.Notebook, dt * 4.5f);
            }
            else
            {
                sitSmoothed = pose.Sit;
                notebookSmoothed = pose.Notebook;
            }

            ApplyPose(pose, dt);
            UpdateFace(dt, pose, suppressRandomBlink);
        }

        private Pose BasePose(float t)
        {
            var breath = Mathf.Sin(t * 2.1f);
            return new Pose
            {
                BodyScale = new Vector3(1f - breath * 0.008f, 1f + breath * 0.014f, 1f - breath * 0.008f),
                HeadEuler = new Vector3(
                    Mathf.Sin(t * 0.72f) * 1.4f,
                    Mathf.Sin(t * 0.43f) * 4.2f * amplitude,
                    Mathf.Sin(t * 0.88f) * 2.4f * amplitude),
                ArmLEuler = new Vector3(4f, 0f, -15f - breath * 1.8f),
                ArmREuler = new Vector3(4f, 0f, 15f + breath * 1.8f),
                TorsoEuler = new Vector3(0f, 0f, Mathf.Sin(t * 0.88f + 1f) * 1.2f * amplitude)
            };
        }

        private void ApplyAction(ref Pose p)
        {
            var u = actionTime;
            var d = Mathf.Max(0.01f, actionDuration);
            var n = Mathf.Clamp01(u / d);
            var amp = amplitude;
            var speed = tempo;

            switch (action)
            {
                case AvatarActions.LookUpPause:
                {
                    var up = Envelope(n, 0.08f, 0.82f);
                    p.HeadEuler.x += 16f * up;
                    p.HeadEuler.z += 7f * Envelope(n, 0.45f, 0.9f);
                    p.BodyOffset.y += 0.025f * Bump(n, 0f, 0.16f);
                    break;
                }
                case AvatarActions.WaveSmall:
                {
                    var e = Envelope(n, 0.15f, 0.82f);
                    p.ArmREuler = Vector3.Lerp(
                        p.ArmREuler,
                        new Vector3(-22f, 0f, 102f + 16f * Mathf.Sin(u * 12f * speed)),
                        e);
                    p.HeadEuler.z += 6f * e;
                    break;
                }
                case AvatarActions.WaveBig:
                {
                    var e = Envelope(n, 0.12f, 0.85f);
                    p.ArmREuler = Vector3.Lerp(
                        p.ArmREuler,
                        new Vector3(-26f, 0f, 122f + 24f * Mathf.Sin(u * 14f * speed)),
                        e);
                    p.ArmLEuler.z = Mathf.Lerp(p.ArmLEuler.z, -42f, e);
                    p.BodyOffset.y += 0.065f * amp * Mathf.Abs(Mathf.Sin(u * 7f * speed)) * e;
                    p.HeadEuler.z += 8f * e;
                    break;
                }
                case AvatarActions.Nod:
                    p.HeadEuler.x -= 14f * Mathf.Abs(Mathf.Sin(n * Mathf.PI * 2f));
                    break;
                case AvatarActions.TiltHead:
                {
                    var e = Envelope(n, 0.2f, 0.8f);
                    p.HeadEuler.z += 16f * e;
                    p.HeadEuler.x += 4f * e;
                    break;
                }
                case AvatarActions.JumpHappy:
                {
                    var hop = Mathf.Abs(Mathf.Sin(n * Mathf.PI * 2f));
                    p.BodyOffset.y += 0.24f * amp * hop;
                    p.BodyScale.y *= 1f + 0.06f * hop - 0.07f * (1f - hop) * Envelope(n, 0.05f, 0.95f);
                    var arms = Envelope(n, 0.1f, 0.9f);
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(-22f, 0f, -124f), arms);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(-22f, 0f, 124f), arms);
                    p.LegLEuler.z -= 8f * hop;
                    p.LegREuler.z += 8f * hop;
                    break;
                }
                case AvatarActions.Startled:
                {
                    var e = Bump(n, 0f, 0.72f);
                    p.BodyOffset.y += 0.12f * e;
                    p.BodyScale.y *= 1f + 0.07f * e;
                    p.ArmLEuler.z -= 52f * e;
                    p.ArmREuler.z += 52f * e;
                    p.HeadEuler.x += 10f * e;
                    break;
                }
                case AvatarActions.Shy:
                {
                    // +X swings downward arms forward (-Z) to cup her rosy cheeks!
                    var e = Envelope(n, 0.18f, 0.78f);
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(122f, -18f, 0f), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(122f, 18f, 0f), e);
                    p.HeadEuler.x -= 10f * e;
                    p.HeadEuler.z += 6f * e;
                    p.BodyEuler.y += 6f * Mathf.Sin(n * Mathf.PI * 2f) * e;
                    p.ExtraBlush = e;
                    break;
                }
                case AvatarActions.Bow:
                {
                    var e = Envelope(n, 0.25f, 0.72f);
                    p.TorsoEuler.x -= 22f * e;
                    p.HeadEuler.x -= 10f * e;
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(28f, -14f, -6f), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(28f, 14f, 6f), e);
                    break;
                }
                case AvatarActions.Cheer:
                {
                    var e = Envelope(n, 0.12f, 0.85f);
                    var wave = 12f * Mathf.Sin(u * 16f);
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(-24f, 0f, -126f + wave), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(-24f, 0f, 126f - wave), e);
                    p.BodyOffset.y += 0.06f * amp * Mathf.Abs(Mathf.Sin(u * 8f * speed)) * e;
                    break;
                }
                case AvatarActions.Comfort:
                {
                    // Hands clasped warmly over chest in front (-Z)
                    var e = Envelope(n, 0.2f, 0.82f);
                    p.BodyEuler.z += 5.5f * Mathf.Sin(n * Mathf.PI * 4f) * e;
                    p.HeadEuler.z += 10f * e;
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(68f, -24f, 0f), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(68f, 24f, 0f), e);
                    break;
                }
                case AvatarActions.QuietDown:
                {
                    // Right hand brings finger softly in front of lips
                    var e = Envelope(n, 0.2f, 0.78f);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(116f, 26f, 0f), e);
                    p.HeadEuler.x -= 6f * e;
                    p.EyeClose = 0.65f * e;
                    break;
                }
                case AvatarActions.Think:
                {
                    // Right hand rests thoughtfully under tilted chin; left arm crosses waist
                    var e = Envelope(n, 0.2f, 0.82f);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(106f, 24f, 0f), e);
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(46f, -22f, -4f), e);
                    p.HeadEuler.z += 10f * e;
                    p.HeadEuler.x += 6f * e;
                    break;
                }
                case AvatarActions.Celebrate:
                {
                    var spin = Ease(Mathf.Clamp01(n / 0.62f));
                    p.BodyEuler.y += 360f * spin;
                    p.BodyOffset.y += 0.20f * amp * Mathf.Sin(Mathf.Clamp01(n / 0.62f) * Mathf.PI);
                    var e = Envelope(n, 0.1f, 0.9f);
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(-22f, 0f, -126f), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(-22f, 0f, 126f), e);
                    break;
                }
                case AvatarActions.Sit:
                    p.Sit = n < 0.95f ? 1f : 0f;
                    p.BodyEuler.z += Mathf.Sin(u * 1.3f) * 2f * amp;
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(22f, 0f, -18f), p.Sit);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(22f, 0f, 18f), p.Sit);
                    break;
                case AvatarActions.ReadNotebook:
                {
                    var active = n < 0.96f ? 1f : 0f;
                    p.Sit = active;
                    p.Notebook = active;
                    var lookUp = Envelope(Mathf.InverseLerp(0.55f, 0.68f, n), 0.25f, 0.75f) * (n > 0.55f && n < 0.68f ? 1f : 0f);
                    p.HeadEuler.x += Mathf.Lerp(-14f, 9f, lookUp) * active;
                    var flip = Mathf.Repeat(u, 2.4f) < 0.36f ? Mathf.Sin(Mathf.Repeat(u, 2.4f) / 0.36f * Mathf.PI) : 0f;
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(56f, -20f, 0f), active);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(56f + 12f * flip, 20f - 14f * flip, 0f), active);
                    break;
                }
                case AvatarActions.LookUp:
                    p.HeadEuler.x += 15f * Envelope(n, 0.2f, 0.75f);
                    break;
                case AvatarActions.LookAround:
                    p.HeadEuler.y += 26f * Mathf.Sin(n * Mathf.PI * 2f) * amp;
                    break;
                case AvatarActions.Sway:
                {
                    var e = Envelope(n, 0.15f, 0.85f);
                    p.BodyEuler.z += Mathf.Sin(u * 2.6f * speed) * 5f * amp * e;
                    p.HeadEuler.z -= Mathf.Sin(u * 2.6f * speed) * 4f * amp * e;
                    break;
                }
                case AvatarActions.Stretch:
                {
                    var e = Envelope(n, 0.3f, 0.7f);
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(-8f, 0f, -166f), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(-8f, 0f, 166f), e);
                    p.BodyScale.y *= 1f + 0.055f * e;
                    p.HeadEuler.x += 8f * e;
                    p.EyeClose = e;
                    break;
                }
                case AvatarActions.Doze:
                {
                    var active = n < 0.95f ? 1f : 0f;
                    p.Sit = active;
                    p.HeadEuler.x -= (13f + Mathf.Sin(u * 1.4f) * 4f) * active;
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(26f, -10f, -12f), active);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(26f, 10f, 12f), active);
                    p.EyeClose = active;
                    break;
                }
                case AvatarActions.Hop:
                    p.BodyOffset.y += 0.14f * amp * Mathf.Sin(n * Mathf.PI);
                    p.ArmLEuler.z -= 26f * Mathf.Sin(n * Mathf.PI);
                    p.ArmREuler.z += 26f * Mathf.Sin(n * Mathf.PI);
                    break;
                case AvatarActions.KickFeet:
                {
                    var active = n < 0.95f ? 1f : 0f;
                    p.Sit = active;
                    p.LegLEuler.x += 26f * Mathf.Sin(u * 5.5f * speed) * active;
                    p.LegREuler.x -= 26f * Mathf.Sin(u * 5.5f * speed) * active;
                    p.HeadEuler.z += 5f * Mathf.Sin(u * 2.75f * speed) * active;
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(16f, 0f, -22f), active);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(16f, 0f, 22f), active);
                    break;
                }
                case AvatarActions.Tidy:
                {
                    // Smoothing down the front of her pinafore skirt
                    var e = Envelope(n, 0.15f, 0.85f);
                    var brush = 14f * Mathf.Sin(u * 6.5f);
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(44f + brush, -16f, -8f), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(44f - brush, 16f, 8f), e);
                    p.HeadEuler.x -= 9f * e;
                    break;
                }
                case AvatarActions.Spin:
                    p.BodyEuler.y += 360f * Ease(n);
                    p.ArmLEuler.z -= 28f * Bump(n, 0.1f, 0.9f);
                    p.ArmREuler.z += 28f * Bump(n, 0.1f, 0.9f);
                    break;
                case AvatarActions.PeekWindow:
                {
                    var e = Envelope(n, 0.25f, 0.75f);
                    p.TorsoEuler.x -= 15f * e;
                    p.HeadEuler.x -= 16f * e;
                    p.BodyEuler.z += 8f * e;
                    p.ArmLEuler = Vector3.Lerp(p.ArmLEuler, new Vector3(24f, 0f, -24f), e);
                    p.ArmREuler = Vector3.Lerp(p.ArmREuler, new Vector3(24f, 0f, 24f), e);
                    break;
                }
                case AvatarActions.Dangle:
                {
                    var wave = Mathf.Sin(animClock * 9f) * 8f;
                    p.ArmLEuler = new Vector3(-20f, 0f, -122f + wave);
                    p.ArmREuler = new Vector3(-20f, 0f, 122f - wave);
                    var swing = Mathf.Clamp(-dragVelocity.x * 0.012f, -28f, 28f);
                    p.LegLEuler.x += Mathf.Sin(animClock * 7f) * 14f;
                    p.LegREuler.x -= Mathf.Sin(animClock * 7f) * 14f;
                    p.BodyEuler.z += swing;
                    p.BodyOffset.y += 0.04f;
                    break;
                }
                case AvatarActions.Fall:
                {
                    var flutter = Mathf.Sin(animClock * 18f) * 18f;
                    p.ArmLEuler = new Vector3(-20f, 0f, -112f + flutter);
                    p.ArmREuler = new Vector3(-20f, 0f, 112f - flutter);
                    p.LegLEuler.x += 22f;
                    p.LegREuler.x -= 10f;
                    break;
                }
                case AvatarActions.Land:
                {
                    var squash = 1f - Ease(n);
                    p.BodyScale = new Vector3(
                        p.BodyScale.x * (1f + 0.11f * squash),
                        p.BodyScale.y * (1f - 0.14f * squash),
                        p.BodyScale.z * (1f + 0.11f * squash));
                    p.ArmLEuler.z -= 32f * squash;
                    p.ArmREuler.z += 32f * squash;
                    break;
                }
                case AvatarActions.Sleep:
                    p.Sit = 1f;
                    p.HeadEuler.x -= 16f + Mathf.Sin(animClock * 1.1f) * 3f;
                    p.HeadEuler.z += 5f;
                    p.ArmLEuler = new Vector3(28f, -12f, -10f);
                    p.ArmREuler = new Vector3(28f, 12f, 10f);
                    p.EyeClose = 1f;
                    p.BodyScale.y *= 1f + Mathf.Sin(animClock * 1.1f) * 0.01f;
                    break;
            }
        }

        private void ApplyPose(in Pose p, float dt)
        {
            var sit = sitSmoothed;
            bodyPivot.localPosition = p.BodyOffset + new Vector3(0f, -0.20f * sit, 0f);
            bodyPivot.localEulerAngles = p.BodyEuler;
            bodyPivot.localScale = p.BodyScale == Vector3.zero ? Vector3.one : p.BodyScale;
            torsoPivot.localEulerAngles = p.TorsoEuler;
            headPivot.localEulerAngles = p.HeadEuler;
            armL.localEulerAngles = p.ArmLEuler;
            armR.localEulerAngles = p.ArmREuler;
            legL.localEulerAngles = p.LegLEuler + new Vector3(68f * sit, 0f, 7f * sit);
            legR.localEulerAngles = p.LegLEuler + new Vector3(68f * sit, 0f, -7f * sit);

            var nbScale = Ease(notebookSmoothed);
            notebookRenderer.enabled = nbScale > 0.005f;
            notebook.localScale = Vector3.one * nbScale;

            // Secondary spring follow-through for bouncy side curls and gingham bow!
            if (dt > 0.0001f)
            {
                var headPos = headPivot.position;
                var vy = Mathf.Clamp((headPos.y - prevHeadWorldPos.y) / Mathf.Max(0.004f, dt), -8f, 8f);
                prevHeadWorldPos = headPos;
                var targetAngle = Mathf.Clamp(-vy * 3.2f, -14f, 14f);
                hairBounceVel += (targetAngle - hairBounceAngle) * 120f * dt;
                hairBounceVel *= Mathf.Exp(-9f * dt);
                hairBounceAngle = Mathf.Clamp(hairBounceAngle + hairBounceVel * dt, -16f, 16f);
            }
            else
            {
                prevHeadWorldPos = headPivot.position;
                hairBounceAngle = 0f;
                hairBounceVel = 0f;
            }

            var swayRoll = Mathf.Sin(animClock * 2.2f * tempo) * 1.8f * amplitude;
            sideCurlL.localEulerAngles = new Vector3(0f, 0f, -hairBounceAngle - swayRoll);
            sideCurlR.localEulerAngles = new Vector3(0f, 0f, hairBounceAngle - swayRoll);
            bowPivot.localEulerAngles = new Vector3(-10f, -30f, -24f + hairBounceAngle * 0.65f);
        }

        private void UpdateFace(float dt, in Pose pose, bool suppressRandomBlink)
        {
            var target = FaceFor(expression);
            face = dt > 0f ? Face.Lerp(face, target, 1f - Mathf.Exp(-dt * 12f)) : target;

            var blink = 1f;
            if (!suppressRandomBlink && dt > 0f)
            {
                blinkTimer -= dt;
                if (blinkTimer <= 0f)
                {
                    blinkPhase = 0.13f;
                    blinkTimer = UnityEngine.Random.Range(2.4f, 5.2f) / Mathf.Max(0.7f, tempo);
                }
                blinkPhase = Mathf.Max(0f, blinkPhase - dt);
                if (blinkPhase > 0f) blink = 0.08f;
            }
            else
            {
                blinkPhase = 0f;
            }

            look = dt > 0f ? Vector2.Lerp(look, lookTarget, 1f - Mathf.Exp(-dt * 7f)) : lookTarget;
            ApplyFaceProperties(blink, pose.EyeClose, pose.ExtraBlush);
        }

        private void ApplyFaceProperties(float blink, float poseEyeClose, float extraBlush)
        {
            if (headRenderer == null) return;

            var openBase = Mathf.Clamp(face.EyeOpen * blink * (1f - poseEyeClose), 0.05f, 1.32f);
            var openR = Mathf.Clamp(openBase * (1f - face.WinkRight * 0.92f), 0.05f, 1.32f);
            var arcL = poseEyeClose > 0.55f ? 0f : face.HappyArc;
            var arcR = poseEyeClose > 0.55f ? 0f : Mathf.Max(face.HappyArc, face.WinkRight);

            var mouthOpen = Mathf.Clamp01(face.MouthOpen + externalMouth * 0.82f);
            var blush = Mathf.Clamp01(face.Blush + extraBlush * 0.65f);
            var blushLines = Mathf.Clamp01(face.BlushLines + extraBlush * 0.85f);

            headRenderer.GetPropertyBlock(headProps);
            if (!usingFallbackMaterial)
            {
                headProps.SetVector(EyeParamsId, new Vector4(openBase, openR, arcL, arcR));
                headProps.SetVector(LookParamsId, new Vector4(look.x, look.y + face.LookY, face.IrisScale, face.Sparkle));
                headProps.SetVector(BrowParamsId, new Vector4(face.BrowRaiseL, face.BrowRaiseR, face.BrowAngleL, face.BrowAngleR));
                headProps.SetVector(MouthParamsId, new Vector4(mouthOpen, face.Smile, face.MouthWidth, face.MouthStyle));
                headProps.SetVector(BlushParamsId, new Vector4(blush, blushLines, 1f, 0f));
            }
            else
            {
                // Select matching tile in our procedurally painted 4x4 FallbackFaceAtlas
                int tileIndex;
                if (openBase < 0.22f && arcL < 0.4f) tileIndex = 12; // closed blink/sleep
                else if (externalMouth > 0.25f) tileIndex = expression == AvatarEmotions.Happy ? 13 : 14;
                else
                {
                    tileIndex = Array.IndexOf(AvatarEmotions.All, expression);
                    if (tileIndex < 0 || tileIndex >= 12) tileIndex = 0;
                }
                var gx = tileIndex % 4;
                var gy = tileIndex / 4;
                headProps.SetVector(BaseMapStId, new Vector4(0.25f, 0.25f, gx * 0.25f, gy * 0.25f));
            }
            headRenderer.SetPropertyBlock(headProps);
        }

        private static Face FaceFor(string id)
        {
            var f = new Face
            {
                EyeOpen = 1.0f,
                IrisScale = 1.0f,
                Smile = 0.35f,
                MouthWidth = 0.088f,
                MouthStyle = 0f,
                Blush = 0.34f
            };
            switch (id)
            {
                case AvatarEmotions.Happy:
                    f.HappyArc = 1f;
                    f.Smile = 1.0f;
                    f.MouthOpen = 0.52f;
                    f.MouthWidth = 0.112f;
                    f.BrowRaiseL = 0.018f;
                    f.BrowRaiseR = 0.018f;
                    f.Blush = 0.68f;
                    f.Sparkle = 0.6f;
                    break;
                case AvatarEmotions.Calm:
                    f.EyeOpen = 0.78f;
                    f.Smile = 0.48f;
                    f.MouthWidth = 0.092f;
                    f.Blush = 0.36f;
                    break;
                case AvatarEmotions.Curious:
                    f.EyeOpen = 1.18f;
                    f.IrisScale = 1.08f;
                    f.Sparkle = 1.0f;
                    f.BrowRaiseL = 0.026f;
                    f.BrowRaiseR = 0.036f;
                    f.BrowAngleR = -4f;
                    f.Smile = 0.05f;
                    f.MouthOpen = 0.24f;
                    f.MouthWidth = 0.060f;
                    break;
                case AvatarEmotions.Shy:
                    f.EyeOpen = 0.84f;
                    f.IrisScale = 1.04f;
                    f.LookY = -0.35f;
                    f.BrowRaiseL = 0.012f;
                    f.BrowRaiseR = 0.012f;
                    f.BrowAngleL = 11f;
                    f.BrowAngleR = 11f;
                    f.Blush = 1.0f;
                    f.BlushLines = 1.0f;
                    f.Smile = 0.25f;
                    f.MouthWidth = 0.072f;
                    f.MouthStyle = 2f;
                    break;
                case AvatarEmotions.Surprised:
                    f.EyeOpen = 1.26f;
                    f.IrisScale = 0.84f;
                    f.BrowRaiseL = 0.045f;
                    f.BrowRaiseR = 0.045f;
                    f.MouthOpen = 0.78f;
                    f.Smile = -0.05f;
                    f.MouthWidth = 0.072f;
                    break;
                case AvatarEmotions.Sad:
                    f.EyeOpen = 0.78f;
                    f.BrowAngleL = 17f;
                    f.BrowAngleR = 17f;
                    f.BrowRaiseL = 0.008f;
                    f.BrowRaiseR = 0.008f;
                    f.Smile = -0.82f;
                    f.LookY = -0.28f;
                    f.MouthWidth = 0.078f;
                    f.Blush = 0.22f;
                    break;
                case AvatarEmotions.Worried:
                    f.EyeOpen = 0.96f;
                    f.BrowAngleL = 14f;
                    f.BrowAngleR = 14f;
                    f.BrowRaiseL = 0.014f;
                    f.BrowRaiseR = 0.014f;
                    f.Smile = -0.45f;
                    f.MouthOpen = 0.14f;
                    f.MouthWidth = 0.074f;
                    f.Blush = 0.28f;
                    break;
                case AvatarEmotions.Sleepy:
                    f.EyeOpen = 0.34f;
                    f.BrowRaiseL = -0.008f;
                    f.BrowRaiseR = -0.008f;
                    f.Smile = 0.08f;
                    f.MouthOpen = 0.20f;
                    f.MouthWidth = 0.052f;
                    f.Blush = 0.42f;
                    break;
                case AvatarEmotions.Focused:
                    f.EyeOpen = 0.86f;
                    f.BrowAngleL = -11f;
                    f.BrowAngleR = -11f;
                    f.BrowRaiseL = -0.010f;
                    f.BrowRaiseR = -0.010f;
                    f.Smile = 0.0f;
                    f.MouthWidth = 0.072f;
                    f.Blush = 0.25f;
                    break;
                case AvatarEmotions.Proud:
                    f.HappyArc = 1f;
                    f.BrowRaiseL = 0.022f;
                    f.BrowRaiseR = 0.022f;
                    f.BrowAngleL = -5f;
                    f.BrowAngleR = -5f;
                    f.Smile = 0.85f;
                    f.MouthWidth = 0.098f;
                    f.MouthStyle = 1f; // confident cat-omega grin
                    f.Blush = 0.56f;
                    break;
                case AvatarEmotions.Teasing:
                    f.EyeOpen = 1.02f;
                    f.WinkRight = 1f;
                    f.BrowRaiseL = 0.024f;
                    f.BrowRaiseR = -0.004f;
                    f.BrowAngleL = -4f;
                    f.Smile = 0.90f;
                    f.MouthWidth = 0.104f;
                    f.MouthStyle = 1f; // playful omega grin
                    f.Blush = 0.52f;
                    f.Sparkle = 0.5f;
                    break;
            }
            return f;
        }

        // ------------------------------------------------------------ easing & cleanup

        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static float Envelope(float n, float rise, float fall)
        {
            if (n <= 0f || n >= 1f) return 0f;
            if (n < rise) return Ease(n / rise);
            if (n > fall) return Ease((1f - n) / (1f - fall));
            return 1f;
        }

        private static float Bump(float n, float start, float end)
        {
            if (n < start || n > end) return 0f;
            return Mathf.Sin((n - start) / (end - start) * Mathf.PI);
        }

        private static bool Ellipse(Vector3 p, float cx, float cy, float rx, float ry)
        {
            var dx = (p.x - cx) / rx;
            var dy = (p.y - cy) / ry;
            return dx * dx + dy * dy <= 1f;
        }

        private void OnDestroy()
        {
            ReleaseOwnedResources();
        }

        private void ReleaseOwnedResources()
        {
            if (resourcesReleased) return;
            resourcesReleased = true;
            DestroySafe(bodyMaterial);
            DestroySafe(headMaterial);
            DestroySafe(paletteTexture);
            bodyMaterial = null;
            headMaterial = null;
            paletteTexture = null;
            if (hasSharedResources)
            {
                hasSharedResources = false;
                ChibiSharedResources.Release();
            }
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
