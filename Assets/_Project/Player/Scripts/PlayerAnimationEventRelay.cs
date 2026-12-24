using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Encaminha Animation Events do Animator filho para o PlayerWeaponHandler no root.
    /// Deve permanecer em arquivo próprio para serialização correta pela Unity.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerAnimationEventRelay : MonoBehaviour
    {
        private PlayerWeaponHandler _weaponHandler;

        private void Awake()
        {
            _weaponHandler = GetComponentInParent<PlayerWeaponHandler>();
        }

        public void AnimEvent_EquipWeapon()
        {
            if (_weaponHandler == null)
                _weaponHandler = GetComponentInParent<PlayerWeaponHandler>();
            _weaponHandler?.EquipWeaponToHand();
        }

        public void AnimEvent_SheatheWeapon()
        {
            if (_weaponHandler == null)
                _weaponHandler = GetComponentInParent<PlayerWeaponHandler>();
            _weaponHandler?.SheatheWeaponToHip();
        }
    }
}
