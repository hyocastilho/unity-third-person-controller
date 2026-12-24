using UnityEngine;

namespace PrototipoMove.Player
{
    public enum PlayerSocketType
    {
        RightHandWeapon,
        LeftHandOffhand,
        HipLeftScabbard,
        BackWeapon,
        HeadEyeLine,
        ChestInteract
    }

    /// <summary>
    /// Controlador modular de IK Humanoid (pés em terreno/escadas, LookAt de cabeça/tronco e mãos para interação/combate)
    /// e registro centralizado dos Sockets de equipamento do personagem principal.
    /// Requer Animator Humanoid no mesmo GameObject e IK Pass habilitado na camada base do AnimatorController.
    /// Zero alocações de GC em runtime.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public class PlayerIKController : MonoBehaviour
    {
        [Header("Sockets Padronizados (Equipamento e Interação)")]
        [SerializeField] private Transform socketRightHandWeapon;
        [SerializeField] private Transform socketLeftHandOffhand;
        [SerializeField] private Transform socketHipLeftScabbard;
        [SerializeField] private Transform socketBackWeapon;
        [SerializeField] private Transform socketHeadEyeLine;
        [SerializeField] private Transform socketChestInteract;

        [Header("Foot IK (Adaptação ao Terreno / Escadas)")]
        [SerializeField] private bool enableFootIK = true;
        [SerializeField] private LayerMask groundLayers = 1 << 6; // Layer 6: Environment
        [SerializeField, Range(0f, 1f)] private float footIKWeight = 0.85f;
        [SerializeField, Min(0.1f)] private float raycastStartOffset = 0.45f;
        [SerializeField, Min(0.1f)] private float raycastDistance = 0.90f;
        [SerializeField] private float footGroundOffset = 0.085f;
        [SerializeField, Range(0f, 0.45f)] private float maxPelvisDrop = 0.25f;
        [SerializeField, Min(1f)] private float pelvisSmoothSpeed = 12f;
        [SerializeField, Min(1f)] private float footWeightSmoothSpeed = 14f;

        [Header("LookAt IK (Cabeça / Tronco)")]
        [SerializeField] private bool enableLookAtIK = true;
        [SerializeField] private Transform defaultLookTarget;
        [SerializeField, Range(0f, 1f)] private float lookWeight = 0.70f;
        [SerializeField, Range(0f, 1f)] private float lookBodyWeight = 0.15f;
        [SerializeField, Range(0f, 1f)] private float lookHeadWeight = 0.85f;
        [SerializeField, Range(0f, 1f)] private float lookClampWeight = 0.55f;
        [SerializeField, Min(1f)] private float lookSmoothSpeed = 8f;

        [Header("Hand IK (Interação / Itens)")]
        [SerializeField, Min(1f)] private float handWeightSmoothSpeed = 12f;

        private Animator _animator;
        private CharacterController _characterController;
        private PlayerVitals _vitals;

        private float _currentPelvisOffset;
        private float _currentFootWeight;
        private float _currentLookWeight;
        private Vector3 _smoothedLookPosition;
        private bool _hasLookPosition;

        private Transform _lookTargetOverride;
        private float _lookWeightOverride = -1f;

        private Transform _rightHandTarget;
        private float _rightHandTargetWeight;
        private float _currentRightHandWeight;

        private Transform _leftHandTarget;
        private float _leftHandTargetWeight;
        private float _currentLeftHandWeight;

        public Transform RightHandWeaponSocket => socketRightHandWeapon;
        public Transform LeftHandOffhandSocket => socketLeftHandOffhand;
        public Transform HipLeftScabbardSocket => socketHipLeftScabbard;
        public Transform BackWeaponSocket => socketBackWeapon;
        public Transform HeadEyeLineSocket => socketHeadEyeLine;
        public Transform ChestInteractSocket => socketChestInteract;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _characterController = GetComponentInParent<CharacterController>();
            _vitals = GetComponentInParent<PlayerVitals>();
            AutoBindMissingSockets();
        }

        /// <summary>
        /// Retorna o Transform do socket padronizado para acoplar armas, escudos, tochas ou props.
        /// </summary>
        public Transform GetSocket(PlayerSocketType socketType)
        {
            return socketType switch
            {
                PlayerSocketType.RightHandWeapon => socketRightHandWeapon,
                PlayerSocketType.LeftHandOffhand => socketLeftHandOffhand,
                PlayerSocketType.HipLeftScabbard => socketHipLeftScabbard,
                PlayerSocketType.BackWeapon => socketBackWeapon,
                PlayerSocketType.HeadEyeLine => socketHeadEyeLine,
                PlayerSocketType.ChestInteract => socketChestInteract,
                _ => null
            };
        }

        /// <summary>
        /// Acopla um item diretamente a um socket do personagem zerando posição e rotação locais.
        /// </summary>
        public bool AttachToSocket(Transform item, PlayerSocketType socketType, Vector3 localOffset = default, Vector3 localEulerOffset = default)
        {
            Transform socket = GetSocket(socketType);
            if (item == null || socket == null)
            {
                return false;
            }

            item.SetParent(socket, false);
            item.localPosition = localOffset;
            item.localRotation = Quaternion.Euler(localEulerOffset);
            return true;
        }

        public void SetRightHandIK(Transform target, float weight = 1f)
        {
            _rightHandTarget = target;
            _rightHandTargetWeight = target != null ? Mathf.Clamp01(weight) : 0f;
        }

        public void SetLeftHandIK(Transform target, float weight = 1f)
        {
            _leftHandTarget = target;
            _leftHandTargetWeight = target != null ? Mathf.Clamp01(weight) : 0f;
        }

        public void ClearHandIK(bool clearRight = true, bool clearLeft = true)
        {
            if (clearRight)
            {
                _rightHandTarget = null;
                _rightHandTargetWeight = 0f;
            }

            if (clearLeft)
            {
                _leftHandTarget = null;
                _leftHandTargetWeight = 0f;
            }
        }

        public void SetLookTarget(Transform target, float weight = -1f)
        {
            _lookTargetOverride = target;
            _lookWeightOverride = weight >= 0f ? Mathf.Clamp01(weight) : -1f;
        }

        public void ClearLookTarget()
        {
            _lookTargetOverride = null;
            _lookWeightOverride = -1f;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (_animator == null || !_animator.isHuman || Time.deltaTime <= 0f)
            {
                return;
            }

            if (_vitals != null && _vitals.IsDead)
            {
                ResetAllIKWeights();
                return;
            }

            UpdateFootIK();
            UpdateHandIK(AvatarIKGoal.RightHand, _rightHandTarget, _rightHandTargetWeight, ref _currentRightHandWeight);
            UpdateHandIK(AvatarIKGoal.LeftHand, _leftHandTarget, _leftHandTargetWeight, ref _currentLeftHandWeight);
            UpdateLookAtIK();
        }

        private void UpdateFootIK()
        {
            bool grounded = _characterController == null || _characterController.isGrounded;
            float targetFootWeight = (enableFootIK && grounded) ? footIKWeight : 0f;
            float weightBlend = 1f - Mathf.Exp(-footWeightSmoothSpeed * Time.deltaTime);
            _currentFootWeight = Mathf.Lerp(_currentFootWeight, targetFootWeight, weightBlend);

            if (_currentFootWeight <= 0.001f)
            {
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
                _currentPelvisOffset = Mathf.Lerp(_currentPelvisOffset, 0f, 1f - Mathf.Exp(-pelvisSmoothSpeed * Time.deltaTime));
                return;
            }

            bool leftHit = SampleFootPlacement(AvatarIKGoal.LeftFoot, out Vector3 leftPos, out Quaternion leftRot, out float leftDeltaY);
            bool rightHit = SampleFootPlacement(AvatarIKGoal.RightFoot, out Vector3 rightPos, out Quaternion rightRot, out float rightDeltaY);

            // Rebaixa levemente a pelve em rampas/escadas para evitar perna esticada
            float desiredPelvisOffset = 0f;
            if (leftHit && rightHit)
            {
                desiredPelvisOffset = Mathf.Clamp(Mathf.Min(leftDeltaY, rightDeltaY), -maxPelvisDrop, 0f);
            }
            else if (leftHit)
            {
                desiredPelvisOffset = Mathf.Clamp(leftDeltaY, -maxPelvisDrop, 0f);
            }
            else if (rightHit)
            {
                desiredPelvisOffset = Mathf.Clamp(rightDeltaY, -maxPelvisDrop, 0f);
            }

            float pelvisBlend = 1f - Mathf.Exp(-pelvisSmoothSpeed * Time.deltaTime);
            _currentPelvisOffset = Mathf.Lerp(_currentPelvisOffset, desiredPelvisOffset, pelvisBlend);

            if (Mathf.Abs(_currentPelvisOffset) > 0.001f)
            {
                Vector3 bodyPos = _animator.bodyPosition;
                bodyPos.y += _currentPelvisOffset * _currentFootWeight;
                _animator.bodyPosition = bodyPos;
            }

            ApplyFootGoal(AvatarIKGoal.LeftFoot, leftHit, leftPos, leftRot);
            ApplyFootGoal(AvatarIKGoal.RightFoot, rightHit, rightPos, rightRot);
        }

        private bool SampleFootPlacement(AvatarIKGoal goal, out Vector3 targetPos, out Quaternion targetRot, out float deltaY)
        {
            Vector3 footPos = _animator.GetIKPosition(goal);
            Quaternion footRot = _animator.GetIKRotation(goal);
            Vector3 rayOrigin = footPos + Vector3.up * raycastStartOffset;

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, raycastDistance, groundLayers, QueryTriggerInteraction.Ignore))
            {
                targetPos = hit.point + Vector3.up * footGroundOffset;
                Quaternion slopeAlign = Quaternion.FromToRotation(Vector3.up, hit.normal);
                targetRot = slopeAlign * footRot;
                deltaY = hit.point.y - transform.position.y;
                return true;
            }

            targetPos = footPos;
            targetRot = footRot;
            deltaY = 0f;
            return false;
        }

        private void ApplyFootGoal(AvatarIKGoal goal, bool hasHit, Vector3 targetPos, Quaternion targetRot)
        {
            float w = hasHit ? _currentFootWeight : 0f;
            _animator.SetIKPositionWeight(goal, w);
            _animator.SetIKRotationWeight(goal, w);

            if (w > 0.001f)
            {
                _animator.SetIKPosition(goal, targetPos);
                _animator.SetIKRotation(goal, targetRot);
            }
        }

        private void UpdateHandIK(AvatarIKGoal goal, Transform target, float desiredWeight, ref float currentWeight)
        {
            float t = 1f - Mathf.Exp(-handWeightSmoothSpeed * Time.deltaTime);
            currentWeight = Mathf.Lerp(currentWeight, target != null ? desiredWeight : 0f, t);

            _animator.SetIKPositionWeight(goal, currentWeight);
            _animator.SetIKRotationWeight(goal, currentWeight);

            if (target != null && currentWeight > 0.001f)
            {
                _animator.SetIKPosition(goal, target.position);
                _animator.SetIKRotation(goal, target.rotation);
            }
        }

        private void UpdateLookAtIK()
        {
            Transform activeTarget = _lookTargetOverride != null ? _lookTargetOverride : defaultLookTarget;
            float desiredWeight = 0f;
            if (enableLookAtIK && activeTarget != null)
            {
                desiredWeight = _lookWeightOverride >= 0f ? _lookWeightOverride : lookWeight;
            }

            float t = 1f - Mathf.Exp(-lookSmoothSpeed * Time.deltaTime);
            _currentLookWeight = Mathf.Lerp(_currentLookWeight, desiredWeight, t);

            if (_currentLookWeight <= 0.001f || activeTarget == null)
            {
                _animator.SetLookAtWeight(0f);
                return;
            }

            if (!_hasLookPosition)
            {
                _smoothedLookPosition = activeTarget.position;
                _hasLookPosition = true;
            }
            else
            {
                _smoothedLookPosition = Vector3.Lerp(_smoothedLookPosition, activeTarget.position, t);
            }

            _animator.SetLookAtWeight(_currentLookWeight, lookBodyWeight, lookHeadWeight, 0f, lookClampWeight);
            _animator.SetLookAtPosition(_smoothedLookPosition);
        }

        private void ResetAllIKWeights()
        {
            _animator.SetIKPositionWeight(AvatarIKGoal.LeftFoot, 0f);
            _animator.SetIKRotationWeight(AvatarIKGoal.LeftFoot, 0f);
            _animator.SetIKPositionWeight(AvatarIKGoal.RightFoot, 0f);
            _animator.SetIKRotationWeight(AvatarIKGoal.RightFoot, 0f);
            _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
            _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
            _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
            _animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
            _animator.SetLookAtWeight(0f);
        }

        private void AutoBindMissingSockets()
        {
            if (socketRightHandWeapon != null && socketLeftHandOffhand != null &&
                socketHipLeftScabbard != null && socketBackWeapon != null &&
                socketHeadEyeLine != null && socketChestInteract != null)
            {
                return;
            }

            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform tr = all[i];
                switch (tr.name)
                {
                    case "Socket_RightHand_Weapon": if (socketRightHandWeapon == null) socketRightHandWeapon = tr; break;
                    case "Socket_LeftHand_Offhand": if (socketLeftHandOffhand == null) socketLeftHandOffhand = tr; break;
                    case "Socket_HipLeft_Scabbard": if (socketHipLeftScabbard == null) socketHipLeftScabbard = tr; break;
                    case "Socket_Back_Weapon": if (socketBackWeapon == null) socketBackWeapon = tr; break;
                    case "Socket_Head_EyeLine": if (socketHeadEyeLine == null) socketHeadEyeLine = tr; break;
                    case "Socket_Chest_Interact": if (socketChestInteract == null) socketChestInteract = tr; break;
                }
            }
        }
    }
}
