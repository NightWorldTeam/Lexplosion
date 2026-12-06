using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Lexplosion.Logic.Management.Accounts;
using Lexplosion.UI.WPF.Controls;
using Newtonsoft.Json.Linq;

namespace Lexplosion.UI.WPF.Core.Resources.Skin;

/// <summary>
/// Resolves public Java Edition skin textures. NightWorld uses a separate provider
/// and must not be resolved through the Mojang namespace.
/// </summary>
internal static class AccountSkinLoader
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(8) };

    internal sealed class Result(BitmapSource texture, bool isSlim)
    {
        public BitmapSource Texture { get; } = texture;
        public bool IsSlim { get; } = isSlim;
    }

    public static async Task<Result?> LoadAsync(Account account, CancellationToken cancellationToken)
    {
        if (account.AccountType != AccountType.Microsoft || !Guid.TryParse(account.UUID, out var uuid))
            return null;

        try
        {
            string profile = await GetTextAsync("https://sessionserver.mojang.com/session/minecraft/profile/" + uuid.ToString("N"), cancellationToken).ConfigureAwait(false);
            var properties = JObject.Parse(profile)["properties"] as JArray;
            if (properties == null)
                return null;

            foreach (var property in properties)
            {
                if ((string?)property["name"] != "textures")
                    continue;

                string? encoded = (string?)property["value"];
                if (string.IsNullOrEmpty(encoded))
                    return null;

                var data = JObject.Parse(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                var skin = data["textures"]?["SKIN"];
                if (!Uri.TryCreate((string?)skin?["url"], UriKind.Absolute, out var uri) ||
                    !string.Equals(uri.Host, "textures.minecraft.net", StringComparison.OrdinalIgnoreCase))
                    return null;

                var secureUri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
                using var bytes = await GetBytesAsync(secureUri.AbsoluteUri, 1024 * 1024, cancellationToken).ConfigureAwait(false);
                var texture = SkinTexture.Load(bytes);
                return new Result(texture, (string?)skin?["metadata"]?["model"] == "slim");
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
            (ex is HttpRequestException || ex is OperationCanceledException || ex is FormatException ||
             ex is Newtonsoft.Json.JsonException || LocalSkinStore.IsFileError(ex)))
        {
            return null;
        }

        return null;
    }

    private static async Task<string> GetTextAsync(string url, CancellationToken token)
    {
        using var stream = await GetBytesAsync(url, 65536, token).ConfigureAwait(false);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static async Task<MemoryStream> GetBytesAsync(string url, int limit, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        var output = new MemoryStream();
        try
        {
            var buffer = new byte[4096];
            int count;
            while ((count = await stream.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) != 0)
            {
                if (output.Length + count > limit)
                    throw new InvalidDataException("Skin response exceeds the size limit.");

                output.Write(buffer, 0, count);
            }

            output.Position = 0;
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }
}
