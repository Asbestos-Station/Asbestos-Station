using System.Linq;
using Content.Server._NF.Power.Generator;
using Content.Server.Materials;
using Content.Server.Power.Generator;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Materials;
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
    [Dependency] private MaterialStorageSystem _materialStorage = default!;

    private static readonly ProtoId<SectorComponentsPrototype> Table = "Frontier";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleDeedComponent, ComponentStartup>(OnDeedStartup);
        SubscribeLocalEvent<FuelGradeAdapterComponent, GetMaterialWhitelistEvent>(OnFuelWhitelist);
    }

    // the adapter swaps what goes in for fuel grade material, so the generator has to take both
    private void OnFuelWhitelist(Entity<FuelGradeAdapterComponent> ent, ref GetMaterialWhitelistEvent args)
    {
        if (TryComp<MaterialStorageComponent>(ent, out var storage) && storage.MaterialWhiteList != null)
            args.Whitelist.AddRange(storage.MaterialWhiteList);
        foreach (var conversion in ent.Comp.Conversions)
        {
            args.Whitelist.Add(conversion.Input);
            args.Whitelist.Add(conversion.Output);
        }

        var distinct = args.Whitelist.Distinct().ToList();
        args.Whitelist.Clear();
        args.Whitelist.AddRange(distinct);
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
                // variants like the anchored ship generators get what their stock parent gets
                if (_proto.EnumerateParents(proto, includeSelf: true).Select(p => table.GetValueOrDefault(p.ID)).FirstOrDefault(c => c != null) is { } components)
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

            // it should burn what the adapter makes, not the raw sheets
            if (TryComp<FuelGradeAdapterComponent>(uid, out var fuel) && fuel.Conversions.Count > 0
                && TryComp<SolidFuelGeneratorAdapterComponent>(uid, out var generator))
            {
                generator.FuelMaterial = fuel.Conversions[0].Output;
                _materialStorage.UpdateMaterialWhitelist(uid);
            }
        }
    }
}
