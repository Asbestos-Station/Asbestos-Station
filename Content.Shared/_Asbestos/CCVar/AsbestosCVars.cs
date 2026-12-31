using Robust.Shared.Configuration;

namespace Content.Shared._Asbestos.CCVar;

/// <summary>
/// Asbestos-Station CVars. Frontier's own CVars stay in <c>NFCCVars</c> (prefix <c>nf14.</c>)
/// </summary>
[CVarDefs]
public sealed class AsbestosCVars
{
    /*
     * Sector
     */

    /// <summary>
    /// whether to generate the mercenary sector beside the station each round
    /// </summary>
    public static readonly CVarDef<bool> SectorEnabled =
        CVarDef.Create("asbestos.sector.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// game map prototype of the sector's main outpost. AsbestosOutpost is the small dock from SandwichStation-HL,
    /// linked to the station by a teleporter, Frontier is Frontier's full outpost, reachable only by ship
    /// </summary>
    public static readonly CVarDef<string> SectorOutpost =
        CVarDef.Create("asbestos.sector.outpost", "AsbestosOutpost", CVar.SERVERONLY);

    /// <summary>
    /// whether Frontier's points of interest (cargo depots, markets, other outposts) are scattered around the sector
    /// off by default: the outpost alone keeps mercenaries close to the station's round
    /// </summary>
    public static readonly CVarDef<bool> SectorPointsOfInterest =
        CVarDef.Create("asbestos.sector.points_of_interest", false, CVar.SERVERONLY);

    /// <summary>
    /// whether the sector has procedurally generated asteroids and wrecks
    /// </summary>
    public static readonly CVarDef<bool> SectorDebris =
        CVarDef.Create("asbestos.sector.debris", true, CVar.SERVERONLY);

    /// <summary>
    /// FTL range of player-owned ships
    /// </summary>
    public static readonly CVarDef<float> SectorShipFtlRange =
        CVarDef.Create("asbestos.sector.ship_ftl_range", 5120f, CVar.SERVERONLY);

    /// <summary>
    /// how many times its value an item costs in a sector vending machine that has no markup of its own
    /// </summary>
    public static readonly CVarDef<float> SectorVendingMarkup =
        CVarDef.Create("asbestos.sector.vending_markup", 5f, CVar.SERVERONLY);

    /*
     * Merc economy
     */

    /// <summary>
    /// merc balance a character starts with the first time their account is created
    /// </summary>
    public static readonly CVarDef<int> MercStartingBalance =
        CVarDef.Create("asbestos.merc.starting_balance", 30000, CVar.SERVERONLY);

    /*
     * Payroll. What each job earns is in the marksPayroll prototype
     */

    /// <summary>whether station crew are paid wages in marks</summary>
    public static readonly CVarDef<bool> PayrollEnabled =
        CVarDef.Create("asbestos.payroll.enabled", true, CVar.SERVERONLY);

    /// <summary>seconds of work per wage. Being dead, disconnected or away from keyboard does not count as work</summary>
    public static readonly CVarDef<float> PayrollInterval =
        CVarDef.Create("asbestos.payroll.interval", 600f, CVar.SERVERONLY);

    /// <summary>multiplies every wage, to tune them all at once</summary>
    public static readonly CVarDef<float> PayrollMultiplier =
        CVarDef.Create("asbestos.payroll.multiplier", 1f, CVar.SERVERONLY);

    /// <summary>
    /// most marks from security tickets that cargo can turn into spesos, per station within any hour. CentComm keeps the
    /// rest. Without it a player with a lot of saved marks could fund a whole station by collecting tickets. 0 = CentComm
    /// keeps everything
    /// </summary>
    public static readonly CVarDef<int> TicketCargoHourlyCap =
        CVarDef.Create("asbestos.tickets.cargo_hourly_cap", 4500, CVar.SERVERONLY);

    /*
     * Exchange terminals (spesos <-> merc credits). Rates are integers to avoid rounding exploits:
     * buying 1 MC costs BuyRate spesos, selling 1 MC pays SellRate spesos. SellRate is clamped to
     * at most BuyRate so a round trip can never make money.
     * Keep both close to 1: goods have similar prices in both economies, so valuing a merc credit much higher
     * than a speso lets players buy goods on the station, sell them in the sector and exchange for a profit.
     */

    public static readonly CVarDef<bool> ExchangeEnabled =
        CVarDef.Create("asbestos.exchange.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>spesos paid per merc credit bought</summary>
    public static readonly CVarDef<int> ExchangeBuyRate =
        CVarDef.Create("asbestos.exchange.buy_rate", 2, CVar.SERVER | CVar.REPLICATED);

    /// <summary>spesos paid out per merc credit sold</summary>
    public static readonly CVarDef<int> ExchangeSellRate =
        CVarDef.Create("asbestos.exchange.sell_rate", 1, CVar.SERVER | CVar.REPLICATED);

    /// <summary>most merc credits one player (all their characters together) may buy per round. 0 = unlimited</summary>
    public static readonly CVarDef<int> ExchangeRoundBuyCap =
        CVarDef.Create("asbestos.exchange.round_buy_cap", 20000, CVar.SERVER | CVar.REPLICATED);

    /// <summary>most merc credits one player (all their characters together) may sell per round. 0 = unlimited</summary>
    public static readonly CVarDef<int> ExchangeRoundSellCap =
        CVarDef.Create("asbestos.exchange.round_sell_cap", 5000, CVar.SERVER | CVar.REPLICATED);

    /*
     * Ship storage
     */

    public static readonly CVarDef<bool> ShipSaveEnabled =
        CVarDef.Create("asbestos.shipsave.enabled", true, CVar.SERVERONLY);

    /// <summary>ships one character can have stored at once</summary>
    public static readonly CVarDef<int> ShipSaveSlots =
        CVarDef.Create("asbestos.shipsave.slots", 2, CVar.SERVERONLY);

    /// <summary>seconds a character has to wait between storing and retrieving</summary>
    public static readonly CVarDef<float> ShipSaveCooldown =
        CVarDef.Create("asbestos.shipsave.cooldown", 60f, CVar.SERVERONLY);

    /// <summary>most entities aboard, including contained ones</summary>
    public static readonly CVarDef<int> ShipSaveMaxEntities =
        CVarDef.Create("asbestos.shipsave.max_entities", 8000, CVar.SERVERONLY);

    public static readonly CVarDef<int> ShipSaveMaxTiles =
        CVarDef.Create("asbestos.shipsave.max_tiles", 3000, CVar.SERVERONLY);

    /// <summary>most the ship and its cargo may be worth together</summary>
    public static readonly CVarDef<int> ShipSaveMaxValue =
        CVarDef.Create("asbestos.shipsave.max_value", 500000, CVar.SERVERONLY);

    /// <summary>
    /// whether a bought or retrieved ship's doors open only for its owner's ID card (see ShipyardSystem.AsbestosLocks)
    /// </summary>
    public static readonly CVarDef<bool> ShipOwnerLock =
        CVarDef.Create("asbestos.shipyard.owner_lock", true, CVar.SERVERONLY);

    /// <summary>most items (anything that can be picked up, wherever it is aboard, a stack counts once) a stored ship may carry
    /// the largest stock ship (Crescent) has about 2500 as bought, ShipyardVesselTest checks every ship fits</summary>
    public static readonly CVarDef<int> ShipSaveMaxItems =
        CVarDef.Create("asbestos.shipsave.max_items", 3500, CVar.SERVERONLY);

    /// <summary>
    /// most building material a stored ship may carry, in sheets: stacks of sheets, ingots and ore count by size, and
    /// what lathes and silos hold counts at 100 units per sheet
    /// </summary>
    public static readonly CVarDef<int> ShipSaveMaxMaterials =
        CVarDef.Create("asbestos.shipsave.max_materials", 3000, CVar.SERVERONLY);

    /// <summary>largest compressed save in bytes</summary>
    public static readonly CVarDef<int> ShipSaveMaxBytes =
        CVarDef.Create("asbestos.shipsave.max_bytes", 4 * 1024 * 1024, CVar.SERVERONLY);

    /// <summary>seconds after dying before a ghost can go back to the lobby, 0 turns the button off</summary>
    public static readonly CVarDef<float> RespawnTime =
        CVarDef.Create("asbestos.respawn_time", 1800f, CVar.SERVER | CVar.REPLICATED);
}
