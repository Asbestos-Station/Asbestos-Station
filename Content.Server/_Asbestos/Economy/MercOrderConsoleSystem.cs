using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Components;
using Content.Shared._Asbestos.Economy;
using Content.Shared.Cargo;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Database;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Economy;

public sealed class MercOrderConsoleSystem : EntitySystem
{
    [Dependency] private readonly MercAccountSystem _merc = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IAdminLogManager _adminLogger = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MercOrderConsoleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<MercOrderConsoleComponent, CargoConsoleAddOrderMessage>(OnAddOrder);
    }

    private void OnUiOpened(Entity<MercOrderConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!TryComp<CargoOrderConsoleComponent>(ent, out var cargo))
            return;

        var products = _proto.EnumeratePrototypes<CargoProductPrototype>()
            .Where(p => cargo.AllowedGroups.Contains(p.Group))
            .Select(p => (ProtoId<CargoProductPrototype>) p.ID)
            .ToList();

        _ui.SetUiState(ent.Owner,
            CargoConsoleUiKey.Orders,
            new CargoConsoleInterfaceState(
                MetaData(ent).EntityName,
                0,
                20,
                GetNetEntity(ent.Owner),
                new List<CargoOrderData>(),
                products));
    }

    private void OnAddOrder(Entity<MercOrderConsoleComponent> ent, ref CargoConsoleAddOrderMessage args)
    {
        if (!ent.Comp.InstantOrder)
            return;

        if (args.Actor is not { Valid: true } player || args.Amount <= 0)
            return;

        if (!TryComp<CargoOrderConsoleComponent>(ent, out var cargo))
            return;

        if (!_proto.TryIndex<CargoProductPrototype>(args.CargoProductId, out var product) ||
            !cargo.AllowedGroups.Contains(product.Group))
        {
            return;
        }

        if (!_proto.HasIndex<EntityPrototype>(product.Product))
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-invalid-product"), player);
            PlayDeny(ent, cargo);
            return;
        }

        var cost = product.Cost * args.Amount;
        if (!_merc.TryGetProfileId(player, out var profileId) ||
            !_merc.TryGetBalance(profileId, out var balance) ||
            balance < cost)
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-insufficient-funds", ("cost", MercCurrency.Format(cost))), player);
            PlayDeny(ent, cargo);
            return;
        }

        var freePallets = GetFreeBuyPallets(ent);
        if (freePallets.Count < args.Amount)
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-unfulfilled"), player);
            PlayDeny(ent, cargo);
            return;
        }

        if (!_merc.TryWithdraw(profileId, cost))
        {
            PlayDeny(ent, cargo);
            return;
        }

        _random.Shuffle(freePallets);
        for (var i = 0; i < args.Amount; i++)
        {
            var coords = Transform(freePallets[i]).Coordinates;
            var spawned = Spawn(product.Product, coords);
            _transform.Unanchor(spawned, Transform(spawned));
        }

        _audio.PlayPvs(ent.Comp.ApproveSound, ent);
        _adminLogger.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(player):user} ordered {args.Amount}x {product.ID} for {MercCurrency.Format(cost)} at {ToPrettyString(ent)}");
    }

    private List<EntityUid> GetFreeBuyPallets(Entity<MercOrderConsoleComponent> console)
    {
        var result = new List<EntityUid>();
        var consoleXform = Transform(console);
        if (consoleXform.GridUid is not { } gridUid)
            return result;

        var query = EntityQueryEnumerator<CargoPalletComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var pallet, out var xform))
        {
            if (xform.GridUid != gridUid || !xform.Anchored)
                continue;

            if ((pallet.PalletType & BuySellType.Buy) == 0)
                continue;

            if ((xform.LocalPosition - consoleXform.LocalPosition).Length() > console.Comp.PalletDistance)
                continue;

            // Check if there is a dynamic ent on the pellet (like a chest)
            if (_lookup.GetEntitiesIntersecting(uid, LookupFlags.Dynamic).Count > 0)
                continue;

            result.Add(uid);
        }

        return result;
    }

    private void PlayDeny(Entity<MercOrderConsoleComponent> ent, CargoOrderConsoleComponent cargo)
    {
        if (_timing.CurTime < ent.Comp.NextDenySoundTime)
            return;

        ent.Comp.NextDenySoundTime = _timing.CurTime + cargo.DenySoundDelay;
        _audio.PlayPvs(_audio.ResolveSound(cargo.ErrorSound), ent);
    }
}