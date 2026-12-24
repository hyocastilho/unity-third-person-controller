using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Estado de ataque modular:
    /// - QuickDrawAttack contextual (quando Desarmado e próximo de inimigo com visão): saca já golpeando e encadeia para o combo.
    /// - Combo escalável orientado a dados (PlayerCombatConfig.comboSteps): cada clique avança continuamente
    ///   para o próximo golpe, suportando múltiplos estágios no mesmo clipe ou múltiplos clipes distintos no futuro.
    /// </summary>
    public sealed class PlayerAttackState : PlayerBaseState
    {
        private const float AttackMoveSpeedMultiplier = 0.0f;
        private const float RotationCommitWindow = 0.16f;
        private const float ForwardStepDuration = 0.16f;
        private const float TargetSnapTurnSpeed = 14f;
        private const float MaxRootMotionSpeed = 10f;

        private static readonly ComboStepConfig[] FallbackComboSteps =
        {
            new ComboStepConfig
            {
                stateName = "ComboAttack",
                duration = 1.05f,
                normalizedStart = 0f,
                continueSameStateContinuously = false,
                hitWindowStartRatio = 0.22f,
                hitWindowEndRatio = 0.62f,
                comboBufferStartRatio = 0.35f,
                forwardStepSpeed = 1.35f,
                fadeDuration = 0.06f
            },
            new ComboStepConfig
            {
                stateName = "ComboAttack",
                duration = 1.10f,
                normalizedStart = 0.32f,
                continueSameStateContinuously = true,
                hitWindowStartRatio = 0.22f,
                hitWindowEndRatio = 0.68f,
                comboBufferStartRatio = 0.35f,
                forwardStepSpeed = 1.45f,
                fadeDuration = 0.06f
            },
            new ComboStepConfig
            {
                stateName = "ComboAttack",
                duration = 1.30f,
                normalizedStart = 0.65f,
                continueSameStateContinuously = true,
                hitWindowStartRatio = 0.25f,
                hitWindowEndRatio = 0.72f,
                comboBufferStartRatio = 0.50f,
                forwardStepSpeed = 1.60f,
                fadeDuration = 0.06f
            }
        };

        private float _elapsed;
        private float _duration;
        private float _hitStart;
        private float _hitEnd;
        private float _comboBufferStart;
        private float _forwardStepSpeed;
        private float _equipDelay;
        private bool _isQuickDraw;
        private bool _weaponEquippedThisSwing;
        private bool _hitWindowActive;
        private bool _hitWindowOpened;
        private bool _hitWindowClosed;
        private int _comboIndex;
        private string _activeStateName;
        private bool _queuedNextCombo;

        public PlayerAttackState(PlayerStateContext context) : base(context) { }

        public override void Enter()
        {
            _activeStateName = null;
            _queuedNextCombo = false;
            Ctx.ClearRootMotionDelta();
            Ctx.Animator.SetApplyRootMotion(true);

            if (Ctx.PendingQuickDrawAttack)
            {
                Ctx.PendingQuickDrawAttack = false;
                StartQuickDrawSlash();
            }
            else
            {
                StartComboStep(0);
            }
        }

        public override void Tick(float deltaTime)
        {
            if (CheckDeathTransition())
                return;

            _elapsed += deltaTime;

            if (_isQuickDraw && !_weaponEquippedThisSwing && _elapsed >= _equipDelay)
            {
                EquipForQuickDraw();
            }

            bool hasNextStep = HasNextComboStep();
            if (hasNextStep && _elapsed >= _comboBufferStart && Ctx.ConsumeAttackRequest())
            {
                _queuedNextCombo = true;
            }
            else
            {
                Ctx.ClearActionRequests();
            }

            bool allowRotation = _elapsed <= RotationCommitWindow;
            if (allowRotation && Ctx.CombatSensor != null && Ctx.CombatSensor.NearestEnemy != null)
            {
                RotateTowardsTarget(Ctx.CombatSensor.NearestEnemy.position, deltaTime);
            }

            Vector3 rootDelta = Ctx.ConsumeRootMotionDelta();
            rootDelta.y = 0f;

            Vector3 attackHorizontalVelocity;
            if (rootDelta.sqrMagnitude > 0.000001f && deltaTime > 0.0001f)
            {
                attackHorizontalVelocity = Vector3.ClampMagnitude(rootDelta / deltaTime, MaxRootMotionSpeed);
            }
            else if (_elapsed <= ForwardStepDuration && Ctx.Movement.IsGroundedStable)
            {
                float stepFade = 1f - (_elapsed / ForwardStepDuration);
                attackHorizontalVelocity = Ctx.Movement.transform.forward * (_forwardStepSpeed * stepFade);
            }
            else
            {
                attackHorizontalVelocity = Vector3.zero;
            }

            Ctx.Movement.TickMovement(
                deltaTime,
                speedMultiplier: AttackMoveSpeedMultiplier,
                allowRotation: allowRotation,
                allowSprint: false,
                externalHorizontalVelocity: attackHorizontalVelocity);

            Ctx.Animator.UpdateLocomotionParams(
                Ctx.Movement.NormalizedSpeed,
                isArmed: Ctx.Stance == WeaponStance.Armed,
                isGrounded: Ctx.Movement.IsGroundedStable,
                isDead: false);

            if (!_hitWindowOpened && _elapsed >= _hitStart && _elapsed < _hitEnd)
            {
                OpenHitWindowInternal();
            }
            else if (_hitWindowActive && !_hitWindowClosed && _elapsed >= _hitEnd)
            {
                CloseHitWindowInternal();
            }

            if (_elapsed >= _duration)
            {
                if (_isQuickDraw && !_weaponEquippedThisSwing)
                    EquipForQuickDraw();

                if (_queuedNextCombo && hasNextStep)
                {
                    int nextIndex = _isQuickDraw ? 0 : _comboIndex + 1;
                    StartComboStep(nextIndex);
                    return;
                }

                Ctx.Machine.ChangeState(Ctx.Movement.IsGroundedStable ? (IState)Ctx.GroundedState : Ctx.FallState);
            }
        }

        public override void Exit()
        {
            CloseHitWindowInternal();
            if (_isQuickDraw && !_weaponEquippedThisSwing)
                EquipForQuickDraw();

            Ctx.Animator.SetApplyRootMotion(false);
            Ctx.ClearRootMotionDelta();
            _activeStateName = null;
            Ctx.Animator.ClearActionLayer();
        }

        public override bool CanTransitionTo(IState nextState)
        {
            if (nextState == Ctx.DeadState) return true;
            return _elapsed >= _duration && !_queuedNextCombo && (nextState == Ctx.GroundedState || nextState == Ctx.FallState);
        }

        public void OpenHitWindow()
        {
            // Animation Events só adiantam a abertura dentro da janela válida; nunca reabrem após o fim do golpe
            if (!_hitWindowActive && !_hitWindowClosed && _elapsed < _hitEnd)
                OpenHitWindowInternal();
        }

        public void CloseHitWindow()
        {
            // Ignora eventos legados do FBX que tentem encerrar o hitbox prematuramente antes de _hitEnd no combo
            if (_isQuickDraw && _elapsed >= _hitStart)
                CloseHitWindowInternal();
        }

        private void OpenHitWindowInternal()
        {
            if (_hitWindowActive || _hitWindowClosed) return;
            _hitWindowActive = true;
            _hitWindowOpened = true;
            Ctx.WeaponHandler.SetHitboxActive(true);
        }

        private void CloseHitWindowInternal()
        {
            if (!_hitWindowActive) return;
            _hitWindowActive = false;
            _hitWindowClosed = true;
            Ctx.WeaponHandler.SetHitboxActive(false);
        }

        private void StartQuickDrawSlash()
        {
            CloseHitWindowInternal();
            _isQuickDraw = true;
            _comboIndex = -1;
            _weaponEquippedThisSwing = Ctx.Stance == WeaponStance.Armed;
            _hitWindowOpened = false;
            _hitWindowClosed = false;
            _queuedNextCombo = false;
            _elapsed = 0f;

            float baseDur = Ctx.CombatConfig != null ? Ctx.CombatConfig.quickDrawAttackCooldown : 0.90f;
            _duration = Mathf.Max(baseDur, 0.90f);
            _hitStart = _duration * 0.30f;
            _hitEnd = _duration * 0.56f;
            _comboBufferStart = _duration * 0.45f;
            _forwardStepSpeed = 1.45f;
            _equipDelay = Ctx.CombatConfig != null ? Ctx.CombatConfig.quickAttackEquipFallbackDelay : 0.10f;

            Ctx.ClearActionRequests();
            Ctx.RigController?.SetLookAimActive(false);
            Ctx.RigController?.SetDrawHandWeight(0f);

            _activeStateName = "QuickDrawAttack";
            Ctx.Animator.PlayActionState(PlayerAnimator.QuickAttackStateHash, 0.06f);
        }

        private void StartComboStep(int index)
        {
            ComboStepConfig[] steps = GetComboSteps();
            if (steps == null || steps.Length == 0 || index < 0 || index >= steps.Length)
            {
                Ctx.Machine.ChangeState(Ctx.Movement.IsGroundedStable ? (IState)Ctx.GroundedState : Ctx.FallState);
                return;
            }

            CloseHitWindowInternal();
            _isQuickDraw = false;
            _weaponEquippedThisSwing = true;
            _comboIndex = index;
            _hitWindowOpened = false;
            _hitWindowClosed = false;
            _queuedNextCombo = false;
            _elapsed = 0f;

            ComboStepConfig step = steps[index];
            string targetState = string.IsNullOrEmpty(step.stateName) ? "ComboAttack" : step.stateName;
            _duration = Mathf.Max(step.duration, 0.25f);
            _hitStart = _duration * Mathf.Clamp01(step.hitWindowStartRatio);
            _hitEnd = _duration * Mathf.Clamp(step.hitWindowEndRatio, step.hitWindowStartRatio + 0.05f, 1f);
            _comboBufferStart = _duration * Mathf.Clamp01(step.comboBufferStartRatio);
            _forwardStepSpeed = step.forwardStepSpeed;

            Ctx.ClearActionRequests();
            Ctx.RigController?.SetLookAimActive(false);
            Ctx.RigController?.SetDrawHandWeight(0f);

            bool keepPlayingSameClip = step.continueSameStateContinuously
                                       && string.Equals(_activeStateName, targetState, System.StringComparison.Ordinal);

            if (!keepPlayingSameClip)
            {
                int stateHash = Animator.StringToHash(targetState);
                float fade = Mathf.Max(step.fadeDuration, 0.02f);
                Ctx.Animator.PlayActionState(stateHash, fade, step.normalizedStart);
            }

            _activeStateName = targetState;
        }

        private void EquipForQuickDraw()
        {
            _weaponEquippedThisSwing = true;
            Ctx.Stance = WeaponStance.Armed;
            Ctx.WeaponHandler.EquipWeaponToHand();
        }

        private bool HasNextComboStep()
        {
            ComboStepConfig[] steps = GetComboSteps();
            if (steps == null || steps.Length == 0)
                return false;

            if (_isQuickDraw)
                return true;

            return _comboIndex + 1 < steps.Length;
        }

        private ComboStepConfig[] GetComboSteps()
        {
            if (Ctx.CombatConfig != null && Ctx.CombatConfig.comboSteps != null && Ctx.CombatConfig.comboSteps.Length > 0)
                return Ctx.CombatConfig.comboSteps;

            return FallbackComboSteps;
        }

        private void RotateTowardsTarget(Vector3 targetPos, float deltaTime)
        {
            Vector3 toTarget = targetPos - Ctx.Movement.transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude <= 0.001f)
                return;

            Quaternion targetRot = Quaternion.LookRotation(toTarget.normalized);
            float t = 1f - Mathf.Exp(-TargetSnapTurnSpeed * deltaTime);
            Ctx.Movement.transform.rotation = Quaternion.Slerp(Ctx.Movement.transform.rotation, targetRot, t);
        }
    }
}
