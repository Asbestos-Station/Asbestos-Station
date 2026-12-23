using System.Linq;
using Content.Server._Asbestos.Economy;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Administration.Logs;
using Content.Server.Shuttles.Components;
using Content.Shared._Asbestos.ShipSave;
using Content.Shared.Access.Systems;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Asbestos.ShipSave;

/// <summary>
/// the crew access screen on an owned ship's shuttle console: who is aboard, who may open the doors, and whether the
/// doors are locked at all. Anyone at the console can look, only the owner can change it
/// </summary>
public sealed class ShipCrewSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MercAccountSystem _merc = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShuttleConsoleComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<ShuttleConsoleComponent, ShipCrewGrantMessage>(OnGrant);
        SubscribeLocalEvent<ShuttleConsoleComponent, ShipCrewRevokeMessage>(OnRevoke);
        SubscribeLocalEvent<ShuttleConsoleComponent, ShipCrewSetLockedMessage>(OnSetLocked);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // keeps "who's aboard" current while the screen is open
        if (_timing.CurTime < _nextRefresh)
            return;
        _nextRefresh = _timing.CurTime + RefreshInterval;

        var query = EntityQueryEnumerator<ShuttleConsoleComponent, UserInterfaceComponent>();
        while (query.MoveNext(out var uid, out _, out var ui))
        {
            if (_ui.IsUiOpen((uid, ui), ShipCrewUiKey.Key))
                UpdateUi(uid);
        }
    }

    private void OnGetVerbs(Entity<ShuttleConsoleComponent> console, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || GetShip(console) is null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("asbestos-crew-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/lock.svg.192dpi.png")),
            Act = () => Open(console, user),
        });
    }

    private void Open(EntityUid console, EntityUid user)
    {
        if (!TryComp<ActorComponent>(user, out _))
            return;

        if (!_ui.HasUi(console, ShipCrewUiKey.Key))
            _ui.SetUi(console, ShipCrewUiKey.Key, new InterfaceData("ShipCrewBoundUserInterface"));

        _ui.OpenUi(console, ShipCrewUiKey.Key, user);
        UpdateUi(console);
    }

    /// <summary>the owned ship a console is aboard, if any</summary>
    private Entity<ShipOwnerComponent>? GetShip(EntityUid console)
    {
        return Transform(console).GridUid is { } grid && TryComp<ShipOwnerComponent>(grid, out var owner) && owner.OwnerKey != null
            ? (grid, owner)
            : null;
    }

    /// <summary>whether <paramref name="user"/> is the ship's owner: the owning character, or whoever holds the owner's ID</summary>
    private bool IsOwner(EntityUid user, ShipOwnerComponent owner)
    {
        if (owner.ProfileId > 0 && _merc.TryGetProfileId(user, out var profile) && profile == owner.ProfileId)
            return true;

        return owner.OwnerKey is { } key && _access.FindStationRecordKeys(user, out var keys) && keys.Contains(key);
    }

    private bool TryGetEditableShip(EntityUid console, EntityUid user, out Entity<ShipOwnerComponent> ship)
    {
        ship = default;
        if (GetShip(console) is not { } found)
            return false;

        if (!IsOwner(user, found.Comp))
        {
            _popup.PopupEntity(Loc.GetString("asbestos-crew-not-owner"), user, user);
            return false;
        }

        ship = found;
        return true;
    }

    private void OnGrant(Entity<ShuttleConsoleComponent> console, ref ShipCrewGrantMessage args)
    {
        var user = args.Actor;
        if (!TryGetEditableShip(console, user, out var ship))
            return;

        var person = GetEntity(args.Person);
        if (!Exists(person) || Transform(person).GridUid != ship.Owner)
            return;

        if (!_access.FindStationRecordKeys(person, out var keys) || keys.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("asbestos-crew-no-id", ("name", Identity.Name(person, EntityManager))), user, user);
            return;
        }

        var key = keys.First();
        if (key.Equals(ship.Comp.OwnerKey) || ship.Comp.Crew.Values.Any(c => c.Key.Equals(key)))
            return;

        var name = Identity.Name(person, EntityManager);
        ship.Comp.Crew[ship.Comp.NextCrewId++] = new ShipCrewMember(name, key);
        _shipyard.ApplyShipLocks(ship, ship.Comp);
        _popup.PopupEntity(Loc.GetString("asbestos-crew-granted", ("name", name)), user, user);
        _adminLog.Add(LogType.ShipSave, LogImpact.Low,
            $"{ToPrettyString(user):actor} gave {ToPrettyString(person):subject} door access to {ToPrettyString(ship.Owner)}");
        UpdateUi(console);
    }

    private void OnRevoke(Entity<ShuttleConsoleComponent> console, ref ShipCrewRevokeMessage args)
    {
        var user = args.Actor;
        if (!TryGetEditableShip(console, user, out var ship) || !ship.Comp.Crew.Remove(args.CrewId, out var member))
            return;

        _shipyard.ApplyShipLocks(ship, ship.Comp);
        _popup.PopupEntity(Loc.GetString("asbestos-crew-revoked", ("name", member.Name)), user, user);
        _adminLog.Add(LogType.ShipSave, LogImpact.Low,
            $"{ToPrettyString(user):actor} took door access to {ToPrettyString(ship.Owner)} from {member.Name}");
        UpdateUi(console);
    }

    private void OnSetLocked(Entity<ShuttleConsoleComponent> console, ref ShipCrewSetLockedMessage args)
    {
        var user = args.Actor;
        if (!TryGetEditableShip(console, user, out var ship) || ship.Comp.Locked == args.Locked)
            return;

        ship.Comp.Locked = args.Locked;
        _shipyard.ApplyShipLocks(ship, ship.Comp);
        _adminLog.Add(LogType.ShipSave, LogImpact.Low,
            $"{ToPrettyString(user):actor} set the doors of {ToPrettyString(ship.Owner)} to {(args.Locked ? "crew only" : "open")}");
        UpdateUi(console);
    }

    private void UpdateUi(EntityUid console)
    {
        if (GetShip(console) is not { } ship)
            return;

        var owner = ship.Comp;
        var entries = new List<ShipCrewEntry>();
        var aboardCrew = new HashSet<int>();
        var ownerName = string.IsNullOrWhiteSpace(owner.OwnerName) ? Loc.GetString("asbestos-crew-owner-unknown") : owner.OwnerName;

        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship.Owner)
                continue;

            _access.FindStationRecordKeys(uid, out var keys);
            var isOwner = owner.OwnerKey is { } ownerKey && keys.Contains(ownerKey);
            int? crewId = null;
            foreach (var (id, member) in owner.Crew)
            {
                if (keys.Contains(member.Key))
                    crewId = id;
            }
            if (crewId is { } found)
                aboardCrew.Add(found);

            var name = Identity.Name(uid, EntityManager);
            entries.Add(new ShipCrewEntry(GetNetEntity(uid), crewId, name, Aboard: true, Owner: isOwner));
        }

        foreach (var (id, member) in owner.Crew)
        {
            if (!aboardCrew.Contains(id))
                entries.Add(new ShipCrewEntry(null, id, member.Name, Aboard: false, Owner: false));
        }

        var shipName = MetaData(ship.Owner).EntityName;
        _ui.SetUiState(console, ShipCrewUiKey.Key,
            new ShipCrewBoundUserInterfaceState(shipName, ownerName, owner.Locked, entries));
    }
}
