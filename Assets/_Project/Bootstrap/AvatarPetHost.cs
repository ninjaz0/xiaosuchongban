using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Xiaosu.Avatar;
using Xiaosu.Avatar.Vrm3D;
using Xiaosu.Platform;

namespace Xiaosu.Bootstrap
{
    /// <summary>
    /// Unity-side host for the FUMI-46 VRM avatar desktop pet: transparent overlay window
    /// with dynamic click-through driven by the avatar's hit region, egg -> hatch -> VRM
    /// character flow, pointer gaze, click feedback and an optional scripted demo cycle
    /// (-demoCycle) used for verification recordings/logs.
    /// </summary>
    public sealed class AvatarPetHost : MonoBehaviour
    {
        private const int WindowWidthDip = 260;
        private const int WindowHeightDip = 320;
        private const float GroundYWorld = -0.44f;
        private const float CameraOrthoSize = 0.5f;

        private static readonly string[] DemoExpressions =
        {
            "happy", "sad", "shy", "listening", "thinking", "sleepy", "surprised", "neutral"
        };

        private static readonly string[] DemoActions =
        {
            "nod", "shake_head", "wave", "hop", "tilt_head", "look_around", "doze", "stretch"
        };

        private static readonly AvatarVowel[] DemoVowels =
        {
            AvatarVowel.A, AvatarVowel.I, AvatarVowel.U, AvatarVowel.E, AvatarVowel.O
        };

        private IDesktopWindowOverlay _overlay;
        private Camera _camera;
        private VrmAvatarAdapter _avatar;
        private int _clientWidth;
        private int _clientHeight;
        private string _assetId = "Seed-san.vrm";
        private bool _demoCycle;
        private bool _hatching;
        private bool _disposed;

        private float _demoTimer;
        private int _demoStep;
        private int _demoIndex;

        private void Awake()
        {
            Application.runInBackground = true;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;

            ParseCommandLine();
            CreateCamera();
            CreateKeyLight();
        }

        private void Start()
        {
            StartCoroutine(InitializeAfterWindowSettles());
        }

        private void Update()
        {
            float deltaTime = Time.unscaledDeltaTime;
            if (!Application.isEditor)
            {
                _clientWidth = Screen.width;
                _clientHeight = Screen.height;
            }

            if (_avatar != null) _avatar.Tick(deltaTime);
            if (_overlay != null) _overlay.Tick(deltaTime);

            if (_avatar != null && _overlay != null)
            {
                float nx;
                float ny;
                if (_overlay.TryGetPointerNormalized(out nx, out ny))
                {
                    // Client normalized (0..1, y down) -> gaze target (-1..1, x right, y up).
                    _avatar.SetGazeTarget((nx - 0.5f) * 2f, (0.5f - ny) * 2f);
                }
                else
                {
                    _avatar.ClearGaze();
                }
            }

            if (_demoCycle) TickDemoCycle(deltaTime);
        }

        private System.Collections.IEnumerator InitializeAfterWindowSettles()
        {
            int pixelWidth = DesktopWindowMetrics.DipToPixels(WindowWidthDip);
            int pixelHeight = DesktopWindowMetrics.DipToPixels(WindowHeightDip);

#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
            // Both desktop backends expect a borderless windowed player; the native plugin
            // only restyles a window it can find.
            Screen.fullScreenMode = FullScreenMode.Windowed;
            Screen.SetResolution(pixelWidth, pixelHeight, false);
            yield return null;
            yield return null;
#else
            yield return null;
#endif

            _clientWidth = Screen.width;
            _clientHeight = Screen.height;

            int petBottomOffsetDip = Mathf.RoundToInt((CameraOrthoSize - GroundYWorld) * WindowHeightDip);

            var settings = new DesktopWindowSettings
            {
                WindowWidthDip = WindowWidthDip,
                WindowHeightDip = WindowHeightDip,
                InitialMarginDip = 40,
                HitTestMode = DesktopWindowHitTestMode.Dynamic,
                HitTestClientPixels = IsPointOnAvatar,
                PetBottomOffsetDip = petBottomOffsetDip,
                Log = Debug.Log
            };

            var avatarOptions = new VrmAvatarOptions
            {
                AssetId = _assetId,
                GroundYWorld = GroundYWorld,
                Log = Debug.Log
            };

            _avatar = new VrmAvatarAdapter(transform, _camera, avatarOptions);
            _avatar.StageChanged += OnAvatarStageChanged;

            _overlay = DesktopWindowFactory.Create(!Application.isEditor);
            _overlay.StateChanged += OnWindowStateChanged;
            _overlay.Initialize(settings);

            if (_overlay.IsInitialized)
            {
                _overlay.SetAlwaysOnTop(true);
                _overlay.SetClickThrough(true);
            }

            _ = LoadAvatarAsync();
        }

        private async Task LoadAvatarAsync()
        {
            try
            {
                await _avatar.LoadAsync(_assetId, CancellationToken.None);
                if (_avatar.LoadStatus != AvatarLoadStatus.Ready)
                {
                    Debug.LogError("[Xiaosu.FUMI-46] Avatar load failed: " + _avatar.LastError);
                }
                else
                {
                    Debug.Log("[Xiaosu.FUMI-46] Avatar ready. Expressions: " +
                              string.Join(",", _avatar.Expressions) + " | Actions: " +
                              string.Join(",", _avatar.Actions));
                }
            }
            catch (Exception exception)
            {
                Debug.LogError("[Xiaosu.FUMI-46] Avatar load exception: " + exception);
            }
        }

        private bool IsPointOnAvatar(float clientX, float clientY)
        {
            if (_avatar == null || _clientWidth <= 0 || _clientHeight <= 0) return false;
            return _avatar.ContainsNormalizedPoint(clientX / _clientWidth, clientY / _clientHeight);
        }

        private void OnWindowStateChanged(DesktopWindowEvent windowEvent)
        {
            switch (windowEvent.Type)
            {
                case DesktopWindowEventType.Clicked:
                    OnPetClicked();
                    break;

                case DesktopWindowEventType.QuitRequested:
                    Quit();
                    break;

                case DesktopWindowEventType.Error:
                    Debug.LogWarning("[Xiaosu.FUMI-46] " + windowEvent.Message);
                    break;

                default:
                    Debug.Log("[Xiaosu.FUMI-46] " + windowEvent.Type + ": " + windowEvent.Message);
                    break;
            }
        }

        private void OnAvatarStageChanged(AvatarStage stage)
        {
            Debug.Log("[Xiaosu.FUMI-46] stage=" + stage);
        }

        private void OnPetClicked()
        {
            Debug.Log("[Xiaosu.FUMI-46] clicked stage=" + (_avatar != null ? _avatar.Stage.ToString() : "null"));
            if (_avatar == null) return;

            if (_avatar.Stage == AvatarStage.Egg)
            {
                TryHatch();
                return;
            }

            if (_avatar.Stage == AvatarStage.Character)
            {
                _avatar.PlayAction("nod");
            }
        }

        private async void TryHatch()
        {
            if (_avatar == null || _hatching) return;
            if (_avatar.Stage != AvatarStage.Egg) return;
            if (_avatar.LoadStatus != AvatarLoadStatus.Ready)
            {
                Debug.LogWarning("[Xiaosu.FUMI-46] Click ignored: avatar not ready (" +
                                 _avatar.LoadStatus + "): " + _avatar.LastError);
                return;
            }

            _hatching = true;
            try
            {
                await _avatar.HatchAsync(CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                Debug.Log("[Xiaosu.FUMI-46] Hatch cancelled.");
            }
            catch (Exception exception)
            {
                Debug.LogError("[Xiaosu.FUMI-46] Hatch failed: " + exception);
            }
            finally
            {
                _hatching = false;
            }
        }

        private void TickDemoCycle(float deltaTime)
        {
            if (_avatar == null) return;
            _demoTimer += deltaTime;

            switch (_demoStep)
            {
                case 0:
                    if (_avatar.LoadStatus == AvatarLoadStatus.Failed ||
                        _avatar.LoadStatus == AvatarLoadStatus.Cancelled)
                    {
                        Debug.LogError("[Xiaosu.FUMI-46] demo aborted: avatar load " +
                                       _avatar.LoadStatus + ": " + _avatar.LastError);
                        _demoTimer = 0f;
                        _demoStep = 4;
                    }
                    else if (_demoTimer >= 2.5f && _avatar.LoadStatus == AvatarLoadStatus.Ready)
                    {
                        _demoTimer = 0f;
                        _demoStep = 1;
                        Debug.Log("[Xiaosu.FUMI-46] DEMO hatch");
                        TryHatch();
                    }
                    break;

                case 1:
                    if (_avatar.Stage == AvatarStage.Character && _demoTimer >= 1.5f)
                    {
                        _demoTimer = 0f;
                        _demoStep = 2;
                        _demoIndex = 0;
                    }
                    else if (_demoTimer >= 8f)
                    {
                        Debug.LogError("[Xiaosu.FUMI-46] demo aborted: character did not hatch (load status " +
                                       _avatar.LoadStatus + ": " + _avatar.LastError + ")");
                        _demoTimer = 0f;
                        _demoStep = 4;
                    }
                    break;

                case 2:
                    if (_demoTimer >= 1.2f)
                    {
                        _demoTimer = 0f;
                        RunDemoStep(_demoIndex++);
                    }
                    break;

                case 3:
                    if (_demoTimer >= 0.6f)
                    {
                        _demoTimer = 0f;
                        _demoStep = 4;
                        Debug.Log("[Xiaosu.FUMI-46] demo cycle complete");
                    }
                    break;

                case 4:
                    if (_demoTimer >= 0.6f) Quit();
                    break;
            }
        }

        private void RunDemoStep(int index)
        {
            int i = index;
            if (i < DemoExpressions.Length)
            {
                _avatar.SetExpression(DemoExpressions[i]);
                Debug.Log("[Xiaosu.FUMI-46] DEMO expression " + DemoExpressions[i]);
                return;
            }

            i -= DemoExpressions.Length;
            if (i < DemoActions.Length)
            {
                _avatar.SetExpression("neutral");
                _avatar.PlayAction(DemoActions[i]);
                Debug.Log("[Xiaosu.FUMI-46] DEMO action " + DemoActions[i]);
                return;
            }

            i -= DemoActions.Length;
            if (i < DemoVowels.Length)
            {
                _avatar.ResetMouth();
                _avatar.SetVowel(DemoVowels[i], 0.85f);
                Debug.Log("[Xiaosu.FUMI-46] DEMO vowel " + DemoVowels[i]);
                return;
            }

            _avatar.ResetMouth();
            _demoStep = 3;
            _demoTimer = 0f;
        }

        private void Quit()
        {
            Debug.Log("[Xiaosu.FUMI-46] quitting");
            Application.Quit();
        }

        private void ParseCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-demoCycle", StringComparison.OrdinalIgnoreCase))
                {
                    _demoCycle = true;
                }
                else if (string.Equals(args[i], "-vrm", StringComparison.OrdinalIgnoreCase) &&
                         i + 1 < args.Length)
                {
                    _assetId = args[i + 1];
                }
            }
        }

        private void CreateCamera()
        {
            var go = new GameObject("PetCamera");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, -1f);
            _camera = go.AddComponent<Camera>();
            _camera.orthographic = true;
            _camera.orthographicSize = CameraOrthoSize; // window height = 1 world unit
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 10f;
            go.tag = "MainCamera";

            UniversalAdditionalCameraData data = _camera.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = false;
                data.antialiasing = AntialiasingMode.None;
                data.renderShadows = false;
            }
        }

        private void CreateKeyLight()
        {
            // MToon needs a directional light; rotated to shine from the camera side.
            var go = new GameObject("KeyLight");
            go.transform.SetParent(transform, false);
            go.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 1f;
            light.shadows = LightShadows.None;
        }

        private void OnDestroy()
        {
            if (_disposed) return;
            _disposed = true;

            if (_avatar != null)
            {
                _avatar.StageChanged -= OnAvatarStageChanged;
                _avatar.Dispose();
                _avatar = null;
            }

            if (_overlay != null)
            {
                _overlay.StateChanged -= OnWindowStateChanged;
                _overlay.Dispose();
                _overlay = null;
            }

            Debug.Log("[Xiaosu.FUMI-46] disposed avatar and overlay");
        }
    }
}
