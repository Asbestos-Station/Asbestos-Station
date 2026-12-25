using Content.Server._Asbestos.Economy;
using Content.Server.GameTicking;
using Content.Shared._Asbestos.CCVar;
using Content.Shared.PDA;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Content.Client._Asbestos.Economy;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// a character's pda shows their marks, and follows the balance when it changes
/// </summary>
[TestFixture]
public sealed class PdaMarksTest
{
    [Test]
    public async Task PdaShowsMarks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ticker = entMan.System<GameTicker>();
        var merc = entMan.System<MercAccountSystem>();
        var ui = entMan.System<UserInterfaceSystem>();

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

        int? Shown()
        {
            var q = entMan.EntityQueryEnumerator<PdaComponent>();
            while (q.MoveNext(out var uid, out var pda))
            {
                // cartridge programs share the key, so only the newest state counts
                if (pda.PdaOwner == player && ui.TryGetUiState<BoundUserInterfaceState>(uid, PdaUiKey.Key, out var state))
                    return (state as ClientMercAccountSystem.Balance)?.Marks;
            }
            return null;
        }

        await server.WaitAssertion(() =>
        {
            var q = entMan.EntityQueryEnumerator<PdaComponent>();
            while (q.MoveNext(out var uid, out var pda))
            {
                if (pda.PdaOwner == player)
                    entMan.System<Content.Server.PDA.PdaSystem>().UpdatePdaUi(uid, pda);
            }

            Assert.That(merc.TryGetBalance(player, out var balance));
            Assert.That(Shown(), Is.EqualTo(balance), "the pda shows the balance");

            Assert.That(merc.TryGetProfileId(player, out var profile));
            Assert.That(merc.TryDeposit(profile, 100));
            Assert.That(Shown(), Is.EqualTo(balance + 100), "and follows it");
        });
        await pair.CleanReturnAsync();
    }
}
