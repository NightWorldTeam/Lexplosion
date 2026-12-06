namespace Lexplosion.Logic.DTO;

/// <summary>
/// A provider's PNG skin and arm layout, independent of the UI framework.
/// </summary>
public sealed class SkinData(byte[] png, bool isSlim, bool isMock = false)
{
    public byte[] Png { get; } = png;
    public bool IsSlim { get; } = isSlim;
    public bool IsMock { get; } = isMock;
}
