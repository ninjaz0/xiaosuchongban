using System;
using System.Threading;
using UnityEngine;
using UnityEngine.UIElements;
using Xiaosu.Core.Companion;

namespace Xiaosu.UI
{
    public sealed partial class CompanionUi
    {
        private VisualElement chatPanel, chatSafetySlot;
        private ScrollView chatScroll;
        private Label chatStatus, chatBadge, chatHint;
        private TextField chatInput;
        private Button chatSend, chatCancel, latest, retry;
        private string failedMessage;
        private Label pinnedEmergencyReply;
        private string pinnedNoticeId;
        private bool followChat = true, scrollQueued;
        private float lastScrollValue;
        private int chatFocusRequest;
        private ChatTurn activeTurn;
        private int chatMessageCount;

        /// <summary>One user message and its streamed reply. Cancelled is the UI-side gate.</summary>
        private sealed class ChatTurn
        {
            public readonly CancellationTokenSource Source = new CancellationTokenSource();
            public readonly Label Reply;
            public bool Cancelled;
            public bool Emergency;

            public ChatTurn(Label reply) => Reply = reply;
        }

        private void BuildChat()
        {
            chatPanel = CreateSurface("xs-card", "xs-chat", "xs-hidden");

            chatPanel.name = "chat";
            var header = UiKit.El("xs-row-between");
            header.style.flexShrink = 0;
            var titleRow = UiKit.El("xs-row");
            titleRow.Add(UiKit.Text(T("chat.title", "和晓苏说说话"), "xs-title"));
            chatBadge = UiKit.Text(T("chat.badge.offline", "离线脚本"), "xs-badge");
            titleRow.Add(chatBadge);
            header.Add(titleRow);
            var close = UiKit.Button(T("chat.close", "收起"), () => CloseChat(), "xs-btn-ghost", "xs-btn-small");
            header.Add(close);
            close.name = "chat-close";
            chatPanel.Add(header);

            chatSafetySlot = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            UiKit.Show(chatSafetySlot, false);
            chatSafetySlot.AddToClassList("xs-chat-safety");
            chatPanel.Add(chatSafetySlot);

            chatScroll = new ScrollView(ScrollViewMode.Vertical);
            chatScroll.AddToClassList("xs-chat-scroll");
            chatScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            chatHint = UiKit.Text(T("chat.empty", "说「先别问我」，它会马上收住；说「以后我专注时别问我」，它会记住。"), "xs-msg", "xs-msg--system");
            chatScroll.Add(chatHint);
            chatScroll.verticalScroller.valueChanged += value =>
            {
                float end = chatScroll.verticalScroller.highValue;
                if (value < lastScrollValue - 1 && value < end - 12) followChat = false;
                else if (value >= end - 2) followChat = true;
                lastScrollValue = value;
                if (latest != null) UiKit.Show(latest, !followChat);
            };
            chatPanel.Add(chatScroll);
            latest = UiKit.Button("回到最新", () => { followChat = true; UiKit.Show(latest, false); ScrollChatToEnd(); }, "xs-btn-secondary", "xs-btn-small");
            latest.name = "chat-latest";
            latest.style.alignSelf = Align.FlexEnd;
            UiKit.Show(latest, false);
            chatPanel.Add(latest);

            chatStatus = UiKit.Text(string.Empty, "xs-chat-status");
            var statusRow = UiKit.El("xs-row-between");
            statusRow.style.flexShrink = 0;
            statusRow.Add(chatStatus);
            retry = UiKit.Button("重新编辑", () =>
            {
                if (string.IsNullOrWhiteSpace(chatInput.value)) chatInput.value = failedMessage;
                chatInput.Focus();
                UiKit.Show(retry, false);
            }, "xs-btn-secondary", "xs-btn-small");
            UiKit.Show(retry, false);
            statusRow.Add(retry);
            chatPanel.Add(statusRow);

            var inputRow = UiKit.El("xs-row");
            inputRow.style.flexShrink = 0;
            chatInput = UiKit.Input(T("chat.placeholder", "想说什么都可以……"), 500);
            chatInput.RegisterCallback<KeyDownEvent>(OnChatKeyDown, TrickleDown.TrickleDown);
            inputRow.Add(chatInput);
            chatSend = UiKit.Button(T("chat.send", "发送"), Send);
            chatCancel = UiKit.Button(T("chat.cancel", "停下"), CancelTurn, "xs-btn-danger");
            chatInput.name = "chat-input";
            chatSend.name = "chat-send";
            chatCancel.name = "chat-stop";
            chatSend.SetEnabled(false);
            chatInput.RegisterValueChangedCallback(e =>
            {
                bool empty = string.IsNullOrWhiteSpace(e.newValue);
                chatSend.SetEnabled(!empty);
                UiKit.Show(retry, empty && failedMessage != null);
            });
            UiKit.Show(chatCancel, false);
            inputRow.Add(chatSend);
            inputRow.Add(chatCancel);
            chatPanel.Add(inputRow);

            overlay.Add(chatPanel);
        }

        public void ToggleChat()
        {
            if (IsChatOpen) CloseChat();
            else OpenChat();
        }

        public void OpenChat()
        {
            if (snapshot.Phase != CompanionPhase.Companion || UiKit.IsShown(restartDialog)) return;
            UiKit.Show(revealCard, false);
            UiKit.Show(profilePanel, false);
            UiKit.Show(chatPanel, true);
            UiKit.Show(focusMenu, false);
            RefreshChatHeader();
            SyncSafetyNotice();
            dockChat?.EnableInClassList("xs-dock-btn--on", true);
            host?.PanelsChanged();
            int request = ++chatFocusRequest;
            chatInput.schedule.Execute(() => { if (request == chatFocusRequest && IsChatOpen) chatInput.Focus(); });
        }

        public void CloseChat()
        {
            chatFocusRequest++;
            chatInput.Blur();
            UiKit.Show(chatPanel, false);
            dockChat?.EnableInClassList("xs-dock-btn--on", false);
            SyncSafetyNotice();
            host?.PanelsChanged();
        }

        private void OnChatKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
            if (!string.IsNullOrEmpty(Input.compositionString)) return; // IME is still composing
            evt.StopPropagation();
            Send();
        }

        private void RefreshChatHeader()
        {
            if (chatBadge == null) return;
            var model = snapshot.Model ?? new ModelStatusView();
            var fallback = model.Mode == LlmMode.LocalOpenAiCompatible ? T("chat.badge.local", "本地模型")
                : model.Mode == LlmMode.CloudOpenAiCompatible ? T("chat.badge.cloud", "云端联调")
                : T("chat.badge.offline", "离线脚本");
            chatBadge.text = model.Mode == LlmMode.CloudOpenAiCompatible ? "云端服务" :
                model.Mode == LlmMode.LocalOpenAiCompatible ? "本地模型" : "内置对话";
            chatBadge.tooltip = string.IsNullOrEmpty(model.Label) ? fallback : model.Label;
            var warn = model.Mode != LlmMode.OfflineScripted && !model.Ready;
            chatBadge.EnableInClassList("xs-badge--warn", warn || model.Mode == LlmMode.CloudOpenAiCompatible);
        }

        private async void Send()
        {
            if (service == null || activeTurn != null) return;
            var text = (chatInput.value ?? string.Empty).Trim();
            if (text.Length == 0) return;
            failedMessage = null;
            UiKit.Show(retry, false);
            chatInput.value = string.Empty;
            followChat = true;
            UiKit.Show(latest, false);

            UiKit.Show(chatHint, false);
            AddMessage(text, "xs-msg--user");
            var reply = AddMessage(string.Empty, "xs-msg--pet");
            UiKit.Show(reply, false);
            SetStreaming(true);
            chatStatus.text = T("chat.status.thinking", "晓苏在想……");

            var turn = new ChatTurn(reply);
            activeTurn = turn;
            RecordChatStart();
            host?.SetTalking(true);
            try
            {
                var result = await service.SendMessageAsync(text, evt => OnChatEvent(evt, reply, turn), turn.Source.Token);
                if (turn.Cancelled || result == null) return;
                RecordChatEnd(result.Status, result.Safety);
                switch (result.Status)
                {
                    case ChatTurnStatus.Completed:
                        PinEmergency(turn, result.SafetyNotice);
                        chatStatus.text = string.Empty;
                        // Late deltas may still be queued on the dispatcher; the final text is authoritative.
                        if (!string.IsNullOrEmpty(result.FullText))
                        {
                            RecordFirstChatText();
                            reply.text = UiKit.GlueCjk(result.FullText);
                        }
                        UiKit.Show(reply, !string.IsNullOrEmpty(reply.text) && !(turn.Emergency && pinnedEmergencyReply == reply));
                        turn.Cancelled = true; // freeze the bubble: queued deltas must not append twice
                        if (IsChatOpen) AnnounceSideEffects(result);
                        break;
                    case ChatTurnStatus.Cancelled:
                        ClearCancelledReply(turn);
                        chatStatus.text = T("chat.status.cancelled", "已停下");
                        break;
                    case ChatTurnStatus.Failed:
                        failedMessage = text;
                        UiKit.Show(retry, string.IsNullOrWhiteSpace(chatInput.value));
                        chatStatus.text = T("chat.status.failed", "这次没能回复");
                        AddMessage(string.IsNullOrEmpty(result.ErrorMessage) ? T("system.modelMissing", "没有连上本地模型。紧急求助提示仍然可用，也可以在设置里切回「离线脚本」。") : result.ErrorMessage, "xs-msg--system");
                        break;
                    case ChatTurnStatus.Rejected:
                        chatStatus.text = string.Empty;
                        break;
                }
            }
            catch (OperationCanceledException)
            {
                if (activeTurn == turn)
                {
                    ClearCancelledReply(turn);
                    RecordChatEnd(ChatTurnStatus.Cancelled);
                    chatStatus.text = T("chat.status.cancelled", "已停下");
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (activeTurn == turn)
                {
                    RecordChatEnd(ChatTurnStatus.Failed);
                    chatStatus.text = T("chat.status.failed", "这次没能回复");
                }
            }
            finally
            {
                if (activeTurn == turn)
                {
                    activeTurn = null;
                    SetStreaming(false);
                    host?.SetTalking(false);
                }
                turn.Source.Dispose();
                if (activeTurn == null) ScrollChatToEnd();
            }
        }

        private void OnChatEvent(ChatEvent evt, Label reply, ChatTurn turn)
        {
            // UI-side gate: once the user cancelled (or the final text landed), nothing from that turn
            // reaches the screen or the avatar.
            if (evt == null || turn.Cancelled) return;
            switch (evt.Kind)
            {
                case ChatEventKind.SafetyNotice:
                    PinEmergency(turn, evt.Safety);
                    break;
                case ChatEventKind.TextDelta:
                    if (!string.IsNullOrEmpty(evt.Text)) RecordFirstChatText();
                    if (!UiKit.IsShown(reply) && !(turn.Emergency && pinnedEmergencyReply == reply)) UiKit.Show(reply, true);
                    reply.text += UiKit.GlueCjkDelta(reply.text, evt.Text);
                    chatStatus.text = string.Empty;
                    ScrollChatToEnd();
                    break;
                case ChatEventKind.Emotion:
                    host?.PlayAvatar(null, evt.TagValue);
                    break;
                case ChatEventKind.Action:
                    host?.PlayAvatar(evt.TagValue, null);
                    break;
                case ChatEventKind.Failed:
                    if (!string.IsNullOrEmpty(evt.Text)) chatStatus.text = evt.Text;
                    break;
            }
        }

        private void CancelTurn() => CancelTurn(silent: false);

        private void CancelTurn(bool silent)
        {
            var turn = activeTurn;
            if (turn == null) return;
            activeTurn = null;
            ClearCancelledReply(turn);
            RecordChatEnd(ChatTurnStatus.Cancelled);
            try { turn.Source.Cancel(); }
            catch (ObjectDisposedException) { }
            SetStreaming(false);
            host?.SetTalking(false);
            if (!silent) chatStatus.text = T("chat.status.cancelled", "已停下");
        }

        private void ClearCancelledReply(ChatTurn turn)
        {
            turn.Cancelled = true;
            turn.Reply.text = string.Empty;
            UiKit.Show(turn.Reply, false);
            host?.PlayAvatar(AvatarActions.Idle, AvatarEmotions.Neutral);
        }

        private void AnnounceSideEffects(ChatTurnResult result)
        {
            if (result.HabitLearned != null)
                Toast(T("habits.title", "它学会的事") + "：" + result.HabitLearned.Behavior);
            if (result.MemorySaved != null)
                Toast(T("memories.title", "共同记忆") + "：" + result.MemorySaved.Text);
        }

        private void SetStreaming(bool streaming)
        {
            UiKit.Show(chatSend, !streaming);
            UiKit.Show(chatCancel, streaming);
        }

        private Label AddMessage(string text, string kind)
        {
            var label = UiKit.Text(text, "xs-msg", kind);
            label.selection.isSelectable = true;
            chatScroll.Add(label);
            chatMessageCount++;
            if (chatMessageCount > 80) chatScroll.RemoveAt(1);
            ScrollChatToEnd();
            return label;
        }

        private void ScrollChatToEnd()
        {
            if (!followChat || scrollQueued || !IsChatOpen) return;
            scrollQueued = true;
            chatScroll.schedule.Execute(() =>
            {
                scrollQueued = false;
                if (followChat && IsChatOpen) chatScroll.verticalScroller.value = chatScroll.verticalScroller.highValue;
            }).ExecuteLater(16);
        }

        private void PinEmergency(ChatTurn turn, SafetyNoticeView received)
        {
            if (received?.PausesPerformance != true) return;
            var current = service.GetSnapshot().ActiveSafetyNotice;
            if (current?.Id == received.Id)
            {
                if (pinnedEmergencyReply != turn.Reply) ReleasePinnedReply();
                turn.Emergency = true;
                pinnedEmergencyReply = turn.Reply;
                pinnedNoticeId = received.Id;
                UiKit.Show(turn.Reply, false);
            }
            PresentSafetyNotice(current);
        }

        private void ReleasePinnedReply()
        {
            if (pinnedEmergencyReply != null && !string.IsNullOrEmpty(pinnedEmergencyReply.text))
                UiKit.Show(pinnedEmergencyReply, true);
            pinnedEmergencyReply = null;
            pinnedNoticeId = null;
        }

        private void ShowInlineSafety(SafetyNoticeView notice)
        {
            UiKit.Show(chatSafetySlot, true);
            chatSafetySlot.Clear();
            chatSafetySlot.Add(BuildSafetyCard(notice, compact: true));
            chatPanel.style.height = 640; // FitPanels caps this to the current safe area.
        }

        private void ClearInlineSafety()
        {
            chatSafetySlot?.Clear();
            UiKit.Show(chatSafetySlot, false);
            if (chatPanel != null) chatPanel.style.height = StyleKeyword.Null;
        }
    }
}
