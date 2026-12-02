using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using Xiaosu.Core.Companion;

[assembly: InternalsVisibleTo("Xiaosu.Avatar.Editor")]
[assembly: InternalsVisibleTo("Xiaosu.Avatar.Tests.EditMode")]

namespace Xiaosu.Avatar.Graybox
{
    internal enum ChibiRole
    {
        Skin = 0,
        Hair = 1,
        HairDeep = 2,
        Dress = 3,
        DressShade = 4,
        Blouse = 5,
        Berry = 6,
        Leaf = 7,
        Button = 8,
        Shoe = 9,
        ShoeSole = 10,
        NotebookCover = 11,
        NotebookPage = 12
    }

    /// <summary>
    /// Ref-counted procedural textures and meshes shared across active <see cref="GrayboxAvatar"/>
    /// instances. Allocates once while at least one avatar is alive and frees all GPU objects
    /// when the last avatar is disposed or destroyed, preventing leaks in both runtime and tests.
    /// </summary>
    internal static class ChibiSharedResources
    {
        public const int PaletteWidth = 16;
        public const int PaletteHeight = 4;

        private static int refCount;
        private static Texture2D irisTexture;
        private static Texture2D fallbackFaceAtlas;
        private static ChibiMeshSet meshes;

        public static ChibiResourcesHandle Acquire()
        {
            refCount++;
            if (irisTexture == null) irisTexture = PaintIrisTexture(256);
            if (fallbackFaceAtlas == null) fallbackFaceAtlas = PaintFallbackFaceAtlas(512);
            if (meshes == null || !meshes.IsValid)
            {
                meshes?.DestroyAll();
                meshes = ChibiMeshBuilder.BuildAll();
            }
            return new ChibiResourcesHandle(irisTexture, fallbackFaceAtlas, meshes);
        }

        public static void Release()
        {
            refCount = Mathf.Max(0, refCount - 1);
            if (refCount > 0) return;
            DestroyObject(ref irisTexture);
            DestroyObject(ref fallbackFaceAtlas);
            if (meshes != null)
            {
                meshes.DestroyAll();
                meshes = null;
            }
        }

        public static float RoleU(ChibiRole role) => ((int)role + 0.5f) / PaletteWidth;

        /// <summary>
        /// Writes the 4-row toon ramp into a pre-allocated 16x4 sRGB Point texture with zero GC:
        /// Row 0 (v=0.125): Lit Albedo (also sampled directly by URP/Lit fallback)
        /// Row 1 (v=0.375): Hue-shifted Cel Shadow
        /// Row 2 (v=0.625): Specular / Rim / Gingham Cream Weave
        /// Row 3 (v=0.875): Per-role Outline Tint
        /// </summary>
        public static void WritePaletteTexture(Texture2D tex, Color32[] buffer, in GrayboxPalette p)
        {
            SetColumn(buffer, ChibiRole.Skin,
                p.Skin, p.SkinShade, Color.Lerp(p.Skin, Color.white, 0.35f),
                Color.Lerp(p.Outline, p.SkinShade, 0.25f));

            SetColumn(buffer, ChibiRole.Hair,
                p.Hair, p.HairShade, p.HairHighlight,
                Color.Lerp(p.Outline, p.HairShade, 0.35f));

            var hairDeep = Color.Lerp(p.Hair, p.HairShade, 0.52f);
            var hairDeepShade = Color.Lerp(p.HairShade, Color.black, 0.22f);
            SetColumn(buffer, ChibiRole.HairDeep,
                hairDeep, hairDeepShade, Color.Lerp(p.Hair, p.HairHighlight, 0.5f),
                Color.Lerp(p.Outline, hairDeepShade, 0.35f));

            SetColumn(buffer, ChibiRole.Dress,
                p.Body, p.BodyShade, Color.Lerp(p.Body, Color.white, 0.28f),
                Color.Lerp(p.Outline, p.BodyShade, 0.30f));

            var dressDark = Color.Lerp(p.BodyShade, Color.black, 0.14f);
            SetColumn(buffer, ChibiRole.DressShade,
                p.BodyShade, dressDark, p.Body,
                Color.Lerp(p.Outline, dressDark, 0.30f));

            SetColumn(buffer, ChibiRole.Blouse,
                p.Accent, p.AccentShade, Color.white,
                Color.Lerp(p.Outline, p.AccentShade, 0.28f));

            // Row 2 stores warm cream (p.Accent) so woven gingham check blends Berry <-> Cream!
            SetColumn(buffer, ChibiRole.Berry,
                p.Berry, p.BerryShade, p.Accent,
                Color.Lerp(p.Outline, p.BerryShade, 0.32f));

            SetColumn(buffer, ChibiRole.Leaf,
                p.Leaf, p.LeafShade, Color.Lerp(p.Leaf, Color.white, 0.30f),
                Color.Lerp(p.Outline, p.LeafShade, 0.30f));

            SetColumn(buffer, ChibiRole.Button,
                p.Button, p.ButtonShade, Color.Lerp(p.Button, Color.white, 0.38f),
                Color.Lerp(p.Outline, p.ButtonShade, 0.30f));

            SetColumn(buffer, ChibiRole.Shoe,
                p.Shoe, p.ShoeShade, Color.Lerp(p.Shoe, Color.white, 0.26f),
                Color.Lerp(p.Outline, p.ShoeShade, 0.30f));

            var sole = Color.Lerp(p.ShoeShade, Color.black, 0.25f);
            SetColumn(buffer, ChibiRole.ShoeSole,
                sole, Color.Lerp(sole, Color.black, 0.25f), p.ShoeShade,
                p.Outline);

            var cover = Color.Lerp(p.BodyShade, p.Shoe, 0.35f);
            SetColumn(buffer, ChibiRole.NotebookCover,
                cover, Color.Lerp(cover, Color.black, 0.25f), Color.Lerp(cover, Color.white, 0.2f),
                p.Outline);

            SetColumn(buffer, ChibiRole.NotebookPage,
                p.Accent, p.AccentShade, Color.white,
                Color.Lerp(p.Outline, p.AccentShade, 0.35f));

            for (var col = 13; col < PaletteWidth; col++)
            {
                SetRawColumn(buffer, col, Color.white, Color.gray, Color.white, p.Outline);
            }

            tex.SetPixels32(buffer);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        private static void SetColumn(Color32[] buf, ChibiRole role, Color lit, Color shade, Color hi, Color outline) =>
            SetRawColumn(buf, (int)role, lit, shade, hi, outline);

        private static void SetRawColumn(Color32[] buf, int x, Color lit, Color shade, Color hi, Color outline)
        {
            buf[0 * PaletteWidth + x] = lit;
            buf[1 * PaletteWidth + x] = shade;
            buf[2 * PaletteWidth + x] = hi;
            buf[3 * PaletteWidth + x] = outline;
        }

        /// <summary>
        /// Procedurally paints a painterly radial anime iris texture (limbal ring, radial brush
        /// striations, soft central pupil, lower glow) in sRGB space.
        /// </summary>
        private static Texture2D PaintIrisTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = "Xiaosu_PaintedIris",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            var pixels = new Color32[size * size];
            var inv = 1f / (size - 1);
            for (var y = 0; y < size; y++)
            {
                var ny = (y * inv) * 2f - 1f;
                for (var x = 0; x < size; x++)
                {
                    var nx = (x * inv) * 2f - 1f;
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var angle = Mathf.Atan2(ny, nx);

                    // Subtle hand-painted radial brush fibers around the iris ring
                    var rays = 0.5f
                             + 0.25f * Mathf.Sin(angle * 18f + r * 3.5f)
                             + 0.15f * Mathf.Sin(angle * 31f - 1.2f)
                             + 0.10f * Mathf.Cos(angle * 11f + 0.7f);
                    var fiberMask = SmoothRange(0.28f, 0.48f, r) * (1f - SmoothRange(0.78f, 0.96f, r));
                    var greenChannel = Mathf.Clamp01(0.5f + (rays - 0.5f) * fiberMask * 0.85f);

                    var limbal = 1f - SmoothRange(0.80f, 0.98f, r);
                    var lowerGlow = (1f - SmoothRange(-0.75f, 0.15f, ny)) * (1f - SmoothRange(0.65f, 0.95f, r));
                    pixels[y * size + x] = new Color(limbal, greenChannel, lowerGlow, 1f);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        /// <summary>
        /// Procedurally paints a 4x4 (16-tile) expression face sheet used when custom shaders are
        /// unavailable and the avatar falls back to the caller-supplied URP/Lit material.
        /// Tiles 0..11 match AvatarEmotions.All; tile 12 is closed blink; tile 13 is open-talking;
        /// tile 15 is pure warm skin for back-of-head UVs.
        /// </summary>
        private static Texture2D PaintFallbackFaceAtlas(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "Xiaosu_FallbackFaceAtlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            Color32 skin = GrayboxPalette.Hex("FDEBE0");
            for (var i = 0; i < pixels.Length; i++) pixels[i] = skin;

            var tileSize = size / 4;
            for (var i = 0; i < AvatarEmotions.All.Length && i < 12; i++)
            {
                PaintFallbackTile(pixels, size, tileSize, i % 4, i / 4, AvatarEmotions.All[i], blink: false, talk: false);
            }
            PaintFallbackTile(pixels, size, tileSize, 0, 3, AvatarEmotions.Calm, blink: true, talk: false);
            PaintFallbackTile(pixels, size, tileSize, 1, 3, AvatarEmotions.Happy, blink: false, talk: true);
            PaintFallbackTile(pixels, size, tileSize, 2, 3, AvatarEmotions.Neutral, blink: false, talk: true);
            // Tile (3, 3) stays pure warm skin for head sides/back/ears/neck in fallback mode!

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static void PaintFallbackTile(
            Color32[] pixels, int atlasSize, int tileSize, int gx, int gy, string emotion, bool blink, bool talk)
        {
            var ox = gx * tileSize;
            var oy = gy * tileSize;
            var line = GrayboxPalette.Hex("2B1E23");
            var iris = GrayboxPalette.Hex("385E68");
            var blush = GrayboxPalette.Hex("F58890");
            var mouthFill = GrayboxPalette.Hex("C85868");

            var happyArc = emotion == AvatarEmotions.Happy || emotion == AvatarEmotions.Proud;
            var winkR = emotion == AvatarEmotions.Teasing;
            var sleepy = blink || emotion == AvatarEmotions.Sleepy;
            var mouthOpen = talk || emotion == AvatarEmotions.Happy || emotion == AvatarEmotions.Surprised;

            for (var y = 0; y < tileSize; y++)
            {
                var py = (y / (float)(tileSize - 1)) * 0.90f; // 0..0.90 head space
                for (var x = 0; x < tileSize; x++)
                {
                    var px = ((x / (float)(tileSize - 1)) - 0.5f) * 1.04f; // -0.52..0.52
                    Color c = pixels[(oy + y) * atlasSize + (ox + x)];

                    // Cheek blush
                    var bx = (Mathf.Abs(px) - 0.30f) / 0.09f;
                    var by = (py - 0.26f) / 0.05f;
                    var bd = bx * bx + by * by;
                    if (bd < 1f) c = Color.Lerp(c, blush, (1f - bd) * (emotion == AvatarEmotions.Shy ? 0.65f : 0.35f));

                    // Nose dot
                    if (Mathf.Abs(px) < 0.012f && Mathf.Abs(py - 0.268f) < 0.012f)
                        c = Color.Lerp(c, line, 0.45f);

                    // Eyes
                    for (var side = -1; side <= 1; side += 2)
                    {
                        var ex = px - side * 0.192f;
                        var ey = py - 0.378f;
                        var isArc = happyArc || sleepy || (side == 1 && winkR);
                        if (isArc)
                        {
                            var sign = sleepy && !happyArc ? -1f : 1f;
                            var arcY = sign * 0.032f * (1f - Mathf.Clamp01((ex / 0.09f) * (ex / 0.09f)));
                            if (Mathf.Abs(ex) < 0.092f && Mathf.Abs(ey - arcY) < 0.012f) c = line;
                        }
                        else
                        {
                            var er = (ex / 0.095f) * (ex / 0.095f) + (ey / 0.102f) * (ey / 0.102f);
                            if (er < 1f)
                            {
                                c = Color.white;
                                var ir = (ex / 0.072f) * (ex / 0.072f) + ((ey + 0.004f) / 0.082f) * ((ey + 0.004f) / 0.082f);
                                if (ir < 1f) c = Color.Lerp(iris, Color.white, Mathf.Clamp01(-ey * 4f));
                                if ((ex + 0.028f) * (ex + 0.028f) + (ey - 0.028f) * (ey - 0.028f) < 0.022f * 0.022f)
                                    c = Color.white;
                            }
                            if (Mathf.Abs(ex) < 0.10f && ey > 0.065f && ey < 0.112f && er >= 0.72f && er <= 1.25f)
                                c = line;
                        }

                        // Brows
                        if (Mathf.Abs(ex) < 0.085f && Mathf.Abs(py - 0.538f) < 0.008f)
                            c = Color.Lerp(c, line, 0.8f);
                    }

                    // Mouth
                    var mx = px;
                    var my = py - 0.184f;
                    if (mouthOpen)
                    {
                        var mr = (mx / 0.048f) * (mx / 0.048f) + (my / 0.030f) * (my / 0.030f);
                        if (mr < 1f) c = mr > 0.72f ? line : mouthFill;
                    }
                    else
                    {
                        var smileSign = (emotion == AvatarEmotions.Sad || emotion == AvatarEmotions.Worried) ? -1f : 1f;
                        var curve = smileSign * 0.014f * ((mx / 0.048f) * (mx / 0.048f) - 0.35f);
                        if (Mathf.Abs(mx) < 0.048f && Mathf.Abs(my - curve) < 0.007f) c = line;
                    }

                    pixels[(oy + y) * atlasSize + (ox + x)] = c;
                }
            }
        }

        private static float SmoothRange(float edge0, float edge1, float x)
        {
            var t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void DestroyObject<T>(ref T obj) where T : UnityEngine.Object
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
            obj = null;
        }
    }

    internal readonly struct ChibiResourcesHandle
    {
        public readonly Texture2D IrisTexture;
        public readonly Texture2D FallbackFaceAtlas;
        public readonly ChibiMeshSet Meshes;

        public ChibiResourcesHandle(Texture2D irisTexture, Texture2D fallbackFaceAtlas, ChibiMeshSet meshes)
        {
            IrisTexture = irisTexture;
            FallbackFaceAtlas = fallbackFaceAtlas;
            Meshes = meshes;
        }
    }

    internal sealed class ChibiMeshSet
    {
        public Mesh Head;
        public Mesh HairCrown;
        public Mesh SideCurlL;
        public Mesh SideCurlR;
        public Mesh HairBow;
        public Mesh TorsoDress;
        public Mesh ArmL;
        public Mesh ArmR;
        public Mesh LegL;
        public Mesh LegR;
        public Mesh Notebook;

        public bool IsValid =>
            Head != null && HairCrown != null && SideCurlL != null && SideCurlR != null &&
            HairBow != null && TorsoDress != null && ArmL != null && ArmR != null &&
            LegL != null && LegR != null && Notebook != null;

        public void DestroyAll()
        {
            DestroyMesh(ref Head);
            DestroyMesh(ref HairCrown);
            DestroyMesh(ref SideCurlL);
            DestroyMesh(ref SideCurlR);
            DestroyMesh(ref HairBow);
            DestroyMesh(ref TorsoDress);
            DestroyMesh(ref ArmL);
            DestroyMesh(ref ArmR);
            DestroyMesh(ref LegL);
            DestroyMesh(ref LegR);
            DestroyMesh(ref Notebook);
        }

        private static void DestroyMesh(ref Mesh m)
        {
            if (m == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(m);
            else UnityEngine.Object.DestroyImmediate(m);
            m = null;
        }
    }
}
