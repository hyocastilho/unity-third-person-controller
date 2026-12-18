namespace PrototipoMove.Core
{
    /// <summary>
    /// Contrato mínimo de alvo seguido pela ThirdPersonCamera (Player a pé, Montaria, etc.),
    /// eliminando acoplamento direto do módulo Camera com PlayerMovement.
    /// </summary>
    public interface ICameraFollowTarget
    {
        bool IsSprinting { get; }
    }
}
