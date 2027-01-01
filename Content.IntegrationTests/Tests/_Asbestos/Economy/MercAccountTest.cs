using System.Diagnostics;
using Content.Client._Asbestos.Economy;
using Content.Server._Asbestos.Economy;
using Content.Server._NF.Bank;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Content.Shared._NF.Bank.Components;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos.Economy;

/// <summary>
/// merc currency: accounts bind to the spawned character's profile, Frontier's BankSystem API works on top,
/// and every change ends up in the database
/// </summary>
[TestFixture]
public sealed class MercAccountTest
{
    [Test]
    public async Task AccountLoadsAndPersists()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.ResolveDependency<IEntityManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var bank = entMan.System<BankSystem>();
        var merc = entMan.System<MercAccountSystem>();

        var session = pair.Player!;
        var mob = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var profile = (HumanoidCharacterProfile) prefs.GetPreferences(session.UserId).SelectedCharacter;
            entMan.EventBus.RaiseEvent(EventSource.Local,
                new PlayerSpawnCompleteEvent(mob, session, null, false, true, 0, EntityUid.Invalid, profile));
        });

        // the account loads asynchronously from the database
        await PoolManager.WaitUntil(server, () => merc.TryGetProfileId(mob, out _), maxTicks: 600);

        int profileId = 0, start = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(merc.TryGetProfileId(mob, out profileId));
            Assert.That(bank.TryGetBalance(mob, out start));
            Assert.That(entMan.GetComponent<BankAccountComponent>(mob).Balance, Is.EqualTo(start),
                "BankAccountComponent mirrors the account");

            Assert.That(bank.TryBankDeposit(mob, 500));
            Assert.That(bank.TryBankWithdraw(mob, 200));
            Assert.That(bank.TryBankWithdraw(mob, start + 1000), Is.False, "cannot overdraw");
            Assert.That(bank.TryBankDeposit(mob, -5), Is.False, "negative amounts are refused");
            Assert.That(bank.TryBankDeposit(mob, int.MaxValue), Is.False, "overflow is refused");

            Assert.That(bank.TryGetBalance(mob, out var now));
            Assert.That(now, Is.EqualTo(start + 300));
            Assert.That(entMan.GetComponent<BankAccountComponent>(mob).Balance, Is.EqualTo(start + 300));
        });

        // writes are chained and asynchronous, the database must end up at the same balance
        int? stored = null;
        for (var i = 0; i < 100 && stored != start + 300; i++)
        {
            await server.WaitRunTicks(5);
            stored = await db.GetMercBalanceAsync(profileId);
        }
        Assert.That(stored, Is.EqualTo(start + 300), "database balance matches the in-game balance");

        // the database refuses deltas that would go negative, even if a caller bypassed the cache
        Assert.That(await db.TryApplyMercDeltaAsync(profileId, -(start + 301)), Is.False);

        await server.WaitPost(() => entMan.DeleteEntity(mob));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// the lobby shows what every character owns, also before it was ever played
    /// </summary>
    [Test]
    public async Task LobbyShowsBalances()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Fresh = true });
        var server = pair.Server;
        var client = pair.Client;

        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var merc = server.EntMan.System<MercAccountSystem>();
        var accounts = client.EntMan.System<ClientMercAccountSystem>();
        var starting = server.CfgMan.GetCVar(AsbestosCVars.MercStartingBalance);
        var user = pair.Player!.UserId;
        var slot = prefs.GetPreferences(user).SelectedCharacterIndex;

        async Task<bool> Shows(int balance)
        {
            await client.WaitPost(accounts.RequestCharacterBalances);
            // the server makes repeated requests wait in real time, a number of ticks can be over before that
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < TimeSpan.FromSeconds(20))
            {
                await pair.RunTicksSync(5);
                if (accounts.GetCharacterBalance(slot) == balance)
                    return true;

                await Task.Delay(10);
            }

            return false;
        }

        Assert.That(accounts.GetCharacterBalance(slot), Is.Null);
        Assert.That(await Shows(starting));

        // paid while nobody plays the character, the write is still on its way when the client asks
        var profile = await db.GetProfileIdAsync(user, slot);
        Assert.That(profile, Is.Not.Null);
        await db.GetOrCreateMercAccountAsync(profile!.Value, starting);
        await server.WaitPost(() => merc.Deposit(profile.Value, 1234));
        Assert.That(await Shows(starting + 1234));

        await pair.CleanReturnAsync();
    }

    [Test]
    public void ExchangeMathNeverMintsMoney()
    {
        // integer rates: what you get never exceeds what you paid for, and caps are honoured
        Assert.That(SharedMercExchangeSystem.MercForSpesos(99, 10, -1), Is.EqualTo(9));
        Assert.That(SharedMercExchangeSystem.MercForSpesos(5, 10, -1), Is.EqualTo(0));
        Assert.That(SharedMercExchangeSystem.MercForSpesos(1000, 10, 25), Is.EqualTo(25));
        Assert.That(SharedMercExchangeSystem.MercForSpesos(-50, 10, -1), Is.EqualTo(0));
        Assert.That(SharedMercExchangeSystem.SpesosForMerc(10, 8), Is.EqualTo(80));
        Assert.That(SharedMercExchangeSystem.SpesosForMerc(int.MaxValue, 8), Is.Null, "overflow is refused");
        Assert.That(SharedMercExchangeSystem.SpesosForMerc(0, 8), Is.Null);

        // A full round trip at buy 10 / sell 8 loses money
        var merc = SharedMercExchangeSystem.MercForSpesos(10_000, 10, -1);
        Assert.That(SharedMercExchangeSystem.SpesosForMerc(merc, 8), Is.LessThan(10_000));
    }
}
