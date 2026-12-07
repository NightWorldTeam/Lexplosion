using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.DTO;
using Lexplosion.Logic.Management.Accounts;
using Lexplosion.Logic.Network.Services;
using Lexplosion.Logic.Network.Web;
using Lexplosion.Logic.Network;

namespace Lexplosion.Logic.Management;

/// <summary>
/// Routes skin and cape operations through the selected account's provider.
/// Does not change the launch account or depend on a presentation framework.
/// </summary>
public sealed class SkinsManager(IAuthServicesContainer services)
{
    public Task<SkinData> GetSkinAsync(Account account, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (account?.AccountType)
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
    /// Exposes provider capabilities without requiring the UI to know account types.
    /// </summary>
    public bool CanSetSkin(Account account)
    {
        switch (account?.AccountType)
        {
            case AccountType.Microsoft:
                return MojangApi.SupportsSkinChanges;
            case AccountType.NightWorld:
                return NightWorldApi.SupportsSkinChanges;
            default:
                return false;
        }
    }

    public bool CanSetCape(Account account)
    {
        switch (account?.AccountType)
        {
            case AccountType.Microsoft:
                return MojangApi.SupportsCapeChanges;
            case AccountType.NightWorld:
                return NightWorldApi.SupportsCapeChanges;
            default:
                return false;
        }
    }

    public Task<SkinOperationResult> SetSkinAsync(Account account, SkinData skin, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanSetSkin(account))
            return Task.FromResult(SkinOperationResult.Unsupported);

        switch (account.AccountType)
        {
            case AccountType.Microsoft:
                return services.MjApi.SetSkinAsync(account.AccessToken, skin, cancellationToken);
            case AccountType.NightWorld:
                return services.NwApi.SetSkinAsync(account.UUID, account.SessionToken, skin, cancellationToken);
            default:
                return Task.FromResult(SkinOperationResult.Unsupported);
        }
    }

    /// <summary>
    /// Restores the provider's default skin, not the local wardrobe selection.
    /// </summary>
    public Task<SkinOperationResult> ResetSkinAsync(Account account, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanSetSkin(account))
            return Task.FromResult(SkinOperationResult.Unsupported);

        switch (account.AccountType)
        {
            case AccountType.Microsoft:
                return services.MjApi.ResetSkinAsync(account.AccessToken, cancellationToken);
            case AccountType.NightWorld:
                return services.NwApi.ResetSkinAsync(account.UUID, account.SessionToken, cancellationToken);
            default:
                return Task.FromResult(SkinOperationResult.Unsupported);
        }
    }

    public Task<IReadOnlyList<CapeData>> GetCapesAsync(Account account, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (account?.AccountType)
        {
            case AccountType.Microsoft:
                return services.MjApi.GetCapesAsync(account.AccessToken, cancellationToken);
            case AccountType.NightWorld:
                return services.NwApi.GetCapesAsync(account.UUID, account.SessionToken, cancellationToken);
            default:
                return Task.FromResult<IReadOnlyList<CapeData>>(Array.Empty<CapeData>());
        }
    }

    /// <summary>
    /// Selects a provider cape, or removes the active cape when capeId is null.
    /// </summary>
    public Task<SkinOperationResult> SetCapeAsync(Account account, string capeId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanSetCape(account))
            return Task.FromResult(SkinOperationResult.Unsupported);

        switch (account.AccountType)
        {
            case AccountType.Microsoft:
                return services.MjApi.SetCapeAsync(account.AccessToken, capeId, cancellationToken);
            case AccountType.NightWorld:
                return services.NwApi.SetCapeAsync(account.UUID, account.SessionToken, capeId, cancellationToken);
            default:
                return Task.FromResult(SkinOperationResult.Unsupported);
        }
    }
}
