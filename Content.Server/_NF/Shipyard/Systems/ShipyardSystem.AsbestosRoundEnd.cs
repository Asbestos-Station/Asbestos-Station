using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._Asbestos.ShipSave;
using Content.Server.Database;
using Content.Server.Shuttles.Components;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// Asbestos: nobody loses a ship to the round ending. When the round restarts, every bought ship is stored in its
/// owner's hangar, with the same filter and limits as storing it at a console. People and things that can't be stored
/// stay behind. A ship that can't be stored at all (something forbidden aboard, over the limits, hangar full) is paid
/// out at its resale value instead
/// </summary>
public sealed partial class ShipyardSystem
{
    private sealed record RoundEndShip(int Profile, int? SavedShip, string Vessel, string Name, byte[]? Data,
        int Value, int Count, int Refund, int Round, string? Problem);

    /// <summary>runs on round restart, before the shipyard map and the round's entities are deleted</summary>
    private void StoreShipsAtRoundEnd()
    {
        var saving = _configManager.GetCVar(AsbestosCVars.ShipSaveEnabled);
        var ships = new List<RoundEndShip>();
        MapId? holding = null;

        var query = AllEntityQuery<ShipOwnerComponent, MapGridComponent, ShuttleComponent>();
        while (query.MoveNext(out var ship, out var owner, out var grid, out _))
        {
            if (owner.ProfileId <= 0 || TerminatingOrDeleted(ship))
                continue;

            TryComp<ShuttleDeedComponent>(ship, out var deed);
            if (deed?.PurchasedWithVoucher == true)
                continue; // it was free

            var name = deed != null ? GetFullName(deed) : Name(ship);
            var refund = (int) Math.Min(int.MaxValue, _baseSaleRate * _pricing.AppraiseGrid(ship, LacksPreserveOnSaleComp));

            string? problem = null;
            byte[]? data = null;
            int value = 0, count = 0;
            if (!saving)
                problem = "storage is disabled";
            else
            {
                var (blocked, leave) = FilterShip(ship);
                // the round is over: people aboard simply stay behind instead of stopping the save
                leave.AddRange(blocked.Where(HasComp<MobStateComponent>));
                blocked.RemoveAll(HasComp<MobStateComponent>);
                leave.AddRange(GetChildren(ship).Where(HasComp<GhostComponent>));

                if (blocked.Count > 0)
                    problem = $"forbidden aboard: {string.Join(", ", blocked.Select(b => Name(b)).Distinct().Take(5))}";
                else
                {
                    if (holding == null)
                    {
                        _map.CreateMap(out var holdingId);
                        _map.SetPaused(holdingId, true);
                        holding = holdingId;
                    }

                    foreach (var uid in leave)
                    {
                        if (TerminatingOrDeleted(uid))
                            continue;
                        _container.TryRemoveFromContainer(uid, force: true);
                        if (Transform(uid).Anchored)
                            _transform.Unanchor(uid);
                        _transform.SetCoordinates(uid, new EntityCoordinates(_map.GetMap(holding.Value), Vector2.Zero));
                    }

                    _docking.UndockDocks(ship);
                    problem = CheckLimits((ship, grid), new HashSet<EntityUid>(), out value, out count);
                    if (problem == null && !TrySerializeShip(ship, out data))
                        problem = "could not be written";
                }
            }

            ships.Add(new RoundEndShip(owner.ProfileId, owner.SavedShip, owner.Vessel, name, problem == null ? data : null,
                value, count, refund, _ticker.RoundId, problem));
        }

        // the holding map and everything on it goes with the rest of the round's entities

        // one character's ships one after another, so they don't race for the same hangar slot
        foreach (var group in ships.GroupBy(s => s.Profile))
        {
            _ = FinishRoundEndStore(group.ToList());
        }
    }

    private async Task FinishRoundEndStore(List<RoundEndShip> ships)
    {
        foreach (var ship in ships)
        {
            var problem = ship.Problem;
            try
            {
                if (ship.Data != null)
                {
                    var stored = (await _db.GetStoredShipsAsync(ship.Profile)).Count(s => !s.CheckedOut);
                    if (stored >= _configManager.GetCVar(AsbestosCVars.ShipSaveSlots))
                        problem = "hangar full";
                    else if (await _db.StoreShipAsync(new AsbestosSavedShip
                             {
                                 ProfileId = ship.Profile,
                                 Name = ship.Name,
                                 Vessel = ship.Vessel,
                                 Data = ship.Data,
                                 Value = ship.Value,
                                 EntityCount = ship.Count,
                                 RoundId = ship.Round,
                                 SavedAt = DateTime.UtcNow,
                             }, ship.SavedShip))
                    {
                        _adminLogger.Add(LogType.ShipSave, LogImpact.Low,
                            $"Round end: stored {ship.Name} ({ship.Vessel}, profile {ship.Profile}): {ship.Count} entities worth {ship.Value}");
                        continue;
                    }
                    else
                        problem = "database refused";
                }
            }
            catch (Exception e)
            {
                _sawmill.Error($"Round end: storing {ship.Name} of profile {ship.Profile} failed: {e}");
                problem = "database error";
            }

            _merc.Deposit(ship.Profile, ship.Refund);
            _adminLogger.Add(LogType.ShipSave, LogImpact.Low,
                $"Round end: could not store {ship.Name} ({ship.Vessel}, profile {ship.Profile}): {problem}; refunded {ship.Refund}");
        }
    }
}
