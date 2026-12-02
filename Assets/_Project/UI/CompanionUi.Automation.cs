using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using Xiaosu.Core;
using Xiaosu.Core.Companion;

namespace Xiaosu.UI
{
    /// <summary>Hooks used by the verification script runner. They call the same handlers as the panels.</summary>
    public sealed partial class CompanionUi
    {
        private bool measureChatTiming;
        private double chatStartedAt;
        private double? firstChatTextMs;

        public bool IsChatStreamingForAutomation => activeTurn != null;

        public void EnableChatTimingForAutomation() => measureChatTiming = true;

        private void RecordChatStart()
        {
            if (!measureChatTiming) return;
            chatStartedAt = Time.realtimeSinceStartupAsDouble;
            firstChatTextMs = null;
        }

        private void RecordFirstChatText()
        {
            if (measureChatTiming && !firstChatTextMs.HasValue)
                firstChatTextMs = (Time.realtimeSinceStartupAsDouble - chatStartedAt) * 1000;
        }

        private void RecordChatEnd(ChatTurnStatus status, SafetyResponse? safety = null)
        {
            if (!measureChatTiming) return;
            var elapsed = (Time.realtimeSinceStartupAsDouble - chatStartedAt) * 1000;
            Debug.Log(FormattableString.Invariant($"[Xiaosu][Auto] chat-result status={status} safety={safety} elapsedMs={elapsed:0.0}"));
        }

        public string DescribeChatProgress()
        {
            var reply = chatScroll.Children().OfType<Label>().LastOrDefault(label => label.ClassListContains("xs-msg--pet"));
            var first = firstChatTextMs?.ToString("0.0", CultureInfo.InvariantCulture) ?? "-";
            return $"chat-progress streaming={IsChatStreamingForAutomation} firstTextMs={first} chars={reply?.text?.Length ?? 0} status='{chatStatus.text}'";
        }

        public Task<ModelCheckResult> CheckModelFromAutomation() => CheckModel();

        public void SubmitChat(string text)
        {
            if (!IsChatOpen) OpenChat();
            chatInput.value = text ?? string.Empty;
            Send();
        }

        public void CancelChatTurn() => CancelTurn();

        public void SubmitControlForAutomation(string name)
        {
            var control = root.Query<Button>(name).ToList().FirstOrDefault(button => VisibleInTree(button));
            if (control == null || !control.enabledInHierarchy || control.worldBound.width <= 0 || !VisibleInTree(control))
                throw new InvalidOperationException("Unavailable control: " + name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = control;
            control.SendEvent(submit);
        }

        private static bool VisibleInTree(VisualElement element)
        {
            for (; element != null; element = element.parent)
                if (!UiKit.IsShown(element)) return false;
            return true;
        }

        public void EditFieldForAutomation(string name, string value)
        {
            var field = root.Q<TextField>(name);
            if (field == null || !field.enabledInHierarchy || !VisibleInTree(field)) throw new InvalidOperationException("Unavailable field: " + name);
            field.Focus();
            field.value = value;
        }

        public void VerifyFieldForAutomation(string name, string value)
        {
            var field = root.Q<TextField>(name);
            if (field == null || !VisibleInTree(field) || field.value != value)
                throw new InvalidOperationException("The field draft changed: " + name);
            tabBody.ScrollTo(field);
        }

        public void VerifyNoticeForAutomation(string expected)
        {
            bool inline = UiKit.IsShown(chatSafetySlot), global = UiKit.IsShown(safetyBanner);
            string location = inline ? "chat" : global ? "desktop" : "none";
            string actual = inline || global ? location + (shownNotice?.PausesPerformance == true ? "-urgent" : "-gentle") : "none";
            if (actual != expected || inline && global) throw new InvalidOperationException($"Expected {expected}, found {actual}");
            if (pinnedEmergencyReply != null && UiKit.IsShown(pinnedEmergencyReply))
                throw new InvalidOperationException("Urgent reply duplicated the active card.");
        }

        public string VerifyLayoutForAutomation()
        {
            int count = 0;
            foreach (var surface in new [] { onboardingCard, revealCard, chatPanel, profilePanel, restartDialog, safetyBanner, focusMenu, toast })
            {
                if (!UiKit.IsShown(surface)) continue;
                var bounds = surface.worldBound;
                if (!safeArea.Contains(bounds.min + Vector2.one) || !safeArea.Contains(bounds.max - Vector2.one))
                    throw new InvalidOperationException($"Surface outside safe area: {surface.name} {bounds} in {safeArea}");
                count++;
            }
            return $"layout-ok viewport={safeArea.width:0}x{safeArea.height:0} surfaces={count} dark={root.ClassListContains("xs-dark")} reduced={reduceMotion} chat={IsChatOpen} profile={IsProfileOpen} tab={currentTab} followChat={followChat} messages={chatScroll.contentContainer.childCount - 1}";
        }

        public void PopulateHistoryForAutomation(int count)
        {
            if (!IsChatOpen) OpenChat();
            UiKit.Show(chatHint, false);
            for (int i = 0; i < count; i++)
                AddMessage($"第 {i + 1} 条样例。这一段仅在测试窗口生成，用于测量长对话滚动时的帧间隔。" +
                    "傍晚，湖边的风吹过柳树。我们沿着堤岸走了一段路。", i % 2 == 0 ? "xs-msg--user" : "xs-msg--pet");
        }

        public void ScrollHistoryForAutomation(float fraction)
        {
            var scroller = chatScroll.verticalScroller;
            scroller.value = Mathf.Clamp01(fraction) * Mathf.Max(0, scroller.highValue);
        }

        public void SubmitAppearanceForAutomation(string appearanceId)
        {
            var choice = tabBody.Q<Button>("appearance-" + appearanceId);
            if (!IsProfileOpen || choice == null || !choice.enabledInHierarchy)
                throw new System.InvalidOperationException("The appearance choice is unavailable.");
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = choice;
            choice.SendEvent(submit);
        }

        public void CloseRevealForAutomation()
        {
            UiKit.Show(revealCard, false);
            host?.PanelsChanged();
        }

        public void OpenRestartDialog() => ShowRestartDialog();

        public void CancelRestartDialog()
        {
            if (restarting) return;
            profilePanel.SetEnabled(true);
            UiKit.Show(restartDialog, false);
            host?.PanelsChanged();
        }

        public void ConfirmRestartFromAutomation() => _ = ConfirmRestart();

        /// <summary>Chat transcript as shown on screen (system notes included), newest last.</summary>
        public string DescribeChat()
        {
            var builder = new StringBuilder();
            foreach (var label in chatScroll.Children().OfType<Label>())
            {
                if (label.ClassListContains("xs-hidden") || string.IsNullOrEmpty(label.text)) continue;
                var who = label.ClassListContains("xs-msg--user") ? "user" : label.ClassListContains("xs-msg--pet") ? "pet" : "note";
                builder.Append('[').Append(who).Append("] ").Append(label.text).Append(" | ");
            }
            builder.Append("status=").Append(chatStatus.text);
            return builder.ToString();
        }
    }
}
