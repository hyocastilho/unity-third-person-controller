using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Encaminha Animation Events e Root Motion (OnAnimatorMove) do Animator filho para a PlayerStateMachine no root.
    /// Deve permanecer em arquivo próprio para serialização correta pela Unity.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAnimationEventRelay : MonoBehaviour
    {
        private PlayerStateMachine _fsm;
        private Animator _animator;

        private void Awake()
        {
            _fsm = GetComponentInParent<PlayerStateMachine>();
            _animator = GetComponent<Animator>();
        }

        private void OnAnimatorMove()
        {
            if (_animator == null)
                _animator = GetComponent<Animator>();

            if (_animator == null || !_animator.applyRootMotion)
                return;

            Vector3 delta = _animator.deltaPosition;
            delta.y = 0f;
            ResolveFsm()?.AccumulateRootMotion(delta);

            // Mantém a malha visual travada no root XZ para evitar atravessamento e snap-back
            Vector3 localPos = transform.localPosition;
            if (localPos.x != 0f || localPos.z != 0f)
                transform.localPosition = new Vector3(0f, localPos.y, 0f);
        }

        public void AnimEvent_EquipWeapon()
        {
            ResolveFsm()?.NotifyAnimEventWeaponSwitch();
        }

        public void AnimEvent_SheatheWeapon()
        {
            ResolveFsm()?.NotifyAnimEventWeaponSwitch();
        }

        public void AnimEvent_HitWindowOpen()
        {
            ResolveFsm()?.NotifyAnimEventHitWindow(true);
        }

        public void AnimEvent_HitWindowClose()
        {
            ResolveFsm()?.NotifyAnimEventHitWindow(false);
        }

        private PlayerStateMachine ResolveFsm()
        {
            if (_fsm == null)
                _fsm = GetComponentInParent<PlayerStateMachine>();
            return _fsm;
        }
    }
}
