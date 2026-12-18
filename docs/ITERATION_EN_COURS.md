# Itération en cours — Étape 2c : `Division.Organization` dérivée et attribution provinciale par la jauge

- **Commit de départ :** `60fb5702ae3edc433d9273619e99ff210ecc2d06` (Étape 2b — Retraite automatisée des divisions).
- **Date :** 18 décembre 2026.
- **Périmètre validé :**
  - **2 fichiers de production :** `src/WoF.Simulation/Military/Division.cs`, `src/WoF.Simulation/Military/Combat/EngagementSystem.cs` *(la garde dans `Division.RecoverOrganization` rend toute modification d’`OrganizationRecoverySystem.cs` redondante et inutile)*.
  - **4 fichiers de tests :** `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalDivisionOrganizationAndControlTests.cs` (nouveau) + migrations des anciennes assertions provisoires dans `CompanyCohesionRecoveryTests.cs`, `TacticalHourlyCombatOrchestratorTests.cs` et `EngagementBattleAttachmentTests.cs`.
  - **Journal :** ajout de l’entrée Étape 2c dans `Journaux_Dev.md` (laisser `# COMMIT #` vide).

---

## Bloc 1 — `src/WoF.Simulation/Military/Division.cs`

### 1a. Propriété `Organization` dérivée en mode `Hierarchical` (lignes 30–33)

Remplacer :

```csharp
    public double MaxOrganization { get; }

    public double Organization { get; private set; }
```

Par :

```csharp
    public double MaxOrganization { get; }

    private double _legacyOrganization;

    public double Organization =>
        ResourceMode == DivisionResourceMode.Hierarchical
            ? ComputeHierarchicalOrganization()
            : _legacyOrganization;
```

### 1b. Constructeur (lignes 119–120)

Remplacer :

```csharp
        MaxOrganization = maxOrganization;
        Organization = maxOrganization;
```

Par :

```csharp
        MaxOrganization = maxOrganization;
        _legacyOrganization = maxOrganization;
```

### 1c. `LoseOrganization` (lignes 392–412)

Remplacer toute la méthode `LoseOrganization` par :

```csharp
    public double LoseOrganization(double amount)
    {
        if (amount <= 0)
            return 0;

        double current = Organization;
        double lost =
            Math.Min(amount, _legacyOrganization);

        _legacyOrganization = Math.Round(
            _legacyOrganization - lost,
            2
        );

        if (_legacyOrganization <= 0
            || (ResourceMode == DivisionResourceMode.Hierarchical && amount >= current))
        {
            _legacyOrganization = 0;
            IsBroken = true;
        }

        return lost;
    }
```

### 1d. `RecoverOrganization` et calcul pondéré `ComputeHierarchicalOrganization` (lignes 519–539)

Remplacer toute la méthode `RecoverOrganization` par :

```csharp
    public double RecoverOrganization(double amount)
    {
        if (amount <= 0
            || ResourceMode == DivisionResourceMode.Hierarchical)
        {
            return 0;
        }

        if (_legacyOrganization >= MaxOrganization)
            return 0;

        double recovered =
            Math.Min(
                amount,
                MaxOrganization - _legacyOrganization
            );

        _legacyOrganization = Math.Round(
            _legacyOrganization + recovered,
            2
        );

        return recovered;
    }

    private double ComputeHierarchicalOrganization()
    {
        double weightedCohesion = 0.0;
        long totalAuthorizedWeight = 0;
        double unweightedCohesion = 0.0;
        int companyCount = 0;

        for (int b = 0; b < _battalions.Count; b++)
        {
            var companies = _battalions[b].Companies;
            for (int c = 0; c < companies.Count; c++)
            {
                var company = companies[c];
                companyCount++;
                unweightedCohesion += company.Cohesion;

                int authorized = company.Composition?.Manpower.Authorized ?? 0;
                if (authorized > 0)
                {
                    weightedCohesion += authorized * company.Cohesion;
                    totalAuthorizedWeight += authorized;
                }
            }
        }

        if (companyCount == 0)
            return 0.0;

        double averageCohesion = totalAuthorizedWeight > 0
            ? weightedCohesion / totalAuthorizedWeight
            : unweightedCohesion / companyCount;

        return Math.Clamp(
            averageCohesion * (MaxOrganization / 100.0),
            0.0,
            MaxOrganization);
    }
```

---

## Bloc 2 — `src/WoF.Simulation/Military/Combat/EngagementSystem.cs`

### 2a. Appel de synchronisation de la jauge dans `ProcessEngagements` (lignes 734–748)

Dans `ProcessEngagements`, juste avant `ApplyValidatedTacticalDepartures(...)`, ajouter l’appel :

```csharp
            ApplyTacticalBattlefieldControl(engagement);

            ApplyValidatedTacticalDepartures(
                engagement,
                participants,
                currentHour,
                divisions,
                infrastructureLinks);
```

### 2b. Méthode privée `ApplyTacticalBattlefieldControl` (juste au-dessus de `ApplyValidatedTacticalDepartures`, vers la ligne 1234)

Ajouter :

```csharp
    private void ApplyTacticalBattlefieldControl(Engagement engagement)
    {
        if (engagement.Type != EngagementType.ProvinceBattle
            || engagement.Province is not { } province
            || !_hourlyTacticalRegistrations.TryGetValue(engagement, out var registration)
            || registration.SectorControl is not { } sectorControl)
        {
            return;
        }

        if (sectorControl.Control.BattlefieldGauge.Controller is { } controller
            && !ReferenceEquals(province.Controller, controller))
        {
            province.ChangeController(controller);
        }
    }
```

---

## Bloc 3 — Nouveau fichier `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalDivisionOrganizationAndControlTests.cs`

Créer ce fichier avec le contenu suivant :

```csharp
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
```

---

## Bloc 4 — Migrations des anciennes assertions provisoires dans 3 fichiers de tests

### 4a. `tests/WoF.Simulation.Tests/Military/Recovery/CompanyCohesionRecoveryTests.cs`

Dans `SafeCompanyRecoversIndependentlyOfDivisionOrganization` (lignes 106–122), remplacer :

```csharp
        // L'organisation divisionnaire est deja maximale.
        Assert.Equal(
            division.MaxOrganization,
            division.Organization);

        engine.Tick();

        Assert.Equal(43.0, company.Cohesion, 6);

        engine.Tick();

        Assert.Equal(46.0, company.Cohesion, 6);

        Assert.Equal(
            division.MaxOrganization,
            division.Organization);
```

Par :

```csharp
        // En mode hierarchique, l'organisation divisionnaire est derivee
        // de la cohesion des compagnies, sans recuperation legacy parallele.
        Assert.Equal(40.0, division.Organization, 6);

        engine.Tick();

        Assert.Equal(43.0, company.Cohesion, 6);
        Assert.Equal(43.0, division.Organization, 6);

        engine.Tick();

        Assert.Equal(46.0, company.Cohesion, 6);

        Assert.Equal(46.0, division.Organization, 6);
```

Et remplacer toute la méthode `CohesionRecoveryDoesNotModifyDivisionOrganization` (lignes 444–475) par :

```csharp
    [Fact]
    public void CohesionRecoveryIsTheSingleSourceForHierarchicalDivisionOrganization()
    {
        var france = new Country(1, "France");
        var home = new Province(1, "Home", owner: france);

        var (controlDivision, controlCompany) =
            CreateDivision(france, home);

        var (testDivision, testCompany) =
            CreateDivision(france, home);

        controlDivision.LoseOrganization(20);
        testDivision.LoseOrganization(20);

        var controlEngine = new SimulationEngine();
        var testEngine = new SimulationEngine(3);

        controlEngine.AddDivision(controlDivision);
        testEngine.AddDivision(testDivision);

        controlEngine.Tick();
        testEngine.Tick();

        // OrganizationRecoverySystem ne double pas la recuperation
        // d'une division hierarchique.
        Assert.Equal(40.0, controlCompany.Cohesion, 6);
        Assert.Equal(40.0, controlDivision.Organization, 6);

        Assert.Equal(43.0, testCompany.Cohesion, 6);
        Assert.Equal(43.0, testDivision.Organization, 6);
    }
```

### 4b. `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs`

Aux **deux endroits** (lignes 1860–1863 dans `CompanyCohesionSurvivesTwoDistinctEngineEngagements` et lignes 2227–2230 dans `CompanyRecoversBetweenDistinctTacticalEngagements`), remplacer :

```csharp
        Assert.Equal(company.Composition.Manpower.Current,
            s.GermanDivision.GetCurrentResourceTotals().Personnel.Available);
        Assert.Equal(divisionOrganization, s.GermanDivision.Organization);
        Assert.False(s.GermanDivision.IsBroken);
```

Par :

```csharp
        Assert.Equal(company.Composition.Manpower.Current,
            s.GermanDivision.GetCurrentResourceTotals().Personnel.Available);
        Assert.Equal(company.Cohesion, s.GermanDivision.Organization, 6);
        Assert.True(s.GermanDivision.Organization < divisionOrganization);
        Assert.False(s.GermanDivision.IsBroken);
```

Et dans `FirstSalvoPublishesCohesionLossWithoutDoubleCounting` (lignes 1986–1991), remplacer :

```csharp
        // La cohesion tactique ne modifie pas directement
        // l'organisation operationnelle de la division.
        Assert.Equal(
            initialDivisionOrganization,
            s.GermanDivision.Organization);
```

Par :

```csharp
        // En mode hierarchique, l'organisation divisionnaire derive
        // directement de la cohesion des compagnies sans perte legacy supplementaire.
        Assert.Equal(
            german.CohesionAfter,
            s.GermanDivision.Organization,
            6);
        Assert.True(
            s.GermanDivision.Organization < initialDivisionOrganization);
```

### 4c. `tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs`

Dans `EncounterExplicitDepartureClosesOnceAndReachesSafety` (lignes 777–778), remplacer :

```csharp
        Assert.False(azure.IsBroken);
        Assert.Equal(organization, azure.Organization);
```

Par :

```csharp
        Assert.False(azure.IsBroken);
        double expectedAzureOrganization = azure.Battalions
            .SelectMany(b => b.Companies)
            .Average(c => c.Cohesion);
        Assert.Equal(expectedAzureOrganization, azure.Organization, 6);
        Assert.True(azure.Organization < organization);
```

---

## Bloc 5 — Entrée à ajouter en fin de `Journaux_Dev.md`

```markdown
---

## 18 décembre 2026 — Étape 2c : `Division.Organization` dérivée et attribution provinciale par la jauge

# COMMIT #

L’étape 2c ferme les deux derniers écarts entre la simulation tactique et la couche stratégique : en mode hiérarchique, l’organisation d’une division reflète désormais directement la cohésion réelle de ses compagnies, et la jauge de contrôle du champ de bataille transfère le contrôle de la province en cours de combat.

### Règle et modifications

- **Dérivation de `Division.Organization` ([Division.cs](src/WoF.Simulation/Military/Division.cs)).** Le compteur hérité est isolé dans `_legacyOrganization`. En mode `DivisionResourceMode.Legacy`, `Division.Organization` renvoie ce champ inchangé. En mode `DivisionResourceMode.Hierarchical`, la propriété délègue à `ComputeHierarchicalOrganization()`, qui parcourt les bataillons et compagnies sans allocation pour calculer la moyenne des `Company.Cohesion` pondérée par `Manpower.Authorized` (avec repli en moyenne simple si tous les poids sont nuls), ramenée à `MaxOrganization` et bornée dans `[0, MaxOrganization]`. Une compagnie décimée reste ainsi présente au dénominateur au lieu de faire remonter artificiellement la moyenne, et la chute à zéro n’active jamais `IsBroken` automatiquement afin de préserver la retraite progressive non omnisciente de 2b. `Division.RecoverOrganization` retourne `0` en mode hiérarchique pour éviter tout double comptage entre `OrganizationRecoverySystem` et `CompanyCohesionRecoverySystem`. `Division.LoseOrganization` préserve la compatibilité des batailles Legacy et des tests en rompant la division si `_legacyOrganization <= 0` ou `amount >= Organization`, sans altérer `Company.Cohesion`.
- **Transfert de `Province.Controller` par la jauge ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** Dans `ProcessEngagements`, `ApplyTacticalBattlefieldControl` s’exécute avant `ApplyValidatedTacticalDepartures` et `ResolveEngagementIfPossible` pour chaque `ProvinceBattle` dotée d’un `TacticalSectorOccupationControl` enregistré. Dès que `BattlefieldGauge.Controller` est non nul et diffère du contrôleur courant, `engagement.Province.ChangeController(controller)` est appliqué immédiatement en cours de bataille (prise à 60 %, maintien à 40 %). Si la jauge est nulle ou qu’il s’agit d’un `MeetingEngagement`, le contrôle provincial reste inchangé. À la clôture, `SimulationEngine.ProcessEndedEngagements` continue d’attribuer la province à `WinnerCountry` s’il reste un seul camp capable (même sous 60 % de la jauge), tout en conservant le contrôleur déjà posé par la jauge lors d’une clôture sans vainqueur.
- **Migration des tests historiques.** Les anciennes assertions qui vérifiaient la déconnexion provisoire entre `Company.Cohesion` et `Division.Organization` ont été migrées dans `CompanyCohesionRecoveryTests.cs`, `TacticalHourlyCombatOrchestratorTests.cs` et `EngagementBattleAttachmentTests.cs`.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `HierarchicalDivisionOrganizationWeightsCompaniesByAuthorizedManpowerAndScalesToMaxOrganization` | Vérifier la pondération par effectif théorique (`Authorized`), la mise à l’échelle `MaxOrganization`, l’absence d’auto-`IsBroken` à cohésion nulle et la préservation exacte du mode `Legacy`. |
| `HierarchicalOrganizationRecoversOnlyThroughCompanyCohesionRecovery` | Prouver que `Division.RecoverOrganization` et `OrganizationRecoverySystem` ne modifient pas une division hiérarchique et que seule `CompanyCohesionRecoverySystem` fait remonter son organisation, sans double comptage. |
| `HierarchicalLoseOrganizationBreaksAtDerivedThresholdWithoutMutatingCompanyCohesion` | Vérifier la compatibilité de `LoseOrganization` en mode hiérarchique (rupture à `amount >= Organization`, absence de rupture sous le seuil, aucune altération de `Company.Cohesion`). |
| `TacticalProvinceBattleTransfersProvinceControllerMidBattleFromGaugeAndPreservesOnNull` | Vérifier le transfert et la reconquête de `Province.Controller` en cours de bataille dès franchissement du seuil de la jauge, le maintien du contrôleur lorsque la jauge est `null`, et l’absence de transfert sur un `MeetingEngagement`. |
| `TacticalProvinceBattleClosureGrantsProvinceToWinnerEvenBelowGaugeThresholdAndKeepsGaugeOnDraw` | Vérifier qu’un camp vainqueur prend la province à la clôture même sous 60 % de la jauge, et qu’une clôture sans vainqueur le tick même d’une bascule de jauge conserve le contrôleur de la jauge. |
```

---

## Preuves sur les blocs avant saisie (18 décembre 2026)

Vérifié dans une copie isolée de `60fb570` complétée par les blocs ci-dessus, sous Debian WSL, SDK .NET `10.0.401` (`global.json`) :

- **Build Release** (`dotnet build PrototypeWoF.slnx -c Release`) : **0 avertissement, 0 erreur**.
- **Tests ciblés** (`TacticalDivisionOrganizationAndControlTests`) : **5/5 réussis** (`236 ms`).
- **Suite complète** (`dotnet test PrototypeWoF.slnx -c Release --no-build`) : **1 242/1 242 réussis**, 0 échec, 0 ignoré.
- **Mutations jetables** sur `Division.cs` (`M01–M10`) et `EngagementSystem.cs` (`M11–M15`) : **15/15 compilées, 15/15 détectées, 0 survivante** ; build Release (`0/0`) et 1 242/1 242 tests confirmés après restauration.
