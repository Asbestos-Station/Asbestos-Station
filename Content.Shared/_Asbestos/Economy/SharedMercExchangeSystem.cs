using Content.Shared.Containers.ItemSlots;

namespace Content.Shared._Asbestos.Economy;

public abstract class SharedMercExchangeSystem : EntitySystem
{
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MercExchangeComponent, ComponentInit>(OnComponentInit);
        SubscribeLocalEvent<MercExchangeComponent, ComponentRemove>(OnComponentRemove);
    }

    private void OnComponentInit(Entity<MercExchangeComponent> ent, ref ComponentInit args)
    {
        _itemSlots.AddItemSlot(ent, MercExchangeComponent.SpesoSlotId, ent.Comp.SpesoSlot);
    }

    private void OnComponentRemove(Entity<MercExchangeComponent> ent, ref ComponentRemove args)
    {
        _itemSlots.RemoveItemSlot(ent, ent.Comp.SpesoSlot);
    }

    /// <summary>
    /// merc credits bought for <paramref name="spesos"/> at <paramref name="buyRate"/>, limited by the remaining cap
    /// (-1 = unlimited). Shared so the client can preview exactly what the server will do
    /// </summary>
    public static int MercForSpesos(int spesos, int buyRate, int buyRemaining)
    {
        if (spesos <= 0 || buyRate <= 0)
            return 0;

        var merc = spesos / buyRate;
        return buyRemaining < 0 ? merc : Math.Min(merc, buyRemaining);
    }

    /// <summary>spesos paid out for selling <paramref name="merc"/>, null if it would overflow</summary>
    public static int? SpesosForMerc(int merc, int sellRate)
    {
        var spesos = (long) merc * sellRate;
        return spesos is > 0 and <= int.MaxValue ? (int) spesos : null;
    }
}
