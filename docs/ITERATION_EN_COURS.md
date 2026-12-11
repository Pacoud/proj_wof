# WoF — Un premier ordre d’avance

Commit de départ `33f8dbe170f93e96d3c794bda7eeb99dace058ba` (`33f8dbe`, prototype Avalonia). Voir la [Reprise](ETAT_PROJET.md).

## Règles à saisir

- Dans une bataille qui dispose d’un profil de mouvement, un scénario fournit un bataillon, l’une de ses compagnies déployées et un secteur de destination. L’ordre est daté de l’ouverture de la bataille ou de la dernière heure achevée.
- L’exécution valide l’appartenance des objets et prépare le trajet sur le graphe existant avant d’enregistrer l’ordre. Une destination sans trajet utilisable, une compagnie indisponible ou un ordre proposé après une avance déjà acceptée conduisent à un refus. Un premier refus laisse la possibilité de proposer un autre trajet.
- La compagnie passe en transit à l’enregistrement. Le premier déplacement a lieu à l’heure suivante. Les ticks successifs utilisent le budget de mouvement existant jusqu’à l’arrivée ou à l’arrêt prévu par ce système. La compagnie conserve son rattachement et prend à l’arrivée le rôle enregistré au départ.
- Ce lot admet un seul ordre d’avance par bataille. Les ordres de renfort et de retrait déjà présents gardent leur fonctionnement.

## Commandement régimentaire

La chaîne à raccorder pour les ordres descendants est **division → régiment → bataillon → compagnie**. Le régiment transmet l’ordre au bataillon concerné. Le bataillon le décline en ordre à sa compagnie. Le réseau actuel relaie des rapports de contact dans l’autre sens. Le scénario de ce lot fournit directement au bataillon le secteur assigné. La transmission de l’ordre et son heure de réception relèvent du lot de commandement.

## Fichiers du lot

| Fichier | Modification |
| --- | --- |
| `src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs` | Validation de l’avance, itinéraire et enregistrement partagés avec les réactions. |
| `src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs` | Point d’entrée interne de scénario à l’heure du combat. |
| `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs` | Témoins sur l’exécution horaire et les refus. |
| `docs/ETAT_PROJET.md` | Reprise et chantier du relais des ordres au régiment. |
| `docs/ITERATION_EN_COURS.md` | Blocs à saisir et vérifications. |
| `Journaux_Dev.md` | Entrée de journal à saisir. |

## 1. Exécution du mouvement

Fichier `src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs`.

Ajouter `using WoF.Simulation.Military.Organization;` après `using WoF.Simulation.Diplomacy;`. Dans le record `TacticalSectorMovementOrder`, remplacer `TacticalBattalionReactionType Reason` par `TacticalBattalionReactionType? Reason`, en gardant la virgule. Une avance programmée n’est issue d’aucune demande de réaction. Les ordres de renfort et de retrait gardent leur motif.

Ajouter `private bool _advanceOrdered;` après `private long? _lastAdvancedHour;`.

Insérer le bloc suivant après `IsMoving` et avant le commentaire de `Decide`.

```csharp
    /// <summary>
    /// Enregistre l'avance désignée par le bataillon. La première progression
    /// a lieu au prochain cycle horaire.
    /// </summary>
    internal bool TryOrderAdvance(
        Battalion battalion,
        CompanyDeployment company,
        BattleSector destination,
        long issuedHour)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(company);
        ArgumentNullException.ThrowIfNull(destination);
        EnsureActive();

        if (!_battle.ContainsDeployment(company)
            || !ReferenceEquals(company.Company.ParentBattalion, battalion))
        {
            throw new InvalidOperationException(
                "Company is not a deployed member of the battalion.");
        }

        if (!_battle.Battlefield.ContainsSector(company.Sector)
            || !_battle.Battlefield.ContainsSector(destination))
        {
            throw new InvalidOperationException(
                "Advance sectors must belong to this battlefield.");
        }

        if (issuedHour != (_lastAdvancedHour ?? _battle.Engagement.StartHour))
            throw new ArgumentOutOfRangeException(nameof(issuedHour));

        if (_advanceOrdered
            || _pending.ContainsKey(company)
            || company.IsInTransit
            || company.IsRouted
            || company.Company.Composition!.Manpower.Current <= 0
            || ReferenceEquals(company.Sector, destination)
            || _geometry.GetSectorGeometry(company.Sector) is null)
        {
            return false;
        }

        TacticalSectorRoute route;
        try
        {
            route = FindGeometricRoute(company, destination);
        }
        catch (InvalidOperationException)
        {
            // Les références et les secteurs ont été validés ci-dessus.
            // La recherche n'a produit aucun trajet utilisable.
            return false;
        }

        EnqueueMovement(company, destination, company.Role,
            reaction: null, issuedHour, route);
        _advanceOrdered = true;
        return true;
    }
```

Dans `Decide`, repérer la déclaration `TacticalSectorRoute route = TacticalRouteFinder.Find(` qui suit la validation du retrait. Remplacer depuis cette déclaration jusqu’à la fin de `Decide` comprise, juste avant `EnsureCanAdvance`.

```csharp
        var route = FindGeometricRoute(company, target);
        var order = EnqueueMovement(
            company, target, arrivalRole, request.Type, request.Hour, route, destinationPoint);
        _decided.Add(request);

        return new TacticalReactionDecisionResult(
            request, decision, order);
    }

    private TacticalSectorRoute FindGeometricRoute(
        CompanyDeployment company,
        BattleSector destination)
    {
        return TacticalRouteFinder.Find(
            _battle.Battlefield,
            company.Sector,
            destination,
            sector => _geometry.GetSectorGeometry(sector) is not null);
    }

    private TacticalSectorMovementOrder EnqueueMovement(
        CompanyDeployment company,
        BattleSector target,
        CompanyDeploymentRole arrivalRole,
        TacticalBattalionReactionType? reaction,
        long issuedHour,
        TacticalSectorRoute route,
        TacticalPoint? destinationPoint = null)
    {
        // Toute la geometrie doit exister avant
        // d'autoriser le mouvement.
        foreach (var sector in route.Sectors)
        {
            if (_geometry.GetSectorGeometry(sector) is null)
                throw new InvalidOperationException(
                    "Route has missing sector geometry.");
        }

        var initial = _geometry.GetPosition(company)
            ?? throw new InvalidOperationException(
                "Company has no initial position.");

        // Point d'arrivée : le centre du secteur par défaut, au sol.
        // Un point fourni doit être dans la géométrie de la destination
        // et à l'altitude du sol.
        TacticalPoint arrivalPoint = _geometry.GetSectorCenterPoint(target);

        if (destinationPoint is TacticalPoint requestedPoint)
        {
            if (!_geometry.GetSectorGeometry(target)!.Contains(requestedPoint))
                throw new InvalidOperationException(
                    "Destination point is outside the destination sector.");

            var ground = _geometry.GetGroundPoint(
                target,
                requestedPoint.XMeters,
                requestedPoint.YMeters);

            if (Math.Abs(ground.GroundElevationMeters
                    - requestedPoint.GroundElevationMeters) > 1e-6)
            {
                throw new InvalidOperationException(
                    "Destination point is not on the ground.");
            }

            arrivalPoint = requestedPoint;
        }

        double theoreticalHours = Math.Max(
            1,
            Math.Ceiling(
                route.TotalDistanceMeters / _profile.MetersPerHour));

        if (!double.IsFinite(theoreticalHours)
            || theoreticalHours > long.MaxValue / 4.0)
        {
            throw new InvalidOperationException(
                "Movement duration exceeds supported range.");
        }

        long arrivalHour = checked(
            issuedHour + (long)theoreticalHours);

        var order = new TacticalSectorMovementOrder(
            company,
            company.Sector,
            target,
            arrivalRole,
            reaction,
            issuedHour,
            arrivalHour,
            route.Sectors,
            route.TotalDistanceMeters,
            arrivalPoint);

        _pending.Add(
            company,
            new ActiveMovement(order, initial.Point));

        company.SetInTransit(true);
        _battle.DefensiveState.Clear(company);

        return order;
    }
```

## 2. Point d’entrée du cycle horaire

Fichier `src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs`. Insérer ce membre entre `RegisterCommandSituation` et le commentaire XML de `ValidateCanRun`.

```csharp
    internal bool TryOrderAdvance(
        Battalion battalion,
        CompanyDeployment company,
        BattleSector destination,
        long issuedHour)
    {
        if (ReactionExecution is not { } movement)
            return false;

        // L'ordre prend effet après la dernière heure achevée, ou à l'ouverture.
        if (issuedHour != (_lastCompletedHour ?? _battle.Engagement.StartHour))
            throw new InvalidOperationException("The order must be issued at the current tactical hour.");

        return movement.TryOrderAdvance(battalion, company, destination, issuedHour);
    }
```

## 3. Tests

Fichier `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs`. Insérer ce bloc dans la classe, juste avant son accolade finale.

```csharp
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

    private static AdvanceScenario CreateAdvanceScenario(bool movementEnabled = true)
    {
        var engine = new SimulationEngine();
        var azur = new Country(1, "Azur");
        var ambre = new Country(2, "Ambre");
        var province = new Province(1, "Province témoin");
        var friendly = MakeDivision(azur, province, withReserve: true);
        var opposing = MakeDivision(ambre, province);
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
```

## 4. Vérifications après saisie

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~TacticalHourlyCombatOrchestratorTests.Advance'
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~TacticalReactionExecutionTests|FullyQualifiedName~EngagementBattleAttachmentTests'
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Jouer les mutations en copie, une par une, puis relancer le build et les trois suites avec les sources restaurées.

| Test | Altération attendue |
| --- | --- |
| `AdvanceOrderMakesTheSameCompanyProgressUntilArrival` | Ignorer le budget horaire, omettre l’état de transit, imposer un autre rôle à l’arrivée ou accepter une seconde avance. |
| `AdvanceWithoutRouteLeavesTheCompanyAndOrderSlotUnchanged` | Réserver la place de l’ordre avant de trouver le trajet ou inventer une liaison vers le secteur isolé. |
| `AdvanceRequiresAnEnabledMovementProfile` | Accepter un ordre même en l’absence de profil de mouvement. |
| `AdvanceRejectsARequestFromAnotherBattalion` | Comparer les bataillons par numéro au lieu de leur référence. |
| `AdvanceRequiresTheActualDeploymentAndDestination` | Omettre le contrôle d’appartenance porté par la référence de la destination. Le témoin refuse également un déploiement dupliqué. |
| `AdvanceLeavesTheOrderSlotAvailableWhileTheCompanyIsRouted` | Accepter l’avance d’une compagnie en déroute. |
| `AdvanceRequiresTheCurrentBattleHour` | Remplacer tacitement l’heure demandée par l’heure courante et accepter l’ordre. |

## 5. Entrée à saisir dans le journal

L’entrée client du commit `33f8dbe` figure dans la section 5 de son guide, conservé dans `33f8dbe:docs/ITERATION_EN_COURS.md`. Si elle est encore absente du journal, compléter d’abord le marqueur de la carte interprovinciale avec `4c5fed99310c501fb947def6e02c9d922f6589c4`, puis insérer l’entrée client avec le marqueur `# COMMIT 33f8dbe170f93e96d3c794bda7eeb99dace058ba #`.

Ajouter ensuite ce bloc à la fin de `Journaux_Dev.md`.

```markdown
# COMMIT #
### Combat — Un premier ordre d’avance

Un scénario peut maintenant confier à un bataillon un déplacement de compagnie vers un secteur désigné. La compagnie progresse au pas horaire et conserve son rattachement.

**Règle et modifications**

`TacticalHourlyCombatOrchestrator.TryOrderAdvance` transmet la demande à `TacticalReactionExecutionState` quand un profil de mouvement est présent. L’heure de l’ordre correspond à l’ouverture ou à la dernière heure achevée. L’état vérifie par référence que la compagnie déployée appartient bien au bataillon et que la destination appartient au champ de bataille.

`FindGeometricRoute` réutilise `TacticalRouteFinder` et les secteurs avec une géométrie. `EnqueueMovement` prépare toutes les données d’arrivée avant de marquer la compagnie en transit. La première progression a lieu au tick suivant. L’acceptation ferme la possibilité d’un autre ordre d’avance dans cette bataille. Un refus sans trajet laisse cette possibilité ouverte. L’avance et les réactions partagent l’enregistrement et l’exécution du déplacement.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvanceOrderMakesTheSameCompanyProgressUntilArrival` | Vérifier le départ, les positions intermédiaires, l’arrivée et l’identité de la compagnie, puis le refus d’une deuxième avance. |
| `AdvanceWithoutRouteLeavesTheCompanyAndOrderSlotUnchanged` | Vérifier qu’un secteur isolé ne provoque aucune mutation et qu’un trajet valable peut ensuite être accepté. |
| `AdvanceRequiresAnEnabledMovementProfile` | Vérifier le refus quand le scénario laisse le mouvement désactivé. |
| `AdvanceRejectsARequestFromAnotherBattalion` | Contrôler le rattachement au bataillon émetteur. |
| `AdvanceRequiresTheActualDeploymentAndDestination` | Vérifier l’appartenance de la compagnie déployée et de la destination. |
| `AdvanceLeavesTheOrderSlotAvailableWhileTheCompanyIsRouted` | Vérifier le refus en déroute et la possibilité d’un ordre après ralliement. |
| `AdvanceRequiresTheCurrentBattleHour` | Vérifier le refus d’un ordre daté du passé ou du futur et l’acceptation à l’heure courante. |
```

## 6. Vérification des blocs avant la saisie

Les deux blocs moteur et les tests ont été appliqués à une archive de `33f8dbe`, sous Debian WSL avec le SDK 10.0.401. Le témoin suit le même déploiement pendant trois ticks, avec deux positions de transit avant l’arrivée, puis vérifie l’absence d’un deuxième ordre.

Les **11 mutations** du tableau compilent et chacune fait échouer au moins un des nouveaux tests. Aucune ne survit. Les sorties de la matrice figurent dans `benchmark-results/wof-premier-ordre/mutations.txt`.

Après restauration, `dotnet build PrototypeWoF.slnx -c Release --no-restore` réussit avec **0 avertissement et 0 erreur**. Les **7 nouveaux cas**, les **223 tests** des trois classes ciblées et les **1 153 tests** de la solution passent, aucun ignoré. Ces résultats portent sur les blocs du guide avant la saisie.

## Hors du lot

Le choix automatique du secteur, le relais descendant des ordres, leur raccordement à l’inspecteur, la création d’un premier contact par le scénario et la campagne restent à traiter séparément.
