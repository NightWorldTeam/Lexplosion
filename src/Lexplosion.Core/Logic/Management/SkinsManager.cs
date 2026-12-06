using System;
using System.Collections.Generic;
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

    /// <summary>
    /// Only NightWorld's explicitly simulated write is connected at present.
    /// </summary>
    public bool CanSetSkin(Account account)
    {
        return account?.AccountType == AccountType.NightWorld;
    }

    public Task<SkinOperationResult> SetSkinAsync(Account account, SkinData skin, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanSetSkin(account))
            return Task.FromResult(SkinOperationResult.Unsupported);

        return services.NwApi.SetSkinAsync(account.UUID, account.SessionToken, skin, cancellationToken);
    }

    public Task<IReadOnlyList<CapeData>> GetCapesAsync(Account account, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (account?.AccountType == AccountType.NightWorld)
            return services.NwApi.GetCapesAsync(account.UUID, account.SessionToken, cancellationToken);

        return Task.FromResult<IReadOnlyList<CapeData>>(Array.Empty<CapeData>());
    }

    public Task<SkinOperationResult> SetCapeAsync(Account account, string capeId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (account?.AccountType != AccountType.NightWorld)
            return Task.FromResult(SkinOperationResult.Unsupported);

        return services.NwApi.SetCapeAsync(account.UUID, account.SessionToken, capeId, cancellationToken);
    }
}
