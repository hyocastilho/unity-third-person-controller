using PrototipoMove.Core;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PrototipoMove.Camera
{
    /// <summary>
    /// Ponte leve entre o Gameplay (ICameraFollowTarget / GameCore) e a CinemachineCamera (Cinemachine 3 / Unity 6).
    /// Delega órbita, damping e anti-clipping (Deoccluder) ao Cinemachine e controla apenas:
    /// - FOV dinâmico e afastamento de órbita no sprint
    /// - Enquadramento sobre o ombro (Regra dos Terços + ToggleCamera)
    /// - Noise sutil de corrida (Perlin)
    /// - Gate de input por GameState + sensibilidade/inversão Y de SettingsManager (Mouse + Gamepad)
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CinemachineCamera))]
    public class CinemachineCameraBridge : MonoBehaviour
    {
        [Header("Alvo (opcional — usa ActivePlayerRegistry se vazio)")]
        [SerializeField] private Transform followTargetOverride;
        [Tooltip("Filho opcional no alvo usado como pivô de câmera (ex.: CameraPivot em Y = 1.58 m).")]
        [SerializeField] private string optionalPivotChildName = "CameraPivot";

        [Header("FOV Dinâmico (Estética Medieval AAA: 50° a 60°)")]
        [SerializeField, Range(40f, 70f)] private float explorationFov = 54f;
        [SerializeField, Range(45f, 75f)] private float sprintFov = 60f;
        [SerializeField, Range(38f, 65f)] private float shoulderFov = 48f;
        [SerializeField, Range(0.05f, 1f)] private float fovSmoothTime = 0.25f;

        [Header("Distância Dinâmica (Escala do RadialAxis da Órbita)")]
        [SerializeField, Range(0.5f, 1.5f)] private float explorationRadialScale = 1.0f;
        [SerializeField, Range(0.8f, 1.8f)] private float sprintRadialScale = 1.15f;
        [SerializeField, Range(0.5f, 1.2f)] private float shoulderRadialScale = 0.78f;
        [SerializeField, Range(0.05f, 1f)] private float radialSmoothTime = 0.30f;

        [Header("Enquadramento Sobre o Ombro (Screen Space — Regra dos Terços)")]
        [Tooltip("X negativo desloca o cavaleiro à esquerda, abrindo o cenário medieval à direita.")]
        [SerializeField] private Vector2 explorationScreenPosition = new Vector2(-0.10f, 0.04f);
        [SerializeField] private Vector2 shoulderScreenPosition = new Vector2(-0.22f, 0.02f);
        [SerializeField, Range(0.05f, 1f)] private float compositionSmoothTime = 0.25f;

        [Header("Sensibilidade Dual (Mouse / Gamepad — multiplicada por SettingsManager)")]
        [SerializeField, Min(0.01f)] private float mouseSensitivity = 0.16f;
        [SerializeField, Min(10f)] private float gamepadSensitivity = 135f;
        [SerializeField, Min(0f)] private float cursorLockDelay = 0.20f;

        [Header("Camera Shake / Peso de Corrida (Opcional: Perlin Noise)")]
        [SerializeField, Min(0f)] private float idleNoiseAmplitude = 0.04f;
        [SerializeField, Min(0f)] private float sprintNoiseAmplitude = 0.35f;
        [SerializeField, Min(0f)] private float idleNoiseFrequency = 0.45f;
        [SerializeField, Min(0f)] private float sprintNoiseFrequency = 1.55f;
        [SerializeField, Range(0.05f, 1f)] private float noiseSmoothTime = 0.22f;

        [Header("Segurança")]
        [SerializeField] private bool enforceDeoccluderEnabled = true;

        private CinemachineCamera _cmCamera;
        private CinemachineOrbitalFollow _orbitalFollow;
        private CinemachineRotationComposer _rotationComposer;
        private CinemachineInputAxisController _inputAxisController;
        private CinemachineBasicMultiChannelPerlin _noise;
        private CinemachineDeoccluder _deoccluder;

        private ICameraFollowTarget _followTargetData;
        private InputManager _inputManager;
        private GameStateManager _gameStateManager;
        private bool _isCoreSubscribed;
        private bool _isShoulderMode;
        private float _inputLockTimer;

        private float _currentFov;
        private float _fovVelocity;
        private float _currentRadialScale;
        private float _radialVelocity;
        private Vector2 _currentScreenPos;
        private Vector2 _screenPosVelocity;
        private float _currentNoiseAmp;
        private float _noiseAmpVelocity;
        private float _currentNoiseFreq;
        private float _noiseFreqVelocity;

        private void Awake()
        {
            _cmCamera = GetComponent<CinemachineCamera>();
            _orbitalFollow = GetComponent<CinemachineOrbitalFollow>();
            _rotationComposer = GetComponent<CinemachineRotationComposer>();
            _inputAxisController = GetComponent<CinemachineInputAxisController>();
            _noise = GetComponent<CinemachineBasicMultiChannelPerlin>();
            _deoccluder = GetComponent<CinemachineDeoccluder>();

            ConfigureInputControllerBridge();
            InitializeDynamicState();
        }

        private void OnEnable()
        {
            TrySubscribeCore();
            ActivePlayerRegistry.OnChanged += HandleActivePlayerChanged;
        }

        private void Start()
        {
            TrySubscribeCore();

            Transform initialTarget = followTargetOverride != null
                ? followTargetOverride
                : ActivePlayerRegistry.Current?.Transform;

            if (initialTarget != null)
                BindTarget(initialTarget);
            else if (_cmCamera.Follow != null)
                _followTargetData = _cmCamera.Follow.GetComponentInParent<ICameraFollowTarget>();

            if (enforceDeoccluderEnabled && _deoccluder != null)
            {
                _deoccluder.enabled = true;
                _deoccluder.AvoidObstacles.Enabled = true;
            }

            _inputLockTimer = cursorLockDelay;
        }

        private void OnDisable()
        {
            UnsubscribeCore();
            ActivePlayerRegistry.OnChanged -= HandleActivePlayerChanged;

            if (_inputAxisController != null)
                _inputAxisController.ReadControlValueOverride = null;
        }

        private void LateUpdate()
        {
            if (_inputLockTimer > 0f)
                _inputLockTimer = Mathf.Max(0f, _inputLockTimer - Time.unscaledDeltaTime);

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            bool isGameplay = _gameStateManager == null || _gameStateManager.CurrentState == GameState.Gameplay;
            SyncInputAxisEnabled(isGameplay);

            if (!isGameplay)
                return;

            bool isSprinting = _followTargetData != null && _followTargetData.IsSprinting;

            UpdateDynamicFov(isSprinting, dt);
            UpdateDynamicOrbitRadius(isSprinting, dt);
            UpdateDynamicComposition(dt);
            UpdateSprintNoise(isSprinting, dt);
        }

        /// <summary>
        /// Permite trocar o alvo em runtime (ex.: Player a pé <-> Montaria) mantendo a mesma câmera Cinemachine.
        /// </summary>
        public void BindTarget(Transform rootTarget)
        {
            if (rootTarget == null)
                return;

            _followTargetData = rootTarget.GetComponent<ICameraFollowTarget>()
                ?? rootTarget.GetComponentInParent<ICameraFollowTarget>();

            Transform trackingTransform = rootTarget;
            if (!string.IsNullOrEmpty(optionalPivotChildName))
            {
                Transform pivot = rootTarget.Find(optionalPivotChildName);
                if (pivot != null)
                    trackingTransform = pivot;
            }

            _cmCamera.Follow = trackingTransform;
            _cmCamera.LookAt = trackingTransform;
        }

        private void ConfigureInputControllerBridge()
        {
            if (_inputAxisController == null)
                return;

            // InputManager é a fonte única de verdade para Enable/Disable dos Action Maps
            _inputAxisController.AutoEnableInputs = false;
            _inputAxisController.ReadControlValueOverride = ReadCameraLookInput;
        }

        private float ReadCameraLookInput(
            InputAction action,
            IInputAxisOwner.AxisDescriptor.Hints hint,
            UnityEngine.Object context,
            CinemachineInputAxisController.Reader.ControlValueReader defaultReader)
        {
            if (!Application.isFocused || Cursor.lockState != CursorLockMode.Locked || _inputLockTimer > 0f)
                return 0f;

            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return 0f;

            float dt = Time.deltaTime;
            if (dt <= 0.00001f)
                return 0f;

            Vector2 lookInput = _inputManager != null
                ? _inputManager.LookInput
                : (action != null ? action.ReadValue<Vector2>() : Vector2.zero);

            float rawAxis = hint == IInputAxisOwner.AxisDescriptor.Hints.Y ? lookInput.y : lookInput.x;
            if (Mathf.Approximately(rawAxis, 0f))
                return 0f;

            float settingsMultiplier = 1f;
            bool invertY = false;

            if (GameCore.Instance?.Settings?.CurrentSettings != null)
            {
                settingsMultiplier = Mathf.Max(0.05f, GameCore.Instance.Settings.CurrentSettings.cameraSensitivity);
                invertY = GameCore.Instance.Settings.CurrentSettings.invertYAxis;
            }

            bool isGamepad = _inputManager != null
                ? _inputManager.IsCurrentLookGamepad
                : action?.activeControl?.device is Gamepad;

            // DefaultInputAxisDriver multiplica o retorno por dt (quando CancelDeltaTime == false):
            // - Gamepad: graus/segundo (multiplicado por dt pelo Cinemachine)
            // - Mouse: delta já em pixels/frame -> dividido por dt para manter graus exatos independentes de FPS
            float rate = isGamepad
                ? rawAxis * gamepadSensitivity * settingsMultiplier
                : (rawAxis * mouseSensitivity * settingsMultiplier) / dt;

            if (hint == IInputAxisOwner.AxisDescriptor.Hints.Y)
                return invertY ? rate : -rate;

            return rate;
        }

        private void SyncInputAxisEnabled(bool isGameplay)
        {
            if (_inputAxisController == null)
                return;

            bool allowInput = isGameplay && Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
            if (_inputAxisController.enabled != allowInput)
                _inputAxisController.enabled = allowInput;
        }

        private void InitializeDynamicState()
        {
            _currentFov = explorationFov;
            _currentRadialScale = explorationRadialScale;
            _currentScreenPos = explorationScreenPosition;
            _currentNoiseAmp = idleNoiseAmplitude;
            _currentNoiseFreq = idleNoiseFrequency;

            ApplyFov(_currentFov);

            if (_orbitalFollow != null)
            {
                var radial = _orbitalFollow.RadialAxis;
                radial.Range = new Vector2(
                    Mathf.Min(radial.Range.x, shoulderRadialScale - 0.08f),
                    Mathf.Max(radial.Range.y, sprintRadialScale + 0.15f));
                radial.Value = _currentRadialScale;
                _orbitalFollow.RadialAxis = radial;
            }

            if (_rotationComposer != null)
            {
                var composition = _rotationComposer.Composition;
                composition.ScreenPosition = _currentScreenPos;
                _rotationComposer.Composition = composition;
            }
        }

        private void UpdateDynamicFov(bool isSprinting, float dt)
        {
            float targetFov = _isShoulderMode
                ? (isSprinting ? shoulderFov + 4f : shoulderFov)
                : (isSprinting ? sprintFov : explorationFov);

            _currentFov = Mathf.SmoothDamp(_currentFov, targetFov, ref _fovVelocity, fovSmoothTime, Mathf.Infinity, dt);
            ApplyFov(_currentFov);
        }

        private void ApplyFov(float fov)
        {
            LensSettings lens = _cmCamera.Lens;
            lens.FieldOfView = fov;
            _cmCamera.Lens = lens;
        }

        private void UpdateDynamicOrbitRadius(bool isSprinting, float dt)
        {
            if (_orbitalFollow == null)
                return;

            float targetScale = _isShoulderMode
                ? shoulderRadialScale
                : (isSprinting ? sprintRadialScale : explorationRadialScale);

            _currentRadialScale = Mathf.SmoothDamp(
                _currentRadialScale,
                targetScale,
                ref _radialVelocity,
                radialSmoothTime,
                Mathf.Infinity,
                dt);

            var radialAxis = _orbitalFollow.RadialAxis;
            radialAxis.Value = _currentRadialScale;
            _orbitalFollow.RadialAxis = radialAxis;
        }

        private void UpdateDynamicComposition(float dt)
        {
            if (_rotationComposer == null)
                return;

            Vector2 targetScreenPos = _isShoulderMode ? shoulderScreenPosition : explorationScreenPosition;
            _currentScreenPos = Vector2.SmoothDamp(
                _currentScreenPos,
                targetScreenPos,
                ref _screenPosVelocity,
                compositionSmoothTime,
                Mathf.Infinity,
                dt);

            var composition = _rotationComposer.Composition;
            composition.ScreenPosition = _currentScreenPos;
            _rotationComposer.Composition = composition;
        }

        private void UpdateSprintNoise(bool isSprinting, float dt)
        {
            if (_noise == null)
                return;

            float targetAmp = isSprinting
                ? (_isShoulderMode ? sprintNoiseAmplitude * 0.5f : sprintNoiseAmplitude)
                : idleNoiseAmplitude;
            float targetFreq = isSprinting ? sprintNoiseFrequency : idleNoiseFrequency;

            _currentNoiseAmp = Mathf.SmoothDamp(_currentNoiseAmp, targetAmp, ref _noiseAmpVelocity, noiseSmoothTime, Mathf.Infinity, dt);
            _currentNoiseFreq = Mathf.SmoothDamp(_currentNoiseFreq, targetFreq, ref _noiseFreqVelocity, noiseSmoothTime, Mathf.Infinity, dt);

            _noise.AmplitudeGain = _currentNoiseAmp;
            _noise.FrequencyGain = _currentNoiseFreq;
        }

        private void TrySubscribeCore()
        {
            if (_isCoreSubscribed || GameCore.Instance == null)
                return;

            _inputManager = GameCore.Instance.Input;
            _gameStateManager = GameCore.Instance.GameState;

            if (_inputManager != null)
                _inputManager.OnToggleCameraPerformed += HandleToggleCamera;

            if (_gameStateManager != null)
                _gameStateManager.OnStateChanged += HandleGameStateChanged;

            _isCoreSubscribed = true;
        }

        private void UnsubscribeCore()
        {
            if (!_isCoreSubscribed)
                return;

            if (_inputManager != null)
                _inputManager.OnToggleCameraPerformed -= HandleToggleCamera;

            if (_gameStateManager != null)
                _gameStateManager.OnStateChanged -= HandleGameStateChanged;

            _isCoreSubscribed = false;
        }

        private void HandleToggleCamera()
        {
            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return;

            _isShoulderMode = !_isShoulderMode;
        }

        private void HandleGameStateChanged(GameState previous, GameState current)
        {
            if (current == GameState.Gameplay)
                _inputLockTimer = cursorLockDelay;
        }

        private void HandleActivePlayerChanged(IPlayerVitalsProvider player)
        {
            if (followTargetOverride == null && player != null)
                BindTarget(player.Transform);
        }
    }
}
