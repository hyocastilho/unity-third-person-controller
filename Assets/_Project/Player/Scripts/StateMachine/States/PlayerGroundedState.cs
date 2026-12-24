namespace PrototipoMove.Player
{
    public sealed class PlayerGroundedState : PlayerBaseState
    {
        private float _inactivityTimer;
        private float _lookAroundTimer;
        private bool _isPlayingLookAround;

        public PlayerGroundedState(PlayerStateContext context) : base(context) { }

        public override void Enter()
        {
            _inactivityTimer = 0f;
            _lookAroundTimer = 0f;
            _isPlayingLookAround = false;

            Ctx.Animator.PlayLocomotion(Ctx.Stance == WeaponStance.Armed);
            Ctx.RigController?.SetLookAimActive(true);
            Ctx.RigController?.SetDrawHandWeight(0f);
        }

        public override void Tick(float deltaTime)
        {
            if (CheckDeathTransition())
                return;

            Ctx.Movement.TickMovement(deltaTime, speedMultiplier: 1f, allowRotation: true, allowSprint: true);
            float normSpeed = Ctx.Movement.NormalizedSpeed;
            Ctx.Animator.UpdateLocomotionParams(normSpeed, Ctx.Stance == WeaponStance.Armed, isGrounded: true, isDead: false);

            UpdateIdleInactivityTransition(deltaTime, normSpeed);

            if (!Ctx.Movement.IsGroundedStable)
            {
                Ctx.Machine.ChangeState(Ctx.FallState);
                return;
            }

            if (Ctx.ConsumeJumpRequest() && Ctx.Movement.CanJump)
            {
                Ctx.Machine.ChangeState(Ctx.JumpState);
                return;
            }

            if (Ctx.ConsumeInteractRequest())
            {
                Ctx.InteractionSensor?.RefreshNow();
                if (Ctx.InteractionSensor != null && Ctx.InteractionSensor.CurrentTarget != null && Ctx.InteractionSensor.CurrentTarget.CanInteract)
                {
                    Ctx.ActiveInteractable = Ctx.InteractionSensor.CurrentTarget;
                    Ctx.Machine.ChangeState(Ctx.InteractState);
                    return;
                }
            }

            if (Ctx.ConsumeDrawRequest())
            {
                Ctx.Machine.ChangeState(Ctx.DrawSheatheState);
                return;
            }

            // Regras de ataque contextual:
            // - Armado: entra direto no Combo escalável.
            // - Desarmado: QuickDrawAttack só dispara se houver inimigo vivo próximo com linha de visão.
            if (Ctx.ConsumeAttackRequest())
            {
                if (Ctx.Stance == WeaponStance.Armed)
                {
                    Ctx.PendingQuickDrawAttack = false;
                    Ctx.Machine.ChangeState(Ctx.AttackState);
                }
                else
                {
                    Ctx.CombatSensor?.RefreshNow();
                    if (Ctx.CombatSensor != null && Ctx.CombatSensor.HasEnemyInQuickDrawRange)
                    {
                        Ctx.PendingQuickDrawAttack = true;
                        Ctx.Machine.ChangeState(Ctx.AttackState);
                    }
                }
            }
        }

        private void UpdateIdleInactivityTransition(float deltaTime, float normalizedSpeed)
        {
            bool isStandingStill = normalizedSpeed <= 0.03f;

            if (!isStandingStill)
            {
                _inactivityTimer = 0f;
                if (_isPlayingLookAround)
                {
                    _isPlayingLookAround = false;
                    Ctx.Animator.PlayLocomotion(Ctx.Stance == WeaponStance.Armed);
                }
                return;
            }

            if (_isPlayingLookAround)
            {
                _lookAroundTimer += deltaTime;
                if (_lookAroundTimer >= Ctx.Animator.LookAroundClipDuration)
                {
                    _isPlayingLookAround = false;
                    _inactivityTimer = 0f;
                }
                return;
            }

            _inactivityTimer += deltaTime;
            if (_inactivityTimer >= Ctx.Animator.InactivityLookAroundDelay)
            {
                _isPlayingLookAround = true;
                _lookAroundTimer = 0f;
                Ctx.Animator.PlayBaseState(PlayerAnimator.IdleLookAroundStateHash, 0.35f);
            }
        }
    }
}
