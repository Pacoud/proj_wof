# WoF — Entrée des renforts par leur bord d’origine

Commit de départ `06cd32c9bada54f077e8810bfac8240fccc7ca1c` (`06cd32c`, visibilité en lisière boisée). Voir la [Reprise](ETAT_PROJET.md).

## Règles à saisir

- Une division qui arrive dans une province avec une bataille tactique de province déjà préparée rejoint cette bataille par le bord de sa province d’origine.
- Le plan prend les centres libres de ce bord qui sont dans la carte de bataille, par indice de case croissant. Le plan ne déplace aucune compagnie déjà placée.
- Si le bord n’est pas représenté ou que le lot entier manque de place, la division attend. L’admission et la pose se font ensemble après une préparation complète.
- À la relance d’un renfort en attente, le moteur réutilise le contexte d’arrivée. Une division déjà sur place sans ce contexte utilise l’arrière de son camp. Une rencontre sur liaison garde son placement actuel.

La carte de bataille couvre une seule province dans ce lot. Le traitement d’une rencontre détectée pendant le trajet et le chevauchement de cartes restent à étudier. Le lot porte sur le moteur et ses tests.

## 1. Système de combat

Fichier `src/WoF.Simulation/Military/Combat/EngagementSystem.cs`.

Dans `TryAdmitReinforcement`, repérer les deux lignes qui commencent par `if (built is null || !EngagementBattleBuilder.TryPrepareReinforcement(`, juste après `var built = registration?.PreparedBattle;`. Remplacer ces deux lignes par le bloc suivant. Conserver l’accolade et tout le traitement du refus qui suit.

```csharp
        // Une relance en attente reçoit encore le contexte d’arrivée du premier essai.
        Province? arrivalOrigin = arrived && engagement.Type == EngagementType.ProvinceBattle
            ? candidate.EnteredFrom
            : null;

        if (built is null || !EngagementBattleBuilder.TryPrepareReinforcement(
            built, candidate, _diplomacy, out var placements, out _, arrivalOrigin))
```

## 2. Placement du renfort

Fichier `src/WoF.Simulation/Military/Combat/Tactical/EngagementBattleBuilder.cs`.

### 2.1 Type Province et motif de refus

Ajouter cet import après `using WoF.Simulation.Military.Organization;`.

```csharp
using WoF.Simulation.World;
```

Dans `EngagementReinforcementRefusal`, ajouter cette valeur après `NotEnoughRearPositions,`.

```csharp
    NotEnoughEntryPositions,
```

### 2.2 Provenance et choix des emplacements

Dans la signature de `TryPrepareReinforcement`, remplacer sa dernière ligne de paramètres par les deux lignes suivantes. Le paramètre facultatif conserve les appels qui demandent un placement dans l’arrière du camp.

```csharp
        out EngagementReinforcementRefusal refusal,
        Province? arrivalOrigin = null)
```

Dans cette méthode, remplacer le bloc depuis `bool entering = side == DeploymentSide.Entering;` jusqu’à l’accolade du test qui renvoie `NotEnoughRearPositions` comprise. Conserver le calcul de `oppositeFront` juste après.

```csharp
        bool entering = side == DeploymentSide.Entering;
        IEnumerable<int> candidateCells = layout.CellIndices;
        if (arrivalOrigin is not null)
        {
            // Le terrain indexe les bords par identifiant. Vérifier d’abord la vraie voisine.
            var borderCells = engagement.BattlefieldProvince.IsNeighbourOf(arrivalOrigin)
                ? layout.Grid.GetBorderCells(arrivalOrigin.Id).ToHashSet()
                : new HashSet<int>();

            // Partir des cases de la bataille conserve leur ordre et écarte les cases hors carte.
            candidateCells = candidateCells.Where(borderCells.Contains);
        }
        else
        {
            var rearIds = (entering ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds).ToHashSet();
            candidateCells = candidateCells.Where(cell =>
                rearIds.Contains(layout.Partition.GetSectorOfCell(cell).Id));
        }

        var takenPoints = built.Map.CompanyPositions.Select(position => position.Point).ToHashSet();
        var slots = new List<(int Cell, int GrandSectorId, TacticalPoint Point)>(companies.Length);

        // Réserver les points uniquement dans ce calcul, jusqu’à obtenir le lot entier.
        foreach (int cell in candidateCells)
        {
            var point = layout.GetCellCenter(layout.GetSector(cell));
            if (!takenPoints.Add(point))
                continue;

            int grandSectorId = layout.Partition.GetSectorOfCell(cell).Id;
            slots.Add((cell, grandSectorId, point));
            if (slots.Count == companies.Length)
                break;
        }

        if (slots.Count < companies.Length)
        {
            refusal = arrivalOrigin is null
                ? EngagementReinforcementRefusal.NotEnoughRearPositions
                : EngagementReinforcementRefusal.NotEnoughEntryPositions;
            return false;
        }
```

Le choix du camp, le rôle de réserve, l’orientation et la pose effective suivent le chemin déjà utilisé par `TryAdmitReinforcement`.

## 3. Tests d’intégration

Fichier `tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs`.

Insérer le bloc juste avant le `[Fact]` de `WaitingProvinceReinforcementRetriesNextHourWithArrivalRole`. Les imports et les aides `StartReinforcement` et `Relocate` sont déjà dans le fichier.

```csharp
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ProvinceReinforcementUsesTheBorderItActuallyCrossed(bool fromWest)
    {
        var scenario = BuildProvinceBorderScenario();
        var origin = fromWest ? scenario.West : scenario.East;
        var other = fromWest ? scenario.East : scenario.West;
        var built = scenario.Built;
        var engagement = built.Battle.Engagement;
        var border = built.Layout.Grid.GetBorderCells(origin.Id);
        var otherBorder = built.Layout.Grid.GetBorderCells(other.Id);
        Assert.NotEmpty(border);
        Assert.NotEmpty(otherBorder);

        var reinforcement = StartReinforcement(
            scenario.Engine, origin, engagement.BattlefieldProvince, scenario.Red, companies: 2);
        scenario.Engine.Tick();

        Assert.Same(engagement, reinforcement.CurrentEngagement);
        Assert.Same(origin, engagement.GetEntryProvince(reinforcement));
        Assert.False(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        var deployments = built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]);
        Assert.Equal(2, deployments.Count);
        Assert.All(deployments, deployment =>
        {
            int cell = built.Layout.GetCellIndex(deployment.Sector);
            Assert.Contains(cell, border);
            Assert.DoesNotContain(cell, otherBorder);
            Assert.Equal(CompanyDeploymentRole.Reserve, deployment.Role);
            Assert.Equal(built.Layout.GetCellCenter(deployment.Sector), built.Map.GetPosition(deployment)!.Point);
        });
        Assert.Equal(border.OrderBy(cell => cell).ToArray(),
            deployments.Select(d => built.Layout.GetCellIndex(d.Sector)).ToArray());
    }

    [Fact]
    public void ProvinceReinforcementWithNoMappedBorderWaitsWithoutPartialAdmission()
    {
        var scenario = BuildProvinceBorderScenario();
        var built = scenario.Built;
        var engagement = built.Battle.Engagement;
        var province = engagement.BattlefieldProvince;
        var unmapped = new Province(4, "Voisine sans bord", TerrainType.Plains, scenario.Red);
        province.ConnectTo(unmapped);
        Assert.Empty(built.Layout.Grid.GetBorderCells(unmapped.Id));
        int participantsBefore = engagement.Participants.Count;
        int deploymentsBefore = built.Battle.Deployments.Count;
        var reinforcement = StartReinforcement(
            scenario.Engine, unmapped, province, scenario.Red, companies: 2);

        scenario.Engine.Tick();

        Assert.Same(province, reinforcement.CurrentProvince);
        Assert.Same(unmapped, reinforcement.EnteredFrom);
        Assert.Null(reinforcement.Transit);
        Assert.True(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Equal(participantsBefore, engagement.Participants.Count);
        Assert.Equal(deploymentsBefore, built.Battle.Deployments.Count);
        Assert.All(reinforcement.Battalions[0].Companies, company =>
            Assert.Null(built.Battle.FindDeployment(company)));
    }

    [Fact]
    public void ProvinceReinforcementWaitsForItsWholeLotThenRetriesTheSameBorder()
    {
        var scenario = BuildProvinceBorderScenario();
        var built = scenario.Built;
        var engagement = built.Battle.Engagement;
        var province = engagement.BattlefieldProvince;
        int[] border = built.Layout.Grid.GetBorderCells(scenario.West.Id).ToArray();
        Assert.Equal(2, border.Length);
        Assert.DoesNotContain(built.Map.CompanyPositions, position => border.Any(cell =>
            position.Point == built.Layout.GetCellCenter(built.Layout.GetSector(cell))));

        var blocker = built.Battle.Deployments.First(d =>
            !border.Contains(built.Layout.GetCellIndex(d.Sector)));
        var originalSector = blocker.Sector;
        Relocate(built, blocker, built.Layout.GetSector(border[0]));
        var reinforcement = StartReinforcement(
            scenario.Engine, scenario.West, province, scenario.Red, companies: 2);

        scenario.Engine.Tick();
        long arrivalHour = scenario.Engine.Clock.CurrentHour;

        Assert.Same(province, reinforcement.CurrentProvince);
        Assert.Same(scenario.West, reinforcement.EnteredFrom);
        Assert.True(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        Assert.Null(reinforcement.CurrentEngagement);
        Assert.Empty(built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]));

        Relocate(built, blocker, originalSector);
        scenario.Engine.Tick();

        Assert.False(scenario.Engine.Engagements.IsWaitingForReinforcement(reinforcement));
        Assert.Same(engagement, reinforcement.CurrentEngagement);
        Assert.Same(scenario.West, engagement.GetEntryProvince(reinforcement));
        Assert.Equal(arrivalHour + 1, engagement.GetJoinHour(reinforcement));
        var deployments = built.Battle.GetBattalionDeployments(reinforcement.Battalions[0]);
        Assert.Equal(border.OrderBy(cell => cell).ToArray(),
            deployments.Select(d => built.Layout.GetCellIndex(d.Sector)).OrderBy(cell => cell).ToArray());
    }

    private static (
        SimulationEngine Engine, EngagementBattleBuildResult Built, Country Red, Province East, Province West)
        BuildProvinceBorderScenario()
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var east = new Province(2, "Est", TerrainType.Plains, red);
        var west = new Province(3, "Ouest", TerrainType.Plains, red);
        province.ConnectTo(east);
        province.ConnectTo(west);

        engine.Diplomacy.DeclareWar(red, blue);
        engine.AddDivision(EngagementBattleTestScenario.Formation(province, red, companiesPerBattalion: 1));
        engine.AddDivision(EngagementBattleTestScenario.Formation(province, blue, companiesPerBattalion: 1));
        engine.Clock.AdvanceOneHour();
        engine.Engagements.DetectProvinceEngagements(engine.Divisions, engine.Clock.CurrentHour);
        var engagement = Assert.Single(engine.Engagements.ActiveEngagements);

        var descriptor = new ProvinceTerrainDescriptor(province.Id, 1, TerrainType.Plains,
            new[] { new ProvinceNeighborBorder(east.Id, 90, 1), new ProvinceNeighborBorder(west.Id, 270, 1) });
        var grid = new ProvinceHexGrid(descriptor, columns: 32, rows: 24);
        // Deux centres par bord suffisent pour vérifier le refus du lot quand un centre est occupé.
        int middleRow = grid.Rows / 2;
        grid.SetBorderCells(0, new[] { middleRow * grid.Columns - 1, (middleRow + 1) * grid.Columns - 1 });
        grid.SetBorderCells(1, new[] { (middleRow - 1) * grid.Columns, middleRow * grid.Columns });
        var field = new ProvinceBattlefieldGrid(province, grid, GrandSectorPartition.Build(grid));
        Assert.True(EngagementBattleBuilder.TryBuild(
            field, engagement, out var preparation, out var refusal, engine.Diplomacy), refusal.ToString());
        var built = engine.Engagements.AttachPreparedTacticalBattle(preparation);
        return (engine, built, red, east, west);
    }
```

## 4. Entrée à saisir dans le journal

Fichier `Journaux_Dev.md`. Reporter `06cd32c9bada54f077e8810bfac8240fccc7ca1c` sur la ligne de commit de l’entrée de la lisière boisée, puis ajouter l’entrée suivante à la fin. Laisser sa ligne de commit vide.

```markdown
# COMMIT #
### Combat — Entrée des renforts par leur bord d’origine

Une division qui arrive dans une province où une bataille tactique de province est déjà ouverte rejoint la carte de cette bataille du côté d’où elle vient. Quand les places accessibles par ce bord ne suffisent pas, la division attend avec toutes ses compagnies.

**Règle et modifications**

- `EngagementSystem.TryAdmitReinforcement` transmet `Division.EnteredFrom` à `EngagementBattleBuilder.TryPrepareReinforcement` quand il traite une arrivée dans un engagement de province. La relance reprend le contexte de la première tentative.
- `TryPrepareReinforcement` vérifie la référence de la province voisine, puis lit ses cases avec `ProvinceHexGrid.GetBorderCells`. Il parcourt les cases de la carte de bataille dans leur ordre et réserve localement les centres du bord d’origine. Pour une division déjà présente, il reprend les places dans l’arrière de son camp.
- Si le bord est absent ou qu’il manque un centre libre, la préparation est refusée en bloc. L’`EngagementSystem` maintient l’attente et déploie les compagnies de réserve dans la bataille existante dès qu’un plan complet est possible.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `ProvinceReinforcementUsesTheBorderItActuallyCrossed` (deux cas) | Vérifier qu’une vraie arrivée par chacun des deux bords rejoint la même bataille et utilise les cases du bon bord dans l’ordre prévu. |
| `ProvinceReinforcementWithNoMappedBorderWaitsWithoutPartialAdmission` | Vérifier qu’un bord absent déclenche l’attente et laisse la division entière hors de la bataille. |
| `ProvinceReinforcementWaitsForItsWholeLotThenRetriesTheSameBorder` | Vérifier qu’une case libre sur deux ne suffit pas et que la relance pose les deux compagnies sur le bord d’origine. |
```

## 5. Vérifications après saisie

Depuis la racine, avec le SDK de `global.json`, compiler en Release, lancer le filtre de rattachement puis la suite complète.

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~EngagementBattleAttachmentTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Appliquer les mutations une par une dans une copie jetable. Pour chaque changement, reconstruire et lancer le filtre. Restaurer les sources entre essais, puis relancer le build et la suite après le dernier.

| Règle | Mutation |
| --- | --- |
| La province d’origine détermine le bord. | Toujours prendre le premier bord cartographié. |
| Les centres libres sont utilisés par indice croissant. | Inverser l’ordre des cases du bord. |
| Le bord absent retient le renfort dans l’attente. | Utiliser l’arrière du camp quand le bord est vide. |
| La division entière attend s’il manque une case. | Accepter un plan dès qu’il contient au moins une compagnie. |
| La relance utilise encore l’origine de l’arrivée. | Transmettre `false` à la place du contexte `wait.Arrived` à la relance en province. |

## 6. Vérification des blocs avant la saisie

Blocs appliqués à une archive de `06cd32c`, sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local. Le commit de départ compile en Release et ses 1 131 tests passent.

Avec les blocs du guide, les 37 cas de rattachement passent, dont les 4 nouveaux. Les 5 mutations de la section 5 sont détectées. Après restauration, le build Release donne 0 avertissement et 0 erreur. Les 37 cas ciblés et les 1 135 tests de la solution passent, aucun ignoré.
