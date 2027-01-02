using System.Linq;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Stack;
using Content.Shared.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Asbestos.Economy;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Economy;

/// <summary>
/// the sale consoles must not turn spesos into marks or marks into spesos
/// </summary>
[TestFixture]
public sealed class SaleCurrencyTest
{
    private const int Spesos = 1000;
    private const int Marks = 400;

    /// <summary>total money lying around or in crates, by currency</summary>
    private static int Money(IEntityManager entMan, ProtoId<StackPrototype> type)
    {
        return entMan.AllEntities<StackComponent>().Where(s => s.Comp.StackTypeId == type && !entMan.IsQueuedForDeletion(s)).Sum(s => s.Comp.Count);
    }

    private static EntityUid SpawnMoney(IEntityManager entMan, EntProtoId proto, int amount, EntityCoordinates coords)
    {
        var money = entMan.SpawnAtPosition(proto, coords);
        entMan.System<StackSystem>().SetCount((money, null), amount);
        return money;
    }

    [Test]
    [TestCase("ComputerPalletConsoleNFNormalMarket", false)]
    [TestCase("ComputerPalletConsoleNFNormalMarket", true)]
    [TestCase("ComputerPalletConsoleNFHighMarket", false)] // pays more for goods, but not for money
    [TestCase("ComputerPalletConsoleNFHighMarket", true)]
    [TestCase("ComputerPalletConsole", false)]
    [TestCase("ComputerPalletConsole", true)]
    public async Task OnlyOwnCurrency(string consoleId, bool inCrate)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var storage = entMan.System<EntityStorageSystem>();
        var stations = entMan.System<StationSystem>();
        var pricing = entMan.System<PricingSystem>();
        var map = await pair.CreateTestMap(true, "Plating");
        var cargo = consoleId == "ComputerPalletConsole";

        EntityUid station = default, console = default, seller = default, crate = default;
        double crateValue = 0;
        await server.WaitPost(() =>
        {
            station = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            entMan.AddComponent<StationDataComponent>(station);
            entMan.AddComponent<StationBankAccountComponent>(station);
            stations.AddGridToStation(station, map.Grid);

            console = entMan.SpawnAtPosition(consoleId, map.GridCoords);
            entMan.SpawnAtPosition("CargoPalletSell", map.GridCoords);
            seller = entMan.SpawnAtPosition("MobHuman", map.GridCoords);

            if (inCrate)
            {
                crate = entMan.SpawnAtPosition("CrateGenericSteel", map.GridCoords);
                crateValue = pricing.GetPrice(crate);
            }
        });

        int Accounts() => entMan.GetComponent<StationBankAccountComponent>(station).Accounts.Values.Sum();

        async Task Sell()
        {
            await server.WaitPost(() => entMan.EventBus.RaiseLocalEvent(console,
                new CargoPalletSellMessage { Actor = seller, UiKey = CargoPalletConsoleUiKey.Sale }));
            await server.WaitRunTicks(3);
        }

        var before = 0;
        await server.WaitAssertion(() =>
        {
            var spesos = SpawnMoney(entMan, "SpaceCash", Spesos, map.GridCoords);
            var marks = SpawnMoney(entMan, "MercCash", Marks, map.GridCoords);
            if (inCrate)
            {
                Assert.That(storage.Insert(spesos, crate));
                Assert.That(storage.Insert(marks, crate));
                Assert.That(crateValue, Is.GreaterThan(0));
            }
            before = Accounts();
        });
        await server.WaitRunTicks(3);
        await Sell();

        await server.WaitAssertion(() =>
        {
            if (inCrate)
                Assert.That(entMan.Deleted(crate), "the crate itself is sold");

            if (cargo)
            {
                Assert.That(Accounts() - before, Is.EqualTo(Spesos + crateValue).Within(5), "cargo gets spesos one to one");
                Assert.That(Money(entMan, MercCurrency.SpesoStack), Is.Zero);
                Assert.That(Money(entMan, MercCurrency.Stack), Is.EqualTo(Marks), "the marks are left alone");
            }
            else
            {
                var mod = consoleId.Contains("High") ? 1.25 : 1;
                Assert.That(Money(entMan, MercCurrency.Stack), Is.EqualTo(Marks + crateValue * mod).Within(5), "marks are worth themselves");
                Assert.That(Money(entMan, MercCurrency.SpesoStack), Is.EqualTo(Spesos), "the spesos are left alone");
                Assert.That(Accounts(), Is.EqualTo(before));
            }
        });

        // selling again changes nothing, the rest is the wrong currency or already paid out
        before = Accounts();
        var (spesosLeft, marksLeft) = (Money(entMan, MercCurrency.SpesoStack), Money(entMan, MercCurrency.Stack));
        await Sell();
        await server.WaitAssertion(() =>
        {
            Assert.That(Accounts(), Is.EqualTo(before));
            Assert.That(Money(entMan, MercCurrency.SpesoStack), Is.EqualTo(spesosLeft));
            Assert.That(Money(entMan, MercCurrency.Stack), Is.EqualTo(marksLeft));
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(station);
            foreach (var stack in entMan.AllEntities<StackComponent>().ToList())
            {
                entMan.DeleteEntity(stack);
            }
        });
        await pair.CleanReturnAsync();
    }
}
