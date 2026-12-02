using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Xiaosu.Core.Companion;

namespace Xiaosu.UI
{
    /// <summary>
    /// All companion UI on one UI Toolkit panel: onboarding, egg hint, reveal card, speech bubble,
    /// control dock, status chips, chat, profile and settings, safety banner and toasts.
    /// The host positions the pet; the UI anchors its elements to the pet rectangle.
    /// </summary>
    public sealed partial class CompanionUi : MonoBehaviour
    {
        private ICompanionService service;
        private ICompanionUiHost host;
        private PanelSettings panelSettings;
        private UIDocument document;
        private VisualElement root, overlay, center, top;
        private CompanionSnapshot snapshot = new CompanionSnapshot();

        // anchored elements
        private VisualElement bubble, dock, status, eggHint, toast;
        private Label bubbleText, bubbleReason, eggHintText, toastText, timerText;
        private VisualElement timerChip, pausedChip, mutedChip;
        private Button dockChat, dockFocus, dockMute, dockPause, dockProfile;

        private Rect petRect = new Rect(0, 0, 1, 1);
        private Rect safeArea = new Rect(0, 0, 1, 1);
        private float uiScale = 1f;
        private float bubbleHideAt;
        private float bubbleShowAt = -1f;
        private string pendingBubbleText, pendingBubbleReason;
        private float pendingBubbleSeconds;
        private float toastHideAt;
        private float dockHideAt;
        private bool petHovered;

        public bool IsReady => root != null;
        public float Scale => uiScale;

        /// <summary>True while any panel that needs keyboard or deliberate attention is open.</summary>
        public bool HasOpenPanel =>
            UiKit.IsShown(onboardingCard) || UiKit.IsShown(revealCard) || UiKit.IsShown(chatPanel) ||
            UiKit.IsShown(profilePanel) || UiKit.IsShown(restartDialog) || UiKit.IsShown(focusMenu);

        public bool IsChatOpen => UiKit.IsShown(chatPanel);
        public bool IsProfileOpen => UiKit.IsShown(profilePanel);
        public bool IsTextInputFocused
        {
            get
            {
                for (var element = root?.focusController?.focusedElement as VisualElement; element != null; element = element.parent)
                    if (element is TextField) return true;
                return false;
            }
        }

        public static CompanionUi Create(Transform parent, ICompanionService service, ICompanionUiHost host, float scale)
        {
            var go = new GameObject("Companion UI");
            go.transform.SetParent(parent, false);
            var ui = go.AddComponent<CompanionUi>();
            ui.Initialize(service, host, scale);
            return ui;
        }

        private void Initialize(ICompanionService companion, ICompanionUiHost uiHost, float scale)
        {
            service = companion;
            host = uiHost;
            uiScale = Mathf.Max(1f, scale);

            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Xiaosu Panel";
            panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            panelSettings.scale = uiScale;
            panelSettings.clearColor = false;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("XiaosuRuntimeTheme");
            var textSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            var font = UiFonts.Load();
            if (font != null)
            {
                textSettings.defaultFontAsset = font;
                textSettings.fallbackFontAssets = new System.Collections.Generic.List<UnityEngine.TextCore.Text.FontAsset> { font };
            }
            panelSettings.textSettings = textSettings;

            // Add the document while inactive so its root is created with the panel settings in place.
            gameObject.SetActive(false);
            document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            gameObject.SetActive(true);

            root = document.rootVisualElement;
            if (root == null) throw new InvalidOperationException("UI Toolkit root was not created.");
            root.pickingMode = PickingMode.Ignore;
            root.AddToClassList("xs-root");
            var sheet = Resources.Load<StyleSheet>("XiaosuUI");
            if (sheet != null) root.styleSheets.Add(sheet);
            if (font != null) root.style.unityFontDefinition = FontDefinition.FromSDFFont(font);

            overlay = Layer("Overlay");
            center = Layer("Center");
            center.AddToClassList("xs-center");
            top = Layer("Top");
            root.Add(overlay);
            root.Add(center);
            root.Add(top);

            BuildBubble();
            BuildDock();
            BuildStatus();
            BuildEggHint();
            BuildToast();
            BuildOnboarding();
            BuildReveal();
            BuildChat();
            BuildProfile();
            BuildRestartDialog();
            BuildSafetyBanner();
            root.RegisterCallback<KeyDownEvent>(DismissOnEscape, TrickleDown.TrickleDown);
        }

        private void DismissOnEscape(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Escape || !string.IsNullOrEmpty(Input.compositionString)) return;
            if (UiKit.IsShown(restartDialog)) CancelRestartDialog();
            else if (UiKit.IsShown(focusMenu)) { UiKit.Show(focusMenu, false); host?.PanelsChanged(); }
            else if (IsProfileOpen) CloseProfile();
            else if (IsChatOpen) CloseChat();
            else if (IsRevealOpen) CloseRevealForAutomation();
            else return;
            evt.StopPropagation();
        }

        private static VisualElement Layer(string name)
        {
            var layer = UiKit.El("xs-layer");
            layer.name = name;
            layer.pickingMode = PickingMode.Ignore;
            return layer;
        }

        private string T(string key, string fallback) => service?.Text?.Get(key, fallback) ?? fallback;

        // ------------------------------------------------------------ host-facing API

        public void SetScale(float scale)
        {
            uiScale = Mathf.Max(1f, scale);
            if (panelSettings != null) panelSettings.scale = uiScale;
        }

        public Vector2 ScreenToPanel(Vector2 screenPixels) =>
            new Vector2(screenPixels.x / uiScale, (Screen.height - screenPixels.y) / uiScale);

        /// <summary>Screen rectangle in pixels (origin bottom-left) to panel space (origin top-left).</summary>
        public Rect ScreenRectToPanel(Rect screenRect)
        {
            var topLeft = ScreenToPanel(new Vector2(screenRect.xMin, screenRect.yMax));
            return new Rect(topLeft.x, topLeft.y, screenRect.width / uiScale, screenRect.height / uiScale);
        }

        public void SetPetRect(Rect screenRect) => petRect = ScreenRectToPanel(screenRect);
        public void SetSafeArea(Rect screenRect)
        {
            var next = ScreenRectToPanel(screenRect);
            if (safeArea == next) return;
            safeArea = next;
            layoutDirty = true;
            FitPanels();
        }

        public bool IsPointerOverUi(Vector2 screenPixels)
        {
            if (root?.panel == null) return false;
            var picked = root.panel.Pick(ScreenToPanel(screenPixels));
            return picked != null && picked != root;
        }

        public bool IsPointerOverDock(Vector2 screenPixels)
        {
            if (root?.panel == null || !UiKit.IsShown(dock)) return false;
            var picked = root.panel.Pick(ScreenToPanel(screenPixels));
            for (var element = picked; element != null; element = element.parent)
                if (element == dock) return true;
            return false;
        }

        public void SetPetHovered(bool hovered)
        {
            petHovered = hovered;
            if (hovered) dockHideAt = Time.unscaledTime + .45f;
        }

        public void ShowPhase(CompanionPhase phase)
        {
            UiKit.Show(onboardingCard, phase == CompanionPhase.Onboarding);
            UiKit.Show(eggHint, phase == CompanionPhase.EggReady);
            if (phase != CompanionPhase.Companion)
            {
                UiKit.Show(chatPanel, false);
                UiKit.Show(profilePanel, false);
                UiKit.Show(revealCard, false);
                UiKit.Show(dock, false);
                UiKit.Show(status, false);
                HideBubble();
            }
            if (phase == CompanionPhase.Onboarding) ResetOnboarding();
            host?.PanelsChanged();
        }

        public void HideEggHint() => UiKit.Show(eggHint, false);

        public void ShowBubble(string text, string reason, double seconds, int delayMs)
        {
            if (string.IsNullOrEmpty(text)) return;
            pendingBubbleText = text;
            pendingBubbleReason = reason;
            var duration = seconds > 0 ? (float)seconds : Mathf.Clamp(2.6f + text.Length * 0.13f, 3f, 9f);
            if (!string.IsNullOrEmpty(reason)) duration += 1.5f;
            pendingBubbleSeconds = duration;
            bubbleShowAt = Time.unscaledTime + Mathf.Max(0, delayMs) / 1000f;
            if (delayMs <= 0) FlushBubble();
        }

        public void HideBubble()
        {
            bubbleShowAt = -1f;
            UiKit.Show(bubble, false);
        }

        public bool IsBubbleVisible => UiKit.IsShown(bubble);

        public void Toast(string text, float seconds = 3.5f)
        {
            if (string.IsNullOrEmpty(text)) return;
            toastText.text = text;
            UiKit.Show(toast, true);
            toastHideAt = Time.unscaledTime + seconds;
        }

        public void Refresh(CompanionSnapshot state)
        {
            var previous = snapshot;
            snapshot = state ?? new CompanionSnapshot();
            var settings = snapshot.Settings ?? new CompanionSettings();
            dockMute.text = settings.Muted ? T("dock.unmute", "取消静音") : T("dock.mute", "静音");
            dockPause.text = settings.Paused ? T("dock.resume", "继续") : T("dock.pause", "暂停");
            dockMute.EnableInClassList("xs-dock-btn--on", settings.Muted);
            dockPause.EnableInClassList("xs-dock-btn--on", settings.Paused);
            var focusing = snapshot.Timer != null && snapshot.Timer.State != FocusState.Idle;
            dockFocus.text = focusing ? T("timer.stop", "结束计时") : T("dock.focus", "专注");
            dockFocus.EnableInClassList("xs-dock-btn--on", focusing);
            dockChat.EnableInClassList("xs-dock-btn--on", IsChatOpen);
            UiKit.Show(pausedChip, settings.Paused);
            UiKit.Show(mutedChip, settings.Muted);
            UiKit.Show(timerChip, focusing);
            RefreshChatHeader();
            PresentSafetyNotice(snapshot.ActiveSafetyNotice);
            if (IsProfileOpen)
            {
                if (currentTab == "settings") RefreshSettingsBindings();
                else if (currentTab == "mood")
                {
                    if (previous.MoodEntries.Count != snapshot.MoodEntries.Count) RenderMoodHistory();
                }
                else if ((currentTab == "habits" && HabitsChanged(previous, snapshot))
                    || (currentTab == "memories" && previous.Memories.Count != snapshot.Memories.Count)
                    || (currentTab == "profile" && (previous.Pet?.AppearanceId != snapshot.Pet?.AppearanceId
                        || previous.Personality?.CurrentExpressionInitiative != snapshot.Personality?.CurrentExpressionInitiative
                        || previous.Settings?.EvolutionMode != settings.EvolutionMode
                        || previous.Pet?.DaysTogether != snapshot.Pet?.DaysTogether))) RenderProfileTab();
            }
            if (!string.IsNullOrEmpty(snapshot.Notice) && previous.Notice != snapshot.Notice) Toast(snapshot.Notice, 6f);
        }

        private static bool HabitsChanged(CompanionSnapshot before, CompanionSnapshot after)
        {
            if (before.Habits.Count != after.Habits.Count) return true;
            for (int i = 0; i < after.Habits.Count; i++)
                if (before.Habits[i].Id != after.Habits[i].Id || before.Habits[i].Behavior != after.Habits[i].Behavior
                    || before.Habits[i].CreatedAt != after.Habits[i].CreatedAt) return true;
            return false;
        }

        // ------------------------------------------------------------ anchored widgets

        private void BuildBubble()
        {
            bubble = CreateSurface("xs-bubble", "xs-hidden");
            bubble.pickingMode = PickingMode.Ignore;
            bubbleText = UiKit.Text(string.Empty, "xs-bubble-text");
            bubbleReason = UiKit.Text(string.Empty, "xs-bubble-reason");
            bubbleText.pickingMode = PickingMode.Ignore;
            bubbleReason.pickingMode = PickingMode.Ignore;
            var tail = UiKit.El("xs-bubble-tail");
            tail.pickingMode = PickingMode.Ignore;
            bubble.Add(tail);
            bubble.Add(bubbleText);
            bubble.Add(bubbleReason);
            overlay.Add(bubble);
        }

        private void FlushBubble()
        {
            bubbleShowAt = -1f;
            bubbleText.text = UiKit.GlueCjk(pendingBubbleText);
            var hasReason = !string.IsNullOrEmpty(pendingBubbleReason);
            bubbleReason.text = hasReason ? T("bubble.reason", "为什么开口：") + pendingBubbleReason : string.Empty;
            UiKit.Show(bubbleReason, hasReason);
            UiKit.Show(bubble, true);
            bubbleHideAt = Time.unscaledTime + pendingBubbleSeconds;
        }

        private void BuildDock()
        {
            dock = CreateSurface("xs-dock", "xs-hidden");
            dock.style.flexDirection = FlexDirection.Column;
            dockChat = DockButton(T("dock.chat", "说话"), () => ToggleChat());
            dockFocus = DockButton(T("dock.focus", "专注"), OnDockFocus);
            dockMute = DockButton(T("dock.mute", "静音"), () => host?.ToggleMute());
            dockPause = DockButton(T("dock.pause", "暂停"), () => host?.TogglePause());
            dockProfile = DockButton(T("dock.profile", "档案"), () => ToggleProfile());
            dockChat.name = "dock-chat";
            dockProfile.name = "dock-profile";
            dockFocus.name = "dock-focus";
            dock.Add(dockChat);
            dock.Add(dockFocus);
            dock.Add(dockMute);
            dock.Add(dockPause);
            dock.Add(dockProfile);
            overlay.Add(dock);
        }

        private Button DockButton(string text, Action onClick)
        {
            var button = new Button(() =>
            {
                dockHideAt = Time.unscaledTime + 2.5f;
                onClick();
            }) { text = text };
            button.ClearClassList();
            button.AddToClassList("xs-dock-btn");
            return button;
        }

        private VisualElement focusMenu;

        public void OnDockFocus()
        {
            if (snapshot.Phase != CompanionPhase.Companion) return;
            if (snapshot.Timer != null && snapshot.Timer.State != FocusState.Idle)
            {
                host?.StopFocus();
                return;
            }
            if (focusMenu == null)
            {
                focusMenu = CreateSurface("xs-card", "xs-hidden");
                focusMenu.style.position = Position.Absolute;
                focusMenu.style.width = 250;
                focusMenu.style.paddingTop = 10;
                focusMenu.style.paddingBottom = 10;
                focusMenu.Add(UiKit.Text(T("timer.start", "开始专注"), "xs-section"));
                AddFocusPreset(T("timer.preset.pomodoro", "25 分钟专注 · 5 分钟休息"), 25, 5);
                AddFocusPreset(T("timer.preset.long", "50 分钟专注 · 10 分钟休息"), 50, 10);
                overlay.Add(focusMenu);
                UiKit.Show(focusMenu, false);
            }
            UiKit.Show(focusMenu, !UiKit.IsShown(focusMenu));
            host?.PanelsChanged();
        }

        private void AddFocusPreset(string label, int focus, int rest)
        {
            var button = UiKit.Button(label, () =>
            {
                UiKit.Show(focusMenu, false);
                host?.StartFocus(focus, rest);
                host?.PanelsChanged();
            }, "xs-btn-secondary");
            button.style.marginLeft = 0;
            button.style.marginTop = 4;
            button.name = "focus-" + focus;
            focusMenu.Add(button);
        }

        private void BuildStatus()
        {
            status = CreateSurface("xs-row", "xs-hidden");
            status.style.position = Position.Absolute;
            status.pickingMode = PickingMode.Ignore;
            timerChip = UiKit.El("xs-status");
            timerChip.style.position = Position.Relative;
            timerText = UiKit.Text(string.Empty, "xs-status-text");
            timerChip.Add(timerText);
            var stop = UiKit.Button("×", () => host?.StopFocus(), "xs-btn-ghost", "xs-btn-small");
            stop.style.marginLeft = 0;
            timerChip.Add(stop);
            pausedChip = Badge(T("dock.pause", "暂停") + "中");
            mutedChip = Badge(T("dock.mute", "静音"));
            status.Add(timerChip);
            status.Add(pausedChip);
            status.Add(mutedChip);
            overlay.Add(status);
        }

        private static VisualElement Badge(string text)
        {
            var badge = UiKit.Text(text, "xs-badge", "xs-hidden");
            badge.AddToClassList("xs-status-badge");
            badge.pickingMode = PickingMode.Ignore;
            return badge;
        }

        private void BuildEggHint()
        {
            eggHint = CreateSurface("xs-bubble", "xs-hidden");
            eggHint.pickingMode = PickingMode.Ignore;
            eggHintText = UiKit.Text(T("egg.hint", "点一下，打开它"), "xs-bubble-text");
            var later = UiKit.Text(T("egg.hintLater", "想好了再点也可以，它会一直在这儿。"), "xs-bubble-reason");
            var tail = UiKit.El("xs-bubble-tail");
            eggHint.Add(tail);
            eggHint.Add(eggHintText);
            eggHint.Add(later);
            foreach (var child in eggHint.Children()) child.pickingMode = PickingMode.Ignore;
            overlay.Add(eggHint);
        }

        private void BuildToast()
        {
            toast = CreateSurface("xs-toast", "xs-hidden");
            toast.pickingMode = PickingMode.Ignore;
            toastText = UiKit.Text(string.Empty, "xs-toast-text");
            toastText.pickingMode = PickingMode.Ignore;
            toast.Add(toastText);
            top.Add(toast);
        }

        // ------------------------------------------------------------ per-frame layout

        private void LateUpdate()
        {
            if (root == null) return;
            var now = Time.unscaledTime;
            foreach (var surface in surfaces) surface.Tick(now);
            if (bubbleShowAt >= 0f && now >= bubbleShowAt) FlushBubble();
            if (UiKit.IsShown(bubble) && now >= bubbleHideAt) UiKit.Show(bubble, false);
            if (UiKit.IsShown(toast) && now >= toastHideAt) UiKit.Show(toast, false);
            UpdateDockVisibility(now);
            UpdateTimerText();
            if (lastLaidOutPet != petRect || fittedArea != safeArea || layoutDirty)
            {
                layoutDirty = false;
                lastLaidOutPet = petRect;
                Layout();
            }
        }

        private void UpdateDockVisibility(float now)
        {
            if (snapshot.Phase != CompanionPhase.Companion)
            {
                UiKit.Show(dock, false);
                return;
            }
            var keep = !UiKit.IsShown(restartDialog) && (petHovered || IsChatOpen || IsProfileOpen || UiKit.IsShown(focusMenu) || now < dockHideAt);
            UiKit.Show(dock, keep);
            if (!keep && focusMenu != null) UiKit.Show(focusMenu, false);
            var statusVisible = UiKit.IsShown(timerChip) || UiKit.IsShown(pausedChip) || UiKit.IsShown(mutedChip);
            UiKit.Show(status, statusVisible);
        }

        private int lastTimerSecond = -1;
        private FocusState lastTimerState;

        private void UpdateTimerText()
        {
            if (!UiKit.IsShown(timerChip) || snapshot.Timer == null) return;
            var remaining = snapshot.Timer.PhaseEndsAt.HasValue ? snapshot.Timer.PhaseEndsAt.Value - DateTimeOffset.Now : TimeSpan.Zero;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            var seconds = (int)remaining.TotalSeconds;
            if (lastTimerState == snapshot.Timer.State && seconds == lastTimerSecond) return;
            lastTimerState = snapshot.Timer.State;
            lastTimerSecond = seconds;
            var label = lastTimerState == FocusState.Resting ? T("timer.resting", "休息中") : T("timer.focusing", "专注中");
            timerText.text = $"{label} {(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}";
        }

        private void Layout()
        {
            var width = Screen.width / uiScale;
            var height = Screen.height / uiScale;
            var cx = petRect.center.x;
            var petOnRight = cx > safeArea.center.x;

            FitPanels();

            var statusVisible = UiKit.IsShown(status);
            var statusWidth = Measure(status, 120f);
            status.style.left = Mathf.Clamp(cx - statusWidth / 2f, 4f, width - statusWidth - 4f);
            status.style.top = Mathf.Max(safeArea.yMin + 4f, petRect.yMin - 30f);

            PlaceAbove(bubble, cx, petRect.yMin - (statusVisible ? 42f : 8f), width, height);
            PlaceAbove(eggHint, cx, petRect.yMin - 8f, width, height);

            var dockWidth = Measure(dock, 64f);
            var dockHeight = Measure(dock, 220f, vertical: true);
            var dockLeft = petOnRight ? petRect.xMin - dockWidth - 6f : petRect.xMax + 6f;
            dock.style.left = Mathf.Clamp(dockLeft, 4f, width - dockWidth - 4f);
            dock.style.top = Mathf.Clamp(petRect.center.y - dockHeight / 2f, safeArea.yMin + 4f, safeArea.yMax - dockHeight - 4f);

            if (focusMenu != null && UiKit.IsShown(focusMenu))
            {
                var menuWidth = 250f;
                var left = petOnRight ? dock.resolvedStyle.left - menuWidth - 8f : dock.resolvedStyle.left + dockWidth + 8f;
                focusMenu.style.left = Mathf.Clamp(left, 4f, width - menuWidth - 4f);
                focusMenu.style.top = Mathf.Clamp(dock.resolvedStyle.top, safeArea.yMin + 4f, safeArea.yMax - 160f);
            }

            var sideOffset = (UiKit.IsShown(dock) ? dockWidth + 12f : 10f);
            PlaceSidePanel(chatPanel, 350f, Measure(chatPanel, 460f, vertical: true), petOnRight, sideOffset, width);
            PlaceSidePanel(revealCard, 330f, 300f, petOnRight, 18f, width);


        }

        private void PlaceAbove(VisualElement element, float centerX, float bottomY, float width, float height)
        {
            if (!UiKit.IsShown(element)) return;
            var elementWidth = Measure(element, 200f);
            var elementHeight = Measure(element, 54f, vertical: true);
            bool beside = bottomY - elementHeight < safeArea.yMin + 6;
            var left = beside ? (centerX < safeArea.center.x ? petRect.xMax + 6 : petRect.xMin - elementWidth - 6) : centerX - elementWidth / 2;
            element.style.left = Mathf.Clamp(left, safeArea.xMin + 6, Mathf.Max(safeArea.xMin + 6, safeArea.xMax - elementWidth - 6));
            element.style.bottom = height - (beside ? Mathf.Clamp(petRect.center.y, safeArea.yMin + elementHeight + 6, safeArea.yMax - 6) : bottomY);
            element.EnableInClassList("xs-bubble-beside", beside);
            element.style.top = StyleKeyword.Auto;
        }

        private void PlaceSidePanel(VisualElement panel, float panelWidth, float panelHeight, bool petOnRight, float offset, float width)
        {
            if (panel == null || !UiKit.IsShown(panel)) return;
            panelWidth = Measure(panel, Mathf.Min(panelWidth, safeArea.width - 16));
            var measuredHeight = Measure(panel, panelHeight, vertical: true);
            var left = petOnRight ? petRect.xMin - offset - panelWidth : petRect.xMax + offset;
            panel.style.left = Mathf.Clamp(left, safeArea.xMin + 6f, Mathf.Max(safeArea.xMin + 6f, safeArea.xMax - panelWidth - 6f));
            var desiredTop = petRect.yMax - measuredHeight;
            panel.style.top = Mathf.Clamp(desiredTop, safeArea.yMin + 6f, Mathf.Max(safeArea.yMin + 6f, safeArea.yMax - measuredHeight - 6f));
        }

        private static float Measure(VisualElement element, float fallback, bool vertical = false)
        {
            if (element == null) return fallback;
            var value = vertical ? element.resolvedStyle.height : element.resolvedStyle.width;
            return float.IsNaN(value) || value <= 1f ? fallback : value;
        }

        private readonly List<Surface> surfaces = new List<Surface>();
        private bool reduceMotion;
        private Rect fittedArea, lastLaidOutPet;
        private bool layoutDirty = true;

        private Surface CreateSurface(params string[] classes)
        {
            var surface = new Surface();
            foreach (var cls in classes) surface.AddToClassList(cls);
            surfaces.Add(surface);
            surface.RegisterCallback<GeometryChangedEvent>(_ => layoutDirty = true);
            surface.Reduced = reduceMotion;
            return surface;
        }

        public void ApplyDisplayPreferences(bool dark, bool reduced)
        {
            root.EnableInClassList("xs-dark", dark);
            root.EnableInClassList("xs-reduced", reduced);
            reduceMotion = reduced;
            foreach (var surface in surfaces) surface.Reduced = reduced;
        }

        private void FitPanels()
        {
            if (fittedArea == safeArea || safeArea.width <= 1 || safeArea.height <= 1) return;
            fittedArea = safeArea;
            float width = Mathf.Max(1, safeArea.width - 16), height = Mathf.Max(1, safeArea.height - 16);
            root.EnableInClassList("xs-compact", width < 480);
            center.style.left = safeArea.xMin;
            center.style.top = safeArea.yMin;
            center.style.width = safeArea.width;
            center.style.height = safeArea.height;
            center.style.right = StyleKeyword.Auto;
            center.style.bottom = StyleKeyword.Auto;
            onboardingCard.style.width = Mathf.Min(520, width);
            onboardingCard.style.maxHeight = height;
            restartDialog.style.width = Mathf.Min(440, width);
            restartDialog.style.maxHeight = height;
            profilePanel.style.width = Mathf.Min(660, width);
            profilePanel.style.height = Mathf.Min(600, height);
            chatPanel.style.width = Mathf.Min(350, width);
            chatPanel.style.maxHeight = height;
            revealCard.style.width = Mathf.Min(330, width);
            revealCard.style.maxHeight = height;
            safetyBanner.style.width = Mathf.Min(460, width);
            safetyBanner.style.maxHeight = height;
            safetyBanner.style.left = safeArea.center.x - Mathf.Min(460, width) / 2;
            safetyBanner.style.top = safeArea.yMin + 8;
            toast.style.width = Mathf.Min(420, width);
            toast.style.left = safeArea.center.x - Mathf.Min(420, width) / 2;
            toast.style.marginLeft = 0;
            toast.style.bottom = Screen.height / uiScale - safeArea.yMax + 16;
        }

        private void OnDestroy()
        {
            if (panelSettings != null)
            {
                if (panelSettings.textSettings != null) Destroy(panelSettings.textSettings);
                Destroy(panelSettings);
            }
        }
    }
}
