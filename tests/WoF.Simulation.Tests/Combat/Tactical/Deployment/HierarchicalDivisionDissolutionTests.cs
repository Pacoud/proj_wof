using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class HierarchicalDivisionDissolutionTests
{
    private static void EmptyDivision(Division division)
    {
        foreach (var battalion in division.Battalions)
        {
            foreach (var company in battalion.Companies)
                EngagementBattleTestScenario.Empty(company);
        }
    }

    private static EngagementBattlePreparation Prepare(EngagementBattleTestScenario scenario)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Field, scenario.Battle, out var ready, out _, scenario.Diplomacy));
        return ready!;
    }

    [Fact]
    public void EmptyHierarchicalDivisionOutsideCombatIsDissolvedAndRemovedFromEngine()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8, engine: engine);
        scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));

        // 1. Division stationnée vide, 2. Division en transit vide, 3. Division en ReinforcementWait vidée ensuite.
        var emptyStationed = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Red, menPerCompany: 4, companiesPerBattalion: 1);
        EmptyDivision(emptyStationed);

        var emptyTransit = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Red, menPerCompany: 4, companiesPerBattalion: 1);
        Assert.True(emptyTransit.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 3, FuelPerHour: 0)));
        EmptyDivision(emptyTransit);

        var third = new Country(3, "Vert");
        engine.DeclareWar(third, scenario.Red);
        engine.DeclareWar(third, scenario.Blue);
        var waitingThenEmptied = EngagementBattleTestScenario.Formation(scenario.Border, third, menPerCompany: 4, companiesPerBattalion: 1);
        Assert.True(waitingThenEmptied.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine.AddDivision(emptyStationed);
        engine.AddDivision(emptyTransit);
        engine.AddDivision(waitingThenEmptied);

        // Tick 1 : emptyStationed et emptyTransit sont dissoutes dès le début du tick ;
        // waitingThenEmptied (vivante) entre en ReinforcementWait.
        engine.Tick();

        Assert.Equal(new[] { emptyStationed, emptyTransit }, engine.DissolvedThisTick);
        Assert.DoesNotContain(emptyStationed, engine.Divisions);
        Assert.DoesNotContain(emptyTransit, engine.Divisions);
        Assert.True(emptyStationed.IsDissolved);
        Assert.True(emptyTransit.IsDissolved);
        Assert.Null(emptyStationed.CurrentProvince);
        Assert.Null(emptyTransit.CurrentProvince);
        Assert.Null(emptyTransit.Transit);
        Assert.False(emptyStationed.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        // Une division dissoute ne peut ni être réajoutée au moteur ni être engagée.
        engine.AddDivision(emptyStationed);
        Assert.DoesNotContain(emptyStationed, engine.Divisions);
        emptyStationed.JoinEngagement(scenario.Battle);
        Assert.Null(emptyStationed.CurrentEngagement);
        emptyStationed.Dissolve(); // Idempotent.
        Assert.Throws<InvalidOperationException>(() => scenario.First.Dissolve());

        Assert.True(engine.Engagements.IsWaitingForReinforcement(waitingThenEmptied));

        // Tick 2 : waitingThenEmptied perd tous ses hommes -> attente nettoyée et dissolution.
        EmptyDivision(waitingThenEmptied);
        engine.Tick();

        Assert.True(waitingThenEmptied.IsDissolved);
        Assert.False(engine.Engagements.IsWaitingForReinforcement(waitingThenEmptied));
        Assert.Equal(new[] { waitingThenEmptied }, engine.DissolvedThisTick);
        Assert.DoesNotContain(waitingThenEmptied, engine.Divisions);
        Assert.Same(scenario.Blue, scenario.Province.Controller);

        // Une division ennemie vidée présente sur la province de sortie est dissoute AVANT
        // ProcessEngagements et ne bloque pas la validation de retraite sur ce tick.
        var departurePlan = new MovementPlan(DurationHours: 2, FuelPerHour: 0);
        Assert.True(scenario.System.TryRequestDeparture(
            scenario.Battle, scenario.First, scenario.Border, departurePlan, engine.Divisions));
        var emptyEnemyOnBorder = EngagementBattleTestScenario.Formation(
            scenario.Border, scenario.Blue, menPerCompany: 4, companiesPerBattalion: 1);
        EmptyDivision(emptyEnemyOnBorder);
        engine.AddDivision(emptyEnemyOnBorder);

        engine.Tick();

        Assert.True(emptyEnemyOnBorder.IsDissolved);
        Assert.Contains(emptyEnemyOnBorder, engine.DissolvedThisTick);
        Assert.False(scenario.Battle.IsActive);
        Assert.True(scenario.First.IsRetreating);
        Assert.Same(scenario.Border, scenario.First.Transit?.Destination);
    }

    [Fact]
    public void EmptyHierarchicalDivisionCannotOpenOrReinforceEngagementsDirectly()
    {
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var p = new Province(1, "P", TerrainType.Plains, blue);
        var east = new Province(2, "E", TerrainType.Plains, red);
        p.ConnectTo(east);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(red, blue);
        var system = new EngagementSystem(diplomacy);

        // 1. Province : division hiérarchique vide n'ouvre pas de bataille.
        var emptyRed = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 4, companiesPerBattalion: 1);
        EmptyDivision(emptyRed);
        var blueDiv = EngagementBattleTestScenario.Formation(p, blue, menPerCompany: 8, companiesPerBattalion: 1);
        system.DetectProvinceEngagements(new[] { emptyRed, blueDiv }, currentHour: 1);
        Assert.Empty(system.ActiveEngagements);

        // 2. Transit : croisement avec une division hiérarchique vide n'ouvre pas de rencontre.
        var emptyTransitRed = EngagementBattleTestScenario.Formation(east, red, menPerCompany: 4, companiesPerBattalion: 1);
        var movingBlue = EngagementBattleTestScenario.Formation(p, blue, menPerCompany: 8, companiesPerBattalion: 1);
        Assert.True(emptyTransitRed.TryStartMovement(p, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        Assert.True(movingBlue.TryStartMovement(east, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        emptyTransitRed.AdvanceOneHour();
        movingBlue.AdvanceOneHour();
        EmptyDivision(emptyTransitRed);
        system.DetectTransitEngagements(new[] { emptyTransitRed, movingBlue }, currentHour: 1);
        Assert.Empty(system.ActiveEngagements);

        // 3. Renfort dans une bataille existante : une division hiérarchique vide n'entre pas.
        var livingRed = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 8, companiesPerBattalion: 1);
        system.DetectProvinceEngagements(new[] { livingRed, blueDiv }, currentHour: 1);
        var active = Assert.Single(system.ActiveEngagements);
        system.DetectProvinceEngagements(new[] { livingRed, blueDiv, emptyRed }, currentHour: 2);
        Assert.DoesNotContain(emptyRed, active.Participants);
        Assert.Null(emptyRed.CurrentEngagement);
    }

    [Fact]
    public void DepletedAllyInMultiDivisionTacticalBattleIsExtractedAndDissolvedWhileBattleContinues()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8, engine: engine);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));

        // Renfort allié rouge vivant : la bataille devient 2 vs 1.
        var allyRed = EngagementBattleTestScenario.Formation(scenario.Border, scenario.Red, menPerCompany: 8, companiesPerBattalion: 2);
        engine.AddDivision(allyRed);
        Assert.True(allyRed.TryStartMovement(scenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine.Tick(); // H2 : allyRed est admis dans la bataille tactique.
        Assert.Same(scenario.Battle, allyRed.CurrentEngagement);
        Assert.Equal(2, built.Battle.GetDivisionDeployments(allyRed).Count);

        // Vider complètement First (tout en mettant à jour son exposition tactique).
        foreach (var dep in built.Battle.GetDivisionDeployments(scenario.First).ToArray())
        {
            double depth = built.Battle.PersonnelExposure.Get(dep).ExposedDepthMeters;
            EngagementBattleTestScenario.Empty(dep.Company);
            built.Battle.PersonnelExposure.Set(dep, new TacticalPersonnelExposure(0, 0, 0, depth));
        }

        // H3 : First est extraite et dissoute ; la bataille tactique continue (allyRed vs Second).
        engine.Tick();
        long h3 = engine.Clock.CurrentHour;

        Assert.True(scenario.Battle.IsActive);
        Assert.Equal(h3, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.True(scenario.First.IsDissolved);
        Assert.Null(scenario.First.CurrentEngagement);
        Assert.Null(scenario.First.CurrentProvince);
        Assert.False(scenario.First.IsRetreating);
        Assert.True(scenario.Battle.WasExtractedBeforeEnd(scenario.First));
        Assert.Empty(built.Battle.GetDivisionDeployments(scenario.First));
        Assert.DoesNotContain(scenario.First, engine.Divisions);
        Assert.Equal(new[] { scenario.First }, engine.DissolvedThisTick);

        // H4 : la bataille tactique poursuit son cycle horaire sans erreur sur les unités restantes.
        engine.Tick();
        Assert.True(scenario.Battle.IsActive);
        Assert.Equal(h3 + 1, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
        Assert.Empty(engine.DissolvedThisTick);

        // H5 : rupture de Second -> clôture, vainqueur Rouge, et First figure toujours au BattleReport.
        scenario.Second.LoseOrganization(scenario.Second.Organization);
        engine.Tick();

        Assert.False(scenario.Battle.IsActive);
        Assert.Same(scenario.Red, scenario.Battle.WinnerCountry);
        var report = Assert.Single(engine.Engagements.History.Reports);
        Assert.Contains(report.Participants, p => p.DivisionName == scenario.First.Name);
    }

    [Fact]
    public void HierarchicalDivisionDepletedInLegacyBattleIsDissolvedAndClosesOrContinuesBattle()
    {
        // 1. Bataille Legacy 1 vs 1 : la division hiérarchique vidée est dissoute et clôt la bataille.
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var p = new Province(1, "P", TerrainType.Plains, blue);
        engine.DeclareWar(red, blue);

        var dRed = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 10, companiesPerBattalion: 1);
        var dBlue = EngagementBattleTestScenario.Formation(p, blue, menPerCompany: 10, companiesPerBattalion: 1);
        engine.AddDivision(dRed);
        engine.AddDivision(dBlue);
        engine.Tick(); // Ouverture Legacy.
        var battle = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementCombatMode.LegacyOperational, engine.Engagements.GetCombatMode(battle));

        EmptyDivision(dRed);
        engine.Tick();

        Assert.False(battle.IsActive);
        Assert.Same(blue, battle.WinnerCountry);
        Assert.True(dRed.IsDissolved);
        Assert.Null(dRed.CurrentEngagement);
        Assert.False(dRed.IsRetreating);
        Assert.DoesNotContain(dRed, engine.Divisions);
        Assert.Equal(new[] { dRed }, engine.DissolvedThisTick);

        // 2. Bataille Legacy 2 vs 1 : la division vidée est extraite et dissoute pendant que la bataille continue.
        var engine2 = new SimulationEngine();
        var p2 = new Province(2, "P2", TerrainType.Plains, blue);
        engine2.DeclareWar(red, blue);
        var r1 = EngagementBattleTestScenario.Formation(p2, red, menPerCompany: 10, companiesPerBattalion: 1);
        var r2 = EngagementBattleTestScenario.Formation(p2, red, menPerCompany: 10, companiesPerBattalion: 1);
        var b1 = EngagementBattleTestScenario.Formation(p2, blue, menPerCompany: 10, companiesPerBattalion: 1);
        engine2.AddDivision(r1);
        engine2.AddDivision(r2);
        engine2.AddDivision(b1);
        engine2.Tick();
        var battle2 = Assert.Single(engine2.Engagements.ActiveEngagements);

        EmptyDivision(r1);
        engine2.Tick();

        Assert.True(battle2.IsActive);
        Assert.True(r1.IsDissolved);
        Assert.True(battle2.WasExtractedBeforeEnd(r1));
        Assert.DoesNotContain(r1, engine2.Divisions);
        Assert.Equal(new[] { r1 }, engine2.DissolvedThisTick);

        // 3. Annihilation mutuelle : les deux camps tombent à 0 -> clôture sans vainqueur, deux dissolutions.
        EmptyDivision(r2);
        EmptyDivision(b1);
        engine2.Tick();

        Assert.False(battle2.IsActive);
        Assert.Null(battle2.WinnerCountry);
        Assert.True(r2.IsDissolved);
        Assert.True(b1.IsDissolved);
        Assert.Empty(engine2.Divisions);
        Assert.Equal(new[] { r2, b1 }, engine2.DissolvedThisTick);

        // 4. Appel direct à EngagementSystem.ProcessEngagements (hors SimulationEngine) :
        //    FinalizeDissolvedParticipants dissout directement le participant vidé à la clôture.
        var directDiplomacy = new DiplomacySystem();
        directDiplomacy.DeclareWar(red, blue);
        var directSystem = new EngagementSystem(directDiplomacy);
        var p3 = new Province(3, "P3", TerrainType.Plains, blue);
        var directRed = EngagementBattleTestScenario.Formation(p3, red, menPerCompany: 10, companiesPerBattalion: 1);
        var directBlue = EngagementBattleTestScenario.Formation(p3, blue, menPerCompany: 10, companiesPerBattalion: 1);
        directSystem.DetectProvinceEngagements(new[] { directRed, directBlue }, currentHour: 1);
        var directBattle = Assert.Single(directSystem.ActiveEngagements);
        EmptyDivision(directRed);
        directSystem.ProcessEngagements(currentHour: 2);

        Assert.False(directBattle.IsActive);
        Assert.Same(blue, directBattle.WinnerCountry);
        Assert.True(directRed.IsDissolved);
        Assert.Null(directRed.CurrentProvince);
    }

    [Fact]
    public void PartiallyDepletedHierarchicalAndLegacyDivisionsAreNotDissolved()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var p = new Province(1, "P", TerrainType.Plains, blue);
        engine.DeclareWar(red, blue);

        // Division hiérarchique : compagnie 0 vidée, compagnie 1 garde 1 homme -> vivante.
        var partial = EngagementBattleTestScenario.Formation(p, red, menPerCompany: 1, companiesPerBattalion: 2);
        EngagementBattleTestScenario.Empty(partial.Battalions[0].Companies[0]);

        // Division Legacy à 0 homme : hors périmètre de dissolution hiérarchique -> reste vivante.
        var legacyZero = new Division("LegacyZero", p, 100, 100, country: blue);
        legacyZero.Composition.Manpower.ApplyCasualties(
            new PersonnelCasualtyReport(legacyZero.Composition.Manpower.Current, 0, 0));
        Assert.Equal(0, legacyZero.Composition.Manpower.Current);

        engine.AddDivision(partial);
        engine.AddDivision(legacyZero);

        engine.Tick();

        Assert.False(partial.IsDissolved);
        Assert.False(legacyZero.IsDissolved);
        Assert.Empty(engine.DissolvedThisTick);
        Assert.Equal(2, engine.Divisions.Count);
        Assert.Single(engine.Engagements.ActiveEngagements);
    }
}