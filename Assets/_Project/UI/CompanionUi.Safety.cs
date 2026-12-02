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

        /// <summary>Shows a safety notice outside the chat (mood journal, or chat closed). Works without any model.</summary>
        public void ShowGlobalSafety(SafetyNoticeView notice)
        {
            if (notice == null) return;
            shownNotice = notice;
            safetyBanner.Clear();
            safetyBanner.Add(BuildSafetyCard(notice, compact: false));
            UiKit.Show(safetyBanner, true);
        }

        private void RefreshSafetyBanner()
        {
            var notice = snapshot.ActiveSafetyNotice;
            if (notice == null)
            {
                shownNotice = null;
                UiKit.Show(safetyBanner, false);
                ClearInlineSafety();
                return;
            }
            if (IsChatOpen)
            {
                UiKit.Show(safetyBanner, false);
                if (notice.PausesPerformance && chatSafetySlot != null && chatSafetySlot.childCount == 0) ShowInlineSafety(notice);
                return;
            }
            if (!notice.PausesPerformance && !UiKit.IsShown(safetyBanner)) return;
            if (shownNotice?.Title != notice.Title || shownNotice?.Body != notice.Body || !UiKit.IsShown(safetyBanner)) ShowGlobalSafety(notice);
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
                service?.DismissSafetyNotice();
                shownNotice = null;
                UiKit.Show(safetyBanner, false);
                ClearInlineSafety();
            }, "xs-btn-secondary", "xs-btn-small");
            dismiss.style.alignSelf = Align.FlexEnd;
            dismiss.style.marginTop = 8;
            card.Add(dismiss);
            return card;
        }
    }
}
