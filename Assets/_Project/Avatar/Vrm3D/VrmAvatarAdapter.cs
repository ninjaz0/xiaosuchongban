using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UniVRM10;
using UnityEngine;
using Xiaosu.Avatar;

namespace Xiaosu.Avatar.Vrm3D
{
    /// <summary>Configuration for <see cref="VrmAvatarAdapter"/>; tuned for the desktop pet window.</summary>
    public sealed class VrmAvatarOptions
    {
        /// <summary>Default VRM file name under StreamingAssets/Avatars (or an absolute path).</summary>
        public string AssetId = "Seed-san.vrm";

        /// <summary>Sub-folder under StreamingAssets that holds VRM files.</summary>
        public string StreamingAssetsSubfolder = "Avatars";

        /// <summary>Character height in world units (the pet camera height is 1 world unit).</summary>
        public float TargetHeightWorld = 0.88f;

        /// <summary>
        /// Yaw applied to the model root so the character faces the camera. The pet camera
        /// sits at -Z looking +Z; VRM models face +Z, so 180 turns the front toward the viewer.
        /// </summary>
        public float ModelYawDegrees = 180f;

        /// <summary>Arm lowering from the VRM T-pose to a relaxed A-pose (degrees around model Z).</summary>
        public float RelaxedArmAngleDegrees = 65f;

        /// <summary>World Y of the character's feet / egg bottom inside the pet camera.</summary>
        public float GroundYWorld = -0.44f;

        public float EggWidthWorld = 0.24f;

        public float EggHeightWorld = 0.31f;

        /// <summary>Duration of the egg wobble before the character is revealed.</summary>
        public float HatchWobbleSeconds = 0.8f;

        public float MaxGazeYawDeg = 22f;

        public float MaxGazePitchDeg = 14f;

        public float GazeDegreesPerSecond = 90f;

        public float IdleMinIntervalSeconds = 4f;

        public float IdleMaxIntervalSeconds = 9f;

        public int IdleSeed = 4601;

        /// <summary>Hop height in world units for RootLift actions.</summary>
        public float HopHeightWorld = 0.03f;

        public Action<string> Log;
    }

    /// <summary>
    /// UniVRM (VRM 1.0, with VRM 0.x migration) implementation of
    /// <see cref="IAvatarPresentation"/>: async load/cancel/dispose, egg placeholder and
    /// hatch reveal, expression whitelist, procedural chat/quiet actions, blinking, pointer
    /// gaze micro-follow, five-vowel mouth entry and renderer-bounds hit testing.
    ///
    /// All UniVRM types are confined to this assembly; callers only see the Xiaosu.Avatar
    /// contracts. This is the engine-side adapter: its logic helpers (stage machine, catalogs,
    /// vowel mixer, hit region, idle scheduler, gaze math) are pure C# in Xiaosu.Avatar.
    /// </summary>
    public sealed class VrmAvatarAdapter : IAvatarPresentation
    {
        private readonly Transform _parent;
        private readonly Camera _camera;
        private readonly VrmAvatarOptions _options;

        private readonly AvatarStageController _stageController = new AvatarStageController();
        private readonly AvatarExpressionCatalog _expressions = AvatarExpressionCatalog.CreateDefault();
        private readonly AvatarActionCatalog _actions = AvatarActionCatalog.CreateDefault();
        private readonly AvatarVowelMixer _vowelMixer = new AvatarVowelMixer();
        private readonly AvatarHitRegion _hitRegion = new AvatarHitRegion();

        private EggPlaceholderVisual _egg;
        private Vrm10Instance _instance;
        private GameObject _characterRoot;
        private Renderer[] _characterRenderers = Array.Empty<Renderer>();
        private Vector3 _baseModelPosition;

        private readonly Dictionary<string, ExpressionKey> _expressionKeys =
            new Dictionary<string, ExpressionKey>(StringComparer.OrdinalIgnoreCase);
        // Bone rotations relative to the model root captured at load; gesture deltas are
        // expressed in model space (character facing +Z) and composed on top of these.
        private readonly Dictionary<Transform, Quaternion> _baseRotations =
            new Dictionary<Transform, Quaternion>();
        private Transform _modelRoot;

        private Transform _head;
        private Transform _spine;
        private Transform _leftUpperArm;
        private Transform _rightUpperArm;

        private string _activeExpressionId;
        private string _activeExpressionKeyName;
        private float _activeExpressionWeight;

        private string _assetId;
        private AvatarLoadStatus _loadStatus = AvatarLoadStatus.Unloaded;
        private string _lastError;
        private bool _disposed;
        private bool _paused;

        private AvatarActionDefinition _currentAction;
        private float _actionElapsed;
        private IdleActionScheduler _idleScheduler;

        private float _breathTime;
        private float _blinkCountdown = 3f;
        private float _blinkRemaining;
        private float _blinkWeightFromAction;

        private bool _hasGazeTarget;
        private float _gazeTargetX;
        private float _gazeTargetY;
        private AvatarGazeAngles _gazeCurrent;

        private float _hatchWobbleTime;
        private float _mouthOpen;

        public VrmAvatarAdapter(Transform parent, Camera camera, VrmAvatarOptions options = null)
        {
            _parent = parent != null ? parent : throw new ArgumentNullException(nameof(parent));
            _camera = camera;
            _options = options ?? new VrmAvatarOptions();

            _egg = new EggPlaceholderVisual(_parent, _options.EggWidthWorld, _options.EggHeightWorld);
            _idleScheduler = new IdleActionScheduler(
                _actions.QuietIds,
                _options.IdleMinIntervalSeconds,
                _options.IdleMaxIntervalSeconds,
                _options.IdleSeed);
            _stageController.Changed += OnStageControllerChanged;
        }

        public AvatarStage Stage
        {
            get { return _stageController.Stage; }
        }

        public AvatarLoadStatus LoadStatus
        {
            get { return _loadStatus; }
        }

        public string LastError
        {
            get { return _lastError; }
        }

        public IReadOnlyList<string> Expressions
        {
            get { return _expressions.Ids; }
        }

        public IReadOnlyList<string> Actions
        {
            get { return _actions.Ids; }
        }

        public event Action<AvatarStage> StageChanged;

        public static string ResolveAssetPath(string assetId, string streamingAssetsSubfolder)
        {
            if (string.IsNullOrWhiteSpace(assetId)) return null;
            if (Path.IsPathRooted(assetId)) return assetId;

            string subfolder = string.IsNullOrWhiteSpace(streamingAssetsSubfolder)
                ? string.Empty
                : streamingAssetsSubfolder;
            return Path.Combine(Application.streamingAssetsPath, subfolder, assetId);
        }

        public async Task LoadAsync(string assetId, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_loadStatus == AvatarLoadStatus.Loading)
            {
                throw new InvalidOperationException("Avatar load is already in progress.");
            }

            DestroyCharacter();
            _assetId = string.IsNullOrWhiteSpace(assetId) ? _options.AssetId : assetId;
            _lastError = null;
            _loadStatus = AvatarLoadStatus.Loading;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                string path = ResolveAssetPath(_assetId, _options.StreamingAssetsSubfolder);
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    Fail("VRM file not found: " + (path ?? "<null>"));
                    return;
                }

                Vrm10Instance instance = await Vrm10.LoadPathAsync(
                    path,
                    canLoadVrm0X: true,
                    controlRigGenerationOption: ControlRigGenerationOption.None,
                    showMeshes: true,
                    awaitCaller: null,
                    textureDeserializer: null,
                    materialGenerator: null,
                    vrmMetaInformationCallback: null,
                    ct: cancellationToken,
                    importerContextSettings: null,
                    springboneRuntime: null);

                if (instance == null)
                {
                    Fail("UniVRM returned no instance for " + _assetId);
                    return;
                }

                if (cancellationToken.IsCancellationRequested || _disposed)
                {
                    DestroyObject(instance.gameObject);
                    _loadStatus = AvatarLoadStatus.Cancelled;
                    cancellationToken.ThrowIfCancellationRequested();
                    return;
                }

                AttachCharacter(instance);
                _loadStatus = AvatarLoadStatus.Ready;
                Log(string.Format(
                    "VRM loaded: {0} ({1} expressions available, {2} actions)",
                    _assetId, _expressions.Ids.Count, _actions.Ids.Count));
            }
            catch (OperationCanceledException)
            {
                _loadStatus = AvatarLoadStatus.Cancelled;
                Log("VRM load cancelled: " + _assetId);
                throw;
            }
            catch (Exception exception)
            {
                Fail("VRM load failed: " + exception.Message);
                Log(exception.ToString());
            }
        }

        public async Task HatchAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (_loadStatus != AvatarLoadStatus.Ready || _instance == null)
            {
                Log("Cannot hatch: avatar is not ready (" + _loadStatus +
                    (_lastError != null ? ": " + _lastError : string.Empty) + ")");
                return;
            }

            if (!_stageController.BeginHatch()) return;

            _hatchWobbleTime = 0f;
            try
            {
                while (_hatchWobbleTime < _options.HatchWobbleSeconds)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (_disposed) throw new ObjectDisposedException(nameof(VrmAvatarAdapter));
                    await Task.Yield();
                }

                cancellationToken.ThrowIfCancellationRequested();
                RevealCharacter();
                _stageController.CompleteHatch();
            }
            catch (OperationCanceledException)
            {
                _hatchWobbleTime = 0f;
                _stageController.CancelHatch();
                throw;
            }
        }

        public void ShowEgg()
        {
            if (_disposed) return;
            _hatchWobbleTime = 0f;
            _stageController.ShowEgg();
        }

        public void SetExpression(string expressionId)
        {
            if (_disposed) return;
            if (!_expressions.TryResolve(expressionId, out AvatarExpressionTarget target))
            {
                Log("Ignoring unknown expression id: " + (expressionId ?? "<null>"));
                return;
            }

            ResolveExpressionKeyName(target.TargetExpression, out string keyName);
            _activeExpressionId = expressionId;
            _activeExpressionKeyName = keyName;
            _activeExpressionWeight = target.Weight;
            ApplyFinalExpressionWeights(_blinkWeightFromAction);
        }

        public void PlayAction(string actionId)
        {
            if (_disposed) return;
            if (!_actions.TryResolve(actionId, out AvatarActionDefinition definition))
            {
                Log("Ignoring unknown action id: " + (actionId ?? "<null>"));
                return;
            }

            _currentAction = definition;
            _actionElapsed = 0f;
        }

        public void SetMouthOpen(float normalizedAmount)
        {
            _mouthOpen = Mathf.Clamp01(normalizedAmount);
            ApplyFinalExpressionWeights(_blinkWeightFromAction);
        }

        public void SetVowel(AvatarVowel vowel, float weight)
        {
            _vowelMixer.SetWeight(vowel, weight);
            ApplyFinalExpressionWeights(_blinkWeightFromAction);
        }

        public void ResetMouth()
        {
            _vowelMixer.Reset();
            _mouthOpen = 0f;
            ApplyFinalExpressionWeights(_blinkWeightFromAction);
        }

        public void SetGazeTarget(float normalizedX, float normalizedY)
        {
            _hasGazeTarget = true;
            _gazeTargetX = normalizedX;
            _gazeTargetY = normalizedY;
        }

        public void ClearGaze()
        {
            _hasGazeTarget = false;
        }

        public bool ContainsNormalizedPoint(float normalizedX, float normalizedY)
        {
            return _hitRegion.Contains(normalizedX, normalizedY);
        }

        public void SetPaused(bool paused)
        {
            _paused = paused;
            if (_idleScheduler != null) _idleScheduler.SetPaused(paused);
        }

        public void Tick(float deltaTime)
        {
            if (_disposed) return;
            if (deltaTime < 0f) deltaTime = 0f;
            if (deltaTime > 0.1f) deltaTime = 0.1f;

            AvatarStage stage = _stageController.Stage;
            if (stage == AvatarStage.Hatching) _hatchWobbleTime += deltaTime;

            if (_egg != null)
            {
                float wobble = stage == AvatarStage.Hatching
                    ? Mathf.Clamp01(_hatchWobbleTime / Mathf.Max(0.01f, _options.HatchWobbleSeconds))
                    : 0f;
                _egg.Tick(deltaTime, wobble);
            }

            if (_instance != null && _characterRoot != null && _characterRoot.activeInHierarchy)
            {
                if (_idleScheduler != null && _currentAction == null)
                {
                    string quietAction = _idleScheduler.Tick(deltaTime);
                    if (quietAction != null)
                    {
                        Log("idle action: " + quietAction);
                        PlayAction(quietAction);
                    }
                }

                AvatarPose pose = TickAction(deltaTime);
                UpdateBlink(deltaTime, pose.EyeBlink);
                UpdateGaze(deltaTime);
                ApplyPose(deltaTime, pose);
                ApplyFinalExpressionWeights(Mathf.Max(pose.EyeBlink, _blinkWeightFromAction));
            }

            UpdateHitRegion();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _stageController.Changed -= OnStageControllerChanged;
            DestroyCharacter();

            if (_egg != null)
            {
                _egg.Dispose();
                _egg = null;
            }

            _hitRegion.Clear();
            StageChanged = null;
        }

        // ---------------------------------------------------------------- loading

        private void Fail(string message)
        {
            _loadStatus = AvatarLoadStatus.Failed;
            _lastError = message;
            Log(message);
            SetStageVisuals();
        }

        private void AttachCharacter(Vrm10Instance instance)
        {
            _instance = instance;
            _characterRoot = instance.gameObject;

            Transform root = instance.transform;
            root.SetParent(_parent, false);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.Euler(0f, _options.ModelYawDegrees, 0f);
            root.localScale = Vector3.one;
            _modelRoot = root;

            var renderers = new List<Renderer>();
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                {
                    renderers.Add(renderer);
                }
            }

            _characterRenderers = renderers.ToArray();

            // Fit the model into the pet camera: uniform scale by height, feet on GroundY.
            Bounds bounds = ComputeCombinedBounds(_characterRenderers);
            if (bounds.size.y > 0.0001f && _options.TargetHeightWorld > 0f)
            {
                float scale = _options.TargetHeightWorld / bounds.size.y;
                root.localScale = Vector3.one * scale;
            }

            Bounds scaledBounds = ComputeCombinedBounds(_characterRenderers);
            float offsetX = scaledBounds.center.x;
            float offsetY = _options.GroundYWorld - scaledBounds.min.y;
            Vector3 basePosition = new Vector3(-offsetX, offsetY, 0f);
            root.localPosition = basePosition;

            _baseModelPosition = basePosition;

            CacheBones(instance);
            CacheExpressionKeys(instance);
            _idleScheduler = new IdleActionScheduler(
                _actions.QuietIds,
                _options.IdleMinIntervalSeconds,
                _options.IdleMaxIntervalSeconds,
                _options.IdleSeed);
            _idleScheduler.SetPaused(_paused);

            SetStageVisuals();

            // Re-apply any expression that was requested before the model finished loading.
            if (!string.IsNullOrEmpty(_activeExpressionId))
            {
                SetExpression(_activeExpressionId);
            }
        }

        private void CacheBones(Vrm10Instance instance)
        {
            _baseRotations.Clear();
            _head = GetBone(instance, HumanBodyBones.Head);
            _spine = GetBone(instance, HumanBodyBones.Spine);
            _leftUpperArm = GetBone(instance, HumanBodyBones.LeftUpperArm);
            _rightUpperArm = GetBone(instance, HumanBodyBones.RightUpperArm);

            foreach (Transform bone in new[] { _head, _spine, _leftUpperArm, _rightUpperArm })
            {
                if (bone != null && !_baseRotations.ContainsKey(bone))
                {
                    _baseRotations[bone] = Quaternion.Inverse(_modelRoot.rotation) * bone.rotation;
                }
            }
        }

        private static Transform GetBone(Vrm10Instance instance, HumanBodyBones bone)
        {
            Transform result;
            return instance.TryGetBoneTransform(bone, out result) ? result : null;
        }

        private void CacheExpressionKeys(Vrm10Instance instance)
        {
            _expressionKeys.Clear();
            Vrm10RuntimeExpression expression = instance.Runtime.Expression;
            if (expression == null) return;

            foreach (ExpressionKey key in expression.ExpressionKeys)
            {
                if (string.IsNullOrEmpty(key.Name)) continue;
                if (!_expressionKeys.ContainsKey(key.Name)) _expressionKeys[key.Name] = key;
            }
        }

        private void ResolveExpressionKeyName(string targetExpression, out string keyName)
        {
            keyName = null;
            if (string.IsNullOrEmpty(targetExpression)) return;
            if (_expressionKeys.ContainsKey(targetExpression))
            {
                keyName = targetExpression;
                return;
            }

            // Not present on the loaded model; remember it so a warning is logged once.
            keyName = null;
            Log("Model has no expression named '" + targetExpression + "'; ignoring.");
        }

        private void DestroyCharacter()
        {
            if (_instance != null)
            {
                DestroyObject(_instance.gameObject);
            }

            _instance = null;
            _characterRoot = null;
            _modelRoot = null;
            _characterRenderers = Array.Empty<Renderer>();
            _baseRotations.Clear();
            _expressionKeys.Clear();
            _head = null;
            _spine = null;
            _leftUpperArm = null;
            _rightUpperArm = null;
            _currentAction = null;
            _actionElapsed = 0f;
            _activeExpressionId = null;
            _activeExpressionKeyName = null;
            _activeExpressionWeight = 0f;
            _blinkWeightFromAction = 0f;
            SetStageVisuals();
        }

        private static void DestroyObject(GameObject target)
        {
            if (target == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }

        // ---------------------------------------------------------------- stage

        private void OnStageControllerChanged(AvatarStage stage)
        {
            SetStageVisuals();
            Action<AvatarStage> handler = StageChanged;
            if (handler != null) handler(stage);
        }

        private void SetStageVisuals()
        {
            AvatarStage stage = _stageController.Stage;
            bool showCharacter = stage == AvatarStage.Character && _instance != null;
            bool showEgg = !showCharacter;

            if (_characterRoot != null && _characterRoot.activeSelf != showCharacter)
            {
                _characterRoot.SetActive(showCharacter);
            }

            if (_egg != null) _egg.SetVisible(showEgg);
        }

        private void RevealCharacter()
        {
            _hatchWobbleTime = 0f;
            SetStageVisuals();
            _breathTime = 0f;
            _blinkCountdown = 2f + (_options.IdleSeed % 3);
            _blinkRemaining = 0f;
            if (_idleScheduler != null) _idleScheduler.Reset();
            SetExpression("happy");
            PlayAction("hop");
        }

        // ---------------------------------------------------------------- animation

        private AvatarPose TickAction(float deltaTime)
        {
            if (_currentAction == null) return default(AvatarPose);

            _actionElapsed += deltaTime;
            AvatarPose pose = AvatarActionEvaluator.Evaluate(_currentAction, _actionElapsed);
            if (_actionElapsed >= _currentAction.DurationSeconds)
            {
                _currentAction = null;
                _actionElapsed = 0f;
            }

            return pose;
        }

        private void UpdateBlink(float deltaTime, float actionBlink)
        {
            if (_blinkRemaining > 0f)
            {
                _blinkRemaining -= deltaTime;
                float total = 0.14f;
                float progress = 1f - Mathf.Clamp01(_blinkRemaining / total);
                // Quick close, slightly slower open.
                float curve = progress < 0.4f ? progress / 0.4f : 1f - (progress - 0.4f) / 0.6f;
                _blinkWeightFromAction = Mathf.Max(0f, Mathf.Min(1f, curve));
                if (_blinkRemaining <= 0f) _blinkWeightFromAction = 0f;
            }
            else
            {
                _blinkWeightFromAction = Mathf.Max(0f, actionBlink);
                _blinkCountdown -= deltaTime;
                if (_blinkCountdown <= 0f)
                {
                    _blinkCountdown = 2.5f + UnityEngine.Random.value * 3.5f;
                    _blinkRemaining = 0.14f;
                }
            }
        }

        private void UpdateGaze(float deltaTime)
        {
            AvatarGazeAngles target = _hasGazeTarget
                ? AvatarGazeMath.ComputeTarget(
                    _gazeTargetX, _gazeTargetY,
                    _options.MaxGazeYawDeg, _options.MaxGazePitchDeg)
                : default(AvatarGazeAngles);

            _gazeCurrent = AvatarGazeMath.MoveTowards(
                _gazeCurrent, target, _options.GazeDegreesPerSecond, deltaTime);

            if (_instance != null)
            {
                // The character faces the camera: pointer-right is the character's left,
                // i.e. negative VRM yaw (VRM yaw positive = head's right).
                _instance.Runtime.LookAt.SetYawPitchManually(-_gazeCurrent.YawDeg, _gazeCurrent.PitchDeg);
            }
        }

        private void ApplyPose(float deltaTime, AvatarPose pose)
        {
            if (_instance == null || _modelRoot == null) return;

            Quaternion rootRotation = _modelRoot.rotation;
            foreach (KeyValuePair<Transform, Quaternion> pair in _baseRotations)
            {
                if (pair.Key != null) pair.Key.rotation = rootRotation * pair.Value;
            }

            _breathTime += deltaTime;
            if (_breathTime > 10000f) _breathTime = 0f;
            float breathing = Mathf.Sin(_breathTime * 1.6f) * 0.8f;

            // Head: action gesture + a light share of the gaze direction.
            // Model-space Euler: +X = nod down, +Y = turn to the character's right, +Z = tilt.
            float headPitch = pose.HeadPitchDeg + breathing * 0.3f - _gazeCurrent.PitchDeg * 0.25f;
            float headYaw = pose.HeadYawDeg - _gazeCurrent.YawDeg * 0.35f;
            ApplyModelDelta(_head, Quaternion.Euler(headPitch, headYaw, pose.HeadRollDeg));

            // Spine: breathing plus stretch actions.
            ApplyModelDelta(_spine, Quaternion.Euler(pose.SpineStretchDeg + breathing, 0f, 0f));

            // Arms: relaxed down from the T-pose; raise/ swing actions lift them back up.
            float relaxed = _options.RelaxedArmAngleDegrees;
            float leftArmZ = relaxed - pose.LeftArmRaiseDeg;
            float rightArmZ = -relaxed + pose.RightArmRaiseDeg;
            ApplyModelDelta(_leftUpperArm, Quaternion.Euler(0f, 0f, leftArmZ));
            ApplyModelDelta(_rightUpperArm, Quaternion.Euler(0f, pose.RightArmSwingDeg, rightArmZ));

            // Root: hop lift.
            if (_characterRoot != null)
            {
                Vector3 lift = new Vector3(0f, pose.RootLiftNorm * _options.HopHeightWorld, 0f);
                _instance.transform.localPosition = _baseModelPosition + lift;
            }
        }

        private void ApplyModelDelta(Transform bone, Quaternion modelSpaceDelta)
        {
            if (bone == null || _modelRoot == null) return;
            Quaternion baseRotation;
            if (_baseRotations.TryGetValue(bone, out baseRotation))
            {
                bone.rotation = _modelRoot.rotation * (modelSpaceDelta * baseRotation);
            }
        }

        private void ApplyFinalExpressionWeights(float blinkWeight)
        {
            if (_instance == null || _expressionKeys.Count == 0) return;

            Vrm10RuntimeExpression expression = _instance.Runtime.Expression;
            if (expression == null) return;

            var weights = new Dictionary<ExpressionKey, float>();

            if (!string.IsNullOrEmpty(_activeExpressionKeyName) &&
                _expressionKeys.TryGetValue(_activeExpressionKeyName, out ExpressionKey activeKey))
            {
                weights[activeKey] = Mathf.Clamp01(_activeExpressionWeight);
            }

            // Five-vowel mouth shapes (A/I/U/E/O -> aa/ih/ou/ee/oh).
            bool hasVowel = _vowelMixer.HasActiveVowel;
            for (int i = 0; i < 5; i++)
            {
                var vowel = (AvatarVowel)i;
                float weight = _vowelMixer.GetWeight(vowel);
                if (vowel == AvatarVowel.A && !hasVowel)
                {
                    weight = Mathf.Max(weight, _mouthOpen);
                }

                if (weight <= 0f) continue;
                string presetName = AvatarVowelMixer.ExpressionPresetName(vowel);
                if (_expressionKeys.TryGetValue(presetName, out ExpressionKey vowelKey))
                {
                    float existing;
                    weights.TryGetValue(vowelKey, out existing);
                    weights[vowelKey] = Mathf.Max(existing, Mathf.Clamp01(weight));
                }
            }

            if (blinkWeight > 0.001f &&
                _expressionKeys.TryGetValue("blink", out ExpressionKey blinkKey))
            {
                float existing;
                weights.TryGetValue(blinkKey, out existing);
                weights[blinkKey] = Mathf.Max(existing, Mathf.Clamp01(blinkWeight));
            }

            foreach (ExpressionKey key in _expressionKeys.Values)
            {
                float weight;
                weights.TryGetValue(key, out weight);
                expression.SetWeight(key, weight);
            }
        }

        // ---------------------------------------------------------------- hit test

        private void UpdateHitRegion()
        {
            _hitRegion.Clear();
            if (_camera == null) return;

            Renderer[] renderers = null;
            AvatarStage stage = _stageController.Stage;
            if (stage == AvatarStage.Character)
            {
                renderers = _characterRenderers;
            }
            else if (_egg != null && _egg.Renderer != null)
            {
                renderers = new Renderer[] { _egg.Renderer };
            }

            if (renderers == null) return;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

                ProjectBoundsToHitRegion(renderer.bounds);
            }
        }

        private void ProjectBoundsToHitRegion(Bounds bounds)
        {
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            float minU = float.MaxValue, minV = float.MaxValue;
            float maxU = float.MinValue, maxV = float.MinValue;

            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y,
                    (i & 4) == 0 ? min.z : max.z);

                Vector3 viewport = _camera.WorldToViewportPoint(corner);
                if (viewport.z < 0f) return; // behind the camera

                if (viewport.x < minU) minU = viewport.x;
                if (viewport.x > maxU) maxU = viewport.x;
                if (viewport.y < minV) minV = viewport.y;
                if (viewport.y > maxV) maxV = viewport.y;
            }

            // Viewport y is up; the client hit region is y-down (0 top .. 1 bottom).
            _hitRegion.AddRect(minU, 1f - maxV, maxU, 1f - minV);
        }

        private static Bounds ComputeCombinedBounds(IReadOnlyList<Renderer> renderers)
        {
            bool hasBounds = false;
            Bounds combined = new Bounds(Vector3.zero, Vector3.zero);
            if (renderers == null) return combined;

            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                if (!hasBounds)
                {
                    combined = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderer.bounds);
                }
            }

            return combined;
        }

        // ---------------------------------------------------------------- helpers

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(VrmAvatarAdapter));
        }

        private void Log(string message)
        {
            if (_options.Log != null) _options.Log("[Xiaosu.Avatar.Vrm3D] " + message);
        }
    }
}
