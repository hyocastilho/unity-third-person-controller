using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Gerencia a instância da espada (oculta quando embainhada por padrão) e bainha opcional,
    /// alternando entre o socket do quadril e a mão direita em escala 1:1.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerWeaponHandler : MonoBehaviour
    {
        [SerializeField] private PlayerCombatConfig config;

        private GameObject _scabbardInstance;
        private GameObject _weaponInstance;
        private MeleeHitboxSensor _hitboxSensor;
        private Transform _sheathedSocket;
        private Transform _handSocket;
        private Transform _hipSocket;

        public PlayerCombatConfig Config => config;
        public bool IsWeaponDrawn { get; private set; }
        public Transform HipSocket => _hipSocket;
        public Transform HandSocket => _handSocket;
        public GameObject WeaponInstance => _weaponInstance;

        public void SetHitboxActive(bool active)
        {
            if (_weaponInstance == null) return;
            if (_hitboxSensor == null)
                _hitboxSensor = _weaponInstance.GetComponent<MeleeHitboxSensor>();

            if (_hitboxSensor != null)
            {
                if (active) _hitboxSensor.BeginSwing(transform);
                else _hitboxSensor.EndSwing();
            }
        }

        private void Start()
        {
            var ik = GetComponentInChildren<PlayerIKController>(true);
            RefreshBindings(ik, null);
        }

        public void RefreshBindings(PlayerIKController ik, PlayerSkinConfig skin)
        {
            if (ik == null || config == null)
                return;

            _hipSocket = ik.HipLeftScabbardSocket;
            _handSocket = ik.RightHandWeaponSocket;

            if (config.showScabbardOnHip && config.scabbardPrefab != null && _hipSocket != null)
            {
                if (_scabbardInstance == null)
                {
                    _scabbardInstance = Instantiate(config.scabbardPrefab, _hipSocket, false);
                    _scabbardInstance.name = config.scabbardPrefab.name;
                }
                else
                {
                    _scabbardInstance.transform.SetParent(_hipSocket, false);
                }

                _scabbardInstance.transform.localPosition = Vector3.zero;
                _scabbardInstance.transform.localRotation = Quaternion.identity;
                _scabbardInstance.transform.localScale = Vector3.one;
                _sheathedSocket = _scabbardInstance.transform.Find("Socket_Sword_Sheathed") ?? _scabbardInstance.transform;
            }
            else if (_scabbardInstance != null)
            {
                _scabbardInstance.SetActive(false);
                _sheathedSocket = _hipSocket;
            }
            else
            {
                _sheathedSocket = _hipSocket;
            }

            if (_weaponInstance == null && config.weaponPrefab != null)
            {
                Transform initialParent = IsWeaponDrawn ? _handSocket : (_sheathedSocket != null ? _sheathedSocket : _hipSocket);
                if (initialParent != null)
                {
                    _weaponInstance = Instantiate(config.weaponPrefab, initialParent, false);
                    _weaponInstance.name = config.weaponPrefab.name;
                    _weaponInstance.transform.localScale = Vector3.one;
                    _hitboxSensor = _weaponInstance.GetComponent<MeleeHitboxSensor>();
                }
            }

            if (_weaponInstance != null)
            {
                if (IsWeaponDrawn) EquipWeaponToHand();
                else SheatheWeaponToHip();
            }
        }

        public void EquipWeaponToHand()
        {
            IsWeaponDrawn = true;
            if (_weaponInstance == null)
                return;

            if (_handSocket != null)
            {
                _weaponInstance.transform.SetParent(_handSocket, false);
                _weaponInstance.transform.localPosition = Vector3.zero;
                _weaponInstance.transform.localRotation = Quaternion.identity;
                _weaponInstance.transform.localScale = Vector3.one;
            }
            _weaponInstance.SetActive(true);
        }

        public void SheatheWeaponToHip()
        {
            IsWeaponDrawn = false;
            if (_weaponInstance == null)
                return;

            Transform target = _sheathedSocket != null ? _sheathedSocket : _hipSocket;
            if (target != null)
            {
                _weaponInstance.transform.SetParent(target, false);
                _weaponInstance.transform.localPosition = Vector3.zero;
                _weaponInstance.transform.localRotation = Quaternion.identity;
                _weaponInstance.transform.localScale = Vector3.one;
            }

            bool hide = config == null || config.hideWeaponWhenSheathed;
            _weaponInstance.SetActive(!hide);
        }
    }
}
