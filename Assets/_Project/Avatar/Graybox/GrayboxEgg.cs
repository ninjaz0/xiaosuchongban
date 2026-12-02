using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xiaosu.Avatar.Graybox
{
    /// <summary>
    /// The egg shown between claiming and opening (ON-01). Two procedural lathe meshes split
    /// along a zigzag crack line; opening shakes, cracks and bursts into petals.
    /// Rendered with the shared URP Toon + Outline shader when available, falling back to litMaterial.
    /// </summary>
    public sealed class GrayboxEgg : MonoBehaviour
    {
        public const float ModelHeight = 1.5f;
        private const float Radius = 0.58f;
        private const float CrackHeight = 0.6f;

        private enum State { Idle, Cracking, Bursting, Done }

        private sealed class Petal
        {
            public Transform Transform;
            public Vector3 Velocity;
            public Vector3 Spin;
            public float Size;
        }

        private readonly List<UnityEngine.Object> ownedObjects = new List<UnityEngine.Object>();
        private readonly List<Petal> petals = new List<Petal>();
        private Material baseMaterial;
        private Transform shellRoot, top, bottom;
        private State state = State.Idle;
        private float animClock;
        private float stateTime;
        private float wobbleTimer = 2.5f;
        private float wobbleTime = -1f;
        private bool hover;
        private float hoverAmount;
        private Action onOpened;
        private Vector3 topVelocity;

        public bool IsOpening => state != State.Idle;
        public bool IsDone => state == State.Done;

        public static GrayboxEgg Create(Transform parent, Material litMaterial)
        {
            var go = new GameObject("Egg (graybox)");
            go.transform.SetParent(parent, false);
            var egg = go.AddComponent<GrayboxEgg>();
            egg.baseMaterial = litMaterial;
            egg.Build();
            return egg;
        }

        public void SetHover(bool value) => hover = value;

        public bool HitTest(Vector3 worldPoint)
        {
            if (state != State.Idle) return false;
            var local = transform.InverseTransformPoint(worldPoint);
            var dx = local.x / 0.66f;
            var dy = (local.y - 0.75f) / 0.8f;
            return dx * dx + dy * dy <= 1f;
        }

        /// <summary>Plays the opening sequence. onBurst fires when the shell breaks so the pet can appear.</summary>
        public void Open(Action onBurst)
        {
            if (state != State.Idle) return;
            onOpened = onBurst;
            state = State.Cracking;
            stateTime = 0f;
        }

        private void Update() => Step(Mathf.Min(Time.deltaTime, 0.1f));

        public bool ReducedMotion { get; set; }

        public void Step(float dt)
        {
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            if (ReducedMotion)
            {
                if (state == State.Idle)
                {
                    shellRoot.localEulerAngles = Vector3.zero;
                    shellRoot.localScale = Vector3.one;
                }
                else if (state != State.Done)
                {
                    state = State.Done;
                    gameObject.SetActive(false);
                    var callback = onOpened;
                    onOpened = null;
                    callback?.Invoke();
                }
                return;
            }
            animClock += dt;
            stateTime += dt;
            hoverAmount = dt > 0f
                ? Mathf.MoveTowards(hoverAmount, hover && state == State.Idle ? 1f : 0f, dt * 6f)
                : (hover && state == State.Idle ? 1f : 0f);
            switch (state)
            {
                case State.Idle: UpdateIdle(dt); break;
                case State.Cracking: UpdateCracking(); break;
                case State.Bursting: UpdateBursting(dt); break;
            }
        }

        private void UpdateIdle(float dt)
        {
            wobbleTimer -= dt;
            if (wobbleTimer <= 0f)
            {
                wobbleTime = 0f;
                wobbleTimer = UnityEngine.Random.Range(2.8f, 5f);
            }
            var angle = 0f;
            if (wobbleTime >= 0f)
            {
                wobbleTime += dt;
                angle = Mathf.Sin(wobbleTime * 16f) * 6f * Mathf.Max(0f, 1f - wobbleTime / 0.7f);
                if (wobbleTime > 0.7f) wobbleTime = -1f;
            }
            shellRoot.localEulerAngles = new Vector3(0f, 0f, angle);
            var breathe = 1f + Mathf.Sin(animClock * 2f) * 0.01f + hoverAmount * 0.05f;
            shellRoot.localScale = new Vector3(breathe, breathe, breathe);
        }

        private void UpdateCracking()
        {
            const float shake = 1.1f, lift = 0.3f;
            var t = stateTime;
            if (t < shake)
            {
                var strength = 4f + 12f * (t / shake);
                shellRoot.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(t * 34f) * strength);
                shellRoot.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(t * 17f)) * 0.03f, 0f);
            }
            else if (t < shake + lift)
            {
                var k = (t - shake) / lift;
                shellRoot.localEulerAngles = Vector3.zero;
                shellRoot.localPosition = Vector3.zero;
                top.localPosition = new Vector3(0f, 0.07f * k, 0f);
                top.localEulerAngles = new Vector3(0f, 0f, 9f * k);
            }
            else
            {
                state = State.Bursting;
                stateTime = 0f;
                topVelocity = new Vector3(0.6f, 2.4f, -0.4f);
                SpawnPetals();
                var callback = onOpened;
                onOpened = null;
                callback?.Invoke();
            }
        }

        private void UpdateBursting(float dt)
        {
            var t = stateTime;
            topVelocity += new Vector3(0f, -5.5f, 0f) * dt;
            top.localPosition += topVelocity * dt;
            top.localEulerAngles += new Vector3(0f, 0f, 220f * dt);
            top.localScale = Vector3.one * Mathf.Max(0f, 1f - t / 0.65f);
            bottom.localScale = Vector3.one * Mathf.Max(0f, 1f - t / 0.45f);
            foreach (var petal in petals)
            {
                petal.Velocity += new Vector3(0f, -3.2f, 0f) * dt;
                petal.Velocity *= 1f - 0.9f * dt;
                petal.Transform.localPosition += petal.Velocity * dt;
                petal.Transform.localEulerAngles += petal.Spin * dt;
                petal.Transform.localScale = new Vector3(petal.Size, petal.Size * 0.25f, petal.Size * 0.6f) * Mathf.Max(0f, 1f - t / 1.3f);
            }
            if (t > 1.35f)
            {
                state = State.Done;
                gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------ build

        private void Build()
        {
            shellRoot = new GameObject("Shell").transform;
            shellRoot.SetParent(transform, false);
            var shell = MakeMaterial(GrayboxPalette.Hex("FCF4E6"), GrayboxPalette.Hex("E5D4BE"), 0.45f, outlineWidth: 0.009f);
            var inner = MakeMaterial(GrayboxPalette.Hex("E6D5BD"), GrayboxPalette.Hex("CBB69A"), 0.2f, outlineWidth: 0f);
            bottom = MakePart("Bottom", false, shell, inner);
            top = MakePart("Top", true, shell, inner);

            var sage = MakeMaterial(GrayboxPalette.Hex("97B475"), GrayboxPalette.Hex("749055"), 0.35f, outlineWidth: 0f);
            var cyan = MakeMaterial(GrayboxPalette.Hex("84C8C1"), GrayboxPalette.Hex("62A39D"), 0.35f, outlineWidth: 0f);
            var berry = MakeMaterial(GrayboxPalette.Hex("EA9FB2"), GrayboxPalette.Hex("C97A90"), 0.35f, outlineWidth: 0f);

            var spots = new (float phi, float t, float size, Material material)[]
            {
                (-1.15f, 0.30f, 0.19f, sage), (-1.95f, 0.42f, 0.15f, berry), (-1.55f, 0.18f, 0.12f, cyan),
                (-1.62f, 0.76f, 0.17f, cyan), (-2.35f, 0.68f, 0.11f, berry), (-0.82f, 0.56f, 0.13f, berry),
                (-1.30f, 0.88f, 0.10f, sage)
            };
            foreach (var spot in spots)
            {
                var parent = spot.t > CrackHeight + 0.05f ? top : bottom;
                var radius = Profile(spot.t) * Radius;
                var position = new Vector3(Mathf.Cos(spot.phi) * radius, spot.t * ModelHeight, Mathf.Sin(spot.phi) * radius);
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                DestroySafe(go.GetComponent<Collider>());
                go.name = "Spot";
                go.transform.SetParent(parent, false);
                go.transform.localPosition = position * 0.995f;
                go.transform.localRotation = Quaternion.LookRotation(new Vector3(position.x, 0f, position.z).normalized);
                go.transform.localScale = new Vector3(spot.size, spot.size, 0.03f);
                Configure(go.GetComponent<MeshRenderer>(), spot.material);
            }
        }

        private Transform MakePart(string name, bool upper, Material outer, Material inner)
        {
            var go = new GameObject(name);
            go.transform.SetParent(shellRoot, false);
            var mesh = BuildLathe(upper);
            ownedObjects.Add(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            Configure(renderer, outer);
            renderer.sharedMaterials = new[] { outer, inner };
            return go.transform;
        }

        private static float Profile(float t)
        {
            t = Mathf.Clamp01(t);
            return Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * t)), 0.72f) * (1f - 0.14f * t);
        }

        private static float CrackLine(float phi)
        {
            const float teeth = 7f;
            var x = phi / (Mathf.PI * 2f) * teeth;
            var tri = 1f - 4f * Mathf.Abs(Mathf.Repeat(x, 1f) - 0.5f);
            return CrackHeight + 0.045f * tri;
        }

        private static Mesh BuildLathe(bool upper)
        {
            const int segments = 56;
            const int rings = 18;
            const float thickness = 0.03f;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color32>();
            var outerTris = new List<int>();
            var innerTris = new List<int>();
            var stride = rings + 1;
            for (var pass = 0; pass < 2; pass++)
            {
                var isInner = pass == 1;
                for (var s = 0; s <= segments; s++)
                {
                    var phi = s / (float)segments * Mathf.PI * 2f;
                    var crack = CrackLine(phi);
                    for (var r = 0; r <= rings; r++)
                    {
                        var k = r / (float)rings;
                        var t = upper ? Mathf.Lerp(crack, 1f, k) : Mathf.Lerp(0f, crack, k);
                        var radius = Profile(t) * Radius;
                        const float h = 0.002f;
                        var dr = (Profile(t + h) - Profile(t - h)) * Radius / (2f * h);
                        var n2 = new Vector2(ModelHeight, -dr).normalized;
                        var normal = new Vector3(Mathf.Cos(phi) * n2.x, n2.y, Mathf.Sin(phi) * n2.x);
                        var position = new Vector3(Mathf.Cos(phi) * radius, t * ModelHeight, Mathf.Sin(phi) * radius);
                        if (isInner)
                        {
                            position -= normal * thickness;
                            normal = -normal;
                        }
                        vertices.Add(position);
                        normals.Add(normal);
                        uvs.Add(new Vector2(0.5f, 0.125f));
                        colors.Add(new Color32(128, 0, 180, isInner ? (byte)0 : (byte)255));
                    }
                }
                var offset = isInner ? (segments + 1) * stride : 0;
                for (var s = 0; s < segments; s++)
                {
                    for (var r = 0; r < rings; r++)
                    {
                        var a = offset + s * stride + r;
                        var b = offset + (s + 1) * stride + r;
                        var c = a + 1;
                        var d = b + 1;
                        if (!isInner) outerTris.AddRange(new[] { a, c, b, b, c, d });
                        else innerTris.AddRange(new[] { a, b, c, b, d, c });
                    }
                }
            }
            var mesh = new Mesh { name = upper ? "EggTop" : "EggBottom" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(outerTris, 0);
            mesh.SetTriangles(innerTris, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        private void SpawnPetals()
        {
            var colors = new[] { "EDB0C2", "86CDC6", "FFF4E0", "94B368", "F2C26B" };
            for (var i = 0; i < 16; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                DestroySafe(go.GetComponent<Collider>());
                go.name = "Petal";
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(0f, ModelHeight * 0.62f, -0.1f);
                var size = UnityEngine.Random.Range(0.1f, 0.18f);
                go.transform.localScale = new Vector3(size, size * 0.25f, size * 0.6f);
                var c = GrayboxPalette.Hex(colors[i % colors.Length]);
                Configure(go.GetComponent<MeshRenderer>(), MakeMaterial(c, c * 0.8f, 0.3f, outlineWidth: 0f));
                var angle = i / 16f * Mathf.PI * 2f + UnityEngine.Random.Range(-0.2f, 0.2f);
                petals.Add(new Petal
                {
                    Transform = go.transform,
                    Size = size,
                    Velocity = new Vector3(
                        Mathf.Cos(angle) * UnityEngine.Random.Range(1.2f, 2.2f),
                        UnityEngine.Random.Range(1.4f, 2.8f),
                        -UnityEngine.Random.Range(0.1f, 0.6f)),
                    Spin = new Vector3(
                        UnityEngine.Random.Range(-300f, 300f),
                        UnityEngine.Random.Range(-300f, 300f),
                        UnityEngine.Random.Range(-300f, 300f))
                });
            }
        }

        private Material MakeMaterial(Color lit, Color shade, float smoothness, float outlineWidth)
        {
            var templateMat = Resources.Load<Material>("XiaosuAvatarToonTemplate");
            var toonShader = templateMat != null ? templateMat.shader : Resources.Load<Shader>("XiaosuAvatarToon");
            if (toonShader == null) toonShader = Shader.Find("Xiaosu/AvatarToon");

            if (toonShader != null && toonShader.isSupported)
            {
                var ramp = new Texture2D(1, 4, TextureFormat.RGBA32, mipChain: false, linear: false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point
                };
                var outline = GrayboxPalette.Hex("3A2E2B");
                ramp.SetPixels32(new Color32[]
                {
                    lit,
                    shade,
                    Color.Lerp(lit, Color.white, 0.35f),
                    outline
                });
                ramp.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                ownedObjects.Add(ramp);

                var mat = templateMat != null ? new Material(templateMat) : new Material(toonShader);
                mat.SetTexture("_BaseMap", ramp);
                mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_OutlineWidth", outlineWidth);
                mat.SetColor("_OutlineColor", outline);
                mat.SetFloat("_FaceEnabled", 0f);
                ownedObjects.Add(mat);
                return mat;
            }

            var fallback = baseMaterial != null
                ? new Material(baseMaterial)
                : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default"));
            fallback.color = lit;
            if (fallback.HasProperty("_BaseColor")) fallback.SetColor("_BaseColor", lit);
            if (fallback.HasProperty("_Smoothness")) fallback.SetFloat("_Smoothness", smoothness);
            ownedObjects.Add(fallback);
            return fallback;
        }

        private static void Configure(MeshRenderer renderer, Material material)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private void OnDestroy()
        {
            foreach (var obj in ownedObjects) DestroySafe(obj);
            ownedObjects.Clear();
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
