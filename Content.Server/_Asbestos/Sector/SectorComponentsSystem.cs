using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Cargo.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Asbestos.Sector;

/// <summary>
/// components Frontier added to stock entities, which this repo only wants in the sector
/// built from what Frontier adds to stock entities
/// </summary>
[Prototype]
public sealed partial class SectorComponentsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<string, ComponentRegistry> Entities = new();
}

/// <summary>
/// turns stock machines and furniture on the sector's map and on player ships into their Frontier versions
/// (cargo telepads that deliver sector orders, benches that can hide dead drops, and so on)
/// </summary>
public sealed partial class SectorComponentsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<SectorComponentsPrototype> Table = "Frontier";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleDeedComponent, ComponentStartup>(OnDeedStartup);
    }

    private void OnDeedStartup(Entity<ShuttleDeedComponent> ent, ref ComponentStartup args)
    {
        // deeds are on ships and on the cards that own them
        if (Transform(ent).GridUid == ent.Owner)
            Apply(ent);
    }

    /// <summary>upgrades everything directly on a map's grids, or on one grid</summary>
    public void Apply(EntityUid root)
    {
        var table = _proto.Index(Table).Entities;
        var stack = new Stack<EntityUid>();
        var matches = new List<(EntityUid Uid, ComponentRegistry Components)>();
        stack.Push(root);
        while (stack.TryPop(out var uid))
        {
            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                stack.Push(child);
                if (MetaData(child).EntityPrototype is { } proto && table.TryGetValue(proto.ID, out var components))
                    matches.Add((child, components));
            }
        }

        foreach (var (uid, components) in matches)
        {
            EntityManager.AddComponents(uid, components, removeExisting: false);
            if (components.ContainsKey("NFCargoTelepad"))
                RemComp<CargoTelepadComponent>(uid); // would serve the station's orders
        }
    }
}
