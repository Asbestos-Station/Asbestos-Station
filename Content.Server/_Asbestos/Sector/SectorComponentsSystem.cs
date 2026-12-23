using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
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

    /// <summary>stock entities Frontier took the department access off, so anyone aboard can use them</summary>
    [DataField]
    public HashSet<string> OpenAccess = new();
}

/// <summary>
/// turns stock machines and furniture on the sector's map and on player ships into their Frontier versions
/// (cargo telepads that deliver sector orders, benches that can hide dead drops, and so on)
/// </summary>
public sealed partial class SectorComponentsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AccessReaderSystem _access = default!;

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
        var prototype = _proto.Index(Table);
        var table = prototype.Entities;
        var stack = new Stack<EntityUid>();
        var matches = new List<(EntityUid Uid, ComponentRegistry Components)>();
        var open = new List<EntityUid>();
        stack.Push(root);
        while (stack.TryPop(out var uid))
        {
            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                stack.Push(child);
                if (MetaData(child).EntityPrototype is not { } proto)
                    continue;
                if (table.TryGetValue(proto.ID, out var components))
                    matches.Add((child, components));
                if (prototype.OpenAccess.Contains(proto.ID))
                    open.Add(child);
            }
        }

        foreach (var uid in open)
        {
            if (!TryComp<AccessReaderComponent>(uid, out var reader) || reader.ContainerAccessProvider != null)
                continue;
            _access.TrySetAccesses((uid, reader), new List<ProtoId<AccessLevelPrototype>>());
            _access.ClearAccessKeys((uid, reader));
        }

        foreach (var (uid, components) in matches)
        {
            EntityManager.AddComponents(uid, components, removeExisting: false);
            if (components.ContainsKey("NFCargoTelepad"))
                RemComp<CargoTelepadComponent>(uid); // would serve the station's orders
        }
    }
}
