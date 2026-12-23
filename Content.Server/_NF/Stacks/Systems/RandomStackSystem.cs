using Content.Server._NF.Stacks.Components;
using Content.Server.Stack;
using Robust.Shared.Random;

namespace Content.Server._NF.Stacks.Systems;

public sealed partial class RandomStackSystem : EntitySystem
{
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RandomStackCountComponent, ComponentInit>(OnInit);
    }

    private void OnInit(Entity<RandomStackCountComponent> ent, ref ComponentInit init)
    {
        if (!HasComp<Content.Shared.Stacks.StackComponent>(ent)) // Asbestos: SetCount logs an error without one
            return;

        _stack.SetCount(ent, _random.Next(ent.Comp.Min, ent.Comp.Max + 1));
    }
}
