using System;
using System.Collections;
using System.Collections.Generic;
using PrototipoMove.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace PrototipoMove.UI.Intro
{
    [RequireComponent(typeof(VideoPlayer))]
    public class IntroManager : MonoBehaviour
    {
        public enum IntroItemType
        {
            Video,
            Image
        }

        [Serializable]
        public struct IntroItem
        {
            public IntroItemType type;
            public VideoClip videoClip;
            public Sprite logoSprite;

            [Tooltip("Usado apenas quando o tipo for Image.")]
            [Min(0.1f)] public float imageDuration;
        }

        [Header("Referências de UI")]
        [SerializeField] private RawImage videoDisplay;
        [SerializeField] private Image logoDisplay;
        [SerializeField] private Image fadeOverlay;

        [Header("Sequência da Intro")]
        [SerializeField] private List<IntroItem> introSequence = new List<IntroItem>();

        [Header("Tempos de Transição (segundos)")]
        [SerializeField, Min(0f)] private float fadeInDuration = 0.8f;
        [SerializeField, Min(0f)] private float fadeOutDuration = 0.8f;
        [SerializeField, Min(0f)] private float delayBetweenItems = 0.3f;

        [Header("Estabilização e Failsafes")]
        [SerializeField, Min(1)] private int requiredStableFrames = 8;
        [SerializeField, Min(0.01f)] private float maxStableDeltaTime = 0.033f;
        [SerializeField, Min(0.2f)] private float warmupTimeout = 2.0f;
        [SerializeField, Min(1f)] private float videoPrepareTimeout = 5f;

        [Header("Próxima Cena")]
        [SerializeField] private string nextSceneName = "01_MainMenu";

        private VideoPlayer _videoPlayer;
        private bool _isVideoFinished;
        private bool _hasVideoError;
        private bool _isFirstFrameReady;

        private void Awake()
        {
            _videoPlayer = GetComponent<VideoPlayer>();
            _videoPlayer.playOnAwake = false;
            _videoPlayer.renderMode = VideoRenderMode.APIOnly;

            if (videoDisplay != null)
                videoDisplay.gameObject.SetActive(false);

            if (logoDisplay != null)
            {
                logoDisplay.preserveAspect = true;
                logoDisplay.gameObject.SetActive(false);
            }

            if (fadeOverlay != null)
            {
                fadeOverlay.gameObject.SetActive(true);
                SetFadeAlpha(1f);
            }
        }

        private void Start()
        {
            StartCoroutine(PlayIntroSequence());
        }

        private void OnDestroy()
        {
            CleanupVideoPlayer();
        }

        private IEnumerator PlayIntroSequence()
        {
            yield return WaitForEngineStabilization();

            foreach (IntroItem item in introSequence)
            {
                if (item.type == IntroItemType.Video && item.videoClip != null)
                {
                    yield return PlayVideoItem(item.videoClip);
                }
                else if (item.type == IntroItemType.Image && item.logoSprite != null)
                {
                    yield return PlayImageItem(item.logoSprite, item.imageDuration);
                }

                if (delayBetweenItems > 0f)
                    yield return new WaitForSecondsRealtime(delayBetweenItems);
            }

            LoadNextScene();
        }

        private IEnumerator WaitForEngineStabilization()
        {
            // Descarta os primeiros frames onde ocorre o pico de inicialização da cena/Editor
            yield return null;
            yield return null;

            int consecutiveStableFrames = 0;
            float elapsed = 0f;

            while (consecutiveStableFrames < requiredStableFrames && elapsed < warmupTimeout)
            {
                float dt = Time.unscaledDeltaTime;
                elapsed += dt;

                if (dt <= maxStableDeltaTime)
                    consecutiveStableFrames++;
                else
                    consecutiveStableFrames = 0;

                yield return null;
            }
        }

        private IEnumerator PlayVideoItem(VideoClip clip)
        {
            _isVideoFinished = false;
            _hasVideoError = false;
            _isFirstFrameReady = false;

            _videoPlayer.Stop();
            _videoPlayer.source = VideoSource.VideoClip;
            _videoPlayer.clip = clip;

            float masterVolume = SettingsManager.Instance != null && SettingsManager.Instance.CurrentSettings != null
                ? SettingsManager.Instance.CurrentSettings.masterVolume
                : 1f;

            // Direct evita fila extra de DSP no Unity e ainda aceita controle de volume via SetDirectAudioVolume
            if (clip.audioTrackCount > 0)
            {
                _videoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;
                _videoPlayer.controlledAudioTrackCount = 1;
                _videoPlayer.EnableAudioTrack(0, true);
                _videoPlayer.SetDirectAudioMute(0, false);
                _videoPlayer.SetDirectAudioVolume(0, masterVolume);
            }
            else
            {
                _videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
                _videoPlayer.controlledAudioTrackCount = 0;
            }

            _videoPlayer.errorReceived += HandleVideoError;
            _videoPlayer.loopPointReached += HandleVideoFinished;

            _videoPlayer.Prepare();

            float prepareElapsed = 0f;
            while (!_videoPlayer.isPrepared && !_hasVideoError && prepareElapsed < videoPrepareTimeout)
            {
                prepareElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (_hasVideoError || !_videoPlayer.isPrepared)
            {
                Debug.LogWarning($"[IntroManager] Falha ou timeout ao preparar o vídeo '{clip.name}'. Pulando item.");
                CleanupVideoPlayer();
                yield break;
            }

            // Aguarda 1 frame completo após isPrepared para o backend nativo (Direct/WMF) concluir o bind de áudio antes do Play
            yield return null;

            if (clip.audioTrackCount > 0)
            {
                _videoPlayer.SetDirectAudioMute(0, false);
                _videoPlayer.SetDirectAudioVolume(0, masterVolume);
            }

            // Ativa o callback apenas para confirmar a entrega real do frame 0 na GPU
            _videoPlayer.sendFrameReadyEvents = true;
            _videoPlayer.frameReady += HandleFirstFrameReady;
            _videoPlayer.Play();

            float firstFrameElapsed = 0f;
            while (!_isFirstFrameReady && !_hasVideoError && !_isVideoFinished && firstFrameElapsed < videoPrepareTimeout)
            {
                firstFrameElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            // Desliga imediatamente para não gerar custo de CPU nos frames seguintes
            _videoPlayer.frameReady -= HandleFirstFrameReady;
            _videoPlayer.sendFrameReadyEvents = false;

            if (_hasVideoError || _videoPlayer.texture == null)
            {
                Debug.LogWarning($"[IntroManager] Vídeo '{clip.name}' não entregou textura válida na GPU. Pulando item.");
                CleanupVideoPlayer();
                yield break;
            }

            videoDisplay.texture = _videoPlayer.texture;
            videoDisplay.gameObject.SetActive(true);

            yield return Fade(1f, 0f, fadeInDuration);

            // Failsafe: evita tela preta infinita caso o decodificador trave no meio do vídeo
            float maxPlaybackDuration = (float)clip.length + 3f;
            float playbackElapsed = 0f;
            while (!_isVideoFinished && !_hasVideoError && playbackElapsed < maxPlaybackDuration)
            {
                playbackElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return Fade(0f, 1f, fadeOutDuration);

            CleanupVideoPlayer();
        }

        private IEnumerator PlayImageItem(Sprite sprite, float duration)
        {
            logoDisplay.sprite = sprite;
            logoDisplay.preserveAspect = true;
            logoDisplay.gameObject.SetActive(true);

            yield return Fade(1f, 0f, fadeInDuration);
            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, duration));
            yield return Fade(0f, 1f, fadeOutDuration);

            logoDisplay.gameObject.SetActive(false);
            logoDisplay.sprite = null;
        }

        private IEnumerator Fade(float startAlpha, float endAlpha, float duration)
        {
            if (fadeOverlay == null)
                yield break;

            if (duration <= 0f)
            {
                SetFadeAlpha(endAlpha);
                yield break;
            }

            float elapsed = 0f;
            SetFadeAlpha(startAlpha);

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                SetFadeAlpha(Mathf.Lerp(startAlpha, endAlpha, t));
                yield return null;
            }

            SetFadeAlpha(endAlpha);
        }

        private void HandleFirstFrameReady(VideoPlayer source, long frameIdx)
        {
            _isFirstFrameReady = true;
        }

        private void HandleVideoFinished(VideoPlayer source)
        {
            _isVideoFinished = true;
        }

        private void HandleVideoError(VideoPlayer source, string message)
        {
            _hasVideoError = true;
            Debug.LogError($"[IntroManager] Erro no VideoPlayer: {message}");
        }

        private void CleanupVideoPlayer()
        {
            if (_videoPlayer != null)
            {
                _videoPlayer.frameReady -= HandleFirstFrameReady;
                _videoPlayer.loopPointReached -= HandleVideoFinished;
                _videoPlayer.errorReceived -= HandleVideoError;
                _videoPlayer.sendFrameReadyEvents = false;

                if (_videoPlayer.isPlaying)
                    _videoPlayer.Stop();

                _videoPlayer.clip = null;
            }

            if (videoDisplay != null)
            {
                videoDisplay.gameObject.SetActive(false);
                videoDisplay.texture = null;
            }
        }

        private void SetFadeAlpha(float alpha)
        {
            Color color = fadeOverlay.color;
            color.a = alpha;
            fadeOverlay.color = color;
        }

        private void LoadNextScene()
        {
            if (Application.CanStreamedLevelBeLoaded(nextSceneName))
            {
                SceneManager.LoadScene(nextSceneName, LoadSceneMode.Single);
            }
            else
            {
                Debug.LogWarning($"[IntroManager] Sequência finalizada, mas a cena '{nextSceneName}' ainda não está nos Build Settings.");
            }
        }
    }
}