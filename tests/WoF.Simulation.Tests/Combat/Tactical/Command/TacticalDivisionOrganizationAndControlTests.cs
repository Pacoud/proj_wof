using WoF.Simulation.Core;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.Military.Recovery;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalDivisionOrganizationAndControlTests
{
    private sealed record SmallTacticalProvinceScenario(
        SimulationEngine Engine,
        Country Red,
        Country Blue,
        Province Province,
        Province Border,
        Division RedDivision,
        Division BlueDivision,
        Queue<Company> RedPool,
        Queue<Company> BluePool,
        Engagement Engagement,
        EngagementBattleBuildResult Built,
        TacticalBattlefieldControlGauge Gauge);

    private static Division CreateHierarchicalDivision(
        string name,
        Country country,
        Province province,
        double maxOrganization,
        params (int Authorized, int Current, double Cohesion)[] companySpecs)
    {
        int totalAuthorized = companySpecs.Sum(c => c.Authorized);
        var division = new Division(
            name,
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            maxOrganization: maxOrganization,
            composition: new DivisionComposition(
                manpower: totalAuthorized,
                infantryEquipment: 0,
                artillery: 0,
                tanks: 0));

        var battalion = new Battalion(1, $"{name}-B1", BattalionType.Infantry);
        for (int i = 0; i < companySpecs.Length; i++)
        {
            var (authorized, current, cohesion) = companySpecs[i];
            var company = new Company(
                i + 1,
                $"{name}-C{i + 1}",
                CompanyType.Infantry,
                new CompanyComposition(manpower: authorized));
            company.Cohesion = cohesion;
            battalion.AddCompany(company);
        }

        division.AddBattalion(battalion);
        division.EnableHierarchicalResources();

        for (int i = 0; i < companySpecs.Length; i++)
        {
            var (authorized, current, _) = companySpecs[i];
            int missing = authorized - current;
            if (missing > 0)
            {
                battalion.Companies[i].Composition!.Manpower.ApplyCasualties(
                    new PersonnelCasualtyReport(missing, 0, 0));
            }
        }

        return division;
    }

    private static SmallTacticalProvinceScenario CreateSmallTacticalScenario(
        bool meeting = false,
        bool neutralInitialProvince = false)
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(
            1,
            "Champ",
            TerrainType.Plains,
            owner: neutralInitialProvince ? null : blue);
        var border = new Province(2, "Voisine-Est", TerrainType.Plains, owner: red);
        var westBorder = new Province(3, "Voisine-Ouest", TerrainType.Plains, owner: blue);
        province.ConnectTo(border);
        province.ConnectTo(westBorder);

        const int columns = 35;
        const int rows = 4;
        const int cellCount = columns * rows;

        static (Division Division, Queue<Company> Pool) CreatePoolDivision(
            Province startProvince,
            Country country,
            int poolSize)
        {
            int totalCompanies = 1 + poolSize;
            var division = new Division(
                country.Name,
                startProvince,
                fuel: 100,
                ammunition: 100,
                country: country,
                composition: new DivisionComposition(
                    manpower: totalCompanies * 10,
                    infantryEquipment: 0,
                    artillery: 0,
                    tanks: 0));

            var mainBattalion = new Battalion(1, $"{country.Name}-B1", BattalionType.Infantry);
            mainBattalion.AddCompany(new Company(
                1,
                $"{country.Name}-1",
                CompanyType.Infantry,
                new CompanyComposition(manpower: 10)));
            division.AddBattalion(mainBattalion);

            var pool = new Queue<Company>(poolSize);
            var poolBattalion = new Battalion(2, $"{country.Name}-Pool", BattalionType.Infantry);
            for (int i = 0; i < poolSize; i++)
            {
                var company = new Company(
                    i + 2,
                    $"{country.Name}-Pool-{i + 1}",
                    CompanyType.Infantry,
                    new CompanyComposition(manpower: 10));
                poolBattalion.AddCompany(company);
                pool.Enqueue(company);
            }

            division.AddBattalion(poolBattalion);
            division.EnableHierarchicalResources();

            // Les compagnies de reserve restent vides avant TryBuild afin de ne pas etre placees a H0.
            foreach (var company in pool)
                EngagementBattleTestScenario.Empty(company);

            return (division, pool);
        }

        var (redDivision, redPool) = CreatePoolDivision(
            meeting ? border : province,
            red,
            poolSize: cellCount);
        var (blueDivision, bluePool) = CreatePoolDivision(
            province,
            blue,
            poolSize: cellCount);

        engine.AddDivision(redDivision);
        engine.AddDivision(blueDivision);
        engine.DeclareWar(red, blue);
        engine.Clock.AdvanceOneHour();

        if (meeting)
        {
            var march = new MovementPlan(DurationHours: 2, FuelPerHour: 0);
            Assert.True(redDivision.TryStartMovement(province, march));
            Assert.True(blueDivision.TryStartMovement(border, march));
            redDivision.AdvanceOneHour();
            blueDivision.AdvanceOneHour();
            engine.Engagements.DetectTransitEngagements(
                new[] { redDivision, blueDivision },
                currentHour: 1);
        }
        else
        {
            engine.Engagements.DetectProvinceEngagements(
                new[] { redDivision, blueDivision },
                currentHour: 1);
        }

        var engagement = Assert.Single(engine.Engagements.ActiveEngagements);
        var battlefieldProvince = engagement.BattlefieldProvince;
        var neighborDescriptors = ReferenceEquals(battlefieldProvince, province)
            ? new[]
            {
                new ProvinceNeighborBorder(border.Id, 90, 1),
                new ProvinceNeighborBorder(westBorder.Id, 270, 1)
            }
            : new[]
            {
                new ProvinceNeighborBorder(province.Id, 270, 1)
            };

        var descriptor = new ProvinceTerrainDescriptor(
            battlefieldProvince.Id,
            20261218,
            TerrainType.Plains,
            neighborDescriptors);
        var grid = new ProvinceHexGrid(descriptor, columns, rows);
        for (int cell = 0; cell < grid.CellCount; cell++)
            grid.SetTerrain(cell, TerrainType.Plains);

        var eastBorderCells = Enumerable.Range(0, grid.Rows)
            .Select(r => r * grid.Columns + (grid.Columns - 1))
            .ToArray();
        var westBorderCells = Enumerable.Range(0, grid.Rows)
            .Select(r => r * grid.Columns)
            .ToArray();
        if (ReferenceEquals(battlefieldProvince, province))
        {
            grid.SetBorderCells(0, eastBorderCells);
            grid.SetBorderCells(1, westBorderCells);
        }
        else
        {
            grid.SetBorderCells(0, westBorderCells);
        }

        var partition = GrandSectorPartition.Build(grid);
        var field = new ProvinceBattlefieldGrid(battlefieldProvince, grid, partition);
        Assert.True(
            EngagementBattleBuilder.TryBuild(
                field,
                engagement,
                out var preparation,
                out var refusal,
                engine.Diplomacy),
            $"Preparation refused: {refusal}");

        var built = engine.Engagements.AttachPreparedTacticalBattle(
            preparation!,
            out var gauge);

        return new SmallTacticalProvinceScenario(
            engine,
            red,
            blue,
            province,
            border,
            redDivision,
            blueDivision,
            redPool,
            bluePool,
            engagement,
            built,
            gauge);
    }

    private static List<CompanyDeployment> DeployOnGrandSectors(
        EngagementBattleBuildResult built,
        Queue<Company> companyPool,
        IReadOnlyList<int> grandSectorIds)
    {
        var deployed = new List<CompanyDeployment>();

        foreach (int gsId in grandSectorIds)
        {
            var grandSector = built.Layout.Partition.GetSector(gsId);
            foreach (int cell in grandSector.Cells)
            {
                var sector = built.Layout.GetSector(cell);
                var company = companyPool.Dequeue();
                company.Composition!.Manpower.Reinforce(10);

                var deployment = built.Battle.DeployCompany(
                    company,
                    sector,
                    CompanyDeploymentRole.FrontLine);
                built.Map.PlaceCompany(
                    deployment,
                    built.Map.GetSectorCenterPoint(sector),
                    facingDegrees: 90,
                    frontageMeters: 20);
                deployed.Add(deployment);
            }
        }

        return deployed;
    }

    private static (List<int> BelowSixty, List<int> AtLeastSixty, List<int> Remainder) PartitionGrandSectors(
        ProvinceBattlefieldLayout layout)
    {
        int total = layout.CellIndices.Count;
        var ordered = layout.IncludedGrandSectorIds
            .Select(id => layout.Partition.GetSector(id))
            .OrderByDescending(s => s.Cells.Count)
            .ThenBy(s => s.Id)
            .ToList();

        var belowSixty = new List<int>();
        int belowWeight = 0;

        foreach (var sector in ordered)
        {
            if (5L * (belowWeight + sector.Cells.Count) < 3L * total)
            {
                belowSixty.Add(sector.Id);
                belowWeight += sector.Cells.Count;
            }
        }

        var atLeastSixty = new List<int>(belowSixty);
        int atLeastWeight = belowWeight;
        var remainder = new List<int>();

        foreach (var sector in ordered)
        {
            if (atLeastSixty.Contains(sector.Id))
                continue;

            if (5L * atLeastWeight < 3L * total)
            {
                atLeastSixty.Add(sector.Id);
                atLeastWeight += sector.Cells.Count;
            }
            else
            {
                remainder.Add(sector.Id);
            }
        }

        Assert.True(belowSixty.Count > 0);
        Assert.True(5L * belowWeight < 3L * total);
        Assert.True(5L * atLeastWeight >= 3L * total);
        Assert.True(remainder.Count > 0);

        return (belowSixty, atLeastSixty, remainder);
    }

    [Fact]
    public void HierarchicalDivisionOrganizationWeightsCompaniesByAuthorizedManpowerAndScalesToMaxOrganization()
    {
        var country = new Country(1, "Azur");
        var province = new Province(1, "Plaine", owner: country);

        // Compagnie A (200 autorises, 0 courant, cohesion 10) + Compagnie B (20 autorises, 20 courants, cohesion 100).
        // Ponderee par Authorized = (200*10 + 20*100) / 220 = 4000 / 220 = 18.1818...
        // Mise a l'echelle sur MaxOrganization = 80 => 14.545454...
        var division = CreateHierarchicalDivision(
            "1re Division",
            country,
            province,
            maxOrganization: 80.0,
            (Authorized: 200, Current: 0, Cohesion: 10.0),
            (Authorized: 20, Current: 20, Cohesion: 100.0));

        double expected = ((200.0 * 10.0 + 20.0 * 100.0) / 220.0) * (80.0 / 100.0);
        Assert.Equal(expected, division.Organization, 6);
        Assert.False(division.IsBroken);

        // Meme si toutes les compagnies tombent a 0 de cohesion, la division hierarchique
        // ne passe pas automatiquement en IsBroken.
        foreach (var company in division.Battalions[0].Companies)
            company.Cohesion = 0.0;

        Assert.Equal(0.0, division.Organization, 6);
        Assert.False(division.IsBroken);

        // Une division Legacy conserve exactement son compteur dedie et sa rupture a 0.
        var legacy = new Division(
            "Division Legacy",
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            maxOrganization: 80.0);

        Assert.Equal(80.0, legacy.Organization, 6);
        Assert.Equal(25.0, legacy.LoseOrganization(25.0), 6);
        Assert.Equal(55.0, legacy.Organization, 6);
        Assert.False(legacy.IsBroken);

        Assert.Equal(55.0, legacy.LoseOrganization(55.0), 6);
        Assert.Equal(0.0, legacy.Organization, 6);
        Assert.True(legacy.IsBroken);
    }

    [Fact]
    public void HierarchicalOrganizationRecoversOnlyThroughCompanyCohesionRecovery()
    {
        var country = new Country(1, "Azur");
        var province = new Province(1, "Arriere", owner: country);

        var hierarchical = CreateHierarchicalDivision(
            "Division Hierarchique",
            country,
            province,
            maxOrganization: 100.0,
            (Authorized: 200, Current: 200, Cohesion: 40.0),
            (Authorized: 200, Current: 200, Cohesion: 100.0));

        var legacy = new Division(
            "Division Legacy",
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            maxOrganization: 100.0);
        legacy.LoseOrganization(30.0);

        Assert.Equal(70.0, hierarchical.Organization, 6);
        Assert.Equal(70.0, legacy.Organization, 6);

        // Abaisser aussi le compteur legacy interne pour prouver que RecoverOrganization
        // et OrganizationRecoverySystem ne font jamais remonter une division hierarchique.
        hierarchical.LoseOrganization(20.0);
        Assert.False(hierarchical.IsBroken);
        Assert.Equal(0.0, hierarchical.RecoverOrganization(10.0), 6);
        Assert.Equal(70.0, hierarchical.Organization, 6);

        // OrganizationRecoverySystem ne recupere que la division Legacy.
        var engine = new SimulationEngine(cohesionRecoveryPerHour: 4.0);
        engine.AddDivision(hierarchical);
        engine.AddDivision(legacy);

        engine.OrganizationRecovery.ProcessRecovery(engine.Divisions);
        Assert.Equal(70.0, hierarchical.Organization, 6);
        Assert.Equal(76.0, legacy.Organization, 6);

        // Un tick complet fait recuperer la division hierarchique uniquement via CompanyCohesionRecoverySystem :
        // compagnie 1 : 40 -> 44, compagnie 2 : 100 -> 100 => moyenne ponderee = 72 (pas +6 ni +8).
        engine.Tick();
        Assert.Equal(44.0, hierarchical.Battalions[0].Companies[0].Cohesion, 6);
        Assert.Equal(72.0, hierarchical.Organization, 6);
        Assert.Equal(82.0, legacy.Organization, 6);
    }

    [Fact]
    public void HierarchicalLoseOrganizationBreaksAtDerivedThresholdWithoutMutatingCompanyCohesion()
    {
        var country = new Country(1, "Azur");
        var province = new Province(1, "Plaine", owner: country);

        var division = CreateHierarchicalDivision(
            "Division Hierarchique",
            country,
            province,
            maxOrganization: 100.0,
            (Authorized: 100, Current: 100, Cohesion: 40.0));
        var company = division.Battalions[0].Companies[0];

        Assert.Equal(40.0, division.Organization, 6);

        // Une perte inferieure au seuil derive ne rompt pas la division et ne modifie pas la cohesion.
        division.LoseOrganization(10.0);
        Assert.False(division.IsBroken);
        Assert.Equal(40.0, company.Cohesion, 6);
        Assert.Equal(40.0, division.Organization, 6);

        // Une perte egale a l'organisation courante rompt la division (compatibilite Legacy/tests)
        // sans alterer la cohesion physique des compagnies.
        division.LoseOrganization(division.Organization);
        Assert.True(division.IsBroken);
        Assert.Equal(40.0, company.Cohesion, 6);
        Assert.Equal(40.0, division.Organization, 6);
    }

    [Fact]
    public void TacticalProvinceBattleTransfersProvinceControllerMidBattleFromGaugeAndPreservesOnNull()
    {
        var s = CreateSmallTacticalScenario(meeting: false, neutralInitialProvince: false);
        var (belowSixty, atLeastSixty, remainder) = PartitionGrandSectors(s.Built.Layout);

        // Mettre les deploiements initiaux en transit pour isoler exactement les secteurs occupes.
        foreach (var initial in s.Built.Battle.Deployments)
            initial.SetInTransit(true);

        // Heure 2 : Rouge prend strictement moins de 60 % des grands secteurs -> Bleu garde la province.
        var redFirstWave = DeployOnGrandSectors(s.Built, s.RedPool, belowSixty);
        var blueHold = DeployOnGrandSectors(s.Built, s.BluePool, remainder);

        s.Engine.Tick();

        Assert.True(s.Engagement.IsActive);
        Assert.Same(s.Blue, s.Gauge.Controller);
        Assert.Same(s.Blue, s.Province.Controller);

        // Heure 3 : Rouge complete jusqu'a >= 60 % -> transfert immediat de Province.Controller en cours de bataille.
        var extraForSixty = atLeastSixty.Except(belowSixty).ToList();
        var redSecondWave = DeployOnGrandSectors(s.Built, s.RedPool, extraForSixty);

        s.Engine.Tick();

        Assert.True(s.Engagement.IsActive);
        Assert.Same(s.Red, s.Gauge.Controller);
        Assert.Same(s.Red, s.Province.Controller);

        // Heure 4 : Rouge se retire en transit sur ses grands secteurs et Bleu reprend >= 60 % -> rebascule en cours de bataille.
        foreach (var unit in redFirstWave.Concat(redSecondWave))
            unit.SetInTransit(true);
        foreach (var unit in blueHold)
            unit.SetInTransit(true);

        DeployOnGrandSectors(s.Built, s.BluePool, atLeastSixty);

        s.Engine.Tick();

        Assert.True(s.Engagement.IsActive);
        Assert.Same(s.Blue, s.Gauge.Controller);
        Assert.Same(s.Blue, s.Province.Controller);

        // Cas null : une jauge sans controleur (aucun grand secteur tenu) ne remet jamais la province a null.
        var neutral = CreateSmallTacticalScenario(meeting: false, neutralInitialProvince: true);
        foreach (var unit in neutral.Built.Battle.Deployments)
            unit.SetInTransit(true);
        neutral.Province.ChangeController(neutral.Blue);

        neutral.Engine.Tick();

        Assert.True(neutral.Engagement.IsActive);
        Assert.Null(neutral.Gauge.Controller);
        Assert.Same(neutral.Blue, neutral.Province.Controller);

        // Cas MeetingEngagement : la jauge de rencontre sur liaison ne transfere pas le controle provincial.
        var meeting = CreateSmallTacticalScenario(meeting: true, neutralInitialProvince: false);
        var (_, meetingSixty, _) = PartitionGrandSectors(meeting.Built.Layout);
        foreach (var unit in meeting.Built.Battle.Deployments)
            unit.SetInTransit(true);

        var meetingProvince = meeting.Engagement.BattlefieldProvince;
        var initialMeetingController = meetingProvince.Controller;
        bool redHoldsMeetingProvince = ReferenceEquals(initialMeetingController, meeting.Red);
        var challengerCountry = redHoldsMeetingProvince ? meeting.Blue : meeting.Red;
        var challengerPool = redHoldsMeetingProvince ? meeting.BluePool : meeting.RedPool;

        DeployOnGrandSectors(meeting.Built, challengerPool, meetingSixty);

        meeting.Engine.Tick();

        Assert.True(meeting.Engagement.IsActive);
        Assert.Same(challengerCountry, meeting.Gauge.Controller);
        Assert.Same(initialMeetingController, meetingProvince.Controller);
        Assert.NotSame(challengerCountry, meetingProvince.Controller);
    }

    [Fact]
    public void TacticalProvinceBattleClosureGrantsProvinceToWinnerEvenBelowGaugeThresholdAndKeepsGaugeOnDraw()
    {
        // Cas A : Bleu cede la bataille alors que la jauge est encore sur Bleu (< 60 % pour Rouge).
        // Le seul camp capable restant (Rouge) prend tout de meme la province a la cloture.
        var winnerCase = CreateSmallTacticalScenario(meeting: false, neutralInitialProvince: false);
        var (belowSixty, _, remainder) = PartitionGrandSectors(winnerCase.Built.Layout);

        foreach (var unit in winnerCase.Built.Battle.Deployments)
            unit.SetInTransit(true);
        DeployOnGrandSectors(winnerCase.Built, winnerCase.RedPool, belowSixty);
        DeployOnGrandSectors(winnerCase.Built, winnerCase.BluePool, remainder);

        winnerCase.Engine.Tick();
        Assert.True(winnerCase.Engagement.IsActive);
        Assert.Same(winnerCase.Blue, winnerCase.Gauge.Controller);
        Assert.Same(winnerCase.Blue, winnerCase.Province.Controller);

        winnerCase.BlueDivision.LoseOrganization(winnerCase.BlueDivision.Organization);
        winnerCase.Engine.Tick();

        Assert.False(winnerCase.Engagement.IsActive);
        Assert.Same(winnerCase.Red, winnerCase.Engagement.WinnerCountry);
        Assert.Same(winnerCase.Red, winnerCase.Province.Controller);

        // Cas B : Rouge fait basculer la jauge lors de l'heure 2, puis les deux camps rompent
        // avant le traitement operationnel de cette meme heure (cloture sans vainqueur).
        // La province doit recevoir et conserver le controleur de la jauge (Rouge).
        var drawCase = CreateSmallTacticalScenario(meeting: false, neutralInitialProvince: false);
        var (_, drawSixty, _) = PartitionGrandSectors(drawCase.Built.Layout);

        foreach (var unit in drawCase.Built.Battle.Deployments)
            unit.SetInTransit(true);
        DeployOnGrandSectors(drawCase.Built, drawCase.RedPool, drawSixty);

        drawCase.Engine.Engagements.PrepareTacticalHours(2, drawCase.Engine.Divisions);
        Assert.Same(drawCase.Red, drawCase.Gauge.Controller);
        Assert.Same(drawCase.Blue, drawCase.Province.Controller);

        drawCase.RedDivision.LoseOrganization(drawCase.RedDivision.Organization);
        drawCase.BlueDivision.LoseOrganization(drawCase.BlueDivision.Organization);

        drawCase.Engine.Engagements.ProcessEngagements(
            2,
            drawCase.Engine.Divisions,
            drawCase.Engine.SupplyNetwork.Links);

        Assert.False(drawCase.Engagement.IsActive);
        Assert.Null(drawCase.Engagement.WinnerCountry);
        Assert.Same(drawCase.Red, drawCase.Province.Controller);
    }
}