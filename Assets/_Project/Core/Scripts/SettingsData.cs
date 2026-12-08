using System;

namespace PrototipoMove.Core
{
    [Serializable]
    public class SettingsData
    {
        // Áudio (0.0 a 1.0)
        public float masterVolume;
        public float musicVolume;
        public float sfxVolume;

        // Vídeo
        public bool isFullscreen;
        public int targetFps; // Valores validados pelo GameSettingsConfig (ex.: 30 ou 60)
        public bool vSyncEnabled;

        // Controles / Câmera
        public float cameraSensitivity;
        public bool invertYAxis;

        public SettingsData Clone()
        {
            return (SettingsData)MemberwiseClone();
        }
    }
}