using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Estado de interação fragmentado com objetos baixos (ex: Baú Medieval):
    /// 1) Approaching: leva o personagem andando até a frente exata do baú (respeitando colisão).
    /// 2) SearchingLoop (1º E): abre a tampa em 45°, agacha (0.00 -> 0.30) e vasculha continuamente em loop suave
    ///    alternando Collect_Object <-> Collect_Object_Loop entre 0.30 e 0.68 sem nunca levantar sozinho.
    /// 3) StandingUp (2º E): faz crossfade suave para Collect_Object_Exit (0.72 -> 0.97), parando de vasculhar
    ///    e levantando suavemente até ficar em pé antes de retornar ao Locomotion.
    /// </summary>
    public sealed class PlayerInteractState : PlayerBaseState
    {
        private const float ApproachWalkSpeed = 2.35f;
        private const float ApproachNormalizedAnimSpeed = 0.36f;
        private const float ApproachStopDistance = 0.14f;
        private const float ApproachTimeout = 1.8f;
        private const float FaceTargetSpeed = 12f;
        private const float MinHoldBeforeExit = 0.50f;

        // Segmentação do clipe Collect_Object (360 frames):
        // [0.00 .. 0.30] Agachar | [0.30 .. 0.68] Vasculhar (loop) | [0.72 .. 0.97] Parar e levantar
        private const float SearchLoopStartNormalized = 0.30f;
        private const float SearchLoopEndNormalized = 0.68f;
        private const float StandUpStartNormalized = 0.72f;
        private const float StandUpEndNormalized = 0.96f;
        private const float StandUpMaxFallbackDuration = 2.4f;

        private enum InteractPhase
        {
            Approaching,
            SearchingLoop,
            StandingUp
        }

        private IInteractable _target;
        private InteractPhase _phase;
        private Vector3 _standPosition;
        private float _phaseElapsed;
        private float _standUpMaxDuration;
        private int _activeSearchStateHash;
        private bool _hasEnteredExitState;

        public PlayerInteractState(PlayerStateContext context) : base(context) { }

        public override void Enter()
        {
            _target = Ctx.ActiveInteractable;
            _phaseElapsed = 0f;
            _standUpMaxDuration = StandUpMaxFallbackDuration;
            _activeSearchStateHash = PlayerAnimator.CollectObjectStateHash;
            _hasEnteredExitState = false;

            Ctx.ClearActionRequests();
            Ctx.Animator.ForceClearOverlayLayers();
            Ctx.RigController?.SetLookAimActive(false);
            Ctx.RigController?.SetDrawHandWeight(0f);

            if (_target == null || _target.InteractionTransform == null)
            {
                Ctx.Machine.ChangeState(Ctx.GroundedState, force: true);
                return;
            }

            _standPosition = _target.GetInteractionStandPosition();

            Vector3 toStand = _standPosition - Ctx.Movement.transform.position;
            toStand.y = 0f;

            if (toStand.magnitude > ApproachStopDistance)
            {
                _phase = InteractPhase.Approaching;
                InteractionPromptRegistry.Clear();
                Ctx.Animator.PlayLocomotion(Ctx.Stance == WeaponStance.Armed);
            }
            else
            {
                BeginCrouchAndSearch();
            }
        }

        public override void Tick(float deltaTime)
        {
            if (CheckDeathTransition())
                return;

            _phaseElapsed += deltaTime;

            if (_phase == InteractPhase.Approaching)
            {
                TickApproaching(deltaTime);
                return;
            }

            // Mantém gravidade sem deslocamento horizontal enquanto agachado / levantando
            Ctx.Movement.TickMovement(deltaTime, speedMultiplier: 0f, allowRotation: false, allowSprint: false);
            Ctx.Animator.UpdateLocomotionParams(0f, Ctx.Stance == WeaponStance.Armed, Ctx.Movement.IsGroundedStable, isDead: false);

            if (_target != null && _target.InteractionTransform != null && _phase == InteractPhase.SearchingLoop)
            {
                RotateTowards(_target.InteractionTransform.position, deltaTime);
            }

            if (_phase == InteractPhase.SearchingLoop)
            {
                TickSearchingLoop();
                return;
            }

            TickStandingUp();
        }

        public override void Exit()
        {
            if (_target != null)
            {
                _target.EndInteraction(Ctx.Movement.transform);
                _target = null;
            }

            Ctx.ActiveInteractable = null;
            InteractionPromptRegistry.Clear();
        }

        public override bool CanTransitionTo(IState nextState)
        {
            if (nextState == Ctx.DeadState) return true;
            return _phase == InteractPhase.StandingUp
                   && (nextState == Ctx.GroundedState || nextState == Ctx.FallState);
        }

        private void TickApproaching(float deltaTime)
        {
            Ctx.ClearActionRequests();

            Vector3 toStand = _standPosition - Ctx.Movement.transform.position;
            toStand.y = 0f;
            float dist = toStand.magnitude;

            if (dist <= ApproachStopDistance || _phaseElapsed >= ApproachTimeout)
            {
                BeginCrouchAndSearch();
                return;
            }

            Vector3 dir = toStand / dist;
            float stepSpeed = Mathf.Min(ApproachWalkSpeed, dist / Mathf.Max(deltaTime, 0.01f));
            RotateTowardsDirection(dir, deltaTime);

            Ctx.Movement.TickMovement(
                deltaTime,
                speedMultiplier: 0f,
                allowRotation: false,
                allowSprint: false,
                externalHorizontalVelocity: dir * stepSpeed);

            Ctx.Animator.UpdateLocomotionParams(
                ApproachNormalizedAnimSpeed,
                Ctx.Stance == WeaponStance.Armed,
                Ctx.Movement.IsGroundedStable,
                isDead: false);
        }

        private void BeginCrouchAndSearch()
        {
            _phase = InteractPhase.SearchingLoop;
            _phaseElapsed = 0f;
            _activeSearchStateHash = PlayerAnimator.CollectObjectStateHash;
            Ctx.ClearActionRequests();

            _target.BeginInteraction(Ctx.Movement.transform);
            Ctx.Animator.PlayBaseState(_activeSearchStateHash, fadeDuration: 0.16f);
            InteractionPromptRegistry.Show(_target.InteractionKeyLabel, "Levantar");
        }

        private void TickSearchingLoop()
        {
            if (_phaseElapsed >= MinHoldBeforeExit && Ctx.ConsumeInteractRequest())
            {
                BeginStandUp();
                return;
            }

            Ctx.ClearActionRequests();

            // Ao atingir o fim da janela de vasculhar (0.68), faz crossfade suave de volta para 0.30
            // alternando Collect_Object <-> Collect_Object_Loop para nunca levantar antes do 2º clique em [E].
            if (Ctx.Animator.TryGetBaseStateNormalizedTime(_activeSearchStateHash, out float normTime)
                && normTime >= SearchLoopEndNormalized)
            {
                _activeSearchStateHash = _activeSearchStateHash == PlayerAnimator.CollectObjectStateHash
                    ? PlayerAnimator.CollectObjectLoopStateHash
                    : PlayerAnimator.CollectObjectStateHash;

                Ctx.Animator.PlayBaseState(
                    _activeSearchStateHash,
                    fadeDuration: 0.25f,
                    normalizedTimeOffset: SearchLoopStartNormalized);
            }
        }

        private void BeginStandUp()
        {
            _phase = InteractPhase.StandingUp;
            _phaseElapsed = 0f;
            _hasEnteredExitState = false;
            InteractionPromptRegistry.Clear();

            float clipLength = Ctx.Animator.GetBaseClipLength(PlayerAnimator.CollectObjectExitStateHash);
            _standUpMaxDuration = clipLength > 0.1f
                ? Mathf.Clamp(clipLength * (1f - StandUpStartNormalized) + 0.35f, 1.0f, 3.5f)
                : StandUpMaxFallbackDuration;

            Ctx.Animator.PlayBaseState(
                PlayerAnimator.CollectObjectExitStateHash,
                fadeDuration: 0.22f,
                normalizedTimeOffset: StandUpStartNormalized);
        }

        private void TickStandingUp()
        {
            Ctx.ClearActionRequests();

            if (Ctx.Animator.TryGetBaseStateNormalizedTime(PlayerAnimator.CollectObjectExitStateHash, out float normTime))
            {
                _hasEnteredExitState = true;
                if (normTime >= StandUpEndNormalized)
                {
                    Ctx.Machine.ChangeState(Ctx.Movement.IsGroundedStable ? (IState)Ctx.GroundedState : Ctx.FallState);
                    return;
                }
            }

            if (_phaseElapsed >= _standUpMaxDuration || (_hasEnteredExitState && _phaseElapsed >= _standUpMaxDuration * 0.9f))
            {
                Ctx.Machine.ChangeState(Ctx.Movement.IsGroundedStable ? (IState)Ctx.GroundedState : Ctx.FallState);
            }
        }

        private void RotateTowards(Vector3 targetPos, float deltaTime)
        {
            Vector3 toTarget = targetPos - Ctx.Movement.transform.position;
            toTarget.y = 0f;
            RotateTowardsDirection(toTarget, deltaTime);
        }

        private void RotateTowardsDirection(Vector3 direction, float deltaTime)
        {
            if (direction.sqrMagnitude <= 0.001f)
                return;

            Quaternion targetRot = Quaternion.LookRotation(direction.normalized);
            float t = 1f - Mathf.Exp(-FaceTargetSpeed * deltaTime);
            Ctx.Movement.transform.rotation = Quaternion.Slerp(Ctx.Movement.transform.rotation, targetRot, t);
        }
    }
}
