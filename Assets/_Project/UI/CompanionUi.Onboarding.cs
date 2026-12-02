using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using Xiaosu.Core.Companion;

namespace Xiaosu.UI
{
    public sealed partial class CompanionUi
    {
        private VisualElement onboardingCard, onboardingBody;
        private VisualElement revealCard;
        private Label revealName, revealTagline, revealLine;
        private VisualElement revealTraits;
        private OnboardingAnswers draft = new OnboardingAnswers();

        private void BuildOnboarding()
        {
            onboardingCard = CreateSurface("xs-card", "xs-hidden");
            onboardingCard.style.width = 520;
            onboardingCard.name = "welcome";
            onboardingBody = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            onboardingCard.Add(onboardingBody);
            center.Add(onboardingCard);
        }

        private void ResetOnboarding()
        {
            draft = new OnboardingAnswers();
            onboardingBody.Clear();
            onboardingBody.Add(UiKit.Text(T("onboarding.title", "领一颗蛋"), "xs-title"));
            onboardingBody.Add(UiKit.Text(T("onboarding.subtitle", "不用注册，也不用预约。下面每一项都可以跳过。"), "xs-subtitle"));

            var optionsBody = UiKit.El("xs-hidden");
            var disclosure = UiKit.Button("选择相处偏好（选填）", null, "xs-btn-ghost");
            disclosure.name = "preferences";
            disclosure.style.alignSelf = Align.FlexStart;
            disclosure.style.marginLeft = 0;
            disclosure.clicked += () =>
            {
                var show = !UiKit.IsShown(optionsBody);
                UiKit.Show(optionsBody, show);
                disclosure.text = show ? "收起相处偏好" : "选择相处偏好（选填）";
            };
            onboardingBody.Add(disclosure);
            onboardingBody.Add(optionsBody);

            var questions = service?.OnboardingQuestions;
            if (questions == null || questions.Count == 0) questions = FallbackQuestions();

            var toggles = questions.Where(q => q.Kind == "toggle").ToList();
            if (toggles.Count > 0)
            {
                optionsBody.Add(UiKit.Text(T("onboarding.section.boundaries", "相处边界 · 立刻生效，随时可改"), "xs-section"));
                foreach (var question in toggles)
                {
                    ApplyToggle(question.Id, question.DefaultToggle);
                    var id = question.Id;
                    optionsBody.Add(UiKit.SwitchRow(question.Label, question.Hint, question.DefaultToggle,
                        value => ApplyToggle(id, value), out _));
                }
            }

            var choices = questions.Where(q => q.Kind != "toggle").ToList();
            if (choices.Count > 0)
            {
                optionsBody.Add(UiKit.Text(T("onboarding.section.preferences", "相处偏好 · 只影响抽到谁的概率"), "xs-section"));
                foreach (var question in choices)
                {
                    optionsBody.Add(UiKit.Text(question.Label, "xs-text"));
                    var options = question.Options.Select(o => (o.Id, o.Label)).ToList();
                    var id = question.Id;
                    var chips = UiKit.Chips(options, PreferenceOptions.Any, value => ApplyChoice(id, value));
                    chips.style.marginBottom = 6;
                    optionsBody.Add(chips);
                }
            }

            onboardingBody.Add(UiKit.El("xs-divider"));
            onboardingBody.Add(UiKit.Text(T("onboarding.privacy", "档案、设置和记忆只保存在这台电脑上。"), "xs-muted"));

            var buttons = UiKit.El("xs-row");
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 12;
            var claim = UiKit.Button(T("onboarding.claim", "领这颗蛋"), null);
            claim.name = "claim";
            claim.clicked += async () =>
            {
                if (!claim.enabledSelf || host == null) return;
                claim.SetEnabled(false);
                claim.text = "正在领蛋…";
                draft.Skipped = draft.Tone == PreferenceOptions.Any && draft.Energy == PreferenceOptions.Any && draft.Closeness == PreferenceOptions.Any;
                try { await host.ClaimEgg(draft); }
                finally { claim.text = T("onboarding.claim", "领这颗蛋"); claim.SetEnabled(true); }
            };
            buttons.Add(claim);
            onboardingBody.Add(buttons);
        }

        private void ApplyToggle(string id, bool value)
        {
            if (id == "proactive_enabled") draft.ProactiveEnabled = value;
            else if (id == "quiet_while_focusing") draft.QuietWhileFocusing = value;
        }

        private void ApplyChoice(string id, string value)
        {
            switch (id)
            {
                case "tone": draft.Tone = value ?? PreferenceOptions.Any; break;
                case "energy": draft.Energy = value ?? PreferenceOptions.Any; break;
                case "closeness": draft.Closeness = value ?? PreferenceOptions.Any; break;
            }
        }

        private static IReadOnlyList<OnboardingQuestion> FallbackQuestions()
        {
            OnboardingOption O(string id, string label) => new OnboardingOption { Id = id, Label = label };
            return new[]
            {
                new OnboardingQuestion { Id = "proactive_enabled", Kind = "toggle", Label = "允许它偶尔主动和我说话", Hint = "默认关闭，之后随时可以在设置里改。" },
                new OnboardingQuestion { Id = "quiet_while_focusing", Kind = "toggle", Label = "我专注时请不要主动搭话" },
                new OnboardingQuestion { Id = "tone", Label = "希望它说话的感觉", Options = new[] { O("gentle", "温柔一点"), O("teasing", "偶尔逗我一下"), O("", "都可以") } },
                new OnboardingQuestion { Id = "energy", Label = "希望它的性子", Options = new[] { O("quiet", "安静一点"), O("lively", "活泼一点"), O("", "都可以") } },
                new OnboardingQuestion { Id = "closeness", Label = "希望它和你的距离", Options = new[] { O("clingy", "黏一点"), O("independent", "各忙各的"), O("", "都可以") } }
            };
        }

        // ------------------------------------------------------------ reveal

        private void BuildReveal()
        {
            revealCard = CreateSurface("xs-card", "xs-hidden");
            revealCard.style.position = Position.Absolute;
            revealCard.style.width = 330;
            revealCard.Add(UiKit.Text(T("egg.reveal.title", "你的晓苏出来了"), "xs-section"));
            revealName = UiKit.Text(string.Empty, "xs-title");
            revealTagline = UiKit.Text(string.Empty, "xs-subtitle");
            revealCard.Add(revealName);
            revealCard.Add(revealTagline);
            revealCard.Add(UiKit.Text(T("egg.reveal.traits", "初始性格"), "xs-muted"));
            revealTraits = UiKit.El("xs-wrap");
            revealTraits.style.marginTop = 4;
            revealCard.Add(revealTraits);
            revealLine = UiKit.Text(string.Empty, "xs-text");
            revealLine.style.marginTop = 10;
            revealLine.AddToClassList("xs-quote");
            revealCard.Add(revealLine);
            revealCard.Add(UiKit.El("xs-divider"));
            revealCard.Add(UiKit.Text(T("egg.reveal.note", "这是它的起点。相处久了，它会慢慢变化，但还是这一只。"), "xs-muted"));
            var start = UiKit.Button(T("egg.reveal.start", "让它在桌面待着"), () =>
            {
                UiKit.Show(revealCard, false);
                host?.PanelsChanged();
            });
            start.name = "reveal-close";
            start.style.marginTop = 12;
            start.style.marginLeft = 0;
            revealCard.Add(start);
            overlay.Add(revealCard);
        }

        public void ShowReveal(PetIdentity pet, string firstLine)
        {
            if (pet == null) return;
            var blind = host != null && host.BlindResearchMode;
            revealName.text = blind ? "晓苏（盲测中）" : pet.PresetName;
            revealTagline.text = blind ? string.Empty : pet.Tagline;
            revealTraits.Clear();
            if (!blind) foreach (var trait in pet.TraitLabels ?? new string[0]) revealTraits.Add(UiKit.Text(trait, "xs-trait"));
            revealLine.text = string.IsNullOrEmpty(firstLine) ? string.Empty : "「" + firstLine + "」";
            UiKit.Show(revealLine, !string.IsNullOrEmpty(firstLine));
            UiKit.Show(revealCard, true);
            host?.PanelsChanged();
        }

        public bool IsRevealOpen => UiKit.IsShown(revealCard);
    }
}
