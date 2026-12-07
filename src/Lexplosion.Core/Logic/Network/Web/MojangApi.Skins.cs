using System;
using System.IO;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.DTO;
using Newtonsoft.Json.Linq;

namespace Lexplosion.Logic.Network.Web;

public partial class MojangApi
{
    // Authenticated Minecraft profile operations are not connected yet.
    public static bool SupportsSkinChanges => false;
    public static bool SupportsCapeChanges => false;

    /// <summary>
    /// Entry point for authenticated skin upload. Requires a valid Minecraft
    /// access token, not the Microsoft OAuth token or NightWorld session token.
    /// </summary>
    public Task<SkinOperationResult> SetSkinAsync(string accessToken, SkinData skin, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SkinOperationResult.Unsupported);
    }

    /// <summary>
    /// Entry point for restoring the authenticated account's default skin.
    /// </summary>
    public Task<SkinOperationResult> ResetSkinAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SkinOperationResult.Unsupported);
    }

    /// <summary>
    /// Entry point for reading capes from the authenticated Minecraft profile.
    /// No cape data is fabricated while the endpoint is unavailable.
    /// </summary>
    public Task<IReadOnlyList<CapeData>> GetCapesAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<CapeData>>(Array.Empty<CapeData>());
    }

    /// <summary>
    /// Entry point for selecting or removing a cape. A null ID removes it.
    /// </summary>
    public Task<SkinOperationResult> SetCapeAsync(string accessToken, string capeId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SkinOperationResult.Unsupported);
    }

    /// <summary>
    /// Retrieves the public Java Edition skin without altering the account.
    /// A missing or unavailable texture is represented by null.
    /// </summary>
    public async Task<SkinData> GetSkinAsync(string uuid, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(uuid, out var id))
            return null;

        try
        {
            byte[] profile = await ReadSkinResponseAsync("https://sessionserver.mojang.com/session/minecraft/profile/" + id.ToString("N"), 65536, cancellationToken).ConfigureAwait(false);
            var properties = JObject.Parse(Encoding.UTF8.GetString(profile))["properties"] as JArray;
            if (properties == null)
                return null;

            foreach (var property in properties)
            {
                if ((string)property["name"] != "textures")
                    continue;

                string encoded = (string)property["value"];
                if (string.IsNullOrEmpty(encoded))
                    return null;

                var data = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                var skin = data["textures"]?["SKIN"];
                if (!Uri.TryCreate((string)skin?["url"], UriKind.Absolute, out var uri) ||
                    !string.Equals(uri.Host, "textures.minecraft.net", StringComparison.OrdinalIgnoreCase))
                    return null;

                var secureUri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
                byte[] png = await ReadSkinResponseAsync(secureUri.AbsoluteUri, 1024 * 1024, cancellationToken).ConfigureAwait(false);
                return new SkinData(png, (string)skin?["metadata"]?["model"] == "slim");
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
            (ex is HttpRequestException || ex is OperationCanceledException || ex is FormatException ||
             ex is Newtonsoft.Json.JsonException || ex is IOException || ex is InvalidDataException))
        {
            return null;
        }

        return null;
    }

    private async Task<byte[]> ReadSkinResponseAsync(string url, int limit, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var response = await _toServer.GetResponse(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[4096];
        int count;

        while ((count = await stream.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > limit)
                throw new InvalidDataException("Skin response exceeds the size limit.");

            output.Write(buffer, 0, count);
        }

        return output.ToArray();
    }
}
