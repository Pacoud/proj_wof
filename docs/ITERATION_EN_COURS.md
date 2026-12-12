# WoF — De l’ordre reçu à la première avance

**Guide de saisie** · Commit de départ `195e78c04faefda4b23a14279d4da9d63c4a4533` · [Reprise](ETAT_PROJET.md)

## 1. Règle du scénario

À l’ouverture puis après chaque retour de `SimulationEngine.Tick()`, le scénario appelle explicitement `relay.ProcessNextAdvance(orchestrator, battalion, company)`. Il fournit le déploiement, sans choisir de nouveau secteur. Le relais utilise l’heure du dernier cycle tactique achevé ou celle de l’ouverture. Il avance les transmissions jusqu’à cette frontière, incluse. Si le scénario simule une coupure intermédiaire, il peut d’abord appeler `Step` à la minute de l’événement. Ne pas avancer le relais au-delà de la frontière qu’on va traiter, car son temps ne peut pas reculer.

| Émission (min) | Régiment (min) | Bataillon (min) | Enregistrement | Premier déplacement |
| ---: | ---: | ---: | ---: | ---: |
| 60 | 67 | 78 | H2 | H3 |
| 101 | 108 | 119 | H2 | H3 |
| 102 | 109 | 120 | H2 | H3 |
| 103 | 110 | 121 | H3 | H4 |

Chaque appel traite au plus une réception dans l’ordre de la file du bataillon. Sans réception, le résultat est nul. Un refus de mouvement consomme la réception et renvoie `Accepted = false`. Si le scénario saute une frontière, l’heure de traitement est celle de l’appel suivant, sans progression rétroactive. Un déploiement, un rattachement ou une bataille incorrects provoquent une exception avant retrait.

Le tick prépare les batailles avant de changer l’heure générale ([SimulationEngine.cs:50-66](../src/WoF.Simulation/Core/SimulationEngine.cs#L50), [EngagementSystem.cs:2029-2036](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L2029)). L’orchestrateur avance les mouvements en début de cycle, puis publie l’heure achevée ([TacticalHourlyCombatOrchestrator.cs:467-485](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L467) et [752-760](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L752)). L’enregistrement est daté de cette heure ou de l’ouverture ([349-363](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L349)). Le mouvement exige un cycle strictement ultérieur ([TacticalReactionExecutionState.cs:476-502](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L476)).

Ce lot couvre les deux fichiers C# ci-dessous, `Journaux_Dev.md`, ce guide, `docs/ETAT_PROJET.md` et `docs/CONCEPTION_CHAMP_DE_BATAILLE.md`. Les lignes indiquées correspondent au commit de départ. Le créateur saisit les blocs C# et le journal. Aucun branchement à la campagne, aucune modification du client, du choix de destination ou de la limite d’une avance acceptée par bataille ([TacticalReactionExecutionState.cs:208-234](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L208)).

## 2. Traitement dans le relais

Dans [TacticalRegimentalOrderRelay.cs](../src/WoF.Simulation/Military/Combat/Tactical/TacticalRegimentalOrderRelay.cs), conserver le code existant. Ajouter ce résultat juste après `TacticalRegimentalOrderReceipt` (ligne 14), avant le commentaire de la classe. La réception conserve l’objet ordre et ses deux minutes.

```csharp
internal sealed record TacticalReceivedAdvanceResult(
    TacticalRegimentalOrderReceipt Receipt,
    CompanyDeployment Company,
    long ProcessedHour,
    bool Accepted);
```

Dans la classe, après `TakeReceived` (lignes 109–116) et avant `Dispatch`, ajouter la méthode suivante. Le contrôle préalable du déploiement évite de retirer un ordre sur une erreur d’appel, y compris si le profil de mouvement est absent. Le calcul du trajet et le passage en transit restent dans [TacticalReactionExecutionState.cs:180-235](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L180).

```csharp
    /// <summary>
    /// Appel explicite à l'ouverture ou après un cycle achevé.
    /// Traite au plus un ordre pour le bataillon désigné.
    /// </summary>
    internal TacticalReceivedAdvanceResult? ProcessNextAdvance(
        TacticalHourlyCombatOrchestrator orchestrator,
        Battalion battalion,
        CompanyDeployment company)
    {
        ArgumentNullException.ThrowIfNull(orchestrator);
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(company);

        // Une erreur de scénario doit laisser la réception disponible.
        var battle = _network.Battle;
        if (!ReferenceEquals(orchestrator.Battle, battle)
            || !battle.Engagement.IsActive
            || !battle.ContainsDeployment(company)
            || !ReferenceEquals(company.Company.ParentBattalion, battalion))
        {
            throw new InvalidOperationException(
                "Expected an active battle and a deployed company of the recipient.");
        }

        // Step conserve les minutes réelles, y compris lors d'un rattrapage.
        long hour = orchestrator.LastResult?.Hour ?? battle.Engagement.StartHour;
        Step(checked(hour * 60));

        var receipt = TakeReceived(battalion);
        if (receipt is null)
            return null;

        // Un refus clôt la tentative. Seul un nouvel ordre peut la renouveler.
        bool accepted = orchestrator.TryOrderAdvance(
            battalion, company, receipt.Order.Sector, hour);
        return new TacticalReceivedAdvanceResult(receipt, company, hour, accepted);
    }
```

## 3. Scénario et tests

Dans [TacticalHourlyCombatOrchestratorTests.cs](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs), activer le régiment seulement dans les nouveaux scénarios. Les quatre remplacements suivants conservent les valeurs par défaut des tests précédents.

Dans la signature de `MakeDivision`, remplacer la ligne 29 par ce bloc.

```csharp
        bool withReserve = false,
        bool withRegiment = false)
```

Dans `MakeDivision`, remplacer uniquement `division.AddBattalion(battalion);` (ligne 68). Garder `division.EnableHierarchicalResources();` après le bloc.

```csharp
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
```

Remplacer la signature de `CreateAdvanceScenario` à la ligne 2547. Garder son accolade ouvrante.

```csharp
    private static AdvanceScenario CreateAdvanceScenario(
        bool movementEnabled = true,
        bool withRegiment = false)
```

Dans cette méthode, remplacer la création de `friendly` à la ligne 2553.

```csharp
        var friendly = MakeDivision(azur, province, withReserve: true, withRegiment: withRegiment);
```

Ajouter les blocs suivants dans la classe, juste après `AdvanceRequiresTheCurrentBattleHour` (ligne 2758), avant l’accolade finale. La carte et le profil de 80 m/h viennent de [TacticalHourlyCombatOrchestratorTests.cs:2560-2603](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L2560). Le test utilise l’horloge du moteur, deux liaisons de 7 et 11 minutes et les deux compagnies du même bataillon.

```csharp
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
```

## 4. Vérification des blocs avant saisie

Le 12 décembre 2026 sous Debian WSL, extraction des sept blocs C# de ce guide dans une archive de `195e78c`. Restauration avec le cache NuGet local et le SDK `10.0.401` de [global.json:3-4](../global.json#L3). Commandes de vérification depuis la racine de la copie, après application des blocs.

```bash
dotnet --version
mkdir cache-vide
dotnet restore PrototypeWoF.slnx --source "$PWD/cache-vide" -p:NuGetAudit=false
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~ReceivedAdvance
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~TacticalRegimentalOrderRelayTests"
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Le premier essai a donné 5 succès et 4 échecs sur la distance oblique. Pour une liaison de 200 m, la fraction parcourue est de 80/200. Depuis (0, −20) vers (200, 0), le point atteint est (80, −12), soit environ 80,399 m à vol d’oiseau. Voir [TacticalReactionExecutionState.cs:1209-1231](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L1209). Le témoin corrigé vérifie l’immobilité à l’enregistrement puis le rapprochement au premier tick, sans fixer le calcul de vitesse dans ce lot.

### Mutations jetables

Une modification à la fois dans la copie du relais, avec recompilation par `dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~ReceivedAdvance`. La dernière colonne donne un témoin qui échoue, parmi les six méthodes de la section 3.

| N° | Modification | Témoin |
| ---: | --- | --- |
| 1 | Utiliser H0 à l’ouverture | Ouverture H1 |
| 2 | Garder l’heure initiale après un tick | Premier mouvement |
| 3 | Exclure les remises à la frontière | Remise à 120 |
| 4 | Traiter une minute trop tôt | Remise à 121 |
| 5 | Omettre les deux dernières minutes après l’ouverture | Remise à 119 |
| 6 | Dater l’avance par division entière de la minute reçue | Remise à 78 |
| 7 | Copier l’ordre au lieu de conserver sa référence | Ordre original |
| 8 | Permuter les deux minutes | Deux dates |
| 9 | Envoyer la première compagnie | Seconde compagnie |
| 10 | Viser le secteur de départ | Secteur transmis |
| 11 | Omettre le contrôle de bataille | Autre bataille |
| 12 | Omettre le contrôle de fin d’engagement | Engagement terminé |
| 13 | Accepter un déploiement non enregistré | Déploiement non enregistré |
| 14 | Comparer les numéros des bataillons | Bataillons homonymes |
| 15 | Consulter sans retirer | Retrait après succès |
| 16 | Retirer deux réceptions par appel | Deux destinations |
| 17 | Remettre un ordre refusé en file | Mouvement désactivé |
| 18 | Masquer un refus par un résultat nul | Mouvement désactivé |
| 19 | Inverser la décision | Premier mouvement |
| 20 | Livrer malgré la coupure | Dernière liaison coupée |
| 21 | Avancer dès l’enregistrement | Immobilité à l’enregistrement |
| 22 | Antidater le résultat en cas de traitement tardif | Traitement différé à H3 |

Les **22 mutations** compilent et chacune fait échouer au moins un nouveau cas. **Aucune survivante.** Les deux fichiers restaurés ont été comparés aux blocs appliqués avant mutation avec `cmp`. Avant et après mutations, le build Release du guide corrigé donne **0 avertissement et 0 erreur**, les **9 nouveaux cas**, les **94 tests ciblés** et les **1 175 tests de la solution** passent, aucun ignoré. Ces résultats portent sur la copie du guide. Refaire la vérification en copie avec les deux fichiers saisis avant clôture.

## 5. Entrée du journal

À la fin de [Journaux_Dev.md:9134](../Journaux_Dev.md#L9134), compléter la ligne de commit du relais précédent avec `195e78c`. Ajouter ensuite ce bloc. Laisser la nouvelle ligne de commit vide.

```markdown
# COMMIT #
### Combat — De l’ordre reçu à la première avance

Le scénario suit désormais le même ordre de la division jusqu’au premier déplacement de la compagnie du bataillon désignée par le scénario. Il conserve les deux dates de remise et permet de distinguer la mise en transit du premier changement de position.

**Règle et modifications**

Le scénario appelle `TacticalRegimentalOrderRelay.ProcessNextAdvance` à l’ouverture ou après le retour du tick. Il fournit l’orchestrateur, le bataillon destinataire et le déploiement choisi. Le relais vérifie l’identité de la bataille active, puis `TacticalBattle.ContainsDeployment` et le rattachement physique de la compagnie par référence. Une erreur de configuration laisse la réception en file.

Le relais lit l’heure de `TacticalHourlyCombatOrchestrator.LastResult` ou l’heure d’ouverture. Il appelle `Step` jusqu’à la minute correspondante, frontière incluse. Une remise à la minute 78 ou 120 permet ainsi un enregistrement à H2, avec un premier mouvement à H3. Une remise à la minute 121 attend H3 et le premier mouvement passe à H4.

`TakeReceived` retire au plus une réception du bataillon. Le relais transmet son secteur, la compagnie désignée et l’heure de traitement à `TryOrderAdvance`. Le résultat `TacticalReceivedAdvanceResult` associe la réception originale au déploiement et à la décision. Une absence de réception donne un résultat nul. Un mouvement refusé laisse une décision consultable par l’appelant et consomme la réception. Une nouvelle tentative exige un nouvel ordre.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `ReceivedAdvanceMovesOnlyTheDesignatedCompanyOnTheNextTick` | Suivre l’ordre et la deuxième compagnie aux minutes 78, 119, 120 et 121, jusqu’au premier rapprochement du secteur. |
| `ReceivedAdvanceConsumesOnlyTheRefusedOrderBeforeANewDestination` | Traiter à H3 deux ordres déjà livrés, refuser le secteur isolé puis accepter le nouvel ordre sans antidater son traitement. |
| `ReceivedAdvanceIsConsumedWhenMovementIsDisabled` | Distinguer une tentative refusée d’une file vide, sans nouvelle tentative. |
| `ReceivedAdvanceWaitsForTheCorrectBattleAndCompany` | Corriger une erreur de bataille, de bataillon homonyme ou de déploiement et retrouver l’ordre intact. |
| `ReceivedAdvanceIsNotTakenAfterTheEngagementEnds` | Garder une réception déjà livrée quand l’engagement se termine avant la décision. |
| `ReceivedAdvanceRequiresDeliveryBeyondTheRegiment` | Vérifier qu’une coupure du dernier trajet empêche la mise en transit malgré la remise au régiment. |

**Correctifs Post build et tests**

Le premier essai du témoin attendait 80 m à vol d’oiseau. La deuxième compagnie part à 20 m de l’axe et le moteur applique le budget de 80 m à la liaison de 200 m avant d’interpoler sa position. Le témoin vérifie donc qu’elle reste immobile à l’enregistrement puis se rapproche du secteur au tick suivant, tandis que l’autre compagnie reste en place. La règle de déplacement est inchangée.
```
