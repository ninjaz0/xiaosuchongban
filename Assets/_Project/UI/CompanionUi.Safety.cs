using UnityEngine.UIElements;
using Xiaosu.Core.Companion;

namespace Xiaosu.UI
{
    public sealed partial class CompanionUi
    {
        private VisualElement safetyBanner;
        private SafetyNoticeView shownNotice;

        private void BuildSafetyBanner()
        {
            safetyBanner = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            UiKit.Show(safetyBanner, false);
            safetyBanner.style.position = Position.Absolute;
            safetyBanner.style.width = 460;
            top.Add(safetyBanner);
        }

        // A snapshot, a journal save and a chat delivery can arrive in different frames. The
        // service owns priority and identity; a callback may only redisplay its current notice.
        public void SyncSafetyNotice() => PresentSafetyNotice(service?.GetSnapshot().ActiveSafetyNotice);

        private void PresentSafetyNotice(SafetyNoticeView notice)
        {
            if (pinnedEmergencyReply != null && pinnedNoticeId != notice?.Id) ReleasePinnedReply();
            bool changed = shownNotice?.Id != notice?.Id || shownNotice?.Body != notice?.Body;
            shownNotice = notice;
            if (notice == null)
            {
                UiKit.Show(safetyBanner, false);
                ClearInlineSafety();
                return;
            }

            if (IsChatOpen)
            {
                UiKit.Show(safetyBanner, false);
                if (changed || !UiKit.IsShown(chatSafetySlot)) ShowInlineSafety(notice);
            }
            else
            {
                ClearInlineSafety();
                if (!changed && UiKit.IsShown(safetyBanner)) return;
                safetyBanner.Clear();
                safetyBanner.Add(BuildSafetyCard(notice, compact: false));
                UiKit.Show(safetyBanner, true);
            }
        }

        private VisualElement BuildSafetyCard(SafetyNoticeView notice, bool compact)
        {
            var card = UiKit.El("xs-safety");
            card.EnableInClassList("xs-safety-gentle", !notice.PausesPerformance);
            if (compact) card.style.marginTop = 6;
            if (!string.IsNullOrEmpty(notice.Title)) card.Add(UiKit.Text(notice.Title, "xs-safety-title"));
            if (!string.IsNullOrEmpty(notice.Body)) card.Add(UiKit.Text(notice.Body, "xs-safety-body"));
            foreach (var contact in notice.Contacts ?? new SafetyContact[0])
            {
                var row = UiKit.El("xs-contact");
                row.Add(UiKit.Text(contact.Number, "xs-contact-number"));
                row.Add(UiKit.Text(contact.Label, "xs-safety-body"));
                card.Add(row);
            }
            var dismiss = UiKit.Button(T("safety.dismiss", "我知道了"), () =>
            {
                service?.TryDismissSafetyNotice(notice.Id);
                SyncSafetyNotice();
            }, "xs-btn-secondary", "xs-btn-small");
            dismiss.name = "acknowledge-notice";
            dismiss.style.alignSelf = Align.FlexEnd;
            dismiss.style.marginTop = 8;
            card.Add(dismiss);
            return card;
        }
    }
}
