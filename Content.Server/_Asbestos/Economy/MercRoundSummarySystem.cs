using System.Linq;
using Content.Server.GameTicking;
using Content.Shared._Asbestos.Economy;
using Content.Shared.GameTicking;

namespace Content.Server._Asbestos.Economy;

/// <summary>
/// adds each mercenary's profit or loss to the round-end summary
/// </summary>
public sealed partial class MercRoundSummarySystem : EntitySystem
{
    private readonly Dictionary<int, (string Name, int Start, int Current)> _balances = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MercAccountComponent, MercAccountUpdatedEvent>(OnAccountUpdated);
        SubscribeLocalEvent<MarksWagePaidEvent>(OnWagePaid);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndText);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _balances.Clear());
    }

    private void OnAccountUpdated(Entity<MercAccountComponent> ent, ref MercAccountUpdatedEvent args)
    {
        // the first update is the account loading, which gives the starting balance
        var start = _balances.TryGetValue(ent.Comp.ProfileId, out var known) ? known.Start : args.Balance;
        _balances[ent.Comp.ProfileId] = (Name(ent), start, args.Balance);
    }

    /// <summary>wages are not a mercenary's profit, without this the summary would list the whole crew</summary>
    private void OnWagePaid(ref MarksWagePaidEvent args)
    {
        if (_balances.TryGetValue(args.ProfileId, out var known))
            _balances[args.ProfileId] = (known.Name, known.Start + args.Amount, known.Current);
    }

    private void OnRoundEndText(RoundEndTextAppendEvent ev)
    {
        var changed = _balances.Values
            .Where(b => b.Current != b.Start)
            .OrderByDescending(b => (long) b.Current - b.Start)
            .ToList();
        if (changed.Count == 0)
            return;

        ev.AddLine(Loc.GetString("asbestos-merc-summary-header"));
        foreach (var (name, start, current) in changed)
        {
            var profit = (long) current - start;
            ev.AddLine(Loc.GetString(profit > 0 ? "asbestos-merc-summary-profit" : "asbestos-merc-summary-loss",
                ("name", name),
                ("amount", MercCurrency.Format((int) Math.Min(Math.Abs(profit), int.MaxValue)))));
        }
    }
}
