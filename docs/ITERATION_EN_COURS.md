# WoF — Azur–Ambre · 2/2 · Réaction et décrochage des bataillons

[Reprise](ETAT_PROJET.md) · [Décision du 12 décembre 2026](CONCEPTION_CHAMP_DE_BATAILLE.md#L292) · [Décrochage et fin d’engagement](CONCEPTION_WOF.md#L75)

**Départ `edb823ad7dfb656af91ae4da17b9d367981687eb`** sur `Combat_Refonte_Universel`. Le premier guide reste consultable avec `git show edb823a:docs/ITERATION_EN_COURS.md`.

## 1. Saisie et comportement attendu

Le créateur a validé le 12 décembre 2026 ce deuxième et dernier lot, exceptionnellement étendu à dix fichiers. Saisir les blocs C# des §2 à 7 puis le complément au journal du §9. Le guide, la Reprise et la conception du champ de bataille sont déjà mis à jour. Aucun fichier à créer. Conserver les imports, l’encodage et les fins de ligne de chaque fichier.

Les numéros de ligne désignent **le commit de départ**. Après les premières insertions, suivre les repères textuels. Deux blocs à la même ligne se saisissent à la suite dans l’ordre du guide. Les fragments qui ouvrent ou ferment une méthode sont à compiler une fois le fichier terminé.

| Chemin de lecture | Ce qu’on doit pouvoir observer |
|---|---|
| Démo d’avance | Le témoin garde son unique avance scénarisée, sans attribution de secteurs prioritaires. |
| Rencontre standard | Les bataillons réagissent à l’état de leur secteur. Un renfort peut suffire à empêcher un décrochage. |
| Rencontre → H0 → « Essayer avec Azur éprouvé » | La première compagnie de front du premier bataillon d’Azur commence à 75 de cohésion et sa réserve à 0. Seules ces deux conditions initiales changent. La réserve peut récupérer avant son engagement. |
| « Ordonner la retraite d’Azur (+1 h) » | L’ordre de division consomme une dernière heure si le départ est autorisé. L’historique conserve la bataille complète. |

**A1 et A2.** [TacticalBattalionAssessmentSystem.cs:167–209](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L167) distingue la capacité de la première ligne du secteur et la cohésion pondérée du bataillon. Les [seuils du profil, TacticalHourlyCombatSettings.cs:76–85](../src/WoF.Simulation/Military/Combat/Tactical/TacticalHourlyCombatSettings.cs#L76), restent inchangés. La première attribution suit le placement d’Ambre dans [TacticalAdvancePlaytest.cs:246–273](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L246).

**Pourquoi attendre deux heures après le renfort.** [TacticalBattalionReactionState.cs:137–163](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L137) peut maintenir une rupture confirmée pendant le rétablissement. Dès que la réserve devient première ligne, [TacticalBattalionReactionState.cs:193–230](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionReactionState.cs#L193) peut émettre une demande de retrait. La rencontre mesure donc à nouveau la capacité pendant deux heures consécutives **strictement sous 30 %**, après l’arrivée effective. Toute heure à 30 % ou davantage interrompt cette série. Un mouvement en cours empêche un deuxième départ.

**A5.** L’avance est régie par [TacticalReactionExecutionState.cs:208–234](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L208) et la consommation de sa réception par [TacticalRegimentalOrderRelay.cs:152–159](../src/WoF.Simulation/Military/Combat/Tactical/TacticalRegimentalOrderRelay.cs#L152). Conserver ces deux règles. Le renfort passe par [TacticalHourlyCombatOrchestrator.cs:762–834](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L762). Le repli collectif est un ordre distinct du scénario. La décision individuelle de [TacticalReactionExecutionState.cs:333–374](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L333) reste disponible pour ses appelants.

**A6.** [SimulationEngine.cs:66–98](../src/WoF.Simulation/Core/SimulationEngine.cs#L66) traite les engagements puis détecte de nouveau les divisions présentes. Le départ doit être physique avant cette détection. [EngagementSystem.cs:1084–1143](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L1084) clôture, archive et libère les participants. [SimulationEngine.cs:429–446](../src/WoF.Simulation/Core/SimulationEngine.cs#L429) attribue déjà la province au vainqueur. Conserver ces traitements et la distinction entre la fin de la bataille et l’arrivée ultérieure dans la province amie.

**A7.** Conserver les cinq lignes horaires de [TacticalBattleWindow.cs:381–386](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L381). Le panneau ajoute des valeurs datées et des cumuls. La mémoire des 24 dernières transitions appartient à la démo. Consulter la carte ne fait jamais avancer le temps.

## 2. src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs

### Bloc 1 · Lever la mission

[TacticalBattalionAssessmentSystem.cs:72](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionAssessmentSystem.cs#L72) · **Avant la ligne 72.** Après `SetPrioritySector`, permettre au scénario de lever la mission une fois le décrochage accepté.

```csharp
    // La prochaine évaluation ne réclamera plus de réserve pour un front abandonné.
    internal void ClearPrioritySector(Battalion battalion)
    {
        if (!_battle.Engagement.IsActive || _battle.GetBattalionDeployments(battalion).Count == 0)
            throw new InvalidOperationException("No active deployment for this battalion.");

        _priorities.Remove(battalion);
    }
```

## 3. src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs

### Bloc 2 · Préparer un mouvement sans le démarrer

[TacticalReactionExecutionState.cs:399](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L399) · **Avant la ligne 399.** Entre la signature de `EnqueueMovement` et son accolade ouvrante, insérer ce bloc. Le corps d’origine devient celui de `PrepareMovement`. Les ordres individuels conservent leur chemin d’exécution.

```csharp
    {
        var movement = PrepareMovement(company, target, arrivalRole, reaction,
            issuedHour, route, destinationPoint);
        StartMovement(movement);
        return movement.Order;
    }

    // Préparation pure partagée par les ordres individuels et le lot collectif.
    private ActiveMovement PrepareMovement(
        CompanyDeployment company, BattleSector target, CompanyDeploymentRole arrivalRole,
        TacticalBattalionReactionType? reaction, long issuedHour, TacticalSectorRoute route,
        TacticalPoint? destinationPoint = null)
```

### Bloc 3 · Valider le repli collectif

[TacticalReactionExecutionState.cs:466](../src/WoF.Simulation/Military/Combat/Tactical/TacticalReactionExecutionState.cs#L466) · **Remplacer les lignes 466 à 474.** Remplacer la fin de l’ancien `EnqueueMovement`, de `_pending.Add(` jusqu’à l’accolade après `return order;`. Garder `EnsureCanAdvance` juste après. Le moteur vérifie l’appartenance et l’occupation sans transmettre au bataillon une liste des adversaires.

```csharp
        return new ActiveMovement(order, initial.Point);
    }

    private void StartMovement(ActiveMovement movement)
    {
        var company = movement.Order.Company;
        _pending.Add(company, movement);
        company.SetInTransit(true);
        _battle.DefensiveState.Clear(company);
    }

    // Les destinations sont fixées à H0 dans l'ordre des déploiements du bataillon.
    // L'ordre collectif ne consomme ni une réception d'avance ni une décision par compagnie.
    internal bool TryWithdrawBattalion(EngagementBattleBuildResult built, Battalion battalion,
        IReadOnlyList<BattleSector> destinations, long hour)
    {
        EnsureActive();
        if (!ReferenceEquals(built.Battle, _battle) || built.InitialZones is not { } zones
            || hour != _lastAdvancedHour || battalion.ParentDivision is not { } division)
            return false;

        var rear = zones.EnteringDivisions.Any(d => ReferenceEquals(d, division))
            ? zones.EnteringRearSectorIds
            : zones.FacingDivisions.Any(d => ReferenceEquals(d, division))
                ? zones.FacingRearSectorIds : Array.Empty<int>();
        var units = _battle.GetBattalionDeployments(battalion);
        if (units.Count == 0 || units.Count != destinations.Count) return false;

        var used = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);
        var planned = new List<ActiveMovement>();
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (unit.Company.Composition!.Manpower.Current <= 0) continue;
            var target = destinations[i];
            if (!_battle.ContainsDeployment(unit) || unit.IsInTransit || _pending.ContainsKey(unit)
                || !_battle.Battlefield.ContainsSector(target) || !used.Add(target)
                || !rear.Contains(built.Layout.Partition.GetSectorOfCell(built.Layout.GetCellIndex(target)).Id)
                || IsEnemyOccupied(target, unit))
                return false;

            // Une réserve déjà à sa place n'a pas besoin d'un trajet de longueur zéro.
            if (ReferenceEquals(unit.Sector, target))
            {
                if (unit.Role != CompanyDeploymentRole.Reserve) return false;
                continue;
            }

            try
            {
                var route = FindGeometricRoute(unit, target);
                planned.Add(PrepareMovement(unit, target, CompanyDeploymentRole.Reserve,
                    TacticalBattalionReactionType.RequestWithdrawal, hour, route));
            }
            catch (InvalidOperationException)
            {
                // Une route ou une géométrie manque. Aucune compagnie n'est partie.
                return false;
            }
        }

        if (used.Count == 0) return false;
        foreach (var movement in planned) StartMovement(movement);
        _battle.BattalionAssessments.ClearPrioritySector(battalion);
        return true;
    }
```

## 4. src/WoF.Simulation/Military/Combat/EngagementSystem.cs

### Bloc 4 · Appliquer le départ de la division

[EngagementSystem.cs:723](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L723) · **Avant la ligne 723.** Dans la branche tactique de `ProcessEngagements`, juste après la liste locale `participants`, avant le commentaire sur la fin de bataille. Le rapport final conserve les deux participants réels.

```csharp
            // Le dernier cycle tactique est achevé. Seule la liste qui détermine
            // le vainqueur exclut la division dont le départ est effectif.
            if (_withdrawals.Remove(engagement, out var order) && CanDepart(engagement, order))
            {
                var departing = order.Division;
                departing.BeginRetreat([order.Destination]);
                if (!departing.TryStartRetreatMovement(order.Destination, order.Plan))
                    throw new InvalidOperationException("Validated retreat could not start.");
                departing.ConfirmNextSegmentStarted();
                participants.RemoveAll(d => ReferenceEquals(d, departing));
            }
```

### Bloc 5 · Recevoir une demande de retraite

[EngagementSystem.cs:1084](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L1084) · **Avant la ligne 1084.** Avant `ResolveEngagementIfPossible`. La commande est limitée à une bataille provinciale préparée à deux divisions. Le scénario fournit la voisine amie et le plan physique. Le système vérifie de nouveau le départ au moment d’appliquer l’ordre.

```csharp
    private sealed record Withdrawal(Division Division, Province Destination, MovementPlan Plan,
        IReadOnlyList<Division> Divisions);

    private readonly Dictionary<Engagement, Withdrawal> _withdrawals =
        new(ReferenceEqualityComparer.Instance);

    internal bool TryRequestDeparture(Engagement engagement, Division division,
        Province destination, MovementPlan plan, IReadOnlyList<Division> divisions)
    {
        var order = new Withdrawal(division, destination, plan, divisions);
        return CanDepart(engagement, order) && _withdrawals.TryAdd(engagement, order);
    }

    private bool CanDepart(Engagement engagement, Withdrawal order)
    {
        var unit = order.Division;
        if (!engagement.IsActive || engagement.Type != EngagementType.ProvinceBattle
            || engagement.Province is not { } origin || engagement.Participants.Count != 2
            || !_hourlyTacticalRegistrations.TryGetValue(engagement, out var entry)
            || entry.PreparedBattle is null || unit.Country is null
            || !engagement.Participants.Any(d => ReferenceEquals(d, unit))
            || engagement.Participants.Any(d => d.IsBroken || d.IsInTransit || d.IsRetreating
                || !ReferenceEquals(d.CurrentEngagement, engagement)
                || !ReferenceEquals(d.CurrentProvince, origin)
                || !order.Divisions.Any(other => ReferenceEquals(other, d)))
            || !origin.IsNeighbourOf(order.Destination)
            || !ReferenceEquals(order.Destination.Controller, unit.Country)
            || order.Plan.DurationHours <= 0 || !double.IsFinite(order.Plan.FuelPerHour)
            || order.Plan.FuelPerHour < 0)
            return false;

        // Validation physique dans le moteur, sans exposer de position adverse à l'interface.
        return !order.Divisions.Any(d => ReferenceEquals(d.CurrentProvince, order.Destination)
            && (d.Country is null || _diplomacy.AreAtWar(unit.Country, d.Country)));
    }
```

## 5. src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs

### Bloc 6 · Décrire les instantanés

[TacticalAdvancePlaytest.cs:31](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L31) · **Avant la ligne 31.** Après `TacticalEncounterReport`, ajouter ces valeurs de lecture. La liste n’expose aucun déploiement modifiable. Le champ `Sector` désigne la case actuellement occupée.

```csharp
// Instantanés de débogage. Les cumuls changent à la fin du tick uniquement.
public readonly record struct EncounterLosses(int Killed, int Wounded)
{
    internal EncounterLosses Add(TacticalSideReport hour) =>
        new(Killed + hour.Killed, Wounded + hour.Wounded);
}

public sealed record EncounterCompany(string Name, CompanyDeploymentRole Role,
    double Cohesion, string Sector, TacticalPoint Position, string? Destination);

public sealed record EncounterBattalion(bool Azure, string Name, string? Priority,
    double Cohesion, double? Readiness, string State, string Action,
    IReadOnlyList<EncounterCompany> Companies);
```

### Bloc 7 · Accepter une variante facultative

[TacticalAdvancePlaytest.cs:103](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L103) · **Remplacer la ligne 103.** Remplacer uniquement la signature de la fabrique. Le cas complémentaire est désactivé par défaut.

```csharp
    public static TacticalAdvancePlaytest CreateProvincePlaytest(bool encounter = false, bool weakened = false)
```

### Bloc 8 · Préparer le cas éprouvé

[TacticalAdvancePlaytest.cs:133](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L133) · **Remplacer les lignes 133 à 135.** En fin de fabrique, remplacer les trois lignes à partir de `// Le scénario moteur`. Cette variante de débogage change deux valeurs initiales et laisse chaque décision au moteur.

```csharp
        var battalion = first.Battalions[0];
        if (encounter && weakened)
        {
            // Le premier bataillon d'Azur commence avec une réserve éprouvée.
            var units = preparation.Companies.Where(p => ReferenceEquals(p.Battalion, battalion));
            units.First(p => p.Role == CompanyDeploymentRole.FrontLine).Company.Cohesion = 75;
            units.Single(p => p.Role == CompanyDeploymentRole.Reserve).Company.Cohesion = 0;
        }
        return new TacticalAdvancePlaytest(engine, preparation, battalion, encounter ? second : null)
        {
            Weakened = encounter && weakened
        };
```

### Bloc 9 · Conserver les transitions

[TacticalAdvancePlaytest.cs:222](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L222) · **Avant la ligne 222.** Dans `TacticalAdvancePlaytest`, après `LastEncounter`, conserver un suivi séparé pour chaque objet bataillon. Les champs privés décrivent ses décisions, les lectures exposées sont figées.

```csharp
    private sealed class Mission(Battalion battalion, bool azure, BattleSector[] rear)
    {
        internal readonly Battalion Battalion = battalion;
        internal readonly bool Azure = azure;
        internal readonly BattleSector[] Rear = rear;
        internal string Label => $"{(Azure ? "Azur" : "Ambre")} · {Battalion.Name}";
        internal TacticalSectorMovementOrder? Reinforcement;
        internal int? CriticalAfterArrival;
        internal bool Withdrawing;
        internal bool Stopped;
        internal string State = "En attente";
        internal string Action = "Aucun mouvement de réaction";
    }

    private readonly List<Mission> _missions = [];
    private readonly Queue<string> _events = new();
    public IReadOnlyList<string> Events => Array.AsReadOnly(_events.ToArray());
    public IReadOnlyList<EncounterBattalion> Battalions { get; private set; } = [];
    public EncounterLosses AzureLosses { get; private set; }
    public EncounterLosses AmberLosses { get; private set; }
    public bool Weakened { get; internal init; }
    public string EncounterStatus { get; private set; } = "En cours";

    private void Record(string message)
    {
        if (_events.Count == 24) _events.Dequeue();
        _events.Enqueue($"H{Hour} · {message}");
    }
```

### Bloc 10 · Activer les renforts de la rencontre

[TacticalAdvancePlaytest.cs:270](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L270) · **Remplacer les lignes 270 à 273.** À l’attachement, remplacer le commentaire et l’appel qui impose `false`. L’avance témoin conserve ses réglages.

```csharp
        // Une liaison par heure dans les deux démos. Seule la rencontre approuve les renforts.
        _built = engine.Engagements.AttachPreparedTacticalBattle(preparation,
            new TacticalReactionMovementProfile(ProvinceHexGrid.SpacingMeters),
            allowAutomaticReinforcements: IsEncounter);
```

### Bloc 11 · Initialiser à H0

[TacticalAdvancePlaytest.cs:296](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L296) · **Avant la ligne 296.** À la fin du constructeur interne, après la création de `Tracking`, avant l’accolade fermante.

```csharp
        if (IsEncounter) PrepareMissions();
```

### Bloc 12 · Attribuer les missions et les places arrière

[TacticalAdvancePlaytest.cs:317](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L317) · **Avant la ligne 317.** Avant `Advance`, ajouter la préparation. La première compagnie de chaque front détermine la mission après le déplacement initial d’Ambre. La réserve marque le point de rassemblement de son bataillon. Les autres places, distinctes, sont choisies par distance puis indice dans l’arrière du camp. Une zone trop petite donnera un refus au moment du repli.

```csharp
    private void PrepareMissions()
    {
        var battle = _built.Battle;
        var layout = _built.Layout;
        var zones = _built.InitialZones!;
        var taken = battle.Deployments.Select(d => layout.GetCellIndex(d.Sector)).ToHashSet();
        var seen = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);

        foreach (var deployment in battle.Deployments)
        {
            var battalion = deployment.Company.ParentBattalion!;
            if (!seen.Add(battalion)) continue;
            var units = battle.GetBattalionDeployments(battalion);
            var front = units.FirstOrDefault(d => d.Role == CompanyDeploymentRole.FrontLine);
            if (front is null) continue;
            battle.BattalionAssessments.SetPrioritySector(battalion, front.Sector);

            var reserve = units.Single(d => d.Role == CompanyDeploymentRole.Reserve);
            var origin = layout.GetCellCenter(reserve.Sector);
            var rear = zones.EnteringDivisions.Any(d => ReferenceEquals(d, battalion.ParentDivision))
                ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
            var free = layout.CellIndices.Where(cell => !taken.Contains(cell)
                    && rear.Contains(layout.Partition.GetSectorOfCell(cell).Id))
                .OrderBy(cell => layout.GetCellCenter(layout.GetSector(cell)).HorizontalDistanceTo(origin))
                .ThenBy(cell => cell).Take(units.Count - 1).ToArray();

            var places = new List<BattleSector>();
            int next = 0;
            foreach (var unit in units)
            {
                if (ReferenceEquals(unit, reserve)) places.Add(reserve.Sector);
                else if (next < free.Length)
                {
                    int cell = free[next++];
                    taken.Add(cell);
                    places.Add(layout.GetSector(cell));
                }
            }

            _missions.Add(new Mission(battalion, ReferenceEquals(battalion.ParentDivision, _order.Division),
                places.ToArray()));
        }

        // À H0 les missions sont lisibles mais aucune heure de combat n'est publiée.
        PublishBattalions(battle.BattalionAssessments.EvaluateAll(_orchestrator.BattalionAssessmentProfile!));
    }
```

### Bloc 13 · Publier après le relais

[TacticalAdvancePlaytest.cs:317](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L317) · **Remplacer la ligne 317.** À la suite du bloc précédent, remplacer uniquement `public void Advance()`. Le corps d’origine, depuis son accolade ouvrante, devient celui de `AdvanceAndRelay`. Les retours anticipés du relais n’empêchent plus la publication finale.

```csharp
    public void Advance()
    {
        if (!IsActive) return;
        AdvanceAndRelay();
        if (!IsEncounter) return;

        if (LastEncounter is { } report)
        {
            AzureLosses = AzureLosses.Add(report.Azure);
            AmberLosses = AmberLosses.Add(report.Amber);
        }

        // L'avance historique garde ses dates. Le point suivi reste celui de la compagnie.
        Tracking = Tracking with { Position = _built.Map.GetPosition(_company)!.Point,
            Role = _company.Role, Sector = _company.Sector.Name };

        if (!IsActive)
        {
            EncounterStatus = _order.Division.IsRetreating && !_order.Division.IsBroken
                ? "Terminée · retraite d’Azur" : "Terminée · fin d’engagement";
            Record(EncounterStatus);
        }
        else
        {
            EncounterStatus = LastEncounter is null ? "En cours · bilan absent"
                : LastEncounter.Azure.Salvos + LastEncounter.Amber.Salvos == 0
                    ? "En cours · heure sans salve" : "En cours · échanges";
        }

        if (_orchestrator.LastBattalionReactionPhase is { } phase && phase.Hour == Hour)
        {
            if (IsActive)
                foreach (var mission in _missions)
                    UpdateMission(mission, phase.Battalions.Single(r =>
                        ReferenceEquals(r.Battalion, mission.Battalion)));
            PublishBattalions(_orchestrator.LastBattalionAssessments);
        }
        else Battalions = [];
    }

    private void AdvanceAndRelay()
```

### Bloc 14 · Suivre la réaction et le mouvement

[TacticalAdvancePlaytest.cs:399](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L399) · **Avant la ligne 399.** Avant `Dispose`, ajouter la gestion des transitions. La décision suit le rapport de l’heure et l’ordre accepté par référence. Le compteur commence après l’arrivée et repart de zéro à chaque heure au-dessus ou au niveau du seuil de risque. Un mouvement refusé ou interrompu reste identifiable.

```csharp
    private void UpdateMission(Mission m, TacticalBattalionReactionReport report)
    {
        var units = _built.Battle.GetBattalionDeployments(m.Battalion);
        void Change(string action)
        {
            if (m.Action == action) return;
            m.Action = action;
            Record($"{m.Label} · {action}");
        }

        if (m.Withdrawing)
        {
            if (units.Any(d => d.IsInTransit)) return;
            bool arrived = units.Select((d, i) => d.Company.Composition!.Manpower.Current <= 0
                || (ReferenceEquals(d.Sector, m.Rear[i]) && d.Role == CompanyDeploymentRole.Reserve)).All(x => x);
            m.State = arrived ? "À l’arrière" : "Repli interrompu";
            Change(arrived ? "Décrochage terminé" : "Décrochage bloqué");
            return;
        }

        string state = report.State switch
        {
            TacticalBattalionFrontState.Holding => "Tient",
            TacticalBattalionFrontState.Threatened => "Menacé",
            TacticalBattalionFrontState.RuptureConfirmed => "Rupture confirmée",
            _ => "Sans mission"
        };
        if (state != m.State)
        {
            m.State = state;
            Record($"{m.Label} · {state}");
        }

        if (report.NewRequest?.Type == TacticalBattalionReactionType.Reinforce)
        {
            Change("Réserve demandée");
            var decision = _orchestrator.LastAutomaticReinforcementPhase!.Decisions
                .Single(d => ReferenceEquals(d.Request, report.NewRequest));
            m.Reinforcement = decision.Movement;
            if (m.Reinforcement is not null)
                Change("Réserve engagée");
            else
                Change("Réserve indisponible");
        }

        if (m.Reinforcement is { } order)
        {
            var end = _orchestrator.LastMovementPhase?.Completed
                .SingleOrDefault(c => ReferenceEquals(c.Order, order));
            if (end is null) return;
            m.Reinforcement = null;
            if (end.Outcome == TacticalMovementOutcome.Arrived)
            {
                m.CriticalAfterArrival = 0;
                Change("Réserve arrivée");
                return; // L'heure d'arrivée ne compte pas comme une heure d'observation.
            }
            Change("Renfort interrompu");
        }

        if (report.State != TacticalBattalionFrontState.RuptureConfirmed)
        {
            if (m.CriticalAfterArrival.HasValue) Change("Secteur rétabli");
            m.CriticalAfterArrival = null;
            m.Stopped = false;
            return;
        }

        if (m.Stopped || units.Any(d => d.IsInTransit)) return;
        // La rupture peut persister par hystérésis malgré la remontée de la capacité.
        bool critical = report.SectorReadiness < _orchestrator.BattalionAssessmentProfile!.RiskThreshold;
        if (m.CriticalAfterArrival is int hours)
        {
            m.CriticalAfterArrival = critical ? hours + 1 : 0;
            if (m.CriticalAfterArrival < 2) return;
        }
        else if (!critical) return;

        if (!_orchestrator.ReactionExecution!.TryWithdrawBattalion(_built, m.Battalion, m.Rear, Hour))
        {
            m.Stopped = true;
            Change("Décrochage bloqué");
            return;
        }
        m.Withdrawing = true;
        m.State = "En repli";
        Change("Décrochage en cours");
    }
```

### Bloc 15 · Lire les formations et ordonner la retraite

[TacticalAdvancePlaytest.cs:399](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L399) · **Avant la ligne 399.** À la suite, avant `Dispose`. Copier les valeurs pour la vue, sans conserver d’ancienne mission sur une ligne en repli. La commande de retraite valide le départ avant de consommer une heure.

```csharp
    private void PublishBattalions(IReadOnlyList<TacticalBattalionAssessment> assessments)
    {
        var movements = _orchestrator.ReactionExecution!.PendingMovements;
        Battalions = Array.AsReadOnly(_missions.Select(m =>
        {
            var assessment = assessments.Single(a => ReferenceEquals(a.Battalion, m.Battalion));
            var companies = _built.Battle.GetBattalionDeployments(m.Battalion).Select(d =>
                new EncounterCompany(d.Company.Name, d.Role, d.Company.Cohesion, d.Sector.Name,
                    _built.Map.GetPosition(d)!.Point, IsActive ? movements.SingleOrDefault(
                        move => ReferenceEquals(move.Company, d))?.Destination.Name : null)).ToArray();
            return new EncounterBattalion(m.Azure, m.Battalion.Name,
                m.Withdrawing ? null : assessment.PrioritySector?.Name, assessment.Cohesion,
                m.Withdrawing ? null : assessment.PrioritySectorReadiness, m.State, m.Action,
                Array.AsReadOnly(companies));
        }).ToArray());
    }

    public bool TryRetreatAzure()
    {
        if (!IsEncounter || !IsActive || _order.Division.CurrentProvince is not { } origin
            || origin.Neighbours.Count != 1) return false;

        var destination = origin.Neighbours[0];
        var plan = MovementSystem.CreateMovementPlan(origin, destination, _engine.SupplyNetwork.Links,
            _order.Division.Type);
        if (!_engine.Engagements.TryRequestDeparture(_built.Battle.Engagement, _order.Division,
                destination, plan, _engine.Divisions))
            return false;

        Advance();
        return !IsActive && _order.Division.IsRetreating && !_order.Division.IsBroken;
    }
```

## 6. src/WoF.Client/Prototype/TacticalBattleWindow.cs

### Bloc 16 · Déclarer les contrôles

[TacticalBattleWindow.cs:30](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L30) · **Avant la ligne 30.** Après le champ `_restart`, ajouter la commande et la mémoire du défilement.

```csharp
    private readonly Button _retreat = new() { Content = "Ordonner la retraite d’Azur (+1 h)" };
    private ScrollViewer? _encounterScroll;
```

### Bloc 17 · Placer le bouton

[TacticalBattleWindow.cs:80](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L80) · **Avant la ligne 80.** Après `actions.Children.Add(_switchView);` dans le constructeur.

```csharp
        actions.Children.Add(_retreat);
```

### Bloc 18 · Réagir aux commandes

[TacticalBattleWindow.cs:164](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L164) · **Remplacer la ligne 164.** Remplacer l’abonnement du bouton `_restart` et brancher la retraite. L’ordre exécute déjà la dernière heure. La fenêtre se limite ensuite à une lecture.

```csharp
        _restart.Click += (_, _) => StartProvincePlaytest(_playtest?.IsEncounter == true,
            _playtest?.Weakened == true);
        _retreat.Click += (_, _) =>
        {
            if (_playtest is not { IsActive: true, IsEncounter: true } demo) return;
            int? selected = (_sectorList.SelectedItem as SectorRow)?.Sector.Id;
            bool accepted = demo.TryRetreatAzure();
            _snapshot = demo.Capture();
            RefreshBattle(selected);
            if (!accepted && demo.IsActive) _summary.Text = "Retraite refusée · départ impossible";
        };
```

### Bloc 19 · Conserver la variante

[TacticalBattleWindow.cs:170](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L170) · **Remplacer les lignes 170 à 173.** Remplacer le début de `StartProvincePlaytest` jusqu’à l’appel de la fabrique inclus.

```csharp
    private void StartProvincePlaytest(bool encounter = false, bool weakened = false)
    {
        // La variante est conservée au redémarrage, sans historique ni défilement résiduel.
        _encounterScroll = null;
        var playtest = TacticalPlaytestFactory.CreateProvincePlaytest(encounter, weakened);
```

### Bloc 20 · Limiter la commande à la rencontre

[TacticalBattleWindow.cs:199](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L199) · **Avant la ligne 199.** Dans `RefreshBattle`, juste après `_nextHour.IsEnabled`.

```csharp
        _retreat.IsVisible = _playtest?.IsEncounter == true;
        _retreat.IsEnabled = _playtest?.IsActive == true;
```

### Bloc 21 · Afficher la situation

[TacticalBattleWindow.cs:213](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L213) · **Remplacer les lignes 213 à 214.** Changer les deux premières lignes du bloc `if (playtest.IsEncounter)` de `RefreshBattle`.

```csharp
                string variant = playtest.Weakened ? " · Azur éprouvé" : "";
                _title.Text = $"Rencontre Azur–Ambre{variant}   ·   H{playtest.Hour}";
                _mode.Text = $"Débogage   ·   {playtest.EncounterStatus}   ·   {counts}";
```

### Bloc 22 · Distinguer arrivée et position actuelle

[TacticalBattleWindow.cs:271](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L271) · **Remplacer la ligne 271.** Dans `ShowAdvance`, distinguer la date historique de l’arrivée et la case actuelle du même déploiement.

```csharp
            AdvanceStage.Arrived when s.Position != s.Destination => "Avance terminée · position actuelle",
            AdvanceStage.Arrived => "Arrivée",
```

### Bloc 23 · Faire défiler la légende

[TacticalBattleWindow.cs:337](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L337) · **Remplacer les lignes 337 à 338.** Dans `ShowProvince`, remplacer les deux lignes qui placent directement `legend` dans `panel`. Garder la carte fixe et restaurer le défilement lors du passage à l’heure suivante.

```csharp
        Control side = legend;
        if (playtest.IsEncounter)
        {
            var offset = _encounterScroll?.Offset ?? default;
            legend.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
            var scroll = new ScrollViewer
            {
                // Le fond du panneau est sombre, y compris si le bureau utilise le thème clair.
                Content = new ThemeVariantScope
                {
                    RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Child = legend
                },
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
            };
            scroll.Loaded += (_, _) => scroll.Offset = offset;
            side = _encounterScroll = scroll;
        }
        Grid.SetColumn(side, 1);
        panel.Children.Add(side);
```

### Bloc 24 · Afficher les cumuls, les transitions et les formations

[TacticalBattleWindow.cs:387](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L387) · **Remplacer les lignes 387 à 390.** Juste après `Count("Disponibles", ...)`, remplacer le séparateur et les trois lignes de légende jusqu’à `Line(playtest.Tracking.Sector, 13, muted);` inclus. Le tableau conserve ses lignes existantes. Afficher les événements récents en premier et compter les positions superposées sans déplacer les points.

```csharp
            string Total(int value) => report is null ? "—" : value.ToString("N0");
            Row("Tués cumulés", Total(playtest.AzureLosses.Killed), Total(playtest.AmberLosses.Killed));
            Row("Blessés cumulés", Total(playtest.AzureLosses.Wounded), Total(playtest.AmberLosses.Wounded));

            if (playtest.Hour == 0)
            {
                var variant = new Button
                {
                    Content = playtest.Weakened ? "Revenir au cas standard" : "Essayer avec Azur éprouvé"
                };
                variant.Click += (_, _) => StartProvincePlaytest(true, !playtest.Weakened);
                legend.Children.Add(variant);
                Line(playtest.Weakened ? "Azur 1 · cohésions initiales 75 et 0 (réserve)"
                    : "Variante disponible à H0 pour observer le décrochage.", 12, muted);
            }

            Line("◆   Salve ou perte à cette heure", 12, muted);
            Line($"◎   Suivi Azur · {playtest.Tracking.Sector}", 12, Azure);
            // Garder les coordonnées physiques, signaler les positions superposées.
            int shared = overview.Markers.GroupBy(m => m.Position).Count(g => g.Count() > 1);
            if (shared > 0) Line($"Positions partagées sur la carte · {shared}", 12, muted);
            Line("DERNIERS CHANGEMENTS", 12, muted, true);
            if (playtest.Events.Count == 0) Line("Aucune heure écoulée", 12, muted);
            foreach (string entry in playtest.Events.Reverse())
                Line(entry, 12, Brushes.White);

            foreach (var b in playtest.Battalions)
            {
                var color = b.Azure ? Azure : Amber;
                legend.Children.Add(new Separator());
                Line($"{(b.Azure ? "Azur" : "Ambre")} · {b.Name}", 15, color, true);
                Line($"{b.State} · {b.Action}", 13, Brushes.White, true);
                Line($"Cohésion {b.Cohesion:N1} %", 13, muted);
                Line(b.Priority is null ? "Mission levée"
                    : $"Priorité {b.Priority} · capacité {b.Readiness:N1} %", 13, muted);
                foreach (var company in b.Companies)
                {
                    string route = company.Destination is null ? "" : $" → {company.Destination}";
                    Line($"{company.Name} · {RoleText(company.Role)} · {company.Cohesion:N1} %", 12, color);
                    Line($"{company.Sector}{route} · ({company.Position.XMeters:N0}, " +
                        $"{company.Position.YMeters:N0}) m", 12, muted);
                }
            }
```

## 7. tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs

### Bloc 25 · Vérifier missions et témoin

[EngagementBattleAttachmentTests.cs:501](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L501) · **Avant la ligne 501.** Dans `EngagementBattleAttachmentTests`, avant le `[Fact]` de `AdvancePlaytestEncounterKeepsTheOriginalAdvanceAsAControl`. Insérer tous les blocs de tests à cet endroit dans l’ordre indiqué. Réutiliser `ReadField`, `SetCriticalSector` et `Relocate` de la classe.

```csharp
    // Observations des objets physiques de la démo, sans les exposer à Avalonia.
    private static EngagementBattleBuildResult BuiltFor(TacticalAdvancePlaytest demo) =>
        ReadField<EngagementBattleBuildResult>(demo, "_built");

    private static Battalion AzureOne(TacticalAdvancePlaytest demo) =>
        ReadField<CompanyDeployment>(demo, "_company").Company.ParentBattalion!;

    private static EncounterBattalion RowForAzure(TacticalAdvancePlaytest demo) =>
        Assert.Single(demo.Battalions, b => b.Azure && b.Name == AzureOne(demo).Name);

    private static void Until(TacticalAdvancePlaytest demo, Func<bool> reached, int limit = 40)
    {
        for (int i = 0; i < limit && !reached() && demo.IsActive; i++) demo.Advance();
        Assert.True(reached(), $"Condition non atteinte à H{demo.Hour}.");
    }

    [Fact]
    public void EncounterMissionsUseEightActualFronts()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var battle = BuiltFor(demo).Battle;
        Assert.Empty(demo.Events);
        Assert.Equal(8, demo.Battalions.Count);
        Assert.Equal(4, demo.Battalions.Count(b => b.Azure));
        Assert.All(demo.Battalions, b => Assert.NotNull(b.Priority));
        demo.Advance();
        var reports = battle.BattalionReactions.LastPhase!.Battalions;
        Assert.Equal(8, reports.Count);
        foreach (var r in reports)
        {
            var front = battle.GetBattalionDeployments(r.Battalion)
                .First(d => d.Role == CompanyDeploymentRole.FrontLine);
            Assert.Same(front.Sector, r.Sector);
            bool azure = ReferenceEquals(r.Battalion.ParentDivision, AzureOne(demo).ParentDivision);
            var view = Assert.Single(demo.Battalions, b => b.Azure == azure && b.Name == r.Battalion.Name);
            Assert.Equal(front.Sector.Name, view.Priority);
            Assert.Equal(r.SectorReadiness, view.Readiness);
        }
    }

    [Fact]
    public void EncounterControlKeepsOneAdvanceAndNoMission()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(false, weakened: true);
        Until(demo, () => demo.Tracking.Stage == AdvanceStage.Arrived);
        Assert.False(demo.Weakened);
        Assert.False(demo.TryRetreatAzure());
        Assert.Empty(demo.Battalions);
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        Assert.Null(hour.LastAutomaticReinforcementPhase);
        Assert.All(hour.LastBattalionAssessments, a => Assert.Null(a.PrioritySector));
        var units = hour.Battle.GetBattalionDeployments(AzureOne(demo));
        var other = units.First(d => d.Role == CompanyDeploymentRole.FrontLine);
        var destination = units.Single(d => d.Role == CompanyDeploymentRole.Reserve).Sector;
        Assert.NotSame(other.Sector, destination);
        Assert.False(hour.TryOrderAdvance(AzureOne(demo), other, destination, demo.Hour));
    }
```

### Bloc 26 · Suivre la réserve et le bataillon

[EngagementBattleAttachmentTests.cs:501](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L501) · **Avant la ligne 501.** Comparer le cas standard et la variante au moment des décisions. Les bornes de boucle empêchent un test bloqué. Aucune heure d’arrivée n’est injectée.

```csharp
    [Fact]
    public void EncounterOneExhaustedCompanyDoesNotBreakTheBattalion()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        var initial = RowForAzure(demo);
        Assert.Equal(0d, initial.Companies.Single(c => c.Role == CompanyDeploymentRole.Reserve).Cohesion);
        Assert.Equal(75d, initial.Readiness);
        demo.Advance();
        Assert.Equal("Tient", RowForAzure(demo).State);
        Assert.True(RowForAzure(demo).Cohesion > 0);
        Assert.All(BuiltFor(demo).Battle.Deployments, d => Assert.False(d.IsRouted));
    }

    [Fact]
    public void EncounterEffectiveReservePreventsWithdrawal()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var unit = ReadField<CompanyDeployment>(demo, "_company");
        Until(demo, () => RowForAzure(demo).Action == "Réserve engagée");
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        var order = Assert.Single(hour.ReactionExecution!.PendingMovements,
            m => ReferenceEquals(m.Company, unit));
        Assert.Equal(TacticalBattalionReactionType.Reinforce, order.Reason);
        Assert.Same(unit.Company.ParentBattalion, AzureOne(demo));
        Assert.Equal(AdvanceStage.Arrived, demo.Tracking.Stage);
        var originalArrival = demo.Tracking.ArrivalHour;
        Until(demo, () => RowForAzure(demo).Action == "Réserve arrivée");
        Assert.Same(order.Destination, unit.Sector);
        Assert.Equal(CompanyDeploymentRole.FrontLine, unit.Role);
        for (int i = 0; i < 5; i++)
        {
            demo.Advance();
            Assert.True(RowForAzure(demo).Readiness >= 30);
            Assert.NotNull(RowForAzure(demo).Priority);
            Assert.Equal(originalArrival, demo.Tracking.ArrivalHour);
            Assert.Equal(BuiltFor(demo).Map.GetPosition(unit)!.Point, demo.Tracking.Position);
        }
    }

    [Fact]
    public void EncounterWaitsForReinforcementAndTwoFurtherHours()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        var built = BuiltFor(demo);
        var battalion = AzureOne(demo);
        var units = built.Battle.GetBattalionDeployments(battalion);
        Until(demo, () => RowForAzure(demo).Action == "Réserve engagée");
        Assert.Contains(demo.Events, e => e.EndsWith("Réserve demandée"));
        Assert.Single(units, d => d.IsInTransit);
        Until(demo, () => RowForAzure(demo).Action == "Réserve arrivée");
        long arrival = demo.Hour;
        demo.Advance();
        Assert.True(RowForAzure(demo).Readiness < 30);
        Assert.NotNull(RowForAzure(demo).Priority);
        Assert.DoesNotContain(units, d => d.IsInTransit);
        demo.Advance();
        Assert.Equal(arrival + 2, demo.Hour);
        Assert.Equal("En repli", RowForAzure(demo).State);
        Assert.Null(RowForAzure(demo).Priority);
        Assert.All(units, d => Assert.True(d.IsInTransit));
        Assert.All(RowForAzure(demo).Companies, c => Assert.NotNull(c.Destination));

        Until(demo, () => RowForAzure(demo).State == "À l’arrière");
        var zones = built.InitialZones!;
        var rear = zones.EnteringDivisions.Contains(battalion.ParentDivision!)
            ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
        Assert.Equal(units.Count, units.Select(d => d.Sector).Distinct().Count());
        foreach (var d in units)
        {
            Assert.Same(battalion, d.Company.ParentBattalion);
            Assert.Same(d, built.Battle.FindDeployment(d.Company));
            Assert.False(d.IsInTransit);
            Assert.Equal(CompanyDeploymentRole.Reserve, d.Role);
            int cell = built.Layout.GetCellIndex(d.Sector);
            Assert.Contains(built.Layout.Partition.GetSectorOfCell(cell).Id, rear);
            Assert.Equal(built.Layout.GetCellCenter(d.Sector), built.Map.GetPosition(d)!.Point);
        }
        demo.Advance();
        Assert.True(demo.IsActive);
        Assert.Null(built.Battle.BattalionReactions.LastPhase!.Battalions
            .Single(r => ReferenceEquals(r.Battalion, battalion)).Sector);
        Assert.Single(demo.Events, e => e.EndsWith("Décrochage terminé"));
    }
```

### Bloc 27 · Couvrir les autres transitions

[EngagementBattleAttachmentTests.cs:501](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L501) · **Avant la ligne 501.** Isoler une interruption dans les deux heures de confirmation, l’absence de réserve et un conflit avec l’avance initiale.

```csharp
    [Fact]
    public void EncounterRecoveryInterruptsTheTwoCriticalHours()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        Until(demo, () => RowForAzure(demo).Action == "Réserve arrivée");
        demo.Advance();
        Assert.True(RowForAzure(demo).Readiness < 30);
        var units = BuiltFor(demo).Battle.GetBattalionDeployments(AzureOne(demo));
        foreach (var unit in units) unit.Company.Cohesion = 60;
        demo.Advance();
        Assert.True(RowForAzure(demo).Readiness >= 30);
        // Une seule nouvelle heure critique ne suffit pas.
        foreach (var unit in units) unit.Company.Cohesion = 0;
        demo.Advance();
        Assert.NotNull(RowForAzure(demo).Priority);
        demo.Advance();
        Assert.Equal("En repli", RowForAzure(demo).State);
    }

    [Fact]
    public void EncounterWithoutReserveWithdrawsOnConfirmedRupture()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var built = BuiltFor(demo);
        var battalion = AzureOne(demo).ParentDivision!.Battalions[1];
        var units = built.Battle.GetBattalionDeployments(battalion);
        var reserve = units.Single(d => d.Role == CompanyDeploymentRole.Reserve);
        var sector = units.First(d => d.Role == CompanyDeploymentRole.FrontLine).Sector;
        Relocate(built, reserve, sector);
        reserve.ApplyMovementArrival(sector, CompanyDeploymentRole.FrontLine);
        SetCriticalSector(built.Battle, battalion, sector);
        demo.Advance();
        Assert.DoesNotContain(units, d => d.IsInTransit);
        demo.Advance();
        Assert.Contains(built.Battle.BattalionReactions.LastPhase!.Requests,
            r => ReferenceEquals(r.Battalion, battalion)
                && r.Type == TacticalBattalionReactionType.RequestWithdrawal);
        Assert.All(units, d => Assert.True(d.IsInTransit));
    }

    [Fact]
    public void EncounterDoesNotDoubleBookTheAdvancingReserve()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        Until(demo, () => demo.Tracking.Stage == AdvanceStage.Moving);
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        var execution = hour.ReactionExecution!;
        var order = Assert.Single(execution.PendingMovements);
        var battalion = AzureOne(demo);
        var sector = hour.Battle.GetBattalionDeployments(battalion)
            .First(d => d.Role == CompanyDeploymentRole.FrontLine).Sector;
        SetCriticalSector(hour.Battle, battalion, sector);
        demo.Advance();
        demo.Advance();
        Assert.Same(order, Assert.Single(execution.PendingMovements));
        Assert.Equal("Réserve indisponible", RowForAzure(demo).Action);
        Assert.Equal(AdvanceStage.Moving, demo.Tracking.Stage);
    }
```

### Bloc 28 · Refuser le lot entier

[EngagementBattleAttachmentTests.cs:501](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L501) · **Avant la ligne 501.** Vérifier le refus collectif sur la dernière destination, puis le cas positif. La compagnie adverse est déplacée uniquement dans la préparation du test.

```csharp
    [Fact]
    public void EncounterInvalidLastDestinationStartsNobody()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        using var other = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        demo.Advance();
        var built = BuiltFor(demo);
        var battalion = AzureOne(demo);
        var units = built.Battle.GetBattalionDeployments(battalion);
        var hour = ReadField<TacticalHourlyCombatOrchestrator>(demo, "_orchestrator");
        var execution = hour.ReactionExecution!;
        var zones = built.InitialZones!;
        var rear = zones.EnteringDivisions.Contains(battalion.ParentDivision!)
            ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
        var layout = built.Layout;
        var places = layout.CellIndices.Where(i => rear.Contains(layout.Partition.GetSectorOfCell(i).Id))
            .Select(layout.GetSector).Where(s => built.Battle.Deployments.All(d => !ReferenceEquals(d.Sector, s)))
            .Take(units.Count).ToArray();
        var last = places[^1];
        void Refused(BattleSector invalid)
        {
            places[^1] = invalid;
            Assert.False(execution.TryWithdrawBattalion(built, battalion, places, demo.Hour));
            Assert.Empty(execution.PendingMovements);
            Assert.All(units, d => Assert.False(d.IsInTransit));
            Assert.NotNull(built.Battle.BattalionAssessments.Evaluate(battalion,
                hour.BattalionAssessmentProfile!).PrioritySector);
        }
        Refused(places[0]);
        Refused(BuiltFor(other).Layout.GetSector(layout.GetCellIndex(last)));
        Refused(units.First(d => d.Role == CompanyDeploymentRole.FrontLine).Sector);
        var opponent = built.Battle.Deployments.First(d =>
            !ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, battalion.ParentDivision));
        var origin = opponent.Sector;
        Relocate(built, opponent, last);
        Refused(last);
        Relocate(built, opponent, origin);
        Assert.True(execution.TryWithdrawBattalion(built, battalion, places, demo.Hour));
        Assert.Equal(units.Count, execution.PendingMovements.Count);
    }
```

### Bloc 29 · Distinguer calme et départ réel

[EngagementBattleAttachmentTests.cs:501](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L501) · **Avant la ligne 501.** Couvrir le calme, la vraie sortie de province et les refus. Le test fait avancer le moteur après la clôture pour détecter une réouverture et vérifier l’arrivée physique.

```csharp
    [Fact]
    public void EncounterQuietHourLeavesBothDivisionsEngaged()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        Until(demo, () => demo.LastEncounter is { Azure.Salvos: 0, Amber.Salvos: 0 });
        Assert.True(demo.IsActive);
        Assert.Equal("En cours · heure sans salve", demo.EncounterStatus);
        var engagement = BuiltFor(demo).Battle.Engagement;
        Assert.All(engagement.Participants, d => Assert.Same(engagement, d.CurrentEngagement));
    }

    [Fact]
    public void EncounterExplicitDepartureClosesOnceAndReachesSafety()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var engine = ReadField<SimulationEngine>(demo, "_engine");
        var engagement = BuiltFor(demo).Battle.Engagement;
        var azure = AzureOne(demo).ParentDivision!;
        var province = engagement.Province!;
        var destination = Assert.Single(province.Neighbours);
        var organization = azure.Organization;
        Assert.True(demo.TryRetreatAzure());
        Assert.False(demo.IsActive);
        Assert.Equal("Terminée · retraite d’Azur", demo.EncounterStatus);
        Assert.Equal(1L, demo.Hour);
        Assert.Equal(demo.Hour, demo.LastEncounter!.Hour);
        Assert.False(azure.IsBroken);
        Assert.Equal(organization, azure.Organization);
        Assert.Null(azure.CurrentProvince);
        Assert.True(azure.IsRetreating);
        Assert.Same(destination, azure.Transit!.Destination);
        Assert.Same(engagement.WinnerCountry, province.Controller);
        Assert.NotSame(azure.Country, engagement.WinnerCountry);
        Assert.All(engagement.Participants, d => Assert.Null(d.CurrentEngagement));
        Assert.False(engine.Engagements.TryGetHourlyRegistration(engagement, out _));
        Assert.Same(engagement, Assert.Single(engine.Engagements.EndedThisTick));
        Assert.Single(engine.Engagements.History.Reports);
        Assert.False(demo.TryRetreatAzure());
        demo.Advance();
        Assert.Equal(1L, demo.Hour);
        for (int i = 0; i < 12 && azure.IsInTransit; i++)
        {
            engine.Tick();
            Assert.Empty(engine.Engagements.ActiveEngagements);
        }
        Assert.Same(destination, azure.CurrentProvince);
        Assert.False(azure.IsRetreating);
        Assert.Single(engine.Engagements.History.Reports);
    }

    [Fact]
    public void EncounterUnsafeExitLeavesTheBattleUntouched()
    {
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(true);
        var engine = ReadField<SimulationEngine>(demo, "_engine");
        var engagement = BuiltFor(demo).Battle.Engagement;
        var origin = engagement.Province!;
        var destination = Assert.Single(origin.Neighbours);
        var friendly = destination.Controller;
        destination.ChangeController(origin.Controller);
        Assert.False(demo.TryRetreatAzure());
        Assert.Equal(0L, demo.Hour);
        Assert.Empty(demo.Events);
        Assert.Empty(engine.Engagements.History.Reports);
        Assert.All(engagement.Participants, d =>
        {
            Assert.Same(engagement, d.CurrentEngagement);
            Assert.Same(origin, d.CurrentProvince);
            Assert.False(d.IsRetreating);
        });
        destination.ChangeController(friendly);
        demo.Advance();
        Assert.True(demo.IsActive);
    }
```

### Bloc 30 · Contrôler le bilan et les relectures

[EngagementBattleAttachmentTests.cs:501](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L501) · **Avant la ligne 501.** Terminer avec les cumuls et les relectures. Conserver ensuite le `[Fact]` d’origine.

```csharp
    [Fact]
    public void EncounterLossesAccumulateAcrossQuietHours()
    {
        var total = new EncounterLosses(0, 0).Add(new TacticalSideReport(1, 1, 2, 3, 95));
        Assert.Equal(new EncounterLosses(2, 3), total.Add(new TacticalSideReport(0, 0, 0, 0, 95)));
        Assert.Equal(new EncounterLosses(3, 7), total.Add(new TacticalSideReport(0, 0, 1, 4, 90)));
    }

    [Fact]
    public void EncounterHistoryIsDatedAndReadOnlyAcrossReplays()
    {
        using var a = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        using var b = TacticalPlaytestFactory.CreateProvincePlaytest(true, weakened: true);
        var initial = a.Battalions;
        for (int i = 1; i <= 32; i++)
        {
            a.Advance();
            _ = a.Capture();
            _ = a.CaptureOverview();
            var events = a.Events.ToArray();
            b.Advance();
            Assert.Equal(events, a.Events.ToArray());
            Assert.Equal(events, b.Events.ToArray());
            Assert.Equal(events.Length, events.Distinct().Count());
            Assert.InRange(events.Length, 1, 24);
            Assert.Equal(RowForAzure(a).Companies.ToArray(), RowForAzure(b).Companies.ToArray());
            Assert.Equal(a.AzureLosses, b.AzureLosses);
            Assert.Equal(a.AmberLosses, b.AmberLosses);
        }
        Assert.All(initial, row => Assert.Equal("En attente", row.State));
        Assert.All(a.Events, e => Assert.Matches(@"^H\d+ · ", e));
        Assert.Single(a.Events, e => e.EndsWith("Réserve engagée"));
        Assert.Single(a.Events, e => e.EndsWith("Décrochage terminé"));
        Assert.Equal("À l’arrière", RowForAzure(a).State);
    }
```

## 8. Vérifier les blocs puis la saisie

### Vérification préalable en copie de travail isolée

**Contrôle du 12 décembre 2026 avant saisie.** Dans une archive de `edb823a` sous Debian WSL, SDK 10.0.401, les 30 blocs C# relus depuis ce guide et appliqués aux lignes indiquées reconstituent à l’identique les six fichiers de la copie testée. L’instrumentation temporaire a été retirée avant la compilation finale. Les commandes de restauration, compilation et test figurent plus bas.

| Vérification des blocs | Résultat dans la copie |
|---|---|
| Compilation Release de la solution | 0 avertissement, 0 erreur |
| Nouveaux tests | 14 réussis |
| Classe `EngagementBattleAttachmentTests`, nouveaux tests compris | 65 réussis |
| Suite complète, tests ciblés compris | 1 212 réussis, aucun ignoré |
| Mutations des règles du moteur, une à la fois | 24 compilées, 24 détectées par les tests indiqués, 0 survivante |

**Rencontre standard.** La sonde de la copie a suivi les réactions jusqu’à H336. Les deux premiers bataillons ont appelé leur réserve à H18. Arrivées à H19 pour Azur et H135 pour Ambre. Aucun décrochage collectif sur cette trajectoire. À H336, aucune perte cumulée et bataille toujours active malgré le calme. Après ordre explicite, départ d’Azur et clôture à H337.

**Cas « Azur éprouvé ».** La sonde a relevé la menace à H5, l’appel et l’engagement de la réserve d’Azur à H12, son arrivée à H13, le départ collectif à H15 et la fin du décrochage à H23. À H48 la rencontre restait active. L’ordre de retraite a clos la rencontre à H49.

**Fenêtre Avalonia.** Une recette hors écran sur la copie a actionné les boutons aux formats 1 040 × 740 et 800 × 550. Elle a contrôlé la présence des huit bataillons et des 32 compagnies, les cumuls, le défilement, la bascule des vues, la fin et le retour à H0. Le premier rendu a fait apparaître un contraste insuffisant sur le bouton de la variante en thème clair. Le bloc 23 applique un thème sombre à la légende. La recette a été rejouée avec cette correction. Le défilement de 600 unités est conservé à l’heure suivante aux deux tailles. La recette graphique est distincte des 24 mutations xUnit.

Ces résultats concernent les blocs proposés. La saisie dans le dépôt et le rendu natif sous Windows restent à vérifier.

### Recette reproductible

1. Ouvrir la démo d’avance. Vérifier le départ de l’ordre à H2, l’arrivée physique de la réserve et l’absence de commande de retraite. Revenir au sélecteur en rouvrant la fenêtre.
2. Ouvrir **Rencontre Azur–Ambre**. À H0, vérifier les tirets du bilan, les huit secteurs prioritaires et les deux groupes de seize compagnies. Avancer sans toucher à la variante. Noter la demande, l’engagement puis l’arrivée de la réserve. Le secteur peut tenir même si une compagnie est épuisée.
3. Recommencer. À H0, dans le panneau de droite de la vue provinciale, cliquer sur **Essayer avec Azur éprouvé**. Relever le premier bataillon d’Azur à chaque changement. Vérifier que les compagnies gardent leurs points physiques, que le bilan distingue arrivée et décrochage et que la mission disparaît au départ collectif. Une heure sans salve doit laisser le bouton « +1 heure » disponible.
4. Vérifier la lisibilité à 1 040 × 740 et 800 × 550. Faire défiler le panneau, avancer une heure, basculer deux fois entre les vues. Vérifier les valeurs, le secteur suivi et l’heure. Les 24 dernières transitions sont présentées de la plus récente à la plus ancienne.
5. Cliquer sur **Ordonner la retraite d’Azur (+1 h)**. Vérifier l’état terminé et le dernier bilan. Les deux commandes d’avancement et de retraite se désactivent. La fenêtre s’arrête au départ de la division. Le test de clôture prolonge le moteur jusqu’à la province voisine.
6. Recommencer et contrôler l’absence d’historique à H0. Revenir au cas standard par le bouton de la variante. Comparer deux exécutions identiques, dont une avec des lectures supplémentaires. Les heures observées dans une copie sont des repères de recette et ne doivent jamais déclencher une décision dans le code.

### Après saisie du créateur

Vérifier `git log -1`, `git status --short`, la présence des six fichiers C# et du complément au journal. Dans une nouvelle copie du commit de départ complétée par la saisie réelle, sous Debian WSL avec le SDK de [global.json](../global.json), lancer les commandes suivantes depuis la racine.

```bash
dotnet restore PrototypeWoF.slnx -p:NuGetAudit=false
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests -c Release --no-build --filter 'FullyQualifiedName~EngagementBattleAttachmentTests.Encounter'
dotnet test tests/WoF.Simulation.Tests -c Release --no-build --filter 'FullyQualifiedName~EngagementBattleAttachmentTests'
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Rejouer les mutations ci-dessous une par une dans la copie. Recompiler à chaque fois avec `dotnet test tests/WoF.Simulation.Tests -c Release --no-restore --filter FullyQualifiedName~NomDuTest`. Vérifier que le test prévu échoue réellement. Un défaut de compilation ne compte pas comme détection. Restaurer chaque fichier avant la mutation suivante. Après comparaison des empreintes, rejouer les suites sans mutation et la recette de la fenêtre. Rapporter séparément le nombre de mutants compilés, détectés et survivants.

| N° | Changement jetable | Test qui doit échouer |
|---|---|---|
| 1 | Omettre la première mission dans `TacticalAdvancePlaytest` | `EncounterMissionsUseEightActualFronts` |
| 2 | Confondre les bataillons de même numéro dans `TacticalAdvancePlaytest` | `EncounterMissionsUseEightActualFronts` |
| 3 | Activer les missions dans le témoin dans `TacticalAdvancePlaytest` | `EncounterControlKeepsOneAdvanceAndNoMission` |
| 4 | Accepter une nouvelle avance après arrivée dans `TacticalReactionExecutionState` | `EncounterControlKeepsOneAdvanceAndNoMission` |
| 5 | Écarter la mission à la première compagnie à zéro dans `TacticalAdvancePlaytest` | `EncounterOneExhaustedCompanyDoesNotBreakTheBattalion` |
| 6 | Désactiver les renforts de la rencontre dans `TacticalAdvancePlaytest` | `EncounterEffectiveReservePreventsWithdrawal` |
| 7 | Ignorer la remontée de capacité après renfort dans `TacticalAdvancePlaytest` | `EncounterEffectiveReservePreventsWithdrawal` |
| 8 | Annoncer le décrochage pendant le trajet du renfort dans `TacticalAdvancePlaytest` | `EncounterWaitsForReinforcementAndTwoFurtherHours` |
| 9 | Compter l’arrivée comme une heure critique dans `TacticalAdvancePlaytest` | `EncounterWaitsForReinforcementAndTwoFurtherHours` |
| 10 | Ne déplacer que la première compagnie dans `TacticalReactionExecutionState` | `EncounterWaitsForReinforcementAndTwoFurtherHours` |
| 11 | Conserver la mission après le départ dans `TacticalReactionExecutionState` | `EncounterWaitsForReinforcementAndTwoFurtherHours` |
| 12 | Additionner deux heures critiques séparées dans `TacticalAdvancePlaytest` | `EncounterRecoveryInterruptsTheTwoCriticalHours` |
| 13 | Ignorer le cas sans réserve dans `TacticalAdvancePlaytest` | `EncounterWithoutReserveWithdrawsOnConfirmedRupture` |
| 14 | Tenter de repartir pendant une avance en cours dans `TacticalAdvancePlaytest` | `EncounterDoesNotDoubleBookTheAdvancingReserve` |
| 15 | Accepter une destination occupée par le camp adverse dans `TacticalReactionExecutionState` | `EncounterInvalidLastDestinationStartsNobody` |
| 16 | Accepter deux places identiques dans `TacticalReactionExecutionState` | `EncounterInvalidLastDestinationStartsNobody` |
| 17 | Démarrer avant la dernière validation dans `TacticalReactionExecutionState` | `EncounterInvalidLastDestinationStartsNobody` |
| 18 | Fermer l’affichage à la première heure sans salve dans `TacticalAdvancePlaytest` | `EncounterQuietHourLeavesBothDivisionsEngaged` |
| 19 | Conserver Azur parmi les camps capables de tenir la province dans `EngagementSystem` | `EncounterExplicitDepartureClosesOnceAndReachesSafety` |
| 20 | Omettre le retrait de l’engagement des registres dans `EngagementSystem` | `EncounterExplicitDepartureClosesOnceAndReachesSafety` |
| 21 | Autoriser une sortie vers la voisine devenue hostile dans `EngagementSystem` | `EncounterUnsafeExitLeavesTheBattleUntouched` |
| 22 | Écraser les cumuls à chaque heure dans `TacticalAdvancePlaytest` | `EncounterLossesAccumulateAcrossQuietHours` |
| 23 | Omettre les dates dans `TacticalAdvancePlaytest` | `EncounterHistoryIsDatedAndReadOnlyAcrossReplays` |
| 24 | Répéter le décrochage terminé chaque heure dans `TacticalAdvancePlaytest` | `EncounterHistoryIsDatedAndReadOnlyAcrossReplays` |

**Limites.** Le cas de débogage concerne deux divisions et une sortie amie. Restent hors périmètre le jugement autonome du QG, la reddition, la déroute automatique, la décision générale à partir de la jauge et l’intégration à la campagne. Les contrôles de terrain peuvent refuser un départ ou interrompre un mouvement. Un arrière attribué à H0 ne garantit pas la sécurité future. Les informations de débogage ne servent pas à construire la vue du joueur.

**Clôture après vérification.** Rechercher les formulations périmées dans les documents actifs. Conserver les résultats, les limites et le dernier commit dans la Reprise. Retirer la passation temporaire délimitée dans `ETAT_PROJET.md` uniquement après traitement vérifié des sept constats, sans l’archiver. Relire `git diff -- docs/`. Le créateur garde la main sur le commit et le push.

## 9. Complément à saisir dans Journaux_Dev.md

À la fin de l’entrée de la rencontre, dans la rubrique **Correctifs Post build et tests** déjà ouverte à [Journaux_Dev.md:9311](../Journaux_Dev.md#L9311), après la ligne du test `EncounterSalvoCanLeaveBothSidesIntact`. Ne pas recopier le titre de la rubrique. Conserver les deux références de commits déjà renseignées localement. Coller le contenu du bloc suivant, en laissant la nouvelle ligne de commit vide.

```markdown
# COMMIT #
**Audit Azur–Ambre · A1, A2, A5, A6 et A7 — Réaction et décrochage des bataillons**

La rencontre se poursuivait sans réaction collective visible. Les bataillons n’avaient aucun secteur prioritaire et la démo désactivait l’approbation des renforts. Le correctif distingue l’appel de la réserve, le repli du bataillon dans la province et la retraite de la division qui termine la rencontre.

**Règle et modifications**

`TacticalAdvancePlaytest.PrepareMissions` parcourt les bataillons par référence après le placement d’Ambre. `TacticalBattalionAssessmentSystem.SetPrioritySector` désigne la première case de front de chacun. Le scénario réserve à H0 des places distinctes dans l’arrière initial du camp. La variante « Azur éprouvé » modifie uniquement deux cohésions initiales pour rendre un décrochage reproductible.

La rencontre autorise `TacticalHourlyCombatOrchestrator` à soumettre chaque demande de renfort à `TacticalBattalionReinforcementCommandSystem`. `UpdateMission` suit la décision puis le même ordre de mouvement jusqu’à sa conclusion. L’avance de H2 garde sa propre chronologie. Une rupture sans réserve disponible permet le repli une fois les mouvements terminés. Si le renfort arrive, il faut encore deux heures consécutives sous le seuil de risque après cette arrivée. Une amélioration interrompt la série, même si le rapport indique toujours une rupture.

`TacticalReactionExecutionState.TryWithdrawBattalion` vérifie les places, l’appartenance et les trajets. `PrepareMovement` construit les mouvements sans modifier les compagnies. Une fois tout le lot prêt, `StartMovement` enregistre les départs et `ClearPrioritySector` lève la mission. Les compagnies gardent leur parent et leurs ressources. L’arrivée des compagnies encore présentes dans l’arrière termine le décrochage. Une interruption reste visible.

`TryRetreatAzure` transmet au système d’engagement la destination et le plan de déplacement. `EngagementSystem.TryRequestDeparture` vérifie la sortie vers la voisine amie. La résolution horaire contrôle de nouveau le départ avant le transit. Seule la liste servant au choix du vainqueur exclut la division partie. `ResolveEngagementIfPossible` garde ainsi tous les participants pour le rapport et la libération. La retraite volontaire préserve l’organisation. Le calme seul ne clôture rien.

`TacticalBattleWindow` lit les instantanés de `PublishBattalions`, les pertes horaires et cumulées et les 24 derniers changements. Les lectures du panneau et les bascules de vue laissent la simulation inchangée. Ces informations restent réservées au débogage.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `EncounterMissionsUseEightActualFronts` | Rattacher les huit missions aux bons fronts malgré les numéros répétés entre divisions. |
| `EncounterControlKeepsOneAdvanceAndNoMission` | Préserver la démo témoin et son unique avance acceptée. |
| `EncounterOneExhaustedCompanyDoesNotBreakTheBattalion` | Distinguer une compagnie à zéro de l’état collectif et vérifier le départ du cas éprouvé. |
| `EncounterEffectiveReservePreventsWithdrawal` | Suivre la même réserve de l’avance au renfort, puis constater le maintien du bataillon. |
| `EncounterWaitsForReinforcementAndTwoFurtherHours` | Vérifier l’attente, les deux heures après arrivée, les déplacements, les parents et la levée de mission. |
| `EncounterRecoveryInterruptsTheTwoCriticalHours` | Remettre le compteur à zéro quand deux heures critiques sont séparées par une amélioration. |
| `EncounterWithoutReserveWithdrawsOnConfirmedRupture` | Autoriser le décrochage dès confirmation en l’absence de réserve. |
| `EncounterDoesNotDoubleBookTheAdvancingReserve` | Préserver l’ordre en cours quand la réserve sollicitée est déjà en déplacement. |
| `EncounterInvalidLastDestinationStartsNobody` | Refuser sans départ partiel une destination répétée, étrangère, hors de l’arrière ou occupée. |
| `EncounterQuietHourLeavesBothDivisionsEngaged` | Conserver les deux divisions engagées même quand les deux compteurs horaires retombent à zéro. |
| `EncounterExplicitDepartureClosesOnceAndReachesSafety` | Vérifier le départ réel, le dernier bilan, la libération, le rapport unique et l’arrivée sans nouvelle bataille. |
| `EncounterUnsafeExitLeavesTheBattleUntouched` | Conserver l’heure, les participants et l’historique quand la voisine devient hostile. |
| `EncounterLossesAccumulateAcrossQuietHours` | Additionner séparément les tués et les blessés au fil des heures, y compris les heures calmes. |
| `EncounterHistoryIsDatedAndReadOnlyAcrossReplays` | Comparer les transitions datées et les états des compagnies malgré des nombres de lectures différents. |
```
