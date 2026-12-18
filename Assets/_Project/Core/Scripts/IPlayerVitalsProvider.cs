using System;
using UnityEngine;

namespace PrototipoMove.Core
{
    /// <summary>
    /// Contrato de leitura/eventos de vitais e combate do Player ativo,
    /// permitindo que UI (HUD, UIManager) e Enemies não dependam diretamente de PrototipoMove.Player.
    /// </summary>
    public interface IPlayerVitalsProvider : IDamageable
    {
        Transform Transform { get; }
        bool IsActiveAndEnabled { get; }
        int CurrentHealth { get; }
        int MaxHealth { get; }
        int CurrentArmor { get; }
        int MaxArmor { get; }

        event Action<int, int> OnHealthChanged;
        event Action<int, int> OnArmorChanged;
        event Action OnDied;
    }

    /// <summary>
    /// Registro leve do Player ativo na cena (compatível com Domain Reload desativado).
    /// </summary>
    public static class ActivePlayerRegistry
    {
        public static IPlayerVitalsProvider Current { get; private set; }
        public static event Action<IPlayerVitalsProvider> OnChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Current = null;
            OnChanged = null;
        }

        public static void Register(IPlayerVitalsProvider provider)
        {
            if (provider == null || ReferenceEquals(Current, provider))
                return;

            Current = provider;
            OnChanged?.Invoke(provider);
        }

        public static void Unregister(IPlayerVitalsProvider provider)
        {
            if (!ReferenceEquals(Current, provider))
                return;

            Current = null;
            OnChanged?.Invoke(null);
        }
    }
}
