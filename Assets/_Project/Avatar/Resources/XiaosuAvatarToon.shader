Shader "Xiaosu/AvatarToon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Palette Or Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Tint", Color) = (1, 1, 1, 1)
        _IrisTex ("Painted Iris Texture", 2D) = "white" {}

        _CelThreshold ("Cel Shadow Threshold", Range(-0.5, 0.5)) = 0.38
        _CelSoftness ("Cel Edge Softness", Range(0.01, 0.4)) = 0.15
        _RimStrength ("Rim Light Strength", Range(0.0, 1.0)) = 0.24
        _HairSpecStrength ("Hair Highlight Strength", Range(0.0, 1.0)) = 0.36

        _OutlineWidth ("Outline Width (Object Units)", Range(0.0, 0.04)) = 0.0135
        _OutlineColor ("Outline Global Tint", Color) = (0.18, 0.15, 0.19, 1)

        _FaceEnabled ("Enable Head Face Compositor", Float) = 0
        _EyeParams ("Eye Open L, Open R, Arc L, Arc R", Vector) = (1, 1, 0, 0)
        _LookParams ("Look X, Look Y, Iris Scale, Sparkle", Vector) = (0, 0, 1, 0)
        _BrowParams ("Brow Raise L, Raise R, Angle L, Angle R", Vector) = (0, 0, 0, 0)
        _MouthParams ("Mouth Open, Smile, Width, Style", Vector) = (0, 0.25, 0.09, 0)
        _BlushParams ("Blush Amount, Blush Lines, Nose Strength, Unused", Vector) = (0.35, 0, 1, 0)

        _IrisDarkColor ("Iris Dark Color", Color) = (0.16, 0.34, 0.40, 1)
        _IrisLightColor ("Iris Light Color", Color) = (0.48, 0.86, 0.82, 1)
        _BrowColor ("Eyebrow Color", Color) = (0.16, 0.24, 0.28, 1)
        _BlushColor ("Cheek Blush Color", Color) = (0.96, 0.56, 0.60, 1)
        _LineColor ("Face Line Color", Color) = (0.16, 0.11, 0.14, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_IrisTex);
        SAMPLER(sampler_IrisTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _CelThreshold;
            float _CelSoftness;
            float _RimStrength;
            float _HairSpecStrength;
            float _OutlineWidth;
            half4 _OutlineColor;

            float _FaceEnabled;
            float4 _EyeParams;
            float4 _LookParams;
            float4 _BrowParams;
            float4 _MouthParams;
            float4 _BlushParams;

            half4 _IrisDarkColor;
            half4 _IrisLightColor;
            half4 _BrowColor;
            half4 _BlushColor;
            half4 _LineColor;
        CBUFFER_END
        ENDHLSL

        // =====================================================================
        // Pass 0: URP Toon Cel-Shading + Head Face Compositor (Opaque, Alpha=1)
        // =====================================================================
        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual
            Blend Off
            ColorMask RGBA

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ToonVert
            #pragma fragment ToonFrag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float2 uv2        : TEXCOORD1;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 posOS      : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                float2 uv2        : TEXCOORD4;
                half4  vcolor     : COLOR;
            };

            Varyings ToonVert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                o.positionCS = posInputs.positionCS;
                o.positionWS = posInputs.positionWS;
                o.normalWS = normInputs.normalWS;
                o.posOS = input.positionOS.xyz;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.uv2 = input.uv2;
                o.vcolor = input.color;
                return o;
            }

            float SdSegment2D(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a;
                float2 ba = b - a;
                float h = saturate(dot(pa, ba) / max(1e-6, dot(ba, ba)));
                return length(pa - ba * h);
            }

            float2 Rotate2D(float2 p, float rad)
            {
                float s = sin(rad);
                float c = cos(rad);
                return float2(c * p.x - s * p.y, s * p.x + c * p.y);
            }

            // Evaluates one eye (side = -1 for viewer-left, +1 for viewer-right)
            void BlendEye(
                inout half3 col,
                float2 p,
                float side,
                float openAmt,
                float smileArc,
                float aa)
            {
                float2 center = float2(side * 0.192, 0.378);
                float2 q = p - center;
                // Mirror local x so +qx always points toward the outer temple
                float qx = q.x * side;
                float qy = q.y;

                // Quick bounding box reject
                if (abs(qx) > 0.16 || abs(qy) > 0.17) return;

                half3 lashCol = _LineColor.rgb;

                // Closed / smiling crescent eye mode
                if (smileArc >= 0.45 || openAmt <= 0.20)
                {
                    float isHappy = step(0.45, smileArc);
                    // Happy arc curves UP (^); peaceful sleep/blink arc curves gently DOWN (v)
                    float curveSign = lerp(-1.0, 1.0, isHappy);
                    float arch = lerp(0.028, 0.046, isHappy);
                    float yCenter = lerp(-0.006, -0.010, isHappy);
                    float xNorm = clamp(qx / 0.098, -1.2, 1.2);
                    float arcY = yCenter + curveSign * arch * (1.0 - xNorm * xNorm);

                    float dist = abs(qy - arcY);
                    // Metal HLSL requires edge0 < edge1 in smoothstep!
                    float endMask = 1.0 - smoothstep(0.082, 0.104, abs(qx));
                    float taper = lerp(0.58, 1.0, saturate(1.0 - abs(xNorm) * 0.62));
                    float halfThick = 0.0115 * taper;
                    float stroke = (1.0 - smoothstep(max(0.0, halfThick - aa), halfThick + aa, dist)) * endMask;

                    // Outer Cute Lash Flick
                    float2 flickA = float2(0.086, yCenter + curveSign * 0.006);
                    float2 flickB = float2(0.112, yCenter + (isHappy > 0.5 ? -0.004 : 0.014));
                    float dFlick = SdSegment2D(float2(qx, qy), flickA, flickB);
                    float flickMask = 1.0 - smoothstep(max(0.0, 0.0065 - aa), 0.0065 + aa, dFlick);

                    float lidMask = saturate(max(stroke, flickMask));
                    col = lerp(col, lashCol, lidMask);
                    return;
                }

                // Open anime chibi eye
                float rx = 0.102;
                float clampedOpen = clamp(openAmt, 0.22, 1.30);
                float ryTop = 0.108 * min(clampedOpen, 1.24);
                float ryBot = 0.098 * min(clampedOpen, 1.18);

                // Subtle cute outer tilt & fuller upper-inner contour
                float tiltY = qy - qx * 0.045;
                float ry = tiltY >= 0.0 ? ryTop : ryBot;
                float2 eNorm = float2(qx / rx, tiltY / max(0.02, ry));
                // Superellipse (p = 2.25) gives that soft squared-oval anime eye silhouette
                float rPow = pow(abs(eNorm.x), 2.25) + pow(abs(eNorm.y), 2.15);
                float sdEye = (pow(max(1e-5, rPow), 1.0 / 2.2) - 1.0) * min(rx, ry);

                float insideEye = 1.0 - smoothstep(-aa, aa, sdEye);
                if (insideEye > 0.001)
                {
                    // 1. Warm ivory sclera + soft cool-lilac upper lid cast shadow
                    half3 sclera = half3(0.99, 0.985, 0.98);
                    half3 scleraShade = half3(0.80, 0.82, 0.90);
                    float topShade = smoothstep(0.15, 0.72, tiltY / max(0.02, ryTop));
                    half3 eyeCol = lerp(sclera, scleraShade, topShade * 0.65);

                    // 2. Painted Iris shifted smoothly by gaze look vector
                    float irisScale = max(0.75, _LookParams.z);
                    float2 irisCenter = float2(_LookParams.x * side * 0.032, _LookParams.y * 0.026 - 0.004);
                    float2 iq = (float2(qx, qy) - irisCenter) / float2(0.078 * irisScale, 0.088 * irisScale);
                    float irisDist = length(iq);

                    if (irisDist < 1.08)
                    {
                        float irisMask = 1.0 - smoothstep(0.96 - aa * 10.0, 1.0 + aa * 10.0, irisDist);
                        float2 irisUV = iq * 0.5 + 0.5;
                        // Un-mirror horizontal UV so both irises share natural painterly detail
                        irisUV.x = side < 0.0 ? (1.0 - irisUV.x) : irisUV.x;
                        half4 texSample = SAMPLE_TEXTURE2D(_IrisTex, sampler_IrisTex, saturate(irisUV));

                        // Vertical anime iris gradient: deep rich upper tone -> glowing lower crescent
                        float gradT = saturate((-iq.y * 0.55 + 0.45) + (texSample.g - 0.5) * 0.25);
                        half3 irisRgb = lerp(_IrisDarkColor.rgb, _IrisLightColor.rgb, gradT);

                        // Luminous lower crescent arc
                        float crescent = smoothstep(0.32, 0.78, irisDist) * (1.0 - smoothstep(-0.65, -0.05, iq.y));
                        irisRgb = lerp(irisRgb, min(half3(1, 1, 1), _IrisLightColor.rgb * 1.35 + 0.12), crescent * 0.65);

                        // Soft central pupil
                        float2 pq = iq * float2(1.05, 0.95) - float2(0.0, 0.04);
                        float pupilMask = 1.0 - smoothstep(0.32, 0.42, length(pq));
                        irisRgb = lerp(irisRgb, _IrisDarkColor.rgb * 0.38, pupilMask * 0.88);

                        // Outer limbal ring + upper iris cast shadow
                        float limbal = smoothstep(0.76, 0.96, irisDist);
                        irisRgb = lerp(irisRgb, _IrisDarkColor.rgb * 0.48, limbal * 0.82);
                        irisRgb *= lerp(1.0, 0.72, topShade);

                        eyeCol = lerp(eyeCol, irisRgb, irisMask);
                    }

                    // 3. Dual Crisp Anime Catchlights (readable even at 170pt!)
                    // Keep primary catchlight anchored toward upper-viewer-left for cohesive lighting
                    float2 rawQ = q - float2(_LookParams.x * 0.016, _LookParams.y * 0.014);
                    float2 hi1Pos = float2(-0.032, 0.032);
                    float hi1R = max(0.026 * (1.0 + _LookParams.w * 0.14), aa * 1.45);
                    float hi1 = 1.0 - smoothstep(max(0.0, hi1R - aa), hi1R + aa, length((rawQ - hi1Pos) * float2(1.0, 0.92)));

                    float2 hi2Pos = float2(0.030, -0.030);
                    float hi2R = max(0.013, aa * 0.90);
                    float hi2 = 1.0 - smoothstep(max(0.0, hi2R - aa), hi2R + aa, length(rawQ - hi2Pos));

                    eyeCol = lerp(eyeCol, half3(1.0, 1.0, 1.0), saturate(hi1 + hi2 * 0.92));

                    // Thin soft lower rim line
                    float lowerRim = (1.0 - smoothstep(-0.005, 0.002, sdEye)) * (1.0 - smoothstep(-0.07, -0.02, tiltY)) * 0.42;
                    eyeCol = lerp(eyeCol, lashCol, lowerRim);

                    col = lerp(col, eyeCol, insideEye);
                }

                // 4. Bold Arched Upper Eyelash + Cute Outer Wing Flick + Eyelid Crease
                float lashX = clamp(qx / (rx * 1.05), -1.15, 1.15);
                float topCurveY = qx * 0.045 + ryTop * pow(max(0.0, 1.0 - pow(abs(lashX) * 0.94, 2.2)), 1.0 / 2.15);
                float lashDist = abs(qy - topCurveY);
                float lashSpan = 1.0 - smoothstep(rx * 0.90, rx * 1.10, abs(qx));
                // Slightly thicker toward the outer corner for classic anime charm
                float lashThick = max(lerp(0.0095, 0.0155, saturate(lashX * 0.5 + 0.55)), aa * 0.85);
                float upperLash = (1.0 - smoothstep(max(0.0, lashThick - aa), lashThick + aa, lashDist)) * lashSpan;

                // Outer wing flick
                float2 wingStart = float2(rx * 0.93, rx * 0.93 * 0.045 + ryTop * 0.24);
                float2 wingEnd = wingStart + float2(0.026, 0.013);
                float wingThick = max(0.0070, aa * 0.70);
                float wing = 1.0 - smoothstep(max(0.0, wingThick - aa), wingThick + aa, SdSegment2D(float2(qx, qy), wingStart, wingEnd));

                // Delicate double-eyelid crease line above the upper lash
                float creaseY = topCurveY + 0.025;
                float creaseThick = max(0.0036, aa * 0.55);
                float creaseMask = (1.0 - smoothstep(max(0.0, creaseThick - aa), creaseThick + aa, abs(qy - creaseY)))
                                 * (1.0 - smoothstep(rx * 0.35, rx * 0.72, abs(qx - 0.01))) * 0.45;

                col = lerp(col, _BrowColor.rgb, creaseMask);
                col = lerp(col, lashCol, saturate(max(upperLash, wing)));
            }

            void BlendEyebrow(inout half3 col, float2 p, float side, float raiseAmt, float angleDeg, float aa)
            {
                float2 center = float2(side * 0.192, 0.542 + raiseAmt);
                float2 q = p - center;
                q.x *= side; // +x toward outer temple
                if (abs(q.x) > 0.13 || abs(q.y) > 0.08) return;

                // Rotate brow: positive angleDeg raises inner brow (sad/worried), negative lowers inner brow (focused)
                q = Rotate2D(q, radians(-angleDeg));
                float xNorm = clamp(q.x / 0.088, -1.2, 1.2);
                float archY = 0.012 * (1.0 - xNorm * xNorm);
                float dist = abs(q.y - archY);
                float span = 1.0 - smoothstep(0.076, 0.096, abs(q.x));
                // Taper gently from inner head (-x) to outer tail (+x), with minimum pixel readability
                float thick = max(lerp(0.0095, 0.0055, saturate(xNorm * 0.5 + 0.5)), aa * 0.72);
                float mask = (1.0 - smoothstep(max(0.0, thick - aa), thick + aa, dist)) * span;
                col = lerp(col, _BrowColor.rgb, mask * 0.94);
            }

            void BlendBlushAndNose(inout half3 col, float2 p, half3 skinShade, float aa)
            {
                // 1. Airbrushed Cheek Blush + Diagonal Shy Blush Strokes (///)
                float blushAmt = saturate(_BlushParams.x);
                if (blushAmt > 0.01)
                {
                    float2 bq = float2(abs(p.x) - 0.305, p.y - 0.258);
                    bq = Rotate2D(bq, radians(-8.0));
                    float bDist = length(bq / float2(0.092, 0.048));
                    float softGlow = pow(saturate(1.0 - bDist), 1.65) * blushAmt * 0.56;
                    col = lerp(col, _BlushColor.rgb, softGlow);

                    float strokeStrength = saturate(_BlushParams.y);
                    if (strokeStrength > 0.02 && bDist < 0.95)
                    {
                        float2 sq = Rotate2D(bq, radians(-58.0));
                        for (int i = -1; i <= 1; i++)
                        {
                            float2 lineCenter = float2(0.0, i * 0.022);
                            float dLine = SdSegment2D(sq, lineCenter - float2(0.018, 0.0), lineCenter + float2(0.018, 0.0));
                            float lineMask = 1.0 - smoothstep(0.0032 - aa, 0.0032 + aa, dLine);
                            col = lerp(col, _BlushColor.rgb * 0.88, lineMask * strokeStrength * 0.68);
                        }
                    }
                }

                // 2. Readable Delicate Chibi Nose Accent + Tiny Nose Highlight Dot
                float2 nq = p - float2(0.0, 0.268);
                if (abs(nq.x) < 0.04 && abs(nq.y) < 0.04)
                {
                    float noseThick = max(0.0055, aa * 0.65);
                    float dStroke = SdSegment2D(nq, float2(-0.004, 0.010), float2(-0.010, -0.007));
                    float noseMark = 1.0 - smoothstep(max(0.0, noseThick - aa), noseThick + aa, dStroke);
                    half3 noseCol = lerp(skinShade * 0.65, _LineColor.rgb, 0.45);
                    col = lerp(col, noseCol, noseMark * 0.90 * saturate(_BlushParams.z));

                    float hiR = max(0.0062, aa * 0.65);
                    float dHi = length(nq - float2(0.008, 0.003));
                    float noseHi = 1.0 - smoothstep(max(0.0, hiR - aa), hiR + aa, dHi);
                    col = lerp(col, half3(1.0, 0.98, 0.96), noseHi * 0.68 * saturate(_BlushParams.z));
                }
            }

            void BlendMouth(inout half3 col, float2 p, float aa)
            {
                float2 q = p - float2(0.0, 0.184);
                if (abs(q.x) > 0.12 || abs(q.y) > 0.09) return;

                float openAmt = saturate(_MouthParams.x);
                float smile = clamp(_MouthParams.y, -1.0, 1.0);
                float halfW = max(0.024, _MouthParams.z * 0.5);
                float style = _MouthParams.w; // 0 = curve/open, 1 = cat omega (w), 2 = shy wavy

                half3 lipLineCol = lerp(_LineColor.rgb, half3(0.45, 0.18, 0.23), 0.55);

                if (openAmt > 0.10)
                {
                    // Open anime mouth (cheerful D-shape when smiling, rounded O when surprised/talking)
                    float openH = 0.010 + 0.036 * openAmt;
                    float2 mq = q - float2(0.0, -0.006 * openAmt);
                    float xN = mq.x / halfW;

                    // Upper lip arch vs lower lip bowl
                    float smileCurve = smile * 0.012 * (1.0 - saturate(xN * xN));
                    float catDip = (style > 0.5 && style < 1.5) ? 0.006 * cos(saturate(abs(xN)) * 3.14159) : 0.0;
                    float topY = openH * (smile > 0.25 ? 0.55 : 0.85) - smileCurve * 0.4 + catDip;
                    float botY = -openH * (smile > 0.25 ? 1.15 : 0.95) - smileCurve * 0.2;

                    float midY = 0.5 * (topY + botY);
                    float radY = max(0.008, 0.5 * (topY - botY));
                    float2 eq = float2(mq.x / halfW, (mq.y - midY) / radY);
                    float sdMouth = (length(eq) - 1.0) * min(halfW, radY);

                    float inside = 1.0 - smoothstep(-aa, aa, sdMouth);
                    if (inside > 0.001)
                    {
                        // Deep berry oral cavity + warm coral-pink rounded tongue
                        half3 cavity = half3(0.38, 0.13, 0.18);
                        float tongueDist = length((mq - float2(0.0, botY * 0.72)) / float2(halfW * 0.78, radY * 0.72));
                        float tongueMask = 1.0 - smoothstep(0.92 - aa * 8.0, 1.0 + aa * 8.0, tongueDist);
                        half3 mouthFill = lerp(cavity, half3(0.93, 0.48, 0.55), tongueMask);

                        // Tiny upper teeth glint on big cheerful laughs
                        if (smile > 0.45 && openAmt > 0.26)
                        {
                            float teethMask = smoothstep(topY - 0.008, topY - 0.003, mq.y);
                            mouthFill = lerp(mouthFill, half3(0.99, 0.98, 0.97), teethMask * 0.85);
                        }
                        col = lerp(col, mouthFill, inside);
                    }

                    float rim = (1.0 - smoothstep(0.0042 - aa, 0.0042 + aa, abs(sdMouth)));
                    col = lerp(col, lipLineCol, rim * 0.92);
                }
                else
                {
                    // Closed expressive anime mouth line
                    float xN = clamp(q.x / halfW, -1.25, 1.25);
                    float curveY = 0.0;
                    if (style > 0.5 && style < 1.5)
                    {
                        // Cute cat-smile omega (ω): twin upward bowls meeting at center peak
                        float lobe = abs(xN) - 0.5;
                        curveY = -0.011 + 0.028 * lobe * lobe;
                    }
                    else if (style >= 1.5)
                    {
                        // Bashful shy soft wave
                        curveY = 0.004 * sin(xN * 4.2) + 0.006 * smile * (xN * xN - 0.35);
                    }
                    else
                    {
                        // Clean parabolic smile (‿) or sad/worried frown (︵)
                        curveY = smile * 0.018 * (xN * xN - 0.32);
                    }

                    float dist = abs(q.y - curveY);
                    float span = 1.0 - smoothstep(halfW * 0.84, halfW * 1.08, abs(q.x));
                    float thick = max(lerp(0.0062, 0.0044, saturate(abs(xN))), aa * 0.68);
                    float mask = (1.0 - smoothstep(max(0.0, thick - aa), thick + aa, dist)) * span;
                    col = lerp(col, lipLineCol, mask * 0.94);
                }
            }

            half4 ToonFrag(Varyings input) : SV_Target
            {
                float u = (_FaceEnabled > 0.5) ? (0.5 / 16.0) : input.uv.x;
                half3 litAlbedo   = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(u, 0.125)).rgb * _BaseColor.rgb;
                half3 shadeAlbedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(u, 0.375)).rgb * _BaseColor.rgb;
                half3 hiAlbedo    = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, float2(u, 0.625)).rgb;

                // Procedural Woven Gingham Check Pattern for Hair Bow (uv2.x > 1.5)
                if (input.uv2.x > 1.5)
                {
                    float2 gp = input.uv2 - float2(2.0, 0.0);
                    float2 fw = clamp(fwidth(gp), 0.002, 0.22);
                    float2 cell = frac(gp);
                    float sx = smoothstep(0.5 - fw.x, 0.5 + fw.x, cell.x) * (1.0 - smoothstep(1.0 - fw.x, 1.0, cell.x))
                             + (1.0 - smoothstep(0.0, fw.x, cell.x)) * 0.0;
                    float sy = smoothstep(0.5 - fw.y, 0.5 + fw.y, cell.y) * (1.0 - smoothstep(1.0 - fw.y, 1.0, cell.y));
                    // 0 = warm cream, 0.5 = mid rose stripe, 1.0 = deep gingham berry check
                    float weave = (sx + sy) * 0.5;
                    half3 creamLit = hiAlbedo;
                    half3 creamShade = hiAlbedo * half3(0.86, 0.80, 0.82);
                    litAlbedo   = lerp(creamLit, litAlbedo, lerp(0.06, 1.0, weave));
                    shadeAlbedo = lerp(creamShade, shadeAlbedo, lerp(0.08, 1.0, weave));
                }
                // Procedural Strawberry Pocket Seeds & Dashed Cream Stitch (uv2.x < -1.5)
                else if (input.uv2.x < -1.5)
                {
                    float2 sp = input.uv2 + float2(2.0, 0.0); // [-0.5, 0.5] on front of strawberry
                    float aaS = clamp(max(fwidth(sp.x), fwidth(sp.y)), 0.004, 0.05);
                    // Staggered strawberry seed grid
                    float rowIdx = floor((sp.y + 0.42) * 5.2);
                    float2 gridUV = float2((sp.x + 0.5) * 4.4 + frac(rowIdx * 0.5) * 0.5, (sp.y + 0.42) * 5.2);
                    float2 seedLocal = (frac(gridUV) - 0.5) / float2(0.16, 0.24);
                    float seedMask = (1.0 - smoothstep(0.75, 1.05, length(seedLocal)))
                                   * step(abs(sp.x), 0.34) * step(abs(sp.y), 0.32);
                    half3 seedLit = half3(0.99, 0.87, 0.44);
                    half3 seedShade = half3(0.85, 0.68, 0.28);
                    litAlbedo   = lerp(litAlbedo, seedLit, seedMask * 0.92);
                    shadeAlbedo = lerp(shadeAlbedo, seedShade, seedMask * 0.92);
                }

                float3 N = normalize(input.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(input.positionWS);

                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction);

                // Vertex color channels:
                //   r = baked soft AO / pleat crease bias (-0.25 .. +0.15 mapped from 0..1 around 0.5)
                //   g = hair highlight mask (1 on hair, 0 elsewhere)
                //   b = rim light mask
                float aoBias = (input.vcolor.r - 0.5) * 0.55;
                float ndl = dot(N, L) + aoBias;

                // Keep the folds readable even when both sides of a pleat face the key light.
                float celBand = smoothstep(_CelThreshold - _CelSoftness, _CelThreshold + _CelSoftness, ndl);
                float diffuse = lerp(saturate(ndl * 0.5 + 0.5), celBand, 0.60);
                half3 baseTone = lerp(shadeAlbedo, litAlbedo, diffuse);

                // Subtle warm light tint from main light + ambient floor so colors stay clean & luminous
                half3 lightTint = lerp(half3(0.95, 0.95, 0.98), clamp(mainLight.color, 0.75, 1.15), 0.35);
                half3 col = baseTone * lightTint;

                // A filled highlight follows each curl without drawing a ring around its centre.
                if (input.vcolor.g > 0.3)
                {
                    float3 H = normalize(L + V + float3(0.0, 0.35, 0.0));
                    float nh = saturate(dot(N, H));
                    float highlight = smoothstep(0.84, 0.98, nh);
                    col = lerp(col, hiAlbedo, highlight * _HairSpecStrength * input.vcolor.g * diffuse);
                }

                // Soft Silhouette Rim Light on lit side
                float fresnel = 1.0 - saturate(dot(N, V));
                float rim = smoothstep(0.66, 0.88, fresnel) * saturate(ndl + 0.35) * _RimStrength * input.vcolor.b;
                col = lerp(col, lerp(litAlbedo, hiAlbedo, 0.55), rim);

                // Front-of-Head Anime Face Compositor
                if (_FaceEnabled > 0.5 && input.posOS.z < -0.14)
                {
                    float2 fp = input.posOS.xy;
                    float aa = clamp(max(fwidth(fp.x), fwidth(fp.y)) * 0.95, 0.0012, 0.022);

                    BlendBlushAndNose(col, fp, shadeAlbedo, aa);
                    BlendEye(col, fp, -1.0, _EyeParams.x, _EyeParams.z, aa);
                    BlendEye(col, fp,  1.0, _EyeParams.y, _EyeParams.w, aa);
                    BlendMouth(col, fp, aa);
                    BlendEyebrow(col, fp, -1.0, _BrowParams.x, _BrowParams.z, aa);
                    BlendEyebrow(col, fp,  1.0, _BrowParams.y, _BrowParams.w, aa);
                }

                // Strictly preserve opaque alpha = 1.0 for macOS transparent overlay window!
                return half4(col, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // Pass 1: Inverted-Hull Smooth-Tangent Outline (SRPDefaultUnlit, Alpha=1)
        // =====================================================================
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite On
            ZTest LEqual
            Blend Off
            ColorMask RGBA

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3  outlineCol : COLOR;
            };

            Varyings OutlineVert(Attributes input)
            {
                Varyings o;
                float3 tDir = input.tangentOS.xyz;
                float hasSmooth = step(0.001, dot(tDir, tDir));
                float3 extDir = hasSmooth > 0.5 ? normalize(tDir) : normalize(input.normalOS);
                float weight = (hasSmooth > 0.5 ? input.tangentOS.w : 1.0) * input.color.a;

                float3 extrudedOS = input.positionOS.xyz + extDir * (_OutlineWidth * weight);
                VertexPositionInputs posInputs = GetVertexPositionInputs(extrudedOS);
                o.positionCS = posInputs.positionCS;

                // Slight depth push away from camera to prevent thin-shell outline bleed on front faces
                #if UNITY_REVERSED_Z
                    o.positionCS.z -= 0.00015 * o.positionCS.w;
                #else
                    o.positionCS.z += 0.00015 * o.positionCS.w;
                #endif

                float outlineU = (_FaceEnabled > 0.5) ? (0.5 / 16.0) : input.uv.x;
                half3 roleOutline = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, float2(outlineU, 0.875), 0).rgb;
                o.outlineCol = lerp(roleOutline, _OutlineColor.rgb, 0.35);
                return o;
            }

            half4 OutlineFrag(Varyings input) : SV_Target
            {
                return half4(input.outlineCol, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // Pass 2: DepthOnly (clean depth for URP Forward+ / SSAO)
        // =====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half DepthFrag(Varyings input) : SV_TARGET
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // =====================================================================
        // Pass 3: DepthNormals (clean normals for URP SSAO)
        // =====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            Varyings DepthNormalsVert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 DepthNormalsFrag(Varyings input) : SV_TARGET
            {
                float3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                return half4(normalWS, 0.0h);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
