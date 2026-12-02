using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Xiaosu.UI
{
    /// <summary>Loads a CJK-capable system font at runtime. No font files are bundled or redistributed.</summary>
    internal static class UiFonts
    {
        // (family, style) pairs; macOS CJK families use their own style names.
        private static readonly (string family, string style)[] Candidates =
        {
            ("PingFang SC", "Regular"), ("Hiragino Sans GB", "W3"), ("Heiti SC", "Light"), ("Songti SC", "Regular"),
            ("Microsoft YaHei", "Regular"), ("Noto Sans CJK SC", "Regular"), ("Arial Unicode MS", "Regular")
        };

        private static FontAsset cached;
        private static bool attempted;

        public static FontAsset Load()
        {
            if (attempted) return cached;
            attempted = true;
            cached = LoadPingFangFromFile();
            foreach (var (family, style) in Candidates)
            {
                if (cached != null) break;
                try
                {
                    cached = FontAsset.CreateFontAsset(family, style, 90);
                    if (cached != null) Debug.Log($"[Xiaosu] UI font: {family} {style}");
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[Xiaosu] Font {family} unavailable: {exception.Message}");
                }
            }
            if (cached == null) Debug.LogWarning("[Xiaosu] No CJK system font found; Chinese text may not render.");
            return cached;
        }

        /// <summary>Recent macOS ships PingFang as a downloadable system asset outside the usual font folders.</summary>
        private static FontAsset LoadPingFangFromFile()
        {
            try
            {
                string path = null;
                foreach (var candidate in Font.GetPathsToOSFonts())
                {
                    if (candidate.IndexOf("PingFang", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    path = candidate;
                    break;
                }
                if (path == null) return null;
                for (var face = 0; face < 32; face++)
                {
                    var asset = FontAsset.CreateFontAsset(path, face, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
                    if (asset == null) break;
                    if (asset.faceInfo.familyName == "PingFang SC" && asset.faceInfo.styleName == "Regular")
                    {
                        Debug.Log($"[Xiaosu] UI font: PingFang SC Regular (face {face})");
                        return asset;
                    }
                    UnityEngine.Object.Destroy(asset);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Xiaosu] PingFang file lookup failed: {exception.Message}");
            }
            return null;
        }
    }

    // Visibility changes own only opacity and translation. Hit testing and keyboard ownership
    // follow the requested state immediately, even when an unfinished exit reverses.
    internal sealed class Surface : VisualElement
    {
        private const float EnterSeconds = 0.16f, ExitSeconds = 0.10f;
        private readonly List<VisualElement> picking = new List<VisualElement>();
        private readonly List<VisualElement> keyboard = new List<VisualElement>();
        private float level, startLevel, started, duration;
        private bool moving, reduced;
        public bool Visible { get; private set; }
        public bool Reduced
        {
            set { reduced = value; if (value && moving) Finish(); }
        }

        public void Show(bool visible)
        {
            if (Visible == visible) return;
            Tick(Time.unscaledTime);
            Visible = visible;
            if (visible)
            {
                RemoveFromClassList("xs-hidden");
                RestoreInteraction();
            }
            else
            {
                if (panel?.focusController?.focusedElement is VisualElement focused && (focused == this || Contains(focused))) focused.Blur();
                IgnorePicking(this);
            }
            if (reduced) { Finish(); return; }
            startLevel = level;
            duration = (visible ? EnterSeconds : ExitSeconds) * Mathf.Abs((visible ? 1f : 0f) - level);
            started = Time.unscaledTime;
            moving = true;
            Tick(started);
        }

        private void IgnorePicking(VisualElement element)
        {
            if (element.pickingMode == PickingMode.Position)
            {
                picking.Add(element);
                element.pickingMode = PickingMode.Ignore;
            }
            if (element.focusable) { keyboard.Add(element); element.focusable = false; }
            for (int i = 0; i < element.hierarchy.childCount; i++) IgnorePicking(element.hierarchy[i]);
        }

        private void RestoreInteraction()
        {
            foreach (var child in picking) child.pickingMode = PickingMode.Position;
            foreach (var child in keyboard) child.focusable = true;
            picking.Clear();
            keyboard.Clear();
        }

        public void Tick(float now)
        {
            if (!moving) return;
            float t = duration <= 0 ? 1 : Mathf.Clamp01((now - started) / duration);
            if (t >= 1) { Finish(); return; }
            float remaining = 1 - t;
            Paint(Mathf.Lerp(startLevel, Visible ? 1 : 0, 1 - remaining * remaining * remaining));
        }

        private void Finish()
        {
            moving = false;
            Paint(Visible ? 1 : 0);
            EnableInClassList("xs-hidden", !Visible);
            if (!Visible) RestoreInteraction();
        }

        private void Paint(float value)
        {
            level = value;
            style.opacity = value;
            style.translate = new Translate(0, reduced ? 0 : 5 * (1 - value));
        }
    }

    /// <summary>Small element factory so panels stay readable.</summary>
    internal static class UiKit
    {
        public static VisualElement El(params string[] classes)
        {
            var element = new VisualElement();
            foreach (var cls in classes) if (!string.IsNullOrEmpty(cls)) element.AddToClassList(cls);
            return element;
        }

        public static Label Text(string text, params string[] classes)
        {
            var label = new Label(GlueCjk(text));
            foreach (var cls in classes) if (!string.IsNullOrEmpty(cls)) label.AddToClassList(cls);
            return label;
        }

        public static Button Button(string text, Action onClick, params string[] classes)
        {
            var button = new Button(() => onClick?.Invoke()) { text = text ?? string.Empty };
            button.ClearClassList();
            button.AddToClassList("xs-btn");
            foreach (var cls in classes) if (!string.IsNullOrEmpty(cls)) button.AddToClassList(cls);
            return button;
        }

        public static void SetSwitch(VisualElement root, bool value)
        {
            root.userData = value;
            root.EnableInClassList("xs-switch--on", value);
        }

        public static VisualElement SwitchRow(string label, string hint, bool value, Action<bool> onChanged, out VisualElement switchElement)
        {
            var track = El("xs-switch");
            track.Add(El("xs-switch-knob"));
            SetSwitch(track, value);
            switchElement = track;
            var row = new Button(() =>
            {
                var next = !(bool)track.userData;
                SetSwitch(track, next);
                onChanged?.Invoke(next);
            });
            row.ClearClassList();
            row.AddToClassList("xs-switch-row");
            var texts = El("xs-switch-text");
            texts.Add(Text(label, "xs-text"));
            if (!string.IsNullOrEmpty(hint)) texts.Add(Text(hint, "xs-muted"));
            row.Add(texts);
            row.Add(track);
            return row;
        }

        /// <summary>Single-choice chips. onSelect receives the option id.</summary>
        public static VisualElement Chips(IReadOnlyList<(string id, string label)> options, string selected, Action<string> onSelect)
        {
            var wrap = El("xs-wrap");
            var chips = new List<(string id, Button chip)>();
            foreach (var option in options)
            {
                var chip = new Button { text = option.label };
                chip.ClearClassList();
                chip.AddToClassList("xs-chip");
                chip.EnableInClassList("xs-chip--on", option.id == selected);
                var id = option.id;
                chip.userData = id;
                chip.name = "choice-" + id;
                chip.clicked += () =>
                {
                    foreach (var (otherId, other) in chips) other.EnableInClassList("xs-chip--on", otherId == id);
                    onSelect?.Invoke(id);
                };
                chips.Add((id, chip));
                wrap.Add(chip);
            }
            return wrap;
        }

        public static void SelectChip(VisualElement wrap, string id)
        {
            foreach (var child in wrap.Children()) child.EnableInClassList("xs-chip--on", child.userData as string == id);
        }

        public static TextField Input(string placeholder, int maxLength)
        {
            var field = new TextField { maxLength = maxLength, multiline = false };
            field.AddToClassList("xs-input");
            field.textEdition.placeholder = placeholder ?? string.Empty;
            field.textEdition.hidePlaceholderOnFocus = true;
            return field;
        }

        public static void Show(VisualElement element, bool visible)
        {
            if (element == null) return;
            if (element is Surface surface) surface.Show(visible);
            else element.EnableInClassList("xs-hidden", !visible);
        }

        public static bool IsShown(VisualElement element) => element is Surface surface ? surface.Visible : element != null && !element.ClassListContains("xs-hidden");

        private const string ClosingPunctuation = "。，、！？；：）」』》”’…—";

        /// <summary>
        /// Keeps closing CJK punctuation on the same line as the preceding character by inserting a
        /// zero-width word joiner (U+2060); runtime panel text settings carry no CJK line-breaking rules.
        /// </summary>
        public static string GlueCjkDelta(string previous, string delta)
        {
            if (string.IsNullOrEmpty(delta)) return string.Empty;
            string glued = GlueCjk(delta);
            if (string.IsNullOrEmpty(previous) || ClosingPunctuation.IndexOf(delta[0]) < 0) return glued;
            char last = previous[previous.Length - 1];
            return last == '\u2060' || char.IsWhiteSpace(last) ? glued : "\u2060" + glued;
        }

        public static string GlueCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
            var builder = new System.Text.StringBuilder(text.Length + 8);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (i > 0 && ClosingPunctuation.IndexOf(c) >= 0 && text[i - 1] != '\u2060' && !char.IsWhiteSpace(text[i - 1]))
                    builder.Append('\u2060');
                builder.Append(c);
            }
            return builder.ToString();
        }
    }
}
