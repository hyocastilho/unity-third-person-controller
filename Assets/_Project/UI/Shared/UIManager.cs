using System;
using System.Collections.Generic;
using PrototipoMove.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace PrototipoMove.UI
{
    /// <summary>
    /// Gerencia o UIRoot persistente, o EventSystem único, o cache/pool de telas e a pilha LIFO de navegação.
    /// </summary>
    public class UIManager : MonoBehaviour
    {
        [Header("Infraestrutura Persistente")]
        [SerializeField] private EventSystem persistentEventSystem;
        [SerializeField] private Transform screensContainer;
        [SerializeField] private UIScreenRegistry screenRegistry;

        [Header("Camada Fixa de Gameplay (HUD)")]
        [SerializeField] private PlayerHUDController playerHudPrefab;

        private readonly Dictionary<Type, UIScreen> _screenPool = new Dictionary<Type, UIScreen>();
        private readonly Stack<UIScreen> _screenStack = new Stack<UIScreen>();

        private GameStateManager _gameState;
        private InputManager _inputManager;
        private PlayerHUDController _playerHudInstance;
        private int _lastActionFrame = -1;
        private bool _isTransitioningScreen;
        private bool _isInitialized;

        public bool HasActiveScreens => _screenStack.Count > 0;

        public void Initialize(GameStateManager gameState, InputManager inputManager)
        {
            if (_isInitialized)
                return;

            _gameState = gameState;
            _inputManager = inputManager;

            if (screensContainer == null)
                screensContainer = transform;

            if (_inputManager != null)
            {
                _inputManager.OnPausePerformed += HandlePauseInput;
                _inputManager.OnUICancelPerformed += HandleCancelInput;
            }

            if (_gameState != null)
                _gameState.OnStateChanged += HandleGameStateChanged;

            SceneManager.sceneLoaded += HandleSceneLoaded;

            PrewarmScreens();
            InitializePlayerHud();
            EnsureSingleEventSystem();
            _isInitialized = true;
        }

        private void OnDestroy()
        {
            if (_inputManager != null)
            {
                _inputManager.OnPausePerformed -= HandlePauseInput;
                _inputManager.OnUICancelPerformed -= HandleCancelInput;
            }

            if (_gameState != null)
                _gameState.OnStateChanged -= HandleGameStateChanged;

            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _playerHudInstance = null;
            _isInitialized = false;
        }

        public T Push<T>() where T : UIScreen
        {
            if (_isTransitioningScreen)
                return null;

            T screen = GetOrCreateScreen<T>();
            if (screen == null)
                return null;

            if (_screenStack.Contains(screen))
                return screen;

            PushScreenInternal(screen);
            screen.OnPush();
            return screen;
        }

        public void Pop()
        {
            if (_isTransitioningScreen || _screenStack.Count == 0)
                return;

            _isTransitioningScreen = true;
            UIScreen closingScreen = _screenStack.Pop();
            GameObject restoreFocus = closingScreen.PreviousSelectedObject;
            closingScreen.PreviousSelectedObject = null;

            closingScreen.OnPop(() =>
            {
                _isTransitioningScreen = false;

                if (_screenStack.Count > 0)
                {
                    UIScreen underlying = _screenStack.Peek();
                    underlying.OnResume(restoreFocus);
                }
                else if (_gameState != null && _gameState.IsPaused)
                {
                    _gameState.Resume();
                }
            });
        }

        public void PopAllImmediate()
        {
            _isTransitioningScreen = false;
            _screenStack.Clear();

            foreach (UIScreen cachedScreen in _screenPool.Values)
            {
                if (cachedScreen != null)
                {
                    cachedScreen.PreviousSelectedObject = null;
                    cachedScreen.OnPopImmediate();
                }
            }
        }

        public ConfirmationModal ShowConfirmation(
            string title,
            string message,
            string confirmLabel,
            string cancelLabel,
            Action onConfirm,
            Action onCancel = null,
            bool focusCancelByDefault = true,
            bool closeOnConfirm = true,
            bool closeOnCancel = true)
        {
            if (_isTransitioningScreen)
                return null;

            ConfirmationModal modal = GetOrCreateScreen<ConfirmationModal>();
            if (modal == null)
                return null;

            if (_screenStack.Contains(modal) || modal.IsOpen)
                return modal;

            modal.IsManagedByStack = true;
            PushScreenInternal(modal);

            modal.Show(
                title,
                message,
                confirmLabel,
                cancelLabel,
                onConfirm: () =>
                {
                    if (closeOnConfirm)
                        CompletePopFromStack(modal);

                    onConfirm?.Invoke();
                },
                onCancel: () =>
                {
                    if (closeOnCancel)
                        CompletePopFromStack(modal);

                    onCancel?.Invoke();
                },
                focusCancelByDefault: focusCancelByDefault,
                closeOnConfirm: closeOnConfirm,
                closeOnCancel: closeOnCancel);

            return modal;
        }

        private void PushScreenInternal(UIScreen screen)
        {
            if (_screenStack.Count > 0)
            {
                UIScreen top = _screenStack.Peek();
                screen.PreviousSelectedObject = persistentEventSystem != null
                    ? persistentEventSystem.currentSelectedGameObject
                    : (EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null);

                if (screen.PauseUnderlyingScreen)
                    top.OnPause();
            }
            else
            {
                screen.PreviousSelectedObject = null;
            }

            screen.transform.SetAsLastSibling();
            _screenStack.Push(screen);
        }

        private void CompletePopFromStack(UIScreen expectedTop)
        {
            if (_screenStack.Count == 0 || _screenStack.Peek() != expectedTop)
                return;

            _screenStack.Pop();
            GameObject restoreFocus = expectedTop.PreviousSelectedObject;
            expectedTop.PreviousSelectedObject = null;

            if (_screenStack.Count > 0)
            {
                _screenStack.Peek().OnResume(restoreFocus);
            }
            else if (_gameState != null && _gameState.IsPaused)
            {
                _gameState.Resume();
            }
        }

        private void PrewarmScreens()
        {
            if (screenRegistry == null)
                return;

            IReadOnlyList<UIScreenRegistry.ScreenEntry> entries = screenRegistry.Screens;
            for (int i = 0; i < entries.Count; i++)
            {
                UIScreenRegistry.ScreenEntry entry = entries[i];
                if (entry.prefab != null && entry.prewarmOnBoot)
                {
                    CreateAndCacheScreen(entry);
                }
            }
        }

        private void InitializePlayerHud()
        {
            if (playerHudPrefab == null || _playerHudInstance != null)
                return;

            // Instancia sob a raiz do _Core para manter o HUD em um Root Canvas isolado (sortingOrder = 10, sem GraphicRaycaster)
            Transform hudParent = transform.parent != null ? transform.parent : transform;
            _playerHudInstance = Instantiate(playerHudPrefab, hudParent, false);
            _playerHudInstance.name = playerHudPrefab.name;
            _playerHudInstance.Initialize(_gameState);
        }

        private T GetOrCreateScreen<T>() where T : UIScreen
        {
            Type type = typeof(T);
            if (_screenPool.TryGetValue(type, out UIScreen cached) && cached != null)
                return cached as T;

            if (screenRegistry == null || !screenRegistry.TryGetEntry(type, out UIScreenRegistry.ScreenEntry entry))
            {
                Debug.LogError($"[UIManager] Tela '{type.Name}' não registrada no UIScreenRegistry.");
                return null;
            }

            return CreateAndCacheScreen(entry) as T;
        }

        private UIScreen CreateAndCacheScreen(UIScreenRegistry.ScreenEntry entry)
        {
            if (entry.prefab == null)
                return null;

            Type screenType = entry.prefab.GetType();
            if (_screenPool.TryGetValue(screenType, out UIScreen existing) && existing != null)
                return existing;

            UIScreen instance = Instantiate(entry.prefab, screensContainer, false);
            instance.name = entry.prefab.name;

            if (entry.overrideSortingOrder)
            {
                Canvas screenCanvas = instance.GetComponent<Canvas>();
                if (screenCanvas != null)
                {
                    screenCanvas.overrideSorting = true;
                    screenCanvas.sortingOrder = entry.sortingOrder;
                }
            }

            instance.OnScreenInitialized(this);
            instance.OnPopImmediate();

            _screenPool[screenType] = instance;
            return instance;
        }

        private void HandlePauseInput()
        {
            if (_lastActionFrame == Time.frameCount || _isTransitioningScreen)
                return;

            if (_gameState == null || !_gameState.CanPause)
                return;

            _lastActionFrame = Time.frameCount;
            _gameState.Pause();
            Push<PauseMenuController>();
        }

        private void HandleCancelInput()
        {
            if (_lastActionFrame == Time.frameCount || _isTransitioningScreen)
                return;

            if (_screenStack.Count == 0)
                return;

            UIScreen top = _screenStack.Peek();
            if (top != null && top.CanCloseOnCancel)
            {
                _lastActionFrame = Time.frameCount;
                top.OnCancelRequested();
            }
        }

        private void HandleGameStateChanged(GameState previous, GameState current)
        {
            if (current != GameState.Paused && _screenStack.Count > 0)
                PopAllImmediate();
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureSingleEventSystem();
        }

        private void EnsureSingleEventSystem()
        {
            if (persistentEventSystem == null)
                return;

            EventSystem[] eventSystems = FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < eventSystems.Length; i++)
            {
                EventSystem found = eventSystems[i];
                if (found != null && found != persistentEventSystem)
                {
                    Debug.LogWarning($"[UIManager] EventSystem duplicado '{found.name}' detectado e removido para manter instância única no _Core.", found);
                    Destroy(found.gameObject);
                }
            }
        }
    }
}
