using Content.Server.Atmos.Components;
using Content.Server.Interaction;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._Asbestos.Species;

public sealed class ToxicTouchSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedBloodstreamSystem _bloodstream = default!;
    [Dependency] private readonly SharedCombatModeSystem _combatMode = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutionContainer = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Auf BloodstreamComponent statt InteractionPopupComponent subscriben,
        // um Duplicate Subscriptions mit InteractionPopupSystem zu vermeiden.
        SubscribeLocalEvent<BloodstreamComponent, InteractHandEvent>(
            OnInteractHand,
            before: [typeof(InteractionPopupSystem)]);
    }

    private void OnInteractHand(EntityUid uid, BloodstreamComponent _, InteractHandEvent args)
    {
        if (args.Handled || args.User == uid || _combatMode.IsInCombatMode(args.User))
            return;

        if (!HasComp<InteractionPopupComponent>(uid))
            return;

        var userToxic = TryComp<ToxicTouchComponent>(args.User, out var userComp);
        var targetToxic = TryComp<ToxicTouchComponent>(uid, out var targetComp);

        // Nothing happens if arir hugs arir (or neither is toxic)
        if (userToxic == targetToxic)
            return;

        var source = userToxic ? args.User : uid;
        var sourceComp = userToxic ? userComp! : targetComp!;
        var victim = userToxic ? uid : args.User;

        if (_timing.CurTime < sourceComp.NextTouchTime)
            return;

        if (IsSealedInHardsuit(source) || IsSealedInHardsuit(victim))
            return;

        if (!TryComp<BloodstreamComponent>(victim, out var bloodstream))
            return;

        if (!_solutionContainer.TryGetSolution(source, sourceComp.Solution, out var solEnt, out var _))
            return;

        var removed = _solutionContainer.SplitSolution(solEnt.Value, sourceComp.TransferAmount);
        if (removed.Volume <= 0)
            return;

        if (!_bloodstream.TryAddToBloodstream((victim, bloodstream), removed))
            return;

        sourceComp.NextTouchTime = _timing.CurTime + sourceComp.Cooldown;

        var sourceIdentity = Identity.Entity(source, EntityManager);
        var burnKey = userToxic ? sourceComp.HuggedByAriralPopup : sourceComp.HugAriralPopup;
        var burnMsg = Loc.GetString(burnKey, ("target", sourceIdentity));

        _popup.PopupEntity(burnMsg, victim, victim, PopupType.SmallCaution);
    }

    private bool IsSealedInHardsuit(EntityUid uid)
    {
        if (!_inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) ||
            !HasComp<PressureProtectionComponent>(suit))
            return false;

        if (!_inventory.TryGetSlotEntity(uid, "head", out var helmet) ||
            !HasComp<PressureProtectionComponent>(helmet))
            return false;

        return true;
    }
}