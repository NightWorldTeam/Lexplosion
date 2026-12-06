namespace Lexplosion.Logic.DTO;

/// <summary>
/// Separates confirmed provider changes from simulated and unsupported operations.
/// </summary>
public enum SkinOperationResult
{
    Unsupported,
    Success,
    Simulated,
    Failed
}
