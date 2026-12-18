using System;
using PrototipoMove.Core;
using UnityEngine;

namespace PrototipoMove.Player
{
    /// <summary>
    /// Model de vida (HP) e armadura (escudo absorvente) do Player, desacoplado da UI por eventos.
    /// Compatível com Enter Play Mode Options (Domain Reload desativado).
    /// </summary>
    public class PlayerVitals : MonoBehaviour, IPlayerVitalsProvider
    {
        private const int FallbackMaxHealth = 100;
        private const int FallbackMaxArmor = 25;

        public static PlayerVitals Active { get; private set; }
        public static event Action<PlayerVitals> OnActivePlayerChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Active = null;
            OnActivePlayerChanged = null;
        }

        [Header("Configuração de Dados")]
        [SerializeField] private PlayerVitalsConfig config;

        public Transform Transform => transform;
        public bool IsActiveAndEnabled => isActiveAndEnabled;
        public int CurrentHealth { get; private set; }
        public int MaxHealth { get; private set; }
        public int CurrentArmor { get; private set; }
        public int MaxArmor { get; private set; }
        public bool IsDead => CurrentHealth <= 0;

        public event Action<int, int> OnHealthChanged;
        public event Action<int, int> OnArmorChanged;
        public event Action OnDied;

        private bool _isInitialized;

        private void Awake()
        {
            InitializeFromConfig();
        }

        private void OnEnable()
        {
            if (!_isInitialized)
                InitializeFromConfig();

            if (Active != this)
            {
                Active = this;
                ActivePlayerRegistry.Register(this);
                OnActivePlayerChanged?.Invoke(this);
            }
        }

        private void OnDisable()
        {
            UnregisterIfActive();
        }

        private void OnDestroy()
        {
            UnregisterIfActive();
        }

        /// <summary>
        /// Aplica dano consumindo primeiro a armadura (escudo) e repassando apenas o excedente ao HP.
        /// </summary>
        public void ApplyDamage(int amount)
        {
            if (amount <= 0 || IsDead)
                return;

            int remainingDamage = amount;

            if (CurrentArmor > 0)
            {
                int absorbed = Mathf.Min(CurrentArmor, remainingDamage);
                remainingDamage -= absorbed;
                SetArmorInternal(CurrentArmor - absorbed);
            }

            if (remainingDamage > 0)
            {
                SetHealthInternal(CurrentHealth - remainingDamage);
            }
        }

        public void Heal(int amount)
        {
            if (amount <= 0 || IsDead)
                return;

            SetHealthInternal(CurrentHealth + amount);
        }

        public void AddArmor(int amount)
        {
            if (amount <= 0 || IsDead || MaxArmor <= 0)
                return;

            SetArmorInternal(CurrentArmor + amount);
        }

        public void ResetVitals()
        {
            int targetMaxHealth = config != null ? Mathf.Max(1, config.MaxHealth) : FallbackMaxHealth;
            int targetInitialHealth = config != null ? Mathf.Clamp(config.InitialHealth, 1, targetMaxHealth) : targetMaxHealth;
            int targetMaxArmor = config != null ? Mathf.Max(0, config.MaxArmor) : FallbackMaxArmor;
            int targetInitialArmor = config != null ? Mathf.Clamp(config.InitialArmor, 0, targetMaxArmor) : targetMaxArmor;

            bool maxChanged = MaxHealth != targetMaxHealth || MaxArmor != targetMaxArmor;
            MaxHealth = targetMaxHealth;
            MaxArmor = targetMaxArmor;

            int prevHealth = CurrentHealth;
            int prevArmor = CurrentArmor;

            CurrentHealth = targetInitialHealth;
            CurrentArmor = targetInitialArmor;
            _isInitialized = true;

            if (maxChanged || CurrentHealth != prevHealth)
                OnHealthChanged?.Invoke(CurrentHealth, MaxHealth);

            if (maxChanged || CurrentArmor != prevArmor)
                OnArmorChanged?.Invoke(CurrentArmor, MaxArmor);
        }

        private void InitializeFromConfig()
        {
            if (config == null)
            {
                Debug.LogWarning("[PlayerVitals] PlayerVitalsConfig não atribuído no Inspector. Usando valores padrão (100 HP / 25 Armor).", this);
            }

            MaxHealth = config != null ? Mathf.Max(1, config.MaxHealth) : FallbackMaxHealth;
            CurrentHealth = config != null ? Mathf.Clamp(config.InitialHealth, 1, MaxHealth) : MaxHealth;

            MaxArmor = config != null ? Mathf.Max(0, config.MaxArmor) : FallbackMaxArmor;
            CurrentArmor = config != null ? Mathf.Clamp(config.InitialArmor, 0, MaxArmor) : MaxArmor;

            _isInitialized = true;
        }

        private void SetHealthInternal(int newHealth)
        {
            int clamped = Mathf.Clamp(newHealth, 0, MaxHealth);
            if (clamped == CurrentHealth)
                return;

            bool wasAlive = CurrentHealth > 0;
            CurrentHealth = clamped;
            OnHealthChanged?.Invoke(CurrentHealth, MaxHealth);

            if (wasAlive && CurrentHealth == 0)
            {
                OnDied?.Invoke();
            }
        }

        private void SetArmorInternal(int newArmor)
        {
            int clamped = Mathf.Clamp(newArmor, 0, MaxArmor);
            if (clamped == CurrentArmor)
                return;

            CurrentArmor = clamped;
            OnArmorChanged?.Invoke(CurrentArmor, MaxArmor);
        }

        private void UnregisterIfActive()
        {
            if (Active == this)
            {
                Active = null;
                ActivePlayerRegistry.Unregister(this);
                OnActivePlayerChanged?.Invoke(null);
            }
        }

#if UNITY_EDITOR
        [ContextMenu("Debug: Dano 10")]
        private void DebugDamage10()
        {
            if (!Application.isPlaying) return;
            ApplyDamage(10);
        }

        [ContextMenu("Debug: Dano 30 (Quebra Armadura)")]
        private void DebugDamage30()
        {
            if (!Application.isPlaying) return;
            ApplyDamage(30);
        }

        [ContextMenu("Debug: Curar 20 HP")]
        private void DebugHeal20()
        {
            if (!Application.isPlaying) return;
            Heal(20);
        }

        [ContextMenu("Debug: Armadura +10")]
        private void DebugArmor10()
        {
            if (!Application.isPlaying) return;
            AddArmor(10);
        }

        [ContextMenu("Debug: Resetar Vitals")]
        private void DebugResetVitals()
        {
            if (!Application.isPlaying) return;
            ResetVitals();
        }
#endif
    }
}
