using Content.Client._Asbestos.Economy;
using Content.Server._Asbestos.Economy;
using Content.Server.GameTicking;
using Content.Shared._Asbestos.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// a character's client receives their marks, and follows the balance when it changes
/// </summary>
[TestFixture]
public sealed class PdaMarksTest
{
    [Test]
    public async Task PdaShowsMarks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.ResolveDependency<IEntityManager>();
        var clientEntMan = client.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ticker = entMan.System<GameTicker>();
        var merc = entMan.System<MercAccountSystem>();
        var clientMerc = clientEntMan.System<ClientMercAccountSystem>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(AsbestosCVars.MercStartingBalance, 1234);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);

        var player = pair.Player!.AttachedEntity!.Value;
        for (var i = 0; i < 100 && !merc.TryGetProfileId(player, out _); i++)
            await pair.RunTicksSync(5);

        // Ein paar Ticks laufen lassen, damit das Netzwerk-Event beim Client ankommt
        await pair.RunTicksSync(5);

        var balance = 0;
        var profile = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(merc.TryGetBalance(player, out balance));
            Assert.That(merc.TryGetProfileId(player, out profile));
        });

        Assert.That(clientMerc.Balance, Is.EqualTo(balance), "the client shows the balance");

        await server.WaitAssertion(() =>
        {
            Assert.That(merc.TryDeposit(profile, 100));
        });

        await pair.RunTicksSync(5);
        Assert.That(clientMerc.Balance, Is.EqualTo(balance + 100), "and follows it");

        await pair.CleanReturnAsync();
    }
}