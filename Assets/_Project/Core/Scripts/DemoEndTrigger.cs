using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Gatilho de conclusão da mini-demo. Pausa o gameplay e exibe o ConfirmationModal persistente.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DemoEndTrigger : MonoBehaviour
    {
        [Header("Cena de Menu Principal")]
        [SerializeField] private string mainMenuSceneName = "01_MainMenu";

        [Header("Textos do Modal de Fim da Demo")]
        [SerializeField] private string modalTitle = "DEMO CONCLUÍDA";
        [SerializeField, TextArea(2, 4)] private string modalMessage = "Você completou o trajeto do PrototipoMove!\nDeseja encerrar o jogo ou voltar ao menu principal?";
        [SerializeField] private string quitButtonLabel = "ENCERRAR JOGO";
        [SerializeField] private string mainMenuButtonLabel = "MENU PRINCIPAL";
        [SerializeField] private string consoleRestartLabel = "REINICIAR";

        private bool _hasTriggered;
        private bool _isTransitioning;

        private void Awake()
        {
            Collider triggerCollider = GetComponent<Collider>();
            if (triggerCollider != null && !triggerCollider.isTrigger)
            {
                triggerCollider.isTrigger = true;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hasTriggered || !other.CompareTag("Player"))
                return;

            GameCore core = GameCore.Instance;
            if (core != null && core.GameState != null && core.GameState.CurrentState != GameState.Gameplay)
                return;

            _hasTriggered = true;

            if (core != null && core.GameState != null)
            {
                core.GameState.SetState(GameState.Paused);
            }

            if (core != null && core.UI != null)
            {
                if (GameCore.CanQuitApplication)
                {
                    core.UI.ShowConfirmation(
                        modalTitle,
                        modalMessage,
                        quitButtonLabel,
                        mainMenuButtonLabel,
                        onConfirm: HandleQuitSelected,
                        onCancel: HandleMainMenuSelected,
                        focusCancelByDefault: false,
                        closeOnConfirm: false,
                        closeOnCancel: false);
                }
                else
                {
                    core.UI.ShowConfirmation(
                        modalTitle,
                        modalMessage,
                        mainMenuButtonLabel,
                        consoleRestartLabel,
                        onConfirm: HandleMainMenuSelected,
                        onCancel: HandleRestartDemoSelected,
                        focusCancelByDefault: false,
                        closeOnConfirm: false,
                        closeOnCancel: false);
                }

                return;
            }

            Debug.LogWarning("[DemoEndTrigger] UIManager indisponível no _Core. Encerrando aplicação diretamente.");
            GameCore.RequestQuit();
        }

        private void HandleQuitSelected()
        {
            if (_isTransitioning)
                return;

            _isTransitioning = true;
            GameCore.RequestQuit();
        }

        private void HandleMainMenuSelected()
        {
            LoadTargetScene(mainMenuSceneName);
        }

        private void HandleRestartDemoSelected()
        {
            LoadTargetScene(SceneManager.GetActiveScene().name);
        }

        private void LoadTargetScene(string sceneName)
        {
            if (_isTransitioning)
                return;

            if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning($"[DemoEndTrigger] Cena '{sceneName}' não encontrada ou desabilitada nos Build Settings.");
                return;
            }

            _isTransitioning = true;

            if (GameCore.Instance != null && GameCore.Instance.GameState != null)
            {
                GameCore.Instance.GameState.SetState(GameState.Loading);
            }

            StartCoroutine(LoadSceneRoutine(sceneName));
        }

        private IEnumerator LoadSceneRoutine(string sceneName)
        {
            AsyncOperation loadOperation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            if (loadOperation == null)
            {
                Debug.LogError($"[DemoEndTrigger] Falha ao iniciar carregamento da cena '{sceneName}'.");
                _isTransitioning = false;
                yield break;
            }

            while (!loadOperation.isDone)
                yield return null;
        }
    }
}
