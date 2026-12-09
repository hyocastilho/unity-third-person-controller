namespace PrototipoMove.Core
{
    /// <summary>
    /// Contrato genérico para entidades que podem receber dano e morrer.
    /// </summary>
    public interface IDamageable
    {
        bool IsDead { get; }
        void ApplyDamage(int amount);
    }
}
