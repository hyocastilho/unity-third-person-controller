using UnityEngine;

namespace PrototipoMove.Core
{
    [CreateAssetMenu(fileName = "DefaultGameSettings", menuName = "PrototipoMove/Core/Game Settings Config")]
    public class GameSettingsConfig : ScriptableObject
    {
        [Header("Padrões de Áudio (0.0 a 1.0)")]
        [Range(0f, 1f)] public float defaultMasterVolume = 1f;
        [Range(0f, 1f)] public float defaultMusicVolume = 0.8f;
        [Range(0f, 1f)] public float defaultSfxVolume = 1f;

        [Header("Padrões de Vídeo")]
        public bool defaultFullscreen = true;
        public int defaultTargetFps = 60;
        public bool defaultVSync = false;

        [Tooltip("Opções exibidas no seletor de FPS do menu.")]
        public int[] availableFpsOptions = new int[] { 30, 60 };

        [Header("Padrões e Limites de Câmera")]
        [Min(0.05f)] public float minSensitivity = 0.2f;
        [Min(0.1f)] public float maxSensitivity = 3.0f;
        public float defaultCameraSensitivity = 1.0f;
        public bool defaultInvertYAxis = false;

        public SettingsData CreateDefaultData()
        {
            return new SettingsData
            {
                masterVolume = defaultMasterVolume,
                musicVolume = defaultMusicVolume,
                sfxVolume = defaultSfxVolume,
                isFullscreen = defaultFullscreen,
                targetFps = defaultTargetFps,
                vSyncEnabled = defaultVSync,
                cameraSensitivity = Mathf.Clamp(defaultCameraSensitivity, minSensitivity, maxSensitivity),
                invertYAxis = defaultInvertYAxis
            };
        }
    }
}