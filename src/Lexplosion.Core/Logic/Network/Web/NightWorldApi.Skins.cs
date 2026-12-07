using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.DTO;

namespace Lexplosion.Logic.Network;

public partial class NightWorldApi
{
    // These capabilities currently expose explicitly simulated operations.
    public static bool SupportsSkinChanges => true;
    public static bool SupportsCapeChanges => true;

    /// <summary>
    /// Temporary fixture for the NightWorld skin contract. No server request is made.
    /// Replace with the actual provider implementation when the endpoint is available.
    /// </summary>
    public Task<SkinData> GetSkinAsync(string uuid, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var resource = typeof(NightWorldApi).Assembly.GetManifestResourceStream("Lexplosion.NightWorld.MockSkin.png");
        using var output = new MemoryStream();
        resource.CopyTo(output);
        return Task.FromResult(new SkinData(output.ToArray(), true, isMock: true));
    }

    /// <summary>
    /// Simulates a skin upload without changing the account or saving any data.
    /// </summary>
    public Task<SkinOperationResult> SetSkinAsync(string uuid, string sessionToken, SkinData skin, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SkinOperationResult.Simulated);
    }

    /// <summary>
    /// Simulates a skin reset without changing the account.
    /// </summary>
    public Task<SkinOperationResult> ResetSkinAsync(string uuid, string sessionToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SkinOperationResult.Simulated);
    }

    /// <summary>
    /// Returns a fictitious cape descriptor for UI development.
    /// </summary>
    public Task<IReadOnlyList<CapeData>> GetCapesAsync(string uuid, string sessionToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<CapeData> capes = new[] { new CapeData("mock-cape", "Demo cape", false, isMock: true) };
        return Task.FromResult(capes);
    }

    /// <summary>
    /// Simulates cape selection or removal without changing the account.
    /// </summary>
    public Task<SkinOperationResult> SetCapeAsync(string uuid, string sessionToken, string capeId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SkinOperationResult.Simulated);
    }
}
