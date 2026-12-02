using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Xiaosu.Avatar.Graybox;
using Xiaosu.Core.Companion;
using Xiaosu.Platform;
using Xiaosu.Platform.Desktop;
using Xiaosu.UI;

namespace Xiaosu.Bootstrap.Desktop
{
    /// <summary>
    /// Composition root of the macOS desktop prototype. Owns the overlay window, the graybox avatar,
    /// the UI and the companion service, and translates pointer input into companion events.
    /// All companion rules live in the service; this class only presents and routes.
    /// </summary>
    public sealed class XiaosuDesktopApp : MonoBehaviour, ICompanionUiHost
    {
        private const float PetHeightPoints = 170f;
        private const float EggHeightPoints = 118f;
        private const float DragThresholdPoints = 6f;
        private const float AttachTolerancePoints = 42f;
        private static readonly Vector2 OffscreenAutomationPointer = new Vector2(-10000f, -10000f);

        [SerializeField] private Material litMaterial;

        private readonly MainThreadDispatcher dispatcher = new MainThreadDispatcher();
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly TrackedWindow[] windowBuffer = new TrackedWindow[48];

        private ICompanionService service;
        private IDesktopOverlay overlay;
        private Camera cam;
        private CompanionUi ui;
        private CompanionSounds sounds;
        private Transform stage;
        private GrayboxAvatar avatar;
        private string avatarAppearance;
        private CancellationTokenSource appearanceLoad;
        private GrayboxEgg egg;
        private CompanionSnapshot snapshot = new CompanionSnapshot();
        private CompanionPhase shownPhase = CompanionPhase.Loading;
        private float avatarScale = 1f;

        private Vector2 feet;
        private bool feetInitialized;
        private bool falling;
        private float fallVelocity;
        private bool fallReportsDrop;
        private bool hatching;
        private float popStart = -10f;

        private bool pointerWasDown;
        private bool pressOnPet, pressOnEgg, dragging;
        private Vector2 pressPosition, dragOffset, lastPointer, dragVelocity;

        private int attachedWindowId;
        private float attachedOffsetX;
        private Vector2 attachedSize;
        private float lastWindowResize = -10f;
        private float nextWindowPoll;

        private float nextTick;
        private float talkFrom, talkUntil;
        private bool chatTalking;
        private bool quitting;

        public void Configure(Material material) => litMaterial = material;

        // ------------------------------------------------------------ lifecycle

        private void Awake()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            SetupCamera();
            SetupLighting();
            stage = new GameObject("Stage").transform;
            stage.SetParent(transform, false);
            sounds = new CompanionSounds(gameObject);
            overlay = DesktopOverlayFactory.Create();
            var data = DataDirectoryOverride() ?? Path.Combine(Application.persistentDataPath, "companion");
            var content = Path.Combine(Application.streamingAssetsPath, "Xiaosu", "Content");
            service = CompanionServiceFactory.Create(new CompanionServiceOptions
            {
                DataDirectory = data,
                ContentDirectory = content,
                Dispatcher = dispatcher,
                Clock = new SystemClock()
            });
        }

        private async void Start()
        {
            try
            {
                // The player window must exist before it can become a transparent overlay.
                await Awaitable.NextFrameAsync(lifetime.Token);
                await Awaitable.NextFrameAsync(lifetime.Token);
                var automation = DesktopAutomation.FromCommandLine();
                automationActive = automation != null;
                realInputVerification = automation?.RealInput == true;
                if (automationActive && Environment.GetCommandLineArgs().Contains("-xiaosuWindowed"))
                    overlay = new WindowedDesktopOverlay();
                overlay.Initialize(alwaysOnTop: true);
                var native = overlay.IsNative;
                if (automationActive && !realInputVerification) overlay.SetClickThrough(true);
                Debug.Log($"[Xiaosu] Desktop overlay native={native} scale={overlay.BackingScale} screen={Screen.width}x{Screen.height}");

                await service.InitializeAsync(lifetime.Token);
                ui = CompanionUi.Create(transform, service, this, overlay.BackingScale);
                var initialArea = overlay.VisibleArea;
                ui.SetSafeArea(new Rect(initialArea.X, initialArea.Y, initialArea.Width, initialArea.Height));
                ReadDisplayPreferences();
                if (automationActive) ui.EnableChatTimingForAutomation();
                overlay.ConfigureMenu(new[]
                {
                    service.Text.Get("menu.openChat", "和晓苏说话"),
                    service.Text.Get("dock.focus", "专注"),
                    service.Text.Get("menu.mute", "静音"),
                    service.Text.Get("menu.pause", "暂停"),
                    service.Text.Get("menu.profile", "档案与设置"),
                    service.Text.Get("menu.quit", "退出晓苏")
                });
                service.StateChanged += OnStateChanged;
                OnStateChanged();
                if (service.Phase == CompanionPhase.Companion) PresentReaction(service.OnAppResumed());
                if (automation != null) StartCoroutine(automation.Run(this));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                ui?.Toast("晓苏没能启动：" + exception.Message, 10f);
            }
        }

        /// <summary>-xiaosuData DIR keeps verification runs away from the user's real companion data.</summary>
        private static string DataDirectoryOverride()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-xiaosuData");
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        private void OnDestroy()
        {
            lifetime.Cancel();
            if (service != null)
            {
                service.StateChanged -= OnStateChanged;
                service.Dispose();
                service = null;
            }
            overlay?.Dispose();
            overlay = null;
            lifetime.Dispose();
        }

        // ------------------------------------------------------------ setup

        private void SetupCamera()
        {
            var go = new GameObject("Overlay Camera");
            go.transform.SetParent(transform, false);
            cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 6000f;
            cam.transform.position = new Vector3(0f, 0f, -3000f);
            go.AddComponent<AudioListener>();
        }

        private void SetupLighting()
        {
            var key = new GameObject("Key Light").AddComponent<Light>();
            key.transform.SetParent(transform, false);
            key.type = LightType.Directional;
            key.intensity = 1.05f;
            key.color = new Color(1f, 0.97f, 0.92f);
            key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.Euler(32f, -28f, 0f);

            var fill = new GameObject("Fill Light").AddComponent<Light>();
            fill.transform.SetParent(transform, false);
            fill.type = LightType.Directional;
            fill.intensity = 0.35f;
            fill.color = new Color(0.85f, 0.92f, 1f);
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(10f, 35f, 0f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            var ambient = new Color(0.58f, 0.58f, 0.62f);
            RenderSettings.ambientLight = ambient;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(ambient);
            RenderSettings.ambientProbe = probe;
        }

        // ------------------------------------------------------------ state

        private void OnStateChanged()
        {
            if (service == null || ui == null) return;
            snapshot = service.GetSnapshot() ?? new CompanionSnapshot();
            if (snapshot.Phase != shownPhase) EnterPhase(snapshot.Phase);
            ApplySettings(snapshot.Settings ?? new CompanionSettings());
            if (avatar != null && snapshot.Personality != null) ApplyTemperament(snapshot.Personality);
            if (avatar != null && snapshot.Pet != null) RefreshAppearance();
            ui.Refresh(snapshot);
        }

        private void EnterPhase(CompanionPhase phase)
        {
            shownPhase = phase;
            ui.ShowPhase(phase);
            switch (phase)
            {
                case CompanionPhase.Onboarding:
                    DestroyPet();
                    DestroyEgg();
                    feetInitialized = false;
                    break;
                case CompanionPhase.EggReady:
                    DestroyPet();
                    EnsureEgg();
                    break;
                case CompanionPhase.Companion:
                    EnsurePet();
                    if (!hatching) DestroyEgg();
                    break;
            }
        }

        private void EnsureEgg()
        {
            if (egg == null) egg = GrayboxEgg.Create(stage, litMaterial);
            egg.ReducedMotion = reduceMotion;
            if (!feetInitialized)
            {
                feet = DefaultFeet();
                feetInitialized = true;
            }
        }

        private void DestroyEgg()
        {
            if (egg == null) return;
            Destroy(egg.gameObject);
            egg = null;
        }

        private void EnsurePet()
        {
            var appearance = DesiredAppearance;
            if (avatar == null)
            {
                avatar = GrayboxAvatar.Create(stage, litMaterial, appearance);
                avatar.ReducedMotion = reduceMotion;
                avatarAppearance = appearance;
                if (!hatching) { hatchPop = false; popStart = Time.unscaledTime; }
            }
            if (snapshot.Personality != null) ApplyTemperament(snapshot.Personality);
            if (!feetInitialized)
            {
                feet = DefaultFeet();
                feetInitialized = true;
            }
        }

        private void DestroyPet()
        {
            if (avatar == null) return;
            appearanceLoad?.Cancel();
            avatar.Dispose();
            avatar = null;
            attachedWindowId = 0;
            dragging = falling = false;
        }

        private void ApplyTemperament(PersonalityView personality)
        {
            var lively = Mathf.Clamp01((personality.Current?.QuietLively ?? 50) / 100f);
            avatar.SetTemperament(Mathf.Lerp(0.78f, 1.28f, lively), Mathf.Lerp(0.72f, 1.32f, lively));
        }

        private void ApplySettings(CompanionSettings settings)
        {
            overlay.SetAlwaysOnTop(settings.AlwaysOnTop);
            sounds.Muted = settings.Muted;
            AudioListener.volume = settings.Muted ? 0f : 1f;
            overlay.SetMenuChecked(DesktopCommand.ToggleMute, settings.Muted);
            overlay.SetMenuChecked(DesktopCommand.TogglePause, settings.Paused);
            var timerState = snapshot.Timer?.State ?? FocusState.Idle;
            if (menuTimer != timerState)
            {
                menuTimer = timerState;
                overlay.SetMenuTitle(DesktopCommand.Focus, timerState == FocusState.Idle ? "开始专注…" : "结束计时");
                overlay.SetMenuChecked(DesktopCommand.Focus, timerState != FocusState.Idle);
            }
            avatarScale = Mathf.Clamp(settings.AvatarScale <= 0f ? 1f : settings.AvatarScale, 0.6f, 1.5f);
            if (avatar == null || dragging || falling) return;
            if (settings.Paused && avatar.CurrentAction != AvatarActions.Sleep) avatar.PlayAction(AvatarActions.Sleep);
            else if (!settings.Paused && avatar.CurrentAction == AvatarActions.Sleep) avatar.PlayAction(AvatarActions.Idle);
            if (snapshot.PerformancePaused) avatar.SetExpression(AvatarEmotions.Calm);
        }

        // ------------------------------------------------------------ frame loop

        private FocusState? menuTimer;
        private bool loggedLayout;
        private bool reduceMotion, hasPanelFocus;
        private DesktopPreferences? appliedPreferences, verificationPreferences;
        private float nextPreferenceRead;

        private void ReadDisplayPreferences()
        {
            nextPreferenceRead = Time.unscaledTime + 0.5f;
            var prefs = verificationPreferences ?? overlay.Preferences;
            if (appliedPreferences == prefs) return;
            appliedPreferences = prefs;
            reduceMotion = (prefs & DesktopPreferences.ReduceMotion) != 0;
            ui.ApplyDisplayPreferences((prefs & DesktopPreferences.Dark) != 0, reduceMotion);
            if (avatar != null) avatar.ReducedMotion = reduceMotion;
            if (egg != null) egg.ReducedMotion = reduceMotion;
        }

        private void Update()
        {
            dispatcher.Drain();
            UpdateCamera();
            if (ui == null || overlay == null) return;
            if (Time.unscaledTime >= nextPreferenceRead) ReadDisplayPreferences();
            var area = overlay.VisibleArea;
            if (!loggedLayout && Time.unscaledTime > 3f)
            {
                loggedLayout = true;
                Debug.Log($"[Xiaosu] Layout screen={Screen.width}x{Screen.height} visible=({area.X},{area.Y},{area.Width},{area.Height}) native={overlay.IsNative}");
            }
            ui.SetSafeArea(new Rect(area.X, area.Y, area.Width, area.Height));
            PollMenu();
            HandlePointer();
            UpdateFalling(area);
            UpdateWindowFollow(area);
            UpdatePlacement(area);
            TickService();
            UpdateTalking();
        }

        private void UpdateCamera()
        {
            if (cam == null) return;
            cam.orthographicSize = Mathf.Max(1f, Screen.height / 2f);
        }

        private Vector3 ScreenToWorld(Vector2 screen) => new Vector3(screen.x - Screen.width / 2f, screen.y - Screen.height / 2f, 0f);

        private float Points(float value) => value * (overlay?.BackingScale ?? 1f);

        private float PetUnit => Points(PetHeightPoints) * avatarScale / GrayboxAvatar.ModelHeight;
        private float EggUnit => Points(EggHeightPoints) * avatarScale / GrayboxEgg.ModelHeight;

        private Vector2 DefaultFeet()
        {
            var area = overlay.VisibleArea;
            return new Vector2(area.Right - Points(230f), area.Y + Points(2f));
        }

        private void HandlePointer()
        {
            Vector2 pointer;
            bool down;
            if (injectedPointer.HasValue)
            {
                pointer = injectedPointer.Value;
                down = injectedDown;
            }
            else if (automationActive && !realInputVerification)
            {
                if (lastPointer == OffscreenAutomationPointer) return;
                pointer = OffscreenAutomationPointer;
                down = false;
            }
            else
            {
                if (!overlay.TryGetPointer(out var px, out var py, out down)) return;
                pointer = new Vector2(px, py);
            }
            var world = ScreenToWorld(pointer);
            var petVisible = avatar != null && !hatching;
            var overPet = petVisible && avatar.HitTest(world);
            var overEgg = egg != null && egg.gameObject.activeSelf && egg.HitTest(world);
            var overUi = ui.IsPointerOverUi(pointer);

            egg?.SetHover(overEgg);
            ui.SetPetHovered(overPet || ui.IsPointerOverDock(pointer));
            if (avatar != null)
            {
                var head = new Vector2(feet.x, feet.y + PetUnit * 1.45f);
                avatar.SetLookTarget(Vector2.Distance(pointer, head) < Points(650f) ? world : (Vector3?)null);
            }

            var pressed = down && !pointerWasDown;
            var released = !down && pointerWasDown;
            if (pressed && !overUi)
            {
                pressOnPet = overPet;
                pressOnEgg = overEgg;
                pressPosition = pointer;
                dragOffset = pointer - feet;
            }
            if (down && (pressOnPet || pressOnEgg) && !dragging && (pointer - pressPosition).magnitude > Points(DragThresholdPoints)) BeginDrag();
            if (dragging)
            {
                var dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
                dragVelocity = Vector2.Lerp(dragVelocity, (pointer - lastPointer) / dt, 0.25f);
                feet = pointer - dragOffset;
                var bounds = overlay.VisibleArea;
                var halfWidth = avatar != null ? PetUnit * GrayboxAvatar.ModelHalfWidth : EggUnit * .6f;
                var bodyHeight = avatar != null ? PetUnit * GrayboxAvatar.ModelHeight : EggUnit * GrayboxEgg.ModelHeight;
                feet.x = Mathf.Clamp(feet.x, bounds.X + halfWidth, bounds.Right - halfWidth);
                feet.y = Mathf.Clamp(feet.y, bounds.Y, bounds.Top - bodyHeight);
                avatar?.SetDragVelocity(dragVelocity);
            }
            if (released)
            {
                if (dragging) EndDrag();
                else if (pressOnPet && overPet) OnPetClicked();
                else if (pressOnEgg && overEgg) OpenEgg();
                pressOnPet = pressOnEgg = false;
            }
            pointerWasDown = down;
            lastPointer = pointer;
            var interactive = overPet || overEgg || overUi || dragging || pressOnPet || pressOnEgg;
            overlay.SetClickThrough((automationActive && !realInputVerification) || !interactive);
        }

        private void OnPetClicked()
        {
            PresentReaction(service.OnPetClicked());
            if (automationActive)
                DesktopAutomation.Log($"pet click input={(injectedPointer.HasValue ? "injected" : "real")} panelOpen={ui.HasOpenPanel} overlayActive={overlay.IsActive}");
            if (!ui.HasOpenPanel && (!automationActive || realInputVerification)) overlay.ReturnFocus();
        }

        private void BeginDrag()
        {
            dragging = true;
            falling = false;
            attachedWindowId = 0;
            dragVelocity = Vector2.zero;
            Debug.Log($"[Xiaosu] drag start feet=({feet.x:0},{feet.y:0})");
            if (avatar == null) return;
            PresentReaction(service.OnPetDragStarted());
            avatar?.PlayAction(AvatarActions.Dangle);
        }

        private void EndDrag()
        {
            dragging = false;
            if (avatar == null) { falling = true; fallReportsDrop = false; fallVelocity = 0; return; }
            avatar.SetDragVelocity(Vector2.zero);
            if (TryFindWindowEdge(out var window))
            {
                attachedWindowId = window.WindowId;
                attachedOffsetX = feet.x - window.Frame.X;
                attachedSize = new Vector2(window.Frame.Width, window.Frame.Height);
                feet.y = window.Frame.Top;
                Debug.Log($"[Xiaosu] drop attached window={window.WindowId} feet=({feet.x:0},{feet.y:0})");
                avatar?.PlayAction(AvatarActions.Land);
                PresentReaction(service.OnPetDropped(new PetDropInfo { AttachedToWindow = true }));
            }
            else
            {
                falling = true;
                fallVelocity = 0f;
                fallReportsDrop = true;
                avatar?.PlayAction(AvatarActions.Fall);
                Debug.Log($"[Xiaosu] drop desktop feet=({feet.x:0},{feet.y:0})");
            }
            if (!ui.HasOpenPanel && (!automationActive || realInputVerification)) overlay.ReturnFocus();
        }

        /// <summary>DESK-02: the user drops the pet on the top edge of a real app window to choose it.</summary>
        private bool TryFindWindowEdge(out TrackedWindow found)
        {
            found = default;
            var highestSeat = overlay.VisibleArea.Top - PetUnit * GrayboxAvatar.ModelHeight;
            var count = overlay.ListWindows(windowBuffer);
            var tolerance = Points(AttachTolerancePoints);
            var margin = Points(18f);
            for (var i = 0; i < count; i++)
            {
                var frame = windowBuffer[i].Frame;
                if (frame.Top > highestSeat) continue;
                if (Mathf.Abs(feet.y - frame.Top) > tolerance) continue;
                if (feet.x < frame.X + margin || feet.x > frame.Right - margin) continue;
                found = windowBuffer[i];
                return true;
            }
            return false;
        }

        private void UpdateFalling(DesktopRect area)
        {
            if (avatar == null && egg == null) return;
            var floor = area.Y + Points(2f);
            if (!falling)
            {
                if (!dragging && attachedWindowId == 0 && feetInitialized && Mathf.Abs(feet.y - floor) > Points(1f))
                {
                    falling = feet.y > floor;
                    fallVelocity = 0f;
                    if (!falling) feet.y = floor;
                }
                return;
            }
            fallVelocity -= Points(2600f) * Time.unscaledDeltaTime;
            feet.y += fallVelocity * Time.unscaledDeltaTime;
            if (!reduceMotion && feet.y > floor) return;
            feet.y = floor;
            falling = false;
            avatar?.PlayAction(AvatarActions.Land);
            if (fallReportsDrop && avatar != null) PresentReaction(service.OnPetDropped(new PetDropInfo { AttachedToWindow = false }));
            fallReportsDrop = false;
            ReapplyPause();
        }

        private void UpdateWindowFollow(DesktopRect area)
        {
            if (attachedWindowId == 0 || dragging || avatar == null) return;
            if (Time.unscaledTime < nextWindowPoll) return;
            nextWindowPoll = Time.unscaledTime + 1f / 30f;
            var state = overlay.QueryWindow(attachedWindowId, out var frame);
            if (state == TrackedWindowState.OnScreen)
            {
                // While a window changes size (user resize, zoom, or the minimize animation that warps the
                // window toward the Dock), hold the seat and resume once the size is stable for 150 ms.
                // A minimize then ends off screen with the pet still in place, and it drops from there.
                var resized = Mathf.Abs(frame.Width - attachedSize.x) > 1f || Mathf.Abs(frame.Height - attachedSize.y) > 1f;
                attachedSize = new Vector2(frame.Width, frame.Height);
                if (resized) lastWindowResize = Time.unscaledTime;
                if (Time.unscaledTime - lastWindowResize < 0.15f) return;
                var target = new Vector2(Mathf.Clamp(frame.X + attachedOffsetX, frame.X + Points(10f), frame.Right - Points(10f)), frame.Top);
                var offScreen = target.x < 0f || target.x > Screen.width || target.y < area.Y || target.y > area.Top - PetUnit * GrayboxAvatar.ModelHeight;
                if (offScreen)
                {
                    Detach(WindowLossReason.Hidden);
                    return;
                }
                feet = target;
                return;
            }
            Detach(state == TrackedWindowState.Gone ? WindowLossReason.Closed : WindowLossReason.Minimized);
        }

        private void Detach(WindowLossReason reason)
        {
            Debug.Log($"[Xiaosu] window lost window={attachedWindowId} reason={reason} feet=({feet.x:0},{feet.y:0})");
            attachedWindowId = 0;
            falling = true;
            fallVelocity = 0f;
            fallReportsDrop = false;
            avatar?.PlayAction(AvatarActions.Fall);
            PresentReaction(service.OnAttachedWindowLost(reason));
        }

        private void UpdatePlacement(DesktopRect area)
        {
            if (avatar != null)
            {
                var unit = PetUnit;
                var half = GrayboxAvatar.ModelHalfWidth * unit;
                if (!dragging) feet.x = Mathf.Clamp(feet.x, area.X + half, area.Right - half);
                var pop = PopScale();
                avatar.gameObject.SetActive(!hatching);
                avatar.transform.localScale = Vector3.one * unit * pop;
                avatar.transform.position = ScreenToWorld(feet);
                avatar.transform.rotation = Quaternion.Euler(0f, 6f, 0f);
                ui.SetPetRect(new Rect(feet.x - half, feet.y, half * 2f, GrayboxAvatar.ModelHeight * unit));
            }
            else if (egg != null)
            {
                var unit = EggUnit;
                egg.transform.localScale = Vector3.one * unit;
                egg.transform.position = ScreenToWorld(feet);
                ui.SetPetRect(new Rect(feet.x - 0.6f * unit, feet.y, 1.2f * unit, GrayboxEgg.ModelHeight * unit));
            }
        }

        private bool hatchPop;

        private float PopScale()
        {
            if (reduceMotion) return 1f;
            var t = Mathf.Clamp01((Time.unscaledTime - popStart) / (hatchPop ? .24f : .16f));
            var rest = 1f - t;
            return 1f - (hatchPop ? .12f : .06f) * rest * rest * rest;
        }

        private void TickService()
        {
            if (service == null || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 0.25f;
            var cues = service.Tick(DateTimeOffset.Now);
            if (cues == null) return;
            foreach (var cue in cues)
            {
                if (cue?.Reaction == null) continue;
                if (cue.Kind == CueKind.TimerPhaseChanged || cue.Kind == CueKind.Proactive)
                    Debug.Log($"[Xiaosu] cue {cue.Kind} line={(cue.Reaction.HasLine ? "yes" : "no")} proactive={cue.Reaction.IsProactive}");
                if (cue.Kind == CueKind.IdleActivity)
                {
                    if (avatar == null || dragging || falling || hatching || avatar.IsBusy || snapshot.PerformancePaused) continue;
                    if (snapshot.Settings != null && snapshot.Settings.Paused) continue;
                    var action = cue.Reaction.ActionId;
                    if (action == AvatarActions.PeekWindow && attachedWindowId == 0) action = AvatarActions.LookAround;
                    avatar.PlayAction(action);
                    if (!string.IsNullOrEmpty(cue.Reaction.EmotionId)) avatar.SetExpression(cue.Reaction.EmotionId);
                    continue;
                }
                PresentReaction(cue.Reaction);
            }
        }

        private void UpdateTalking()
        {
            if (avatar == null) return;
            // Paused: keep a quiet resting pose once any reaction has finished.
            if (snapshot.Settings != null && snapshot.Settings.Paused && !dragging && !falling && avatar.CurrentAction == AvatarActions.Idle)
                avatar.PlayAction(AvatarActions.Sleep);
            var now = Time.unscaledTime;
            var talking = chatTalking || (now >= talkFrom && now < talkUntil);
            avatar.SetMouthOpen(talking ? 0.3f + 0.3f * Mathf.Sin(now * 21f) : 0f);
        }

        private void PollMenu()
        {
            DesktopCommand command;
            while ((command = overlay.PollCommand()) != DesktopCommand.None)
            {
                if (automationActive) DesktopAutomation.Log($"native menu command={command}");
                RunMenuCommand(command);
            }
        }

        private async void OpenEgg()
        {
            if (egg == null || egg.IsOpening || service == null) return;
            ui.HideEggHint();
            hatching = true;
            var burst = new TaskCompletionSource<bool>();
            egg.Open(() => burst.TrySetResult(true));
            sounds.Chirp();
            CompanionReaction intro;
            try
            {
                intro = await service.OpenEggAsync(lifetime.Token);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                hatching = false;
                if (service.Phase == CompanionPhase.EggReady)
                {
                    DestroyEgg();
                    EnsureEgg();
                    ui.ShowPhase(CompanionPhase.EggReady);
                }
                ui.Toast("这颗蛋还在，可以再点一次。", 6f);
                return;
            }
            await burst.Task;
            hatching = false;
            sounds.Pop();
            snapshot = service.GetSnapshot();
            EnsurePet();
            hatchPop = true;
            popStart = Time.unscaledTime;
            PresentReaction(intro, showBubble: false);
            ui.ShowReveal(snapshot.Pet, intro?.Line);
            DestroyEggLater();
        }

        private void DestroyEggLater() => StartCoroutine(DestroyEggWhenDone());

        private IEnumerator DestroyEggWhenDone()
        {
            while (egg != null && !egg.IsDone) yield return null;
            DestroyEgg();
        }

        private void ReapplyPause()
        {
            if (avatar != null && snapshot.Settings != null && snapshot.Settings.Paused) avatar.PlayAction(AvatarActions.Sleep);
        }

        // ------------------------------------------------------------ ICompanionUiHost

        public void PresentReaction(CompanionReaction reaction) => PresentReaction(reaction, showBubble: true);

        private void PresentReaction(CompanionReaction reaction, bool showBubble)
        {
            if (reaction == null) return;
            if (avatar != null && !dragging)
            {
                if (!string.IsNullOrEmpty(reaction.ActionId)) avatar.PlayAction(reaction.ActionId);
                if (!string.IsNullOrEmpty(reaction.EmotionId)) avatar.SetExpression(reaction.EmotionId);
            }
            if (showBubble && reaction.HasLine && ui != null)
            {
                ui.ShowBubble(reaction.Line, reaction.ReasonNote, reaction.BubbleSeconds, reaction.DelayBeforeLineMs);
                talkFrom = Time.unscaledTime + reaction.DelayBeforeLineMs / 1000f;
                talkUntil = talkFrom + Mathf.Clamp(reaction.Line.Length * 0.08f, 0.6f, 2.8f);
                if (reaction.IsProactive) sounds.Chime();
                else sounds.Chirp();
            }
            if (reaction.SafetyNotice != null) ui?.SyncSafetyNotice();
        }

        public void PlayAvatar(string actionId, string emotionId)
        {
            if (avatar == null || dragging) return;
            if (!string.IsNullOrEmpty(actionId)) avatar.PlayAction(actionId);
            if (!string.IsNullOrEmpty(emotionId)) avatar.SetExpression(emotionId);
        }

        public void SetTalking(bool talking) => chatTalking = talking;

        public async Task ClaimEgg(OnboardingAnswers answers)
        {
            try
            {
                await service.ClaimEggAsync(answers ?? new OnboardingAnswers { Skipped = true }, lifetime.Token);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                ui.Toast("领蛋失败：" + exception.Message, 6f);
                // The existing form retains the choices and can be submitted again.
            }
        }

        private void ReturnQuickControlFocus()
        {
            if (ui != null && !ui.HasOpenPanel && (!automationActive || realInputVerification)) overlay?.ReturnFocus();
        }

        public async void ToggleMute()
        {
            ReturnQuickControlFocus();
            try { PresentReaction(await service.ToggleMuteAsync(lifetime.Token)); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        public async void TogglePause()
        {
            ReturnQuickControlFocus();
            try { PresentReaction(await service.TogglePauseAsync(lifetime.Token)); }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        public void StartFocus(int focusMinutes, int restMinutes)
        {
            PresentReaction(service.StartFocus(focusMinutes, restMinutes));
            ReturnQuickControlFocus();
        }

        public void StopFocus() { PresentReaction(service.StopFocus()); ReturnQuickControlFocus(); }

        public void Quit()
        {
            if (quitting) return;
            quitting = true;
            try { PresentReaction(service.OnQuitRequested()); }
            catch (Exception exception) { Debug.LogException(exception); }
            StartCoroutine(QuitSoon());
        }

        private IEnumerator QuitSoon()
        {
            yield return new WaitForSecondsRealtime(1.4f);
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        public void OpenDataFolder()
        {
            var path = service?.DataDirectory;
            if (string.IsNullOrEmpty(path)) return;
            Directory.CreateDirectory(path);
            Application.OpenURL(new Uri(path + Path.DirectorySeparatorChar).AbsoluteUri);
        }

        private const string BlindModeKey = "xiaosu.research.blindAppearance";

        public bool BlindResearchMode
        {
            get => automationActive ? automationBlindAppearance : PlayerPrefs.GetInt(BlindModeKey, 0) == 1;
            set
            {
                if (automationActive) automationBlindAppearance = value;
                else
                {
                    PlayerPrefs.SetInt(BlindModeKey, value ? 1 : 0);
                    PlayerPrefs.Save();
                }
                RefreshAppearance();
            }
        }

        private string DesiredAppearance =>
            BlindResearchMode ? GrayboxPalette.NeutralResearch : snapshot.Pet?.AppearanceId ?? AppearanceIds.LakeCyan;

        private async void RefreshAppearance()
        {
            if (avatar == null) return;
            var appearance = DesiredAppearance;
            if (appearance == avatarAppearance) return;
            appearanceLoad?.Cancel();
            using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            appearanceLoad = request;
            avatarAppearance = appearance;
            try { await avatar.LoadAsync(appearance, request.Token); }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception exception)
            {
                if (request.IsCancellationRequested) return;
                avatarAppearance = avatar?.AssetId;
                Debug.LogWarning($"[Xiaosu] Could not load appearance {appearance}: {exception.Message}");
                ui?.Toast("暂时无法显示所选配色。");
            }
            finally
            {
                if (appearanceLoad == request) appearanceLoad = null;
            }
        }

        public void PanelsChanged()
        {
            if (ui == null || overlay == null || (automationActive && !realInputVerification)) return;
            var needsKeyboard = ui.HasOpenPanel;
            if (hasPanelFocus == needsKeyboard) return;
            hasPanelFocus = needsKeyboard;
            if (needsKeyboard) overlay.ActivateSelf();
            else overlay.ReturnFocus();
        }

        // ------------------------------------------------------------ verification automation

        private Vector2? injectedPointer;
        private bool injectedDown;
        private bool automationActive;
        private bool automationBlindAppearance;
        private bool realInputVerification;

        private Vector2 PetCenter => new Vector2(feet.x, feet.y + PetUnit * 0.95f);

        internal IEnumerator SimulateClickOnPet()
        {
            if (avatar == null)
            {
                DesktopAutomation.Log("no pet to click");
                yield break;
            }
            yield return InjectTap(PetCenter);
        }

        internal IEnumerator SimulateClickOnEgg()
        {
            if (egg == null)
            {
                DesktopAutomation.Log("no egg to click");
                yield break;
            }
            yield return InjectTap(new Vector2(feet.x, feet.y + EggUnit * 0.7f));
        }

        private IEnumerator InjectTap(Vector2 at)
        {
            injectedPointer = at;
            injectedDown = false;
            for (var i = 0; i < 3; i++) yield return null;
            injectedDown = true;
            for (var i = 0; i < 4; i++) yield return null;
            injectedDown = false;
            for (var i = 0; i < 3; i++) yield return null;
            injectedPointer = null;
        }

        internal IEnumerator SimulateDragPet(Vector2 deltaPoints)
        {
            if (avatar == null) yield break;
            var from = PetCenter;
            yield return InjectDrag(from, from + deltaPoints * overlay.BackingScale);
        }

        /// <summary>Claims and opens the egg if needed so a scenario can start from the companion phase.</summary>
        internal IEnumerator EnsureCompanion()
        {
            if (service.Phase == CompanionPhase.Onboarding) _ = ClaimEgg(new OnboardingAnswers { Skipped = true });
            var until = Time.unscaledTime + 5f;
            while (service.Phase == CompanionPhase.Onboarding && Time.unscaledTime < until) yield return null;
            if (service.Phase == CompanionPhase.EggReady)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                OpenEgg();
            }
            until = Time.unscaledTime + 6f;
            while ((service.Phase != CompanionPhase.Companion || hatching) && Time.unscaledTime < until) yield return null;
            yield return new WaitForSecondsRealtime(0.6f);
            ui.CloseRevealForAutomation();
            DesktopAutomation.Log($"ensure-companion phase={service.Phase}");
        }

        /// <summary>Drops the pet on the top edge of the window owned by the PID written in pidFile.</summary>
        internal IEnumerator SimulateDragToPidWindow(string pidFile)
        {
            if (avatar == null || !File.Exists(pidFile)) yield break;
            if (!int.TryParse(File.ReadAllText(pidFile).Trim(), out var pid)) yield break;
            var count = overlay.ListWindows(windowBuffer);
            for (var i = 0; i < count; i++)
            {
                if (windowBuffer[i].ProcessId != pid) continue;
                var window = windowBuffer[i];
                DesktopAutomation.Log($"target window pid={pid} id={window.WindowId} frame=({window.Frame.X:0},{window.Frame.Y:0},{window.Frame.Width:0},{window.Frame.Height:0})");
                var from = PetCenter;
                var targetFeet = new Vector2(window.Frame.X + window.Frame.Width * 0.3f, window.Frame.Top);
                yield return InjectDrag(from, targetFeet + (from - feet));
                DesktopAutomation.Log(attachedWindowId == window.WindowId ? $"attached to window {window.WindowId}" : "not attached");
                yield break;
            }
            DesktopAutomation.Log($"no on-screen window for pid {pid}");
        }

        internal IEnumerator SimulateDragToFrontWindow()
        {
            if (avatar == null) yield break;
            var count = overlay.ListWindows(windowBuffer);
            TrackedWindow? target = null;
            for (var i = 0; i < count; i++)
            {
                var frame = windowBuffer[i].Frame;
                if (frame.Width < Points(300f) || frame.Top > Screen.height - Points(80f) || frame.Top < Points(200f)) continue;
                target = windowBuffer[i];
                break;
            }
            if (target == null)
            {
                DesktopAutomation.Log("no suitable window on screen");
                yield break;
            }
            var window = target.Value;
            DesktopAutomation.Log($"target window id={window.WindowId} frame=({window.Frame.X:0},{window.Frame.Y:0},{window.Frame.Width:0},{window.Frame.Height:0})");
            var from = PetCenter;
            var targetFeet = new Vector2(window.Frame.X + window.Frame.Width * 0.5f, window.Frame.Top);
            yield return InjectDrag(from, targetFeet + (from - feet));
            DesktopAutomation.Log(attachedWindowId == window.WindowId ? $"attached to window {window.WindowId}" : "not attached");
        }

        private IEnumerator InjectDrag(Vector2 from, Vector2 to)
        {
            injectedPointer = from;
            injectedDown = false;
            for (var i = 0; i < 3; i++) yield return null;
            injectedDown = true;
            for (var i = 0; i < 3; i++) yield return null;
            const int steps = 36;
            for (var i = 1; i <= steps; i++)
            {
                injectedPointer = Vector2.Lerp(from, to, i / (float)steps);
                yield return null;
            }
            for (var i = 0; i < 3; i++) yield return null;
            injectedDown = false;
            yield return null;
            injectedPointer = null;
            var until = Time.unscaledTime + 3f;
            while (falling && Time.unscaledTime < until) yield return null;
        }

        internal void RunAutomationCommand(string command, string argument)
        {
            var words = DesktopAutomation.SplitWords(argument).ToArray();
            switch (command)
            {
                case "claim":
                    if (words.Length == 0 || words[0] == "skip")
                    {
                        _ = ClaimEgg(new OnboardingAnswers { Skipped = true });
                        break;
                    }
                    string Pick(int index) => index < words.Length && words[index] != "-" ? words[index] : PreferenceOptions.Any;
                    _ = ClaimEgg(new OnboardingAnswers
                    {
                        Tone = Pick(0),
                        Energy = Pick(1),
                        Closeness = Pick(2),
                        ProactiveEnabled = words.Contains("proactive"),
                        QuietWhileFocusing = words.Contains("quietfocus")
                    });
                    break;
                case "display":
                    verificationPreferences = argument == "system" ? (DesktopPreferences?)null :
                        (words.Contains("dark") ? DesktopPreferences.Dark : 0) | (words.Contains("reduced") ? DesktopPreferences.ReduceMotion : 0);
                    ReadDisplayPreferences();
                    break;
                case "press": ui.SubmitControlForAutomation(argument); break;
                case "type":
                    var field = argument.Split(new[] { ' ' }, 2);
                    ui.EditFieldForAutomation(field[0], field.Length == 2 ? field[1] : "");
                    break;
                case "field-equals":
                    var expected = argument.Split(new[] { ' ' }, 2);
                    ui.VerifyFieldForAutomation(expected[0], expected[1]); break;
                case "notice-is": ui.VerifyNoticeForAutomation(argument); break;
                case "layout": DesktopAutomation.Log(ui.VerifyLayoutForAutomation()); break;
                case "history": ui.PopulateHistoryForAutomation(int.Parse(argument)); break;
                case "open-egg": OpenEgg(); break;
                case "resume": PresentReaction(service.OnAppResumed()); break;
                case "chat-open": ui.OpenChat(); break;
                case "chat-close": ui.CloseChat(); break;
                case "chat": ui.SubmitChat(argument); break;
                case "chat-cancel": ui.CancelChatTurn(); break;
                case "focus":
                    StartFocus(words.Length > 0 ? int.Parse(words[0]) : 25, words.Length > 1 ? int.Parse(words[1]) : 5);
                    break;
                case "focus-stop": StopFocus(); break;
                case "mute": ToggleMute(); break;
                case "pause": TogglePause(); break;
                case "profile": ui.OpenProfile(string.IsNullOrEmpty(argument) ? null : argument); break;
                case "profile-close": ui.CloseProfile(); break;
                case "appearance": ui.SubmitAppearanceForAutomation(argument); break;
                case "restart-dialog": ui.OpenRestartDialog(); break;
                case "restart-cancel": ui.CancelRestartDialog(); break;
                case "restart-confirm": ui.ConfirmRestartFromAutomation(); break;
                case "dismiss-safety": service.DismissSafetyNotice(); break;
                case "blind":
                    BlindResearchMode = argument == "on";
                    DesktopAutomation.Log($"blind={BlindResearchMode}");
                    break;
                case "simulate-day": _ = SimulateDay(words.Length > 0 && words[0] == "negative" ? false : true); break;
                case "remove-habit-first":
                    if (snapshot.Habits.Count > 0) _ = service.RemoveHabitAsync(snapshot.Habits[0].Id, lifetime.Token);
                    break;
                case "delete-memory-first":
                    if (snapshot.Memories.Count > 0) _ = service.DeleteMemoryAsync(snapshot.Memories[0].Id, lifetime.Token);
                    break;
                case "mood": _ = AddMood(words.Length > 0 ? words[0] : MoodIds.Calm, words.Length > 1 ? string.Join(" ", words.Skip(1)) : string.Empty); break;
                case "menu":
                    if (Enum.TryParse<DesktopCommand>(argument, true, out var menuCommand)) RunMenuCommand(menuCommand);
                    break;
                case "quit": Quit(); break;
                default: DesktopAutomation.Log($"unknown command {command}"); break;
            }
        }

        private async Task SimulateDay(bool positive)
        {
            var report = await service.SimulateResearchDayAsync(positive, lifetime.Token);
            DesktopAutomation.Log($"simulate-day {(positive ? "positive" : "negative")}: initial={report.Initial} current={report.Current} tier={report.CurrentTier} evidence={report.Evidence.Count}");
        }

        private async Task AddMood(string mood, string note)
        {
            var result = await service.AddMoodEntryAsync(mood, note, lifetime.Token);
            DesktopAutomation.Log($"mood saved={result.Saved} note='{result.Entry?.Note}' safety={(result.SafetyNotice != null ? result.SafetyNotice.Level.ToString() : "none")}");
            if (result.SafetyNotice != null) ui.SyncSafetyNotice();
        }

        internal async Task ApplyAutomationSetting(string argument)
        {
            var words = DesktopAutomation.SplitWords(argument).ToArray();
            if (words.Length != 2) throw new ArgumentException("Provide a setting name and value.");
            var settings = (service.GetSnapshot().Settings ?? new CompanionSettings()).Clone();
            var on = words[1] == "on";
            switch (words[0])
            {
                case "proactive": settings.ProactiveEnabled = on; break;
                case "quietfocus": settings.QuietWhileFocusing = on; break;
                case "evolution": settings.EvolutionMode = words[1] == "fixed" ? EvolutionMode.Fixed : EvolutionMode.Evolving; break;
                case "scale": settings.AvatarScale = float.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture); break;
                case "llm":
                    settings.LlmMode = words[1] == "local" ? LlmMode.LocalOpenAiCompatible : words[1] == "cloud" ? LlmMode.CloudOpenAiCompatible : LlmMode.OfflineScripted;
                    break;
                case "ontop": settings.AlwaysOnTop = on; break;
                case "localurl": settings.LocalBaseUrl = words[1]; break;
                case "localmodel": settings.LocalModel = words[1]; break;
                default: throw new ArgumentException($"Unknown setting {words[0]}");
            }
            await service.ApplySettingsAsync(settings, lifetime.Token);
        }

        internal async Task CheckModelForAutomation()
        {
            var result = await ui.CheckModelFromAutomation();
            if (result == null) throw new InvalidOperationException("Model check did not complete.");
            DesktopAutomation.Log(FormattableString.Invariant($"model-check ok={result.Ok} latencyMs={result.LatencyMs:0.0} message='{result.Message}'"));
        }

        private void RunMenuCommand(DesktopCommand command)
        {
            switch (command)
            {
                case DesktopCommand.OpenChat: ui.ToggleChat(); break;
                case DesktopCommand.Focus:
                    ui.OnDockFocus();
                    break;
                case DesktopCommand.ToggleMute: ToggleMute(); break;
                case DesktopCommand.TogglePause: TogglePause(); break;
                case DesktopCommand.OpenProfile: ui.ToggleProfile(); break;
                case DesktopCommand.Quit: Quit(); break;
            }
        }

        internal void ScrollHistory(float fraction) => ui.ScrollHistoryForAutomation(fraction);

        internal string DescribeState()
        {
            var s = service.GetSnapshot();
            var pet = s.Pet == null ? "none" : $"{s.Pet.PresetId}/{s.Pet.PresetName}/{s.Pet.AppearanceId}/id={s.Pet.CharacterId}";
            var personality = s.Personality == null ? "none" : $"initiative {s.Personality.InitialExpressionInitiative}->{s.Personality.CurrentExpressionInitiative} ({s.Personality.InitiativeTier}) mode={s.Personality.Mode}";
            var settings = s.Settings ?? new CompanionSettings();
            return $"phase={s.Phase} pet={pet} personality={personality} proactive={settings.ProactiveEnabled} quietFocus={settings.QuietWhileFocusing} muted={settings.Muted} paused={settings.Paused} llm={settings.LlmMode} " +
                   $"habits=[{string.Join("; ", s.Habits.Select(h => h.TriggerLabel + ":" + h.Behavior))}] memories=[{string.Join("; ", s.Memories.Select(m => m.Text))}] moods={s.MoodEntries.Count} " +
                   $"shownAppearance={avatar?.AssetId} " +
                   $"timer={s.Timer?.State} stopAsking={s.StopAskingActive} performancePaused={s.PerformancePaused} safety={(s.ActiveSafetyNotice != null ? s.ActiveSafetyNotice.Level.ToString() : "none")} " +
                   $"attached={attachedWindowId} feet=({feet.x:0},{feet.y:0}) petCenter=({PetCenter.x:0},{PetCenter.y:0}) action={avatar?.CurrentAction} expression={avatar?.CurrentExpression} " +
                   $"panelOpen={ui.HasOpenPanel} chatOpen={ui.IsChatOpen} overlayActive={overlay.IsActive} modelReady={s.Model?.Ready} notice='{s.Notice}'";
        }

        internal string DescribeChat() => ui.DescribeChat();

        internal string DescribeChatProgress() => ui.DescribeChatProgress();

        internal IEnumerator WaitForChat(float seconds)
        {
            var deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (ui.IsChatStreamingForAutomation && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            if (ui.IsChatStreamingForAutomation) DesktopAutomation.Log("! chat-wait timed out");
            DesktopAutomation.Log(ui.DescribeChatProgress());
        }
    }
}
