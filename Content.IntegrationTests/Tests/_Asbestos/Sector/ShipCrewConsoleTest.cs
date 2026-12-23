using System.Linq;
using Content.Client._Asbestos.ShipSave;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Asbestos.ShipSave;
using Content.Shared._Asbestos.ShipSave;
using Content.Shared.StationRecords;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// opens the crew access screen from an owned ship's shuttle console, as a player would
/// </summary>
public sealed class ShipCrewConsoleTest : InteractionTest
{
    [Test]
    public async Task OpensFromShuttleConsole()
    {
        await SpawnTarget("ComputerShuttle");
        var console = SEntMan.GetEntity(Target!.Value);
        var card = await PlaceInHands("PassengerIDCard");

        string VerbText() => Server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("asbestos-crew-verb");

        // A console on a ship nobody owns has no crew screen
        await Server.WaitAssertion(() =>
        {
            var verbs = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(console, SPlayer, typeof(AlternativeVerb));
            Assert.That(verbs.Any(v => v.Text == VerbText()), Is.False);
        });

        await Server.WaitPost(() =>
        {
            var key = new StationRecordKey(3, MapData.Grid);
            SEntMan.EnsureComponent<StationRecordKeyStorageComponent>(SEntMan.GetEntity(card)).Key = key;
            var owner = SEntMan.EnsureComponent<ShipOwnerComponent>(MapData.Grid);
            owner.OwnerKey = key;
            owner.OwnerName = "Test Owner";

            var verb = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(console, SPlayer, typeof(AlternativeVerb))
                .Single(v => v.Text == VerbText());
            verb.Act!();
        });
        await RunTicks(10);

        Assert.That(TryGetBui(ShipCrewUiKey.Key, out var bui), "the crew screen opened");
        Assert.That(bui, Is.TypeOf<ShipCrewBoundUserInterface>());

        // the player is aboard and holds the owner's card
        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.TryGetUiState<ShipCrewBoundUserInterfaceState>(console, ShipCrewUiKey.Key, out var state));
            Assert.That(state!.Owner, Is.EqualTo("Test Owner"));
            Assert.That(state.Locked);
            Assert.That(state.Entries.Single(e => e.Aboard).Owner, "the owner shows as aboard");
        });

        // the owner can open the doors to everyone from the screen
        await SendBui(ShipCrewUiKey.Key, new ShipCrewSetLockedMessage(false));
        await RunTicks(5);
        Assert.That(SEntMan.GetComponent<ShipOwnerComponent>(MapData.Grid).Locked, Is.False);
    }
}
