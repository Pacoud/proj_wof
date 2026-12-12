# WoF — Exécution d’un ordre d’avance sur une bataille de province préparée

[Reprise](ETAT_PROJET.md) · Commit de départ `cfbacca413fc97192982061d2fe3aa6fe5ec99a8`. Les numéros de ligne se rapportent à ce commit. Utiliser les noms de méthodes pour se repérer après les premières insertions.

## 1. Ce que le scénario doit montrer

Une compagnie de réserve est candidate à un renfort. Au même moment, le bataillon reçoit de sa division un ordre vers un autre secteur. Dans le nouveau mode, la demande de renfort reste visible et la réserve attend la décision du bataillon. Après traitement de l’ordre reçu, le test suit le même déploiement sur la grille jusqu’au secteur assigné.

| Appel au rattachement interne | Mouvement sur ordre | Renfort automatique |
| --- | --- | --- |
| Sans profil | Non | Non |
| Profil et `allowAutomaticReinforcements: false` | Oui | Non |
| Profil seul | Oui | Oui |

Le nouveau paramètre autorise l’automatisme quand le profil existe. Sa valeur par défaut conserve le comportement des appels existants. L’orchestrateur distingue déjà ces deux réglages dans [TacticalHourlyCombatOrchestrator.cs:190-206](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L190). Le scénario continue d’appeler le [relais après le tick](../src/WoF.Simulation/Military/Combat/Tactical/TacticalRegimentalOrderRelay.cs#L125).

**À saisir** dans les quatre fichiers C# des sections 2 à 5, puis dans `Journaux_Dev.md` en section 7. Le guide, la Reprise et [la conception](CONCEPTION_CHAMP_DE_BATAILLE.md) complètent les huit fichiers du lot. Aucun changement dans le client, le tick général, le calcul d’itinéraire ou les règles d’avance.

## 2. [TacticalHourlyCombatSettings.cs](../src/WoF.Simulation/Military/Combat/Tactical/TacticalHourlyCombatSettings.cs)

**Bloc 1 · [lignes 48 à 52](../src/WoF.Simulation/Military/Combat/Tactical/TacticalHourlyCombatSettings.cs#L48)**

Dans la documentation et la signature de `CreateDefault`, remplacer la fin du commentaire et la signature jusqu’à la parenthèse fermante. Garder l’accolade ouvrante.

```csharp
    /// Le profil active le mouvement. Le scénario peut garder la main sur les renforts.
    /// </summary>
    internal static TacticalHourlyCombatSettings CreateDefault(
        ulong baseSeed,
        TacticalReactionMovementProfile? battalionReserveMovement = null,
        bool allowAutomaticReinforcements = true)
```

**Bloc 2 · [lignes 81 à 84](../src/WoF.Simulation/Military/Combat/Tactical/TacticalHourlyCombatSettings.cs#L81)**

Remplacer les derniers arguments du constructeur, commentaire compris. Le profil reste transmis même si le scénario désactive les renforts automatiques.

```csharp
            // Sans profil, aucune exécution. Avec profil, conserver le choix du scénario.
            reactionMovement: battalionReserveMovement,
            enableMobileCombat: false,
            enableAutomaticReinforcements:
                battalionReserveMovement is not null && allowAutomaticReinforcements);
```

## 3. [EngagementSystem.cs](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs)

**Bloc 3 · [lignes 1734 à 1751](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L1734)**

Garder la signature publique avec `out gauge`. Remplacer depuis son accolade ouvrante jusqu’à la fin de la signature privée, en incluant la surcharge interne. Conserver l’accolade qui précède `var built`.

```csharp
    {
        return AttachPreparedTacticalBattle(preparation, battalionReserveMovement: null,
            allowAutomaticReinforcements: false, out gauge);
    }

    /// <summary>
    /// Avec un profil, les renforts restent automatiques par défaut.
    /// Le scénario peut les désactiver tout en exécutant les ordres reçus.
    /// </summary>
    internal EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        TacticalReactionMovementProfile? battalionReserveMovement = null,
        bool allowAutomaticReinforcements = true)
    {
        return AttachPreparedTacticalBattle(preparation, battalionReserveMovement,
            allowAutomaticReinforcements, out _);
    }

    private EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        TacticalReactionMovementProfile? battalionReserveMovement,
        bool allowAutomaticReinforcements,
        out TacticalBattlefieldControlGauge gauge)
```

**Bloc 4 · [ligne 1758](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L1758)**

Dans la surcharge privée, remplacer uniquement la création de `settings`.

```csharp
        var settings = TacticalHourlyCombatSettings.CreateDefault(
            baseSeed, battalionReserveMovement, allowAutomaticReinforcements);
```

## 4. [EngagementBattleTestScenario.cs](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs)

**Bloc 5 · [ligne 30](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L30)**

À la fin de la signature du constructeur, ajouter l’option en remplaçant la ligne indiquée.

```csharp
        int menPerCompany = 1, int companiesPerBattalion = 4, SimulationEngine? engine = null,
        bool withRegiment = false)
```

**Bloc 6 · [ligne 40](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L40)**

Remplacer l’initialisation de `First`. Seule la division émettrice a besoin d’un régiment.

```csharp
        First = Formation(meeting ? Border : Province, Red, true, menPerCompany,
            companiesPerBattalion, withRegiment);
```

**Bloc 7 · [ligne 74](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L74)**

Remplacer la fin de la signature de `Formation`.

```csharp
        int menPerCompany = 1, int companiesPerBattalion = 4, bool withRegiment = false)
```

**Bloc 8 · [ligne 84](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L84)**

Remplacer `division.AddBattalion(battalion);`. Conserver ensuite `if (hierarchical)` et le retour.

```csharp
        // Construire la chaîne physique avant d'activer les ressources hiérarchiques.
        if (withRegiment)
        {
            var regiment = new Regiment(1, "R1");
            regiment.AddBattalion(battalion);
            division.AddRegiment(regiment);
        }
        else
        {
            division.AddBattalion(battalion);
        }
```

## 5. [EngagementBattleAttachmentTests.cs](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs)

**Bloc 9 · [lignes 107 à 114](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L107)**

Dans `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled`, remplacer le bloc qui fixe la priorité et la cohésion, du commentaire jusqu’à l’accolade de fin du `foreach`. Conserver les deux cas existants et toutes leurs assertions.

```csharp
        SetCriticalSector(battle, battalion, destination);
```

**Bloc 10 · [après la ligne 163](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L163)**

Insérer dans la classe après le test précédent, avant l’attribut `[Fact]` de `StalePreparationDoesNotSwitchCombatMode`. Le premier bloc est la mise en situation commune. Le nouveau test enchaîne la demande, la transmission et le déplacement.

```csharp
    // Même situation initiale pour les trois configurations de mouvement.
    private static void SetCriticalSector(
        TacticalBattle battle, Battalion battalion, BattleSector sector)
    {
        battle.BattalionAssessments.SetPrioritySector(battalion, sector);
        foreach (var deployment in battle.GetBattalionDeployments(battalion))
        {
            if (ReferenceEquals(deployment.Sector, sector)
                && deployment.Role == CompanyDeploymentRole.FrontLine)
            {
                deployment.Company.Cohesion = 0;
            }
        }
    }

    [Fact]
    public void PreparedBattleMovesReserveOnlyOnReceivedOrder()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        // Une liaison par heure pour observer chaque passage de case.
        var profile = new TacticalReactionMovementProfile(ProvinceHexGrid.SpacingMeters);
        var built = scenario.System.AttachPreparedTacticalBattle(
            Prepare(scenario), profile, allowAutomaticReinforcements: false);
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var battalion = scenario.First.Battalions[0];
        var regiment = Assert.Single(scenario.First.Regiments);
        var deployments = battle.GetBattalionDeployments(battalion);
        var reserve = Assert.Single(deployments, d => d.Role == CompanyDeploymentRole.Reserve);
        var company = reserve.Company;
        var origin = reserve.Sector;
        var departure = built.Map.GetPosition(reserve)!.Point;
        var priority = deployments.Where(d => d.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(d => d.Company.Id).First().Sector;
        SetCriticalSector(battle, battalion, priority);

        // Le scénario désigne une autre case, voisine du secteur prioritaire.
        var destination = battle.Battlefield.GetNeighbors(priority)
            .OrderBy(built.Layout.GetCellIndex)
            .First(sector => deployments.All(d => !ReferenceEquals(d.Sector, sector)));
        using var network = new TacticalCommunicationNetwork(battle);
        var middle = network.ForRegiment(regiment);
        network.AddDirectedLink(network.ForDivision(scenario.First), middle,
            TacticalCommunicationMedium.Courier, delayMinutes: 7);
        network.AddDirectedLink(middle, network.ForBattalion(battalion),
            TacticalCommunicationMedium.Courier, delayMinutes: 11);
        var relay = new TacticalRegimentalOrderRelay(new TacticalMessageRouter(network));
        var order = new TacticalRegimentalOrder(scenario.First, regiment, battalion, destination);

        engine.Tick(); // H2
        Assert.True(relay.Issue(order, engine.Clock.CurrentHour * 60));
        engine.Tick(); // H3, la demande existe avant le traitement de la réception.
        var request = Assert.Single(orchestrator.LastBattalionReactionPhase!.Requests,
            r => r.Type == TacticalBattalionReactionType.Reinforce);
        Assert.Same(priority, request.Sector);
        Assert.Same(reserve, Assert.Single(request.ReserveCandidates));
        Assert.Null(orchestrator.LastAutomaticReinforcementPhase);
        var execution = Assert.IsType<TacticalReactionExecutionState>(orchestrator.ReactionExecution);
        Assert.Empty(execution.PendingMovements);
        Assert.False(reserve.IsInTransit);

        var result = Assert.IsType<TacticalReceivedAdvanceResult>(
            relay.ProcessNextAdvance(orchestrator, battalion, reserve));
        Assert.True(result.Accepted);
        Assert.Same(order, result.Receipt.Order);
        Assert.Equal(138L, result.Receipt.BattalionReceivedMinute);
        var movement = Assert.Single(execution.PendingMovements);
        Assert.Same(reserve, movement.Company);
        Assert.Same(destination, movement.Destination);
        Assert.Null(movement.Reason);
        Assert.Equal(3L, movement.IssuedHour);
        Assert.True(reserve.IsInTransit);
        Assert.Equal(departure, built.Map.GetPosition(reserve)!.Point);
        Assert.Same(origin, movement.Route[0]);
        Assert.Same(destination, movement.Route[^1]);
        Assert.True(movement.Route.Count > 2);

        // Le moteur parcourt les liaisons de la carte, sans déplacer la compagnie à la main.
        for (int i = 1; i < movement.Route.Count; i++)
        {
            var next = movement.Route[i];
            Assert.True(battle.Battlefield.TryGetConnection(reserve.Sector, next, out _));
            engine.Tick();
            Assert.Same(next, reserve.Sector);
            Assert.Equal(built.Layout.GetCellCenter(next), built.Map.GetPosition(reserve)!.Point);
            Assert.Equal(i < movement.Route.Count - 1, reserve.IsInTransit);
        }

        var completion = Assert.Single(orchestrator.LastMovementPhase!.Completed);
        Assert.Same(movement, completion.Order);
        Assert.Equal(TacticalMovementOutcome.Arrived, completion.Outcome);
        Assert.Same(reserve, battle.FindDeployment(company));
        Assert.Same(battalion, company.ParentBattalion);
        Assert.Equal(CompanyDeploymentRole.Reserve, reserve.Role);
        Assert.Empty(execution.PendingMovements);
    }

```

## 6. Vérification des blocs avant saisie

Le 12 décembre 2026, sous Debian WSL, les dix blocs C# ont été extraits de ce guide et appliqués dans une archive de `cfbacca`. La restauration s’est faite à partir du cache NuGet local, avec le SDK 10.0.401 de [global.json:3-4](../global.json#L3). Depuis la racine de la copie, après application des blocs, les commandes de contrôle sont les suivantes.

```bash
dotnet --version
mkdir cache-vide
dotnet restore PrototypeWoF.slnx --source "$PWD/cache-vide" -p:NuGetAudit=false
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~PreparedBattleMovesReserveOnlyOnReceivedOrder|FullyQualifiedName~PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled"
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~EngagementBattleAttachmentTests|FullyQualifiedName~TacticalHourlyCombatDefaultsTests|FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~TacticalRegimentalOrderRelayTests"
dotnet test PrototypeWoF.slnx -c Release --no-build
```

### Trajet observé

Le scénario utilise la [graine 20261125](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L35). À H2, la division émet à la minute 120. Le régiment relaie après 7 minutes et le bataillon reçoit à la minute 138. À H3, la demande de renfort vise la case 9618. La réserve est encore immobile. Le traitement explicite enregistre l’ordre vers la case 9492, distincte du secteur demandé.

| Heure | H3 | H4 | H5 | H6 | H7 | H8 | H9 | H10 | H11 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Case de la réserve | 8998 | 8997 | 8996 | 8995 | 8994 | 9119 | 9243 | 9368 | 9492 |

Deux exécutions avec une trace temporaire dans la copie donnent cette même suite de cases. Les huit liaisons couvrent 1 600 m. Le témoin utilise la [longueur d’une liaison](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattlefieldBuilder.cs#L88) comme budget horaire pour observer chaque passage. Le test vérifie les liaisons, les centres, le transit et l’arrivée sans figer ces indices dans le code. L’instrumentation a été retirée avant le dernier build.

### Mutations jetables

Une mutation par compilation avec le filtre des trois cas, en remplaçant `--no-build` par `--no-restore`. Le témoin « ordre reçu » est `PreparedBattleMovesReserveOnlyOnReceivedOrder`. Les deux autres témoins sont les cas sans et avec profil de `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled`.

| N° | Modification dans la copie | Cas qui échoue |
| ---: | --- | --- |
| 1 | Lier systématiquement les renforts à la présence du profil | Ordre reçu |
| 2 | Désactiver tous les renforts automatiques | Profil seul |
| 3 | Supprimer le mouvement quand les renforts sont désactivés | Ordre reçu |
| 4 | Fournir un mouvement même en l’absence de profil | Sans profil |
| 5 | Oublier le choix du scénario lors de la création des réglages | Ordre reçu |
| 6 | Perdre l’approbation par défaut de la surcharge interne avec profil | Profil seul |
| 7 | Perdre le profil au rattachement | Profil seul et ordre reçu |
| 8 | Remplacer la destination transmise par la position de départ | Ordre reçu |
| 9 | Remplacer le trajet calculé par les deux extrémités | Profil seul et ordre reçu |
| 10 | Transformer l’avance en changement de rôle à l’arrivée | Ordre reçu |
| 11 | Garder le secteur précédent après un passage intermédiaire | Ordre reçu |

Les **11 mutations** compilent et chacune est détectée. Aucune survivante. Les quatre fichiers saisis en copie et les deux sources existantes utilisées pour les mutations ont été comparés aux versions sans mutation avec `cmp`. Après restauration et retrait des traces, le build Release donne **0 avertissement et 0 erreur**. Les **3 cas** du scénario, dont **1 nouveau**, les **138 tests ciblés** et les **1 176 tests de la solution** passent, aucun ignoré.

Ces résultats concernent les blocs du guide. Rejouer la vérification en copie sur les fichiers du créateur après la saisie.

## 7. Entrée du journal

À la [ligne 9162 de Journaux_Dev.md](../Journaux_Dev.md#L9162), compléter la ligne de commit de l’entrée précédente avec `cfbacca`. À la fin du journal, ajouter le texte suivant en laissant vide la nouvelle ligne de commit.

```markdown
# COMMIT #
### Combat — Exécution d’un ordre d’avance sur une bataille de province préparée

Une compagnie déployée sur la grille d’une province peut recevoir un ordre de déplacement alors que son bataillon demande un renfort ailleurs. Le scénario peut réserver cette compagnie à l’ordre transmis par le régiment.

**Règle et modifications**

La surcharge interne de `EngagementSystem.AttachPreparedTacticalBattle` reçoit le choix `allowAutomaticReinforcements`. La surcharge privée le transmet avec le profil de mouvement à `TacticalHourlyCombatSettings.CreateDefault`. Sans profil, le mouvement et les renforts automatiques restent désactivés. Avec un profil, l’approbation automatique reste autorisée par défaut. Le scénario peut la désactiver tout en conservant la capacité de mouvement.

`TacticalHourlyCombatOrchestrator` peut ainsi créer l’état d’exécution des mouvements sans créer la commande automatique des renforts. Les réactions du bataillon continuent à produire leurs demandes. Une demande ne suffit alors plus à mettre la réserve en transit. Le scénario appelle `TacticalRegimentalOrderRelay.ProcessNextAdvance` après le tick et désigne le déploiement qui doit rejoindre le secteur reçu.

`EngagementBattleTestScenario` peut rattacher le bataillon de la première division à un régiment avant l’activation des ressources hiérarchiques. Dans les tests de rattachement, `SetCriticalSector` reproduit le même besoin de renfort dans les trois configurations. Le nouveau témoin suit la compagnie sur la grille générée, à raison d’une liaison par tick, et vérifie chaque secteur traversé jusqu’à l’arrivée. La compagnie conserve son rôle de réserve et son bataillon physique.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `PreparedBattleMovesReserveOnlyOnReceivedOrder` | Vérifier qu’une demande de renfort laisse la réserve disponible, puis que cette compagnie suit l’ordre reçu vers un autre secteur, case par case. |
| `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled` (deux cas existants conservés) | Vérifier sur la même situation que la configuration standard laisse la réserve sur place et que le profil seul permet toujours son engagement automatique. |
```
