using System.Linq;
using Content.Goobstation.Shared.Security.Tickets;
using Content.Server._Asbestos.Economy;
using Content.Server._NF.Bank;
using Content.Server.Afk;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._Asbestos.CCVar;
using Content.Shared._Asbestos.Economy;
using Content.Shared._Asbestos.Sector;
using Content.Shared.Cargo.Components;
using Content.Shared.CCVar;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Asbestos.Economy;

/// <summary>
/// station crew are paid in marks for the time they work, passengers and mercenaries are not, and a security ticket
/// takes marks from whoever pays it and puts them into the station's pool
/// </summary>
[TestFixture]
public sealed class MarksPayrollTest
{
    [Test]
    public async Task WagesAndTickets()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = false, Connected = true, InLobby = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ticker = entMan.System<GameTicker>();
        var minds = entMan.System<SharedMindSystem>();
        var roles = entMan.System<SharedRoleSystem>();
        var payroll = entMan.System<MarksPayrollSystem>();
        var merc = entMan.System<MercAccountSystem>();
        var bank = entMan.System<BankSystem>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.AfkTime, 100000f);
            cfg.SetCVar(AsbestosCVars.PayrollInterval, 60f);
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await pair.RunTicksSync(30);
        var body = pair.Player!.AttachedEntity!.Value;
        await PoolManager.WaitUntil(server, () => merc.TryGetProfileId(body, out _), maxTicks: 600);

        void SetJob(string job)
        {
            Assert.That(minds.TryGetMind(body, out var mindId, out var mind));
            roles.MindRemoveRole<JobRoleComponent>(mindId);
            roles.MindAddJobRole(mindId, mind, true, job);
        }

        // passengers and mercenaries work for free
        var start = 0;
        await server.WaitAssertion(() =>
        {
            entMan.System<SharedGodmodeSystem>().EnableGodmode(body); // the test station has no air
            Assert.That(payroll.GetWage("Passenger"), Is.Zero);
            Assert.That(payroll.GetWage("Mercenary"), Is.Zero);
            Assert.That(payroll.GetWage("StationEngineer"), Is.GreaterThan(0));
            SetJob("Passenger");
            Assert.That(bank.TryGetBalance(body, out start));
        });
        await pair.RunSeconds(70);
        await server.WaitAssertion(() =>
        {
            Assert.That(bank.TryGetBalance(body, out var balance));
            Assert.That(balance, Is.EqualTo(start), "passengers are not paid");
            Assert.That(entMan.System<MobStateSystem>().IsAlive(body), "the dead are not paid");
            Assert.That(server.ResolveDependency<IAfkManager>().IsAfk(pair.Player!), Is.False, "the idle are not paid");
            SetJob("StationEngineer");
        });

        // one interval of work, one wage
        await pair.RunSeconds(70);
        var paid = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(bank.TryGetBalance(body, out paid));
            Assert.That(paid, Is.EqualTo(start + payroll.GetWage("StationEngineer")), "paid once");
            cfg.SetCVar(AsbestosCVars.PayrollEnabled, false);
        });

        // a ticket is paid from the same account, into the station's pool
        await server.WaitAssertion(() =>
        {
            var station = entMan.System<StationSystem>().GetStations().First();
            entMan.EnsureComponent<StationBankAccountComponent>(station);
            var tickets = entMan.EnsureComponent<StationTicketsComponent>(station);
            var coords = entMan.GetComponent<TransformComponent>(body).Coordinates;
            var slots = entMan.System<ItemSlotsSystem>();

            void Pay(int number, int fine)
            {
                tickets.Tickets[number] = new SecurityTicket { Number = number, Name = "Test", Crime = "Trespass", Fine = fine, Deadline = TimeSpan.MaxValue };
                var console = entMan.SpawnEntity("ComputerTicketConsole", coords);
                var ticket = entMan.SpawnEntity("SecurityTicket", coords);
                var comp = entMan.EnsureComponent<TicketComponent>(ticket);
                comp.Number = number;
                comp.Station = station;

                Assert.That(slots.TryGetSlot(console, "ticket_slot", out var slot));
                Assert.That(slots.TryInsert(console, slot!, ticket, null));
                entMan.EventBus.RaiseLocalEvent(console, (object) new TicketConsolePayMessage { Actor = body }, true);
                Assert.That(tickets.Tickets[number].Status, Is.EqualTo(TicketStatus.Paid));
            }

            int Pool() => entMan.TryGetComponent<StationMarksPoolComponent>(station, out var pool) ? pool.Marks : 0;

            cfg.SetCVar(AsbestosCVars.TicketCargoHourlyCap, 1000);
            var before = Pool();
            Pay(1, 150);
            Assert.That(bank.TryGetBalance(body, out var balance));
            Assert.That(balance, Is.EqualTo(paid - 150));
            Assert.That(Pool(), Is.EqualTo(before + 150));

            // cargo gets no more than the hourly cap, however much is paid
            Pay(2, 5000);
            Pay(3, 5000);
            Assert.That(bank.TryGetBalance(body, out balance));
            Assert.That(balance, Is.EqualTo(paid - 10150), "the payer pays all of it");
            Assert.That(Pool(), Is.EqualTo(before + 1000), "CentComm keeps what is over the cap");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>every job the payroll names exists and wages stay small next to the cheapest ship</summary>
    [Test]
    public async Task WagesStaySmall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var payroll = proto.Index(MarksPayrollSystem.Payroll);
            foreach (var (job, wage) in payroll.Wages)
            {
                Assert.That(proto.HasIndex(job), $"{job} is not a job");
                Assert.That(wage, Is.InRange(1, 400), $"{job} earns too much, a two hour shift is 12 wages and the cheapest ship costs 8000");
            }
        });

        await pair.CleanReturnAsync();
    }
}
