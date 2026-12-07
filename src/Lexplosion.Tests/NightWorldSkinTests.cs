using System;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.DTO;
using Lexplosion.Logic.Network;
using Lexplosion.Logic.Network.Web;
using Lexplosion.Logic.Management.Accounts;
using Lexplosion.Logic.Management;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
public sealed class NightWorldSkinTests
{
    [Test]
    public async Task MockSkinReturnsPngAndExplicitFixtureMarker()
    {
        var api = new NightWorldApi(null);
        var skin = await api.GetSkinAsync("test-account");

        Assert.That(skin.IsMock, Is.True);
        Assert.That(skin.IsSlim, Is.True);
        Assert.That(skin.Png.Length, Is.GreaterThan(24));
        Assert.That(skin.Png[0], Is.EqualTo(137));
        Assert.That(skin.Png[19], Is.EqualTo(64));
        Assert.That(skin.Png[23], Is.EqualTo(64));
    }

    [Test]
    public async Task MockWritesNeverReportServerSuccess()
    {
        var api = new NightWorldApi(null);
        var skin = await api.GetSkinAsync("test-account");

        Assert.That(await api.SetSkinAsync("test-account", null, skin), Is.EqualTo(SkinOperationResult.Simulated));
        Assert.That(await api.ResetSkinAsync("test-account", null), Is.EqualTo(SkinOperationResult.Simulated));
        Assert.That(await api.SetCapeAsync("test-account", null, "mock-cape"), Is.EqualTo(SkinOperationResult.Simulated));
        var capes = await api.GetCapesAsync("test-account", null);
        Assert.That(capes[0].IsMock, Is.True);
    }

    [Test]
    public async Task MockCapeRemovalDoesNotReportServerSuccess()
    {
        var api = new NightWorldApi(null);

        Assert.That(await api.SetCapeAsync("test-account", null, null), Is.EqualTo(SkinOperationResult.Simulated));
        var capes = await api.GetCapesAsync("test-account", null);
        Assert.That(capes[0].IsActive, Is.False);
    }

    [Test]
    public async Task UnsupportedAccountDoesNotReportSuccessfulApplication()
    {
        var manager = new Lexplosion.Logic.Management.SkinsManager(null);

        Assert.That(manager.CanSetSkin(null), Is.False);
        Assert.That(await manager.SetSkinAsync(null, null), Is.EqualTo(SkinOperationResult.Unsupported));
        Assert.That(await manager.GetCapesAsync(null), Is.Empty);
        Assert.That(await manager.SetCapeAsync(null, "mock-cape"), Is.EqualTo(SkinOperationResult.Unsupported));
        Assert.That(await manager.SetCapeAsync(null, null), Is.EqualTo(SkinOperationResult.Unsupported));
    }

    [Test]
    public async Task MicrosoftEntryPointsRemainUnsupportedUntilConnected()
    {
        var api = new MojangApi(null);
        Assert.That(MojangApi.SupportsSkinChanges, Is.False);
        Assert.That(MojangApi.SupportsCapeChanges, Is.False);
        Assert.That(await api.SetSkinAsync(null, null), Is.EqualTo(SkinOperationResult.Unsupported));
        Assert.That(await api.ResetSkinAsync(null), Is.EqualTo(SkinOperationResult.Unsupported));
        Assert.That(await api.GetCapesAsync(null), Is.Empty);
        Assert.That(await api.SetCapeAsync(null, null), Is.EqualTo(SkinOperationResult.Unsupported));

        var manager = new SkinsManager(null);
        var account = new Account(AccountType.Microsoft, null, null);
        Assert.That(manager.CanSetSkin(account), Is.False);
        Assert.That(manager.CanSetCape(account), Is.False);
        Assert.That(await manager.SetSkinAsync(account, null), Is.EqualTo(SkinOperationResult.Unsupported));
        Assert.That(await manager.ResetSkinAsync(account), Is.EqualTo(SkinOperationResult.Unsupported));
        Assert.That(await manager.SetCapeAsync(account, null), Is.EqualTo(SkinOperationResult.Unsupported));
    }

    [Test]
    public async Task MissingAccountIsUnsupportedForAllOperations()
    {
        var manager = new SkinsManager(null);
        Assert.That(await manager.GetSkinAsync(null), Is.Null);
        Assert.That(manager.CanSetCape(null), Is.False);
        Assert.That(await manager.ResetSkinAsync(null), Is.EqualTo(SkinOperationResult.Unsupported));
    }

    [Test]
    public void MockHonorsCancellation()
    {
        var api = new NightWorldApi(null);
        var token = new CancellationToken(true);

        Assert.Throws<OperationCanceledException>(() => api.GetSkinAsync("test-account", token));
    }
}
