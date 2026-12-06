using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.DTO;
using Lexplosion.Logic.Management.Accounts;
using Lexplosion.Logic.Network.Services;

namespace Lexplosion.Logic.Management;

/// <summary>
/// Resolves skins through the selected account's existing provider.
/// Does not change the launch account or depend on a presentation framework.
/// </summary>
public sealed class SkinsManager(IAuthServicesContainer services)
{
    public Task<SkinData> GetSkinAsync(Account account, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (account.AccountType)
        {
            case AccountType.Microsoft:
                return services.MjApi.GetSkinAsync(account.UUID, cancellationToken);
            case AccountType.NightWorld:
                return services.NwApi.GetSkinAsync(account.UUID, cancellationToken);
            default:
                return Task.FromResult<SkinData>(null);
        }
    }
}
