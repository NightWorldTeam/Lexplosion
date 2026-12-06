namespace Lexplosion.Logic.DTO;

/// <summary>
/// Identifies a cape offered by an account provider.
/// </summary>
public sealed class CapeData(string id, string name, bool isActive, bool isMock = false)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public bool IsActive { get; } = isActive;
    public bool IsMock { get; } = isMock;
}
