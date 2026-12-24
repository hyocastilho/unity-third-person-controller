using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Integração reutilizável de Animation Rigging (com.unity.animation.rigging 6.7.0) para modelos Humanoid.
    /// Valida todos os ossos antes de habilitar cada Rig e evita reconstruções desnecessárias ao trocar skins.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerRigController : MonoBehaviour
    {
        [Header("Pesos e Suavização")]
        [SerializeField, Range(0f, 1f)] private float maxLookAimWeight = 0.35f;
        [SerializeField, Min(1f)] private float rigBlendSpeed = 10f;

        private Animator _boundAnimator;
        private RigBuilder _rigBuilder;
        private Rig _lookRig;
        private Rig _drawHandRig;
        private Transform _lookTarget;
        private Transform _drawHandTarget;
        private Transform _drawHandFollowTarget;

        private float _targetLookWeight;
        private float _targetDrawHandWeight;
        private bool _hasValidLookRig;
        private bool _hasValidDrawRig;

        public void BindToAnimator(Animator animator)
        {
            if (animator == null || !animator.isHuman)
                return;

            // Evita reconstruir Rigs desnecessariamente se já estiver vinculado ao mesmo Animator
            if (_boundAnimator == animator && _rigBuilder != null)
                return;

            _boundAnimator = animator;
            _hasValidLookRig = false;
            _hasValidDrawRig = false;

            GameObject modelGo = animator.gameObject;
            _rigBuilder = modelGo.GetComponent<RigBuilder>();
            if (_rigBuilder == null)
                _rigBuilder = modelGo.AddComponent<RigBuilder>();

            _rigBuilder.layers.Clear();

            SetupLookAimRig(animator, modelGo.transform);
            SetupWeaponDrawRig(animator, modelGo.transform);

            if (_hasValidLookRig || _hasValidDrawRig)
            {
                _rigBuilder.Build();
            }
        }

        public void SetLookAimActive(bool active)
        {
            _targetLookWeight = active && _hasValidLookRig ? maxLookAimWeight : 0f;
        }

        public void SetDrawHandWeight(float weight, Transform followTarget = null)
        {
            if (!_hasValidDrawRig)
            {
                _targetDrawHandWeight = 0f;
                _drawHandFollowTarget = null;
                return;
            }

            if (followTarget != null)
                _drawHandFollowTarget = followTarget;
            else if (weight <= 0f)
                _drawHandFollowTarget = null;

            if (_drawHandFollowTarget != null && _drawHandTarget != null)
            {
                _drawHandTarget.position = _drawHandFollowTarget.position;
                _drawHandTarget.rotation = _drawHandFollowTarget.rotation;
            }
            _targetDrawHandWeight = Mathf.Clamp01(weight);
        }

        private void LateUpdate()
        {
            float step = rigBlendSpeed * Time.deltaTime;

            if (_hasValidLookRig && _lookRig != null)
            {
                _lookRig.weight = Mathf.MoveTowards(_lookRig.weight, _targetLookWeight, step);
                if (_lookTarget != null && UnityEngine.Camera.main != null)
                {
                    Transform cam = UnityEngine.Camera.main.transform;
                    _lookTarget.position = cam.position + cam.forward * 12f;
                }
            }

            if (_hasValidDrawRig && _drawHandRig != null)
            {
                _drawHandRig.weight = Mathf.MoveTowards(_drawHandRig.weight, _targetDrawHandWeight, step);
                if (_drawHandRig.weight > 0.001f && _drawHandFollowTarget != null && _drawHandTarget != null)
                {
                    _drawHandTarget.position = _drawHandFollowTarget.position;
                    _drawHandTarget.rotation = _drawHandFollowTarget.rotation;
                }
            }
        }

        private void SetupLookAimRig(Animator anim, Transform modelRoot)
        {
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (head == null)
                return;

            Transform rigTr = GetOrCreateChild(modelRoot, "Rig_LookAim");
            _lookRig = rigTr.GetComponent<Rig>() ?? rigTr.gameObject.AddComponent<Rig>();
            _lookRig.weight = 0f;

            _lookTarget = GetOrCreateChild(rigTr, "LookAimTarget");
            _lookTarget.localPosition = new Vector3(0f, 1.7f, 5f);

            Transform constraintTr = GetOrCreateChild(rigTr, "HeadAimConstraint");
            var aim = constraintTr.GetComponent<MultiAimConstraint>() ?? constraintTr.gameObject.AddComponent<MultiAimConstraint>();
            aim.data.constrainedObject = head;
            aim.data.aimAxis = MultiAimConstraintData.Axis.Z;
            aim.data.upAxis = MultiAimConstraintData.Axis.Y;
            aim.data.maintainOffset = true;
            var sources = new WeightedTransformArray(1);
            sources.SetTransform(0, _lookTarget);
            sources.SetWeight(0, 1f);
            aim.data.sourceObjects = sources;

            _rigBuilder.layers.Add(new RigLayer(_lookRig, true));
            _hasValidLookRig = true;
        }

        private void SetupWeaponDrawRig(Animator anim, Transform modelRoot)
        {
            Transform upperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform lowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            Transform hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            if (upperArm == null || lowerArm == null || hand == null)
                return;

            Transform rigTr = GetOrCreateChild(modelRoot, "Rig_WeaponDraw");
            _drawHandRig = rigTr.GetComponent<Rig>() ?? rigTr.gameObject.AddComponent<Rig>();
            _drawHandRig.weight = 0f;

            _drawHandTarget = GetOrCreateChild(rigTr, "DrawHandTarget");
            Transform constraintTr = GetOrCreateChild(rigTr, "RightArmTwoBoneIK");
            var ik = constraintTr.GetComponent<TwoBoneIKConstraint>() ?? constraintTr.gameObject.AddComponent<TwoBoneIKConstraint>();
            ik.data.root = upperArm;
            ik.data.mid = lowerArm;
            ik.data.tip = hand;
            ik.data.target = _drawHandTarget;
            ik.data.targetPositionWeight = 1f;
            ik.data.targetRotationWeight = 0.75f;

            _rigBuilder.layers.Add(new RigLayer(_drawHandRig, true));
            _hasValidDrawRig = true;
        }

        private static Transform GetOrCreateChild(Transform parent, string childName)
        {
            Transform found = parent.Find(childName);
            if (found != null) return found;
            var go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}
