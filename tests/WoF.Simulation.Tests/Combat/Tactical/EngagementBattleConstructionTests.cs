using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.World;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class EngagementBattleConstructionTests
{
    private static EngagementBattlePreparation Prepare(EngagementBattleTestScenario s)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(s.Field, s.Battle, out var ready, out _, s.Diplomacy));
        return ready;
    }

    [Theory]
    [InlineData(100, 25, 75)]
    [InlineData(8, 2, 6)]
    [InlineData(7, 1, 6)]
    [InlineData(5, 1, 4)]
    [InlineData(3, 1, 2)]
    [InlineData(2, 1, 1)]
    [InlineData(1, 1, 0)]
    public void InitialExposureUsesCurrentManpowerIncludingReserves(int remaining, int exposed, int reserve)
    {
        // Les pertes avant la préparation distinguent l'effectif courant de l'effectif autorisé.
        var s = new EngagementBattleTestScenario(menPerCompany: 104);
        foreach (var company in s.First.Battalions[0].Companies)
            company.Composition!.Manpower.ApplyCasualties(new PersonnelCasualtyReport(104 - remaining, 0, 0));

        var built = EngagementBattleBuilder.BuildPrepared(Prepare(s));
        var team = built.Battle.Deployments.Where(d => d.Company.ParentBattalion == s.First.Battalions[0]).ToArray();
        Assert.Equal(4, team.Length);
        Assert.Contains(team, d => d.Role == CompanyDeploymentRole.Reserve);
        foreach (var deployment in team)
        {
            var state = built.Battle.PersonnelExposure.Get(deployment);
            Assert.Equal((exposed, 0, reserve), (state.Exposed, state.Sheltered, state.Reserve));
        }
    }

    [Fact]
    public void ZeroManCompanyIsNotDeployed()
    {
        var s = new EngagementBattleTestScenario();
        var empty = s.First.Battalions[0].Companies[0];
        EngagementBattleTestScenario.Empty(empty);
        var built = EngagementBattleBuilder.BuildPrepared(Prepare(s));
        Assert.Equal(7, built.Battle.Deployments.Count);
        Assert.DoesNotContain(built.Battle.Deployments, d => d.Company == empty);
    }

    [Fact]
    public void ExposureDepthEqualsPreparedFrontage()
    {
        // Assez de compagnies sur le même secteur pour réduire effectivement un front.
        var s = new EngagementBattleTestScenario(companiesPerBattalion: 24);
        var ready = Prepare(s);
        Assert.Contains(ready.Companies, p => p.FrontageMeters < CompanyPlacementOptions.DefaultCompanyFrontageMeters);
        var built = EngagementBattleBuilder.BuildPrepared(ready);
        foreach (var (p, d) in ready.Companies.Zip(built.Battle.Deployments))
            Assert.Equal(p.FrontageMeters, built.Battle.PersonnelExposure.Get(d).ExposedDepthMeters);
    }

    [Fact]
    public void EveryDeploymentHasStationaryUnconcealedSignature()
    {
        var s = new EngagementBattleTestScenario();
        var built = EngagementBattleBuilder.BuildPrepared(Prepare(s));
        Assert.All(built.Battle.Deployments, d =>
        {
            Assert.True(built.Signatures.TryGet(d, out var signature));
            Assert.Equal(new TacticalUnitSignature(TacticalActivity.Stationary, TacticalConcealment.None), signature);
        });
    }

    [Fact]
    public void ConstructionLeavesEngagementInLegacyAndPreservesPhysicalState()
    {
        var s = new EngagementBattleTestScenario();
        var ready = Prepare(s);
        var participants = s.Battle.Participants.ToArray();
        var totals = participants.Select(d => d.GetCurrentResourceTotals()).ToArray();
        var logistics = participants.Select(d => (d.Organization, d.Fuel, d.Ammunition)).ToArray();
        var resources = ready.Companies.Select(p =>
            (p.Company, p.Company.Composition, Totals: FormationResourceTotals.Capture(p.Company.Composition!))).ToArray();
        var roles = participants.Select(d => (s.Battle.GetRole(d), s.Battle.GetEntryProvince(d))).ToArray();
        int cached = s.Cache.Count;
        var result = EngagementBattleBuilder.BuildPrepared(ready);

        Assert.Equal(EngagementCombatMode.LegacyOperational, s.System.GetCombatMode(s.Battle));
        Assert.True(s.Battle.IsActive);
        Assert.Same(s.Battle, result.Battle.Engagement);
        Assert.Equal(participants, s.Battle.Participants.ToArray());
        Assert.All(participants, d => Assert.Same(s.Battle, d.CurrentEngagement));
        Assert.Equal(roles, participants.Select(d => (s.Battle.GetRole(d), s.Battle.GetEntryProvince(d))).ToArray());
        Assert.Equal(logistics, participants.Select(d => (d.Organization, d.Fuel, d.Ammunition)).ToArray());
        Assert.Equal(totals, participants.Select(d => d.GetCurrentResourceTotals()).ToArray());
        foreach (var (company, composition, companyTotals) in resources)
        {
            Assert.Same(composition, company.Composition);
            Assert.Equal(companyTotals, FormationResourceTotals.Capture(company.Composition!));
        }
        Assert.Equal(cached, s.Cache.Count);
        Assert.Same(s.Field, s.Cache.GetOrGenerate(s.Battle));
        Assert.Same(s.Field.Grid, result.Layout.Grid);
        Assert.Same(s.Field.Partition, result.Layout.Partition);
    }

    [Fact]
    public void SameCompanyIdInTwoDivisionsCreatesTwoDistinctDeployments()
    {
        var s = new EngagementBattleTestScenario();
        var first = s.First.Battalions[0].Companies[0];
        var second = s.Second.Battalions[0].Companies[0];
        Assert.Equal(first.Id, second.Id);
        var built = EngagementBattleBuilder.BuildPrepared(Prepare(s));
        var a = Assert.Single(built.Battle.Deployments, d => d.Company == first);
        var b = Assert.Single(built.Battle.Deployments, d => d.Company == second);
        Assert.NotSame(a, b);
        Assert.Same(s.First, a.Company.ParentBattalion!.ParentDivision);
        Assert.Same(s.Second, b.Company.ParentBattalion!.ParentDivision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProvinceAndMeetingUsePreparedPlacements(bool meeting)
    {
        var s = new EngagementBattleTestScenario(meeting);
        Assert.Equal(meeting ? EngagementType.MeetingEngagement : EngagementType.ProvinceBattle, s.Battle.Type);
        var ready = Prepare(s);
        var built = EngagementBattleBuilder.BuildPrepared(ready);
        Assert.Equal(ready.BattlefieldSectorIds, built.Layout.RequestedGrandSectorIds);
        Assert.Same(built.Layout.Battlefield, built.Battle.Battlefield);
        Assert.Equal(ready.Companies.Count, built.Battle.Deployments.Count);
        Assert.True(EngagementDeploymentZones.TryCompute(s.Field, s.Battle, out var zones, out _, diplomacy: s.Diplomacy));

        foreach (var (p, d) in ready.Companies.Zip(built.Battle.Deployments))
        {
            Assert.Same(p.Company, d.Company);
            Assert.Same(p.Battalion, d.Company.ParentBattalion);
            Assert.Equal(p.Role, d.Role);
            Assert.Same(built.Layout.GetSector(p.Cell), d.Sector);
            var actual = Assert.IsType<CompanyTacticalPosition>(built.Map.GetPosition(d));
            Assert.Equal((p.Point, p.FacingDegrees, p.FrontageMeters), (actual.Point, actual.FacingDegrees, actual.FrontageMeters));
            if (d.Role == CompanyDeploymentRole.Reserve)
            {
                var rear = zones!.EnteringDivisions.Contains(p.Battalion.ParentDivision!)
                    ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
                Assert.Contains(s.Field.Partition.GetSectorOfCell(built.Layout.GetCellIndex(d.Sector)).Id, rear);
            }
        }
    }

    [Fact]
    public void SecondBuildProducesIdenticalPlacementsInAnIndependentBattle()
    {
        var ready = Prepare(new EngagementBattleTestScenario());
        var first = EngagementBattleBuilder.BuildPrepared(ready);
        var second = EngagementBattleBuilder.BuildPrepared(ready);
        Assert.NotSame(first.Battle, second.Battle);
        Assert.NotSame(first.Battle.Battlefield, second.Battle.Battlefield);
        Assert.Same(first.Layout.Grid, second.Layout.Grid);
        Assert.Equal(first.Layout.CellIndices, second.Layout.CellIndices);
        Assert.Equal(ready.Companies.Count, first.Battle.Deployments.Count);
        Assert.Equal(ready.Companies.Count, second.Battle.Deployments.Count);
        foreach (var (a, b) in first.Battle.Deployments.Zip(second.Battle.Deployments))
        {
            Assert.Same(a.Company, b.Company);
            Assert.NotSame(a.Sector, b.Sector);
            Assert.False(second.Battle.ContainsDeployment(a));
            Assert.Equal((first.Layout.GetCellIndex(a.Sector), a.Role), (second.Layout.GetCellIndex(b.Sector), b.Role));
            var pa = Assert.IsType<CompanyTacticalPosition>(first.Map.GetPosition(a));
            var pb = Assert.IsType<CompanyTacticalPosition>(second.Map.GetPosition(b));
            Assert.Equal((pa.Point, pa.FacingDegrees, pa.FrontageMeters), (pb.Point, pb.FacingDegrees, pb.FrontageMeters));
            Assert.Equal(first.Battle.PersonnelExposure.Get(a), second.Battle.PersonnelExposure.Get(b));
        }
        first.Signatures.Set(first.Battle.Deployments[0], new(TacticalActivity.Moving, TacticalConcealment.Strong));
        Assert.True(second.Signatures.TryGet(second.Battle.Deployments[0], out var unchanged));
        Assert.Equal(new TacticalUnitSignature(TacticalActivity.Stationary, TacticalConcealment.None), unchanged);
    }

    
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ReinforcementUsesFrozenRearAndFreeCentersInOrder(bool meeting, bool entering)
    {
        var scenario = new EngagementBattleTestScenario(meeting);
        var preparation = Prepare(scenario);
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var zones = preparation.Zones;
        Assert.Same(zones, built.InitialZones);

        var friendly = Assert.Single(entering ? zones.EnteringDivisions : zones.FacingDivisions);
        var opposing = Assert.Single(entering ? zones.FacingDivisions : zones.EnteringDivisions);
        var reinforcement = CreateReinforcementCandidate(scenario, friendly.Country!, entering, companies: 3);
        var companies = reinforcement.Battalions[0].Companies;
        EngagementBattleTestScenario.Empty(companies[1]);

        var rear = entering ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
        var front = entering ? zones.FacingFrontSectorIds : zones.EnteringFrontSectorIds;
        int occupiedCell = FreeRearCells(built, rear).First();
        var occupiedSector = built.Layout.GetSector(occupiedCell);
        var existing = built.Battle.Deployments.First(deployment =>
            ReferenceEquals(deployment.Company.ParentBattalion!.ParentDivision, friendly)
            && deployment.Role == CompanyDeploymentRole.FrontLine);
        // Le premier centre disponible devient occupé avant la préparation du renfort.
        existing.ApplyMovementArrival(occupiedSector, existing.Role, isInTransit: false);
        built.Map.RelocateCompany(existing, occupiedSector, built.Layout.GetCellCenter(occupiedSector));

        var participants = scenario.Battle.Participants.ToArray();
        var deployments = built.Battle.Deployments.ToArray();
        var positions = built.Map.CompanyPositions.ToArray();
        var totals = reinforcement.GetCurrentResourceTotals();
        int[] expectedCells = FreeRearCells(built, rear).Take(2).ToArray();
        Assert.Equal(2, expectedCells.Length);

        Assert.True(EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, scenario.Diplomacy, out var placements, out var refusal));
        Assert.Equal(EngagementReinforcementRefusal.None, refusal);
        Assert.Equal(expectedCells, placements!.Select(placement => placement.Cell).ToArray());
        Assert.DoesNotContain(placements, placement => placement.Cell == occupiedCell);
        Assert.Same(companies[0], placements[0].Company);
        Assert.Same(companies[2], placements[1].Company);

        TacticalPoint[] frontCenters = built.Layout.CellIndices
            .Where(cell => front.Contains(built.Layout.Partition.GetSectorOfCell(cell).Id))
            .Select(cell => built.Layout.GetCellCenter(built.Layout.GetSector(cell)))
            .ToArray();
        Assert.All(placements, placement =>
        {
            Assert.Same(reinforcement.Battalions[0], placement.Battalion);
            Assert.Equal(CompanyDeploymentRole.Reserve, placement.Role);
            Assert.Equal(built.Layout.Partition.GetSectorOfCell(placement.Cell).Id, placement.GrandSectorId);
            Assert.Contains(placement.GrandSectorId, rear);
            Assert.Equal(built.Layout.GetCellCenter(built.Layout.GetSector(placement.Cell)), placement.Point);
            Assert.Equal(CompanyPlacementOptions.DefaultCompanyFrontageMeters, placement.FrontageMeters);

            var nearestFront = frontCenters.OrderBy(point => HorizontalDistanceSquared(point, placement.Point)).First();
            Assert.Equal(TacticalGeometryMap.RelativeBearingDegrees(placement.Point, 0, nearestFront),
                placement.FacingDegrees, precision: 9);
        });

        // La division d'origine peut être vide depuis le début de la bataille.
        // Rejouer la préparation initiale refuserait alors ce placement.
        foreach (var company in opposing.Battalions[0].Companies)
            EngagementBattleTestScenario.Empty(company);

        Assert.True(EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, scenario.Diplomacy, out var repeated, out _));
        Assert.Equal(placements.ToArray(), repeated!.ToArray());
        Assert.Same(zones, built.InitialZones);
        Assert.Same(preparation.Field.Grid, built.Layout.Grid);
        Assert.Same(built.Layout.Battlefield, built.Battle.Battlefield);
        Assert.Equal(participants, scenario.Battle.Participants.ToArray());
        Assert.Equal(deployments, built.Battle.Deployments.ToArray());
        Assert.Equal(positions, built.Map.CompanyPositions.ToArray());
        Assert.Equal(totals, reinforcement.GetCurrentResourceTotals());
        Assert.Null(reinforcement.CurrentEngagement);
    }

    [Fact]
    public void SameCountryKeepsItsProvinceCampWithEmptyDiplomacy()
    {
        var scenario = new EngagementBattleTestScenario();
        var preparation = Prepare(scenario);
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var entering = Assert.Single(preparation.Zones.EnteringDivisions);
        var reinforcement = EngagementBattleTestScenario.Formation(
            scenario.Province, entering.Country!, companiesPerBattalion: 1);

        Assert.True(EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, new DiplomacySystem(), out var placements, out var refusal));

        Assert.Equal(EngagementReinforcementRefusal.None, refusal);
        Assert.Contains(Assert.Single(placements!).GrandSectorId, preparation.Zones.EnteringRearSectorIds);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ThirdCountryRequiresExactlyOneHostileCamp(bool hostileToRed, bool hostileToBlue)
    {
        var scenario = new EngagementBattleTestScenario();
        var preparation = Prepare(scenario);
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var third = new Country(3, "Tiers");

        // Une diplomatie distincte prouve que le placement utilise les relations fournies.
        var diplomacy = new DiplomacySystem();
        if (hostileToRed)
            diplomacy.DeclareWar(third, scenario.Red);
        if (hostileToBlue)
            diplomacy.DeclareWar(third, scenario.Blue);
        var reinforcement = EngagementBattleTestScenario.Formation(scenario.Province, third, companiesPerBattalion: 1);

        bool success = EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, diplomacy, out var placements, out var refusal);

        Assert.Equal(hostileToRed != hostileToBlue, success);
        if (!success)
        {
            Assert.Equal(EngagementReinforcementRefusal.ParticipantWithoutSide, refusal);
            Assert.Null(placements);
            return;
        }

        Assert.Equal(EngagementReinforcementRefusal.None, refusal);
        var ally = hostileToRed ? scenario.Blue : scenario.Red;
        var rear = preparation.Zones.EnteringDivisions.Any(division => ReferenceEquals(division.Country, ally))
            ? preparation.Zones.EnteringRearSectorIds : preparation.Zones.FacingRearSectorIds;
        Assert.Contains(Assert.Single(placements!).GrandSectorId, rear);
    }

    [Fact]
    public void MeetingReinforcementIsRefusedWhenOriginAndDiplomacyConflict()
    {
        var scenario = new EngagementBattleTestScenario(meeting: true);
        var preparation = Prepare(scenario);
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var entering = Assert.Single(preparation.Zones.EnteringDivisions);
        // Le candidat vient du côté d'en face, où se trouve son ennemi.
        var reinforcement = CreateReinforcementCandidate(scenario, entering.Country!, entering: false, companies: 1);

        Assert.False(EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, scenario.Diplomacy, out var placements, out var refusal));
        Assert.Equal(EngagementReinforcementRefusal.ParticipantWithoutSide, refusal);
        Assert.Null(placements);
    }

    [Fact]
    public void MeetingReinforcementRejectsTransitOnAnotherConnection()
    {
        var scenario = new EngagementBattleTestScenario(meeting: true);
        var preparation = Prepare(scenario);
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var entering = Assert.Single(preparation.Zones.EnteringDivisions);
        var origin = scenario.Battle.MeetingBorderNeighbor!;
        var foreignDestination = new Province(scenario.Battle.BattlefieldProvince.Id, "Autre province");
        origin.ConnectTo(foreignDestination);
        var reinforcement = EngagementBattleTestScenario.Formation(
            origin, entering.Country!, companiesPerBattalion: 1);
        Assert.True(reinforcement.TryStartMovement(
            foreignDestination, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        reinforcement.AdvanceOneHour();

        // L'origine est la bonne, mais le second objet de province désigne une autre liaison.
        Assert.Throws<InvalidOperationException>(() => EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, scenario.Diplomacy, out _, out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LegacyOrEmptyReinforcementIsRefusedWithoutPlacements(bool legacy)
    {
        var scenario = new EngagementBattleTestScenario();
        var built = EngagementBattleBuilder.BuildPrepared(Prepare(scenario));
        var reinforcement = EngagementBattleTestScenario.Formation(
            scenario.Province, scenario.Red, hierarchical: !legacy, companiesPerBattalion: 1);
        if (!legacy)
            EngagementBattleTestScenario.Empty(Assert.Single(reinforcement.Battalions[0].Companies));

        Assert.False(EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, scenario.Diplomacy, out var placements, out var refusal));
        Assert.Equal(legacy ? EngagementReinforcementRefusal.LegacyResources : EngagementReinforcementRefusal.NoCompanies,
            refusal);
        Assert.Null(placements);
        Assert.Null(reinforcement.CurrentEngagement);
    }

    [Fact]
    public void ReinforcementRefusesEntireLotWhenRearCannotFit()
    {
        var scenario = new EngagementBattleTestScenario();
        var preparation = Prepare(scenario);
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        int available = FreeRearCells(built, preparation.Zones.EnteringRearSectorIds).Count();
        Assert.True(available > 0);
        var entering = Assert.Single(preparation.Zones.EnteringDivisions);
        var reinforcement = EngagementBattleTestScenario.Formation(
            scenario.Province, entering.Country!, companiesPerBattalion: available + 1);
        var deployments = built.Battle.Deployments.ToArray();
        var positions = built.Map.CompanyPositions.ToArray();

        Assert.False(EngagementBattleBuilder.TryPrepareReinforcement(
            built, reinforcement, scenario.Diplomacy, out var placements, out var refusal));
        Assert.Equal(EngagementReinforcementRefusal.NotEnoughRearPositions, refusal);
        Assert.Null(placements);
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Equal(deployments, built.Battle.Deployments.ToArray());
        Assert.Equal(positions, built.Map.CompanyPositions.ToArray());
    }

    [Fact]
    public void ReinforcementRejectsMapFromOtherBattleEvenOnSameGrid()
    {
        var scenario = new EngagementBattleTestScenario();
        var preparation = Prepare(scenario);
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var other = EngagementBattleBuilder.BuildPrepared(preparation);
        var inconsistent = built with { Map = other.Map };
        var reinforcement = EngagementBattleTestScenario.Formation(scenario.Province, scenario.Red);

        Assert.Throws<InvalidOperationException>(() => EngagementBattleBuilder.TryPrepareReinforcement(
            inconsistent, reinforcement, scenario.Diplomacy, out _, out _));
    }

    private static Division CreateReinforcementCandidate(
        EngagementBattleTestScenario scenario, Country country, bool entering, int companies)
    {
        if (scenario.Battle.Type == EngagementType.ProvinceBattle)
            return EngagementBattleTestScenario.Formation(scenario.Province, country, companiesPerBattalion: companies);

        var entryNeighbor = scenario.Battle.MeetingBorderNeighbor!;
        var province = scenario.Battle.BattlefieldProvince;
        var origin = entering ? entryNeighbor : province;
        var destination = entering ? province : entryNeighbor;
        var candidate = EngagementBattleTestScenario.Formation(origin, country, companiesPerBattalion: companies);
        Assert.True(candidate.TryStartMovement(destination, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        candidate.AdvanceOneHour();
        return candidate;
    }

    private static IEnumerable<int> FreeRearCells(
        EngagementBattleBuildResult built, IReadOnlyList<int> rear)
    {
        var occupied = built.Map.CompanyPositions.Select(position => position.Point).ToHashSet();
        return built.Layout.CellIndices
            .Where(cell => rear.Contains(built.Layout.Partition.GetSectorOfCell(cell).Id))
            .Where(cell => !occupied.Contains(built.Layout.GetCellCenter(built.Layout.GetSector(cell))));
    }

    private static double HorizontalDistanceSquared(TacticalPoint first, TacticalPoint second)
    {
        double dx = first.XMeters - second.XMeters;
        double dy = first.YMeters - second.YMeters;
        return dx * dx + dy * dy;
    }

    private static void AssertStale(EngagementBattlePreparation preparation)
    {
        var error = Assert.Throws<InvalidOperationException>(() => EngagementBattleBuilder.BuildPrepared(preparation));
        Assert.Contains("Prepare again", error.Message);
    }

    [Fact]
    public void EndedEngagementIsRejected()
    {
        var s = new EngagementBattleTestScenario();
        var ready = Prepare(s);
        s.Battle.End(null, 2);
        AssertStale(ready);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedParticipantsAreRejected(bool reinforcement)
    {
        var s = new EngagementBattleTestScenario();
        var ready = Prepare(s);
        if (reinforcement)
            s.Battle.AddParticipant(EngagementBattleTestScenario.Formation(s.Province, s.Blue), 2);
        else
            s.Second.LeaveEngagement(s.Battle);
        AssertStale(ready);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedCompanyStrengthIsRejected(bool previouslyEmpty)
    {
        var s = new EngagementBattleTestScenario(menPerCompany: 7);
        var company = s.Second.Battalions[0].Companies[0];
        if (previouslyEmpty)
            EngagementBattleTestScenario.Empty(company);
        var ready = Prepare(s);
        var pool = company.Composition!.Manpower;
        if (previouslyEmpty)
            Assert.Equal(1, pool.Reinforce(1));
        else
            pool.ApplyCasualties(new PersonnelCasualtyReport(1, 0, 0));
        AssertStale(ready);
    }
}