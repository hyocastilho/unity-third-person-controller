using System;
using System.IO;
using UnityEngine;

namespace PrototipoMove.Core
{
    [RequireComponent(typeof(FrameRateManager))]
    public class SettingsManager : MonoBehaviour
    {
        public static SettingsManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [Header("Configuração Editável (Fábrica)")]
        [SerializeField] private GameSettingsConfig defaultConfig;

        public GameSettingsConfig Config => defaultConfig;
        public SettingsData CurrentSettings { get; private set; }

        public event Action<SettingsData> OnSettingsApplied;

        private FrameRateManager _frameRateManager;
        private string _saveFilePath;

        public void Initialize(FrameRateManager frameRateManager)
        {
            Instance = this;
            _frameRateManager = frameRateManager != null
                ? frameRateManager
                : GetComponent<FrameRateManager>();

            if (defaultConfig == null)
            {
                Debug.LogWarning("[SettingsManager] DefaultGameSettings não atribuído no Inspector. Criando instância temporária.");
                defaultConfig = ScriptableObject.CreateInstance<GameSettingsConfig>();
            }

            _saveFilePath = Path.Combine(Application.persistentDataPath, "settings.json");

            LoadSettings();
            ApplySettings(CurrentSettings);
        }

        private void OnDestroy()
        {
            // Limpa a referência estática ao encerrar (evita vazamento se Domain Reload estiver desativado no Editor)
            if (Instance == this)
                Instance = null;
        }

        public void ApplyAndSave(SettingsData newSettings)
        {
            if (newSettings == null)
                return;

            CurrentSettings = newSettings.Clone();
            SanitizeSettings(CurrentSettings);
            ApplySettings(CurrentSettings);
            SaveSettings();
        }

        public void ResetToDefaults()
        {
            CurrentSettings = defaultConfig.CreateDefaultData();
            ApplySettings(CurrentSettings);
            SaveSettings();
        }

        private void ApplySettings(SettingsData data)
        {
            ApplyDisplayMode(data.isFullscreen);

            if (_frameRateManager != null)
                _frameRateManager.SetFrameRateSettings(data.vSyncEnabled, data.targetFps);

            if (!Mathf.Approximately(AudioListener.volume, data.masterVolume))
                AudioListener.volume = data.masterVolume;

            OnSettingsApplied?.Invoke(data);
        }

        private static void ApplyDisplayMode(bool isFullscreen)
        {
            // No Editor a janela Game não usa modo de tela do SO; evita chamadas redundantes no boot
#if !UNITY_EDITOR
            FullScreenMode targetMode = isFullscreen
                ? FullScreenMode.FullScreenWindow
                : FullScreenMode.Windowed;

            // Só altera o modo de janela se for diferente do atual para evitar flicker/recriação de swapchain
            if (Screen.fullScreenMode != targetMode)
                Screen.fullScreenMode = targetMode;
#endif
        }

        private void LoadSettings()
        {
            if (!File.Exists(_saveFilePath))
            {
                CurrentSettings = defaultConfig.CreateDefaultData();
                SaveSettings();
                return;
            }

            try
            {
                string json = File.ReadAllText(_saveFilePath);
                SettingsData loaded = JsonUtility.FromJson<SettingsData>(json);

                CurrentSettings = loaded ?? defaultConfig.CreateDefaultData();
                SanitizeSettings(CurrentSettings);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SettingsManager] Falha ao ler '{_saveFilePath}'. Restaurando padrões. Erro: {ex.Message}");
                CurrentSettings = defaultConfig.CreateDefaultData();
                SaveSettings();
            }
        }

        private void SaveSettings()
        {
            try
            {
                string json = JsonUtility.ToJson(CurrentSettings, true);
                string tempPath = _saveFilePath + ".tmp";
                File.WriteAllText(tempPath, json);

                if (File.Exists(_saveFilePath))
                {
                    File.Replace(tempPath, _saveFilePath, null);
                }
                else
                {
                    File.Move(tempPath, _saveFilePath);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SettingsManager] Erro ao salvar configurações em '{_saveFilePath}': {ex.Message}");
            }
        }

        private void SanitizeSettings(SettingsData data)
        {
            data.masterVolume = Mathf.Clamp01(data.masterVolume);
            data.musicVolume = Mathf.Clamp01(data.musicVolume);
            data.sfxVolume = Mathf.Clamp01(data.sfxVolume);
            data.cameraSensitivity = Mathf.Clamp(
                data.cameraSensitivity,
                defaultConfig.minSensitivity,
                defaultConfig.maxSensitivity
            );

            if (!IsValidFpsOption(data.targetFps))
                data.targetFps = defaultConfig.defaultTargetFps;
        }

        private bool IsValidFpsOption(int fps)
        {
            if (defaultConfig.availableFpsOptions == null || defaultConfig.availableFpsOptions.Length == 0)
                return fps == defaultConfig.defaultTargetFps;

            for (int i = 0; i < defaultConfig.availableFpsOptions.Length; i++)
            {
                if (defaultConfig.availableFpsOptions[i] == fps)
                    return true;
            }

            return false;
        }
    }
}