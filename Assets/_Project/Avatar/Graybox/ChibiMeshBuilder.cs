using System;
using System.Collections.Generic;
using UnityEngine;

namespace Xiaosu.Avatar.Graybox
{
    /// <summary>
    /// Procedural 3D mesh sculptor for the 1:1 chibi "Strawberry Gardener" (草莓园丁) Xiaosu:
    ///   - Chibi apple-cheek head with subtle 3D button nose, rounded ears and spherized anime face normals
    ///   - Fluffy center-parted short curly bob hair + bouncy side curls + side gingham ribbon bow
    ///   - Cream Peter-Pan collar puff-sleeve blouse + double-button pinafore dress with X-crossed back straps
    ///   - Plump strawberry patch pocket with golden seeds and 5-leaf calyx on the pleated skirt
    ///   - Scalloped frill crew socks and brown Mary-Jane strap shoes with gold buckles
    /// </summary>
    internal static class ChibiMeshBuilder
    {
        public static ChibiMeshSet BuildAll()
        {
            return new ChibiMeshSet
            {
                Head = BuildHead(),
                HairCrown = BuildHairCrown(),
                SideCurlL = BuildSideCurl(side: -1f),
                SideCurlR = BuildSideCurl(side: 1f),
                HairBow = BuildGinghamBow(),
                TorsoDress = BuildTorsoAndDress(),
                ArmL = BuildArm(side: -1f),
                ArmR = BuildArm(side: 1f),
                LegL = BuildLeg(side: -1f),
                LegR = BuildLeg(side: 1f),
                Notebook = BuildNotebook()
            };
        }

        // =====================================================================
        // 1. Head + Neck + Ears (with spherized anime face normals & fallback UVs)
        // =====================================================================
        private static Mesh BuildHead()
        {
            var acc = new MeshAccumulator("Xiaosu_Head");

            // Slender neck tucked into the Peter-Pan collar
            acc.AddLathe(
                segments: 24, rings: 5,
                eval: (phi, t) =>
                {
                    var y = Mathf.Lerp(-0.085f, 0.055f, t);
                    var r = Mathf.Lerp(0.118f, 0.108f, t);
                    return new Vector3(Mathf.Cos(phi) * r, y, Mathf.Sin(phi) * r);
                },
                role: ChibiRole.Skin,
                aoFunc: (_, t) => Mathf.Lerp(-0.18f, -0.32f, t), // soft chin cast shadow on neck
                hairSpec: 0f, rim: 0.15f, outlineWeight: 0.7f,
                capBottom: true, capTop: false);

            // Chibi Head with plump lower apple-cheeks, gentle chin and subtle 3D button nose
            const int segs = 56;
            const int rings = 32;
            var baseVert = acc.VertexCount;

            for (var s = 0; s <= segs; s++)
            {
                var u = s / (float)segs;
                var phi = u * Mathf.PI * 2f;
                var cp = Mathf.Cos(phi);
                var sp = Mathf.Sin(phi); // sp < 0 is front (-Z)!

                for (var r = 0; r <= rings; r++)
                {
                    var t = r / (float)rings;
                    // Smooth spherical latitude from chin (t=0) to crown (t=1)
                    var theta = t * Mathf.PI;
                    var sinT = Mathf.Sin(theta);
                    var cosT = Mathf.Cos(theta);

                    var y = 0.435f - 0.435f * cosT; // 0.00 .. 0.87

                    // Apple-cheek silhouette bulge around lower cheeks (t ~ 0.30..0.46)
                    var cheekBulge = Mathf.Exp(-Mathf.Pow((t - 0.36f) / 0.20f, 2f));
                    var chinTaper = SmoothRange(0f, 0.22f, t);
                    var rx = (0.468f + 0.048f * cheekBulge) * Mathf.Lerp(0.86f, 1.0f, chinTaper);
                    var rz = sp < 0f
                        ? (0.432f + 0.020f * cheekBulge) // slightly flatter anime facial front plane
                        : 0.465f;

                    var x = cp * sinT * rx;
                    var z = sp * sinT * rz;

                    // Subtle forward cheek fullness & gentle chin tip
                    if (sp < 0f)
                    {
                        var frontness = -sp;
                        var appleFront = cheekBulge * Mathf.Exp(-Mathf.Pow((Mathf.Abs(cp) - 0.55f) / 0.35f, 2f));
                        z -= 0.016f * frontness * appleFront;

                        // Tiny cute chibi 3D button nose relief at (0, 0.268)
                        var nx = x / 0.048f;
                        var ny = (y - 0.268f) / 0.045f;
                        var nose = Mathf.Exp(-(nx * nx + ny * ny));
                        z -= 0.018f * nose * frontness;
                    }

                    var pos = new Vector3(x, y, z);

                    // Fallback atlas UV: front face maps [0..1]^2; sides/back map to pure skin margin (0.04, 0.04)
                    Vector2 uv = pos.z < -0.16f
                        ? new Vector2(Mathf.Clamp(pos.x / 1.04f + 0.5f, 0.04f, 0.96f), Mathf.Clamp(pos.y / 0.90f, 0.04f, 0.96f))
                        : new Vector2(0.04f, 0.04f);

                    var ao = Mathf.Lerp(-0.06f, 0.04f, t);
                    acc.AddVertex(pos, Vector3.up, uv, Vector2.zero, ao, 0f, 0.35f, 0.92f);
                }
            }

            var stride = rings + 1;
            for (var s = 0; s < segs; s++)
            {
                for (var r = 0; r < rings; r++)
                {
                    var a = baseVert + s * stride + r;
                    var b = baseVert + (s + 1) * stride + r;
                    var c = a + 1;
                    var d = b + 1;
                    var center = new Vector3(0f, 0.43f, 0f);
                    acc.AddQuadOutward(a, b, c, d, center);
                }
            }

            // Cute rounded chibi ears peeking beneath the curly side hair
            for (var side = -1; side <= 1; side += 2)
            {
                acc.AddEllipsoid(
                    center: new Vector3(side * 0.485f, 0.345f, -0.025f),
                    radii: new Vector3(0.068f, 0.095f, 0.052f),
                    euler: new Vector3(0f, side * -12f, side * -8f),
                    segs: 16, rings: 10,
                    role: ChibiRole.Skin, ao: -0.08f, hairSpec: 0f, rim: 0.25f, outlineWeight: 0.75f);
            }

            var mesh = acc.Build(recalculateNormals: true);

            // Spherize/flatten front facial normals so cel shadows wrap cleanly around outer cheeks
            var verts = mesh.vertices;
            var norms = mesh.normals;
            for (var i = baseVert; i < baseVert + (segs + 1) * stride; i++)
            {
                var p = verts[i];
                if (p.z < -0.05f)
                {
                    var faceMask = SmoothRange(-0.05f, -0.28f, p.z);
                    var proxy = new Vector3(p.x * 0.72f, (p.y - 0.38f) * 0.52f, -0.88f).normalized;
                    norms[i] = Vector3.Slerp(norms[i], proxy, faceMask * 0.74f).normalized;
                }
            }
            mesh.normals = norms;
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        // =====================================================================
        // 2. Fluffy Short Curly Bob Hair + Center-Parted Curtain Bangs
        // =====================================================================
        private static Mesh BuildHairCrown()
        {
            var acc = new MeshAccumulator("Xiaosu_HairCrown");

            // A. True spherical dome + pear-flared curly bob shell:
            //    Strictly envelopes HeadMesh (0..0.87) on crown/sides/back with zero bald spots,
            //    and arches cleanly above y = 0.74 on the front forehead so brows/eyes are 100% open!
            const int segs = 64;
            const int rings = 28;
            var baseVert = acc.VertexCount;

            for (var s = 0; s <= segs; s++)
            {
                var phi = s / (float)segs * Mathf.PI * 2f;
                var cp = Mathf.Cos(phi);
                var sp = Mathf.Sin(phi); // sp < 0 is front (-Z), sp > 0 is back (+Z)

                // Smoothly 0 on back/sides (sp >= -0.22), rising to 1 on front forehead (sp <= -0.76)
                var frontOpen = SmoothRange(-0.22f, -0.76f, sp);
                var thetaBottom = Mathf.Lerp(0.77f * Mathf.PI, 0.28f * Mathf.PI, frontOpen);

                for (var r = 0; r <= rings; r++)
                {
                    var t = r / (float)rings; // 0 = lower bob rim (rolled inward at very bottom), 1 = top crown apex
                    var rimRoll = t < 0.08f ? (1f - t / 0.08f) : 0f;
                    var domeT = Mathf.InverseLerp(0.06f, 1.0f, Mathf.Max(0.06f, t));
                    var theta = Mathf.Lerp(thetaBottom, 0.002f, domeT);

                    var sinT = Mathf.Sin(theta);
                    var cosT = Mathf.Cos(theta);

                    // Crown center-part groove along top X=0
                    var partDip = Mathf.Exp(-Mathf.Pow(cp / 0.13f, 2f)) * SmoothRange(0.55f, 0.05f, theta) * 0.022f;
                    var y = 0.445f + 0.505f * cosT - partDip + rimRoll * 0.015f;

                    // Fluffy pear-shaped lower curl flare on sides & back
                    var lowerBell = SmoothRange(0.28f * Mathf.PI, 0.68f * Mathf.PI, theta) * (1f - frontOpen);
                    var waveFlute = (Mathf.Cos(phi * 10f + theta * 2.5f) * 0.018f + Mathf.Sin(theta * 7f) * 0.012f)
                                  * sinT * (1f - frontOpen * 0.7f);

                    var rx = (0.535f + 0.065f * lowerBell) * sinT + waveFlute;
                    var rz = ((sp >= 0f ? 0.545f : 0.495f) + 0.055f * lowerBell) * sinT + waveFlute;

                    // Tuck the bottom-most hem ring inward cleanly to close underside volume
                    var tuckScale = 1f - rimRoll * (1f - frontOpen) * 0.22f;
                    rx *= tuckScale;
                    rz *= tuckScale;

                    if (rimRoll > 0f && frontOpen < 0.5f)
                    {
                        y += Mathf.Cos(phi * 10f) * 0.014f * (1f - rimRoll);
                    }

                    var pos = new Vector3(cp * rx, y, sp * rz + 0.015f * (1f - frontOpen));
                    var ao = Mathf.Lerp(-0.14f, 0.08f, domeT) + waveFlute * 2.4f - rimRoll * 0.16f;
                    var role = rimRoll > 0.25f ? ChibiRole.HairDeep : ChibiRole.Hair;
                    acc.AddVertex(pos, Vector3.up, RoleUV(role), Vector2.zero, ao, 1f, 0.30f, rimRoll > 0.3f ? 0.4f : 0.96f);
                }
            }

            var stride = rings + 1;
            for (var s = 0; s < segs; s++)
            {
                for (var r = 0; r < rings; r++)
                {
                    var a = baseVert + s * stride + r;
                    var b = baseVert + (s + 1) * stride + r;
                    var c = a + 1;
                    var d = b + 1;
                    acc.AddQuadOutward(a, b, c, d, new Vector3(0f, 0.48f, 0.02f));
                }
            }

            // B. Sculpted 3D Bouncy Curl Clusters around the sides and back (草莓园丁蓬松短卷发团簇!)
            // Span azimuth strictly from -18 deg (outer right cheek) around +90 deg (back) to +198 deg (outer left cheek)
            const int lowerCount = 13;
            for (var i = 0; i < lowerCount; i++)
            {
                var frac = i / (float)(lowerCount - 1);
                var phi = Mathf.Lerp(-0.30f, Mathf.PI + 0.30f, frac);
                AddCurlLock(acc, phi, yTop: 0.44f, yBot: 0.065f, rBase: 0.485f, bulge: 0.078f, twistSign: (i % 2 == 0) ? 1f : -1f, ChibiRole.Hair);
            }

            const int midCount = 11;
            for (var i = 0; i < midCount; i++)
            {
                var frac = i / (float)(midCount - 1);
                var phi = Mathf.Lerp(-0.22f, Mathf.PI + 0.22f, frac);
                AddCurlLock(acc, phi, yTop: 0.68f, yBot: 0.27f, rBase: 0.485f, bulge: 0.068f, twistSign: (i % 2 == 0) ? -1f : 1f, ChibiRole.Hair);
            }

            // C. Center-Parted Sweeping Curtain Bangs (中分八字弧形卷刘海 — arches cleanly ABOVE eyebrows y=0.54!)
            for (var side = -1; side <= 1; side += 2)
            {
                // Primary curtain bang sweeping from center part (0, 0.89, -0.32) high over brow out to temple (±0.44, 0.48, -0.28)
                var mainPts = new[]
                {
                    new Vector3(side * 0.018f, 0.895f, -0.31f),
                    new Vector3(side * 0.115f, 0.845f, -0.425f),
                    new Vector3(side * 0.235f, 0.755f, -0.468f),
                    new Vector3(side * 0.355f, 0.645f, -0.425f),
                    new Vector3(side * 0.445f, 0.505f, -0.315f),
                    new Vector3(side * 0.480f, 0.375f, -0.205f)
                };
                var mainRadii = new[]
                {
                    new Vector2(0.062f, 0.038f),
                    new Vector2(0.088f, 0.044f),
                    new Vector2(0.092f, 0.044f),
                    new Vector2(0.084f, 0.042f),
                    new Vector2(0.072f, 0.038f),
                    new Vector2(0.030f, 0.022f)
                };
                acc.AddSweptLock(mainPts, mainRadii, new Vector3(0f, 0.55f, 0f), ChibiRole.Hair, hairSpec: 1f, outlineWeight: 0.72f);

                // Secondary upper crown volume wave blending bangs seamlessly into top center part
                var upperPts = new[]
                {
                    new Vector3(side * 0.02f,  0.925f, -0.15f),
                    new Vector3(side * 0.17f,  0.890f, -0.29f),
                    new Vector3(side * 0.33f,  0.795f, -0.34f),
                    new Vector3(side * 0.45f,  0.645f, -0.26f),
                    new Vector3(side * 0.50f,  0.495f, -0.14f)
                };
                var upperRadii = new[]
                {
                    new Vector2(0.082f, 0.046f),
                    new Vector2(0.098f, 0.048f),
                    new Vector2(0.098f, 0.046f),
                    new Vector2(0.082f, 0.042f),
                    new Vector2(0.040f, 0.026f)
                };
                acc.AddSweptLock(upperPts, upperRadii, new Vector3(0f, 0.55f, 0f), ChibiRole.Hair, hairSpec: 1f, outlineWeight: 0.72f);

                // Soft inner curtain wisp near the center part (stays strictly >= 0.67 so eyebrows at 0.54 are 100% visible!)
                var innerPts = new[]
                {
                    new Vector3(side * 0.022f, 0.865f, -0.36f),
                    new Vector3(side * 0.072f, 0.795f, -0.455f),
                    new Vector3(side * 0.140f, 0.730f, -0.478f),
                    new Vector3(side * 0.205f, 0.685f, -0.468f)
                };
                var innerRadii = new[]
                {
                    new Vector2(0.038f, 0.025f),
                    new Vector2(0.046f, 0.027f),
                    new Vector2(0.038f, 0.023f),
                    new Vector2(0.015f, 0.012f)
                };
                acc.AddSweptLock(innerPts, innerRadii, new Vector3(0f, 0.55f, 0f), ChibiRole.Hair, hairSpec: 0.9f, outlineWeight: 0.55f);
            }

            var mesh = acc.Build(recalculateNormals: true);
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        private static void AddCurlLock(
            MeshAccumulator acc, float phi, float yTop, float yBot, float rBase, float bulge, float twistSign, ChibiRole role)
        {
            const int steps = 7;
            var pts = new Vector3[steps];
            var radii = new Vector2[steps];
            for (var i = 0; i < steps; i++)
            {
                var t = i / (float)(steps - 1);
                var angle = phi + twistSign * Mathf.Sin(t * Mathf.PI * 1.4f) * 0.11f;
                // S-curve curl outward then tucking softly inward at the tip!
                var curlWave = Mathf.Sin(t * Mathf.PI) * bulge + Mathf.Sin(t * Mathf.PI * 2f) * (bulge * 0.28f);
                var r = rBase + curlWave - Mathf.Pow(t, 2.5f) * 0.04f;
                var y = Mathf.Lerp(yTop, yBot, t) + (t > 0.78f ? (t - 0.78f) * 0.08f : 0f);
                pts[i] = new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r + 0.02f);

                var w = Mathf.Sin(Mathf.Clamp01(t * 0.92f + 0.08f) * Mathf.PI);
                var rx = Mathf.Lerp(0.032f, 0.098f, w);
                var ry = Mathf.Lerp(0.024f, 0.068f, w);
                radii[i] = new Vector2(rx, ry);
            }
            acc.AddSweptLock(pts, radii, new Vector3(0f, 0.42f, 0.02f), role, hairSpec: 0.85f, outlineWeight: 0.88f);
        }

        // =====================================================================
        // 3. Bouncy Cheek-Framing Side Curls (Pivot at (±0.44, 0.52, -0.14) on Head)
        // =====================================================================
        private static Mesh BuildSideCurl(float side)
        {
            var acc = new MeshAccumulator(side < 0 ? "Xiaosu_SideCurlL" : "Xiaosu_SideCurlR");

            // Outer bouncy S-curl framing the cheek
            var pts1 = new[]
            {
                new Vector3(0f,           0.04f,  0.00f),
                new Vector3(side * 0.055f, -0.08f, -0.03f),
                new Vector3(side * 0.095f, -0.21f, -0.05f),
                new Vector3(side * 0.065f, -0.35f, -0.06f),
                new Vector3(side * 0.015f, -0.45f, -0.05f),
                new Vector3(side * 0.045f, -0.49f, -0.02f)
            };
            var rad1 = new[]
            {
                new Vector2(0.065f, 0.055f),
                new Vector2(0.088f, 0.068f),
                new Vector2(0.095f, 0.072f),
                new Vector2(0.086f, 0.064f),
                new Vector2(0.058f, 0.046f),
                new Vector2(0.024f, 0.020f)
            };
            acc.AddSweptLock(pts1, rad1, new Vector3(-side * 0.35f, -0.15f, 0.1f), ChibiRole.Hair, hairSpec: 0.9f, outlineWeight: 0.9f);

            // Inner soft curl tendril curling gently toward the jawline
            var pts2 = new[]
            {
                new Vector3(-side * 0.02f,  0.02f, -0.05f),
                new Vector3(side * 0.020f, -0.12f, -0.10f),
                new Vector3(side * 0.035f, -0.26f, -0.12f),
                new Vector3(-side * 0.015f, -0.38f, -0.12f),
                new Vector3(-side * 0.045f, -0.44f, -0.09f)
            };
            var rad2 = new[]
            {
                new Vector2(0.048f, 0.038f),
                new Vector2(0.066f, 0.048f),
                new Vector2(0.064f, 0.046f),
                new Vector2(0.045f, 0.034f),
                new Vector2(0.018f, 0.015f)
            };
            acc.AddSweptLock(pts2, rad2, new Vector3(-side * 0.35f, -0.15f, 0.1f), ChibiRole.Hair, hairSpec: 0.95f, outlineWeight: 0.82f);

            var mesh = acc.Build(recalculateNormals: true);
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        // =====================================================================
        // 4. Red-and-White Gingham Hair Bow (侧边红白格纹蝴蝶结)
        // =====================================================================
        private static Mesh BuildGinghamBow()
        {
            var acc = new MeshAccumulator("Xiaosu_GinghamBow");

            // Plump Left & Right Ribbon Loops with woven gingham UV2 coordinates (uv2.x > 1.5 triggers gingham!)
            for (var side = -1; side <= 1; side += 2)
            {
                const int segs = 16;
                const int rings = 14;
                var startV = acc.VertexCount;
                for (var s = 0; s <= segs; s++)
                {
                    var u = s / (float)segs;
                    var phi = u * Mathf.PI * 2f;
                    for (var r = 0; r <= rings; r++)
                    {
                        var t = r / (float)rings; // 0 = pinch at knot, 1 = outer loop fold
                        var x = side * Mathf.Lerp(0.018f, 0.175f, t);
                        var ribbonHalfHeight = Mathf.Lerp(0.026f, 0.086f, Mathf.Pow(Mathf.Sin(t * Mathf.PI * 0.82f + 0.15f), 0.75f));
                        var ribbonThick = Mathf.Lerp(0.018f, 0.038f, Mathf.Sin(t * Mathf.PI));
                        // Slight natural forward puff
                        var puffZ = -0.018f * Mathf.Sin(t * Mathf.PI);

                        var pos = new Vector3(
                            x,
                            Mathf.Sin(phi) * ribbonHalfHeight + t * 0.015f,
                            Mathf.Cos(phi) * ribbonThick + puffZ);

                        var ginghamUV = new Vector2(2.0f + t * 3.6f, 1.0f + (Mathf.Sin(phi) * 0.5f + 0.5f) * 2.4f);
                        var ao = Mathf.Lerp(-0.18f, 0.06f, t);
                        acc.AddVertex(pos, Vector3.back, RoleUV(ChibiRole.Berry), ginghamUV, ao, 0f, 0.25f, 0.85f);
                    }
                }
                var stride = rings + 1;
                for (var s = 0; s < segs; s++)
                {
                    for (var r = 0; r < rings; r++)
                    {
                        var a = startV + s * stride + r;
                        var b = startV + (s + 1) * stride + r;
                        var c = a + 1;
                        var d = b + 1;
                        acc.AddQuadOutward(a, b, c, d, new Vector3(side * 0.09f, 0.005f, -0.01f));
                    }
                }
                // Close outer loop end smoothly
                acc.CapRing(startV, segs, stride, ringOffset: rings, new Vector3(side * 0.22f, 0.015f, -0.01f));

                // Angled Ribbon Tails hanging over the outer curls (never clipping into forehead!)
                const int tailRings = 10;
                var tailBase = acc.VertexCount;
                for (var s = 0; s <= segs; s++)
                {
                    var phi = s / (float)segs * Mathf.PI * 2f;
                    for (var r = 0; r <= tailRings; r++)
                    {
                        var t = r / (float)tailRings;
                        var tx = 0.015f + side * 0.020f + t * (0.045f + side * 0.065f);
                        // Cute V-notch swallowtail cut at tip (t=1)
                        var vNotch = t > 0.82f ? (1f - Mathf.Abs(Mathf.Sin(phi))) * 0.018f * ((t - 0.82f) / 0.18f) : 0f;
                        var ty = -0.020f - t * 0.145f + vNotch;
                        var tz = -0.028f - Mathf.Sin(t * Mathf.PI) * 0.016f;

                        var halfW = Mathf.Lerp(0.030f, 0.044f, t);
                        var thick = Mathf.Lerp(0.013f, 0.007f, t);
                        var tiltAngle = side < 0 ? 12f : 38f;
                        var localOffset = Quaternion.Euler(0f, 0f, tiltAngle) * new Vector3(Mathf.Sin(phi) * halfW, 0f, Mathf.Cos(phi) * thick);
                        var pos = new Vector3(tx, ty, tz) + localOffset;

                        var ginghamUV = new Vector2(2.0f + (Mathf.Sin(phi) * 0.5f + 0.5f) * 1.8f, 1.0f + t * 3.8f);
                        acc.AddVertex(pos, Vector3.back, RoleUV(ChibiRole.Berry), ginghamUV, Mathf.Lerp(-0.12f, 0.04f, t), 0f, 0.2f, 0.8f);
                    }
                }
                var tStride = tailRings + 1;
                for (var s = 0; s < segs; s++)
                {
                    for (var r = 0; r < tailRings; r++)
                    {
                        var a = tailBase + s * tStride + r;
                        var b = tailBase + (s + 1) * tStride + r;
                        var c = a + 1;
                        var d = b + 1;
                        acc.AddQuadOutward(a, b, c, d, new Vector3(side * 0.07f, -0.09f, 0.02f));
                    }
                }
                acc.CapRing(tailBase, segs, tStride, ringOffset: tailRings, new Vector3(side * 0.15f, -0.19f, -0.02f));
            }

            // Plump Center Ribbon Knot
            acc.AddEllipsoid(
                center: new Vector3(0f, 0.004f, -0.024f),
                radii: new Vector3(0.038f, 0.046f, 0.034f),
                euler: Vector3.zero,
                segs: 16, rings: 12,
                role: ChibiRole.Berry, ao: 0.02f, hairSpec: 0f, rim: 0.25f, outlineWeight: 0.85f,
                ginghamScale: 2.2f);

            var mesh = acc.Build(recalculateNormals: true);
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        // =====================================================================
        // 5. Cream Blouse + Double-Button Pinafore Dress + Strawberry Pocket
        //    (torsoPivot at y = 0.38; local y = -0.13 .. +0.54 => model y = 0.25 .. 0.92)
        // =====================================================================
        private static Mesh BuildTorsoAndDress()
        {
            var acc = new MeshAccumulator("Xiaosu_TorsoDress");

            // A. Inner Cream Blouse Bodice (y = 0.18 .. 0.51)
            acc.AddLathe(
                segments: 36, rings: 12,
                eval: (phi, t) =>
                {
                    var y = Mathf.Lerp(0.18f, 0.51f, t);
                    var taper = Mathf.Lerp(0.195f, 0.145f, Mathf.Pow(t, 1.35f));
                    var shoulderBulge = Mathf.Sin(t * Mathf.PI) * 0.022f;
                    var rx = taper + shoulderBulge * 1.15f;
                    var rz = (taper + shoulderBulge) * 0.86f;
                    return new Vector3(Mathf.Cos(phi) * rx, y, Mathf.Sin(phi) * rz);
                },
                role: ChibiRole.Blouse,
                aoFunc: (_, t) => Mathf.Lerp(-0.08f, 0.04f, t),
                hairSpec: 0f, rim: 0.22f, outlineWeight: 0.85f,
                capBottom: false, capTop: true);

            // Two tiny cream shirt placket buttons on upper chest
            for (var i = 0; i < 2; i++)
            {
                var by = 0.435f - i * 0.045f;
                acc.AddEllipsoid(
                    new Vector3(0f, by, -0.172f),
                    new Vector3(0.015f, 0.015f, 0.010f),
                    Vector3.zero, 10, 6,
                    ChibiRole.Blouse, ao: -0.05f, hairSpec: 0f, rim: 0.1f, outlineWeight: 0.18f);
            }

            // B. Rounded Twin-Petal Peter-Pan Collar (米白双瓣圆润娃娃领!)
            acc.AddLathe(
                segments: 44, rings: 8,
                eval: (phi, t) =>
                {
                    // phi = -pi/2 is front center (-Z)! Create a cute V-split right at front center!
                    var frontDist = Mathf.Abs(Mathf.DeltaAngle(phi * Mathf.Rad2Deg, -90f)) / 180f; // 0 at front center, 1 at back
                    var petalWidth = SmoothRange(0.02f, 0.18f, frontDist);
                    var collarDrop = Mathf.Lerp(0.015f, 0.078f, t) * petalWidth;
                    var rInner = 0.132f;
                    var rOuter = rInner + Mathf.Lerp(0.0f, 0.105f, t) * (0.35f + 0.65f * petalWidth);
                    var y = 0.515f - collarDrop + Mathf.Sin(t * Mathf.PI) * 0.014f;
                    return new Vector3(Mathf.Cos(phi) * rOuter, y, Mathf.Sin(phi) * (rOuter * 0.92f));
                },
                role: ChibiRole.Blouse,
                aoFunc: (_, t) => Mathf.Lerp(-0.05f, 0.08f, t),
                hairSpec: 0f, rim: 0.25f, outlineWeight: 0.35f,
                capBottom: false, capTop: false,
                outwardCenterOverride: new Vector3(0f, 0.35f, 0f));

            // C. Gathered 14-Pleat A-Line Pinafore Skirt (y = -0.13 .. +0.18 => model y = 0.25 .. 0.56)
            const int skirtSegs = 84;
            const int skirtRings = 18;
            var skirtStart = acc.VertexCount;
            for (var s = 0; s <= skirtSegs; s++)
            {
                var phi = s / (float)skirtSegs * Mathf.PI * 2f;
                var pleatWave = Mathf.Cos(phi * 14f); // 14 soft gathered pleats!
                for (var r = 0; r <= skirtRings; r++)
                {
                    var t = r / (float)skirtRings; // 0 = hem, 1 = waist gather
                    var y = Mathf.Lerp(-0.13f, 0.175f, t);

                    // Graceful bell/A-line flare from waist to hem
                    var bell = Mathf.Pow(1f - t, 0.82f);
                    var pleatDepth = 0.018f * (0.35f + 0.65f * bell) * pleatWave;
                    var hemLip = t < 0.07f ? Mathf.Sin((1f - t / 0.07f) * Mathf.PI) * 0.008f : 0f;

                    var rx = Mathf.Lerp(0.205f, 0.435f, bell) + pleatDepth + hemLip;
                    var rz = Mathf.Lerp(0.180f, 0.375f, bell) + pleatDepth * 0.9f + hemLip;
                    // Subtle scalloped hem wave from the pleats
                    if (t < 0.2f) y -= pleatWave * 0.006f * (1f - t / 0.2f);

                    var pos = new Vector3(Mathf.Cos(phi) * rx, y, Mathf.Sin(phi) * rz);
                    // Bake soft cloth crease AO inside pleat valleys so pleats read even on flat ambient!
                    var ao = pleatWave * 0.14f + Mathf.Lerp(-0.04f, -0.10f, t);
                    acc.AddVertex(pos, Vector3.up, RoleUV(ChibiRole.Dress), Vector2.zero, ao, 0f, 0.28f, 0.95f);
                }
            }
            var sStride = skirtRings + 1;
            for (var s = 0; s < skirtSegs; s++)
            {
                for (var r = 0; r < skirtRings; r++)
                {
                    var a = skirtStart + s * sStride + r;
                    var b = skirtStart + (s + 1) * sStride + r;
                    var c = a + 1;
                    var d = b + 1;
                    acc.AddQuadOutward(a, b, c, d, new Vector3(0f, 0.05f, 0f));
                }
            }

            // Dark inner under-skirt cap at y = -0.125 so jumping/dangling never shows hollow interior
            acc.AddLathe(
                segments: 32, rings: 3,
                eval: (phi, t) =>
                {
                    var rx = Mathf.Lerp(0.02f, 0.415f, t);
                    var rz = Mathf.Lerp(0.02f, 0.355f, t);
                    var y = Mathf.Lerp(-0.08f, -0.126f, t);
                    return new Vector3(Mathf.Cos(phi) * rx, y, Mathf.Sin(phi) * rz);
                },
                role: ChibiRole.DressShade,
                aoFunc: (_, __) => -0.35f,
                hairSpec: 0f, rim: 0f, outlineWeight: 0.4f,
                capBottom: false, capTop: false,
                outwardCenterOverride: new Vector3(0f, 0.20f, 0f));

            // D. High-Waist Band (高腰束腰带 y = 0.165 .. 0.225)
            acc.AddLathe(
                segments: 40, rings: 5,
                eval: (phi, t) =>
                {
                    var y = Mathf.Lerp(0.165f, 0.225f, t);
                    var bulge = Mathf.Sin(t * Mathf.PI) * 0.010f;
                    var rx = 0.212f + bulge;
                    var rz = 0.186f + bulge;
                    return new Vector3(Mathf.Cos(phi) * rx, y, Mathf.Sin(phi) * rz);
                },
                role: ChibiRole.Dress,
                aoFunc: (_, t) => (t < 0.15f || t > 0.85f) ? -0.18f : 0.04f,
                hairSpec: 0f, rim: 0.22f, outlineWeight: 0.85f,
                capBottom: false, capTop: false);

            // E. Front Square Pinafore Bib (胸前背带方兜)
            AddCurvedBib(acc);

            // F. Shoulder Straps + Back X-Cross Straps + Dual Round Mustard Buttons (双扣背带 + 背面交叉背带!)
            for (var side = -1; side <= 1; side += 2)
            {
                var strapPts = new[]
                {
                    new Vector3(side * 0.112f, 0.355f, -0.182f), // front bib top
                    new Vector3(side * 0.124f, 0.445f, -0.156f), // upper chest
                    new Vector3(side * 0.135f, 0.512f, -0.055f), // front shoulder
                    new Vector3(side * 0.130f, 0.516f,  0.045f), // top shoulder
                    new Vector3(side * 0.055f, 0.425f,  0.160f), // crossing toward center back!
                    new Vector3(0f,            0.345f,  0.180f + (side > 0 ? 0.006f : 0f)), // X intersection
                    new Vector3(-side * 0.098f, 0.215f, 0.184f)  // opposite back waist!
                };
                var strapRadii = new Vector2[strapPts.Length];
                for (var i = 0; i < strapRadii.Length; i++) strapRadii[i] = new Vector2(0.032f, 0.012f);
                acc.AddSweptLock(strapPts, strapRadii, new Vector3(0f, 0.36f, 0f), ChibiRole.Dress, hairSpec: 0f, outlineWeight: 0.72f);

                // Mustard-ochre round button on front bib corner
                acc.AddEllipsoid(
                    center: new Vector3(side * 0.110f, 0.342f, -0.200f),
                    radii: new Vector3(0.030f, 0.030f, 0.014f),
                    euler: new Vector3(8f, side * -12f, 0f),
                    segs: 16, rings: 8,
                    role: ChibiRole.Button, ao: 0.06f, hairSpec: 0f, rim: 0.3f, outlineWeight: 0.75f);
            }

            // G. Signature Plump Strawberry Patch Pocket + 5-Leaf Calyx on Viewer-Right Skirt!
            AddStrawberryPocket(acc);

            var mesh = acc.Build(recalculateNormals: true);
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        private static void AddCurvedBib(MeshAccumulator acc)
        {
            const int cols = 14;
            const int rows = 8;
            var start = acc.VertexCount;
            for (var ix = 0; ix <= cols; ix++)
            {
                var ux = ix / (float)cols; // 0..1
                var x = Mathf.Lerp(-0.145f, 0.145f, ux);
                var ang = x / 0.215f;
                for (var iy = 0; iy <= rows; iy++)
                {
                    var uy = iy / (float)rows; // 0..1
                    var y = Mathf.Lerp(0.215f, 0.372f, uy);
                    var baseRz = Mathf.Lerp(0.186f, 0.168f, uy);
                    // Wrap smoothly over the front chest cylinder
                    var puff = Mathf.Sin(ux * Mathf.PI) * Mathf.Sin(uy * Mathf.PI) * 0.012f;
                    var z = -Mathf.Cos(ang) * (baseRz + 0.016f + puff);
                    var cx = Mathf.Sin(ang) * (baseRz + 0.016f + puff) * 1.12f;
                    acc.AddVertex(new Vector3(cx, y, z), Vector3.back, RoleUV(ChibiRole.Dress), Vector2.zero, 0.03f, 0f, 0.25f, 0.78f);

                    // Back face tucked slightly inward so bib has crisp cloth thickness!
                    var zIn = -Mathf.Cos(ang) * (baseRz + 0.002f);
                    var cxIn = Mathf.Sin(ang) * (baseRz + 0.002f) * 1.12f;
                    acc.AddVertex(new Vector3(cxIn, y, zIn), Vector3.forward, RoleUV(ChibiRole.DressShade), Vector2.zero, -0.15f, 0f, 0f, 0.5f);
                }
            }
            var rowStride = (rows + 1) * 2;
            var center = new Vector3(0f, 0.29f, 0f);
            for (var ix = 0; ix < cols; ix++)
            {
                for (var iy = 0; iy < rows; iy++)
                {
                    var a = start + ix * rowStride + iy * 2;
                    var b = start + (ix + 1) * rowStride + iy * 2;
                    var c = a + 2;
                    var d = b + 2;
                    acc.AddQuadOutward(a, b, c, d, center);
                }
            }
            // Top & side bevel edges of the bib
            for (var ix = 0; ix < cols; ix++)
            {
                var topA = start + ix * rowStride + rows * 2;
                var topB = start + (ix + 1) * rowStride + rows * 2;
                acc.AddQuadOutward(topA, topB, topA + 1, topB + 1, new Vector3(0f, 0.20f, 0f));
            }
            for (var iy = 0; iy < rows; iy++)
            {
                var leftA = start + iy * 2;
                acc.AddQuadOutward(leftA, leftA + 1, leftA + 2, leftA + 3, new Vector3(0.05f, 0.29f, 0f));
                var rightA = start + cols * rowStride + iy * 2;
                acc.AddQuadOutward(rightA, rightA + 1, rightA + 2, rightA + 3, new Vector3(-0.05f, 0.29f, 0f));
            }
        }

        private static void AddStrawberryPocket(MeshAccumulator acc)
        {
            // Placed on viewer-right (+X) front of the pleated skirt, rotated to conform to skirt slope!
            var pocketCenter = new Vector3(0.165f, 0.015f, -0.295f);
            var pocketRot = Quaternion.Euler(-22f, -26f, -6f);

            // 1. Plump Strawberry Body (uv2 = (-2.0 + sx, sy) triggers golden seeds in shader!)
            const int segs = 22;
            const int rings = 14;
            var baseV = acc.VertexCount;
            for (var s = 0; s <= segs; s++)
            {
                var phi = s / (float)segs * Mathf.PI * 2f;
                var cp = Mathf.Cos(phi);
                var sp = Mathf.Sin(phi);
                for (var r = 0; r <= rings; r++)
                {
                    var t = r / (float)rings; // 0 = pointed berry tip at bottom, 1 = rounded berry top
                    var y = Mathf.Lerp(-0.088f, 0.072f, t);
                    // Classic plump strawberry profile: wide rounded upper shoulders, tapering to cute tip!
                    var profile = Mathf.Pow(Mathf.Sin(Mathf.Clamp01(t * 0.94f + 0.04f) * Mathf.PI), 0.62f) * (0.55f + 0.58f * t);
                    var rx = 0.076f * profile;
                    var rz = (sp < 0f ? 0.036f : 0.022f) * profile;

                    var localP = new Vector3(cp * rx, y, sp * rz);
                    var worldP = pocketCenter + pocketRot * localP;

                    // Front hemisphere gets seed UV2 (-2.0 + [-0.5..0.5]); back gets 0
                    var seedUV = sp < -0.15f
                        ? new Vector2(-2.0f + Mathf.Clamp(localP.x / 0.14f, -0.48f, 0.48f), Mathf.Clamp(localP.y / 0.16f, -0.48f, 0.48f))
                        : Vector2.zero;

                    acc.AddVertex(worldP, Vector3.back, RoleUV(ChibiRole.Berry), seedUV, 0.04f, 0f, 0.25f, 0.82f);
                }
            }
            var stride = rings + 1;
            for (var s = 0; s < segs; s++)
            {
                for (var r = 0; r < rings; r++)
                {
                    var a = baseV + s * stride + r;
                    var b = baseV + (s + 1) * stride + r;
                    var c = a + 1;
                    var d = b + 1;
                    acc.AddQuadOutward(a, b, c, d, pocketCenter + pocketRot * new Vector3(0f, 0f, 0.01f));
                }
            }

            // 2. Five-Leaf Green Strawberry Calyx + Tiny Stem at top of berry!
            for (var i = 0; i < 5; i++)
            {
                var frac = (i / 4f) * 2f - 1f; // -1 .. +1 fan across berry crown
                var leafAngle = frac * 56f;
                var leafRot = pocketRot * Quaternion.Euler(10f, 0f, leafAngle);
                var leafOrigin = pocketCenter + pocketRot * new Vector3(frac * 0.016f, 0.068f, -0.016f);
                var pts = new[]
                {
                    leafOrigin,
                    leafOrigin + leafRot * new Vector3(0f, -0.016f, -0.012f),
                    leafOrigin + leafRot * new Vector3(0f, -0.038f, -0.016f),
                    leafOrigin + leafRot * new Vector3(0f, -0.054f, -0.012f)
                };
                var radii = new[]
                {
                    new Vector2(0.014f, 0.008f),
                    new Vector2(0.024f, 0.009f),
                    new Vector2(0.018f, 0.008f),
                    new Vector2(0.005f, 0.004f)
                };
                acc.AddSweptLock(pts, radii, pocketCenter, ChibiRole.Leaf, hairSpec: 0f, outlineWeight: 0.68f);
            }
            // Tiny green stem
            acc.AddEllipsoid(
                pocketCenter + pocketRot * new Vector3(0f, 0.082f, -0.012f),
                new Vector3(0.010f, 0.022f, 0.010f),
                pocketRot.eulerAngles + new Vector3(0f, 0f, -12f),
                10, 6, ChibiRole.Leaf, ao: 0.05f, hairSpec: 0f, rim: 0.2f, outlineWeight: 0.65f);
        }

        // =====================================================================
        // 6. Cream Puff Sleeve + Ruffled Cuff + Chibi Forearm & Plump Hand
        //    (Shoulder pivot at (±0.235, 0.45, 0) in torsoPivot)
        // =====================================================================
        private static Mesh BuildArm(float side)
        {
            var acc = new MeshAccumulator(side < 0 ? "Xiaosu_ArmL" : "Xiaosu_ArmR");

            // A. Voluminous Gathered Lantern Puff Sleeve + Ruffled Frill Cuff (y = +0.035 .. -0.155)
            const int puffSegs = 28;
            const int puffRings = 12;
            var puffStart = acc.VertexCount;
            for (var s = 0; s <= puffSegs; s++)
            {
                var phi = s / (float)puffSegs * Mathf.PI * 2f;
                var gather = Mathf.Cos(phi * 9f);
                for (var r = 0; r <= puffRings; r++)
                {
                    var t = r / (float)puffRings; // 0 = ruffled bottom cuff (-0.155), 1 = top shoulder cap (+0.035)
                    var y = Mathf.Lerp(-0.155f, 0.035f, t);

                    float rad;
                    if (t < 0.16f)
                    {
                        // Cute flared ruffled elastic cuff!
                        var cuffFlare = 1f - t / 0.16f;
                        rad = Mathf.Lerp(0.068f, 0.088f, cuffFlare) + gather * 0.008f * cuffFlare;
                    }
                    else
                    {
                        // Lantern puff volume
                        var u = (t - 0.16f) / 0.84f;
                        rad = 0.068f + 0.046f * Mathf.Sin(u * Mathf.PI * 0.92f + 0.08f) + gather * 0.006f * Mathf.Sin(u * Mathf.PI);
                        if (t > 0.88f) rad *= Mathf.Cos((t - 0.88f) / 0.12f * Mathf.PI * 0.46f);
                    }

                    var pos = new Vector3(Mathf.Cos(phi) * rad + side * 0.012f * Mathf.Sin(t * Mathf.PI), y, Mathf.Sin(phi) * (rad * 0.94f));
                    var ao = gather * 0.08f + (t > 0.14f && t < 0.22f ? -0.16f : 0.02f);
                    acc.AddVertex(pos, Vector3.up, RoleUV(ChibiRole.Blouse), Vector2.zero, ao, 0f, 0.25f, 0.88f);
                }
            }
            var pStride = puffRings + 1;
            for (var s = 0; s < puffSegs; s++)
            {
                for (var r = 0; r < puffRings; r++)
                {
                    var a = puffStart + s * pStride + r;
                    var b = puffStart + (s + 1) * pStride + r;
                    var c = a + 1;
                    var d = b + 1;
                    acc.AddQuadOutward(a, b, c, d, new Vector3(0f, -0.06f, 0f));
                }
            }
            acc.CapRing(puffStart, puffSegs, pStride, ringOffset: puffRings, new Vector3(0f, 0.08f, 0f));

            // B. Slender Chibi Forearm + Cute Plump Hand (y = -0.365 .. -0.140)
            acc.AddLathe(
                segments: 20, rings: 12,
                eval: (phi, t) =>
                {
                    // t=0 is hand fingertips (-0.365), t=1 is upper forearm tucked inside cuff (-0.140)
                    var y = Mathf.Lerp(-0.365f, -0.140f, t);
                    float rx, rz;
                    if (t < 0.34f)
                    {
                        // Plump rounded chibi hand palm
                        var ht = t / 0.34f;
                        var palmProfile = Mathf.Sin(Mathf.Clamp01(ht * 0.88f + 0.08f) * Mathf.PI);
                        rx = Mathf.Lerp(0.018f, 0.056f, palmProfile);
                        rz = Mathf.Lerp(0.016f, 0.044f, palmProfile);
                    }
                    else
                    {
                        // Smooth forearm tapering cleanly to wrist at t=0.34
                        var ft = (t - 0.34f) / 0.66f;
                        var r = Mathf.Lerp(0.042f, 0.054f, ft);
                        rx = r;
                        rz = r * 0.95f;
                    }
                    return new Vector3(Mathf.Cos(phi) * rx, y, Mathf.Sin(phi) * rz);
                },
                role: ChibiRole.Skin,
                aoFunc: (_, t) => t > 0.85f ? -0.16f : 0.02f,
                hairSpec: 0f, rim: 0.25f, outlineWeight: 0.82f,
                capBottom: true, capTop: false);

            // Cute Chibi Thumb Nub on the inner-front side of the hand!
            acc.AddEllipsoid(
                center: new Vector3(-side * 0.042f, -0.312f, -0.022f),
                radii: new Vector3(0.020f, 0.028f, 0.018f),
                euler: new Vector3(18f, 0f, side * 32f),
                segs: 12, rings: 8,
                role: ChibiRole.Skin, ao: 0.02f, hairSpec: 0f, rim: 0.2f, outlineWeight: 0.72f);

            var mesh = acc.Build(recalculateNormals: true);
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        // =====================================================================
        // 7. Chibi Leg + Ruffled Crew Sock + Brown Mary-Jane Buckle Shoe
        //    (Hip pivot at (±0.115, 0.38, 0); shoe sole touches local y = -0.380 => model y = 0.00!)
        // =====================================================================
        private static Mesh BuildLeg(float side)
        {
            var acc = new MeshAccumulator(side < 0 ? "Xiaosu_LegL" : "Xiaosu_LegR");

            // A. Bare Chibi Knee & Upper Calf (y = -0.205 .. +0.04)
            acc.AddLathe(
                segments: 22, rings: 8,
                eval: (phi, t) =>
                {
                    var y = Mathf.Lerp(-0.205f, 0.04f, t);
                    var r = Mathf.Lerp(0.062f, 0.082f, t) + Mathf.Sin(t * Mathf.PI) * 0.006f;
                    return new Vector3(Mathf.Cos(phi) * r, y, Mathf.Sin(phi) * (r * 0.96f));
                },
                role: ChibiRole.Skin,
                aoFunc: (_, t) => t > 0.75f ? -0.18f : 0.02f,
                hairSpec: 0f, rim: 0.22f, outlineWeight: 0.85f,
                capBottom: false, capTop: true);

            // B. Cream Ribbed Crew Sock + Scalloped Frill Cuff (荷叶边中筒袜 y = -0.315 .. -0.185)
            const int sockSegs = 28;
            const int sockRings = 9;
            var sockBase = acc.VertexCount;
            for (var s = 0; s <= sockSegs; s++)
            {
                var phi = s / (float)sockSegs * Mathf.PI * 2f;
                var scallop = Mathf.Cos(phi * 10f);
                var rib = Mathf.Cos(phi * 16f);
                for (var r = 0; r <= sockRings; r++)
                {
                    var t = r / (float)sockRings; // 0 = ankle inside shoe (-0.315), 1 = frill cuff (-0.185)
                    var y = Mathf.Lerp(-0.315f, -0.185f, t);
                    var frill = t > 0.76f ? (t - 0.76f) / 0.24f : 0f;
                    if (t > 0.88f) y += scallop * 0.006f * frill;
                    var rad = Mathf.Lerp(0.058f, 0.066f, t) + frill * (0.016f + scallop * 0.006f) + rib * 0.002f * (1f - frill);
                    var ao = rib * 0.05f + (t > 0.70f && t < 0.80f ? -0.12f : 0.02f);
                    acc.AddVertex(new Vector3(Mathf.Cos(phi) * rad, y, Mathf.Sin(phi) * rad), Vector3.up, RoleUV(ChibiRole.Blouse), Vector2.zero, ao, 0f, 0.2f, 0.82f);
                }
            }
            var kStride = sockRings + 1;
            for (var s = 0; s < sockSegs; s++)
            {
                for (var r = 0; r < sockRings; r++)
                {
                    var a = sockBase + s * kStride + r;
                    var b = sockBase + (s + 1) * kStride + r;
                    var c = a + 1;
                    var d = b + 1;
                    acc.AddQuadOutward(a, b, c, d, new Vector3(0f, -0.25f, 0f));
                }
            }
            acc.CapRing(sockBase, sockSegs, kStride, ringOffset: sockRings, new Vector3(0f, -0.14f, 0f));

            // C. Cream Sock Instep Dome inside the open Mary-Jane shoe cutout!
            acc.AddEllipsoid(
                center: new Vector3(0f, -0.328f, -0.028f),
                radii: new Vector3(0.068f, 0.038f, 0.095f),
                euler: new Vector3(12f, 0f, 0f),
                segs: 18, rings: 8,
                role: ChibiRole.Blouse, ao: -0.04f, hairSpec: 0f, rim: 0.15f, outlineWeight: 0.5f);

            // D. Brown Mary-Jane Shoe Body + Darker Sole Welt (bottom strictly at y = -0.380!)
            const int shoeSegs = 28;
            const int shoeRings = 10;
            var shoeStart = acc.VertexCount;
            for (var s = 0; s <= shoeSegs; s++)
            {
                var phi = s / (float)shoeSegs * Mathf.PI * 2f;
                var cp = Mathf.Cos(phi);
                var sp = Mathf.Sin(phi); // sp < 0 is toe (-Z), sp > 0 is heel (+Z)

                // Open Mary-Jane instep cutout on the upper-middle front (-0.82 < sp < -0.10)
                var cutout = Mathf.Exp(-Mathf.Pow((sp + 0.42f) / 0.34f, 2f));

                for (var r = 0; r <= shoeRings; r++)
                {
                    var t = r / (float)shoeRings; // 0 = flat sole (-0.380), 1 = upper shoe rim
                    var maxH = Mathf.Lerp(0.088f, 0.052f, cutout);
                    var y = -0.380f + maxH * Mathf.Pow(t, 0.85f);

                    var profile = t < 0.22f
                        ? 1.03f // crisp sole welt rim
                        : Mathf.Lerp(1.0f, 0.78f + 0.12f * cutout, (t - 0.22f) / 0.78f);

                    var rx = 0.086f * profile;
                    var zFront = 0.162f * profile;
                    var zBack = 0.092f * profile;
                    var z = (sp < 0f ? sp * zFront : sp * zBack) - 0.022f * (1f - t * 0.4f);

                    var role = t < 0.23f ? ChibiRole.ShoeSole : ChibiRole.Shoe;
                    var ao = t < 0.23f ? -0.15f : Mathf.Lerp(-0.04f, 0.08f, t);
                    acc.AddVertex(new Vector3(cp * rx, y, z), Vector3.up, RoleUV(role), Vector2.zero, ao, 0.25f, 0.32f, 0.90f);
                }
            }
            var shStride = shoeRings + 1;
            var shoeCenter = new Vector3(0f, -0.34f, -0.03f);
            for (var s = 0; s < shoeSegs; s++)
            {
                for (var r = 0; r < shoeRings; r++)
                {
                    var a = shoeStart + s * shStride + r;
                    var b = shoeStart + (s + 1) * shStride + r;
                    var c = a + 1;
                    var d = b + 1;
                    acc.AddQuadOutward(a, b, c, d, shoeCenter);
                }
            }
            // Cap flat sole bottom & shoe toe/rim
            acc.CapRing(shoeStart, shoeSegs, shStride, ringOffset: 0, new Vector3(0f, -0.45f, -0.03f));
            acc.CapRing(shoeStart, shoeSegs, shStride, ringOffset: shoeRings, new Vector3(0f, -0.25f, -0.03f));

            // E. Mary-Jane Instep Arch Strap + Tiny Gold Outer Buckle!
            var strapPts = new[]
            {
                new Vector3(-0.078f, -0.335f, -0.042f),
                new Vector3(-0.052f, -0.305f, -0.048f),
                new Vector3( 0.000f, -0.296f, -0.052f),
                new Vector3( 0.052f, -0.305f, -0.048f),
                new Vector3( 0.078f, -0.335f, -0.042f)
            };
            var strapRadii = new[]
            {
                new Vector2(0.015f, 0.008f),
                new Vector2(0.016f, 0.009f),
                new Vector2(0.017f, 0.009f),
                new Vector2(0.016f, 0.009f),
                new Vector2(0.015f, 0.008f)
            };
            acc.AddSweptLock(strapPts, strapRadii, shoeCenter, ChibiRole.Shoe, hairSpec: 0.2f, outlineWeight: 0.68f);

            // Gold buckle on outer side of shoe
            acc.AddEllipsoid(
                center: new Vector3(side * 0.074f, -0.318f, -0.046f),
                radii: new Vector3(0.010f, 0.016f, 0.014f),
                euler: new Vector3(0f, 0f, side * -18f),
                segs: 10, rings: 6,
                role: ChibiRole.Button, ao: 0.08f, hairSpec: 0f, rim: 0.3f, outlineWeight: 0.6f);

            var mesh = acc.Build(recalculateNormals: true);
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        // =====================================================================
        // 8. Cozy Stitched Pocket Notebook + Leaf Bookmark (read_notebook prop)
        // =====================================================================
        private static Mesh BuildNotebook()
        {
            var acc = new MeshAccumulator("Xiaosu_Notebook");

            // Left & right open notebook covers angled slightly like an open study journal!
            for (var side = -1; side <= 1; side += 2)
            {
                var rot = Quaternion.Euler(0f, side * -16f, 0f);
                var coverOffset = rot * new Vector3(side * 0.092f, 0f, 0f);
                acc.AddRoundedBox(coverOffset, new Vector3(0.094f, 0.128f, 0.012f), rot, ChibiRole.NotebookCover, ao: 0f, outlineWeight: 0.8f);

                var pageOffset = rot * new Vector3(side * 0.088f, 0.003f, -0.010f);
                acc.AddRoundedBox(pageOffset, new Vector3(0.084f, 0.118f, 0.010f), rot, ChibiRole.NotebookPage, ao: 0.05f, outlineWeight: 0.55f);
            }

            // Center stitched spine
            acc.AddRoundedBox(new Vector3(0f, 0f, 0.016f), new Vector3(0.018f, 0.130f, 0.016f), Quaternion.identity, ChibiRole.NotebookCover, ao: -0.12f, outlineWeight: 0.75f);

            // Cute dangling green leaf bookmark ribbon
            acc.AddEllipsoid(
                new Vector3(0.02f, -0.145f, -0.01f),
                new Vector3(0.020f, 0.032f, 0.008f),
                new Vector3(0f, 0f, 14f), 10, 6,
                ChibiRole.Leaf, ao: 0.04f, hairSpec: 0f, rim: 0.2f, outlineWeight: 0.65f);

            var mesh = acc.Build(recalculateNormals: true);
            ApplySmoothOutlineTangents(mesh, acc.OutlineWeights);
            return mesh;
        }

        // =====================================================================
        // Helpers: Gap-Free Smooth Outline Tangents & Mesh Accumulator
        // =====================================================================
        private static Vector2 RoleUV(ChibiRole role) =>
            new Vector2(ChibiSharedResources.RoleU(role), 0.125f);

        private static float SmoothRange(float edge0, float edge1, float x)
        {
            var t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void ApplySmoothOutlineTangents(Mesh mesh, List<float> weights)
        {
            var verts = mesh.vertices;
            var norms = mesh.normals;
            var count = verts.Length;
            var buckets = new Dictionary<Vector3Int, Vector3>(count);

            for (var i = 0; i < count; i++)
            {
                var key = Quantize(verts[i]);
                buckets.TryGetValue(key, out var sum);
                buckets[key] = sum + norms[i];
            }

            var tangents = new Vector4[count];
            for (var i = 0; i < count; i++)
            {
                var sum = buckets[Quantize(verts[i])];
                var dir = sum.sqrMagnitude > 1e-6f ? sum.normalized : norms[i];
                var w = i < weights.Count ? weights[i] : 1f;
                tangents[i] = new Vector4(dir.x, dir.y, dir.z, w);
            }
            mesh.tangents = tangents;
        }

        private static Vector3Int Quantize(Vector3 v) =>
            new Vector3Int(
                Mathf.RoundToInt(v.x * 2500f),
                Mathf.RoundToInt(v.y * 2500f),
                Mathf.RoundToInt(v.z * 2500f));

        private sealed class MeshAccumulator
        {
            private readonly string name;
            private readonly List<Vector3> vertices = new List<Vector3>(512);
            private readonly List<Vector3> normals = new List<Vector3>(512);
            private readonly List<Vector2> uvs = new List<Vector2>(512);
            private readonly List<Vector2> uv2s = new List<Vector2>(512);
            private readonly List<Color32> colors = new List<Color32>(512);
            private readonly List<int> triangles = new List<int>(1536);
            public readonly List<float> OutlineWeights = new List<float>(512);

            public int VertexCount => vertices.Count;

            public MeshAccumulator(string name) => this.name = name;

            public int AddVertex(
                Vector3 pos, Vector3 normal, Vector2 uv, Vector2 uv2,
                float aoBias, float hairSpec, float rim, float outlineWeight)
            {
                var idx = vertices.Count;
                vertices.Add(pos);
                normals.Add(normal);
                uvs.Add(uv);
                uv2s.Add(uv2);
                var r = (byte)Mathf.Clamp(Mathf.RoundToInt((0.5f + aoBias) * 255f), 0, 255);
                var g = (byte)Mathf.Clamp(Mathf.RoundToInt(hairSpec * 255f), 0, 255);
                var b = (byte)Mathf.Clamp(Mathf.RoundToInt(rim * 255f), 0, 255);
                var a = (byte)Mathf.Clamp(Mathf.RoundToInt(outlineWeight * 255f), 0, 255);
                colors.Add(new Color32(r, g, b, a));
                OutlineWeights.Add(outlineWeight);
                return idx;
            }

            public void AddTriOutward(int i0, int i1, int i2, Vector3 interiorPoint)
            {
                var v0 = vertices[i0];
                var v1 = vertices[i1];
                var v2 = vertices[i2];
                var n = Vector3.Cross(v1 - v0, v2 - v0);
                if (n.sqrMagnitude < 1e-12f) return;
                var centroid = (v0 + v1 + v2) * (1f / 3f);
                if (Vector3.Dot(n, centroid - interiorPoint) >= 0f)
                {
                    triangles.Add(i0);
                    triangles.Add(i1);
                    triangles.Add(i2);
                }
                else
                {
                    triangles.Add(i0);
                    triangles.Add(i2);
                    triangles.Add(i1);
                }
            }

            public void AddQuadOutward(int a, int b, int c, int d, Vector3 interiorPoint)
            {
                AddTriOutward(a, c, b, interiorPoint);
                AddTriOutward(b, c, d, interiorPoint);
            }

            public void CapRing(int startVert, int segs, int stride, int ringOffset, Vector3 targetPoleTip)
            {
                // Average ring center as cap pole, using interior reference along opposite side of targetPoleTip
                var avg = Vector3.zero;
                for (var s = 0; s < segs; s++) avg += vertices[startVert + s * stride + ringOffset];
                avg /= segs;

                var refSample = vertices[startVert + ringOffset];
                var interior = avg - (targetPoleTip - avg);
                var uv = uvs[startVert + ringOffset];
                var uv2 = uv2s[startVert + ringOffset];
                var col = colors[startVert + ringOffset];
                var ow = OutlineWeights[startVert + ringOffset];

                var centerIdx = vertices.Count;
                vertices.Add(avg);
                normals.Add((targetPoleTip - avg).normalized);
                uvs.Add(uv);
                uv2s.Add(uv2);
                colors.Add(col);
                OutlineWeights.Add(ow);

                for (var s = 0; s < segs; s++)
                {
                    var v0 = startVert + s * stride + ringOffset;
                    var v1 = startVert + (s + 1) * stride + ringOffset;
                    AddTriOutward(centerIdx, v0, v1, interior);
                }
            }

            public void AddLathe(
                int segments, int rings,
                Func<float, float, Vector3> eval,
                ChibiRole role,
                Func<float, float, float> aoFunc,
                float hairSpec, float rim, float outlineWeight,
                bool capBottom, bool capTop,
                Vector3? outwardCenterOverride = null)
            {
                var start = vertices.Count;
                var uv = RoleUV(role);
                for (var s = 0; s <= segments; s++)
                {
                    var phi = s / (float)segments * Mathf.PI * 2f;
                    for (var r = 0; r <= rings; r++)
                    {
                        var t = r / (float)rings;
                        var pos = eval(phi, t);
                        var ao = aoFunc != null ? aoFunc(phi, t) : 0f;
                        AddVertex(pos, Vector3.up, uv, Vector2.zero, ao, hairSpec, rim, outlineWeight);
                    }
                }
                var stride = rings + 1;
                for (var s = 0; s < segments; s++)
                {
                    for (var r = 0; r < rings; r++)
                    {
                        var a = start + s * stride + r;
                        var b = start + (s + 1) * stride + r;
                        var c = a + 1;
                        var d = b + 1;
                        var midY = 0.5f * (vertices[a].y + vertices[c].y);
                        var center = outwardCenterOverride ?? new Vector3(0f, midY, 0f);
                        AddQuadOutward(a, b, c, d, center);
                    }
                }
                if (capBottom)
                {
                    var y0 = vertices[start].y;
                    CapRing(start, segments, stride, 0, new Vector3(0f, y0 - 0.1f, 0f));
                }
                if (capTop)
                {
                    var y1 = vertices[start + rings].y;
                    CapRing(start, segments, stride, rings, new Vector3(0f, y1 + 0.1f, 0f));
                }
            }

            public void AddEllipsoid(
                Vector3 center, Vector3 radii, Vector3 euler,
                int segs, int rings,
                ChibiRole role, float ao, float hairSpec, float rim, float outlineWeight,
                float ginghamScale = 0f)
            {
                var rot = Quaternion.Euler(euler);
                var start = vertices.Count;
                var uv = RoleUV(role);

                for (var s = 0; s <= segs; s++)
                {
                    var u = s / (float)segs;
                    var phi = u * Mathf.PI * 2f;
                    for (var r = 0; r <= rings; r++)
                    {
                        var v = r / (float)rings;
                        var theta = v * Mathf.PI;
                        var sinT = Mathf.Sin(theta);
                        var local = new Vector3(
                            Mathf.Cos(phi) * sinT * radii.x,
                            -Mathf.Cos(theta) * radii.y,
                            Mathf.Sin(phi) * sinT * radii.z);
                        var pos = center + rot * local;
                        var uv2 = ginghamScale > 0f
                            ? new Vector2(2.0f + u * ginghamScale, 1.0f + v * ginghamScale)
                            : Vector2.zero;
                        AddVertex(pos, Vector3.up, uv, uv2, ao, hairSpec, rim, outlineWeight);
                    }
                }
                var stride = rings + 1;
                for (var s = 0; s < segs; s++)
                {
                    for (var r = 0; r < rings; r++)
                    {
                        var a = start + s * stride + r;
                        var b = start + (s + 1) * stride + r;
                        var c = a + 1;
                        var d = b + 1;
                        AddQuadOutward(a, b, c, d, center);
                    }
                }
            }

            /// <summary>
            /// Sweeps a smooth Catmull-Rom / polyline tube with elliptical cross-section (width, thickness)
            /// oriented relative to head/body center so hair locks and straps lie flat against the surface.
            /// </summary>
            public void AddSweptLock(
                Vector3[] controlPts, Vector2[] controlRadii, Vector3 surfaceCenter,
                ChibiRole role, float hairSpec, float outlineWeight)
            {
                const int subSteps = 3;
                const int ringSegs = 12;
                var sampleCount = (controlPts.Length - 1) * subSteps + 1;
                var spine = new Vector3[sampleCount];
                var radii = new Vector2[sampleCount];

                for (var i = 0; i < sampleCount; i++)
                {
                    var f = i / (float)(sampleCount - 1) * (controlPts.Length - 1);
                    var idx = Mathf.Min(controlPts.Length - 2, Mathf.FloorToInt(f));
                    var lt = f - idx;
                    var p0 = controlPts[Mathf.Max(0, idx - 1)];
                    var p1 = controlPts[idx];
                    var p2 = controlPts[idx + 1];
                    var p3 = controlPts[Mathf.Min(controlPts.Length - 1, idx + 2)];
                    spine[i] = CatmullRom(p0, p1, p2, p3, lt);
                    radii[i] = Vector2.Lerp(controlRadii[idx], controlRadii[idx + 1], lt);
                }

                var start = vertices.Count;
                var uv = RoleUV(role);
                for (var s = 0; s <= ringSegs; s++)
                {
                    var phi = s / (float)ringSegs * Mathf.PI * 2f;
                    var cp = Mathf.Cos(phi);
                    var sp = Mathf.Sin(phi);
                    for (var i = 0; i < sampleCount; i++)
                    {
                        var prev = spine[Mathf.Max(0, i - 1)];
                        var next = spine[Mathf.Min(sampleCount - 1, i + 1)];
                        var tangent = (next - prev).normalized;
                        var outward = (spine[i] - surfaceCenter).normalized;
                        if (Mathf.Abs(Vector3.Dot(outward, tangent)) > 0.95f) outward = Vector3.back;
                        var widthAxis = Vector3.Cross(tangent, outward).normalized;
                        var thickAxis = Vector3.Cross(widthAxis, tangent).normalized;
                        if (Vector3.Dot(thickAxis, spine[i] - surfaceCenter) < 0f) thickAxis = -thickAxis;

                        var offset = widthAxis * (cp * radii[i].x) + thickAxis * (sp * radii[i].y);
                        var ao = Mathf.Lerp(-0.14f, 0.06f, sp * 0.5f + 0.5f);
                        var tipTaper = (i == 0 || i == sampleCount - 1) ? 0.65f : 1f;
                        AddVertex(spine[i] + offset, thickAxis, uv, Vector2.zero, ao, hairSpec, 0.25f, outlineWeight * tipTaper);
                    }
                }
                var stride = sampleCount;
                for (var s = 0; s < ringSegs; s++)
                {
                    for (var i = 0; i < sampleCount - 1; i++)
                    {
                        var a = start + s * stride + i;
                        var b = start + (s + 1) * stride + i;
                        var c = a + 1;
                        var d = b + 1;
                        var midSpine = 0.5f * (spine[i] + spine[i + 1]);
                        AddQuadOutward(a, b, c, d, midSpine);
                    }
                }
                CapRing(start, ringSegs, stride, 0, spine[0] - (spine[1] - spine[0]));
                CapRing(start, ringSegs, stride, sampleCount - 1, spine[sampleCount - 1] + (spine[sampleCount - 1] - spine[sampleCount - 2]));
            }

            public void AddRoundedBox(Vector3 center, Vector3 halfExtents, Quaternion rot, ChibiRole role, float ao, float outlineWeight)
            {
                const int segs = 16;
                const int rings = 8;
                var start = vertices.Count;
                var uv = RoleUV(role);

                for (var s = 0; s <= segs; s++)
                {
                    var phi = s / (float)segs * Mathf.PI * 2f;
                    var cp = SuperCos(phi, 0.35f);
                    var sp = SuperSin(phi, 0.35f);
                    for (var r = 0; r <= rings; r++)
                    {
                        var theta = r / (float)rings * Mathf.PI;
                        var st = SuperSin(theta, 0.32f);
                        var ct = -SuperCos(theta, 0.32f);
                        var local = new Vector3(cp * st * halfExtents.x, ct * halfExtents.y, sp * st * halfExtents.z);
                        AddVertex(center + rot * local, Vector3.up, uv, Vector2.zero, ao, 0f, 0.2f, outlineWeight);
                    }
                }
                var stride = rings + 1;
                for (var s = 0; s < segs; s++)
                {
                    for (var r = 0; r < rings; r++)
                    {
                        var a = start + s * stride + r;
                        var b = start + (s + 1) * stride + r;
                        var c = a + 1;
                        var d = b + 1;
                        AddQuadOutward(a, b, c, d, center);
                    }
                }
            }

            private static float SuperCos(float ang, float p)
            {
                var c = Mathf.Cos(ang);
                return Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), p);
            }

            private static float SuperSin(float ang, float p)
            {
                var s = Mathf.Sin(ang);
                return Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), p);
            }

            private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
            {
                var t2 = t * t;
                var t3 = t2 * t;
                return 0.5f * (
                    (2f * p1) +
                    (-p0 + p2) * t +
                    (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                    (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
            }

            public Mesh Build(bool recalculateNormals)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetUVs(1, uv2s);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                if (recalculateNormals) mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
