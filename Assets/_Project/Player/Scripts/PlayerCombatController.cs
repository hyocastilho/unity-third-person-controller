using System.Collections;
using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Controla as ações de sacar/embainhar espada (R) e ataque rápido com saque (Botão Esquerdo / Attack).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerAnimator))]
    [RequireComponent(typeof(PlayerWeaponHandler))]
    public class PlayerCombatController : MonoBehaviour
    {
        [SerializeField] private PlayerCombatConfig config;

        private PlayerAnimator _playerAnimator;
        private PlayerWeaponHandler _weaponHandler;
        private PlayerVitals _vitals;
        private InputManager _inputManager;
        private GameStateManager _gameStateManager;
        private bool _isInputSubscribed;
        private float _actionLockUntil;
        private Coroutine _socketRoutine;

        private void Awake()
        {
            _playerAnimator = GetComponent<PlayerAnimator>();
            _weaponHandler = GetComponent<PlayerWeaponHandler>();
            _vitals = GetComponent<PlayerVitals>();
        }

        private void OnEnable()
        {
            TrySubscribeInput();
        }

        private void Start()
        {
            TrySubscribeInput();
        }

        private void OnDisable()
        {
            UnsubscribeInput();
            if (_socketRoutine != null)
            {
                StopCoroutine(_socketRoutine);
                _socketRoutine = null;
            }
        }

        private void TrySubscribeInput()
        {
            if (_isInputSubscribed || GameCore.Instance == null)
                return;

            _inputManager = GameCore.Instance.Input;
            _gameStateManager = GameCore.Instance.GameState;
            if (_inputManager == null)
                return;

            _inputManager.OnDrawWeaponPerformed += HandleDrawWeaponInput;
            _inputManager.OnAttackPerformed += HandleAttackInput;
            _isInputSubscribed = true;
        }

        private void UnsubscribeInput()
        {
            if (!_isInputSubscribed)
                return;

            if (_inputManager != null)
            {
                _inputManager.OnDrawWeaponPerformed -= HandleDrawWeaponInput;
                _inputManager.OnAttackPerformed -= HandleAttackInput;
            }
            _isInputSubscribed = false;
        }

        private bool CanPerformCombatAction()
        {
            if (Time.time < _actionLockUntil)
                return false;
            if (_vitals != null && _vitals.IsDead)
                return false;
            if (_gameStateManager != null && _gameStateManager.CurrentState != GameState.Gameplay)
                return false;
            return true;
        }

        private void HandleDrawWeaponInput()
        {
            if (!CanPerformCombatAction())
                return;

            bool willDraw = !_weaponHandler.IsWeaponDrawn;
            float cooldown = config != null ? config.drawSwordCooldown : 0.75f;
            float delay = config != null
                ? (willDraw ? config.drawEquipFallbackDelay : config.sheatheFallbackDelay)
                : 0.22f;

            _actionLockUntil = Time.time + cooldown;
            _playerAnimator.SetWeaponDrawn(willDraw);
            _playerAnimator.TriggerDrawSword();

            RestartSocketRoutine(willDraw, delay);
        }

        private void HandleAttackInput()
        {
            if (!CanPerformCombatAction())
                return;

            float cooldown = config != null ? config.quickDrawAttackCooldown : 0.85f;
            float delay = config != null ? config.quickAttackEquipFallbackDelay : 0.10f;

            _actionLockUntil = Time.time + cooldown;
            _playerAnimator.SetWeaponDrawn(true);
            _playerAnimator.TriggerQuickDrawAttack();

            if (!_weaponHandler.IsWeaponDrawn)
                RestartSocketRoutine(true, delay);
        }

        private void RestartSocketRoutine(bool equipToHand, float delay)
        {
            if (_socketRoutine != null)
                StopCoroutine(_socketRoutine);
            _socketRoutine = StartCoroutine(SwitchWeaponSocketAfterDelay(equipToHand, delay));
        }

        private IEnumerator SwitchWeaponSocketAfterDelay(bool equipToHand, float delay)
        {
            var ik = GetComponentInChildren<PlayerIKController>(true);
            if (ik != null && _weaponHandler.HipSocket != null)
            {
                ik.SetRightHandIK(_weaponHandler.HipSocket, 0.85f);
            }

            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            if (equipToHand)
                _weaponHandler.EquipWeaponToHand();
            else
                _weaponHandler.SheatheWeaponToHip();

            if (ik != null)
            {
                yield return new WaitForSeconds(0.08f);
                ik.ClearHandIK(clearRight: true, clearLeft: false);
            }

            _socketRoutine = null;
        }
    }
}
