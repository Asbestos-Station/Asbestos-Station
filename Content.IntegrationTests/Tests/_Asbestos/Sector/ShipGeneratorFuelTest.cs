using Content.Server._Asbestos.Sector;
using Content.Server.Materials;
using Content.Server.Power.Generator;
using Content.Shared.Materials;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Asbestos.Sector;

/// <summary>
/// the anchored generators on ships burn frontier's fuel grade material, and uranium sheets put in turn into it
/// </summary>
[TestFixture]
public sealed class ShipGeneratorFuelTest
{
    [Test]
    public async Task ShipGeneratorTakesSheets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<MaterialStorageSystem>();
            var gen = entMan.SpawnEntity("PortableGeneratorSuperPacmanShuttle", map.GridCoords);
            entMan.System<SectorComponentsSystem>().Apply(map.Grid);

            Assert.That(entMan.GetComponent<SolidFuelGeneratorAdapterComponent>(gen).FuelMaterial.Id, Is.EqualTo("FuelGradeUranium"),
                "it burns the fuel it comes filled with");

            var before = storage.GetMaterialAmount(gen, "FuelGradeUranium");
            var sheets = entMan.SpawnEntity("SheetUranium", map.GridCoords);
            Assert.That(storage.TryInsertMaterialEntity(gen, sheets, gen), "uranium sheets go in");
            Assert.That(storage.GetMaterialAmount(gen, "FuelGradeUranium"), Is.GreaterThan(before), "and become fuel");
            Assert.That(storage.GetMaterialAmount(gen, "Uranium"), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }
}
