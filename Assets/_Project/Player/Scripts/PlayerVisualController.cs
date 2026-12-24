using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Separa a lógica do Player (root) do modelo visual (VisualRoot).
    /// Ao trocar o modelo Humanoid (via skinConfig ou modelOverride), configura automaticamente
    /// Animator, PlayerIKController, Sockets de HumanBodyBones e dependências.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerVisualController : MonoBehaviour
    {
        [Header("Troca Rápida de Skin (Arraste um SkinConfig OU um FBX/Prefab)")]
        [SerializeField] private PlayerSkinConfig skinConfig;
        [SerializeField] private GameObject modelOverride;

        [Header("Configuração Padrão de Animação")]
        [SerializeField] private RuntimeAnimatorController animatorController;
        [SerializeField] private Transform visualRoot;

        public Animator ActiveAnimator { get; private set; }
        public PlayerIKController ActiveIK { get; private set; }

        private void Awake()
        {
            EnsureSetup();
        }

        public void ApplySkin(PlayerSkinConfig newSkin)
        {
            skinConfig = newSkin;
            modelOverride = null;
            RebuildVisual();
        }

        public void ApplyModel(GameObject newModelPrefab)
        {
            modelOverride = newModelPrefab;
            RebuildVisual();
        }

        [ContextMenu("Sync Weapon Socket")]
        public void SyncWeaponSocket()
        {
            if (ActiveAnimator == null && visualRoot != null)
                ActiveAnimator = visualRoot.GetComponentInChildren<Animator>(true);

            if (ActiveAnimator != null)
                EnsureHumanoidSockets(ActiveAnimator);
        }

        [ContextMenu("Apply / Rebuild Visual Skin")]
        public void RebuildVisual()
        {
            GameObject targetPrefab = modelOverride != null
                ? modelOverride
                : (skinConfig != null ? skinConfig.modelPrefab : null);

            if (targetPrefab == null)
                return;

            EnsureVisualRoot();

            for (int i = visualRoot.childCount - 1; i >= 0; i--)
            {
                Transform child = visualRoot.GetChild(i);
                if (Application.isPlaying)
                    Destroy(child.gameObject);
                else
                    DestroyImmediate(child.gameObject);
            }

            GameObject instance = Instantiate(targetPrefab, visualRoot);
            instance.name = targetPrefab.name;
            instance.layer = gameObject.layer;

            float scale = skinConfig != null ? skinConfig.uniformScale : 1f;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * scale;

            ConfigureVisualInstance(instance);
        }

        public void EnsureSetup()
        {
            EnsureVisualRoot();

            Animator existingAnim = visualRoot.GetComponentInChildren<Animator>(true);
            if (existingAnim == null && (modelOverride != null || (skinConfig != null && skinConfig.modelPrefab != null)))
            {
                RebuildVisual();
                return;
            }

            if (existingAnim != null)
            {
                ConfigureVisualInstance(existingAnim.gameObject);
            }
        }

        private void ConfigureVisualInstance(GameObject modelGo)
        {
            Animator anim = modelGo.GetComponent<Animator>();
            if (anim == null)
                anim = modelGo.AddComponent<Animator>();

            if (animatorController != null)
                anim.runtimeAnimatorController = animatorController;

            anim.applyRootMotion = false;
            ActiveAnimator = anim;

            EnsureHumanoidSockets(anim);

            PlayerIKController ik = modelGo.GetComponent<PlayerIKController>();
            if (ik == null)
                ik = modelGo.AddComponent<PlayerIKController>();
            ik.AutoBindMissingSockets();
            ActiveIK = ik;

            if (modelGo.GetComponent<PlayerAnimationEventRelay>() == null)
                modelGo.AddComponent<PlayerAnimationEventRelay>();

            var playerAnim = GetComponent<PlayerAnimator>();
            if (playerAnim != null)
                playerAnim.SetAnimator(anim);

            var weaponHandler = GetComponent<PlayerWeaponHandler>();
            if (weaponHandler != null)
                weaponHandler.RefreshBindings(ik, skinConfig);

            var rigCtrl = GetComponent<PlayerRigController>();
            if (rigCtrl != null)
                rigCtrl.BindToAnimator(anim);
        }

        private void EnsureVisualRoot()
        {
            if (visualRoot != null)
                return;

            Transform found = transform.Find("VisualRoot");
            if (found != null)
            {
                visualRoot = found;
                return;
            }

            var rootGo = new GameObject("VisualRoot");
            rootGo.layer = gameObject.layer;
            rootGo.transform.SetParent(transform, false);
            visualRoot = rootGo.transform;
        }

        private void EnsureHumanoidSockets(Animator anim)
        {
            if (!anim.isHuman)
                return;

            Vector3 hipOffset = skinConfig != null ? skinConfig.scabbardHipLocalOffset : new Vector3(-0.14f, -0.05f, 0.02f);
            Vector3 hipEuler = skinConfig != null ? skinConfig.scabbardHipLocalEuler : new Vector3(15f, 0f, -10f);
            Vector3 handOffset = skinConfig != null ? skinConfig.rightHandWeaponLocalOffset : Vector3.zero;
            Vector3 handEuler = skinConfig != null ? skinConfig.rightHandWeaponLocalEuler : Vector3.zero;

            EnsureSocket(anim.GetBoneTransform(HumanBodyBones.RightHand), "Socket_RightHand_Weapon", handOffset, handEuler);
            EnsureSocket(anim.GetBoneTransform(HumanBodyBones.LeftHand), "Socket_LeftHand_Offhand", Vector3.zero, Vector3.zero);
            EnsureSocket(anim.GetBoneTransform(HumanBodyBones.Hips), "Socket_HipLeft_Scabbard", hipOffset, hipEuler);
            EnsureSocket(anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest),
                "Socket_Back_Weapon", new Vector3(0f, 0.1f, -0.15f), Vector3.zero);
            EnsureSocket(anim.GetBoneTransform(HumanBodyBones.Head), "Socket_Head_EyeLine", new Vector3(0f, 0.08f, 0f), Vector3.zero);
            EnsureSocket(anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine),
                "Socket_Chest_Interact", Vector3.zero, Vector3.zero);
        }

        private void EnsureSocket(Transform parentBone, string socketName, Vector3 localPosMeters, Vector3 localEuler)
        {
            if (parentBone == null)
                return;

            Transform existing = parentBone.Find(socketName);
            if (existing == null)
            {
                var go = new GameObject(socketName);
                go.layer = gameObject.layer;
                existing = go.transform;
                existing.SetParent(parentBone, false);
            }

            // Compensa escalas de ossos exportados em centímetros (ex: lossyScale = 100)
            // para que qualquer arma/bainha acoplada fique sempre em escala 1:1 (metros).
            Vector3 boneLossy = parentBone.lossyScale;
            float invX = Mathf.Abs(boneLossy.x) > 0.0001f ? 1f / boneLossy.x : 1f;
            float invY = Mathf.Abs(boneLossy.y) > 0.0001f ? 1f / boneLossy.y : 1f;
            float invZ = Mathf.Abs(boneLossy.z) > 0.0001f ? 1f / boneLossy.z : 1f;

            existing.localPosition = new Vector3(localPosMeters.x * invX, localPosMeters.y * invY, localPosMeters.z * invZ);
            existing.localRotation = Quaternion.Euler(localEuler);
            existing.localScale = new Vector3(invX, invY, invZ);
        }
    }
}
