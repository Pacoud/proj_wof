using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class SingleProvinceBattleCoherenceTests
{
    private sealed record ThreeProvinceSetup(
        SimulationEngine Engine,
        Country Red,
        Country Blue,
        Province Province,
        Province BorderA,
        Province BorderB,
        ProvinceBattlefieldGridCache Cache);

    private static ThreeProvinceSetup CreateThreeProvinceSetup()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var borderA = new Province(2, "Est", TerrainType.Plains, red);
        var borderB = new Province(3, "Ouest", TerrainType.Plains, red);
        province.ConnectTo(borderA);
        province.ConnectTo(borderB);

        var catalog = new ProvinceTerrainCatalog(20261218);
        catalog.SetBorders(province, new[]
        {
            new ProvinceNeighborBorder(borderA.Id, 90, 1),
            new ProvinceNeighborBorder(borderB.Id, 270, 1)
        });
        catalog.SetBorders(borderA, new[] { new ProvinceNeighborBorder(province.Id, 270, 1) });
        catalog.SetBorders(borderB, new[] { new ProvinceNeighborBorder(province.Id, 90, 1) });
        var cache = new ProvinceBattlefieldGridCache(catalog);

        engine.DeclareWar(red, blue);
        return new ThreeProvinceSetup(engine, red, blue, province, borderA, borderB, cache);
    }

    private static Engagement StartMeetingInProvince(
        SimulationEngine engine,
        Province border,
        Province province,
        Division fromBorder,
        Division fromProvince)
    {
        engine.AddDivision(fromBorder);
        engine.AddDivision(fromProvince);
        engine.Clock.AdvanceOneHour();

        // fromBorder part de border (4h) avec 2h d'avance (0,50 -> 0,75 depuis border = 0,25 depuis province) ;
        // fromProvince part de province (4h) (0,00 -> 0,25 depuis province).
        // Le croisement a lieu strictement dans la moitié appartenant à province (0,25 < 0,50).
        var march4 = new MovementPlan(DurationHours: 4, FuelPerHour: 0);
        Assert.True(fromBorder.TryStartMovement(province, march4));
        fromBorder.AdvanceOneHour();
        fromBorder.AdvanceOneHour();

        Assert.True(fromProvince.TryStartMovement(border, march4));
        fromBorder.AdvanceOneHour();
        fromProvince.AdvanceOneHour();

        engine.Engagements.DetectTransitEngagements(new[] { fromBorder, fromProvince }, currentHour: 1);
        var battle = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.MeetingEngagement, battle.Type);
        Assert.Same(province, battle.BattlefieldProvince);
        return battle;
    }

    private static EngagementBattleBuildResult AttachPrepared(
        ThreeProvinceSetup setup,
        Engagement engagement,
        TacticalReactionMovementProfile? movement = null)
    {
        var field = setup.Cache.GetOrGenerate(engagement);
        Assert.True(
            EngagementBattleBuilder.TryBuild(
                field, engagement, out var preparation, out var refusal, setup.Engine.Diplomacy),
            $"Preparation refused: {refusal}");
        return setup.Engine.Engagements.AttachPreparedTacticalBattle(preparation!, movement);
    }

    private static TacticalHourlyCombatOrchestrator OrchestratorOf(EngagementSystem system, Engagement engagement)
    {
        Assert.True(system.TryGetHourlyRegistration(engagement, out var registration));
        return registration!.Orchestrator;
    }

    private static void Relocate(EngagementBattleBuildResult built, CompanyDeployment unit, BattleSector target)
    {
        unit.ApplyMovementArrival(target, unit.Role, isInTransit: false);
        built.Map.RelocateCompany(unit, target, built.Layout.GetCellCenter(target));
    }

    private static void MoveReserveToFront(EngagementBattleBuildResult built, Battalion battalion)
    {
        var units = built.Battle.GetBattalionDeployments(battalion);
        var frontSector = units.First(u => u.Role == CompanyDeploymentRole.FrontLine).Sector;
        foreach (var unit in units.Where(u => u.Role == CompanyDeploymentRole.Reserve))
        {
            Relocate(built, unit, frontSector);
            unit.ApplyMovementArrival(frontSector, CompanyDeploymentRole.FrontLine);
        }
    }

    private static void ExhaustBattalionUntilCompleted(
        SimulationEngine engine,
        TacticalBattle battle,
        TacticalHourlyCombatOrchestrator orchestrator,
        Battalion battalion)
    {
        var units = battle.GetBattalionDeployments(battalion);
        for (int i = 0; i < 40 && orchestrator.GetBattalionWithdrawalStatus(battalion) != TacticalBattalionWithdrawalStatus.Completed; i++)
        {
            if (orchestrator.GetBattalionWithdrawalStatus(battalion) != TacticalBattalionWithdrawalStatus.Withdrawing)
            {
                foreach (var u in units) u.Company.Cohesion = 10.0;
            }
            engine.Tick();
        }

        Assert.Equal(TacticalBattalionWithdrawalStatus.Completed,
            orchestrator.GetBattalionWithdrawalStatus(battalion));
    }

    [Fact]
    public void TransitContactOnProvinceSideJoinsActiveProvinceBattleWithoutCreatingSecondEngagement()
    {
        var s = CreateThreeProvinceSetup();

        // Préparer une division Bleue déjà sortie de Province avant la bataille,
        // encore dans la moitié côté Province sur la liaison Province -> BorderB (progress = 1/6).
        var outgoingBlue1 = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        s.Engine.AddDivision(outgoingBlue1);
        Assert.True(outgoingBlue1.TryStartMovement(s.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));

        // Ouvrir un ProvinceBattle tactique dans Province avec 2 divisions Red (entrées par BorderA) vs 1 Blue.
        var extractedRed = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 60, companiesPerBattalion: 1);
        var allyRed = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 60, companiesPerBattalion: 1);
        var defenderBlue = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 100, companiesPerBattalion: 4);
        s.Engine.AddDivision(extractedRed);
        s.Engine.AddDivision(allyRed);
        s.Engine.AddDivision(defenderBlue);

        Assert.True(extractedRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        Assert.True(allyRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        s.Engine.Tick();

        var battle = Assert.Single(s.Engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(s.Province, battle.BattlefieldProvince);
        Assert.True(s.Engine.Engagements.TryGetActiveBattlefieldEngagement(s.Province, out var indexed));
        Assert.Same(battle, indexed);

        var built = AttachPrepared(s, battle);

        // Extraire extractedRed vers BorderA pendant que la bataille continue.
        Assert.True(outgoingBlue1.StopMovement());
        Assert.True(s.Engine.Engagements.TryRequestDeparture(
            battle, extractedRed, s.BorderA, new MovementPlan(DurationHours: 1, FuelPerHour: 0), s.Engine.Divisions));
        s.Engine.Tick();

        Assert.True(battle.IsActive);
        Assert.True(battle.WasExtractedBeforeEnd(extractedRed));
        Assert.Same(s.BorderA, extractedRed.CurrentProvince);
        Assert.False(extractedRed.IsRetreating);

        // Cas 1a : Contact côté Province sur BorderB <-> Province entre incomingRed (BorderB -> Province)
        // et outgoingBlue1 (Province -> BorderB, progress = 1/6 depuis Province).
        // Aucun 2e engagement ne doit naître : incomingRed entre par le bord BorderB (disjoint de BorderA)
        // et outgoingBlue1 entre en zone arrière Bleue dans la MÊME TacticalBattle.
        var incomingRed = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(incomingRed);
        Assert.True(incomingRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        Assert.True(outgoingBlue1.ResumeMovement());

        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Same(battle, incomingRed.CurrentEngagement);
        Assert.Same(battle, outgoingBlue1.CurrentEngagement);
        Assert.Same(s.Province, incomingRed.CurrentProvince);
        Assert.Same(s.BorderB, incomingRed.EnteredFrom);
        Assert.Null(incomingRed.Transit);
        Assert.Same(s.Province, outgoingBlue1.CurrentProvince);
        Assert.Null(outgoingBlue1.EnteredFrom);
        Assert.Null(outgoingBlue1.Transit);

        var incomingUnit = Assert.Single(built.Battle.GetDivisionDeployments(incomingRed));
        var borderBCells = built.Layout.Grid.GetBorderCells(s.BorderB.Id).ToHashSet();
        Assert.Contains(built.Layout.GetCellIndex(incomingUnit.Sector), borderBCells);

        var outgoingUnit = Assert.Single(built.Battle.GetDivisionDeployments(outgoingBlue1));
        var facingRearSet = built.InitialZones!.FacingRearSectorIds.ToHashSet();
        Assert.Contains(
            built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(outgoingUnit.Sector)).Id,
            facingRearSet);

        // Cas 1b : Contact dans la moitié appartenant à BorderB (libre : aucune division stationnée)
        // -> ouvre un MeetingEngagement indépendant sur BorderB.
        var blueNearBorderB = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        Assert.True(blueNearBorderB.TryStartMovement(s.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        for (int h = 0; h < 5; h++)
            blueNearBorderB.AdvanceOneHour(); // progress = 5/6 vers BorderB -> côté BorderB (< 0,5 depuis BorderB)
        s.Engine.AddDivision(blueNearBorderB);

        var redFromBorderB = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 40, companiesPerBattalion: 1);
        s.Engine.AddDivision(redFromBorderB);
        Assert.True(redFromBorderB.TryStartMovement(s.Province, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        s.Engine.Tick();

        Assert.Equal(2, s.Engine.Engagements.ActiveEngagements.Count());
        Assert.True(s.Engine.Engagements.TryGetActiveBattlefieldEngagement(s.BorderB, out var borderBMeeting));
        Assert.Equal(EngagementType.MeetingEngagement, borderBMeeting!.Type);
        Assert.Same(s.BorderB, borderBMeeting.BattlefieldProvince);
        Assert.Same(borderBMeeting, redFromBorderB.CurrentEngagement);
        Assert.Same(borderBMeeting, blueNearBorderB.CurrentEngagement);

        // Cas 1c : Vérifier WasExtractedBeforeEnd lors d'un contact transit côté Province.
        var s2 = CreateThreeProvinceSetup();
        var extRed = EngagementBattleTestScenario.Formation(s2.BorderB, s2.Red, menPerCompany: 50, companiesPerBattalion: 1);
        var keepRed = EngagementBattleTestScenario.Formation(s2.BorderA, s2.Red, menPerCompany: 50, companiesPerBattalion: 1);
        var defBlue = EngagementBattleTestScenario.Formation(s2.Province, s2.Blue, menPerCompany: 80, companiesPerBattalion: 2);
        s2.Engine.AddDivision(extRed);
        s2.Engine.AddDivision(keepRed);
        s2.Engine.AddDivision(defBlue);
        Assert.True(keepRed.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        s2.Engine.Tick(); // keepRed + defBlue ouvrent le ProvinceBattle ; extRed reste à BorderB.

        var b2 = Assert.Single(s2.Engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.ProvinceBattle, b2.Type);
        AttachPrepared(s2, b2);

        // Faire entrer extRed par BorderB puis l'extraire vers BorderB (WasExtractedBeforeEnd == true).
        Assert.True(extRed.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        s2.Engine.Tick();
        Assert.Same(b2, extRed.CurrentEngagement);

        Assert.True(s2.Engine.Engagements.TryRequestDeparture(
            b2, extRed, s2.BorderB, new MovementPlan(DurationHours: 1, FuelPerHour: 0), s2.Engine.Divisions));
        s2.Engine.Tick();
        Assert.True(b2.WasExtractedBeforeEnd(extRed));
        Assert.Same(s2.BorderB, extRed.CurrentProvince);

        // Préparer outBlue déjà en transit sortant Province -> BorderB côté Province (1/6 depuis Province),
        // puis faire repartir extRed (BorderB -> Province) : elles se croisent à ~0,71 (côté Province).
        // outBlue rejoint b2, mais extRed n'est PAS réadmise et aucun 2e engagement n'est créé !
        var outBlue = EngagementBattleTestScenario.Formation(s2.Province, s2.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        Assert.True(outBlue.TryStartMovement(s2.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        outBlue.AdvanceOneHour();
        s2.Engine.AddDivision(outBlue);

        Assert.True(extRed.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        s2.Engine.Tick();

        Assert.Same(b2, Assert.Single(s2.Engine.Engagements.ActiveEngagements));
        Assert.Same(b2, outBlue.CurrentEngagement);
        Assert.Null(extRed.CurrentEngagement);
    }

    [Fact]
    public void SecondMeetingOnSameBattlefieldProvincePromotesAndMergesIntoSingleTacticalBattle()
    {
        var s = CreateThreeProvinceSetup();

        // Démarrer un MeetingEngagement tactique sur BorderA <-> Province strictement côté Province (0,25 depuis Province).
        var first = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 80, companiesPerBattalion: 2);
        var second = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 80, companiesPerBattalion: 2);
        var battle = StartMeetingInProvince(s.Engine, s.BorderA, s.Province, first, second);
        var built = AttachPrepared(s, battle);

        // Placer un renfort vivant tiers (en guerre contre Rouge et Bleu -> ParticipantWithoutSide)
        // en ReinforcementWait en transit sur l'ancien MeetingEngagement (BorderA -> Province).
        // Avec DurationHours: 4 et 2h déjà avancées (0,50 -> 0,75 sur le tick), il touche exactement le point 0,75.
        var third = new Country(3, "Vert");
        s.Engine.DeclareWar(third, s.Red);
        s.Engine.DeclareWar(third, s.Blue);
        var waitingRed = EngagementBattleTestScenario.Formation(s.BorderA, third, menPerCompany: 10, companiesPerBattalion: 1);
        Assert.True(waitingRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 4, FuelPerHour: 0)));
        waitingRed.AdvanceOneHour();
        waitingRed.AdvanceOneHour();
        s.Engine.AddDivision(waitingRed);
        
        // Préparer une division Blue sortant de Province -> BorderB (progress = 1/6, côté Province).
        var blueOutToB = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 40, companiesPerBattalion: 1);
        s.Engine.AddDivision(blueOutToB);
        Assert.True(blueOutToB.TryStartMovement(s.BorderB, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));

        s.Engine.Tick(); // waitingRed atteint 0,75 et passe en ReinforcementWait sur battle ; blueOutToB avance à 1/6.
        Assert.True(s.Engine.Engagements.IsWaitingForReinforcement(waitingRed));
        Assert.Equal(EngagementType.MeetingEngagement, battle.Type);
        Assert.True(s.Engine.Engagements.HasActiveMeetingOnRoute(s.BorderA, s.Province));
        Assert.True(s.Engine.Engagements.HasActiveMeetingOnRoute(s.Province, s.BorderA));

        // Maintenant une 2e paire (redFromB: BorderB -> Province et blueOutToB: Province -> BorderB)
        // se croise côté Province -> promotion de battle en ProvinceBattle et fusion dans la même TacticalBattle !
        var redFromB = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(redFromB);
        Assert.True(redFromB.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(s.Province, battle.Province);
        Assert.Null(battle.ConnectionA);
        Assert.Null(battle.ConnectionB);
        Assert.Null(battle.ConnectionProgress);
        Assert.Null(battle.MeetingBorderNeighbor);
        Assert.False(s.Engine.Engagements.HasActiveMeetingOnRoute(s.BorderA, s.Province));
        Assert.False(s.Engine.Engagements.HasActiveMeetingOnRoute(s.Province, s.BorderA));

        // Les anciens participants du MeetingEngagement sont désormais stationnés dans Province.
        Assert.Same(s.Province, first.CurrentProvince);
        Assert.Same(s.BorderA, first.EnteredFrom);
        Assert.Null(first.Transit);
        Assert.Same(s.Province, second.CurrentProvince);
        Assert.Null(second.EnteredFrom);
        Assert.Null(second.Transit);

        // Les deux nouvelles divisions ont rejoint l'unique TacticalBattle (redFromB sur le bord BorderB).
        Assert.Same(battle, redFromB.CurrentEngagement);
        Assert.Same(battle, blueOutToB.CurrentEngagement);
        var redFromBUnit = Assert.Single(built.Battle.GetDivisionDeployments(redFromB));
        var borderBCells = built.Layout.Grid.GetBorderCells(s.BorderB.Id).ToHashSet();
        Assert.Contains(built.Layout.GetCellIndex(redFromBUnit.Sector), borderBCells);
        Assert.Single(built.Battle.GetDivisionDeployments(blueOutToB));

        // L'attente en transit sur l'ancien MeetingEngagement a été nettoyée : waitingRed n'est plus gelée à 0,75.
        Assert.False(s.Engine.Engagements.IsWaitingForReinforcement(waitingRed));

        // Une division traversant BorderA -> Province franchit l'ancien point de contact 0,75 sans être
        // interceptée par une entrée fantôme dans _activeMeetingEngagements.
        var lateRed = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 40, companiesPerBattalion: 1);
        Assert.True(lateRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 4, FuelPerHour: 0)));
        lateRed.AdvanceOneHour();
        lateRed.AdvanceOneHour(); // 0,50 -> 0,75 sur le prochain tick (ne termine pas encore à 1,0)
        s.Engine.AddDivision(lateRed);

        s.Engine.Tick();

        // waitingRed a pu avancer de 0,75 à 1,0 et arriver dans Province (tiers hostile aux deux camps -> attente provinciale).
        Assert.Same(s.Province, waitingRed.CurrentProvince);
        Assert.Null(waitingRed.Transit);
        // lateRed est à 0,75 sur BorderA -> Province, NON interceptée par l'ancien MeetingEngagement !
        Assert.Null(lateRed.CurrentEngagement);
        Assert.NotNull(lateRed.Transit);
        Assert.Equal(0.75, lateRed.Transit!.Progress, 3);

        // Clôturer la bataille promue (rompre le camp Bleu) : _activeBattlefieldEngagements doit être nettoyé.
        // Mettre fin à la guerre tiers/Rouge pour éviter l'ouverture immédiate d'une bataille Rouge vs Vert sur ce tick.
        s.Engine.MakePeace(third, s.Red);
        second.LoseOrganization(second.Organization);
        blueOutToB.LoseOrganization(blueOutToB.Organization);
        s.Engine.Tick();

        Assert.False(battle.IsActive);
        Assert.False(s.Engine.Engagements.TryGetActiveBattlefieldEngagement(s.Province, out _));

        // Une nouvelle bataille peut immédiatement s'ouvrir sur Province après la clôture.
        var freshBlue = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(freshBlue);
        s.Engine.Tick();
        var nextBattle = Assert.Single(s.Engine.Engagements.ActiveEngagements);
        Assert.NotSame(battle, nextBattle);
        Assert.Equal(EngagementType.ProvinceBattle, nextBattle.Type);
        Assert.Same(s.Province, nextBattle.BattlefieldProvince);
    }

    [Fact]
    public void ProvinceArrivalOrGarrisonPromotesActiveMeetingOnSameBattlefieldProvince()
    {
        // Partie A : sur une grille provinciale réelle avec BorderA et BorderB,
        // une division neutre dans Province ne promeut PAS le MeetingEngagement,
        // tandis qu'une arrivée hostile depuis BorderB le promeut en ProvinceBattle et entre par BorderB.
        var s = CreateThreeProvinceSetup();
        var green = new Country(3, "Vert");

        var first = EngagementBattleTestScenario.Formation(s.BorderA, s.Red, menPerCompany: 80, companiesPerBattalion: 2);
        var second = EngagementBattleTestScenario.Formation(s.Province, s.Blue, menPerCompany: 80, companiesPerBattalion: 2);
        var battle = StartMeetingInProvince(s.Engine, s.BorderA, s.Province, first, second);
        var built = AttachPrepared(s, battle);

        // Division neutre stationnée dans Province : aucune promotion !
        var neutral = EngagementBattleTestScenario.Formation(s.Province, green, menPerCompany: 30, companiesPerBattalion: 1);
        s.Engine.AddDivision(neutral);
        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Equal(EngagementType.MeetingEngagement, battle.Type);
        Assert.Null(battle.Province);
        Assert.Null(neutral.CurrentEngagement);

        // Arrivée d'un renfort Rouge depuis BorderB -> promotion en ProvinceBattle, déploiement sur BorderB,
        // et pas de capture sauvage hors combat par ResolveProvinceControl.
        var arrivingRed = EngagementBattleTestScenario.Formation(s.BorderB, s.Red, menPerCompany: 50, companiesPerBattalion: 1);
        s.Engine.AddDivision(arrivingRed);
        Assert.True(arrivingRed.TryStartMovement(s.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        s.Engine.Tick();

        Assert.Same(battle, Assert.Single(s.Engine.Engagements.ActiveEngagements));
        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(s.Province, battle.Province);
        Assert.Same(battle, arrivingRed.CurrentEngagement);
        Assert.Same(s.Province, first.CurrentProvince);
        Assert.Same(s.Province, second.CurrentProvince);
        Assert.Null(first.Transit);
        Assert.Null(second.Transit);
        Assert.Same(s.Blue, s.Province.Controller);

        var arrivingUnit = Assert.Single(built.Battle.GetDivisionDeployments(arrivingRed));
        var borderBCells = built.Layout.Grid.GetBorderCells(s.BorderB.Id).ToHashSet();
        Assert.Contains(built.Layout.GetCellIndex(arrivingUnit.Sector), borderBCells);

        // Partie B : petite grille tactique où la jauge est déjà sur Rouge (>= 60 %) :
        // tant que c'est un MeetingEngagement, Province.Controller reste Bleu ;
        // dès qu'une garnison hostile dans Province promeut la rencontre en ProvinceBattle,
        // ApplyTacticalBattlefieldControl transfère immédiatement Province.Controller à Rouge.
        var engine2 = new SimulationEngine();
        var red2 = new Country(1, "Rouge");
        var blue2 = new Country(2, "Bleu");
        var prov2 = new Province(1, "Champ", TerrainType.Plains, blue2);
        var border2 = new Province(2, "Est", TerrainType.Plains, red2);
        var west2 = new Province(3, "Ouest", TerrainType.Plains, blue2);
        prov2.ConnectTo(border2);
        prov2.ConnectTo(west2);
        engine2.DeclareWar(red2, blue2);

        const int cols = 24, rows = 8;
        int cellCount = cols * rows;
        var redPool = new Queue<Company>(cellCount);
        var redDiv = new Division("Red", border2, fuel: 100, ammunition: 100, country: red2,
            composition: new DivisionComposition((1 + cellCount) * 10, 0, 0, 0));
        var mainBat = new Battalion(1, "R-B1", BattalionType.Infantry);
        mainBat.AddCompany(new Company(1, "R-1", CompanyType.Infantry, new CompanyComposition(10)));
        redDiv.AddBattalion(mainBat);
        var poolBat = new Battalion(2, "R-Pool", BattalionType.Infantry);
        for (int i = 0; i < cellCount; i++)
        {
            var c = new Company(i + 2, $"R-P{i}", CompanyType.Infantry, new CompanyComposition(10));
            poolBat.AddCompany(c);
            redPool.Enqueue(c);
        }
        redDiv.AddBattalion(poolBat);
        redDiv.EnableHierarchicalResources();
        foreach (var c in redPool) EngagementBattleTestScenario.Empty(c);

        var blueDiv = EngagementBattleTestScenario.Formation(prov2, blue2, menPerCompany: 20, companiesPerBattalion: 1);
        var m2 = StartMeetingInProvince(engine2, border2, prov2, redDiv, blueDiv);

        var descriptor = new ProvinceTerrainDescriptor(prov2.Id, 20261218, TerrainType.Plains,
            new[] { new ProvinceNeighborBorder(border2.Id, 90, 1), new ProvinceNeighborBorder(west2.Id, 270, 1) });
        var grid = new ProvinceHexGrid(descriptor, cols, rows);
        for (int cell = 0; cell < grid.CellCount; cell++) grid.SetTerrain(cell, TerrainType.Plains);
        grid.SetBorderCells(0, Enumerable.Range(0, rows).Select(r => r * cols + (cols - 1)).ToArray());
        grid.SetBorderCells(1, Enumerable.Range(0, rows).Select(r => r * cols).ToArray());
        var field = new ProvinceBattlefieldGrid(prov2, grid, GrandSectorPartition.Build(grid));

        Assert.True(EngagementBattleBuilder.TryBuild(field, m2, out var prep2, out _, engine2.Diplomacy));
        var built2 = engine2.Engagements.AttachPreparedTacticalBattle(prep2!, out var gauge2);

        // Placer Rouge sur >= 60 % des grands secteurs hors zone arrière Bleue (pour laisser de la place à garrisonBlue).
        foreach (var d in built2.Battle.Deployments) d.SetInTransit(true);
        var blueRearSet = built2.InitialZones!.FacingRearSectorIds.ToHashSet();
        int totalCells = built2.Layout.Partition.Sectors.Sum(gs => gs.Cells.Count);
        int takenByRed = 0;
        foreach (var gs in built2.Layout.Partition.Sectors)
        {
            if (blueRearSet.Contains(gs.Id))
                continue;
            foreach (int cell in gs.Cells)
            {
                var sec = built2.Layout.GetSector(cell);
                var c = redPool.Dequeue();
                c.Composition!.Manpower.Reinforce(10);
                var dep = built2.Battle.DeployCompany(c, sec, CompanyDeploymentRole.FrontLine);
                built2.Map.PlaceCompany(dep, built2.Map.GetSectorCenterPoint(sec), facingDegrees: 90, frontageMeters: 20);
                takenByRed++;
            }
            if (takenByRed * 10 >= totalCells * 7)
                break;
        }

        // Avant promotion : MeetingEngagement -> jauge sur Rouge, mais prov2.Controller reste Bleu !
        engine2.Tick();
        Assert.Equal(EngagementType.MeetingEngagement, m2.Type);
        Assert.Same(red2, gauge2.Controller);
        Assert.Same(blue2, prov2.Controller);

        // Une garnison Bleue dans prov2 promeut m2 en ProvinceBattle -> au tick suivant, la jauge transfère prov2.Controller à Rouge !
        var garrisonBlue = EngagementBattleTestScenario.Formation(prov2, blue2, menPerCompany: 20, companiesPerBattalion: 1);
        engine2.AddDivision(garrisonBlue);
        engine2.Tick();
        Assert.Equal(EngagementType.ProvinceBattle, m2.Type);
        Assert.Same(m2, garrisonBlue.CurrentEngagement);
        engine2.Tick();
        Assert.True(m2.IsActive);
        Assert.Same(red2, prov2.Controller);
    }

    [Fact]
    public void MeetingPromotionUpdatesFacingDivisionRetreatExitAndThirdPartyPairDoesNotDuplicateBattle()
    {
        // Partie A : sur un MeetingEngagement tactique, la division faisant face (Blue, Transit.Origin == Province)
        // entre en RetreatingToBorder vers Province ; pendant sa marche, un renfort Red dans Province promeut la
        // bataille en ProvinceBattle -> le QG Blue recalcule automatiquement sa sortie vers la voisine amie BlueRear.
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var borderA = new Province(2, "Est", TerrainType.Plains, red);
        var blueRear = new Province(3, "Arriere-Bleu", TerrainType.Plains, blue);
        province.ConnectTo(borderA);
        province.ConnectTo(blueRear);

        var catalog = new ProvinceTerrainCatalog(20261218);
        catalog.SetBorders(province, new[]
        {
            new ProvinceNeighborBorder(borderA.Id, 90, 1),
            new ProvinceNeighborBorder(blueRear.Id, 270, 1)
        });
        catalog.SetBorders(borderA, new[] { new ProvinceNeighborBorder(province.Id, 270, 1) });
        catalog.SetBorders(blueRear, new[] { new ProvinceNeighborBorder(province.Id, 90, 1) });
        var cache = new ProvinceBattlefieldGridCache(catalog);

        engine.DeclareWar(red, blue);
        var first = EngagementBattleTestScenario.Formation(borderA, red, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);
        var second = EngagementBattleTestScenario.Formation(province, blue, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);
        var battle = StartMeetingInProvince(engine, borderA, province, first, second);

        var field = cache.GetOrGenerate(battle);
        Assert.True(EngagementBattleBuilder.TryBuild(field, battle, out var prep, out _, engine.Diplomacy));
        var built = engine.Engagements.AttachPreparedTacticalBattle(
            prep!, new TacticalReactionMovementProfile(metersPerHour: 10_000));
        var orch = OrchestratorOf(engine.Engagements, battle);

        var facingDiv = Assert.Single(built.InitialZones!.FacingDivisions);
        Assert.Same(second, facingDiv);
        var facingBat = facingDiv.Battalions[0];
        var frontCellBefore = built.Layout.Partition.GetSector(built.InitialZones.FacingFrontSectorIds[0]).Cells[0];
        var frontSectorBefore = built.Layout.GetSector(frontCellBefore);
        MoveReserveToFront(built, facingBat);
        ExhaustBattalionUntilCompleted(engine, built.Battle, orch, facingBat);

        // Avant que le rapport Completed n'atteigne le QG divisionnaire, replacer une compagnie de facingDiv
        // hors de sa zone arrière afin que la retraite vers Province prenne plusieurs heures (RetreatingToBorder).
        var facingUnit = built.Battle.GetBattalionDeployments(facingBat)[0];
        Relocate(built, facingUnit, frontSectorBefore);

        // Attendre que facingDiv passe en RetreatingToBorder (ciblant encore Province), puis promouvoir juste avant sortie !
        bool promoted = false;
        for (int i = 0; i < 6 && battle.IsActive; i++)
        {
            engine.Tick();
            if (!promoted
                && orch.GetDivisionRetreatStatus(facingDiv) == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                Assert.Same(province, orch.GetDivisionExitDestination(facingDiv));
                var redGarrison = EngagementBattleTestScenario.Formation(province, red, menPerCompany: 40, companiesPerBattalion: 1);
                engine.AddDivision(redGarrison);
                promoted = true;
            }
        }

        Assert.True(promoted);
        // Laisser un tick pour que DetectProvinceEngagements promeuve battle, puis laisser facingDiv achever
        // sa marche arrière, détecter que Province n'est plus une sortie voisine et évacuer vers blueRear.
        for (int i = 0; i < 200 && battle.IsActive; i++)
            engine.Tick();

        Assert.Equal(EngagementType.ProvinceBattle, battle.Type);
        Assert.Same(province, battle.Province);
        Assert.False(battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch.GetDivisionRetreatStatus(facingDiv));
        Assert.True(facingDiv.IsRetreating);
        Assert.Same(blueRear, facingDiv.Transit!.Destination);
        Assert.Same(red, battle.WinnerCountry);

        // Partie B : une paire de camps tiers indépendants (Vert vs Jaune, en guerre uniquement entre eux)
        // se croisant côté Province alors qu'un ProvinceBattle Rouge vs Bleu occupe Province
        // ne crée PAS de 2e engagement sur Province et n'est pas forcée dans le combat Rouge vs Bleu.
        var s3 = CreateThreeProvinceSetup();
        var green = new Country(3, "Vert");
        var yellow = new Country(4, "Jaune");
        s3.Engine.DeclareWar(green, yellow);

        var yellowOut = EngagementBattleTestScenario.Formation(s3.Province, yellow, menPerCompany: 30, companiesPerBattalion: 1);
        Assert.True(yellowOut.TryStartMovement(s3.BorderA, new MovementPlan(DurationHours: 6, FuelPerHour: 0)));
        yellowOut.AdvanceOneHour(); // progress = 1/6 depuis Province (côté Province)
        Assert.True(yellowOut.StopMovement());
        s3.Engine.AddDivision(yellowOut);

        var r3 = EngagementBattleTestScenario.Formation(s3.Province, s3.Red, menPerCompany: 50, companiesPerBattalion: 1);
        var b3 = EngagementBattleTestScenario.Formation(s3.Province, s3.Blue, menPerCompany: 50, companiesPerBattalion: 1);
        s3.Engine.AddDivision(r3);
        s3.Engine.AddDivision(b3);
        s3.Engine.Tick();

        var existingBattle = Assert.Single(s3.Engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementType.ProvinceBattle, existingBattle.Type);
        Assert.True(s3.Engine.Engagements.TryGetActiveBattlefieldEngagement(s3.Province, out var activeOwner));
        Assert.Same(existingBattle, activeOwner);

        var greenIn = EngagementBattleTestScenario.Formation(s3.BorderA, green, menPerCompany: 30, companiesPerBattalion: 1);
        s3.Engine.AddDivision(greenIn);
        Assert.True(greenIn.TryStartMovement(s3.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        Assert.True(yellowOut.ResumeMovement());

        s3.Engine.Tick();

        Assert.Same(existingBattle, Assert.Single(s3.Engine.Engagements.ActiveEngagements));
        Assert.Null(greenIn.CurrentEngagement);
        Assert.Null(yellowOut.CurrentEngagement);
    }
}