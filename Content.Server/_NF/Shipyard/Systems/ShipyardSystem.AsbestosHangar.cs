using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Content.Server._Asbestos.Economy;
using Content.Server._Asbestos.ShipSave;
using Content.Server._NF.Shipyard.Components;
using Content.Server._NF.Station.Components;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Server.Shuttles.Components;
using Content.Server.StationEvents.Components;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Content.Shared._Asbestos.ShipSave;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._NF.ShuttleRecords;
using Content.Shared.Access.Components;
using Content.Shared.Contraband;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Materials;
using Content.Shared.Mobs.Components;
using Content.Shared.Stacks;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Store.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// Asbestos: the hangar. Characters can store ships with their cargo between rounds
/// </summary>
public sealed partial class ShipyardSystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private MercAccountSystem _merc = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    private static readonly ProtoId<ShipSaveFilterPrototype> SaveFilter = "Default";

    private readonly HashSet<int> _hangarBusy = new();
    private bool _readingStoredShip;
    private readonly Dictionary<int, TimeSpan> _hangarCooldown = new();

    private void InitializeHangar()
    {
        SubscribeLocalEvent<ShipyardConsoleComponent, ShipyardConsoleStoreShipMessage>(OnStoreShip);
        SubscribeLocalEvent<ShipyardConsoleComponent, ShipyardConsoleRetrieveShipMessage>(OnRetrieveShip);
        SubscribeLocalEvent<BeforeEntityReadEvent>(OnBeforeRead, after: [typeof(MapMigrationSystem)]);
    }

    /// <summary>
    /// map migrations also drop things that still exist but shouldn't be on old station maps (e.g. the helmets inside
    /// suits). Stored ships must keep those, only what is really gone gets migrated
    /// </summary>
    private void OnBeforeRead(BeforeEntityReadEvent ev)
    {
        if (!_readingStoredShip)
            return;

        ev.DeletedPrototypes.RemoveWhere(id => _prototypeManager.HasIndex<EntityPrototype>(id));
        foreach (var id in ev.RenamedPrototypes.Keys.Where(id => _prototypeManager.HasIndex<EntityPrototype>(id)).ToList())
        {
            ev.RenamedPrototypes.Remove(id);
        }
    }

    /// <summary>records who a newly bought ship belongs to</summary>
    private void SetShipOwner(EntityUid ship, EntityUid player, string vessel)
    {
        if (!_merc.TryGetProfileId(player, out var profile))
            return;

        var owner = EnsureComp<ShipOwnerComponent>(ship);
        owner.ProfileId = profile;
        owner.Vessel = vessel;
    }

    #region Messages

    private void OnStoreShip(Entity<ShipyardConsoleComponent> console, ref ShipyardConsoleStoreShipMessage args)
    {
        var player = args.Actor;
        RunHangarRequest(console, player, (ShipyardConsoleUiKey) args.UiKey, () => StoreShip(console, player));
    }

    private void OnRetrieveShip(Entity<ShipyardConsoleComponent> console, ref ShipyardConsoleRetrieveShipMessage args)
    {
        var (player, ship) = (args.Actor, args.Ship);
        RunHangarRequest(console, player, (ShipyardConsoleUiKey) args.UiKey, () => RetrieveShip(console, player, ship));
    }

    private async void RunHangarRequest(Entity<ShipyardConsoleComponent> console, EntityUid player, ShipyardConsoleUiKey key,
        Func<Task<(bool Success, string Message)>> request)
    {
        try
        {
            var (success, message) = await request();
            if (Deleted(player) || Deleted(console))
                return;

            ConsolePopup(player, message);
            if (success)
                PlayConfirmSound(player, console, console.Comp);
            else
                PlayDenySound(player, console, console.Comp);

            if (_ui.IsUiOpen(console.Owner, key, player))
                RefreshConsole(console, player, key);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Hangar request by {ToPrettyString(player)} failed: {e}");
        }
    }

    private void RefreshConsole(Entity<ShipyardConsoleComponent> console, EntityUid player, ShipyardConsoleUiKey key)
    {
        SendHangar(console, player, key);

        var card = console.Comp.TargetIdSlot.ContainerSlot?.ContainedEntity;
        TryComp<ShuttleDeedComponent>(card, out var deed);
        var value = deed?.ShuttleUid is { } ship && !Deleted(ship)
            ? CalculateShipResaleValue((console, console.Comp), (int) _pricing.AppraiseGrid(ship, LacksPreserveOnSaleComp))
            : 0;
        _merc.TryGetBalance(player, out var balance);
        RefreshState(console, balance, true, deed != null ? GetFullName(deed) : null, value, card, key,
            HasComp<ShipyardVoucherComponent>(card));
    }

    /// <summary>sends a player their own list of stored ships</summary>
    private async void SendHangar(EntityUid console, EntityUid player, ShipyardConsoleUiKey key)
    {
        if (!_configManager.GetCVar(AsbestosCVars.ShipSaveEnabled) || !_merc.TryGetProfileId(player, out var profile))
            return;

        try
        {
            var ships = await _db.GetStoredShipsAsync(profile);
            if (Deleted(console) || Deleted(player))
                return;

            _ui.ServerSendUiMessage(console, key, new ShipyardConsoleHangarMessage(
                ships.Where(s => !s.CheckedOut).Select(s => new StoredShipInfo(s.Id, s.Name, s.Value)).ToList(),
                _configManager.GetCVar(AsbestosCVars.ShipSaveSlots)), player);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not list the ships of profile {profile}: {e}");
        }
    }

    #endregion

    /// <summary>checks common to both directions. Returns the character's profile id or why not</summary>
    private (int Profile, string? Error) CheckHangarAccess(EntityUid player)
    {
        if (!_configManager.GetCVar(AsbestosCVars.ShipSaveEnabled))
            return (0, Loc.GetString("asbestos-hangar-disabled"));
        if (!_merc.TryGetProfileId(player, out var profile))
            return (0, Loc.GetString("asbestos-hangar-no-account"));
        if (_hangarBusy.Contains(profile))
            return (0, Loc.GetString("asbestos-hangar-busy"));
        if (_hangarCooldown.TryGetValue(profile, out var until) && until > _timing.RealTime)
            return (0, Loc.GetString("asbestos-hangar-cooldown", ("seconds", (int) Math.Ceiling((until - _timing.RealTime).TotalSeconds))));

        return (profile, null);
    }

    private void StartHangarCooldown(int profile)
    {
        _hangarCooldown[profile] = _timing.RealTime + TimeSpan.FromSeconds(_configManager.GetCVar(AsbestosCVars.ShipSaveCooldown));
    }

    #region Store

    /// <summary>puts the ship whose deed is in the console into its owner's hangar</summary>
    public async Task<(bool Success, string Message)> StoreShip(Entity<ShipyardConsoleComponent> console, EntityUid player)
    {
        var (profile, error) = CheckHangarAccess(player);
        if (error != null)
            return (false, error);

        if (console.Comp.TargetIdSlot.ContainerSlot?.ContainedEntity is not { } card
            || !TryComp<ShuttleDeedComponent>(card, out var deed)
            || deed.ShuttleUid is not { } ship
            || !TryComp<ShuttleComponent>(ship, out var shuttle)
            || !TryComp<MapGridComponent>(ship, out var grid))
            return (false, Loc.GetString("shipyard-console-no-deed"));

        if (deed.PurchasedWithVoucher)
            return (false, Loc.GetString("asbestos-hangar-voucher"));

        if (!TryComp<ShipOwnerComponent>(ship, out var owner) || owner.ProfileId != profile)
            return (false, Loc.GetString("asbestos-hangar-not-owner"));

        if (GetConsoleGrid(console) is not { } stationGrid)
            return (false, Loc.GetString("shipyard-console-invalid-station"));

        if (CheckStorable((ship, grid), stationGrid, out _, out _, out _) is { } problem)
            return (false, problem);

        _hangarBusy.Add(profile);
        try
        {
            // ships that are out (or were lost) don't take up a slot
            var stored = (await _db.GetStoredShipsAsync(profile)).Count(s => !s.CheckedOut);
            if (stored >= _configManager.GetCVar(AsbestosCVars.ShipSaveSlots))
                return (false, Loc.GetString("asbestos-hangar-full"));

            // the world moved on while the database answered
            if (Deleted(ship) || Deleted(console) || Deleted(stationGrid))
                return (false, Loc.GetString("asbestos-hangar-failed"));
            if (CheckStorable((ship, grid), stationGrid, out var leave, out var value, out var count) is { } late)
                return (false, late);

            // everything is checked, from here on things move
            foreach (var uid in leave.Concat(GetChildren(ship).Where(HasComp<GhostComponent>)).ToList())
            {
                LeaveAtConsole(uid, console);
            }

            // A save must not remember the dock it was at
            // (and a leftover drive cooldown would stop the fallback dock below)
            RemComp<FTLComponent>(ship);
            _docking.UndockDocks(ship);
            if (!TrySerializeShip(ship, out var data))
            {
                _shuttle.TryFTLDock(ship, shuttle, stationGrid);
                return (false, Loc.GetString("asbestos-hangar-failed"));
            }

            // out of reach until the database has it, so nothing can be taken from a ship that is already saved
            var holding = _map.CreateMap(out var holdingId);
            _map.SetPaused(holdingId, true);
            _transform.SetCoordinates(ship, new EntityCoordinates(holding, Vector2.Zero));

            var name = GetFullName(deed);
            if (!await TryStoreRow(owner, name, data, value, count))
            {
                if (!Deleted(ship) && !Deleted(stationGrid))
                    _shuttle.TryFTLDock(ship, shuttle, stationGrid);
                _map.DeleteMap(holdingId);
                return (false, Loc.GetString("asbestos-hangar-failed"));
            }

            StartHangarCooldown(profile);
            _adminLogger.Add(LogType.ShipSave, LogImpact.Medium,
                $"{ToPrettyString(player):actor} stored {name} ({owner.Vessel}, profile {profile}): {count} entities worth {value}, {leave.Count} left behind, {data.Length} bytes");

            if (!Deleted(ship))
            {
                _shuttleRecordsSystem.TrySetSaleTime(GetNetEntity(ship));
                if (_station.GetOwningStation(ship) is { } shipStation)
                    _station.DeleteStation(shipStation);
            }
            if (!Deleted(card))
                RemComp<ShuttleDeedComponent>(card);
            _map.DeleteMap(holdingId);
            _shuttleRecordsSystem.RefreshStateForAll(true);

            return (true, leave.Count == 0
                ? Loc.GetString("asbestos-hangar-stored", ("ship", name))
                : Loc.GetString("asbestos-hangar-stored-left", ("ship", name), ("count", leave.Count)));
        }
        finally
        {
            _hangarBusy.Remove(profile);
        }
    }

    private async Task<bool> TryStoreRow(ShipOwnerComponent owner, string name, byte[] data, int value, int count)
    {
        try
        {
            return await _db.StoreShipAsync(new AsbestosSavedShip
            {
                ProfileId = owner.ProfileId,
                Name = name,
                Vessel = owner.Vessel,
                Data = data,
                Value = value,
                EntityCount = count,
                RoundId = _ticker.RoundId,
                SavedAt = DateTime.UtcNow,
            }, owner.SavedShip);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Saving {name} of profile {owner.ProfileId} failed: {e}");
            return false;
        }
    }

    /// <summary>why a ship can't be stored right now, or null. Changes nothing</summary>
    private string? CheckStorable(Entity<MapGridComponent> ship, EntityUid stationGrid, out List<EntityUid> leave, out int value, out int count)
    {
        leave = new List<EntityUid>();
        value = count = 0;

        // drive cooldown after a jump keeps the ftl comp around for minutes, only actual travel counts
        if (TryComp<FTLComponent>(ship, out var ftl) && ftl.State != FTLState.Cooldown || !IsDockedTo(ship, stationGrid))
            return Loc.GetString("shipyard-console-sale-not-docked");

        if (FoundOrganics(ship, GetEntityQuery<MobStateComponent>(), GetEntityQuery<TransformComponent>()) is { } organic)
            return Loc.GetString("shipyard-console-sale-organic-aboard", ("name", organic));

        (var blocked, leave) = FilterShip(ship);
        if (blocked.Count > 0)
        {
            var names = blocked.Select(b => Name(b)).Distinct().Take(5);
            return Loc.GetString("asbestos-hangar-blocked", ("items", string.Join(", ", names)));
        }

        return CheckLimits(ship, leave.ToHashSet(), out value, out count);
    }

    private EntityUid? GetConsoleGrid(EntityUid console)
    {
        return _station.GetOwningStation(console) is { } station && TryComp<StationDataComponent>(station, out var data)
            ? _station.GetLargestGrid((station, data))
            : null;
    }

    private bool IsDockedTo(EntityUid ship, EntityUid grid)
    {
        return _docking.GetDocks(ship).Any(d => d.Comp.DockedWith is { } other && Transform(other).GridUid == grid);
    }

    /// <summary>all entities on a grid, including those in containers</summary>
    private List<EntityUid> GetChildren(EntityUid root)
    {
        var all = new List<EntityUid>();
        var stack = new Stack<EntityUid>();
        stack.Push(root);
        while (stack.TryPop(out var uid))
        {
            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                all.Add(child);
                stack.Push(child);
            }
        }

        return all;
    }

    /// <summary>what the filter objects to aboard a ship</summary>
    public (List<EntityUid> Blocked, List<EntityUid> Leave) FilterShip(EntityUid ship)
    {
        var filter = _prototypeManager.Index(SaveFilter);
        var (blocked, leave) = (new List<EntityUid>(), new List<EntityUid>());
        foreach (var uid in GetChildren(ship))
        {
            if (HasComp<GhostComponent>(uid))
                continue;

            if (_whitelist.IsWhitelistPass(filter.Block, uid))
                blocked.Add(uid);
            else if (IsLostWhenSaved(uid, ship))
                leave.Add(uid);
            else if (!Transform(uid).Anchored
                     && (_whitelist.IsWhitelistPass(filter.LeaveBehind, uid)
                         // any pen or PDA can be an uplink, only ones with something on the account matter
                         || TryComp<StoreComponent>(uid, out var store) && store.Balance.Values.Any(v => v > 0)
                         || TryComp<ContrabandComponent>(uid, out var contraband) && filter.LeaveBehindContraband.Contains(contraband.Severity)))
                leave.Add(uid);
        }

        // moving a container takes its contents along
        var all = leave.ToHashSet();
        leave.RemoveAll(uid =>
        {
            for (var parent = Transform(uid).ParentUid; parent.IsValid() && parent != ship; parent = Transform(parent).ParentUid)
            {
                if (all.Contains(parent))
                    return true;
            }

            return false;
        });
        return (blocked, leave);
    }

    /// <summary>vehicles, mechs and the like can't be written to a map file, without this they would silently vanish</summary>
    private bool IsLostWhenSaved(EntityUid uid, EntityUid ship)
    {
        return MetaData(uid).EntityPrototype?.MapSavable == false
               && (HasComp<ItemComponent>(uid) || Transform(uid).ParentUid == ship && HasComp<PhysicsComponent>(uid));
    }

    private string? CheckLimits(Entity<MapGridComponent> ship, HashSet<EntityUid> ignore, out int value, out int count)
    {
        value = (int) Math.Min(int.MaxValue, _pricing.AppraiseGrid(ship, uid => !ignore.Contains(uid)));
        count = GetChildren(ship).Count;

        var maxCount = _configManager.GetCVar(AsbestosCVars.ShipSaveMaxEntities);
        if (count > maxCount)
            return Loc.GetString("asbestos-hangar-too-many-entities", ("count", count), ("max", maxCount));

        var tiles = _map.GetAllTiles(ship, ship.Comp).Count();
        var maxTiles = _configManager.GetCVar(AsbestosCVars.ShipSaveMaxTiles);
        if (tiles > maxTiles)
            return Loc.GetString("asbestos-hangar-too-many-tiles", ("count", tiles), ("max", maxTiles));

        var maxValue = _configManager.GetCVar(AsbestosCVars.ShipSaveMaxValue);
        if (value > maxValue)
            return Loc.GetString("asbestos-hangar-too-valuable", ("value", MercCurrency.Format(value)), ("max", MercCurrency.Format(maxValue)));

        var (items, materials) = CountCargo(ship, ignore);
        var maxItems = _configManager.GetCVar(AsbestosCVars.ShipSaveMaxItems);
        if (items > maxItems)
            return Loc.GetString("asbestos-hangar-too-many-items", ("count", items), ("max", maxItems));

        var maxMaterials = _configManager.GetCVar(AsbestosCVars.ShipSaveMaxMaterials);
        if (materials > maxMaterials)
            return Loc.GetString("asbestos-hangar-too-much-material", ("count", materials), ("max", maxMaterials));

        return null;
    }

    /// <summary>why a ship could not be stored because of its size or cargo, or null. For tests and admins</summary>
    public string? CheckStorageLimits(Entity<MapGridComponent> ship)
    {
        return CheckLimits(ship, new HashSet<EntityUid>(), out _, out _);
    }

    /// <summary>
    /// counts loose items (a stack counts once) and building material in sheets aboard a ship, skipping
    /// <paramref name="ignore"/> and everything inside those
    /// </summary>
    public (int Items, int Materials) CountCargo(EntityUid ship, IReadOnlySet<EntityUid> ignore)
    {
        var items = 0;
        long materials = 0;
        var stack = new Stack<EntityUid>();
        stack.Push(ship);
        while (stack.TryPop(out var uid))
        {
            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (ignore.Contains(child))
                    continue;
                stack.Push(child);

                if (HasComp<ItemComponent>(child))
                    items++;

                if (HasComp<MaterialComponent>(child))
                    materials += TryComp<StackComponent>(child, out var count) ? count.Count : 1;

                if (TryComp<MaterialStorageComponent>(child, out var storage))
                    materials += storage.Storage.Values.Sum(v => (long) v) / MaterialUnitsPerSheet;
            }
        }

        return (items, (int) Math.Min(int.MaxValue, materials));
    }

    /// <summary>units of material in one sheet, as lathes and silos count them</summary>
    private const int MaterialUnitsPerSheet = 100;

    private void LeaveAtConsole(EntityUid uid, EntityUid console)
    {
        _container.TryRemoveFromContainer(uid, force: true);
        if (Transform(uid).Anchored)
            _transform.Unanchor(uid);
        _transform.SetCoordinates(uid, Transform(console).Coordinates);
        _transform.AttachToGridOrMap(uid);
    }

    /// <summary>serializes a ship to compressed map YAML</summary>
    public bool TrySerializeShip(EntityUid ship, out byte[] data)
    {
        data = [];
        foreach (var uid in GetChildren(ship))
        {
            if (TryComp<StoreComponent>(uid, out var store))
                store.StartingMap = null; // a map of this round
        }
        RemoveOutsideLinks(ship);

        using var writer = new StringWriter();
        var options = SerializationOptions.Default with
        {
            // references to things that aren't aboard are dropped instead of dragging those things along
            MissingEntityBehaviour = MissingEntityBehaviour.Ignore,
            ErrorOnOrphan = false,
        };
        if (!_mapLoader.TrySaveGrid(ship, writer, options))
            return false;

        using var buffer = new MemoryStream();
        using (var zip = new GZipStream(buffer, CompressionLevel.Optimal))
        {
            zip.Write(Encoding.UTF8.GetBytes(writer.ToString()));
        }

        data = buffer.ToArray();
        return data.Length <= _configManager.GetCVar(AsbestosCVars.ShipSaveMaxBytes);
    }

    #endregion

    #region Retrieve

    /// <summary>brings a stored ship back and writes its deed to the card in the console</summary>
    public async Task<(bool Success, string Message)> RetrieveShip(Entity<ShipyardConsoleComponent> console, EntityUid player, int id)
    {
        var (profile, error) = CheckHangarAccess(player);
        if (error != null)
            return (false, error);

        if (console.Comp.TargetIdSlot.ContainerSlot?.ContainedEntity is not { } card || !HasComp<IdCardComponent>(card))
            return (false, Loc.GetString("shipyard-console-no-idcard"));
        if (HasComp<ShuttleDeedComponent>(card))
            return (false, Loc.GetString("shipyard-console-already-deeded"));
        if (GetConsoleGrid(console) is not { } stationGrid)
            return (false, Loc.GetString("shipyard-console-invalid-station"));

        _hangarBusy.Add(profile);
        var round = _ticker.RoundId;
        AsbestosSavedShip? row = null;
        var delivered = false;
        try
        {
            row = await _db.CheckOutShipAsync(id, profile, round);
            if (row == null)
                return (false, Loc.GetString("asbestos-hangar-unavailable"));

            // it goes back if the round, console or card is gone by now
            if (_ticker.RoundId != round || Deleted(console) || Deleted(stationGrid)
                || console.Comp.TargetIdSlot.ContainerSlot?.ContainedEntity != card || HasComp<ShuttleDeedComponent>(card))
                return (false, Loc.GetString("asbestos-hangar-retrieve-failed"));

            if (!TryDeserializeShip(row.Data, $"stored ship {row.Id}", out var ship) || !TryComp<ShuttleComponent>(ship, out var shuttle))
                return (false, Loc.GetString("asbestos-hangar-retrieve-failed"));

            // the filter and limits may have changed since it was stored
            var (blocked, leave) = FilterShip(ship.Value);
            foreach (var uid in leave.Concat(blocked))
            {
                if (Deleted(uid))
                    continue;
                _sawmill.Warning($"Removed {ToPrettyString(uid)} from stored ship {row.Id}: no longer allowed");
                Del(uid);
            }
            if (CheckLimits((ship.Value, Comp<MapGridComponent>(ship.Value)), new HashSet<EntityUid>(), out _, out _) is { } limit)
            {
                Del(ship.Value);
                return (false, limit);
            }

            RegisterStoredShip(ship.Value, card, player, row);
            _shuttle.TryFTLDock(ship.Value, shuttle, stationGrid);
            delivered = true;

            StartHangarCooldown(profile);
            _adminLogger.Add(LogType.ShipSave, LogImpact.Medium,
                $"{ToPrettyString(player):actor} retrieved {ToPrettyString(ship.Value)} ({row.Vessel}, save {row.Id}, profile {profile}) worth {row.Value}");
            return (true, Loc.GetString("asbestos-hangar-retrieved", ("ship", row.Name)));
        }
        finally
        {
            _hangarBusy.Remove(profile);
            if (row != null && !delivered && !await _db.SetShipCheckedOutAsync(row.Id, false))
                _sawmill.Error($"Could not put ship {row.Id} back into the hangar; use 'shipsave restore {row.Id}'");
        }
    }

    /// <summary>loads a stored ship onto the shipyard map</summary>
    public bool TryDeserializeShip(byte[] data, string source, [NotNullWhen(true)] out EntityUid? ship)
    {
        ship = null;
        SetupShipyardIfNeeded();
        if (ShipyardMap == null)
            return false;

        _readingStoredShip = true;
        try
        {
            using var zip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            using var reader = new StreamReader(zip, Encoding.UTF8);
            if (!_mapLoader.TryLoadGrid(ShipyardMap.Value, reader, source, out var grid,
                    // it refers to its old station and crew, which are gone
                    DeserializationOptions.Default with { LogInvalidEntities = false }, offset: new Vector2(500f + _shuttleIndex, 1f)))
                return false;

            _shuttleIndex += grid.Value.Comp.LocalAABB.Width + ShuttleSpawnBuffer;
            ship = grid.Value.Owner;

            // links to the round it was stored in
            RemComp<StationMemberComponent>(ship.Value);
            RemComp<ShuttleDeedComponent>(ship.Value);
            RemComp<ShipOwnerComponent>(ship.Value);
            RemComp<LinkedLifecycleGridParentComponent>(ship.Value);
            RemComp<FTLComponent>(ship.Value);
            RestoreConnections(ship.Value);
            return true;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not load {source}: {e}");
            return false;
        }
        finally
        {
            _readingStoredShip = false;
        }
    }

    /// <summary>same bookkeeping as buying a ship: its station, deeds, owner and shuttle record</summary>
    private void RegisterStoredShip(EntityUid ship, EntityUid card, EntityUid player, AsbestosSavedShip row)
    {
        if (_prototypeManager.TryIndex<GameMapPrototype>(row.Vessel, out var map) && map.Stations.TryGetValue(row.Vessel, out var config))
        {
            var station = _station.InitializeNewStation(config, new List<EntityUid> { ship });
            EnsureComp<ExtraShuttleInformationComponent>(station).Vessel = row.Vessel;
            _station.RenameStation(station, row.Name, loud: false);
            _records.Synchronize(station);
        }
        _metaData.SetEntityName(ship, row.Name);

        var ownerName = Name(player).Trim();
        var cardDeed = EnsureComp<ShuttleDeedComponent>(card);
        AssignShuttleDeedProperties((card, cardDeed), ship, row.Name, ownerName, false);
        var shipDeed = EnsureComp<ShuttleDeedComponent>(ship);
        AssignShuttleDeedProperties((ship, shipDeed), ship, row.Name, ownerName, false);

        if (_prototypeManager.TryIndex<VesselPrototype>(row.Vessel, out var vessel))
            EntityManager.AddComponents(ship, vessel.AddComponents);
        EnsureComp<LinkedLifecycleGridParentComponent>(ship);

        var owner = EnsureComp<ShipOwnerComponent>(ship);
        owner.ProfileId = row.ProfileId;
        owner.Vessel = row.Vessel;
        owner.SavedShip = row.Id;

        // the locks still name last round's ID, key them to the card it was retrieved with
        LockShipToOwner(ship, card);

        _shuttleRecordsSystem.AddRecord(new ShuttleRecord(
            name: shipDeed.ShuttleName ?? "",
            suffix: shipDeed.ShuttleNameSuffix ?? "",
            ownerName: ownerName,
            entityUid: GetNetEntity(ship),
            purchasedWithVoucher: false,
            purchasePrice: (uint) (vessel?.Price ?? row.Value),
            vesselPrototypeId: row.Vessel));
    }

    #endregion
}
