using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xiaosu.Avatar.Vrm3D
{
    /// <summary>
    /// Procedural egg placeholder used until FUMI-44/FUMI-49 deliver the authorized egg
    /// asset. Renders a soft cream ellipsoid with breathing and a wobble used while hatching.
    /// Kept behind this class so the real egg prefab can replace it without touching the adapter.
    /// </summary>
    internal sealed class EggPlaceholderVisual : IDisposable
    {
        private readonly GameObject _root;
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly Vector3 _baseScale;
        private readonly MeshRenderer _renderer;
        private float _age;

        public EggPlaceholderVisual(Transform parent, float widthWorld, float heightWorld)
        {
            _root = new GameObject("EggPlaceholder");
            _root.transform.SetParent(parent, false);
            _root.transform.localPosition = Vector3.zero;
            _root.transform.localRotation = Quaternion.identity;

            _mesh = BuildEllipsoidMesh(24, 32);
            _baseScale = new Vector3(widthWorld, heightWorld, widthWorld * 0.94f);

            var filter = _root.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;

            _renderer = _root.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;

            _material = CreateMaterial();
            _renderer.sharedMaterial = _material;
            _root.transform.localScale = _baseScale;
        }

        public MeshRenderer Renderer
        {
            get { return _renderer; }
        }

        public void SetVisible(bool visible)
        {
            if (_root != null && _root.activeSelf != visible) _root.SetActive(visible);
        }

        /// <summary>Advances breathing; wobbleAmount (0..1) adds the pre-hatch rocking.</summary>
        public void Tick(float deltaTime, float wobbleAmount)
        {
            if (_root == null) return;
            _age += deltaTime;
            if (_age > 10000f) _age = 0f;

            float breath = 1f + 0.015f * Mathf.Sin(_age * 2.2f);
            _root.transform.localScale = _baseScale * breath;

            float rock;
            if (wobbleAmount > 0.001f)
            {
                float amplitude = Mathf.Clamp01(wobbleAmount);
                rock = Mathf.Sin(_age * 28f) * amplitude * 14f;
            }
            else
            {
                rock = Mathf.Sin(_age * 1.7f) * 1.2f;
            }

            _root.transform.localRotation = Quaternion.Euler(0f, 0f, rock);
        }

        public void Dispose()
        {
            if (_root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
                else UnityEngine.Object.DestroyImmediate(_root);
            }

            if (_material != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_material);
                else UnityEngine.Object.DestroyImmediate(_material);
            }

            if (_mesh != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_mesh);
                else UnityEngine.Object.DestroyImmediate(_mesh);
            }
        }

        private static Material CreateMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            var material = new Material(shader);
            var color = new Color(0.97f, 0.91f, 0.82f, 1f);
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            material.SetFloat("_Surface", 1f); // transparent
            material.SetFloat("_Blend", 0f);   // alpha
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.SetFloat("_AlphaClip", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        private static Mesh BuildEllipsoidMesh(int latitudeSegments, int longitudeSegments)
        {
            int lat = Mathf.Max(4, latitudeSegments);
            int lon = Mathf.Max(6, longitudeSegments);
            int vertexCount = (lat + 1) * (lon + 1);
            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var colors = new Color32[vertexCount];
            var triangles = new int[lat * lon * 6];

            int index = 0;
            for (int y = 0; y <= lat; y++)
            {
                float v = (float)y / lat;
                float phi = Mathf.PI * v; // 0 (top) -> pi (bottom)
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int x = 0; x <= lon; x++)
                {
                    float u = (float)x / lon;
                    float theta = Mathf.PI * 2f * u;
                    float nx = Mathf.Sin(theta) * sinPhi;
                    float ny = cosPhi;
                    float nz = Mathf.Cos(theta) * sinPhi;

                    // Slightly narrower at the top to make an egg silhouette.
                    float taper = 1f - 0.12f * Mathf.Max(0f, ny);
                    vertices[index] = new Vector3(nx * 0.5f * taper, ny * 0.5f, nz * 0.5f * taper);
                    normals[index] = new Vector3(nx, ny, nz).normalized;
                    colors[index] = new Color32(255, 255, 255, 255);
                    index++;
                }
            }

            int t = 0;
            for (int y = 0; y < lat; y++)
            {
                for (int x = 0; x < lon; x++)
                {
                    int a = y * (lon + 1) + x;
                    int b = a + 1;
                    int c = a + (lon + 1);
                    int d = c + 1;

                    triangles[t++] = a;
                    triangles[t++] = c;
                    triangles[t++] = b;

                    triangles[t++] = b;
                    triangles[t++] = c;
                    triangles[t++] = d;
                }
            }

            var mesh = new Mesh { name = "EggPlaceholder" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors32 = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
