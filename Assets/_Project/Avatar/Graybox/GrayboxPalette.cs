using UnityEngine;
using Xiaosu.Core.Companion;

namespace Xiaosu.Avatar.Graybox
{
    /// <summary>
    /// Colour set for the chibi Strawberry-Gardener Xiaosu avatar.
    /// Combines the signature cream blouse, chestnut curls, gingham bow, strawberry pocket and
    /// Mary-Jane shoes with the four West Lake pinafore palettes plus blind-research neutral mode.
    /// </summary>
    public readonly struct GrayboxPalette
    {
        /// <summary>Frontend-only neutral look used for blind persona comparisons (PRD A02).</summary>
        public const string NeutralResearch = "neutral_research";

        // Public fields preserved for API compatibility
        public readonly Color Body;
        public readonly Color BodyShade;
        public readonly Color Hair;
        public readonly Color Skin;
        public readonly Color Accent;
        public readonly Color Leaf;

        // Extended toon ramp & costume detail colours
        public readonly Color SkinShade;
        public readonly Color HairShade;
        public readonly Color HairHighlight;
        public readonly Color AccentShade;
        public readonly Color LeafShade;
        public readonly Color Berry;
        public readonly Color BerryShade;
        public readonly Color Button;
        public readonly Color ButtonShade;
        public readonly Color Shoe;
        public readonly Color ShoeShade;
        public readonly Color IrisDark;
        public readonly Color IrisLight;
        public readonly Color Outline;
        public readonly Color Blush;

        public GrayboxPalette(Color body, Color bodyShade, Color hair, Color skin, Color accent, Color leaf)
            : this(
                body, bodyShade,
                hair, Darken(hair, 0.72f), Lighten(hair, 0.28f),
                skin, Hex("EDBAA7"),
                accent, Darken(accent, 0.84f),
                leaf, Darken(leaf, 0.72f),
                Hex("D84644"), Hex("A62C30"),
                Hex("EDBA58"), Hex("C28B2E"),
                Hex("7B472B"), Hex("512B18"),
                Darken(body, 0.45f), Lighten(body, 0.22f),
                Hex("322426"), Hex("F4848C"))
        {
        }

        public GrayboxPalette(
            Color body, Color bodyShade,
            Color hair, Color hairShade, Color hairHighlight,
            Color skin, Color skinShade,
            Color accent, Color accentShade,
            Color leaf, Color leafShade,
            Color berry, Color berryShade,
            Color button, Color buttonShade,
            Color shoe, Color shoeShade,
            Color irisDark, Color irisLight,
            Color outline, Color blush)
        {
            Body = body;
            BodyShade = bodyShade;
            Hair = hair;
            HairShade = hairShade;
            HairHighlight = hairHighlight;
            Skin = skin;
            SkinShade = skinShade;
            Accent = accent;
            AccentShade = accentShade;
            Leaf = leaf;
            LeafShade = leafShade;
            Berry = berry;
            BerryShade = berryShade;
            Button = button;
            ButtonShade = buttonShade;
            Shoe = shoe;
            ShoeShade = shoeShade;
            IrisDark = irisDark;
            IrisLight = irisLight;
            Outline = outline;
            Blush = blush;
        }

        public static GrayboxPalette For(string appearanceId)
        {
            var skin = Hex("FDEBE0");
            var skinShade = Hex("EDB8A5");
            var cream = Hex("FCF2E1");
            var creamShade = Hex("DFCBB2");
            var leaf = Hex("84B24E");
            var leafShade = Hex("5B8332");
            var berry = Hex("DC4744");
            var berryShade = Hex("A92C2F");
            var button = Hex("F0BD59");
            var buttonShade = Hex("C58D30");
            var shoe = Hex("7C472A");
            var shoeShade = Hex("522B17");
            var blush = Hex("F5828A");

            switch (appearanceId)
            {
                case AppearanceIds.LotusPink:
                    // 藕荷 · 映荷：温润藕荷背带裙 + 暖栗红棕短卷发
                    return new GrayboxPalette(
                        Hex("E9A9BE"), Hex("C87E98"),
                        Hex("77453D"), Hex("502B28"), Hex("B3776B"),
                        skin, skinShade,
                        Hex("FFF5EA"), Hex("E4CFC0"),
                        leaf, leafShade,
                        Hex("DF4D56"), Hex("AC303B"),
                        button, buttonShade,
                        Hex("7D4533"), Hex("532A1E"),
                        Hex("6B3348"), Hex("ED98B2"),
                        Hex("352228"), blush);

                case AppearanceIds.MoonWhite:
                    // 月白 · 栖月：西泠月白蓝灰背带裙 + 可可栗棕短卷发
                    return new GrayboxPalette(
                        Hex("DCE7F3"), Hex("B1C3DA"),
                        Hex("5D444A"), Hex("3D2B33"), Hex("957780"),
                        skin, skinShade,
                        Hex("FBF6EE"), Hex("DDD4C8"),
                        Hex("8AB87E"), Hex("618F58"),
                        Hex("D4515C"), Hex("A23540"),
                        Hex("ECC26B"), Hex("BE903E"),
                        Hex("6E4536"), Hex("482B21"),
                        Hex("3D4E7A"), Hex("9DB6EE"),
                        Hex("2A2633"), blush);

                case NeutralResearch:
                    // 研究模式中性外观（PRD A02 盲测）：柔和暖鹅卵石灰，降低色彩心理暗示
                    return new GrayboxPalette(
                        Hex("BCC2CC"), Hex("959DAA"),
                        Hex("5E5653"), Hex("3F3938"), Hex("8F8682"),
                        skin, skinShade,
                        Hex("F2F1EC"), Hex("D4D2CA"),
                        Hex("8DA388"), Hex("687D64"),
                        Hex("9E6B70"), Hex("794D52"),
                        Hex("CFC19E"), Hex("A69775"),
                        Hex("63564E"), Hex("433934"),
                        Hex("4A5362"), Hex("9BA6B8"),
                        Hex("2C2C32"), Hex("E89096"));

                case AppearanceIds.WillowGreen:
                    // 柳绿 · 听柳：原设同款春柳橄榄绿背带裙 + 焦糖栗棕短卷发
                    return new GrayboxPalette(
                        Hex("96AD6B"), Hex("71884A"),
                        Hex("76472E"), Hex("4E2C1B"), Hex("B27856"),
                        skin, skinShade,
                        cream, creamShade,
                        leaf, leafShade,
                        berry, berryShade,
                        button, buttonShade,
                        shoe, shoeShade,
                        Hex("4E5E34"), Hex("A9CC6E"),
                        Hex("30251F"), blush);

                default:
                    // 西湖青 · 青砚（默认）：烟雨青瓷背带裙 + 暖茶栗棕短卷发
                    return new GrayboxPalette(
                        Hex("76BEB8"), Hex("519792"),
                        Hex("694535"), Hex("452B21"), Hex("A3735C"),
                        skin, skinShade,
                        cream, creamShade,
                        leaf, leafShade,
                        berry, berryShade,
                        button, buttonShade,
                        shoe, shoeShade,
                        Hex("2E666E"), Hex("80DDD4"),
                        Hex("2B2628"), blush);
            }
        }

        public static Color Hex(string rgb)
        {
            return ColorUtility.TryParseHtmlString("#" + rgb, out var color) ? color : Color.magenta;
        }

        private static Color Darken(Color c, float factor) =>
            new Color(c.r * factor, c.g * factor, c.b * factor, 1f);

        private static Color Lighten(Color c, float t) =>
            Color.Lerp(c, Color.white, t);
    }
}
