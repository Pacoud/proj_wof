using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Client.Prototype;

public static class TacticalDemoScenario
{
    public static TacticalBattleSnapshot CreateSnapshot()
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Allemagne");

        var province = new Province(
            100, "Province de démonstration",
            TerrainType.Hills);

        var french = CreateDivision(
            "21e Division", france, province);

        var german = CreateDivision(
            "15. Infanterie", germany, province);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(france, germany);

        var engagements = new EngagementSystem(diplomacy);

        engagements.DetectProvinceEngagements(
            new[] { french, german },
            currentHour: 1);

        var engagement =
            engagements.ActiveEngagements.Single();

        var battlefield = new TacticalBattlefield();

        var hill = new BattleSector(
            1, "Colline", TerrainType.Hills,
            elevationMeters: 150,
            features: SectorFeature.Entrenchments);

        var forest = new BattleSector(
            2, "Forêt", TerrainType.Forest,
            features: SectorFeature.Woods);

        var village = new BattleSector(
            3, "Village", TerrainType.Urban,
            features: SectorFeature.Buildings);

        var rear = new BattleSector(
            4, "Arrière", TerrainType.Plains,
            features: SectorFeature.Road);

        battlefield.AddSector(hill);
        battlefield.AddSector(forest);
        battlefield.AddSector(village);
        battlefield.AddSector(rear);

        battlefield.Connect(hill, forest, 800);
        battlefield.Connect(hill, village, 1200);
        battlefield.Connect(forest, rear, 600);
        battlefield.Connect(village, rear, 900);

        var battle = new TacticalBattle(
            engagement, battlefield);

        var frenchOrder = new DivisionTacticalOrder(
            french,
            TacticalPosture.Defend,
            hill,
            new[] { forest, village },
            rear,
            reserveBattalions: 1);

        var germanOrder = new DivisionTacticalOrder(
            german,
            TacticalPosture.Attack,
            village,
            new[] { forest, hill },
            rear,
            reserveBattalions: 1);

        TacticalCommandSystem.ApplyPlan(
            TacticalCommandSystem.CreatePlan(
                battle, frenchOrder));

        TacticalCommandSystem.ApplyPlan(
            TacticalCommandSystem.CreatePlan(
                battle, germanOrder));

        return TacticalBattleSnapshotBuilder.Capture(battle);
    }

        internal static ProvincePlaytest CreateProvincePlaytest()
    {
        var engine = new SimulationEngine();
        var azure = new Country(1, "Azur");
        var amber = new Country(2, "Ambre");
        var province = new Province(1, "Plaine de test", TerrainType.Plains, amber);
        var neighbor = new Province(2, "Province voisine", TerrainType.Plains, azure);
        province.ConnectTo(neighbor);

        // La voisine indique le bord d'entrée. Seule la grille du champ est demandée au cache.
        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(province, [new ProvinceNeighborBorder(neighbor.Id, 90, roadLevel: 1)]);
        catalog.SetBorders(neighbor, [new ProvinceNeighborBorder(province.Id, 270, roadLevel: 1)]);

        engine.AddDivision(CreateDivision("Division Azur", azure, province, supplied: true));
        engine.AddDivision(CreateDivision("Division Ambre", amber, province, supplied: true));
        engine.Diplomacy.DeclareWar(azure, amber);
        engine.Engagements.DetectProvinceEngagements(engine.Divisions, engine.Clock.CurrentHour);
        var engagement = engine.Engagements.ActiveEngagements.Single();

        var cache = new ProvinceBattlefieldGridCache(catalog);
        var field = cache.GetOrGenerate(engagement);
        if (!EngagementBattleBuilder.TryBuild(
                field, engagement, out var preparation, out var refusal, engine.Diplomacy))
        {
            throw new InvalidOperationException($"La bataille de test ne peut pas être préparée ({refusal}).");
        }

        var battle = engine.Engagements.AttachPreparedTacticalBattle(preparation, out var gauge);
        return new ProvincePlaytest(engine, battle, gauge);
    }

    internal sealed class ProvincePlaytest
    {
        private readonly SimulationEngine _engine;
        private readonly EngagementBattleBuildResult _battle;
        private readonly TacticalBattlefieldControlGauge _gauge;

        internal ProvincePlaytest(
            SimulationEngine engine, EngagementBattleBuildResult battle, TacticalBattlefieldControlGauge gauge)
        {
            _engine = engine;
            _battle = battle;
            _gauge = gauge;
        }

        internal long Hour => _engine.Clock.CurrentHour;
        internal int CellCount => _battle.Layout.Grid.CellCount;
        internal int AssessedCells => _gauge.TotalWeight;
        internal bool IsActive => _battle.Battle.Engagement.IsActive;

        internal TacticalBattleSnapshot Capture() => TacticalBattleSnapshotBuilder.Capture(_battle.Battle);

        internal void Advance() => _engine.Tick();
    }

    private static Division CreateDivision(
        string name,
        Country country,
        Province province,
        bool supplied = false)
    {
        const int battalionCount = 4;
        const int companiesPerBattalion = 4;
        const int personnelPerCompany = 100;

        var division = new Division(
            name,
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower:
                    battalionCount *
                    companiesPerBattalion *
                    personnelPerCompany,
                infantryEquipment: supplied ? battalionCount * companiesPerBattalion * personnelPerCompany : 0,
                artillery: 0,
                tanks: 0));

        for (int b = 1; b <= battalionCount; b++)
        {
            var battalion = new Battalion(
                b,
                $"Bataillon {b}",
                BattalionType.Infantry);

            for (int c = 1; c <= companiesPerBattalion; c++)
            {
                battalion.AddCompany(new Company(
                    c,
                    $"Compagnie {c}",
                    CompanyType.Infantry,
                    new CompanyComposition(
                        manpower: personnelPerCompany,
                        infantryEquipment: supplied ? personnelPerCompany : 0,
                        ammunition: supplied ? new AmmunitionTotals(smallArms: 1_000) : default)));
            }

            division.AddBattalion(battalion);
        }

        division.EnableHierarchicalResources();

        return division;
    }
}
