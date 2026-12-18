using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalPersonnelContactTests
{
    private static readonly TacticalHitProfile HitProfile =
        new(2, 1, 0.6);

    private static readonly TacticalDefenseProfile DefenseProfile =
        new(1, 0.6, 0.3, 0.1, 0.5, 0.7);

    private sealed record Scenario(
        TacticalBattle Battle,
        TacticalGeometryMap Geometry,
        TacticalPerceptionState Perception,
        DiplomacySystem Diplomacy,
        CompanyDeployment Shooter,
        CompanyDeployment? SecondShooter,
        CompanyDeployment Target,
        Division French,
        Division German,
        BattleSector Sector);

    private static Division MakeDivision(
        Country country,
        Province province,
        int battalions)
    {
        var division = new Division(
            $"{country.Name} Division",
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower: battalions * 100,
                infantryEquipment: battalions * 100,
                artillery: 0,
                tanks: 0));

        for (int i = 1; i <= battalions; i++)
        {
            var battalion = new Battalion(
                i, $"Battalion {i}", BattalionType.Infantry);

            battalion.AddCompany(new Company(
                1, $"Company {i}", CompanyType.Infantry,
                new CompanyComposition(
                    manpower: 100,
                    infantryEquipment: 100,
                    ammunition: new AmmunitionTotals(
                        smallArms: 1000))));

            division.AddBattalion(battalion);
        }

        division.EnableHierarchicalResources();

        return division;
    }

    private static Scenario CreateScenario(
        int exposed = 30,
        double depth = 30,
        double frontage = 40,
        double reportedY = 0,
        bool secondShooter = false,
        double targetRangeMeters = 100,
        SectorFeature sectorFeatures = SectorFeature.Buildings)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Battle");

        var french = MakeDivision(
            france, province, secondShooter ? 2 : 1);

        var german = MakeDivision(germany, province, 1);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(france, germany);

        var engagements = new EngagementSystem(diplomacy);

        engagements.DetectProvinceEngagements(
            new[] { french, german }, currentHour: 1);

        var engagement =
            Assert.Single(engagements.ActiveEngagements);
        var battlefield = new TacticalBattlefield();
        var sector = new BattleSector(
            1, "Main", TerrainType.Plains,
            features: sectorFeatures);

        battlefield.AddSector(sector);

        var battle = new TacticalBattle(
            engagement, battlefield);

        var shooter = battle.DeployCompany(
            french.Battalions[0].Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        CompanyDeployment? second = null;

        if (secondShooter)
        {
            second = battle.DeployCompany(
                french.Battalions[1].Companies[0],
                sector,
                CompanyDeploymentRole.FrontLine);
        }

        var target = battle.DeployCompany(
            german.Battalions[0].Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var geometry = new TacticalGeometryMap(battle);

        geometry.DefineSector(
            sector, 100, 0, radiusMeters: 500);

        geometry.PlaceCompany(
            shooter,
            new TacticalPoint(0, 0, 100),
            facingDegrees: 90,
            frontageMeters: 40);

        if (second is not null)
        {
            geometry.PlaceCompany(
                second,
                new TacticalPoint(0, 10, 100),
                facingDegrees: 90,
                frontageMeters: 40);
        }

        geometry.PlaceCompany(
            target,
            new TacticalPoint(targetRangeMeters, 0, 100),
            facingDegrees: 270,
            frontageMeters: frontage);

        var perception = new TacticalPerceptionState(battle);

        var observations = new List<TacticalObservationEvent>
        {
            new(
                shooter,
                target,
                new TacticalPoint(targetRangeMeters, reportedY, 100),
                sector.Id,
                TacticalKnowledgeLevel.Located,
                PositionUncertaintyMeters: 10)
        };

        if (second is not null)
        {
            observations.Add(new TacticalObservationEvent(
                second,
                target,
                new TacticalPoint(targetRangeMeters, reportedY, 100),
                sector.Id,
                TacticalKnowledgeLevel.Located,
                PositionUncertaintyMeters: 10));
        }

        perception.Apply(1, observations);

        battle.PersonnelExposure.Set(
            target,
            new TacticalPersonnelExposure(
                exposed: exposed,
                sheltered: 100 - exposed,
                reserve: 0,
                exposedDepthMeters: depth));

        return new Scenario(
            battle,
            geometry,
            perception,
            diplomacy,
            shooter,
            second,
            target,
            french,
            german,
            sector);
    }

    private static void Fire(Scenario s, double maxRangeMeters = 250, int roundsPerWeapon = 3)
    {
        var orders = new List<TacticalFireOrder>
        {
            new(
                s.Shooter,
                s.Target,
                new TacticalDirectFireProfile(maxRangeMeters),
                WeaponsCommitted: 10,
                RoundsPerWeapon: roundsPerWeapon)
        };

        if (s.SecondShooter is not null)
        {
            orders.Add(new TacticalFireOrder(
                s.SecondShooter,
                s.Target,
                new TacticalDirectFireProfile(maxRangeMeters),
                WeaponsCommitted: 10,
                RoundsPerWeapon: roundsPerWeapon));
        }

        var phase = s.Battle.DirectFire.Execute(
            orders,
            s.Geometry,
            s.Diplomacy,
            s.Perception,
            hour: 1);

        Assert.Equal(orders.Count, phase.Events.Count);
    }

    private static TacticalPersonnelContactPhaseResult Resolve(
        Scenario s,
        ulong seed = 42)
    {
        return s.Battle.DirectFire.ResolvePersonnelLastPhase(
            HitProfile,
            DefenseProfile,
            seed);
    }

    /// <summary>
    /// Ajoute un petit secteur voisin couvert par
    /// l'emprise de la cible (front de 200 m).
    /// </summary>
    private static BattleSector AddCoveredNeighbor(Scenario s)
    {
        var neighbor = new BattleSector(
            2, "Neighbor", TerrainType.Plains);

        s.Battle.Battlefield.AddSector(neighbor);
        s.Battle.Battlefield.Connect(
            s.Sector, neighbor, 100);

        s.Geometry.DefineSector(
            neighbor, 100, 80, radiusMeters: 30);

        var index = new TacticalSectorPresenceIndex(
            s.Battle, s.Geometry);

        Assert.Contains(
            s.Target,
            index.GetCovering(neighbor));

        return neighbor;
    }

    [Fact]
    public void Exposure_MustMatchExistingPersonnel()
    {
        var s = CreateScenario();

        Assert.Throws<InvalidOperationException>(() =>
            s.Battle.PersonnelExposure.Set(
                s.Target,
                new TacticalPersonnelExposure(
                    30, 40, 20, 30)));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TacticalPersonnelExposure(
                -1, 50, 51, 30));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TacticalPersonnelExposure(
                30, 40, 30, 0));

        var distribution =
            s.Battle.PersonnelExposure.Get(s.Target);

        Assert.Equal(100, distribution.Total);
        Assert.Equal(30, distribution.Exposed);
    }

    [Fact]
    public void ReserveCanBeReachedAlongTheFrontAtDefaultDispersion()
    {
        var scenario = CreateScenario(
            exposed: 25, depth: 300, frontage: 300, targetRangeMeters: 300);
        scenario.Battle.PersonnelExposure.Set(
            scenario.Target, new TacticalPersonnelExposure(25, 0, 75, 300));

        var settings = TacticalHourlyCombatSettings.CreateDefault(42);
        Fire(scenario, maxRangeMeters: settings.Fire.MaxRangeMeters);
        var contact = Assert.Single(scenario.Battle.DirectFire.ResolvePersonnelLastPhase(
            settings.Hit, settings.Defense, seed: 42).Events);

        Assert.Equal(75, contact.Reserve.Personnel);
        Assert.True(contact.Reserve.ProbabilityPerRound > 0);
    }

    [Fact]
    public void EqualGroupsAtDefaultSettingsLeaveFireLineMoreVulnerable()
    {
        const double frontage = 300;
        const double fireLineDepth = 300;
        const int groupSize = 33;
        var scenario = CreateScenario(
            exposed: groupSize,
            depth: fireLineDepth,
            frontage: frontage,
            targetRangeMeters: 300);
        scenario.Target.Company.Composition!.Manpower.ApplyCasualties(
            new PersonnelCasualtyReport(1, 0, 0));
        scenario.Battle.PersonnelExposure.Set(
            scenario.Target, new TacticalPersonnelExposure(groupSize, groupSize, groupSize, fireLineDepth));

        var settings = TacticalHourlyCombatSettings.CreateDefault(42);
        Fire(scenario, maxRangeMeters: settings.Fire.MaxRangeMeters);
        var contact = Assert.Single(scenario.Battle.DirectFire.ResolvePersonnelLastPhase(
            settings.Hit, settings.Defense, seed: 42).Events);

        Assert.Equal(33, contact.ExposedPersonnel);
        Assert.Equal(33, contact.Sheltered.Personnel);
        Assert.Equal(33, contact.Reserve.Personnel);
        Assert.True(contact.Sheltered.ProbabilityPerRound > 0);
        Assert.True(contact.Reserve.ProbabilityPerRound > 0);
        Assert.True(contact.ProbabilityPerRound > contact.Sheltered.ProbabilityPerRound);
        Assert.True(contact.ProbabilityPerRound > contact.Reserve.ProbabilityPerRound);

        const double lateralProbability = 1.0;
        var hit = settings.Hit;
        var defense = settings.Defense;
        double silhouetteArea = Math.PI * hit.EffectiveTargetRadiusMeters * hit.EffectiveTargetRadiusMeters;
        double lineOccupation = -double.ExpM1(-groupSize * silhouetteArea / (frontage * fireLineDepth));
        double reserveOccupation = -double.ExpM1(
            -groupSize * silhouetteArea / (frontage * defense.ReserveDepthMeters));
        double pLine = contact.ProbabilityPerRound;
        double pShelter = contact.Sheltered.ProbabilityPerRound;
        double pReserve = contact.Reserve.ProbabilityPerRound;
        double conditionalShelter = pShelter / (1.0 - pLine);

        // A 300 m, les deux bords du front centré sont à plus de 40
        // écarts-types : la masse latérale vaut 1 à la précision du calcul.
        double expectedReserve = lateralProbability * (1.0 - pLine - pShelter)
            * reserveOccupation * (1.0 - defense.ReserveDefiladeFraction);
        Assert.Equal(0.9, defense.ShelterInterceptionFraction);
        Assert.Equal(0.9, defense.ReserveDefiladeFraction);
        Assert.Equal(lineOccupation, pLine, 14);
        Assert.InRange(Math.Abs(conditionalShelter - pLine * 0.1), 0.0, 1e-14);
        Assert.InRange(Math.Abs(pReserve - expectedReserve), 0.0, 1e-14);
    }

    [Fact]
    public void AddingShelterOrReserveDoesNotChangeTheSeededFireLineDraw()
    {
        var lineAlone = ResolveGroupsWithSixtyRounds(25, 0, 0);
        var withShelter = ResolveGroupsWithSixtyRounds(25, 35, 0);
        var withReserve = ResolveGroupsWithSixtyRounds(25, 0, 40);

        Assert.Equal(14L, lineAlone.ContactEvents);
        Assert.True(withShelter.Sheltered.ContactEvents > 0);
        Assert.True(withReserve.Reserve.ContactEvents > 0);
        Assert.Equal(lineAlone.ProbabilityPerRound, withShelter.ProbabilityPerRound);
        Assert.Equal(lineAlone.ProbabilityPerRound, withReserve.ProbabilityPerRound);
        Assert.Equal(lineAlone.ContactEvents, withShelter.ContactEvents);
        Assert.Equal(lineAlone.ContactEvents, withReserve.ContactEvents);
    }

    [Fact]
    public void PersonnelContactsUseOneDeterministicOutcomePerRound()
    {
        var contact = ResolveGroupsWithSixtyRounds(25, 35, 40);

        long noContact = contact.RoundsExpended - contact.ContactEvents
            - contact.Sheltered.ContactEvents - contact.Reserve.ContactEvents;
        Assert.Equal(60L, contact.RoundsExpended);
        Assert.Equal((25, 35, 40), (
            contact.ExposedPersonnel,
            contact.Sheltered.Personnel,
            contact.Reserve.Personnel));
        Assert.Equal(0.2462867880435, contact.ProbabilityPerRound, 12);
        Assert.Equal(0.2217405136288, contact.Sheltered.ProbabilityPerRound, 12);
        Assert.Equal(0.1742232862721, contact.Reserve.ProbabilityPerRound, 12);
        Assert.Equal((14L, 19L, 13L, 14L), (
            contact.ContactEvents,
            contact.Sheltered.ContactEvents,
            contact.Reserve.ContactEvents,
            noContact));
    }

    [Fact]
    public void OffCenterReserveProbabilityAccountsForLateralDispersionAndBothEarlierGroups()
    {
        var reserveInAxis = ResolveGroupsWithSixtyRounds(0, 0, 40);
        var reserveAtEdge = ResolveGroupsWithSixtyRounds(0, 0, 40, reportedY: 10);
        var withEarlierGroups = ResolveGroupsWithSixtyRounds(25, 35, 40, reportedY: 10);

        // Au bord du front, l'occupation et le défilement restent les mêmes.
        // Le rapport des probabilités des réserves seules mesure la masse latérale.
        double edgeProbability = reserveAtEdge.Reserve.ProbabilityPerRound;
        Assert.InRange(edgeProbability / reserveInAxis.Reserve.ProbabilityPerRound, 0.49, 0.51);

        double pLine = withEarlierGroups.ProbabilityPerRound;
        double pShelter = withEarlierGroups.Sheltered.ProbabilityPerRound;
        double expectedReserve = edgeProbability * (1.0 - pLine - pShelter);
        Assert.True(pLine > 0);
        Assert.True(pShelter > 0);
        Assert.Equal(expectedReserve, withEarlierGroups.Reserve.ProbabilityPerRound, 14);
    }

    private static TacticalPersonnelContactEvent ResolveGroupsWithSixtyRounds(
        int exposed, int sheltered, int reserve, double reportedY = 0)
    {
        var scenario = CreateScenario(
            exposed: exposed, depth: 20, frontage: 20, reportedY: reportedY);
        int absent = 100 - exposed - sheltered - reserve;
        if (absent > 0)
        {
            // Le scénario contient exactement les effectifs des groupes du témoin.
            scenario.Target.Company.Composition!.Manpower.ApplyCasualties(
                new PersonnelCasualtyReport(absent, 0, 0));
        }

        scenario.Battle.PersonnelExposure.Set(
            scenario.Target, new TacticalPersonnelExposure(exposed, sheltered, reserve, 20));

        var hit = new TacticalHitProfile(1, 0, 1.2);
        var defense = new TacticalDefenseProfile(
            1, 0.6, 0.3, 0, 0, 0,
            shelterInterceptionFraction: 0.1,
            reserveDepthMeters: 20,
            reserveDefiladeFraction: 0.1);
        Fire(scenario, roundsPerWeapon: 6);
        return Assert.Single(scenario.Battle.DirectFire.ResolvePersonnelLastPhase(
            hit, defense, seed: 42).Events);
    }

    [Fact]
    public void NinetyPercentEntrenchmentLeavesOneTenthOfTheFireLineProbability()
    {
        var open = CreateScenario(exposed: 80, sectorFeatures: SectorFeature.Entrenchments);
        var entrenched = CreateScenario(exposed: 80, sectorFeatures: SectorFeature.Entrenchments);
        entrenched.Battle.DefensiveState.Set(
            entrenched.Target,
            new TacticalDefensiveDisposition(
                TacticalStance.Standing,
                TacticalCover.Entrenchment));

        var defense = new TacticalDefenseProfile(
            1, 0.6, 0.3, 0.1, 0.5, entrenchmentInterceptionFraction: 0.9);
        Fire(open);
        Fire(entrenched);

        var withoutCover = Assert.Single(open.Battle.DirectFire.ResolvePersonnelLastPhase(
            HitProfile, defense, seed: 42).Events);
        var withCover = Assert.Single(entrenched.Battle.DirectFire.ResolvePersonnelLastPhase(
            HitProfile, defense, seed: 42).Events);

        Assert.True(withCover.ProbabilityPerRound > 0);
        Assert.True(withCover.ProbabilityPerRound < withoutCover.ProbabilityPerRound);
        Assert.Equal(0.1, withCover.ProbabilityPerRound / withoutCover.ProbabilityPerRound, 14);
    }

    [Theory]
    [InlineData(0, 0.6, 0.3)]
    [InlineData(1, 0, 0.3)]
    [InlineData(1, 0.6, 0)]
    public void DefenseRejectsZeroExposureForAnyStance(
        double standing, double crouched, double prone)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TacticalDefenseProfile(
            standing, crouched, prone, 0.1, 0.5, 0.7));
    }

    [Theory]
    [InlineData(1, 0.5, 0.7, 0.9, 0.9)]
    [InlineData(0.1, 1, 0.7, 0.9, 0.9)]
    [InlineData(0.1, 0.5, 1, 0.9, 0.9)]
    [InlineData(0.1, 0.5, 0.7, 1, 0.9)]
    [InlineData(0.1, 0.5, 0.7, 0.9, 1)]
    public void DefenseRejectsCompleteInterceptionForEachProtection(
        double vegetation, double building, double entrenchment, double shelter, double defilade)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TacticalDefenseProfile(
            1, 0.6, 0.3, vegetation, building, entrenchment,
            shelterInterceptionFraction: shelter,
            reserveDefiladeFraction: defilade));
    }

    [Fact]
    public void StrongerDefiladeReducesReserveContactsWithoutPreventingThem()
    {
        var lightlyDefiladed = CreateScenario(
            exposed: 0, depth: 300, frontage: 300, targetRangeMeters: 300);
        var stronglyDefiladed = CreateScenario(
            exposed: 0, depth: 300, frontage: 300, targetRangeMeters: 300);
        var settings = TacticalHourlyCombatSettings.CreateDefault(42);

        var light = ResolveReserve(lightlyDefiladed, 0.2);
        var strong = ResolveReserve(stronglyDefiladed, 0.9);

        Assert.True(strong > 0);
        Assert.True(strong < light);
        Assert.Equal((1 - 0.9) / (1 - 0.2), strong / light, 14);

        double ResolveReserve(Scenario scenario, double defilade)
        {
            scenario.Battle.PersonnelExposure.Set(
                scenario.Target, new TacticalPersonnelExposure(0, 0, 100, 300));
            var defense = new TacticalDefenseProfile(
                1, 0.6, 0.3, 0.1, 0.5, 0.7,
                reserveDefiladeFraction: defilade);
            Fire(scenario, maxRangeMeters: settings.Fire.MaxRangeMeters);
            var contact = Assert.Single(scenario.Battle.DirectFire.ResolvePersonnelLastPhase(
                settings.Hit, defense, seed: 42).Events);
            return contact.Reserve.ProbabilityPerRound;
        }
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(0, 100)]
    public void WithoutExposedSoldiers_ShelterAndReserveRemainVulnerable(
        int sheltered, int reserve)
    {
        var s = CreateScenario(exposed: 0);
        s.Battle.PersonnelExposure.Set(
            s.Target, new TacticalPersonnelExposure(0, sheltered, reserve, 30));
        Fire(s);
        var result = Resolve(s);
        var contact = Assert.Single(result.Events);
        var target = Assert.Single(result.Targets);

        Assert.Equal(0, contact.ProbabilityPerRound);
        Assert.Equal(0, contact.ContactEvents);
        Assert.Equal(0, target.ExpectedDistinctPersonnel);
        Assert.Equal(sheltered, contact.Sheltered.Personnel);
        Assert.Equal(reserve, contact.Reserve.Personnel);
        Assert.Equal(sheltered > 0, contact.Sheltered.ProbabilityPerRound > 0);
        Assert.Equal(reserve > 0, contact.Reserve.ProbabilityPerRound > 0);
    }

    [Fact]
    public void MoreExposedSoldiers_IncreaseContactProbability()
    {
        var sparse = CreateScenario(exposed: 10);
        var dense = CreateScenario(exposed: 80);

        Fire(sparse);
        Fire(dense);

        var first = Assert.Single(Resolve(sparse).Events);
        var second = Assert.Single(Resolve(dense).Events);

        Assert.True(
            second.ProbabilityPerRound >
            first.ProbabilityPerRound);
    }

    [Fact]
    public void ShootingAlongWideFront_CanReachFlank()
    {
        // Point vise 60 m sur le cote du centre reel.
        var narrow = CreateScenario(
            exposed: 80,
            frontage: 20,
            reportedY: 60);

        var wide = CreateScenario(
            exposed: 80,
            frontage: 200,
            reportedY: 60);

        Fire(narrow);
        Fire(wide);

        var a = Assert.Single(Resolve(narrow).Events);
        var b = Assert.Single(Resolve(wide).Events);

        // Front etroit : point vise hors emprise.
        // Front large : point vise dans l'emprise.
        Assert.True(
            b.ProbabilityPerRound >
            a.ProbabilityPerRound);
    }

    [Fact]
    public void SameSeedAndSituation_AreReproducible()
    {
        var first = CreateScenario(exposed: 80);
        var second = CreateScenario(exposed: 80);

        Fire(first);
        Fire(second);

        var a = Assert.Single(Resolve(first, 1234).Events);
        var b = Assert.Single(Resolve(second, 1234).Events);

        Assert.Equal(
            a.ProbabilityPerRound,
            b.ProbabilityPerRound);

        Assert.Equal(a.ContactEvents, b.ContactEvents);
    }

    [Fact]
    public void ChangingExposureAfterFire_DoesNotRewriteHistory()
    {
        var original = CreateScenario(exposed: 80);
        var changed = CreateScenario(exposed: 80);

        Fire(original);
        Fire(changed);

        changed.Battle.PersonnelExposure.Set(
            changed.Target,
            new TacticalPersonnelExposure(
                exposed: 5,
                sheltered: 5,
                reserve: 90,
                exposedDepthMeters: 30));

        changed.Battle.DefensiveState.Set(
            changed.Target,
            new TacticalDefensiveDisposition(
                TacticalStance.Prone,
                TacticalCover.Building));

        changed.Perception.Apply(
            2,
            Array.Empty<TacticalObservationEvent>());

        var a = Assert.Single(Resolve(original, 7).Events);
        var b = Assert.Single(Resolve(changed, 7).Events);

        Assert.Equal(80, b.ExposedPersonnel);
        Assert.Equal(20, b.Sheltered.Personnel);
        Assert.Equal(a.Sheltered, b.Sheltered);
        Assert.Equal(a.Reserve, b.Reserve);
        Assert.Equal(a.ProbabilityPerRound,
            b.ProbabilityPerRound);

        Assert.Equal(a.ContactEvents, b.ContactEvents);
    }

    [Fact]
    public void SeveralShooters_ProduceOneTargetSummary()
    {
        var s = CreateScenario(
            exposed: 80,
            secondShooter: true);

        Fire(s);
        var result = Resolve(s);

        Assert.Equal(2, result.Events.Count);

        var summary = Assert.Single(result.Targets);

        Assert.Same(s.Target, summary.Target);

        Assert.Equal(
            result.Events.Sum(e => e.ContactEvents),
            summary.ContactEvents);
        Assert.Equal(
            result.Events.Sum(e => e.Sheltered.ContactEvents),
            summary.Sheltered.ContactEvents);
        Assert.Equal(
            result.Events.Sum(e => e.Reserve.ContactEvents),
            summary.Reserve.ContactEvents);

        Assert.InRange(
            summary.ExpectedDistinctPersonnel,
            0,
            Math.Min(
                80.0,
                (double)summary.ContactEvents));
    }

    [Fact]
    public void MultipleSectorCoverage_DoesNotDuplicatePopulation()
    {
        var s = CreateScenario(
            exposed: 80,
            frontage: 200);

        AddCoveredNeighbor(s);

        Fire(s);
        var result = Resolve(s);

        Assert.Same(
            s.Target,
            Assert.Single(result.Targets).Target);

        Assert.Equal(
            100,
            s.German.GetCurrentResourceTotals()
                .Personnel.Available);
    }

    [Fact]
    public void MultipleSectorCoverage_DoesNotMultiplyProtection()
    {
        var open = CreateScenario(
            exposed: 80,
            frontage: 200);

        var covered = CreateScenario(
            exposed: 80,
            frontage: 200);

        // L'emprise de la cible traverse deux secteurs.
        AddCoveredNeighbor(covered);

        covered.Battle.DefensiveState.Set(
            covered.Target,
            new TacticalDefensiveDisposition(
                TacticalStance.Crouched,
                TacticalCover.Building));

        Fire(open);
        Fire(covered);

        var unprotected = Assert.Single(Resolve(open).Events);
        var protectedOnce = Assert.Single(Resolve(covered).Events);

        // Accroupi (0,6) derriere un batiment (1 - 0,5) :
        // la protection s'applique une seule fois, meme
        // si la compagnie couvre deux secteurs.
        Assert.True(unprotected.ProbabilityPerRound > 0);

        Assert.Equal(
            unprotected.ProbabilityPerRound * 0.3,
            protectedOnce.ProbabilityPerRound,
            10);
    }

    [Fact]
    public void ReportedPositionError_ReducesContactProbability()
    {
        // Meme cible reelle ; seul le point signale
        // a l'observateur differe.
        var accurate = CreateScenario(
            exposed: 80,
            reportedY: 0);

        var displaced = CreateScenario(
            exposed: 80,
            reportedY: 50);

        Fire(accurate);
        Fire(displaced);

        var a = Assert.Single(Resolve(accurate).Events);
        var b = Assert.Single(Resolve(displaced).Events);

        // Le tir vise le point connu du tireur,
        // jamais la position reelle de la cible.
        Assert.True(
            b.ProbabilityPerRound <
            a.ProbabilityPerRound);
    }

    [Fact]
    public void ContactResolution_DoesNotApplyCasualties()
    {
        var s = CreateScenario(exposed: 100);

        Fire(s);

        var attackerBefore =
            s.French.GetCurrentResourceTotals();

        var defenderBefore =
            s.German.GetCurrentResourceTotals();

        Resolve(s);

        Assert.Equal(
            attackerBefore,
            s.French.GetCurrentResourceTotals());

        Assert.Equal(
            defenderBefore,
            s.German.GetCurrentResourceTotals());

        Assert.Equal(
            970,
            attackerBefore.Ammunition.SmallArms);

        Assert.Equal(
            100,
            defenderBefore.Personnel.Available);
    }

    [Fact]
    public void PersonnelPhase_CannotBeResolvedTwice()
    {
        var s = CreateScenario();

        Fire(s);
        Resolve(s);

        Assert.Throws<InvalidOperationException>(() =>
            Resolve(s));
    }

    [Fact]
    public void DistinctPersonnelEstimate_RespectsBounds()
    {
        Assert.Equal(
            0,
            TacticalPersonnelContactResolver.ExpectedDistinct(0, 0));

        Assert.Equal(
            1,
            TacticalPersonnelContactResolver.ExpectedDistinct(1, 50));

        Assert.InRange(
            TacticalPersonnelContactResolver.ExpectedDistinct(10, 100),
            0,
            10);

        Assert.InRange(
            TacticalPersonnelContactResolver.ExpectedDistinct(100, 1),
            0,
            1);
    }
}
