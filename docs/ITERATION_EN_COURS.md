# WoF — Engagement d’une compagnie de réserve du bataillon

**Base de saisie** · `3937ddd0d6e9ba8b87f8e205e2417edc9e724b54`. Voir la [Reprise](ETAT_PROJET.md).

Dans une bataille tactique déjà préparée, le scénario fournit un profil de mouvement et attribue un secteur prioritaire au bataillon. Quand le cycle produit une demande de renfort, le système d’approbation existant peut engager une compagnie de la réserve de ce bataillon. Le test suit le même déploiement depuis son secteur d’origine jusqu’à son arrivée. Le choix du secteur par le scénario est explicite.

Le lot comprend six fichiers. Les deux sources, le test et l’entrée du journal sont à saisir ci-dessous. Le guide et la Reprise sont déjà mis à jour. Les repères de ligne se rapportent à la base de saisie.

## 1. Réglages du cycle horaire

`src/WoF.Simulation/Military/Combat/Tactical/TacticalHourlyCombatSettings.cs`

Le profil optionnel active ensemble le service de mouvement de réaction et l’approbation automatique des demandes de renfort. Un appel sans profil conserve les réglages actuels.

### Bloc 1.1 — lignes 75 à 76

À remplacer

```csharp
            // La référence de densité utilise des compagnies immobiles.
            reactionMovement: null, enableMobileCombat: false, enableAutomaticReinforcements: false);
```

À saisir

```csharp
            // Un scénario peut fournir le profil qui active les renforts du bataillon.
            reactionMovement: battalionReserveMovement,
            enableMobileCombat: false,
            enableAutomaticReinforcements: battalionReserveMovement is not null);
```

### Bloc 1.2 — lignes 46 à 47

À remplacer

```csharp
    /// <summary>Réglages provisoires du benchmark de densité, avec la graine choisie par l'appelant.</summary>
    internal static TacticalHourlyCombatSettings CreateDefault(ulong baseSeed)
```

À saisir

```csharp
    /// <summary>
    /// Réglages provisoires issus du benchmark de densité.
    /// Le profil facultatif active les renforts du bataillon.
    /// </summary>
    internal static TacticalHourlyCombatSettings CreateDefault(
        ulong baseSeed,
        TacticalReactionMovementProfile? battalionReserveMovement = null)
```

## 2. Rattachement de la bataille préparée

`src/WoF.Simulation/Military/Combat/EngagementSystem.cs`

Transmettre le profil à l’orchestrateur de la bataille lors de son rattachement. Le reste de la méthode conserve l’ordre actuel de construction, d’attachement et d’enregistrement.

### Bloc 2.1 — lignes 1722 à 1734

À remplacer

```csharp
    /// <summary>
    /// Construit et rattache une bataille sur demande, à partir de sa préparation.
    /// </summary>
    internal EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation)
    {
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var battle = built.Battle;
        ulong baseSeed = TacticalHourlyCombatSettings.CombatSeed(
            built.Layout.Grid.Descriptor.ProvinceSeed,
            battle.Engagement.StartHour);
        var settings = TacticalHourlyCombatSettings.CreateDefault(baseSeed);
        var perception = new TacticalPerceptionState(battle);
```

À saisir

```csharp
    /// <summary>
    /// Construit et rattache la bataille préparée.
    /// Le scénario peut activer les renforts du bataillon avec un profil de mouvement.
    /// </summary>
    internal EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        TacticalReactionMovementProfile? battalionReserveMovement = null)
    {
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var battle = built.Battle;
        ulong baseSeed = TacticalHourlyCombatSettings.CombatSeed(
            built.Layout.Grid.Descriptor.ProvinceSeed,
            battle.Engagement.StartHour);
        var settings = TacticalHourlyCombatSettings.CreateDefault(baseSeed, battalionReserveMovement);
        var perception = new TacticalPerceptionState(battle);
```

## 3. Test du départ et de l’arrivée

`tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs`

Insérer ce test avant le `[Fact]` qui précède `StalePreparationDoesNotSwitchCombatMode`, à la ligne 80 de la base. Les imports existants suffisent.

Les deux variantes partent de la même préparation et produisent la même demande. La baisse de cohésion fait partie du montage et les ticks produisent la demande réelle. Le profil de test permet un trajet en un seul tick après l’approbation sur la grille du scénario. Il ne fixe aucune vitesse par défaut dans le jeu.

```csharp
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled(bool enableReserveMovement)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var preparation = Prepare(scenario);
        var built = enableReserveMovement
            ? scenario.System.AttachPreparedTacticalBattle(
                preparation, new TacticalReactionMovementProfile(metersPerHour: 1_000_000))
            : scenario.System.AttachPreparedTacticalBattle(preparation);
        var battle = built.Battle;
        var orchestrator = RegisteredHour(scenario.System, scenario.Battle).Orchestrator;
        var battalion = scenario.First.Battalions[0];
        var deployments = battle.GetBattalionDeployments(battalion);
        var destination = deployments
            .Where(deployment => deployment.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(deployment => deployment.Company.Id)
            .First().Sector;
        var reserve = Assert.Single(deployments,
            deployment => deployment.Role == CompanyDeploymentRole.Reserve);
        var origin = reserve.Sector;
        var company = reserve.Company;
        int personnel = company.Composition!.Manpower.Current;
        Assert.NotSame(origin, destination);

        // Le scénario fournit sa mission et fixe l'état initial des compagnies de ce secteur.
        battle.BattalionAssessments.SetPrioritySector(battalion, destination);
        foreach (var deployment in deployments.Where(deployment =>
            ReferenceEquals(deployment.Sector, destination)
            && deployment.Role == CompanyDeploymentRole.FrontLine))
        {
            deployment.Company.Cohesion = 0;
        }

        engine.Tick();
        Assert.DoesNotContain(orchestrator.LastBattalionReactionPhase!.Requests,
            request => request.Type == TacticalBattalionReactionType.Reinforce);
        Assert.False(reserve.IsInTransit);

        engine.Tick();
        var request = Assert.Single(orchestrator.LastBattalionReactionPhase!.Requests,
            request => request.Type == TacticalBattalionReactionType.Reinforce);
        Assert.Same(battalion, request.Battalion);
        Assert.Same(destination, request.Sector);
        Assert.Same(reserve, Assert.Single(request.ReserveCandidates));
        Assert.Same(origin, reserve.Sector);
        Assert.Equal(CompanyDeploymentRole.Reserve, reserve.Role);

        if (!enableReserveMovement)
        {
            Assert.Null(orchestrator.ReactionExecution);
            Assert.Null(orchestrator.LastAutomaticReinforcementPhase);
            Assert.False(reserve.IsInTransit);
            return;
        }

        // L'approbation enregistre l'ordre sur le déploiement déjà présent.
        var phase = Assert.IsType<TacticalAutomaticReinforcementPhaseResult>(
            orchestrator.LastAutomaticReinforcementPhase);
        var decision = Assert.Single(phase.Decisions);
        Assert.Equal(TacticalAutomaticReinforcementStatus.Approved, decision.Status);
        Assert.Same(request, decision.Request);
        var order = Assert.IsType<TacticalSectorMovementOrder>(decision.Movement);
        Assert.Equal(request.Hour, order.IssuedHour);
        Assert.Equal(order.IssuedHour + 1, order.ArrivalHour);
        Assert.Same(reserve, order.Company);
        Assert.Same(origin, order.Origin);
        Assert.Same(destination, order.Destination);
        Assert.True(reserve.IsInTransit);

        // Au tick suivant, la compagnie conserve son identité et prend le rôle de première ligne.
        engine.Tick();
        var completion = Assert.Single(orchestrator.LastMovementPhase!.Completed);
        Assert.Same(order, completion.Order);
        Assert.Equal(TacticalMovementOutcome.Arrived, completion.Outcome);
        Assert.Same(reserve, battle.FindDeployment(company));
        Assert.Same(battalion, company.ParentBattalion);
        Assert.Same(destination, reserve.Sector);
        Assert.Equal(CompanyDeploymentRole.FrontLine, reserve.Role);
        Assert.False(reserve.IsInTransit);
        Assert.Equal(personnel, company.Composition!.Manpower.Current);
    }
```

## 4. Entrée du journal

`Journaux_Dev.md`

Reporter `3937ddd0d6e9ba8b87f8e205e2417edc9e724b54` dans le repère `# COMMIT #` de l’entrée « Ligne de feu, abri et profondeur sous protection partielle » (ligne 8906 à la base). Ajouter ensuite l’entrée ci-dessous à la fin du journal, avec son propre repère vide.

```markdown
# COMMIT #
### Champ de bataille — Engagement d’une compagnie de réserve du bataillon

Une bataille tactique préparée peut activer l’engagement d’une compagnie de réserve en fournissant un profil de mouvement lors de son rattachement. Le scénario indique le secteur à tenir. Le bataillon peut alors faire partir une compagnie de sa propre réserve et le moteur la suit jusqu’à son arrivée.

**Règle et modifications**

- Le profil facultatif passe de `AttachPreparedTacticalBattle` aux réglages de l’orchestrateur enregistré. Sa présence active le mouvement de réaction et l’approbation automatique des renforts. Les appels sans profil conservent les réglages habituels.
- Le cycle horaire utilise la demande, l’approbation et le mouvement existants. La compagnie approuvée conserve son déploiement et son bataillon. Elle passe en première ligne à l’arrivée dans le secteur demandé.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled` (sans profil) | Observer la demande réelle et vérifier que le déploiement reste en réserve, dans son secteur d’origine. |
| `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled` (avec profil) | Vérifier que le tick approuve la demande pour la réserve du même bataillon, puis fait arriver le même déploiement en première ligne au tick suivant. |
```

## 5. Vérification après la saisie

Depuis la racine du dépôt sous Debian WSL, compiler en Release, lancer les tests de rattachement puis la suite complète.

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~EngagementBattleAttachmentTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Appliquer les mutations une à la fois dans une copie jetable. Reconstruire avant chaque exécution ciblée et restaurer le code avant de passer à la suivante.

| Mutation | Variante qui doit échouer |
| --- | --- |
| Omettre le profil lors de l’appel à la fabrique dans le rattachement. | Avec profil. La demande existe et le transit attendu manque. |
| Conserver le profil et désactiver l’approbation automatique dans la fabrique. | Avec profil. Le service de mouvement existe et l’approbation attendue manque. |
| Fournir un profil et activer les renforts même quand le scénario appelle le rattachement sans profil. | Sans profil. L’orchestrateur crée le service et la demande peut faire partir la compagnie. |

Les blocs livrés ont été appliqués à une archive de `3937ddd` sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local. Le build Release a réussi sans avertissement ni erreur. Les 33 cas de rattachement et les 1 083 tests de la suite ont réussi, aucun ignoré. Chaque mutation a fait échouer la variante indiquée. Après restauration, le build Release et les 1 083 tests ont réussi à nouveau.

L’attribution automatique du secteur prioritaire, le déclenchement dans les engagements créés par la détection et les réserves des échelons supérieurs relèvent d’autres lots.
