using Content.Shared._Asbestos.Economy;
using Content.Shared.Cargo.Components;
using Content.Shared.Stacks;

namespace Content.Server._Asbestos.Economy;

/// <summary>
/// keeps spesos and marks apart at the sale consoles. Each console only deals in its own currency, the other one is
/// neither appraised nor sold, so that nobody can turn round money into permanent money or the other way around
/// </summary>
public sealed partial class SaleCurrencySystem : EntitySystem
{
    [Dependency] private EntityQuery<CashComponent> _spesoQuery;
    [Dependency] private EntityQuery<MercCashComponent> _marksQuery;
    [Dependency] private EntityQuery<StackComponent> _stackQuery;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>for <see cref="Cargo.Systems.PricingSystem.GetPrice"/>, spesos are worth nothing, also inside of things</summary>
    public double IgnoreSpesos(EntityUid uid, double price)
    {
        return _spesoQuery.HasComp(uid) ? 0 : price;
    }

    /// <summary>how many marks this is or has inside</summary>
    public double CountMarks(EntityUid uid)
    {
        double marks = 0;
        if (_marksQuery.HasComp(uid))
            marks += _stackQuery.CompOrNull(uid)?.Count ?? 1;

        var children = _xformQuery.GetComponent(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            marks += CountMarks(child);
        }

        return marks;
    }

    /// <summary>takes all spesos out of something that is about to be sold and leaves them on the pallet</summary>
    public void DropSpesos(EntityUid sold) => Drop(sold, _spesoQuery);

    /// <inheritdoc cref="DropSpesos"/>
    public void DropMarks(EntityUid sold) => Drop(sold, _marksQuery);

    private void Drop<T>(EntityUid sold, EntityQuery<T> query) where T : IComponent
    {
        var money = new List<EntityUid>();
        Find(sold, query, money);

        foreach (var uid in money)
        {
            _transform.DropNextTo(uid, sold);
        }
    }

    private void Find<T>(EntityUid uid, EntityQuery<T> query, List<EntityUid> found) where T : IComponent
    {
        var children = _xformQuery.GetComponent(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (query.HasComp(child))
                found.Add(child);
            else
                Find(child, query, found);
        }
    }
}
