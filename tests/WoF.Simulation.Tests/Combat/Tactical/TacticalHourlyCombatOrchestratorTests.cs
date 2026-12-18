
using WoF.Simulation.Core;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;
using WoF.Simulation.Military.Combat.Losses;


namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalHourlyCombatOrchestratorTests
{
    private sealed record Scenario(
        SimulationEngine Engine,
        TacticalBattle Battle,
        TacticalHourlyCombatOrchestrator Orchestrator,
        TacticalSignatureFrame Signatures,
        CompanyDeployment French,
        CompanyDeployment German,
        Division FrenchDivision,
        Division GermanDivision);

    private static Division MakeDivision(
        Country country,
        Province province,
        bool withReserve = false,
        bool withRegiment = false)
    {
        var division = new Division(
            $"{country.Name} Division",
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower: withReserve ? 200 : 100,
                infantryEquipment: withReserve ? 200 : 100,
                artillery: 0,
                tanks: 0));

        var battalion = new Battalion(
            1, "Battalion", BattalionType.Infantry);

        battalion.AddCompany(new Company(
            1,
            "Company",
            CompanyType.Infantry,
            new CompanyComposition(
                manpower: 100,
                infantryEquipment: 100,
                ammunition: new AmmunitionTotals(
                    smallArms: 1000))));

        if (withReserve)
        {
            // Le renfort doit appartenir physiquement au bataillon
            // avant l'activation des ressources hiérarchiques.
            battalion.AddCompany(new Company(
                2, "Reserve", CompanyType.Infantry,
                new CompanyComposition(
                    manpower: 100,
                    infantryEquipment: 100,
                    ammunition: new AmmunitionTotals(smallArms: 1000))));
        }

        if (withRegiment)
        {
            var regiment = new Regiment(1, "Régiment témoin");
            regiment.AddBattalion(battalion);
            division.AddRegiment(regiment);
        }
        else
        {
            division.AddBattalion(battalion);
        }        
        division.EnableHierarchicalResources();

        return division;
    }

    private static Scenario CreateScenario(
        bool targetHasSignature = true,
        double visualRange = 500,
        int? frenchExposed = 10,
        bool placeFrench = true,
        bool registerOrchestrator = true,
        double killedProbability = 1,
        bool enableSuppression = false,
        bool enableCohesion = false,
        bool enableBattalionAssessment = false,
        bool enableBattalionReactions = false,
        TacticalPhaseTimingRecorder? timingRecorder = null,
        double cohesionRecoveryPerHour = 0,
        int roundsPerWeapon = 3,
        TacticalDefenseProfile? defenseProfile = null,
        SectorFeature sectorFeatures = SectorFeature.None,
        bool secondShooter = false,
        double woundedProbability = 0,
        double testRadius = 10)
    {
        var engine = new SimulationEngine(cohesionRecoveryPerHour);

        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Battlefield");

        var french = MakeDivision(france, province, withReserve: secondShooter);
        var german = MakeDivision(germany, province);

        engine.AddDivision(french);
        engine.AddDivision(german);
        engine.DeclareWar(france, germany);

        // Creation operationnelle de la bataille.
        engine.Tick();

        Assert.Equal(1, engine.Clock.CurrentHour);

        var engagement = Assert.Single(
            engine.Engagements.ActiveEngagements);

        var battlefield = new TacticalBattlefield();
        var sector = new BattleSector(
            1, "Main", TerrainType.Plains, features: sectorFeatures);

        battlefield.AddSector(sector);

        var battle = new TacticalBattle(
            engagement, battlefield);

        var frenchDeployment = battle.DeployCompany(
            french.Battalions[0].Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var germanDeployment = battle.DeployCompany(
            german.Battalions[0].Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var geometry = new TacticalGeometryMap(battle);

        geometry.DefineSector(
            sector,
            centerXMeters: 50,
            centerYMeters: 0,
            radiusMeters: 500);

        if (placeFrench)
        {
            geometry.PlaceCompany(
                frenchDeployment,
                new TacticalPoint(0, 0, 100),
                facingDegrees: 90,
                frontageMeters: 20);
        }

        geometry.PlaceCompany(
            germanDeployment,
            new TacticalPoint(100, 0, 100),
            facingDegrees: 270,
            frontageMeters: 1);

        // Une valeur absente laisse la répartition implicite dans ce scénario.
        if (frenchExposed is int exposed)
        {
            battle.PersonnelExposure.Set(
                frenchDeployment,
                new TacticalPersonnelExposure(
                    exposed: exposed,
                    sheltered: 100 - exposed,
                    reserve: 0,
                    exposedDepthMeters: 20));
        }

        battle.PersonnelExposure.Set(
            germanDeployment,
            new TacticalPersonnelExposure(
                exposed: 100,
                sheltered: 0,
                reserve: 0,
                exposedDepthMeters: 1));

        if (secondShooter)
        {
            // Les cibles des trois événements doivent se succéder dans l’ordre B, A, B.
            var extra = battle.DeployCompany(french.Battalions[0].Companies[1],
                sector, CompanyDeploymentRole.FrontLine);
            geometry.PlaceCompany(extra, new TacticalPoint(0, 10, 100),
                facingDegrees: 90, frontageMeters: 20);
            battle.PersonnelExposure.Set(extra, new TacticalPersonnelExposure(25, 0, 75, 20));
        }
        var perception = new TacticalPerceptionState(battle);
        var signatures = new TacticalSignatureFrame(battle);

        // Seule la cible allemande emet une
        // signature observable. Les Allemands
        // ne detectent donc pas automatiquement
        // les Francais dans ce scenario.
        if (targetHasSignature)
        {
            signatures.Set(
                germanDeployment,
                new TacticalUnitSignature(
                    TacticalActivity.Stationary,
                    TacticalConcealment.None));
        }

        var settings = new TacticalHourlyCombatSettings(
            detection: new TacticalDetectionProfile(
                maxVisualRangeMeters: visualRange,
                maxAcousticRangeMeters: 0,
                fieldOfViewDegrees: 360,
                localizationCellMeters: 1),
            fire: new TacticalDirectFireProfile(250),
            hit: new TacticalHitProfile(
                minimumDispersionMeters: 0.001,
                dispersionAt100Meters: 0,
                effectiveTargetRadiusMeters: testRadius),
            defense: defenseProfile ?? new TacticalDefenseProfile(
                1, 1, 1, 0, 0, 0),

                effects: new TacticalPersonnelEffectProfile(
                killedProbability,
                woundedUnavailableProbability: woundedProbability),
                maxWeaponsPerCompany: 10,
                roundsPerWeapon: roundsPerWeapon,
                baseSeed: 12345,
                suppression: enableSuppression
                ? new TacticalSuppressionProfile(
                    dangerMarginMeters: 10,
                    pressurePerThreateningRound: 2,
                    recoveryPerHour: 10,
                    maxFireReductionFraction: 0.8)
                    : null,

                cohesion: enableCohesion
                    ? new TacticalCohesionProfile(
                        lossPerCasualtyPercent: 1.5,
                        sustainedSuppressionThreshold: 40,
                        lossPerExcessPressurePoint: 0.1,
                        recoveryPerQuietHour: 3,
                        recoverySuppressionCeiling: 20,
                        maxFireReductionFraction: 0.5)
                    : null,

                    battalionAssessment: enableBattalionAssessment
                    ? new TacticalBattalionAssessmentProfile(
                        frontLineWeight: 3,
                        supportWeight: 2,
                        reserveWeight: 1,
                        priorityFrontMultiplier: 2,
                        holdThreshold: 60,
                        riskThreshold: 30)
                    : null,

                    battalionReactions: enableBattalionReactions
                    ? new TacticalBattalionReactionProfile(
                        criticalConfirmationHours: 2,
                        recoveryConfirmationHours: 2,
                        recoveryMargin: 10)
                    : null
                    );

        
    

        var orchestrator = new TacticalHourlyCombatOrchestrator(
            battle,
            geometry,
            perception,
            signatures,
            engine.Diplomacy,
            settings,
            timingRecorder);

        engine.Engagements.AttachTacticalBattle(battle);

        if (registerOrchestrator)
        {
            engine.Engagements.RegisterTacticalOrchestrator(
                orchestrator);
        }

        return new Scenario(
            engine,
            battle,
            orchestrator,
            signatures,
            frenchDeployment,
            germanDeployment,
            french,
            german);
    }

        // Cible commune et distinction entre répartition enregistrée et implicite.

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(7, 1)]
    [InlineData(99, 24)]
    [InlineData(100, 25)]
    public void TargetExposureUsesTheFloorQuarterWithABoundedMinimum(
        int available,
        int expected)
    {
        Assert.Equal(expected, TacticalPersonnelExposure.CalculateTargetExposed(available));
    }

    [Theory]
    [InlineData(false, 0, 0)]
    [InlineData(true, 25, 1)]
    public void OnlyRecordedExposureIsCompletedBeforeFirstFireOrders(
        bool recorded,
        int expectedExposed,
        int expectedOrders)
    {
        var scenario = CreateScenario(frenchExposed: null);
        var exposures = scenario.Battle.PersonnelExposure;
        var initial = new TacticalPersonnelExposure(0, 0, 100, 20);

        // Les deux états ont les mêmes valeurs. Seule leur inscription diffère.
        if (recorded)
            exposures.Set(scenario.French, initial);

        Assert.Equal(initial, exposures.Get(scenario.French));
        Assert.Equal(recorded, exposures.HasExplicitExposure(scenario.French));
        Assert.Null(scenario.Battle.DirectFire.LastCasualtyPhase);

        scenario.Engine.Tick();

        var result = scenario.Orchestrator.LastResult!.Value;
        Assert.Equal(2, result.Hour);
        Assert.Equal(expectedOrders, result.OrdersIssued);
        Assert.Equal(expectedOrders, result.SalvosFired);
        Assert.Equal(recorded, exposures.HasExplicitExposure(scenario.French));
        Assert.Equal(new TacticalPersonnelExposure(
            expectedExposed, 0, 100 - expectedExposed, 20),
            exposures.Get(scenario.French));
        Assert.Equal(100, scenario.French.Company.Composition!.Manpower.Current);
    }
    
    // Complément horaire à partir de la répartition courante.
    [Theory]
    [InlineData(8, 23, 19)]
    [InlineData(12, 25, 18)]
    public void ExposureAfterPartialOrTotalLossIsCompletedBeforeTheNextFire(
        int roundsPerWeapon,
        int firstKilled,
        int nextExposed)
    {
        // H=2, graine de l'aide 12345 et 8 armes. Le tir atteint
        // 23 exposés avec 64 coups et les 25 exposés avec 96 coups.
        // laisse zéro contact avec la réserve pour les deux cas testés.
        var defense = new TacticalDefenseProfile(
            1, 1, 1, 0, 0, 0,
            reserveDefiladeFraction: Math.BitDecrement(1d));
        var scenario = CreateScenario(
            frenchExposed: 8, roundsPerWeapon: roundsPerWeapon, defenseProfile: defense);
        var battle = scenario.Battle;
        var target = scenario.German;
        var exposure = battle.PersonnelExposure;
        var manpower = target.Company.Composition!.Manpower;
        const int initialExposed = 25;
        int initialReserve = manpower.Current - initialExposed;
        exposure.Set(target, new TacticalPersonnelExposure(
            initialExposed, 0, initialReserve, 1));
        
        scenario.Engine.Tick();

        Assert.Equal(2, scenario.Engine.Clock.CurrentHour);
        Assert.Equal(8 * roundsPerWeapon, scenario.Orchestrator.LastResult!.Value.RoundsExpended);
        var firstLoss = Assert.Single(battle.DirectFire.LastCasualtyPhase!.Companies,
            value => ReferenceEquals(value.Target, target));
        Assert.Equal(firstKilled, firstLoss.Casualties.KilledInAction);
        Assert.Equal(firstKilled, firstLoss.Casualties.Total);
        Assert.Equal(0, firstLoss.ShelteredLosses);
        Assert.Equal(0, firstLoss.ReserveLosses);
        var firstContact = Assert.Single(battle.DirectFire.LastPersonnelPhase!.Targets,
            value => ReferenceEquals(value.Target, target));
        Assert.Equal(0, firstContact.Reserve.ContactEvents);
        Assert.Equal(100 - firstKilled, manpower.Current);
        int firstSurvivingLine = initialExposed - firstKilled;
        Assert.Equal(new TacticalPersonnelExposure(
            firstSurvivingLine, 0, initialReserve, 1), exposure.Get(target));

        scenario.Engine.Tick();

        Assert.Equal(3, scenario.Engine.Clock.CurrentHour);
        // Le bilan des contacts photographie la cible avant les pertes de H+1.
        var contact = Assert.Single(battle.DirectFire.LastPersonnelPhase!.Targets,
            value => ReferenceEquals(value.Target, target));
        Assert.Equal(nextExposed, contact.ExposedPersonnel);
        Assert.Equal(0, contact.Reserve.ContactEvents);
        int nextReserve = initialReserve - (nextExposed - firstSurvivingLine);
        Assert.Equal(nextReserve, contact.Reserve.Personnel);
        var nextLoss = Assert.Single(battle.DirectFire.LastCasualtyPhase!.Companies,
            value => ReferenceEquals(value.Target, target));
        Assert.Equal(100 - firstKilled, nextLoss.AvailableBefore);
        Assert.Equal(100 - firstKilled - nextLoss.Casualties.Total, manpower.Current);
        Assert.Equal(0, nextLoss.ShelteredLosses);
        Assert.Equal(0, nextLoss.ReserveLosses);
        Assert.Equal(new TacticalPersonnelExposure(
            nextExposed - nextLoss.Casualties.Total, 0, nextReserve, 1), exposure.Get(target));
    }

    [Fact]
    public void ExposureAfterReserveCasualtiesUsesOnlyTheRemainingReserve()
    {
        var scenario = CreateScenario(targetHasSignature: false);
        var battle = scenario.Battle;
        var target = scenario.French;
        var manpower = target.Company.Composition!.Manpower;
        var exposure = battle.PersonnelExposure;

        // À H=2, 37 hommes restent disponibles et la ligne est à sa cible de neuf.
        manpower.ApplyCasualties(new PersonnelCasualtyReport(63, 0, 0));
        var beforeLosses = new TacticalPersonnelExposure(9, 20, 8, 20);
        exposure.Set(target, beforeLosses);
        scenario.Engine.Tick();
        Assert.Equal(2, scenario.Engine.Clock.CurrentHour);
        Assert.Equal(beforeLosses, exposure.Get(target));

        // On impose un bilan de H pour isoler le transfert suivant du hasard du tir.
        var effect = new TacticalPersonnelEffectResult(
            Target: target,
            ExposedPersonnel: 9,
            ContactEvents: 8,
            DistinctStruck: 8,
            Killed: 8,
            WoundedUnavailable: 0,
            NoLastingIncapacity: 0)
        {
            Sheltered = new TacticalPersonnelGroupEffect(20, 0, 0, 0, 0, 0),
            Reserve = new TacticalPersonnelGroupEffect(8, 7, 7, 7, 0, 0)
        };
        var losses = TacticalPersonnelCasualtyApplier.Apply(
            battle,
            new TacticalPersonnelEffectsPhaseResult(2, 42, [effect]),
            new Dictionary<CompanyDeployment, TacticalPersonnelExposure>(
                ReferenceEqualityComparer.Instance) { [target] = beforeLosses });
        exposure.ReconcileAppliedCasualties(losses);
        Assert.Equal(7, Assert.Single(losses.Companies).ReserveLosses);
        Assert.Equal(22, manpower.Current);
        Assert.Equal(new TacticalPersonnelExposure(1, 20, 1, 20), exposure.Get(target));

        scenario.Engine.Tick();

        // À H+1, la cible est de cinq. La réserve n'apporte qu'un homme.
        Assert.Equal(3, scenario.Engine.Clock.CurrentHour);
        Assert.Equal(new TacticalPersonnelExposure(2, 20, 0, 20), exposure.Get(target));
        Assert.Equal(22, manpower.Current);
    }

    [Fact]
    public void ProneEntrenchedShooterCommitsAsManyWeaponsAsUnprotectedShooter()
    {
        var defense = new TacticalDefenseProfile(1, 0.6, 0.3, 0, 0, 0.9);
        var unprotected = CreateScenario(
            defenseProfile: defense, sectorFeatures: SectorFeature.Entrenchments);
        var protectedShooter = CreateScenario(
            defenseProfile: defense, sectorFeatures: SectorFeature.Entrenchments);
        protectedShooter.Battle.DefensiveState.Set(
            protectedShooter.French,
            new TacticalDefensiveDisposition(TacticalStance.Prone, TacticalCover.Entrenchment));

        unprotected.Engine.Tick();
        protectedShooter.Engine.Tick();

        var openFire = Assert.Single(unprotected.Battle.DirectFire.LastPhase!.Events);
        var protectedFire = Assert.Single(protectedShooter.Battle.DirectFire.LastPhase!.Events);
        Assert.Same(unprotected.French, openFire.Shooter);
        Assert.Same(protectedShooter.French, protectedFire.Shooter);
        Assert.Equal(10, openFire.WeaponsCommitted);
        Assert.Equal(openFire.WeaponsCommitted, protectedFire.WeaponsCommitted);
    }

    [Theory]
    [InlineData(3, 95, 2, 5, 0)]
    [InlineData(3, 97, 0, 3, 0)]
    [InlineData(25, 9, 66, 25, 66)]
    [InlineData(30, 8, 62, 30, 62)]
    public void ExposureCompletionUsesOnlyReserveAndDoesNotLowerExposure(
        int initialExposed,
        int sheltered,
        int initialReserve,
        int expectedExposed,
        int expectedReserve)
    {
        // Pas de cible détectable. La répartition finale isole le transfert.
        var scenario = CreateScenario(targetHasSignature: false);
        var exposures = scenario.Battle.PersonnelExposure;
        exposures.Set(scenario.French, new TacticalPersonnelExposure(
            initialExposed, sheltered, initialReserve, 17));

        scenario.Engine.Tick();

        Assert.Equal(new TacticalPersonnelExposure(
            expectedExposed, sheltered, expectedReserve, 17),
            exposures.Get(scenario.French));
        Assert.Equal(100, scenario.French.Company.Composition!.Manpower.Current);
    }

    [Theory]
    [InlineData(CompanyDeploymentRole.Support, false, false)]
    [InlineData(CompanyDeploymentRole.Reserve, false, false)]
    [InlineData(CompanyDeploymentRole.FrontLine, true, false)]
    [InlineData(CompanyDeploymentRole.FrontLine, false, true)]
    public void ExposureCompletionRequiresAnEligibleFrontLineCompany(
        CompanyDeploymentRole role,
        bool inTransit,
        bool routed)
    {
        var scenario = CreateScenario(targetHasSignature: false);
        var company = scenario.French;
        var exposures = scenario.Battle.PersonnelExposure;
        var initial = new TacticalPersonnelExposure(5, 10, 85, 17);
        exposures.Set(company, initial);
        // Chaque cas change une seule condition d'éligibilité.
        company.ApplyMovementArrival(company.Sector, role);
        company.SetInTransit(inTransit);
        company.SetRouted(routed);

        scenario.Engine.Tick();

        Assert.Equal(initial, exposures.Get(company));
        Assert.Equal(100, company.Company.Composition!.Manpower.Current);
    }

    [Fact]
    public void ExposureComplementAppliesAfterMovementArrival()
    {
        var engine = new SimulationEngine();
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Battlefield");
        var friendly = MakeDivision(france, province, withReserve: true);
        var enemy = MakeDivision(germany, province);
        engine.AddDivision(friendly);
        engine.AddDivision(enemy);
        engine.DeclareWar(france, germany);
        engine.Tick();

        var engagement = Assert.Single(engine.Engagements.ActiveEngagements);
        var battlefield = new TacticalBattlefield();
        var frontSector = new BattleSector(1, "Front", TerrainType.Plains);
        var reserveSector = new BattleSector(2, "Reserve", TerrainType.Plains);
        var enemySector = new BattleSector(3, "Enemy", TerrainType.Plains);
        battlefield.AddSector(frontSector);
        battlefield.AddSector(reserveSector);
        battlefield.AddSector(enemySector);
        battlefield.Connect(reserveSector, frontSector, distanceMeters: 1000);

        var battle = new TacticalBattle(engagement, battlefield);
        var battalion = friendly.Battalions[0];
        var front = battle.DeployCompany(
            battalion.Companies[0], frontSector, CompanyDeploymentRole.FrontLine);
        var reserve = battle.DeployCompany(
            battalion.Companies[1], reserveSector, CompanyDeploymentRole.Reserve);
        var opposing = battle.DeployCompany(
            enemy.Battalions[0].Companies[0], enemySector, CompanyDeploymentRole.FrontLine);

        var geometry = new TacticalGeometryMap(battle);
        geometry.DefineSector(frontSector, 0, 0, 100);
        geometry.DefineSector(reserveSector, -1000, 0, 100);
        geometry.DefineSector(enemySector, 2000, 0, 100);
        geometry.PlaceCompany(front, new TacticalPoint(0, 0, 0), 90, 20);
        geometry.PlaceCompany(reserve, new TacticalPoint(-1000, 0, 0), 90, 20);
        geometry.PlaceCompany(opposing, new TacticalPoint(2000, 0, 0), 270, 20);

        // Le front affaibli déclenche une vraie demande de renfort.
        // La compagnie qui va partir conserve ses cent hommes.
        front.Company.Composition!.Manpower.ApplyCasualties(new PersonnelCasualtyReport(
            KilledInAction: 80, WoundedInAction: 0, MissingOrCaptured: 0));
        battle.PersonnelExposure.Set(front, new TacticalPersonnelExposure(20, 0, 0, 20));
        battle.PersonnelExposure.Set(reserve, new TacticalPersonnelExposure(0, 0, 100, 20));
        battle.BattalionAssessments.SetPrioritySector(battalion, frontSector);

        var defaults = TacticalHourlyCombatSettings.CreateDefault(baseSeed: 12345);
        var settings = new TacticalHourlyCombatSettings(
            defaults.Detection, defaults.Fire, defaults.Hit, defaults.Defense,
            defaults.Effects, defaults.MaxWeaponsPerCompany, defaults.RoundsPerWeapon,
            defaults.BaseSeed, defaults.Suppression, defaults.Cohesion,
            defaults.BattalionAssessment, defaults.BattalionReactions,
            reactionMovement: new TacticalReactionMovementProfile(
                metersPerHour: 1000, frontLineExposureFraction: 0.10));
        var orchestrator = new TacticalHourlyCombatOrchestrator(
            battle, geometry, new TacticalPerceptionState(battle),
            new TacticalSignatureFrame(battle), engine.Diplomacy, settings);
        engine.Engagements.AttachTacticalBattle(battle);
        engine.Engagements.RegisterTacticalOrchestrator(orchestrator);

        engine.Tick();
        engine.Tick();
        var request = Assert.Single(orchestrator.LastBattalionReactionPhase!.Requests,
            candidate => ReferenceEquals(candidate.Battalion, battalion));
        Assert.Equal(TacticalBattalionReactionType.Reinforce, request.Type);
        var decision = orchestrator.ReactionExecution!.Decide(
            request, TacticalReactionDecision.Approve, company: reserve);
        Assert.NotNull(decision.Movement);
        Assert.True(reserve.IsInTransit);

        engine.Tick();

        var arrival = Assert.Single(orchestrator.LastMovementPhase!.Completed);
        Assert.Same(reserve, arrival.Order.Company);
        Assert.Equal(TacticalMovementOutcome.Arrived, arrival.Outcome);
        Assert.False(reserve.IsInTransit);
        Assert.Same(frontSector, reserve.Sector);
        Assert.Equal(CompanyDeploymentRole.FrontLine, reserve.Role);

        // L'arrivée fixe d'abord dix exposés. Le même cycle
        // complète la répartition à vingt-cinq depuis la réserve.
        Assert.Equal(new TacticalPersonnelExposure(25, 0, 75, 20),
            battle.PersonnelExposure.Get(reserve));
        Assert.Equal(100, reserve.Company.Composition!.Manpower.Current);
    }

        // T1 et T2. On compare des suites prolongées. Un événement réel
    // peut n'avoir besoin que du premier nombre de sa suite.
    [Fact]
    public void EncounterSalvoStreamsDoNotOverlap() =>
        CheckStreams(TacticalDirectFireSystem.SalvoSeed);

    [Fact]
    public void EncounterTargetStreamsDoNotOverlap() =>
        CheckStreams(TacticalDirectFireSystem.TargetSeed);

    private static void CheckStreams(Func<ulong, int, ulong> derive)
    {
        for (int i = 0; i < 168; i++)
        {
            ulong phase = DeterministicRandom.Hash(12345, i);
            var seen = new HashSet<ulong>();
            for (int rank = 0; rank < 3; rank++)
            {
                ulong state = derive(phase, rank);
                for (int draw = 0; draw < 8; draw++)
                    Assert.True(seen.Add(DeterministicRandom.NextUInt64(ref state)));
            }
        }
    }

    [Fact]
    public void EncounterSeedsKeepFirstRankAndSeparateDomains()
    {
        // Même entrée pour isoler l'effet du domaine.
        const ulong seed = 42;
        Assert.Equal(seed, TacticalDirectFireSystem.SalvoSeed(seed, 0));
        Assert.Equal(seed, TacticalDirectFireSystem.TargetSeed(seed, 0));
        for (int rank = 1; rank <= 2; rank++)
        {
            Assert.Equal(DeterministicRandom.Hash(seed, 0x53414C56, rank),
                TacticalDirectFireSystem.SalvoSeed(seed, rank));
            Assert.Equal(DeterministicRandom.Hash(seed, 0x45464654, rank),
                TacticalDirectFireSystem.TargetSeed(seed, rank));
        }
    }

    [Fact]
    public void EncounterNeighbouringBinomialSamplesAreWeaklyCorrelated()
    {
        // Un défaut de dépendance peut laisser les deux moyennes intactes.
        const int count = 100_000;
        double sx = 0, sy = 0, xx = 0, yy = 0, xy = 0;
        for (int i = 0; i < count; i++)
        {
            ulong phase = DeterministicRandom.Hash(12345, i);
            double x = TacticalImpactResolver.SampleBinomial(40, 0.1,
                TacticalDirectFireSystem.SalvoSeed(phase, 0));
            double y = TacticalImpactResolver.SampleBinomial(40, 0.1,
                TacticalDirectFireSystem.SalvoSeed(phase, 1));
            sx += x;
            sy += y;
            xx += x * x;
            yy += y * y;
            xy += x * y;
        }

        double r = (count * xy - sx * sy)
            / Math.Sqrt((count * xx - sx * sx) * (count * yy - sy * sy));
        Assert.InRange(sx / count, 3.96, 4.04);
        Assert.InRange(sy / count, 3.96, 4.04);
        Assert.InRange(Math.Abs(r), 0, 0.02);
    }

        [Fact]
    public void HourlyPhaseSeedsUseDistinctHashedDomains()
    {
        const ulong baseSeed = 42;
        const ulong highBitBase = baseSeed ^ (1UL << 62);
        const long hour = 7;
        const long highBitHour = hour | (1L << 60);

        ulong contacts = TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, hour);
        ulong effects = TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour);

        Assert.Equal(DeterministicRandom.Hash(baseSeed, 0x434E5443, hour), contacts);
        Assert.Equal(DeterministicRandom.Hash(baseSeed, 0x45464650, hour), effects);
        Assert.NotEqual(contacts, effects);
        Assert.NotEqual(contacts, TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(highBitBase, hour));
        Assert.NotEqual(contacts, TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, highBitHour));
        Assert.NotEqual(effects, TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(highBitBase, hour));
        Assert.NotEqual(effects, TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, highBitHour));
    }

    [Fact]
    public void RankZeroContactAndEffectStreamsDoNotCollideAcrossPhases()
    {
        // Vérifie l'absence de collision au rang zéro avec les constantes XOR des resolveurs.
        const ulong baseSeed = 12345;
        const ulong c1 = 0xA0761D6478BD642FUL;
        const ulong c2 = 0xE7037ED1A0B428DBUL;
        const ulong c3 = 0x8EBC6AF09C88C6E3UL;

        for (long hour = 1; hour <= 168; hour++)
        {
            ulong salvo0 = TacticalDirectFireSystem.SalvoSeed(
                TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, hour), 0);
            ulong target0 = TacticalDirectFireSystem.TargetSeed(
                TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour), 0);

            ulong[] starts =
            [
                salvo0, salvo0 ^ c1, salvo0 ^ c2,
                target0 ^ c1, target0 ^ c2, target0 ^ c3
            ];

            var seen = new HashSet<ulong>();
            foreach (ulong start in starts)
            {
                ulong state = start;
                for (int draw = 0; draw < 8; draw++)
                    Assert.True(seen.Add(DeterministicRandom.NextUInt64(ref state)));
            }
        }
    }

    [Fact]
    public void RankZeroConsecutiveHourKilledStreamsAreWeaklyCorrelated()
    {
        const ulong baseSeed = 12345;
        const ulong c2 = 0xE7037ED1A0B428DBUL;
        const int count = 100_000;
        double sx = 0, sy = 0, xx = 0, yy = 0, xy = 0;

        for (long hour = 1; hour <= count; hour++)
        {
            ulong a = TacticalDirectFireSystem.TargetSeed(
                TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour), 0) ^ c2;
            ulong b = TacticalDirectFireSystem.TargetSeed(
                TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour + 1), 0) ^ c2;
            double x = TacticalImpactResolver.SampleBinomial(40, 0.1, a);
            double y = TacticalImpactResolver.SampleBinomial(40, 0.1, b);
            sx += x;
            sy += y;
            xx += x * x;
            yy += y * y;
            xy += x * y;
        }

        double r = (count * xy - sx * sy)
            / Math.Sqrt((count * xx - sx * sx) * (count * yy - sy * sy));
        Assert.InRange(sx / count, 3.96, 4.04);
        Assert.InRange(sy / count, 3.96, 4.04);
        Assert.InRange(Math.Abs(r), 0, 0.02);
    }

    [Fact]
    public void RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases()
    {
        var s = CreateScenario(killedProbability: 0.3, woundedProbability: 0.3);
        const ulong baseSeed = 12345;

        s.Engine.Tick();
        long h1 = s.Engine.Clock.CurrentHour;
        ulong c1 = s.Battle.DirectFire.LastPersonnelPhase!.Seed;
        ulong e1 = s.Battle.DirectFire.LastPersonnelEffectsPhase!.Seed;
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, h1), c1);
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, h1), e1);
        Assert.NotEqual(c1, e1);

        s.Engine.Tick();
        long h2 = s.Engine.Clock.CurrentHour;
        ulong c2 = s.Battle.DirectFire.LastPersonnelPhase!.Seed;
        ulong e2 = s.Battle.DirectFire.LastPersonnelEffectsPhase!.Seed;
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, h2), c2);
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, h2), e2);
        Assert.NotEqual(c1, c2);
        Assert.NotEqual(e1, e2);
    }
    
    [Fact]
    public void EncounterTargetsFollowFirstAppearanceByReference()
    {
        var s = CreateScenario(secondShooter: true, killedProbability: 0.3, testRadius: 1);
        s.Signatures.Set(s.French, new TacticalUnitSignature(
            TacticalActivity.Stationary, TacticalConcealment.None));
        Assert.Equal(s.French.Company.Id, s.German.Company.Id);
        // Éviter les probabilités égales à 0 ou 1 dans ce témoin de dérivation.
        s.Battle.PersonnelExposure.Set(s.French, new TacticalPersonnelExposure(25, 75, 0, 5));
        s.Battle.PersonnelExposure.Set(s.German, new TacticalPersonnelExposure(25, 75, 0, 100));
        s.Engine.Tick();

        var fire = s.Battle.DirectFire;
        var contacts = fire.LastPersonnelPhase!;
        var effects = fire.LastPersonnelEffectsPhase!;
        Assert.Collection(contacts.Events,
            e => Assert.Same(s.German, e.RealTarget),
            e => Assert.Same(s.French, e.RealTarget),
            e => Assert.Same(s.German, e.RealTarget));
        Assert.Collection(contacts.Targets,
            t => Assert.Same(s.German, t.Target),
            t => Assert.Same(s.French, t.Target));
        Assert.Equal(contacts.Events[0].ContactEvents + contacts.Events[2].ContactEvents,
            contacts.Targets[0].ContactEvents);

        // Vérifier aussi les deux appels réels, au-delà des méthodes de dérivation.
        for (int i = 0; i < contacts.Events.Count; i++)
        {
            var e = contacts.Events[i];
            ulong seed = TacticalDirectFireSystem.SalvoSeed(contacts.Seed, i);
            Assert.Equal(TacticalImpactResolver.SampleBinomial(
                e.RoundsExpended, e.ProbabilityPerRound, seed), e.ContactEvents);
        }
        Assert.Equal(2, effects.Targets.Count);
        for (int i = 0; i < contacts.Targets.Count; i++)
        {
            ulong seed = TacticalDirectFireSystem.TargetSeed(effects.Seed, i);
            Assert.Equal(TacticalPersonnelEffectResolver.Resolve(contacts.Targets[i],
                new TacticalPersonnelEffectProfile(0.3, 0), seed), effects.Targets[i]);
        }
    }

    [Fact]
    public void EncounterExtraCapturesLeaveTheReplayUnchanged()
    {
        using var first = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        using var replay = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        Assert.True(first.IsActive);
        Assert.Null(first.LastEncounter);
        Assert.Null(replay.LastEncounter);
        for (int hour = 1; hour <= 32 && first.IsActive; hour++)
        {
            // Seule la deuxième partie reçoit ces lectures entre les heures.
            _ = replay.Capture();
            _ = replay.CaptureOverview();
            first.Advance();
            replay.Advance();
            var report = Assert.IsType<TacticalEncounterReport>(first.LastEncounter);
            Assert.Equal(hour, report.Hour);
            Assert.Equal(report, replay.LastEncounter);
            Assert.Equal(first.IsActive, replay.IsActive);
            Assert.Equal(first.Tracking.Position, replay.Tracking.Position);
            Assert.Equal(first.CaptureOverview().Markers.ToArray(),
                replay.CaptureOverview().Markers.ToArray());
        }
    }
        // Même lecture que dans la rencontre, alimentée par les phases du vrai tick.
    private static TacticalEncounterReport ReadEncounter(Scenario s)
    {
        var fire = s.Battle.DirectFire;
        long hour = s.Engine.Clock.CurrentHour;
        Assert.Equal(hour, fire.LastPersonnelPhase?.Hour);
        Assert.Equal(hour, fire.LastPersonnelEffectsPhase?.Hour);
        var capture = TacticalEncounterHour.Capture(hour, s.FrenchDivision, s.GermanDivision,
            s.Orchestrator.LastResult, fire.LastPhase, fire.LastCasualtyPhase);
        Assert.NotNull(capture);
        return capture.Report;
    }

    [Fact]
    public void EncounterRealLossesReachTheCompanyExactlyOnce()
    {
        var s = CreateScenario(killedProbability: 0.3, woundedProbability: 0.4);
        var pool = s.German.Company.Composition!.Manpower;
        int before = pool.Current;
        s.Engine.Tick();

        var fire = s.Battle.DirectFire;
        var contact = Assert.Single(fire.LastPersonnelPhase!.Events);
        var effect = Assert.Single(fire.LastPersonnelEffectsPhase!.Targets);
        var applied = Assert.Single(fire.LastCasualtyPhase!.Companies);
        Assert.Same(s.German, contact.RealTarget);
        Assert.Same(s.German, effect.Target);
        Assert.Same(s.German, applied.Target);
        Assert.True(contact.ContactEvents > 0);
        Assert.Equal(contact.ContactEvents, effect.ContactEvents);
        Assert.True(effect.Killed > 0 && effect.WoundedUnavailable > 0);
        Assert.Equal(effect.Killed, applied.Casualties.KilledInAction);
        Assert.Equal(effect.WoundedUnavailable, applied.Casualties.WoundedInAction);
        int expected = before - effect.Killed - effect.WoundedUnavailable;
        Assert.Equal((before, expected), (applied.AvailableBefore, applied.AvailableAfter));
        Assert.Equal(expected, pool.Current);
        var report = ReadEncounter(s);
        Assert.Equal(expected, report.Amber.Available);
        Assert.Equal(report, ReadEncounter(s));
        Assert.Equal(expected, pool.Current);
    }

    [Fact]
    public void EncounterThreeGroupsReachOnlyTheAffectedDivision()
    {
        // Répartition propre au test, pour exercer les trois groupes en une heure.
        var s = CreateScenario(killedProbability: 0.3, woundedProbability: 0.4, testRadius: 1,
            defenseProfile: new TacticalDefenseProfile(1, 1, 1, 0, 0, 0,
                shelterInterceptionFraction: 0, reserveDepthMeters: 3, reserveDefiladeFraction: 0));
        s.Battle.PersonnelExposure.Set(s.German, new TacticalPersonnelExposure(25, 35, 40, 200));
        s.Engine.Tick();

        var fire = s.Battle.DirectFire;
        var e = Assert.Single(fire.LastPersonnelEffectsPhase!.Targets);
        Assert.True(e.Killed + e.WoundedUnavailable > 0);
        Assert.True(e.Sheltered.TotalOperationalCasualties > 0);
        Assert.True(e.Reserve.TotalOperationalCasualties > 0);
        int killed = e.Killed + e.Sheltered.Killed + e.Reserve.Killed;
        int wounded = e.WoundedUnavailable + e.Sheltered.WoundedUnavailable + e.Reserve.WoundedUnavailable;
        int remaining = 100 - killed - wounded;
        var a = Assert.Single(fire.LastCasualtyPhase!.Companies);
        Assert.Equal(e.Sheltered.TotalOperationalCasualties, a.ShelteredLosses);
        Assert.Equal(e.Reserve.TotalOperationalCasualties, a.ReserveLosses);
        Assert.Equal((killed, wounded), (a.Casualties.KilledInAction, a.Casualties.WoundedInAction));
        var result = s.Orchestrator.LastResult!.Value;
        Assert.Equal((killed, wounded), (result.Killed, result.Wounded));
        var totals = s.GermanDivision.GetCurrentResourceTotals().Personnel;
        Assert.Equal((killed, wounded, remaining),
            (totals.KilledInAction, totals.WoundedUnavailable, totals.Available));
        Assert.Equal(remaining, s.German.Company.Composition!.Manpower.Current);
        var report = ReadEncounter(s);
        Assert.Equal(new TacticalSideReport(1, 1, 0, 0, 100), report.Azure);
        Assert.Equal(new TacticalSideReport(0, 0, killed, wounded, remaining), report.Amber);
    }

    [Fact]
    public void EncounterSalvoCanLeaveBothSidesIntact()
    {
        // Le témoin produit des contacts sans incapacité durable.
        var s = CreateScenario(killedProbability: 0);
        s.Engine.Tick();
        var fire = s.Battle.DirectFire;
        Assert.Single(fire.LastPhase!.Events);
        Assert.True(Assert.Single(fire.LastPersonnelPhase!.Events).ContactEvents > 0);
        Assert.Equal(0, Assert.Single(fire.LastPersonnelEffectsPhase!.Targets).TotalOperationalCasualties);
        Assert.Equal(0, Assert.Single(fire.LastCasualtyPhase!.Companies).Casualties.Total);
        var report = ReadEncounter(s);
        Assert.Equal(new TacticalSideReport(1, 1, 0, 0, 100), report.Azure);
        Assert.Equal(new TacticalSideReport(0, 0, 0, 0, 100), report.Amber);
        Assert.Equal(report, ReadEncounter(s));
        Assert.Equal(100, s.German.Company.Composition!.Manpower.Current);
    }
    
    [Fact]
    public void Tick_AutomaticallyExecutesCompleteTacticalPipeline()
    {
        var s = CreateScenario();

        s.Engine.Tick();

        Assert.Equal(2, s.Engine.Clock.CurrentHour);

        var result = s.Orchestrator.LastResult!.Value;

        Assert.Equal(2, result.Hour);
        Assert.Equal(1, result.OrdersIssued);
        Assert.Equal(1, result.SalvosFired);
        Assert.Equal(30, result.RoundsExpended);

        Assert.Equal(
            2, s.Battle.DirectFire.LastPhase!.Hour);

        Assert.Equal(
            2, s.Battle.DirectFire.LastPersonnelPhase!.Hour);

        Assert.Equal(
            2, s.Battle.DirectFire
                .LastPersonnelEffectsPhase!.Hour);

        Assert.Equal(
            2, s.Battle.DirectFire.LastCasualtyPhase!.Hour);
    }

    [Fact]
    public void Casualties_PropagateWithoutLegacyDoubleCounting()
    {
        var s = CreateScenario();

        int initialGerman = s.GermanDivision
            .GetCurrentResourceTotals().Personnel.Available;

        double germanOrganization =
            s.GermanDivision.Organization;

        s.Engine.Tick();

        var result = s.Orchestrator.LastResult!.Value;

        Assert.True(result.Killed > 0);
        Assert.Equal(0, result.Wounded);

        int available = s.GermanDivision
            .GetCurrentResourceTotals().Personnel.Available;

        Assert.Equal(initialGerman - result.Killed, available);

        Assert.Equal(
            available,
            s.German.Company.Composition!.Manpower.Current);

        Assert.Equal(
            available,
            s.GermanDivision.Battalions[0]
                .GetResourceTotals().Personnel.Available);

        // Le moteur operationnel n'applique pas
        // une seconde perte d'organisation ou d'hommes.
        Assert.Equal(
            germanOrganization,
            s.GermanDivision.Organization);

        Assert.Equal(
            970,
            s.FrenchDivision.GetCurrentResourceTotals()
                .Ammunition.SmallArms);
    }

    [Fact]
    public void NoTargetSignature_ProducesCompletedEmptyPhase()
    {
        var s = CreateScenario(
            targetHasSignature: false);

        s.Engine.Tick();

        var result = s.Orchestrator.LastResult!.Value;

        Assert.Equal(0, result.OrdersIssued);
        Assert.Equal(0, result.SalvosFired);
        Assert.Equal(0, result.RoundsExpended);
        Assert.Equal(0, result.Killed);
        Assert.Equal(0, result.Wounded);

        Assert.Empty(
            s.Battle.DirectFire.LastCasualtyPhase!.Companies);

        Assert.Equal(
            100,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);
    }

    [Fact]
    public void TargetOutsideDetectionRange_IsNotFiredUpon()
    {
        var s = CreateScenario(
            visualRange: 10);

        s.Engine.Tick();

        Assert.Equal(
            0,
            s.Orchestrator.LastResult!.Value.SalvosFired);

        Assert.Equal(
            1000,
            s.FrenchDivision.GetCurrentResourceTotals()
                .Ammunition.SmallArms);
    }

    [Fact]
    public void NoExposedShooters_ProduceNoFireOrders()
    {
        var s = CreateScenario(
            frenchExposed: 0);

        s.Engine.Tick();

        Assert.Equal(
            0,
            s.Orchestrator.LastResult!.Value.SalvosFired);

        Assert.Equal(
            100,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);
    }

    [Fact]
    public void ConsecutiveTicks_UseSurvivingPopulation()
    {
        var s = CreateScenario();

        s.Engine.Tick();

        int afterFirst =
            s.German.Company.Composition!.Manpower.Current;

        Assert.InRange(afterFirst, 1, 99);

        // La repartition a ete automatiquement
        // synchronisee avec les hommes survivants.
        var exposure = s.Battle.PersonnelExposure.Get(
            s.German);

        Assert.Equal(afterFirst, exposure.Total);
        Assert.Equal(afterFirst, exposure.Exposed);

        s.Engine.Tick();

        int afterSecond =
            s.German.Company.Composition!.Manpower.Current;

        Assert.Equal(3, s.Engine.Clock.CurrentHour);
        Assert.InRange(afterSecond, 0, afterFirst);

        Assert.Equal(
            afterSecond,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);

        Assert.Equal(
            940,
            s.FrenchDivision.GetCurrentResourceTotals()
                .Ammunition.SmallArms);
    }

    [Fact]
    public void MissingPosition_StopsTickBeforeChangingResources()
    {
        var s = CreateScenario(placeFrench: false);

        long hourBefore = s.Engine.Clock.CurrentHour;

        var frenchBefore =
            s.FrenchDivision.GetCurrentResourceTotals();

        var germanBefore =
            s.GermanDivision.GetCurrentResourceTotals();

        Assert.Throws<InvalidOperationException>(() =>
            s.Engine.Tick());

        Assert.Equal(
            hourBefore,
            s.Engine.Clock.CurrentHour);

        Assert.Equal(
            frenchBefore,
            s.FrenchDivision.GetCurrentResourceTotals());

        Assert.Equal(
            germanBefore,
            s.GermanDivision.GetCurrentResourceTotals());

        Assert.Null(s.Battle.DirectFire.LastPhase);
    }

    [Fact]
    public void SameHour_CannotBeOrchestratedTwice()
    {
        var s = CreateScenario();

        s.Engine.Tick();

        Assert.Throws<InvalidOperationException>(() =>
            s.Orchestrator.Run(2));
    }

    [Fact]
    public void ForeignOrDuplicateOrchestrator_IsRejected()
    {
        var owner = CreateScenario();
        var foreign = CreateScenario();

        Assert.Throws<InvalidOperationException>(() =>
            owner.Engine.Engagements.RegisterTacticalOrchestrator(
                foreign.Orchestrator));

        Assert.Throws<InvalidOperationException>(() =>
            owner.Engine.Engagements.RegisterTacticalOrchestrator(
                owner.Orchestrator));
    }

    [Fact]
    public void TacticalBattleWithoutOrchestrator_RemainsManual()
    {
        var s = CreateScenario(
            registerOrchestrator: false);

        Assert.Throws<InvalidOperationException>(() =>
            s.Engine.Tick());

        Assert.Equal(1, s.Engine.Clock.CurrentHour);
        Assert.Null(s.Battle.DirectFire.LastPhase);
    }

    [Fact]
    public void ZeroLethality_ConsumesRoundsButNotPersonnel()
    {
        var s = CreateScenario(
            killedProbability: 0);

        s.Engine.Tick();

        Assert.Equal(
            30,
            s.Orchestrator.LastResult!.Value.RoundsExpended);

        Assert.Equal(
            0,
            s.Orchestrator.LastResult!.Value.Killed);

        Assert.Equal(
            100,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);

        Assert.Equal(
            970,
            s.FrenchDivision.GetCurrentResourceTotals()
                .Ammunition.SmallArms);
    }



    [Fact]
    public void SuppressionReducesFireInFollowingTick()
    {
        var s = CreateScenario(
            killedProbability: 0,
            enableSuppression: true);

        // Les deux camps deviennent observables.
        // Ils pourront donc tous les deux tirer.
        s.Signatures.Set(
            s.French,
            new TacticalUnitSignature(
                TacticalActivity.Stationary,
                TacticalConcealment.None));

        s.Engine.Tick();

        var first = s.Orchestrator.LastResult!.Value;

        Assert.Equal(2, first.SalvosFired);
        Assert.Equal(60, first.RoundsExpended);
        Assert.Null(s.Orchestrator.LastCohesionPhase);

        // Les deux compagnies ont ete prises sous le feu.
        Assert.True(
            s.Battle.Suppression.GetProjectedPressure(
                s.French, 3,
                new TacticalSuppressionProfile(10, 2, 10, 0.8)) > 0);

        s.Engine.Tick();

        var second = s.Orchestrator.LastResult!.Value;

        Assert.Equal(3, second.Hour);

        Assert.True(
            second.RoundsExpended < first.RoundsExpended);

        // Aucune perte humaine : la baisse provient
        // uniquement de la suppression.
        Assert.Equal(
            100,
            s.FrenchDivision.GetCurrentResourceTotals()
                .Personnel.Available);

        Assert.Equal(
            100,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);
    }




    [Fact]
    public void SustainedTacticalFireDegradesCompanyCohesionAcrossTicks()
    {
        var s = CreateScenario(
            killedProbability: 0,
            enableSuppression: true,
            enableCohesion: true);

        // Heure 2 : premiere salve.
        s.Engine.Tick();

        Assert.Equal(2, s.Engine.Clock.CurrentHour);

        Assert.Equal(
            100,
            s.Battle.Cohesion.Get(s.German));

        Assert.Equal(
            100,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);

        var firstPhase = Assert.IsType<TacticalCohesionPhaseResult>(
            s.Orchestrator.LastCohesionPhase);
        Assert.Equal(2, firstPhase.Hour);
        var firstReports = firstPhase.Companies.ToArray();

        // Heure 3 : feu continu sur la meme compagnie.
        // La suppression preexistante provoque
        // maintenant une perte de cohesion.
        s.Engine.Tick();

        Assert.Equal(3, s.Engine.Clock.CurrentHour);

        var secondPhase = Assert.IsType<TacticalCohesionPhaseResult>(
            s.Orchestrator.LastCohesionPhase);
        Assert.Equal(3, secondPhase.Hour);
        Assert.NotSame(firstPhase, secondPhase);
        Assert.Equal(firstReports, firstPhase.Companies);

        double germanCohesion =
            s.Battle.Cohesion.Get(s.German);

        Assert.InRange(germanCohesion, 0, 99.999);

        // Le defenseur est desorganise, mais il
        // n'a perdu aucun homme dans ce scenario.
        Assert.Equal(
            100,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);

        // La compagnie francaise n'a pas subi de feu.
        Assert.Equal(
            100,
            s.Battle.Cohesion.Get(s.French));

        // La baisse de cohesion reduit les armes
        // qui pourront etre engagees ensuite.
        var profile = new TacticalCohesionProfile(
            lossPerCasualtyPercent: 1.5,
            sustainedSuppressionThreshold: 40,
            lossPerExcessPressurePoint: 0.1,
            recoveryPerQuietHour: 3,
            recoverySuppressionCeiling: 20,
            maxFireReductionFraction: 0.5);

        int effectiveWeapons =
            s.Battle.Cohesion.GetEffectiveWeapons(
                s.German,
                availableWeapons: 10,
                profile);

        Assert.True(effectiveWeapons < 10);

        // Les armes physiques n'ont pas disparu.
        Assert.Equal(
            100,
            s.German.Company.Composition!
                .InfantryEquipment.Current);

        // Une seule compagnie tire dans le scenario :
        // 30 cartouches par heure.
        Assert.Equal(
            940,
            s.FrenchDivision.GetCurrentResourceTotals()
                .Ammunition.SmallArms);
    }


    [Fact]
    public void HourlyTickProducesBattalionAssessment()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true,
            enableBattalionAssessment: true);

        var battalion = s.German.Company.ParentBattalion!;

        s.Battle.BattalionAssessments.SetPrioritySector(
            battalion,
            s.German.Sector);

        // Le tick produit d'abord les consequences
        // aux compagnies puis les bilans de bataillons.
        s.Engine.Tick();

        Assert.Equal(2, s.Engine.Clock.CurrentHour);

        var reports = s.Orchestrator.LastBattalionAssessments;

        // Un bataillon francais, un bataillon allemand.
        Assert.Equal(2, reports.Count);

        var german = Assert.Single(reports, r =>
            ReferenceEquals(r.Battalion, battalion));

        int available =
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available;

        Assert.Equal(available, german.AvailablePersonnel);

        Assert.Equal(
            s.Battle.Cohesion.Get(s.German),
            german.Cohesion,
            6);

        Assert.Equal(
            german.Cohesion * available / 100.0,
            german.CombatReadiness,
            6);

        Assert.Equal(
            german.CombatReadiness,
            german.PrioritySectorReadiness!.Value,
            6);

        Assert.NotEqual(
            TacticalBattalionMissionStatus.Unassigned,
            german.MissionStatus);

        // L'evaluation ne cree aucune perte supplementaire.
        Assert.Equal(
            available,
            s.German.Company.Composition!.Manpower.Current);
    }

    [Fact]
    public void ConsecutiveTicksRefreshBattalionAssessment()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true,
            enableBattalionAssessment: true);

        var battalion = s.German.Company.ParentBattalion!;

        s.Battle.BattalionAssessments.SetPrioritySector(
            battalion,
            s.German.Sector);

        s.Engine.Tick();

        var first = Assert.Single(
            s.Orchestrator.LastBattalionAssessments,
            r => ReferenceEquals(r.Battalion, battalion));

        s.Engine.Tick();

        var second = Assert.Single(
            s.Orchestrator.LastBattalionAssessments,
            r => ReferenceEquals(r.Battalion, battalion));

        Assert.Equal(3, s.Engine.Clock.CurrentHour);

        // Les effectifs et la cohesion reels sont
        // relus apres chaque heure de combat.
        Assert.True(
            second.AvailablePersonnel <= first.AvailablePersonnel);

        Assert.Equal(
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available,
            second.AvailablePersonnel);

        Assert.Equal(
            s.Battle.Cohesion.Get(s.German),
            second.Cohesion,
            6);

        Assert.True(
            second.CombatReadiness <= first.CombatReadiness);

        // Le bilan de l'heure precedente reste une
        // photographie, et n'est pas modifie en place.
        Assert.Equal(
            first.AvailablePersonnel,
            first.AvailablePersonnel);
    }




    [Fact]
    public void ConsecutiveTicksConfirmRuptureAndRequestWithdrawal()
    {
        var s = CreateScenario(
            killedProbability: 0,
            enableSuppression: true,
            enableCohesion: true,
            enableBattalionAssessment: true,
            enableBattalionReactions: true);

        var battalion = s.German.Company.ParentBattalion!;
        var initialSector = s.German.Sector;

        s.Battle.BattalionAssessments.SetPrioritySector(
            battalion,
            s.German.Sector);

        // Preparer une compagnie fortement affaiblie
        // AVANT le premier tick de ce test.
        var pool = s.German.Company.Composition!.Manpower;

        pool.ApplyCasualties(new PersonnelCasualtyReport(
            KilledInAction: 80,
            WoundedInAction: 0,
            MissingOrCaptured: 0));

        // Mettre en accord l'exposition avec
        // les vingt survivants.
        s.Battle.PersonnelExposure.Set(
            s.German,
            new TacticalPersonnelExposure(
                exposed: 20,
                sheltered: 0,
                reserve: 0,
                exposedDepthMeters: 1));

        // Heure 2 : incapacite critique observee.
        s.Engine.Tick();

        var first = s.Orchestrator.LastBattalionReactionPhase!;

        var firstReport = Assert.Single(
            first.Battalions,
            r => ReferenceEquals(r.Battalion, battalion));

        Assert.Equal(
            TacticalBattalionFrontState.Threatened,
            firstReport.State);

        Assert.Equal(1, firstReport.ConsecutiveCriticalHours);

        Assert.Equal(
            TacticalBattalionReactionType.Reorganize,
            Assert.Single(
                first.Requests,
                r => ReferenceEquals(
                    r.Battalion, battalion)).Type);

        // Heure 3 : seconde confirmation.
        s.Engine.Tick();

        var second = s.Orchestrator.LastBattalionReactionPhase!;

        var secondReport = Assert.Single(
            second.Battalions,
            r => ReferenceEquals(r.Battalion, battalion));

        Assert.Equal(
            TacticalBattalionFrontState.RuptureConfirmed,
            secondReport.State);

        Assert.Equal(2, secondReport.ConsecutiveCriticalHours);

        // Aucun reserviste dans ce bataillon :
        // le commandement recoit une demande de repli.
        var request = Assert.Single(
            second.Requests,
            r => ReferenceEquals(r.Battalion, battalion));

        Assert.Equal(
            TacticalBattalionReactionType.RequestWithdrawal,
            request.Type);

        // Mais la bataille n'a pas physiquement
        // deplace ou rompu toute la division.
        Assert.Same(initialSector, s.German.Sector);
        Assert.False(s.GermanDivision.IsBroken);

        // Les pertes preparees en amont ne sont
        // pas appliquees une seconde fois.
        Assert.Equal(20, pool.Current);

        Assert.Equal(
            20,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);
    }




    [Fact]
    public void InstrumentedTickRecordsExecutedPhases()
    {
        var recorder = new TacticalPhaseTimingRecorder();

        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true,
            enableBattalionAssessment: true,
            enableBattalionReactions: true,
            timingRecorder: recorder);

        s.Engine.Tick();

        var measurements = recorder.Snapshot();

        var expectedPhases = new[]
        {
            TacticalBenchmarkPhase.Validation,
            TacticalBenchmarkPhase.MobileParticipantPreparation,
            TacticalBenchmarkPhase.Detection,
            TacticalBenchmarkPhase.FireOrderPlanning,
            TacticalBenchmarkPhase.FireExecution,
            TacticalBenchmarkPhase.PersonnelContacts,
            TacticalBenchmarkPhase.PersonnelEffects,
            TacticalBenchmarkPhase.CasualtyApplication,
            TacticalBenchmarkPhase.ExposureReconciliation,
            TacticalBenchmarkPhase.Suppression,
            TacticalBenchmarkPhase.Cohesion,
            TacticalBenchmarkPhase.BattalionAssessment,
            TacticalBenchmarkPhase.BattalionReactions
        };

        Assert.Equal(
            expectedPhases.Length,
            measurements.Count);

        foreach (var phase in expectedPhases)
        {
            var measurement = Assert.Single(
                measurements,
                m => m.Phase == phase);

            Assert.Equal(1, measurement.Calls);

            Assert.True(double.IsFinite(
                measurement.Milliseconds));

            Assert.True(measurement.Milliseconds >= 0);

            Assert.True(measurement.AllocatedBytes >= 0);
        }
    }

    [Fact]
    public void InstrumentationDoesNotChangeMilitaryResults()
    {
        var recorder = new TacticalPhaseTimingRecorder();

        var normal = CreateScenario(
            enableSuppression: true,
            enableCohesion: true,
            enableBattalionAssessment: true);

        var measured = CreateScenario(
            enableSuppression: true,
            enableCohesion: true,
            enableBattalionAssessment: true,
            timingRecorder: recorder);

        normal.Engine.Tick();
        measured.Engine.Tick();

        Assert.Equal(
            normal.Orchestrator.LastResult,
            measured.Orchestrator.LastResult);

        Assert.Equal(
            normal.French.Company.Composition!.Manpower.Current,
            measured.French.Company.Composition!.Manpower.Current);

        Assert.Equal(
            normal.German.Company.Composition!.Manpower.Current,
            measured.German.Company.Composition!.Manpower.Current);

        Assert.Equal(
            normal.French.Company.Composition!.Ammunition
                .GetAvailable(AmmunitionType.SmallArms),
            measured.French.Company.Composition!.Ammunition
                .GetAvailable(AmmunitionType.SmallArms));

        Assert.Equal(
            normal.Battle.Cohesion.Get(normal.French),
            measured.Battle.Cohesion.Get(measured.French));

        Assert.Equal(
            normal.Battle.DirectFire.LastPhase!.Events.Count,
            measured.Battle.DirectFire.LastPhase!.Events.Count);

        Assert.NotEmpty(recorder.Snapshot());
    }


    [Fact]
    public void FailedHourKeepsLastCompletedCohesionPhase()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);
        s.Engine.Tick();
        var previous = Assert.IsType<TacticalCohesionPhaseResult>(
            s.Orchestrator.LastCohesionPhase);

        // Preparer la suppression de l'heure suivante pour provoquer
        // un rejet apres le tir et l'application des pertes.
        long hour = previous.Hour + 1;
        s.Battle.Suppression.ApplyHour(
            hour, Array.Empty<TacticalSuppressionThreat>(),
            new TacticalSuppressionProfile(10, 2, 10, 0.8));

        Assert.Throws<InvalidOperationException>(() =>
            s.Orchestrator.Run(hour));

        Assert.Equal(hour, s.Battle.DirectFire.LastCasualtyPhase!.Hour);
        Assert.Equal(previous.Hour, s.Orchestrator.LastResult!.Value.Hour);
        Assert.Same(previous, s.Orchestrator.LastCohesionPhase);
    }

    [Fact]
    public void CompanyCohesionSurvivesTwoDistinctEngineEngagements()
    {
        var s = CreateScenario(enableSuppression: true, enableCohesion: true);
        var company = s.German.Company;
        int initialManpower = company.Composition!.Manpower.Current;
        double divisionOrganization = s.GermanDivision.Organization;
        var suppressionProfile = new TacticalSuppressionProfile(10, 2, 10, 0.8);
        var cohesionProfile = new TacticalCohesionProfile(1.5, 40, 0.1, 3, 20, 0.5);

        s.Engine.Tick();

        var firstEngagement = s.Battle.Engagement;
        var firstPhase = Assert.IsType<TacticalCohesionPhaseResult>(
            s.Orchestrator.LastCohesionPhase);
        var firstReports = firstPhase.Companies.ToArray();
        var firstCompanyReport = Assert.Single(firstPhase.Companies,
            report => ReferenceEquals(report.Company, s.German));
        var firstCasualty = Assert.Single(
            s.Battle.DirectFire.LastCasualtyPhase!.Companies,
            report => ReferenceEquals(report.Target, s.German));
        Assert.True(firstCasualty.Casualties.Total > 0);
        Assert.Equal(initialManpower - firstCasualty.Casualties.Total,
            company.Composition.Manpower.Current);
        Assert.True(company.Cohesion < 100);
        Assert.Equal(company.Cohesion, firstCompanyReport.CohesionAfter);
        Assert.True(s.Battle.Suppression.GetProjectedPressure(
            s.German, firstPhase.Hour, suppressionProfile) > 0);

        double inheritedCohesion = company.Cohesion;
        int inheritedManpower = company.Composition.Manpower.Current;
        var inheritedResources = s.GermanDivision.GetCurrentResourceTotals();

        // Provoquer la cloture par les regles operationnelles existantes.
        s.FrenchDivision.LoseOrganization(s.FrenchDivision.Organization);
        Assert.True(s.FrenchDivision.IsBroken);
        s.Engine.Tick();

        Assert.False(firstEngagement.IsActive);
        Assert.Equal(s.Engine.Clock.CurrentHour, firstEngagement.EndHour);
        Assert.Same(s.GermanDivision.Country, firstEngagement.WinnerCountry);
        Assert.Same(firstEngagement, Assert.Single(s.Engine.Engagements.EndedThisTick));
        Assert.Equal(firstEngagement.Id,
            Assert.Single(s.Engine.Engagements.History.Reports).EngagementId);
        Assert.Empty(s.Engine.Engagements.ActiveEngagements);
        Assert.Null(s.GermanDivision.CurrentEngagement);
        Assert.Equal(inheritedCohesion, company.Cohesion);
        Assert.Equal(inheritedResources, s.GermanDivision.GetCurrentResourceTotals());
        Assert.Same(firstPhase, s.Orchestrator.LastCohesionPhase);
        Assert.Throws<InvalidOperationException>(() =>
            s.Engine.Engagements.AttachTacticalBattle(s.Battle));

        var province = s.GermanDivision.CurrentProvince!;
        var reinforcement = MakeDivision(s.FrenchDivision.Country!, province);
        var newFrenchCompany = reinforcement.Battalions[0].Companies[0];
        Assert.Equal(100, newFrenchCompany.Cohesion);
        s.Engine.AddDivision(reinforcement);

        // Le nouveau combat est cree en fin de tick, avant tout tir.
        s.Engine.Tick();

        var secondEngagement = Assert.Single(s.Engine.Engagements.ActiveEngagements);
        Assert.NotSame(firstEngagement, secondEngagement);
        Assert.NotEqual(firstEngagement.Id, secondEngagement.Id);
        Assert.Same(secondEngagement, s.GermanDivision.CurrentEngagement);
        Assert.Same(secondEngagement, reinforcement.CurrentEngagement);
        Assert.DoesNotContain(s.FrenchDivision, secondEngagement.Participants);
        Assert.Equal(inheritedResources, s.GermanDivision.GetCurrentResourceTotals());
        Assert.Equal(inheritedCohesion, company.Cohesion);
        Assert.Same(firstPhase, s.Orchestrator.LastCohesionPhase);

        var field = new TacticalBattlefield();
        var sector = new BattleSector(1, "Second battle", TerrainType.Plains);
        field.AddSector(sector);
        var battle = new TacticalBattle(secondEngagement, field);
        var french = battle.DeployCompany(
            newFrenchCompany, sector, CompanyDeploymentRole.FrontLine);
        var german = battle.DeployCompany(
            company, sector, CompanyDeploymentRole.FrontLine);

        Assert.NotSame(s.German, german);
        Assert.Same(company, german.Company);
        Assert.Same(s.GermanDivision.Battalions[0], company.ParentBattalion);
        Assert.Equal(inheritedManpower, german.Company.Composition!.Manpower.Current);
        Assert.Equal(inheritedCohesion, battle.Cohesion.Get(german));
        Assert.Throws<InvalidOperationException>(() => battle.Cohesion.Get(s.German));
        Assert.Throws<InvalidOperationException>(() => s.Battle.Cohesion.Get(german));
        Assert.NotSame(s.Battle.Suppression, battle.Suppression);
        Assert.Equal(0, battle.Suppression.GetProjectedPressure(
            german, secondEngagement.StartHour, suppressionProfile));
        Assert.Null(battle.DirectFire.LastPhase);
        Assert.Null(battle.DirectFire.LastCasualtyPhase);
        Assert.Null(battle.DirectFire.LastSuppressionPhase);

        var geometry = new TacticalGeometryMap(battle);
        geometry.DefineSector(sector, 50, 0, 500);
        geometry.PlaceCompany(french, new TacticalPoint(0, 0, 100), 90, 20);
        geometry.PlaceCompany(german, new TacticalPoint(100, 0, 100), 270, 1);
        battle.PersonnelExposure.Set(french, new TacticalPersonnelExposure(10, 90, 0, 20));
        battle.PersonnelExposure.Set(german,
            new TacticalPersonnelExposure(inheritedManpower, 0, 0, 1));
        var signatures = new TacticalSignatureFrame(battle);
        signatures.Set(german, new TacticalUnitSignature(
            TacticalActivity.Stationary, TacticalConcealment.None));
        var settings = new TacticalHourlyCombatSettings(
            detection: new TacticalDetectionProfile(500, 0, 360, 1),
            fire: new TacticalDirectFireProfile(250),
            hit: new TacticalHitProfile(0.001, 0, 10),
            defense: new TacticalDefenseProfile(1, 1, 1, 0, 0, 0),
            effects: new TacticalPersonnelEffectProfile(1, 0),
            maxWeaponsPerCompany: 10,
            roundsPerWeapon: 3,
            baseSeed: 12345,
            suppression: suppressionProfile,
            cohesion: cohesionProfile);
        var orchestrator = new TacticalHourlyCombatOrchestrator(
            battle, geometry, new TacticalPerceptionState(battle),
            signatures, s.Engine.Diplomacy, settings);
        Assert.Null(orchestrator.LastResult);
        Assert.Null(orchestrator.LastCohesionPhase);
        s.Engine.Engagements.AttachTacticalBattle(battle);
        s.Engine.Engagements.RegisterTacticalOrchestrator(orchestrator);

        s.Engine.Tick();

        var secondPhase = Assert.IsType<TacticalCohesionPhaseResult>(
            orchestrator.LastCohesionPhase);
        var secondCompanyReport = Assert.Single(secondPhase.Companies,
            report => ReferenceEquals(report.Company, german));
        var secondCasualty = Assert.Single(battle.DirectFire.LastCasualtyPhase!.Companies,
            report => ReferenceEquals(report.Target, german));
        Assert.Equal(s.Engine.Clock.CurrentHour, secondPhase.Hour);
        Assert.True(secondPhase.Hour > firstPhase.Hour);
        Assert.True(secondCasualty.Casualties.Total > 0);
        Assert.Equal(inheritedCohesion, secondCompanyReport.CohesionBefore);
        Assert.Equal(secondCompanyReport.CohesionAfter, company.Cohesion);
        Assert.Equal(0, secondCompanyReport.LossFromSustainedFire);
        Assert.Equal(inheritedManpower, secondCasualty.AvailableBefore);
        Assert.Equal(inheritedManpower - secondCasualty.Casualties.Total,
            company.Composition.Manpower.Current);
        Assert.Equal(company.Composition.Manpower.Current,
            company.ParentBattalion!.GetResourceTotals().Personnel.Available);
            Assert.Equal(company.Composition.Manpower.Current,
            s.GermanDivision.GetCurrentResourceTotals().Personnel.Available);
        Assert.Equal(company.Cohesion, s.GermanDivision.Organization, 6);
        Assert.True(s.GermanDivision.Organization < divisionOrganization);
        Assert.False(s.GermanDivision.IsBroken);
        Assert.Equal(1, orchestrator.LastResult!.Value.SalvosFired);
        Assert.Equal(30, orchestrator.LastResult.Value.RoundsExpended);
        Assert.Equal(0, Assert.Single(battle.DirectFire.LastSuppressionPhase!.Targets,
            report => ReferenceEquals(report.Target, german)).PressureBefore);

        double afterCohesion = company.Cohesion;
        int afterManpower = company.Composition.Manpower.Current;
        Assert.Throws<InvalidOperationException>(() => orchestrator.Run(secondPhase.Hour));
        Assert.Throws<InvalidOperationException>(() =>
            battle.Cohesion.ApplyHour(
                secondPhase.Hour, battle.DirectFire.LastCasualtyPhase!,
                battle.DirectFire.LastSuppressionPhase!, suppressionProfile, cohesionProfile));
        Assert.Equal(afterCohesion, company.Cohesion);
        Assert.Equal(afterManpower, company.Composition.Manpower.Current);
        Assert.Same(secondPhase, orchestrator.LastCohesionPhase);
        Assert.Same(firstPhase, s.Orchestrator.LastCohesionPhase);
        Assert.Equal(firstReports, firstPhase.Companies);
        Assert.Equal(inheritedCohesion, firstCompanyReport.CohesionAfter);
        Assert.Single(s.Engine.Engagements.History.Reports);
    }

    [Fact]
    public void FirstSalvoPublishesCohesionLossWithoutDoubleCounting()
    {
        var s = CreateScenario(
            killedProbability: 1,
            enableSuppression: true,
            enableCohesion: true);

        Assert.Null(s.Orchestrator.LastCohesionPhase);

        int initialManpower =
            s.German.Company.Composition!.Manpower.Current;

        double initialDivisionOrganization =
            s.GermanDivision.Organization;

        // Executer la chaine tactique complete.
        s.Engine.Tick();

        var phase = Assert.IsType<TacticalCohesionPhaseResult>(
            s.Orchestrator.LastCohesionPhase);

        Assert.Equal(2, phase.Hour);

        // Recuperer les pertes reellement appliquees.
        var casualty = Assert.Single(
            s.Battle.DirectFire.LastCasualtyPhase!.Companies,
            report => ReferenceEquals(
                report.Target, s.German));

        Assert.True(casualty.Casualties.Total > 0);

        var german = Assert.Single(
            phase.Companies,
            report => ReferenceEquals(
                report.Company, s.German));

        var french = Assert.Single(
            phase.Companies,
            report => ReferenceEquals(
                report.Company, s.French));

        // Formule du profil configure dans CreateScenario :
        // pourcentage de pertes * 1.5.
        double expectedLoss = Math.Min(
            100.0,
            100.0 * casualty.Casualties.Total
                / casualty.AvailableBefore * 1.5);

        Assert.Equal(100.0, german.CohesionBefore, 6);

        Assert.Equal(
            expectedLoss,
            german.LossFromCasualties,
            6);

        // Premiere salve : aucune pression preexistante.
        Assert.Equal(
            0.0,
            german.LossFromSustainedFire,
            6);

        Assert.Equal(0.0, german.Recovered, 6);

        Assert.Equal(
            100.0 - expectedLoss,
            german.CohesionAfter,
            6);

        Assert.Equal(
            german.CohesionAfter,
            s.Battle.Cohesion.Get(s.German),
            6);

        // La compagnie non touchee conserve sa cohesion.
        Assert.Equal(100.0, french.CohesionAfter, 6);
        Assert.Equal(0.0, french.LossFromCasualties, 6);
        Assert.Equal(
            100.0,
            s.Battle.Cohesion.Get(s.French),
            6);

        // Les pertes physiques ne sont appliquees
        // qu'une seule fois et propagees par aggregation.
        int expectedManpower =
            initialManpower - casualty.Casualties.Total;

        Assert.Equal(
            expectedManpower,
            s.German.Company.Composition!.Manpower.Current);

        Assert.Equal(
            expectedManpower,
            s.German.Company.ParentBattalion!
                .GetResourceTotals().Personnel.Available);

        Assert.Equal(
            expectedManpower,
            s.GermanDivision.GetCurrentResourceTotals()
                .Personnel.Available);

        // En mode hierarchique, l'organisation divisionnaire derive
        // directement de la cohesion des compagnies sans perte legacy supplementaire.
        Assert.Equal(
            german.CohesionAfter,
            s.GermanDivision.Organization,
            6);
        Assert.True(
            s.GermanDivision.Organization < initialDivisionOrganization);
    }


    [Fact]
    public void TacticalClosureDoesNotRecoverCohesionTwice()
    {
        var s = CreateScenario(
            registerOrchestrator: false,
            killedProbability: 1,
            enableSuppression: true,
            enableCohesion: true,
            cohesionRecoveryPerHour: 3);

        // Rendre le territoire sur pour le
        // survivant, afin que l'exclusion de
        // l'heure de cloture soit vraiment testee.
        s.GermanDivision.CurrentProvince!
            .ChangeController(s.GermanDivision.Country);

        var engagement = s.Battle.Engagement;

        Assert.Equal(1, s.Engine.Clock.CurrentHour);

        // Execution manuelle de la phase tactique
        // pour l'heure 2, avant le tick operationnel.
        s.Orchestrator.Run(2);

        var phase = Assert.IsType<TacticalCohesionPhaseResult>(
            s.Orchestrator.LastCohesionPhase);

        var germanReport = Assert.Single(
            phase.Companies,
            r => ReferenceEquals(r.Company, s.German));

        Assert.True(germanReport.LossFromCasualties > 0);

        double afterCombat = germanReport.CohesionAfter;

        Assert.Equal(
            afterCombat,
            s.German.Company.Cohesion,
            6);

        // Provoquer la fin de la bataille
        // sans ajouter de nouvelles regles
        // de rupture ou de victoire.
        s.FrenchDivision.LoseOrganization(
            s.FrenchDivision.Organization);

        s.Engine.Tick();

        Assert.Equal(2, s.Engine.Clock.CurrentHour);
        Assert.False(engagement.IsActive);

        Assert.Contains(
            s.Engine.Engagements.EndedThisTick,
            e => ReferenceEquals(e, engagement));

        // Le service hors combat ne doit pas
        // ajouter 3 points a une cohesion deja
        // traitee pour cette heure.
        Assert.Equal(
            afterCombat,
            s.German.Company.Cohesion,
            6);

        Assert.Same(
            phase,
            s.Orchestrator.LastCohesionPhase);
    }


    [Fact]
    public void CompanyRecoversBetweenDistinctTacticalEngagements()
    {
        const double recoveryPerHour = 3;
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true,
            cohesionRecoveryPerHour: recoveryPerHour);
        var company = s.German.Company;
        int initialManpower = company.Composition!.Manpower.Current;
        double divisionOrganization = s.GermanDivision.Organization;
        var suppressionProfile = new TacticalSuppressionProfile(10, 2, 10, 0.8);
        var cohesionProfile = new TacticalCohesionProfile(1.5, 40, 0.1, 3, 20, 0.5);

        s.Engine.Tick();

        var firstEngagement = s.Battle.Engagement;
        var firstPhase = Assert.IsType<TacticalCohesionPhaseResult>(
            s.Orchestrator.LastCohesionPhase);
        Assert.Equal(2, firstPhase.Hour);
        var firstReports = firstPhase.Companies.ToArray();
        var firstCompanyReport = Assert.Single(firstPhase.Companies,
            report => ReferenceEquals(report.Company, s.German));
        var firstCasualty = Assert.Single(
            s.Battle.DirectFire.LastCasualtyPhase!.Companies,
            report => ReferenceEquals(report.Target, s.German));
        Assert.True(firstCasualty.Casualties.Total > 0);
        Assert.Equal(initialManpower - firstCasualty.Casualties.Total,
            company.Composition.Manpower.Current);
        Assert.True(company.Cohesion < 100);
        Assert.Equal(company.Cohesion, firstCompanyReport.CohesionAfter);
        Assert.True(s.Battle.Suppression.GetProjectedPressure(
            s.German, firstPhase.Hour, suppressionProfile) > 0);

        double inheritedCohesion = company.Cohesion;
        int inheritedManpower = company.Composition.Manpower.Current;
        var inheritedResources = s.GermanDivision.GetCurrentResourceTotals();

        // Provoquer la cloture par les regles operationnelles existantes.
        s.FrenchDivision.LoseOrganization(s.FrenchDivision.Organization);
        Assert.True(s.FrenchDivision.IsBroken);
        s.Engine.Tick();

        long closureHour = s.Engine.Clock.CurrentHour;
        Assert.Equal(firstPhase.Hour + 1, closureHour);
        Assert.False(firstEngagement.IsActive);
        Assert.Equal(closureHour, firstEngagement.EndHour);
        Assert.Same(s.GermanDivision.Country, firstEngagement.WinnerCountry);
        Assert.Same(firstEngagement, Assert.Single(s.Engine.Engagements.EndedThisTick));
        Assert.Equal(firstEngagement.Id,
            Assert.Single(s.Engine.Engagements.History.Reports).EngagementId);
        Assert.Empty(s.Engine.Engagements.ActiveEngagements);
        Assert.Null(s.GermanDivision.CurrentEngagement);
        Assert.Equal(inheritedCohesion, company.Cohesion);
        Assert.Equal(inheritedResources, s.GermanDivision.GetCurrentResourceTotals());
        Assert.Same(firstPhase, s.Orchestrator.LastCohesionPhase);
        Assert.Throws<InvalidOperationException>(() =>
            s.Engine.Engagements.AttachTacticalBattle(s.Battle));

        var province = Assert.IsType<Province>(s.GermanDivision.CurrentProvince);
        Assert.Same(s.GermanDivision.Country, province.Controller);

        double cohesionAtClosure = company.Cohesion;
        double expectedCohesion = Math.Min(100, cohesionAtClosure + recoveryPerHour);
        s.Engine.Tick();

        Assert.Equal(closureHour + 1, s.Engine.Clock.CurrentHour);
        Assert.Empty(s.Engine.Engagements.ActiveEngagements);
        Assert.Null(s.GermanDivision.CurrentEngagement);
        Assert.True(company.Cohesion > cohesionAtClosure);
        Assert.Equal(expectedCohesion, company.Cohesion);
        Assert.Equal(inheritedResources, s.GermanDivision.GetCurrentResourceTotals());
        Assert.Equal(inheritedManpower, company.Composition.Manpower.Current);

        var reinforcement = MakeDivision(s.FrenchDivision.Country!, province);
        var newFrenchCompany = reinforcement.Battalions[0].Companies[0];
        Assert.Equal(100, newFrenchCompany.Cohesion);
        s.Engine.AddDivision(reinforcement);

        // Le nouveau combat est cree en fin de tick, avant tout tir.
        s.Engine.Tick();

        var secondEngagement = Assert.Single(s.Engine.Engagements.ActiveEngagements);
        Assert.NotSame(firstEngagement, secondEngagement);
        Assert.NotEqual(firstEngagement.Id, secondEngagement.Id);
        Assert.Equal(closureHour + 2, secondEngagement.StartHour);
        Assert.Same(secondEngagement, s.GermanDivision.CurrentEngagement);
        Assert.Same(secondEngagement, reinforcement.CurrentEngagement);
        Assert.DoesNotContain(s.FrenchDivision, secondEngagement.Participants);
        Assert.Equal(inheritedResources, s.GermanDivision.GetCurrentResourceTotals());
        Assert.Equal(expectedCohesion, company.Cohesion);
        Assert.Same(firstPhase, s.Orchestrator.LastCohesionPhase);

        var field = new TacticalBattlefield();
        var sector = new BattleSector(1, "Second battle", TerrainType.Plains);
        field.AddSector(sector);
        var battle = new TacticalBattle(secondEngagement, field);
        var french = battle.DeployCompany(
            newFrenchCompany, sector, CompanyDeploymentRole.FrontLine);
        var german = battle.DeployCompany(
            company, sector, CompanyDeploymentRole.FrontLine);

        Assert.NotSame(s.German, german);
        Assert.Same(company, german.Company);
        Assert.Same(s.GermanDivision.Battalions[0], company.ParentBattalion);
        Assert.Equal(inheritedManpower, german.Company.Composition!.Manpower.Current);
        Assert.Equal(expectedCohesion, battle.Cohesion.Get(german));
        Assert.Throws<InvalidOperationException>(() => battle.Cohesion.Get(s.German));
        Assert.Throws<InvalidOperationException>(() => s.Battle.Cohesion.Get(german));
        Assert.NotSame(s.Battle.Suppression, battle.Suppression);
        Assert.Equal(0, battle.Suppression.GetProjectedPressure(
            german, secondEngagement.StartHour, suppressionProfile));
        Assert.Null(battle.DirectFire.LastPhase);
        Assert.Null(battle.DirectFire.LastCasualtyPhase);
        Assert.Null(battle.DirectFire.LastSuppressionPhase);

        var geometry = new TacticalGeometryMap(battle);
        geometry.DefineSector(sector, 50, 0, 500);
        geometry.PlaceCompany(french, new TacticalPoint(0, 0, 100), 90, 20);
        geometry.PlaceCompany(german, new TacticalPoint(100, 0, 100), 270, 1);
        battle.PersonnelExposure.Set(french, new TacticalPersonnelExposure(10, 90, 0, 20));
        battle.PersonnelExposure.Set(german,
            new TacticalPersonnelExposure(inheritedManpower, 0, 0, 1));
        var signatures = new TacticalSignatureFrame(battle);
        signatures.Set(german, new TacticalUnitSignature(
            TacticalActivity.Stationary, TacticalConcealment.None));
        var settings = new TacticalHourlyCombatSettings(
            detection: new TacticalDetectionProfile(500, 0, 360, 1),
            fire: new TacticalDirectFireProfile(250),
            hit: new TacticalHitProfile(0.001, 0, 10),
            defense: new TacticalDefenseProfile(1, 1, 1, 0, 0, 0),
            effects: new TacticalPersonnelEffectProfile(1, 0),
            maxWeaponsPerCompany: 10,
            roundsPerWeapon: 3,
            baseSeed: 12345,
            suppression: suppressionProfile,
            cohesion: cohesionProfile);
        var orchestrator = new TacticalHourlyCombatOrchestrator(
            battle, geometry, new TacticalPerceptionState(battle),
            signatures, s.Engine.Diplomacy, settings);
        Assert.Null(orchestrator.LastResult);
        Assert.Null(orchestrator.LastCohesionPhase);
        s.Engine.Engagements.AttachTacticalBattle(battle);
        s.Engine.Engagements.RegisterTacticalOrchestrator(orchestrator);

        s.Engine.Tick();

        var secondPhase = Assert.IsType<TacticalCohesionPhaseResult>(
            orchestrator.LastCohesionPhase);
        var secondCompanyReport = Assert.Single(secondPhase.Companies,
            report => ReferenceEquals(report.Company, german));
        var secondCasualty = Assert.Single(battle.DirectFire.LastCasualtyPhase!.Companies,
            report => ReferenceEquals(report.Target, german));
        Assert.Equal(s.Engine.Clock.CurrentHour, secondPhase.Hour);
        Assert.Equal(secondEngagement.StartHour + 1, secondPhase.Hour);
        Assert.True(secondCasualty.Casualties.Total > 0);
        Assert.Equal(expectedCohesion, secondCompanyReport.CohesionBefore);
        Assert.Equal(secondCompanyReport.CohesionAfter, company.Cohesion);
        Assert.Equal(0, secondCompanyReport.LossFromSustainedFire);
        Assert.Equal(inheritedManpower, secondCasualty.AvailableBefore);
        Assert.Equal(inheritedManpower - secondCasualty.Casualties.Total,
            company.Composition.Manpower.Current);
        Assert.Equal(company.Composition.Manpower.Current,
            company.ParentBattalion!.GetResourceTotals().Personnel.Available);
          Assert.Equal(company.Composition.Manpower.Current,
            s.GermanDivision.GetCurrentResourceTotals().Personnel.Available);
        Assert.Equal(company.Cohesion, s.GermanDivision.Organization, 6);
        Assert.True(s.GermanDivision.Organization < divisionOrganization);
        Assert.False(s.GermanDivision.IsBroken);
        Assert.Equal(1, orchestrator.LastResult!.Value.SalvosFired);
        Assert.Equal(30, orchestrator.LastResult.Value.RoundsExpended);
        Assert.Equal(0, Assert.Single(battle.DirectFire.LastSuppressionPhase!.Targets,
            report => ReferenceEquals(report.Target, german)).PressureBefore);

        double afterCohesion = company.Cohesion;
        int afterManpower = company.Composition.Manpower.Current;
        Assert.Throws<InvalidOperationException>(() => orchestrator.Run(secondPhase.Hour));
        Assert.Throws<InvalidOperationException>(() =>
            battle.Cohesion.ApplyHour(
                secondPhase.Hour, battle.DirectFire.LastCasualtyPhase!,
                battle.DirectFire.LastSuppressionPhase!, suppressionProfile, cohesionProfile));
        Assert.Equal(afterCohesion, company.Cohesion);
        Assert.Equal(afterManpower, company.Composition.Manpower.Current);
        Assert.Same(secondPhase, orchestrator.LastCohesionPhase);
        Assert.Same(firstPhase, s.Orchestrator.LastCohesionPhase);
        Assert.Equal(firstReports, firstPhase.Companies);
        Assert.Equal(inheritedCohesion, firstCompanyReport.CohesionAfter);
        Assert.Single(s.Engine.Engagements.History.Reports);
    }



    private static TacticalBattalionFrontFirePressureReport
        Assess9fPressure(
            Scenario s,
            CompanyDeployment deployment,
            long? hour = null)
    {
        var battalion = deployment.Company.ParentBattalion!;

        var assessment = new TacticalBattalionAssessmentProfile(
            frontLineWeight: 3,
            supportWeight: 2,
            reserveWeight: 1,
            priorityFrontMultiplier: 2,
            holdThreshold: 60,
            riskThreshold: 30);

        var suppression = new TacticalSuppressionProfile(
            dangerMarginMeters: 10,
            pressurePerThreateningRound: 2,
            recoveryPerHour: 10,
            maxFireReductionFraction: 0.8);

        return new TacticalBattalionFrontFirePressureSystem(
            s.Battle).Evaluate(
                battalion,
                assessment,
                new[] { deployment.Sector },
                suppression,
                hour ?? s.Engine.Clock.CurrentHour);
    }

    [Fact]
    public void SectorPressureUsesActualIncomingFire()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var phase = s.Battle.DirectFire.LastSuppressionPhase!;

        var target = Assert.Single(
            phase.Targets,
            r => ReferenceEquals(r.Target, s.German));

        Assert.True(target.ExpectedThreateningRounds > 0);

        var result = Assess9fPressure(s, s.German);
        var sector = Assert.Single(result.Sectors);

        Assert.Equal(1, sector.CompaniesUnderThreat);

        Assert.Equal(
            target.ExpectedThreateningRounds,
            sector.ExpectedThreateningRounds,
            6);

        Assert.Equal(
            target.PressureAdded,
            sector.AppliedSuppressionPoints,
            6);

        Assert.Equal(
            target.PressureAfter,
            sector.MaximumCurrentSuppression,
            6);
    }

    [Fact]
    public void EnemyPresenceWithoutFireDoesNotInventPressure()
    {
        var s = CreateScenario(
            targetHasSignature: false,
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var sector = Assert.Single(
            Assess9fPressure(s, s.German).Sectors);

        Assert.Equal(0, sector.CompaniesUnderThreat);
        Assert.Equal(0, sector.ExpectedThreateningRounds);
        Assert.Equal(0, sector.AppliedSuppressionPoints);
        Assert.Equal(0, sector.MaximumCurrentSuppression);
    }

    [Fact]
    public void UntargetedFriendlyCompanyHasNoIncomingFire()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        // La cible allemande est observable dans ce
        // scenario, mais la compagnie francaise ne l'est
        // pas pour les observateurs ennemis.
        var sector = Assert.Single(
            Assess9fPressure(s, s.French).Sectors);

        Assert.Equal(0, sector.CompaniesUnderThreat);
        Assert.Equal(0, sector.ExpectedThreateningRounds);
        Assert.Equal(0, sector.AppliedSuppressionPoints);
    }

    [Fact]
    public void PressureRequiresCompletedFireHour()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        // Le premier combat n'a pas encore eu lieu.
        Assert.Throws<InvalidOperationException>(() =>
            Assess9fPressure(s, s.German));
    }

    [Fact]
    public void PressureRequiresSuppressionPhase()
    {
        var s = CreateScenario(
            enableSuppression: false,
            enableCohesion: false);

        s.Engine.Tick();

        Assert.Null(
            s.Battle.DirectFire.LastSuppressionPhase);

        Assert.Throws<InvalidOperationException>(() =>
            Assess9fPressure(s, s.German));
    }

    [Fact]
    public void PressureRejectsWrongHour()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        Assert.Throws<InvalidOperationException>(() =>
            Assess9fPressure(
                s,
                s.German,
                hour: s.Engine.Clock.CurrentHour + 1));
    }

    [Fact]
    public void PressureRejectsForeignBattalion()
    {
        var first = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        var second = CreateScenario();

        first.Engine.Tick();

        var foreignBattalion =
            second.German.Company.ParentBattalion!;

        var assessment = new TacticalBattalionAssessmentProfile(
            3, 2, 1, 2, 60, 30);

        var suppression = new TacticalSuppressionProfile(
            10, 2, 10, 0.8);

        Assert.Throws<InvalidOperationException>(() =>
            new TacticalBattalionFrontFirePressureSystem(
                first.Battle).Evaluate(
                    foreignBattalion,
                    assessment,
                    new[] { first.German.Sector },
                    suppression,
                    first.Engine.Clock.CurrentHour));
    }

    [Fact]
    public void ReadingPressureDoesNotModifyMilitaryState()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        int manpower =
            s.German.Company.Composition!.Manpower.Current;

        double cohesion = s.German.Company.Cohesion;
        double organization = s.GermanDivision.Organization;

        var suppressionPhase =
            s.Battle.DirectFire.LastSuppressionPhase;

        var first = Assess9fPressure(s, s.German);
        var second = Assess9fPressure(s, s.German);

        Assert.Equal(
            first.Sectors.ToArray(),
            second.Sectors.ToArray());

        Assert.Equal(
            manpower,
            s.German.Company.Composition.Manpower.Current);

        Assert.Equal(cohesion, s.German.Company.Cohesion, 6);
        Assert.Equal(organization,
            s.GermanDivision.Organization, 6);

        Assert.Same(
            suppressionPhase,
            s.Battle.DirectFire.LastSuppressionPhase);
    }


    [Fact]
    public void FirePressureRejectsSectorChangeAfterPublication()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var phase = s.Battle.DirectFire.LastSuppressionPhase!;

        Assert.Equal(
            s.Battle.DeploymentRevision,
            phase.DeploymentRevision);

        var destination = new BattleSector(
            99, "New sector", TerrainType.Plains);

        s.Battle.Battlefield.AddSector(destination);

        s.German.ApplyMovementArrival(
            destination,
            CompanyDeploymentRole.FrontLine);

        Assert.NotEqual(
            phase.DeploymentRevision,
            s.Battle.DeploymentRevision);

        Assert.Throws<InvalidOperationException>(() =>
            Assess9fPressure(s, s.German, phase.Hour));
    }

    [Fact]
    public void FirePressureRejectsTransitChangeAfterPublication()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var phase = s.Battle.DirectFire.LastSuppressionPhase!;

        s.German.SetInTransit(true);

        Assert.NotEqual(
            phase.DeploymentRevision,
            s.Battle.DeploymentRevision);

        Assert.Throws<InvalidOperationException>(() =>
            Assess9fPressure(s, s.German, phase.Hour));
    }

    [Fact]
    public void FirePressureRejectsRoleChangeAfterPublication()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var phase = s.Battle.DirectFire.LastSuppressionPhase!;

        s.German.ApplyMovementArrival(
            s.German.Sector,
            CompanyDeploymentRole.Support);

        Assert.NotEqual(
            phase.DeploymentRevision,
            s.Battle.DeploymentRevision);

        Assert.Throws<InvalidOperationException>(() =>
            Assess9fPressure(s, s.German, phase.Hour));
    }

    [Fact]
    public void UnchangedDeploymentKeepsFirePressureReadable()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var revision = s.Battle.DeploymentRevision;

        // Ces appels ne changent aucun etat.
        s.German.SetInTransit(false);

        s.German.ApplyMovementArrival(
            s.German.Sector,
            s.German.Role);

        Assert.Equal(revision, s.Battle.DeploymentRevision);

        var result = Assess9fPressure(s, s.German);

        Assert.Equal(
            s.Engine.Clock.CurrentHour,
            result.Hour);

        Assert.Single(result.Sectors);
    }



    private static TacticalBattalionFrontFragilityReport
        Assess9g(
            Scenario s,
            long hour,
            params BattleSector[] sectors)
    {
        var assessment = new TacticalBattalionAssessmentProfile(
            frontLineWeight: 3,
            supportWeight: 2,
            reserveWeight: 1,
            priorityFrontMultiplier: 2,
            holdThreshold: 60,
            riskThreshold: 30);

        var suppression = new TacticalSuppressionProfile(
            dangerMarginMeters: 10,
            pressurePerThreateningRound: 2,
            recoveryPerHour: 10,
            maxFireReductionFraction: 0.8);

        return new TacticalBattalionFrontFragilitySystem(
            s.Battle).Evaluate(
                s.German.Company.ParentBattalion!,
                assessment,
                sectors,
                s.Engine.Diplomacy,
                suppression,
                hour);
    }

    private static TacticalBattalionFrontFragilityReport
        Assess9g(
            Scenario s,
            params BattleSector[] sectors)
    {
        return Assess9g(
            s,
            s.Engine.Clock.CurrentHour,
            sectors);
    }

    [Fact]
    public void ActualFireIsVisibleInCombinedSectorDiagnosis()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var result = Assess9g(s, s.German.Sector);
        var sector = Assert.Single(result.Sectors);

        Assert.True(sector.IsUnderCurrentFire);
        Assert.True(sector.HasCurrentSuppression);

        Assert.True(
            sector.Fire.ExpectedThreateningRounds > 0);

        Assert.Equal(
            TacticalEnemyProximity.SameSector,
            sector.Hostiles.Proximity);

        Assert.Same(
            s.German.Sector,
            sector.Defense.Sector);
    }

    [Fact]
    public void EnemyPresenceWithoutFireIsNotInventedSuppression()
    {
        var s = CreateScenario(
            targetHasSignature: false,
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var sector =
            Assert.Single(Assess9g(s, s.German.Sector).Sectors);

        Assert.Equal(
            TacticalEnemyProximity.SameSector,
            sector.Hostiles.Proximity);

        Assert.False(sector.IsUnderCurrentFire);
        Assert.False(sector.HasCurrentSuppression);
        Assert.False(sector.IsWeakUnderFire);

        Assert.Equal(
            0, sector.Fire.ExpectedThreateningRounds);
    }

    [Fact]
    public void WeakPositionWithoutFireRemainsDiagnosedAsWeak()
    {
        var s = CreateScenario(
            targetHasSignature: false,
            enableSuppression: true,
            enableCohesion: true);

        s.German.Company.Cohesion = 20;

        s.Engine.Tick();

        var sector =
            Assert.Single(Assess9g(s, s.German.Sector).Sectors);

        Assert.True(sector.IsDefensivelyWeak);
        Assert.False(sector.IsUnderCurrentFire);
        Assert.False(sector.IsWeakUnderFire);

        Assert.Equal(
            TacticalBattalionSectorStatus.UnableToHold,
            sector.Defense.Status);
    }

    [Fact]
    public void IncomingFireAndWeaknessAreReportedTogether()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.German.Company.Cohesion = 20;

        s.Engine.Tick();

        var sector =
            Assert.Single(Assess9g(s, s.German.Sector).Sectors);

        Assert.True(sector.IsDefensivelyWeak);
        Assert.True(sector.IsUnderCurrentFire);
        Assert.True(sector.IsWeakUnderFire);

        // Le rapport ne rajoute pas de perte :
        // il exploite simplement les resultats
        // deja calcules par l'heure tactique.
    }

    [Fact]
    public void GapReportsActualPressureOnOccupiedAnchor()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        var gapSector = new BattleSector(
            2, "Uncovered", TerrainType.Plains);

        s.Battle.Battlefield.AddSector(gapSector);

        s.Battle.Battlefield.Connect(
            s.German.Sector,
            gapSector,
            100);

        s.Engine.Tick();

        var result = Assess9g(
            s, s.German.Sector, gapSector);

        var gap = Assert.Single(result.Gaps);

        Assert.Equal(
            TacticalFrontGapKind.Boundary,
            gap.Exposure.Gap.Kind);

        Assert.Equal(1, gap.OccupiedAnchorCount);
        Assert.Equal(1, gap.AnchorsUnderCurrentFire);
        Assert.Equal(1, gap.AnchorsWithCurrentSuppression);

        // La compagnie francaise est dans le
        // secteur occupe adjacent a l'intervalle.
        Assert.Equal(
            TacticalEnemyProximity.Adjacent,
            gap.Exposure.Proximity);
    }

    [Fact]
    public void EnemyAdjacentToGapDoesNotImplyAnchorUnderFire()
    {
        var s = CreateScenario(
            targetHasSignature: false,
            enableSuppression: true,
            enableCohesion: true);

        var gapSector = new BattleSector(
            2, "Uncovered", TerrainType.Plains);

        s.Battle.Battlefield.AddSector(gapSector);
        s.Battle.Battlefield.Connect(
            s.German.Sector,
            gapSector,
            100);

        s.Engine.Tick();

        var gap = Assert.Single(
            Assess9g(s, s.German.Sector, gapSector).Gaps);

        Assert.Equal(
            TacticalEnemyProximity.Adjacent,
            gap.Exposure.Proximity);

        Assert.Equal(1, gap.OccupiedAnchorCount);
        Assert.Equal(0, gap.WeakAnchorCount);
        Assert.Equal(0, gap.AnchorsUnderCurrentFire);
        Assert.Equal(0, gap.AnchorsWithCurrentSuppression);
    }

    [Fact]
    public void WeakGapAnchorIsDistinguishedFromIncomingFire()
    {
        var s = CreateScenario(
            targetHasSignature: false,
            enableSuppression: true,
            enableCohesion: true);

        var gapSector = new BattleSector(
            2, "Uncovered", TerrainType.Plains);

        s.Battle.Battlefield.AddSector(gapSector);
        s.Battle.Battlefield.Connect(
            s.German.Sector,
            gapSector,
            100);

        s.German.Company.Cohesion = 20;

        s.Engine.Tick();

        var gap = Assert.Single(
            Assess9g(s, s.German.Sector, gapSector).Gaps);

        Assert.Equal(1, gap.OccupiedAnchorCount);
        Assert.Equal(1, gap.WeakAnchorCount);
        Assert.Equal(0, gap.AnchorsUnderCurrentFire);
    }

    [Fact]
    public void FragilityDiagnosisRejectsHistoricalDeploymentChange()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        long hour = s.Engine.Clock.CurrentHour;

        s.German.SetInTransit(true);

        Assert.Throws<InvalidOperationException>(() =>
            Assess9g(s, hour, s.German.Sector));
    }

    [Fact]
    public void FragilityDiagnosisDoesNotMutateMilitaryState()
    {
        var s = CreateScenario(
            enableSuppression: true,
            enableCohesion: true);

        s.Engine.Tick();

        var before =
            s.GermanDivision.GetCurrentResourceTotals();

        double cohesion = s.German.Company.Cohesion;
        double organization = s.GermanDivision.Organization;

        long revision = s.Battle.DeploymentRevision;

        var suppressionPhase =
            s.Battle.DirectFire.LastSuppressionPhase;

        var first = Assess9g(s, s.German.Sector);
        var second = Assess9g(s, s.German.Sector);

        Assert.Equal(
            first.Sectors.ToArray(),
            second.Sectors.ToArray());

        Assert.Equal(
            before,
            s.GermanDivision.GetCurrentResourceTotals());

        Assert.Equal(
            cohesion,
            s.German.Company.Cohesion,
            6);

        Assert.Equal(
            organization,
            s.GermanDivision.Organization,
            6);

        Assert.Equal(
            revision,
            s.Battle.DeploymentRevision);

        Assert.Same(
            suppressionPhase,
            s.Battle.DirectFire.LastSuppressionPhase);
    }

    // Le trajet fictif dépasse le budget d'une heure pour rendre le transit observable.
    private sealed record AdvanceScenario(
        SimulationEngine Engine,
        TacticalHourlyCombatOrchestrator Orchestrator,
        TacticalGeometryMap Geometry,
        CompanyDeployment Company,
        CompanyDeployment OtherCompany,
        Battalion Battalion,
        Battalion OpposingBattalion,
        BattleSector Destination,
        BattleSector Disconnected);

    private static AdvanceScenario CreateAdvanceScenario(
            bool movementEnabled = true,
            bool withRegiment = false)
    {
        var engine = new SimulationEngine();
        var azur = new Country(1, "Azur");
        var ambre = new Country(2, "Ambre");
        var province = new Province(1, "Province témoin");
        var friendly = MakeDivision(azur, province, withReserve: true, withRegiment: withRegiment);        var opposing = MakeDivision(ambre, province);
        engine.AddDivision(friendly);
        engine.AddDivision(opposing);
        engine.DeclareWar(azur, ambre);
        engine.Tick();

        var field = new TacticalBattlefield();
        var origin = new BattleSector(1, "Départ", TerrainType.Plains);
        var destination = new BattleSector(2, "Arrivée", TerrainType.Plains);
        var disconnected = new BattleSector(3, "Secteur isolé", TerrainType.Plains);
        var opposition = new BattleSector(4, "Camp Ambre", TerrainType.Plains);
        field.AddSector(origin);
        field.AddSector(destination);
        field.AddSector(disconnected);
        field.AddSector(opposition);
        field.Connect(origin, destination, distanceMeters: 200);

        var battle = new TacticalBattle(
            Assert.Single(engine.Engagements.ActiveEngagements), field);
        var battalion = friendly.Battalions[0];
        var opposingBattalion = opposing.Battalions[0];
        var company = battle.DeployCompany(
            battalion.Companies[0], origin, CompanyDeploymentRole.Support);
        var otherCompany = battle.DeployCompany(
            battalion.Companies[1], origin, CompanyDeploymentRole.Reserve);
        var opponent = battle.DeployCompany(
            opposingBattalion.Companies[0], opposition, CompanyDeploymentRole.FrontLine);

        var geometry = new TacticalGeometryMap(battle);
        geometry.DefineSector(origin, 0, 0, 40);
        geometry.DefineSector(destination, 200, 0, 40);
        geometry.DefineSector(disconnected, 0, 200, 40);
        geometry.DefineSector(opposition, 5000, 0, 40);
        geometry.PlaceCompany(company, new TacticalPoint(0, 0, 0), 90, 20);
        geometry.PlaceCompany(otherCompany, new TacticalPoint(0, -20, 0), 90, 20);
        geometry.PlaceCompany(opponent, new TacticalPoint(5000, 0, 0), 270, 20);

        var settings = TacticalHourlyCombatSettings.CreateDefault(
            baseSeed: 12345,
            battalionReserveMovement: movementEnabled
                ? new TacticalReactionMovementProfile(metersPerHour: 80)
                : null);
        var orchestrator = new TacticalHourlyCombatOrchestrator(
            battle, geometry, new TacticalPerceptionState(battle),
            new TacticalSignatureFrame(battle), engine.Diplomacy, settings);
        engine.Engagements.AttachTacticalBattle(battle);
        engine.Engagements.RegisterTacticalOrchestrator(orchestrator);

        return new AdvanceScenario(engine, orchestrator, geometry, company,
            otherCompany, battalion, opposingBattalion, destination, disconnected);
    }

    [Fact]
    public void AdvanceOrderMakesTheSameCompanyProgressUntilArrival()
    {
        var s = CreateAdvanceScenario();
        var origin = s.Company.Sector;
        var person = s.Company.Company;
        var role = s.Company.Role;
        var departure = s.Geometry.GetPosition(s.Company)!.Point;
        long hour = s.Engine.Clock.CurrentHour;

        Assert.True(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, hour));
        var execution = s.Orchestrator.ReactionExecution!;
        var order = Assert.Single(execution.PendingMovements);
        Assert.Same(s.Company, order.Company);
        Assert.Same(origin, order.Origin);
        Assert.Same(s.Destination, order.Destination);
        Assert.Equal(hour, order.IssuedHour);
        Assert.Equal(hour + 3, order.ArrivalHour);
        Assert.True(s.Company.IsInTransit);
        Assert.Equal(departure, s.Geometry.GetPosition(s.Company)!.Point);
        Assert.False(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.OtherCompany, s.Destination, hour));
        Assert.False(s.OtherCompany.IsInTransit);

        s.Engine.Tick();
        Assert.Same(origin, s.Company.Sector);
        Assert.True(s.Company.IsInTransit);
        Assert.Equal(80.0, s.Geometry.GetPosition(s.Company)!.Point.XMeters, 6);
        Assert.Empty(s.Orchestrator.LastMovementPhase!.Completed);
        Assert.Same(order, Assert.Single(execution.PendingMovements));

        s.Engine.Tick();
        Assert.Same(origin, s.Company.Sector);
        Assert.True(s.Company.IsInTransit);
        Assert.Equal(160.0, s.Geometry.GetPosition(s.Company)!.Point.XMeters, 6);
        Assert.Empty(s.Orchestrator.LastMovementPhase!.Completed);
        Assert.Same(order, Assert.Single(execution.PendingMovements));

        s.Engine.Tick();
        var arrival = Assert.Single(s.Orchestrator.LastMovementPhase!.Completed);
        Assert.Same(order, arrival.Order);
        Assert.Equal(TacticalMovementOutcome.Arrived, arrival.Outcome);
        Assert.Same(s.Destination, s.Company.Sector);
        Assert.Equal(s.Geometry.GetSectorCenterPoint(s.Destination),
            s.Geometry.GetPosition(s.Company)!.Point);
        Assert.Same(s.Company, s.Orchestrator.Battle.FindDeployment(person));
        Assert.Same(s.Battalion, person.ParentBattalion);
        Assert.Equal(role, s.Company.Role);
        Assert.False(s.Company.IsInTransit);
        Assert.Empty(execution.PendingMovements);

        Assert.False(s.Orchestrator.TryOrderAdvance(s.Battalion,
            s.OtherCompany, s.Destination, s.Engine.Clock.CurrentHour));
        s.Engine.Tick();
        Assert.Empty(execution.PendingMovements);
        Assert.Empty(s.Orchestrator.LastMovementPhase!.Completed);
    }

    [Fact]
    public void AdvanceWithoutRouteLeavesTheCompanyAndOrderSlotUnchanged()
    {
        var s = CreateAdvanceScenario();
        var origin = s.Company.Sector;
        var departure = s.Geometry.GetPosition(s.Company)!.Point;
        var role = s.Company.Role;
        long revision = s.Orchestrator.Battle.DeploymentRevision;
        long hour = s.Engine.Clock.CurrentHour;

        Assert.False(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Disconnected, hour));
        Assert.Empty(s.Orchestrator.ReactionExecution!.PendingMovements);
        Assert.Equal(revision, s.Orchestrator.Battle.DeploymentRevision);
        Assert.False(s.Company.IsInTransit);
        Assert.Same(origin, s.Company.Sector);
        Assert.Equal(role, s.Company.Role);
        Assert.Equal(departure, s.Geometry.GetPosition(s.Company)!.Point);
        Assert.True(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, hour));
    }

    [Fact]
    public void AdvanceRequiresAnEnabledMovementProfile()
    {
        var s = CreateAdvanceScenario(movementEnabled: false);
        var departure = s.Geometry.GetPosition(s.Company)!.Point;
        Assert.False(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, s.Engine.Clock.CurrentHour));
        s.Engine.Tick();
        Assert.False(s.Company.IsInTransit);
        Assert.Equal(departure, s.Geometry.GetPosition(s.Company)!.Point);
        Assert.Null(s.Orchestrator.LastMovementPhase);
    }

    [Fact]
    public void AdvanceRejectsARequestFromAnotherBattalion()
    {
        var s = CreateAdvanceScenario();
        Assert.Throws<InvalidOperationException>(() => s.Orchestrator.TryOrderAdvance(
            s.OpposingBattalion, s.Company, s.Destination, s.Engine.Clock.CurrentHour));
        Assert.False(s.Company.IsInTransit);
        Assert.Empty(s.Orchestrator.ReactionExecution!.PendingMovements);
    }

    [Fact]
    public void AdvanceRequiresTheActualDeploymentAndDestination()
    {
        var s = CreateAdvanceScenario();
        long hour = s.Engine.Clock.CurrentHour;
        var duplicate = new CompanyDeployment(
            s.Orchestrator.Battle, s.Company.Company, s.Company.Sector, s.Company.Role);
        var unrelatedSector = new BattleSector(
            s.Destination.Id, "Autre secteur", TerrainType.Plains);

        Assert.Throws<InvalidOperationException>(() => s.Orchestrator.TryOrderAdvance(
            s.Battalion, duplicate, s.Destination, hour));
        Assert.Throws<InvalidOperationException>(() => s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, unrelatedSector, hour));
        Assert.Empty(s.Orchestrator.ReactionExecution!.PendingMovements);
        Assert.False(s.Company.IsInTransit);
    }

    [Fact]
    public void AdvanceLeavesTheOrderSlotAvailableWhileTheCompanyIsRouted()
    {
        var s = CreateAdvanceScenario();
        long hour = s.Engine.Clock.CurrentHour;

        s.Company.SetRouted(true);
        Assert.False(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, hour));
        Assert.False(s.Company.IsInTransit);
        Assert.Empty(s.Orchestrator.ReactionExecution!.PendingMovements);

        s.Company.SetRouted(false);
        Assert.True(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, hour));
    }

    [Fact]
    public void AdvanceRequiresTheCurrentBattleHour()
    {
        var s = CreateAdvanceScenario();
        long startHour = s.Engine.Clock.CurrentHour;
        Assert.Throws<InvalidOperationException>(() => s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, startHour + 1));
        s.Engine.Tick();
        Assert.Throws<InvalidOperationException>(() => s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, startHour));
        Assert.Empty(s.Orchestrator.ReactionExecution!.PendingMovements);
        Assert.True(s.Orchestrator.TryOrderAdvance(
            s.Battalion, s.Company, s.Destination, s.Engine.Clock.CurrentHour));
    }

        // Même bataille pour le réseau, le mouvement et les ticks du moteur.
    private static (TacticalRegimentalOrderRelay Relay, TacticalRegimentalOrder Order,
        TacticalCommunicationLink LastLink) CreateAdvanceRelay(
        AdvanceScenario s, TacticalCommunicationNetwork network)
    {
        var battalion = s.Battalion;
        var regiment = battalion.ParentRegiment!;
        var division = regiment.ParentDivision!;
        var order = new TacticalRegimentalOrder(division, regiment, battalion, s.Destination);
        var middle = network.ForRegiment(regiment);
        network.AddDirectedLink(network.ForDivision(division), middle,
            TacticalCommunicationMedium.Courier, delayMinutes: 7);
        var lastLink = network.AddDirectedLink(middle, network.ForBattalion(battalion),
            TacticalCommunicationMedium.Courier, delayMinutes: 11);
        return (new TacticalRegimentalOrderRelay(new TacticalMessageRouter(network)), order, lastLink);
    }

    [Theory]
    [InlineData(60, 67, 78, 2)]
    [InlineData(101, 108, 119, 2)]
    [InlineData(102, 109, 120, 2)]
    [InlineData(103, 110, 121, 3)]
    public void ReceivedAdvanceMovesOnlyTheDesignatedCompanyOnTheNextTick(
        long sent, long atRegiment, long atBattalion, long hour)
    {
        var s = CreateAdvanceScenario(withRegiment: true);
        using var network = new TacticalCommunicationNetwork(s.Orchestrator.Battle);
        var (relay, order, _) = CreateAdvanceRelay(s, network);
        var chosen = s.OtherCompany; // La seconde compagnie, décalée de 20 m.
        var departure = s.Geometry.GetPosition(chosen)!.Point;
        var stationary = s.Geometry.GetPosition(s.Company)!.Point;
        var execution = s.Orchestrator.ReactionExecution!;

        // À l'ouverture H1, puis à chaque heure précédant la remise.
        Assert.Equal(1L, s.Engine.Clock.CurrentHour);
        Assert.Null(relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, chosen));
        Assert.True(relay.Issue(order, sent));
        while (s.Engine.Clock.CurrentHour < hour)
        {
            s.Engine.Tick();
            Assert.Empty(execution.PendingMovements);
            if (s.Engine.Clock.CurrentHour < hour)
                Assert.Null(relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, chosen));
        }

        var result = Assert.IsType<TacticalReceivedAdvanceResult>(
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, chosen));
        Assert.Same(order, result.Receipt.Order);
        Assert.Equal(atRegiment, result.Receipt.RegimentReceivedMinute);
        Assert.Equal(atBattalion, result.Receipt.BattalionReceivedMinute);
        Assert.Same(chosen, result.Company);
        Assert.Equal(hour, result.ProcessedHour);
        Assert.True(result.Accepted);
        var movement = Assert.Single(execution.PendingMovements);
        Assert.Same(chosen, movement.Company);
        Assert.Same(order.Sector, movement.Destination);
        Assert.Equal(hour, movement.IssuedHour);
        Assert.True(chosen.IsInTransit);
        Assert.Equal(departure, s.Geometry.GetPosition(chosen)!.Point);
        Assert.Null(relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, chosen));

        // Sur ce trajet oblique, vérifier la progression vers le secteur assigné.
        s.Engine.Tick();
        Assert.Equal(hour + 1, s.Engine.Clock.CurrentHour);
        Assert.Same(movement, Assert.Single(execution.PendingMovements));
        var target = s.Geometry.GetSectorCenterPoint(order.Sector);
        var position = s.Geometry.GetPosition(chosen)!.Point;
        Assert.True(position.HorizontalDistanceTo(target) < departure.HorizontalDistanceTo(target));
        Assert.Same(s.Battalion, chosen.Company.ParentBattalion);
        Assert.Equal(stationary, s.Geometry.GetPosition(s.Company)!.Point);
        Assert.False(s.Company.IsInTransit);
    }

    [Fact]
    public void ReceivedAdvanceConsumesOnlyTheRefusedOrderBeforeANewDestination()
    {
        var s = CreateAdvanceScenario(withRegiment: true);
        using var network = new TacticalCommunicationNetwork(s.Orchestrator.Battle);
        var (relay, order, _) = CreateAdvanceRelay(s, network);
        var unreachable = order with { Sector = s.Disconnected };
        Assert.True(relay.Issue(unreachable, 60));
        Assert.True(relay.Issue(order, 61));
        s.Engine.Tick();
        s.Engine.Tick(); // Le scénario ne traite la file qu'à H3.

        var refused = Assert.IsType<TacticalReceivedAdvanceResult>(
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
        Assert.Same(unreachable, refused.Receipt.Order);
        Assert.False(refused.Accepted);
        Assert.False(s.Company.IsInTransit);
        Assert.Empty(s.Orchestrator.ReactionExecution!.PendingMovements);

        var accepted = Assert.IsType<TacticalReceivedAdvanceResult>(
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
        Assert.Same(order, accepted.Receipt.Order);
        Assert.Equal(79L, accepted.Receipt.BattalionReceivedMinute);
        Assert.Equal(3L, accepted.ProcessedHour);
        Assert.True(accepted.Accepted);
        Assert.Null(relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
    }

    [Fact]
    public void ReceivedAdvanceIsConsumedWhenMovementIsDisabled()
    {
        var s = CreateAdvanceScenario(movementEnabled: false, withRegiment: true);
        using var network = new TacticalCommunicationNetwork(s.Orchestrator.Battle);
        var (relay, order, _) = CreateAdvanceRelay(s, network);
        Assert.True(relay.Issue(order, 60));
        s.Engine.Tick();

        var result = Assert.IsType<TacticalReceivedAdvanceResult>(
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
        Assert.False(result.Accepted);
        Assert.Same(order, result.Receipt.Order);
        Assert.Null(relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
        Assert.False(s.Company.IsInTransit);
    }

    [Fact]
    public void ReceivedAdvanceWaitsForTheCorrectBattleAndCompany()
    {
        var s = CreateAdvanceScenario(withRegiment: true);
        var battle = s.Orchestrator.Battle;
        using var network = new TacticalCommunicationNetwork(battle);
        var (relay, order, _) = CreateAdvanceRelay(s, network);
        Assert.True(relay.Issue(order, 60));
        s.Engine.Tick();
        relay.Step(120); // La réception est déjà dans la file.

        var other = CreateAdvanceScenario();
        other.Engine.Tick(); // Même heure, autre bataille.
        var opponent = battle.FindDeployment(s.OpposingBattalion.Companies[0])!;
        Assert.Equal(s.Battalion.Id, s.OpposingBattalion.Id);
        var duplicate = new CompanyDeployment(
            battle, s.Company.Company, s.Company.Sector, s.Company.Role);
        Assert.Throws<InvalidOperationException>(() =>
            relay.ProcessNextAdvance(other.Orchestrator, s.Battalion, s.Company));
        Assert.Throws<InvalidOperationException>(() =>
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, opponent));
        Assert.Throws<InvalidOperationException>(() =>
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, duplicate));

        var result = Assert.IsType<TacticalReceivedAdvanceResult>(
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
        Assert.Same(order, result.Receipt.Order);
        Assert.True(result.Accepted);
    }

    [Fact]
    public void ReceivedAdvanceIsNotTakenAfterTheEngagementEnds()
    {
        var s = CreateAdvanceScenario(withRegiment: true);
        var battle = s.Orchestrator.Battle;
        using var network = new TacticalCommunicationNetwork(battle);
        var (relay, order, _) = CreateAdvanceRelay(s, network);
        Assert.True(relay.Issue(order, 60));
        s.Engine.Tick();
        relay.Step(120);
        Assert.True(battle.Engagement.End(null, s.Engine.Clock.CurrentHour));

        Assert.Throws<InvalidOperationException>(() =>
            relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
        Assert.Same(order, relay.TakeReceived(s.Battalion)?.Order);
        Assert.False(s.Company.IsInTransit);
    }

    [Fact]
    public void ReceivedAdvanceRequiresDeliveryBeyondTheRegiment()
    {
        var s = CreateAdvanceScenario(withRegiment: true);
        using var network = new TacticalCommunicationNetwork(s.Orchestrator.Battle);
        var (relay, order, lastLink) = CreateAdvanceRelay(s, network);
        Assert.True(relay.Issue(order, 60));
        relay.Step(67);
        Assert.Equal(67L, relay.GetRegimentReceivedMinute(order.Regiment, order));
        network.SetOperational(lastLink, false);
        s.Engine.Tick();

        Assert.Null(relay.ProcessNextAdvance(s.Orchestrator, s.Battalion, s.Company));
        Assert.Empty(s.Orchestrator.ReactionExecution!.PendingMovements);
        Assert.False(s.Company.IsInTransit);
    }

}
