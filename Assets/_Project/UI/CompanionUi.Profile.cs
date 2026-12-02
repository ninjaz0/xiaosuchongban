using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;
using Xiaosu.Core.Companion;

namespace Xiaosu.UI
{
    public sealed partial class CompanionUi
    {
        private static readonly string[] Tabs = { "profile", "settings", "habits", "memories", "mood", "privacy" };

        private VisualElement profilePanel, tabRow, restartDialog, restartBody;
        private ScrollView tabBody;
        private string currentTab = "profile";
        private string moodChoice;
        private string moodNoteDraft = string.Empty;
        private bool savingAppearance, savingMood, restarting, researchExpanded;
        private int listLimit = 20;
        private readonly System.Collections.Generic.List<Action<CompanionSettings>> settingBindings = new System.Collections.Generic.List<Action<CompanionSettings>>();
        private LlmMode? draftMode;
        private bool connectionExpanded, checkingConnection;
        private string draftLocalUrl, draftLocalModel, draftCloudUrl, draftCloudModel;
        private Label connectionStatus;
        private Button applyConnection;
        private TextField moodField;
        private VisualElement moodHistory;
        private Button moodSave;

        private void BuildProfile()
        {
            profilePanel = CreateSurface("xs-card", "xs-panel", "xs-hidden");
            profilePanel.name = "profile";
            var header = UiKit.El("xs-row-between");
            header.Add(UiKit.Text(T("panel.title", "晓苏的档案"), "xs-title"));
            header.Add(UiKit.Button(T("chat.close", "收起"), CloseProfile, "xs-btn-ghost", "xs-btn-small"));
            profilePanel.Add(header);

            tabRow = UiKit.El("xs-tabs");
            foreach (var tab in Tabs)
            {
                var id = tab;
                var button = new Button(() => SelectTab(id)) { text = T("tab." + tab, TabFallback(tab)), name = "tab-" + tab };
                button.ClearClassList();
                button.AddToClassList("xs-tab");
                tabRow.Add(button);
            }
            profilePanel.Add(tabRow);

            tabBody = new ScrollView(ScrollViewMode.Vertical);
            tabBody.AddToClassList("xs-tab-body");
            tabBody.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            profilePanel.Add(tabBody);
            center.Add(profilePanel);
        }

        private static string TabFallback(string tab)
        {
            switch (tab)
            {
                case "settings": return "设置";
                case "habits": return "习惯";
                case "memories": return "记忆";
                case "mood": return "心情";
                case "privacy": return "数据与隐私";
                default: return "档案";
            }
        }

        public void ToggleProfile()
        {
            if (UiKit.IsShown(restartDialog)) return;
            if (IsProfileOpen) CloseProfile();
            else OpenProfile();
        }

        public void OpenProfile(string tab = null)
        {
            if (snapshot.Phase != CompanionPhase.Companion || UiKit.IsShown(restartDialog)) return;
            if (!string.IsNullOrEmpty(tab)) currentTab = tab;
            UiKit.Show(revealCard, false);
            chatFocusRequest++;
            chatInput.Blur();
            UiKit.Show(chatPanel, false);
            dockChat.EnableInClassList("xs-dock-btn--on", false);
            UiKit.Show(profilePanel, true);
            RefreshSafetyBanner();
            UiKit.Show(focusMenu, false);
            SelectTab(currentTab);
            host?.PanelsChanged();
        }

        public void CloseProfile()
        {
            if (restarting || UiKit.IsShown(restartDialog)) return;
            UiKit.Show(profilePanel, false);
            UiKit.Show(restartDialog, false);
            host?.PanelsChanged();
        }

        private void SelectTab(string tab)
        {
            currentTab = tab;
            listLimit = 20;
            tabBody.scrollOffset = Vector2.zero;
            foreach (var child in tabRow.Children())
                child.EnableInClassList("xs-tab--on", child.name == "tab-" + tab);
            RenderProfileTab();
        }

        private void RenderProfileTab()
        {
            if (tabBody == null) return;
            settingBindings.Clear();
            tabBody.Clear();
            switch (currentTab)
            {
                case "settings": RenderSettings(); break;
                case "habits": RenderHabits(); break;
                case "memories": RenderMemories(); break;
                case "mood": RenderMood(); break;
                case "privacy": RenderPrivacy(); break;
                default: RenderPetProfile(); break;
            }
        }

        // ------------------------------------------------------------ profile + growth

        private void RenderPetProfile()
        {
            var pet = snapshot.Pet;
            if (pet == null)
            {
                tabBody.Add(UiKit.Text("……", "xs-muted"));
                return;
            }
            var blind = host != null && host.BlindResearchMode;
            tabBody.Add(UiKit.Text(blind ? "晓苏（盲测中）" : pet.PresetName, "xs-title"));
            if (!blind)
            {
                tabBody.Add(UiKit.Text(pet.Tagline, "xs-subtitle"));
                tabBody.Add(UiKit.Text(T("profile.traits", "初始性格"), "xs-section"));
                var traits = UiKit.El("xs-wrap");
                foreach (var trait in pet.TraitLabels ?? new string[0]) traits.Add(UiKit.Text(trait, "xs-trait"));
                tabBody.Add(traits);
            }
            var hatched = pet.HatchedAt == default ? "—" : pet.HatchedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            tabBody.Add(UiKit.Text($"{T("profile.hatchedAt", "开蛋于")} {hatched} · {T("profile.days", "已相处 {days} 天").Replace("{days}", pet.DaysTogether.ToString())}", "xs-muted"));
            if (!blind) RenderAppearancePicker(pet.AppearanceId);

            var report = SafeReport();
            tabBody.Add(UiKit.Text(T("profile.growth.title", "表达主动性"), "xs-section"));
            if (report != null)
            {
                var meter = UiKit.El("xs-meter");
                var fill = UiKit.El("xs-meter-fill");
                fill.style.width = Length.Percent(Mathf.Clamp(report.Current, 0, 100));
                var mark = UiKit.El("xs-meter-mark");
                mark.style.left = Length.Percent(Mathf.Clamp(report.Initial, 0, 100));
                meter.Add(fill);
                meter.Add(mark);
                tabBody.Add(meter);
                tabBody.Add(UiKit.Text(
                    $"{T("profile.growth.initial", "开蛋时")} {report.Initial}（{TierLabel(report.InitialTier)}） → {T("profile.growth.current", "现在")} {report.Current}（{TierLabel(report.CurrentTier)}）  ·  范围 {report.Min}–{report.Max}",
                    "xs-text"));
                tabBody.Add(UiKit.Text(T("profile.growth.evidence", "变化来自"), "xs-muted"));
                var evidence = (report.Evidence ?? Array.Empty<EvolutionEvidence>()).Reverse().Take(8).ToList();
                if (evidence.Count == 0) tabBody.Add(UiKit.Text(T("profile.growth.empty", "还没有记录到变化。"), "xs-muted"));
                foreach (var item in evidence)
                {
                    var row = UiKit.El("xs-list-item");
                    row.Add(UiKit.Text($"{item.At.ToLocalTime():MM-dd HH:mm}  {item.Label}", "xs-text", "xs-grow"));
                    var delta = item.Applied ? (item.Delta >= 0 ? "+" + item.Delta : item.Delta.ToString()) : "未生效";
                    row.Add(UiKit.Text(delta, "xs-badge"));
                    tabBody.Add(row);
                }
            }

            var research = UiKit.Button(researchExpanded ? "收起研究工具" : "研究工具…", () =>
            {
                researchExpanded = !researchExpanded;
                RenderProfileTab();
            }, "xs-btn-ghost", "xs-btn-small");
            research.style.alignSelf = Align.FlexStart;
            tabBody.Add(research);
            if (!researchExpanded) return;
            tabBody.Add(UiKit.Text(T("profile.research.title", "研究模式（M0 对照）"), "xs-section"));
            var mode = snapshot.Settings?.EvolutionMode ?? EvolutionMode.Evolving;
            tabBody.Add(UiKit.Chips(new[]
            {
                (EvolutionMode.Evolving.ToString(), T("profile.research.evolving", "可成长组")),
                (EvolutionMode.Fixed.ToString(), T("profile.research.fixed", "固定人格组"))
            }, mode.ToString(), value => _ = EditSettings(s => s.EvolutionMode = value == EvolutionMode.Fixed.ToString() ? EvolutionMode.Fixed : EvolutionMode.Evolving)));
            var simulate = UiKit.El("xs-row");
            simulate.style.marginTop = 6;
            var positive = UiKit.Button(T("profile.research.simulatePositive", "模拟一天积极相处"), () => _ = Simulate(true), "xs-btn-secondary", "xs-btn-small");
            positive.style.marginLeft = 0;
            simulate.Add(positive);
            simulate.Add(UiKit.Button(T("profile.research.simulateNegative", "模拟一天冷淡相处"), () => _ = Simulate(false), "xs-btn-secondary", "xs-btn-small"));
            tabBody.Add(simulate);
            tabBody.Add(UiKit.SwitchRow("盲测外观", "所有人格使用同一中性外观并隐藏人格名，用于同外观对照（A02）。只影响本机显示。",
                host != null && host.BlindResearchMode, value =>
                {
                    if (host != null) host.BlindResearchMode = value;
                    RenderProfileTab();
                }, out _));
            tabBody.Add(UiKit.Text(T("profile.research.note", "仅用于对照实验，每次变化都有记录且受上限约束。"), "xs-muted"));
        }

        private void RenderAppearancePicker(string current)
        {
            tabBody.Add(UiKit.Text(T("profile.appearance", "外观配色"), "xs-section"));
            var choices = UiKit.El("xs-wrap");
            void AddChoice(string id, string label)
            {
                var button = UiKit.Button(T("appearance." + id, label), () => _ = SelectAppearance(id, choices), "xs-chip");
                button.name = "appearance-" + id;
                button.EnableInClassList("xs-chip--on", current == id);
                choices.Add(button);
            }
            AddChoice(AppearanceIds.LakeCyan, "西湖青");
            AddChoice(AppearanceIds.LotusPink, "藕荷粉");
            AddChoice(AppearanceIds.MoonWhite, "月白");
            AddChoice(AppearanceIds.WillowGreen, "柳绿");
            choices.SetEnabled(!savingAppearance);
            tabBody.Add(choices);
        }

        private async Task SelectAppearance(string id, VisualElement choices)
        {
            if (savingAppearance || snapshot.Pet?.AppearanceId == id) return;
            savingAppearance = true;
            choices.SetEnabled(false);
            try { await Run(() => service.ChangeAppearanceAsync(id, CancellationToken.None)); }
            finally
            {
                savingAppearance = false;
                if (profilePanel.panel != null && IsProfileOpen && currentTab == "profile") RenderProfileTab();
            }
        }

        private EvolutionReport SafeReport()
        {
            try { return service?.GetEvolutionReport(); }
            catch (Exception exception)
            {
                Debug.LogWarning($"[Xiaosu] Evolution report unavailable: {exception.Message}");
                return null;
            }
        }

        private static string TierLabel(string tier) =>
            tier == InitiativeTiers.High ? "高" : tier == InitiativeTiers.Mid ? "中" : "低";

        private async Task Simulate(bool positive)
        {
            try
            {
                var report = await service.SimulateResearchDayAsync(positive, CancellationToken.None);
                Toast($"{T("profile.growth.title", "表达主动性")}：{report.Initial} → {report.Current}");
                RenderProfileTab();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Toast(exception.Message);
            }
        }

        // ------------------------------------------------------------ settings

        private void RenderSettings()
        {
            var settings = snapshot.Settings ?? new CompanionSettings();
            SwitchSetting(T("settings.proactive", "允许主动互动"), T("settings.proactive.hint", "只在约定好的时候开口。"),
                s => s.ProactiveEnabled, value => _ = EditSettings(s => s.ProactiveEnabled = value));
            var quietRow = SwitchSetting(T("settings.quietFocus", "专注时请勿主动搭话"), null,
                s => s.QuietWhileFocusing, value => _ = EditSettings(s => s.QuietWhileFocusing = value));
            settingBindings.Add(s => UiKit.Show(quietRow, s.ProactiveEnabled));
            SwitchSetting(T("settings.mute", "静音"), null, s => s.Muted, _ => host?.ToggleMute());
            SwitchSetting(T("settings.pause", "暂停主动活动"), null, s => s.Paused, _ => host?.TogglePause());
            SwitchSetting(T("settings.alwaysOnTop", "保持在最上层"), null,
                s => s.AlwaysOnTop, value => _ = EditSettings(s => s.AlwaysOnTop = value));
            tabBody.Add(UiKit.Text(T("settings.scale", "大小"), "xs-section"));
            string Size(float scale) => scale < 0.9f ? "small" : scale > 1.1f ? "large" : "medium";
            var sizes = UiKit.Chips(new[] { ("small", "小"), ("medium", "中"), ("large", "大") }, Size(settings.AvatarScale),
                value => _ = EditSettings(s => s.AvatarScale = value == "small" ? 0.75f : value == "large" ? 1.25f : 1f));
            settingBindings.Add(s => UiKit.SelectChip(sizes, Size(s.AvatarScale)));
            tabBody.Add(sizes);
            var disclosure = UiKit.Button(connectionExpanded ? "收起对话设置" : "更改对话方式…", null, "xs-btn-secondary");
            disclosure.name = "model-options";
            disclosure.style.alignSelf = Align.FlexStart;
            disclosure.style.marginTop = 12;
            disclosure.clicked += () => { connectionExpanded = !connectionExpanded; RenderProfileTab(); };
            tabBody.Add(disclosure);
            connectionStatus = UiKit.Text(string.Empty, "xs-muted");
            tabBody.Add(connectionStatus);
            if (connectionExpanded)
            {
                var mode = draftMode ?? settings.LlmMode;
                tabBody.Add(UiKit.Chips(new[] {
                    (LlmMode.OfflineScripted.ToString(), "内置对话"), (LlmMode.LocalOpenAiCompatible.ToString(), "本地模型"),
                    (LlmMode.CloudOpenAiCompatible.ToString(), "云端服务")
                }, mode.ToString(), id => { draftMode = (LlmMode)Enum.Parse(typeof(LlmMode), id); RenderProfileTab(); }));
                if (mode != LlmMode.OfflineScripted)
                {
                    bool cloud = mode == LlmMode.CloudOpenAiCompatible;
                    var url = UiKit.Input("服务地址", 200);
                    var model = UiKit.Input("模型名称", 100);
                    url.name = "model-url";
                    model.name = "model-name";
                    url.value = cloud ? draftCloudUrl ?? settings.CloudBaseUrl : draftLocalUrl ?? settings.LocalBaseUrl;
                    model.value = cloud ? draftCloudModel ?? settings.CloudModel : draftLocalModel ?? settings.LocalModel;
                    url.RegisterValueChangedCallback(e => { if (cloud) draftCloudUrl = e.newValue; else draftLocalUrl = e.newValue; });
                    model.RegisterValueChangedCallback(e => { if (cloud) draftCloudModel = e.newValue; else draftLocalModel = e.newValue; });
                    tabBody.Add(UiKit.Text("服务地址", "xs-muted")); tabBody.Add(url);
                    tabBody.Add(UiKit.Text("模型名称", "xs-muted")); tabBody.Add(model);
                    if (cloud)
                    {
                        tabBody.Add(UiKit.Text(T("settings.model.cloudWarning", "此服务会收到消息、最近对话、已保存的习惯与相关记忆。"), "xs-text"));
                        tabBody.Add(UiKit.Text("连接时使用已配置的密钥，macOS 可能询问是否允许读取晓苏的钥匙串项目。", "xs-muted"));
                    }
                }
                applyConnection = UiKit.Button(checkingConnection ? "正在检查…" : mode == LlmMode.OfflineScripted ? "使用内置对话" : "启用并检查连接",
                    () => _ = ApplyConnection(mode), "xs-btn-secondary");
                applyConnection.name = "model-apply";
                applyConnection.SetEnabled(!checkingConnection);
                tabBody.Add(applyConnection);
            }
            RefreshSettingsBindings();
        }

        private VisualElement SwitchSetting(string label, string hint, Func<CompanionSettings, bool> read, Action<bool> change)
        {
            var row = UiKit.SwitchRow(label, hint, read(snapshot.Settings), change, out var track);
            tabBody.Add(row);
            settingBindings.Add(s => UiKit.SetSwitch(track, read(s)));
            return row;
        }

        private void RefreshSettingsBindings()
        {
            var settings = snapshot.Settings;
            if (settings == null) return;
            foreach (var bind in settingBindings) bind(settings);
            if (connectionStatus == null) return;
            var mode = settings.LlmMode == LlmMode.OfflineScripted ? "内置对话" :
                settings.LlmMode == LlmMode.LocalOpenAiCompatible ? "本地模型" : "云端服务";
            connectionStatus.text = "当前使用" + mode + (settings.LlmMode == LlmMode.OfflineScripted ? "，无需联网。" : " · " + snapshot.Model?.Message);
        }

        private async Task ApplyConnection(LlmMode mode)
        {
            if (checkingConnection) return;
            checkingConnection = true;
            applyConnection.SetEnabled(false);
            applyConnection.text = "正在应用…";
            try
            {
                string url = mode == LlmMode.CloudOpenAiCompatible ? draftCloudUrl : draftLocalUrl;
                string model = mode == LlmMode.CloudOpenAiCompatible ? draftCloudModel : draftLocalModel;
                await service.UpdateSettingsAsync(settings =>
                {
                    settings.LlmMode = mode;
                    if (mode == LlmMode.CloudOpenAiCompatible)
                    {
                        settings.CloudBaseUrl = (url ?? settings.CloudBaseUrl).Trim();
                        settings.CloudModel = (model ?? settings.CloudModel).Trim();
                    }
                    else if (mode == LlmMode.LocalOpenAiCompatible)
                    {
                        settings.LocalBaseUrl = (url ?? settings.LocalBaseUrl).Trim();
                        settings.LocalModel = (model ?? settings.LocalModel).Trim();
                    }
                }, CancellationToken.None);
                if (mode != LlmMode.OfflineScripted) await CheckModel();
            }
            catch (Exception exception) { Toast(exception.Message); }
            finally
            {
                checkingConnection = false;
                if (IsProfileOpen && currentTab == "settings") RenderProfileTab();
            }
        }

        private async Task<ModelCheckResult> CheckModel()
        {
            try
            {
                var result = await service.CheckModelAsync(CancellationToken.None);
                Toast(result.Ok ? $"{result.Message}（{result.LatencyMs:0} ms）" : result.Message, 5f);
                return result;
            }
            catch (Exception exception)
            {
                Toast(exception.Message, 5f);
                return null;
            }
        }

        private async Task EditSettings(Action<CompanionSettings> edit)
        {
            if (service == null) return;
            try
            {
                await service.UpdateSettingsAsync(edit, CancellationToken.None);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Toast(exception.Message);
            }
        }

        // ------------------------------------------------------------ habits, memories, mood

        private void RenderHabits()
        {
            tabBody.Add(UiKit.Text(T("habits.title", "它学会的事"), "xs-section"));
            var habits = snapshot.Habits ?? Array.Empty<HabitView>();
            if (habits.Count == 0) tabBody.Add(UiKit.Text(T("habits.empty", "还没有学会什么。可以对它说「以后我专注时别问我」。"), "xs-muted"));
            foreach (var habit in habits.Take(listLimit))
            {
                var row = UiKit.El("xs-list-item");
                var texts = UiKit.El("xs-grow");
                texts.Add(UiKit.Text($"{habit.TriggerLabel} · {habit.Behavior}", "xs-text"));
                var source = habit.Source == "inferred" ? T("habits.source.inferred", "推测，可纠正") : T("habits.source.explicit", "你明确说过");
                texts.Add(UiKit.Text($"{source} · {habit.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm}", "xs-muted"));
                row.Add(texts);
                var id = habit.Id;
                AddRemoval(row, "撤销", () => service.RemoveHabitAsync(id, CancellationToken.None));
                tabBody.Add(row);
            }
            MoreRows(tabBody, habits.Count);
        }

        private void RenderMemories()
        {
            tabBody.Add(UiKit.Text(T("memories.title", "共同记忆"), "xs-section"));
            var memories = snapshot.Memories ?? Array.Empty<MemoryView>();
            if (memories.Count == 0) tabBody.Add(UiKit.Text(T("memories.empty", "只有你明确让它记住的内容才会保存，例如「记住这周我在准备答辩」。"), "xs-muted"));
            foreach (var memory in memories.Take(listLimit))
            {
                var row = UiKit.El("xs-list-item");
                var texts = UiKit.El("xs-grow");
                texts.Add(UiKit.Text(memory.Text, "xs-text"));
                texts.Add(UiKit.Text($"{memory.CreatedAt.ToLocalTime():yyyy-MM-dd HH:mm}", "xs-muted"));
                row.Add(texts);
                var id = memory.Id;
                AddRemoval(row, "删除", () => service.DeleteMemoryAsync(id, CancellationToken.None));
                tabBody.Add(row);
            }
            MoreRows(tabBody, memories.Count);
        }

        private void RenderMood()
        {
            tabBody.Add(UiKit.Text(T("mood.title", "心情记录"), "xs-section"));
            tabBody.Add(UiKit.Text(T("mood.subtitle", "只记你选择记下的心情，只存在这台电脑上。"), "xs-muted"));
            var moods = MoodIds.All.Select(id => (id, T("mood.label." + id, id))).ToList();
            var choices = UiKit.Chips(moods, moodChoice, value => { moodChoice = value; moodSave.SetEnabled(!savingMood); });
            tabBody.Add(choices);
            var row = UiKit.El("xs-row");
            row.style.marginTop = 6;
            var note = UiKit.Input(T("mood.note.placeholder", "写一句也可以（选填）"), 200);
            moodField = note;
            note.name = "mood-note";
            note.value = moodNoteDraft;
            note.RegisterValueChangedCallback(evt => moodNoteDraft = evt.newValue);
            row.Add(note);
            moodSave = UiKit.Button(T("mood.save", "记下来"), () => _ = SaveMood(), "xs-btn-small");
            moodSave.name = "mood-save";
            moodSave.SetEnabled(!savingMood && moodChoice != null);
            row.Add(moodSave);
            tabBody.Add(row);

            moodHistory = new VisualElement();
            tabBody.Add(moodHistory);
            RenderMoodHistory();
        }

        private void RenderMoodHistory()
        {
            moodHistory.Clear();
            var entries = snapshot.MoodEntries ?? Array.Empty<MoodEntryView>();
            if (entries.Count == 0) moodHistory.Add(UiKit.Text(T("mood.empty", "还没有记录。"), "xs-muted"));
            foreach (var entry in entries.OrderByDescending(e => e.CreatedAt).Take(listLimit))
            {
                var item = UiKit.El("xs-list-item");
                var texts = UiKit.El("xs-grow");
                var label = string.IsNullOrEmpty(entry.MoodLabel) ? T("mood.label." + entry.MoodId, entry.MoodId) : entry.MoodLabel;
                texts.Add(UiKit.Text($"{entry.CreatedAt.ToLocalTime():MM-dd HH:mm} · {label}", "xs-text"));
                if (!string.IsNullOrEmpty(entry.Note)) texts.Add(UiKit.Text(entry.Note, "xs-muted"));
                item.Add(texts);
                var id = entry.Id;
                AddRemoval(item, "删除", () => service.DeleteMoodEntryAsync(id, CancellationToken.None));
                moodHistory.Add(item);
            }
            MoreRows(moodHistory, entries.Count);
        }

        private void MoreRows(VisualElement parent, int count)
        {
            if (count <= listLimit) return;
            parent.Add(UiKit.Button("显示更多", () =>
            {
                listLimit += 20;
                if (currentTab == "mood") RenderMoodHistory(); else RenderProfileTab();
            }, "xs-btn-secondary"));
        }

        private void AddRemoval(VisualElement row, string verb, Func<Task> remove)
        {
            var actions = UiKit.El("xs-wrap");
            var initial = UiKit.Button(verb, null, "xs-btn-ghost", "xs-btn-small");
            initial.name = "remove-item";
            var keep = UiKit.Button("保留", null, "xs-btn-secondary", "xs-btn-small");
            var confirm = UiKit.Button("确认" + verb, null, "xs-btn-danger", "xs-btn-small");
            keep.name = "keep-item";
            confirm.name = "confirm-remove";
            void Ask(bool ask)
            {
                UiKit.Show(initial, !ask);
                UiKit.Show(keep, ask);
                UiKit.Show(confirm, ask);
            }
            initial.clicked += () => { Ask(true); keep.Focus(); };
            keep.clicked += () => { Ask(false); initial.Focus(); };
            confirm.clicked += async () =>
            {
                actions.SetEnabled(false);
                try { await remove(); }
                catch (Exception exception) { Toast(exception.Message); }
                finally { actions.SetEnabled(true); }
            };
            actions.Add(initial); actions.Add(keep); actions.Add(confirm);
            Ask(false);
            row.Add(actions);
        }

        private async Task SaveMood()
        {
            if (savingMood || moodChoice == null) return;
            savingMood = true;
            var submitted = moodNoteDraft;
            moodSave.SetEnabled(false);
            try
            {
                var result = await service.AddMoodEntryAsync(moodChoice, moodNoteDraft ?? string.Empty, CancellationToken.None);
                if (moodNoteDraft == submitted) { moodNoteDraft = string.Empty; moodField.SetValueWithoutNotify(string.Empty); }
                if (result?.SafetyNotice != null) ShowGlobalSafety(result.SafetyNotice);
                else Toast("已记下此刻的心情");
            }
            catch (Exception exception) { Toast(exception.Message); }
            finally { savingMood = false; moodSave.SetEnabled(true); }
        }

        private async Task Run(Func<Task> action)
        {
            try { await action(); }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Toast(exception.Message);
            }
        }

        // ------------------------------------------------------------ privacy + restart

        private void RenderPrivacy()
        {
            tabBody.Add(UiKit.Text(T("privacy.title", "数据与隐私"), "xs-section"));
            tabBody.Add(UiKit.Text(T("privacy.local", "角色档案、设置、习惯、记忆和心情记录只保存在这台电脑："), "xs-text"));
            var path = UiKit.Text(service?.DataDirectory ?? string.Empty, "xs-muted");
            path.selection.isSelectable = true;
            tabBody.Add(path);
            tabBody.Add(UiKit.Text("跟随窗口时，晓苏只用到窗口边框的位置。", "xs-text"));
            tabBody.Add(UiKit.Text(T("privacy.chat", "聊天原文不写入磁盘，退出后清空。"), "xs-text"));
            tabBody.Add(UiKit.Text(T("privacy.offline", "离线脚本模式不联网。紧急求助提示在任何模式下都能显示。"), "xs-text"));
            var row = UiKit.El("xs-row");
            row.style.marginTop = 12;
            var open = UiKit.Button(T("privacy.openFolder", "打开数据文件夹"), () => host?.OpenDataFolder(), "xs-btn-secondary");
            open.style.marginLeft = 0;
            row.Add(open);
            row.Add(UiKit.Button(T("privacy.restart", "重新开始……"), ShowRestartDialog, "xs-btn-danger"));
            tabBody.Add(row);
        }

        private void BuildRestartDialog()
        {
            restartDialog = CreateSurface("xs-card", "xs-hidden");
            restartDialog.style.width = 440;
            restartDialog.style.position = Position.Absolute;
            restartBody = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            restartDialog.Add(restartBody);
            center.Add(restartDialog);
        }

        private void ShowRestartDialog()
        {
            RestartImpact impact;
            try { impact = service.DescribeRestartImpact(); }
            catch (Exception exception)
            {
                Toast(exception.Message);
                return;
            }
            restartBody.Clear();
            restartBody.Add(UiKit.Text(T("restart.title", "要重新开始吗？"), "xs-title"));
            if (!string.IsNullOrEmpty(impact.PetSummary)) restartBody.Add(UiKit.Text(impact.PetSummary, "xs-subtitle"));
            restartBody.Add(UiKit.Text($"已相处 {impact.DaysTogether} 天 · 习惯 {impact.HabitCount} 条 · 记忆 {impact.MemoryCount} 条 · 心情 {impact.MoodEntryCount} 条", "xs-muted"));
            restartBody.Add(UiKit.Text(T("restart.delete", "会删除"), "xs-section"));
            foreach (var item in impact.WillBeDeleted ?? Array.Empty<string>()) restartBody.Add(UiKit.Text("· " + item, "xs-text"));
            restartBody.Add(UiKit.Text(T("restart.keep", "会保留"), "xs-section"));
            foreach (var item in impact.WillBeKept ?? Array.Empty<string>()) restartBody.Add(UiKit.Text("· " + item, "xs-text"));
            restartBody.Add(UiKit.El("xs-divider"));
            restartBody.Add(UiKit.Text(T("restart.note", "旧角色留档与恢复仍在设计中，本原型不会保留旧角色。"), "xs-muted"));
            var buttons = UiKit.El("xs-row");
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 12;
            buttons.Add(UiKit.Button(T("restart.cancel", "先不了"), () =>
            {
                CancelRestartDialog();
            }, "xs-btn-ghost"));
            buttons.Add(UiKit.Button(T("restart.confirm", "确认重新开始"), () => _ = ConfirmRestart(), "xs-btn-danger"));
            restartBody.Add(buttons);
            profilePanel.SetEnabled(false);
            UiKit.Show(restartDialog, true);
            buttons[0].Focus();
            host?.PanelsChanged();
        }

        private async Task ConfirmRestart()
        {
            if (restarting || !UiKit.IsShown(restartDialog)) return;
            restarting = true;
            restartBody.SetEnabled(false);
            try
            {
                await service.RestartAsync(CancellationToken.None);
                CancelTurn(silent: true);
                ClearChat();
                moodNoteDraft = string.Empty;
                moodChoice = null;
                if (host != null) host.BlindResearchMode = false;
                currentTab = "profile";
                researchExpanded = connectionExpanded = false;
                draftMode = null;
                draftLocalUrl = draftLocalModel = draftCloudUrl = draftCloudModel = null;
                UiKit.Show(restartDialog, false);
                UiKit.Show(profilePanel, false);
            }
            catch (Exception exception) { Toast(exception.Message); }
            finally
            {
                restarting = false;
                restartBody.SetEnabled(true);
                profilePanel.SetEnabled(true);
                host?.PanelsChanged();
            }
        }

        private void ClearChat()
        {
            failedMessage = null;
            UiKit.Show(retry, false);
            chatInput.value = string.Empty;
            followChat = true;
            UiKit.Show(latest, false);
            chatScroll.Clear();
            chatScroll.Add(chatHint);
            UiKit.Show(chatHint, true);
            chatMessageCount = 0;
            ClearInlineSafety();
            chatStatus.text = string.Empty;
        }
    }
}
