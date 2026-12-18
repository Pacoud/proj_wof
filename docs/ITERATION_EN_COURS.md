# Itération en cours — Piste 1 (1a + 1b) : retraite autonome sur rencontre en transit et extraction individuelle en bataille multi-divisions

- **Commit de départ :** `790b6b02e139d7a15f95684acfeff3a953dad01f` (`(Hygiene) Reorg des dossiers`).
- **Date :** 18 décembre 2026.
- **Périmètre validé :** Regroupement de **1a** (retraite divisionnaire autonome progressive et encerclement sur `MeetingEngagement`) et **1b** (extraction individuelle d’une division en cours de bataille multi-divisions avec nettoyage tactique complet sans perte d’historique) — exception validée par le créateur : **13 fichiers de production**, **1 fichier de tests**, `Journaux_Dev.md` et documentation.
- **Rappel de méthode (`AGENTS.md`) :** Les 14 fichiers C# ci-dessous ont déjà été vérifiés intégralement en copie isolée (build Release, 1 245 tests, 21/21 mutations détectées). Une fois votre saisie terminée et votre build/tests confirmés localement, un contrôle par `diff` entre votre saisie et ces blocs suffira à clôturer le lot.

---

## Bloc 1 — `src/WoF.Simulation/Military/Division.cs`

**Emplacement :** Juste après `BeginReturnToOriginRetreat()` (lignes 495–511), avant `ResumeTransitAfterEngagement()` (ligne 514).

**Rôle :** Démarre le retour progressif vers la province d’origine sur une rencontre en transit (`MeetingEngagement`) pour une division **non rompue** qui a décroché tactiquement. La méthode vide `PlannedRoute`, inverse `Transit` et place `RetreatPhase` à `MovingToSafety` afin que l’arrivée sur la province d’origine termine proprement la retraite via `CompleteRetreat()` (sans passer par `RetreatPathfinder`, réservé aux divisions rompues Legacy).

```csharp
    internal bool BeginTacticalReturnToOriginRetreat()
    {
        if (IsBroken || IsRetreating || Transit == null)
            return false;

        ClearPlannedRoute();

        Transit.Reverse();

        RetreatPhase =
            RetreatPhase.MovingToSafety;

        return true;
    }
```

---

## Bloc 2 — `src/WoF.Simulation/Military/Combat/Engagement.cs`

### 2a — Champ d’état

**Emplacement :** Juste après `_entryProvinces` (ligne 20), avant `public int Id { get; }`.

**Rôle :** Mémorise par identité de référence les divisions extraites individuellement avant la clôture de l’engagement, tout en les conservant dans `Participants` pour le `BattleReport` final.

```csharp
    private readonly HashSet<Division> _extractedParticipants =
        new(ReferenceEqualityComparer.Instance);
```

### 2b — Accesseurs internes

**Emplacement :** Juste après `GetEntryProvince(Division division)` (lignes 139–140), avant `GetInitialSnapshot`.

```csharp
    internal void MarkExtracted(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        _extractedParticipants.Add(division);
    }

    internal bool WasExtractedBeforeEnd(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        return _extractedParticipants.Contains(division);
    }
```

---

## Bloc 3 — `src/WoF.Simulation/Military/Combat/EngagementSystem.cs`

### 3a — Exclure les divisions en retraite dans `DetectProvinceEngagements`

**Emplacement :** Lignes 174–182 (`var stationedDivisions = ...`). Ajouter `&& !division.IsRetreating`.

```csharp
        var stationedDivisions =
            divisions
                .Where(
                    division =>
                        division.CurrentProvince != null 
                        && !division.IsBroken
                        && !division.IsRetreating
                )
                .ToList();
```

### 3b — Empêcher toute ré-entrée d’une division en retraite ou déjà extraite dans `AddReinforcementsToProvinceEngagement`

**Emplacement :** Lignes 327–330. Remplacer `if (candidate.IsEngaged || candidate.IsBroken)` par :

```csharp
            if (candidate.IsEngaged || candidate.IsBroken || candidate.IsRetreating
                || engagement.WasExtractedBeforeEnd(candidate))
                continue;
```

### 3c — Empêcher toute ré-entrée d’une division déjà extraite dans `AddReinforcementsToTransitEngagements`

**Emplacement :** Début de la boucle `foreach (Engagement engagement in meetings)` (ligne 534). Ajouter en tête de boucle :

```csharp
                if (engagement.WasExtractedBeforeEnd(candidate))
                    continue;
```

### 3d — Exclure les divisions en retraite dans `DetectTransitEngagements`

**Emplacement :** Lignes 572–581 (`var candidates = divisions.Where(...)`). Ajouter `&& !division.IsRetreating`.

```csharp
        var candidates = divisions
            .Where(division =>
                division.Transit != null
                && !division.IsEngaged
                && !division.IsBroken
                && !division.IsRetreating)
            .ToList();
```

### 3e — Factoriser `IsSafeProvinceForCountry` et déléguer `IsSafeExitProvince`

**Emplacement :** Remplacer la méthode `IsSafeExitProvince` (lignes 1107–1139) par les deux méthodes suivantes afin de partager exactement la même vérification physique de sûreté entre `ProvinceBattle` et `MeetingEngagement`.

```csharp
    internal static bool IsSafeProvinceForCountry(
        Province province,
        Country country,
        IReadOnlyList<Division> divisions,
        DiplomacySystem diplomacy)
    {
        ArgumentNullException.ThrowIfNull(province);
        ArgumentNullException.ThrowIfNull(country);
        ArgumentNullException.ThrowIfNull(divisions);
        ArgumentNullException.ThrowIfNull(diplomacy);

        if (!ReferenceEquals(province.Controller, country))
            return false;

        // Validation physique dans le moteur, sans exposer de position adverse à l'interface.
        for (int i = 0; i < divisions.Count; i++)
        {
            var d = divisions[i];
            if (ReferenceEquals(d.CurrentProvince, province)
                && (d.Country is null || diplomacy.AreAtWar(country, d.Country)))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsSafeExitProvince(
        Province origin,
        Province destination,
        Country country,
        IReadOnlyList<Division> divisions,
        DiplomacySystem diplomacy)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(country);
        ArgumentNullException.ThrowIfNull(divisions);
        ArgumentNullException.ThrowIfNull(diplomacy);

        return origin.IsNeighbourOf(destination)
            && IsSafeProvinceForCountry(destination, country, divisions, diplomacy);
    }
```

### 3f — Lever le blocage de clôture dans `CanDepart`

**Emplacement :** Fin de `CanDepart` (lignes 1211–1216). Remplacer les 5 lignes de fin (`// Un départ explicite... return CountCapableCountries(remaining) <= 1;`) par :

```csharp
        return true;
```

### 3g — Généraliser `ApplyValidatedTacticalDepartures` (`MeetingEngagement` + extraction individuelle)

**Emplacement :** Remplacer intégralement `ApplyValidatedTacticalDepartures` (lignes 1254–1327) par le bloc suivant. Si la bataille continue (`battleContinues == true`), chaque division qui sort quitte immédiatement l’engagement (`LeaveEngagement`), est marquée extraite (`MarkExtracted`) et est purgée du champ de bataille tactique (`Orchestrator.ExtractDivision`).

```csharp
    private void ApplyValidatedTacticalDepartures(
        Engagement engagement,
        List<Division> participants,
        long currentHour,
        IReadOnlyList<Division>? divisions,
        IReadOnlyList<InfrastructureLink>? infrastructureLinks)
    {
        List<(Division Division, Province Destination, MovementPlan? Plan)>? departing = null;
        HashSet<Division>? departingSet = null;

        void AddDeparting(Division division, Province destination, MovementPlan? plan)
        {
            departingSet ??= new HashSet<Division>(ReferenceEqualityComparer.Instance);
            if (!departingSet.Add(division))
                return;
            departing ??= new List<(Division, Province, MovementPlan?)>();
            departing.Add((division, destination, plan));
        }

        if (_withdrawals.Remove(engagement, out var explicitOrder)
            && CanDepart(engagement, explicitOrder))
        {
            AddDeparting(explicitOrder.Division, explicitOrder.Destination, explicitOrder.Plan);
        }

        TacticalDivisionCommandSystem? divisionCommander = null;
        if (_hourlyTacticalRegistrations.TryGetValue(engagement, out var registration)
            && registration.PreparedBattle is not null)
        {
            divisionCommander = registration.Orchestrator.DivisionCommander;
        }

        if (divisionCommander is not null && divisions is not null)
        {
            if (engagement.Type == EngagementType.ProvinceBattle
                && engagement.Province is { } origin)
            {
                var links = infrastructureLinks ?? Array.Empty<InfrastructureLink>();
                for (int i = 0; i < participants.Count; i++)
                {
                    var candidate = participants[i];
                    if (divisionCommander.GetStatus(candidate) != TacticalDivisionRetreatStatus.ReadyToExit)
                        continue;

                    var destination = divisionCommander.GetExitDestination(candidate);
                    if (destination is null || !origin.IsNeighbourOf(destination))
                        continue;

                    var plan = MovementSystem.CreateMovementPlan(origin, destination, links, candidate.Type);
                    if (CanDivisionPhysicallyDepart(engagement, origin, candidate, destination, plan, divisions))
                        AddDeparting(candidate, destination, plan);
                }
            }
            else if (engagement.Type == EngagementType.MeetingEngagement)
            {
                for (int i = 0; i < participants.Count; i++)
                {
                    var candidate = participants[i];
                    if (divisionCommander.GetStatus(candidate) != TacticalDivisionRetreatStatus.ReadyToExit)
                        continue;

                    var destination = divisionCommander.GetExitDestination(candidate);
                    if (destination is not null
                        && candidate.Country is not null
                        && !candidate.IsBroken
                        && !candidate.IsRetreating
                        && ReferenceEquals(candidate.CurrentEngagement, engagement)
                        && candidate.Transit is { Origin: { } transitOrigin }
                        && ReferenceEquals(destination, transitOrigin)
                        && IsSafeProvinceForCountry(destination, candidate.Country, divisions, _diplomacy))
                    {
                        AddDeparting(candidate, destination, plan: null);
                    }
                }
            }
        }

        if (departing is null || departing.Count == 0)
            return;

        var remaining = participants.Where(d => !departingSet!.Contains(d));
        bool battleContinues = CountCapableCountries(remaining) > 1;

        for (int i = 0; i < departing.Count; i++)
        {
            var (unit, destination, plan) = departing[i];
            if (engagement.Type == EngagementType.MeetingEngagement)
            {
                if (!unit.BeginTacticalReturnToOriginRetreat())
                    throw new InvalidOperationException("Validated meeting retreat could not start.");
            }
            else
            {
                unit.BeginRetreat([destination]);
                if (!unit.TryStartRetreatMovement(destination, plan!))
                    throw new InvalidOperationException("Validated retreat could not start.");
                unit.ConfirmNextSegmentStarted();
            }

            participants.RemoveAll(d => ReferenceEquals(d, unit));
            divisionCommander?.MarkExited(unit, currentHour);

            if (battleContinues)
            {
                unit.LeaveEngagement(engagement);
                engagement.MarkExtracted(unit);
                registration?.Orchestrator.ExtractDivision(unit);
            }
        }
    }
```

### 3h — Ne pas toucher aux divisions déjà extraites dans `ResolveEngagementIfPossible`

**Emplacement :** Début de la boucle `foreach (var division in engagement.Participants)` dans `ResolveEngagementIfPossible` (ligne 1387 avant saisie). Ajouter en tête de boucle :

```csharp
            if (!ReferenceEquals(division.CurrentEngagement, engagement))
                continue;
```

---

## Bloc 4 — `src/WoF.Simulation/Core/SimulationEngine.cs`

**Emplacement :** Dans `ProcessEndedEngagements` (lignes 448–466). Ignorer les divisions déjà extraites avant la clôture et ne pas relancer `ResumeTransitAfterEngagement()` sur une division en retraite tactique.

```csharp
            foreach (var division
                    in engagement.Participants)
            {
                if (engagement.WasExtractedBeforeEnd(division))
                    continue;

                if (division.IsBroken)
                {
                    Retreats.BeginRetreatAfterEngagement(
                        division,
                        engagement,
                        _divisions
                    );
                    continue;
                }

                if (engagement.Type == EngagementType.MeetingEngagement
                    && !division.IsRetreating)
                {
                    division.ResumeTransitAfterEngagement();
                }
            }
```

---

## Bloc 5 — `src/WoF.Simulation/Military/Combat/Tactical/Battlefield/TacticalBattle.cs`

### 5a — Compteur `RemovalRevision`

**Emplacement :** Juste après `internal long DeploymentRevision { get; private set; }` (ligne 59).

**Rôle :** Permet aux index incrémentaux (`TacticalCommunicationNetwork`, `TacticalDivisionCommandSystem`) de détecter un retrait même lorsqu’un renfort de même taille arrive sur le même tick (`Deployments.Count` inchangé).

```csharp
    internal long RemovalRevision { get; private set; }
```

### 5b — Lecture et retrait des déploiements d’une division

**Emplacement :** Juste avant `NotifyDeploymentChanged(CompanyDeployment deployment)` (ligne 218).

**Invariant critique :** `DefensiveState.Clear(deployment)` valide `_battle.ContainsDeployment(deployment)` ; il doit donc être appelé **avant** `_byCompany.Remove(deployment.Company)`.

```csharp
    internal IReadOnlyList<CompanyDeployment> GetDivisionDeployments(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);

        var result = new List<CompanyDeployment>();
        for (int i = 0; i < _deployments.Count; i++)
        {
            var deployment = _deployments[i];
            if (ReferenceEquals(deployment.Company.ParentBattalion?.ParentDivision, division))
                result.Add(deployment);
        }

        return result;
    }

    internal IReadOnlyList<CompanyDeployment> RemoveDivisionDeployments(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);

        var removed = new List<CompanyDeployment>();
        for (int i = _deployments.Count - 1; i >= 0; i--)
        {
            var deployment = _deployments[i];
            if (!ReferenceEquals(deployment.Company.ParentBattalion?.ParentDivision, division))
                continue;

            removed.Add(deployment);
            DefensiveState.Clear(deployment);
            _byCompany.Remove(deployment.Company);
            _deployments.RemoveAt(i);
        }

        _appliedPlans.Remove(division);

        if (removed.Count > 0)
        {
            removed.Reverse();
            DeploymentRevision++;
            RemovalRevision++;
        }

        return removed;
    }
```

---

## Bloc 6 — `src/WoF.Simulation/Military/Combat/Tactical/Battlefield/TacticalGeometryMap.cs`

**Emplacement :** Juste avant le constructeur `public TacticalGeometryMap(TacticalBattle battle)` (ligne 235).

**Rôle :** Retire les positions des compagnies extraites et incrémente `Revision` afin d’invalider l’index spatial `TacticalCompanySpatialIndex`.

```csharp
    internal void RemoveCompanies(IReadOnlyList<CompanyDeployment> deployments)
    {
        ArgumentNullException.ThrowIfNull(deployments);

        bool changed = false;
        for (int i = 0; i < deployments.Count; i++)
        {
            if (_byDeployment.Remove(deployments[i], out var position))
            {
                _positions.Remove(position);
                changed = true;
            }
        }

        if (changed)
            Revision++;
    }
```

---

## Bloc 7 — `src/WoF.Simulation/Military/Combat/Tactical/Perception/TacticalPerceptionState.cs`

**Emplacement :** Juste après la méthode `Apply(...)` (ligne 336), avant `ValidateObservation`.

**Rôle :** Purge bilatéralement toutes les pistes où une compagnie extraite est observatrice ou cible (dans `_tracks` et `_tracksById`), éliminant toute piste fantôme pour les unités qui poursuivent le combat.

```csharp
    internal void RemoveCompanies(IReadOnlyList<CompanyDeployment> deployments)
    {
        ArgumentNullException.ThrowIfNull(deployments);
        if (deployments.Count == 0)
            return;

        var removedSet = new HashSet<CompanyDeployment>(
            deployments, ReferenceEqualityComparer.Instance);

        for (int i = 0; i < deployments.Count; i++)
        {
            if (_tracks.Remove(deployments[i], out var ownTracks))
            {
                foreach (var track in ownTracks.Values)
                    _tracksById.Remove(track.Id);
            }
        }

        foreach (var observerTracks in _tracks.Values)
        {
            List<CompanyDeployment>? staleTargets = null;
            foreach (var (target, track) in observerTracks)
            {
                if (!removedSet.Contains(target))
                    continue;
                staleTargets ??= new List<CompanyDeployment>();
                staleTargets.Add(target);
                _tracksById.Remove(track.Id);
            }

            if (staleTargets is not null)
            {
                for (int i = 0; i < staleTargets.Count; i++)
                    observerTracks.Remove(staleTargets[i]);
            }
        }
    }
```

---

## Bloc 8 — `src/WoF.Simulation/Military/Combat/Tactical/Perception/TacticalSignatureFrame.cs`

### 8a — Compteur interne

**Emplacement :** Juste après `internal TacticalBattle Battle => _battle;` (ligne 51).

```csharp
    internal int Count => _signatures.Count;
```

### 8b — Retrait des signatures

**Emplacement :** À la fin de la classe, après `TryGet` (ligne 114).

```csharp
    internal void RemoveCompanies(IReadOnlyList<CompanyDeployment> deployments)
    {
        ArgumentNullException.ThrowIfNull(deployments);

        for (int i = 0; i < deployments.Count; i++)
            _signatures.Remove(deployments[i]);
    }
```

---

## Bloc 9 — `src/WoF.Simulation/Military/Combat/Tactical/Communications/TacticalCommunicationNetwork.cs`

### 9a — Champ `_indexedRemovalRevision`

**Emplacement :** Juste après `private int _indexedDeploymentCount;` (ligne 81).

```csharp
    private long _indexedRemovalRevision;
```

### 9b — Réindexation sur retrait dans `EnsureDeploymentIndexCurrent`

**Emplacement :** Remplacer le début de `EnsureDeploymentIndexCurrent()` (lignes 157–168). Garde le coût $O(1)$ amorti hors extraction et reconstruit intégralement `_deployedBattalions` et `_deployedRegiments` après un retrait.

```csharp
    private void EnsureDeploymentIndexCurrent()
    {
        var deployments = _battle.Deployments;
        if (_indexedRemovalRevision != _battle.RemovalRevision)
        {
            _deployedBattalions.Clear();
            _deployedRegiments.Clear();
            _indexedDeploymentCount = 0;
            _indexedRemovalRevision = _battle.RemovalRevision;
        }
        else if (_indexedDeploymentCount == deployments.Count)
        {
            return;
        }

        // Mise à jour incrémentale O(1) amorti hors retrait ; reconstruction complète après extraction.
        for (int i = _indexedDeploymentCount; i < deployments.Count; i++)
```

---

## Bloc 10 — `src/WoF.Simulation/Military/Combat/Tactical/Communications/TacticalCommandStatusRelay.cs`

**Emplacement :** Dans `Step(long currentMinute)` (ligne 464). Remplacer `if (!_network.IsAvailable(next.Link))` par le contrôle étendu qui écarte proprement tout paquet encore en vol issu d’une division extraite ou d’une compagnie retirée du champ de bataille.

```csharp
            if (!ReferenceEquals(next.Packet.OriginDivision.CurrentEngagement, _battle.Engagement)
                || (next.Packet.SourceCompany is { } sourceCompany && !_battle.ContainsDeployment(sourceCompany))
                || !_network.IsAvailable(next.Link))
```

---

## Bloc 11 — `src/WoF.Simulation/Military/Combat/Tactical/Command/TacticalReactionExecutionState.cs`

**Emplacement :** Juste après `IsMoving(CompanyDeployment company)` (ligne 174), avant `TryOrderAdvance`.

**Invariant critique :** Appeler **avant** `TacticalBattle.RemoveDivisionDeployments` car `SetInTransit(false)` appelle `NotifyDeploymentChanged` (qui exige `ContainsDeployment`).

```csharp
    internal void RemoveCompanies(IReadOnlyList<CompanyDeployment> deployments)
    {
        ArgumentNullException.ThrowIfNull(deployments);

        for (int i = 0; i < deployments.Count; i++)
        {
            var deployment = deployments[i];
            _pending.Remove(deployment);
            if (deployment.IsInTransit)
                deployment.SetInTransit(false);
        }
    }
```

---

## Bloc 12 — `src/WoF.Simulation/Military/Combat/Tactical/Command/TacticalDivisionCommandSystem.cs`

### 12a — Champ `_indexedRemovalRevision`

**Emplacement :** Juste après `private int _indexedDeploymentCount;` (ligne 79).

```csharp
    private long _indexedRemovalRevision;
```

### 12b — Généralisation de `EvaluateHour` (`ProvinceBattle` + `MeetingEngagement`)

**Emplacement :** Remplacer intégralement `EvaluateHour` (lignes 145–305) par le bloc suivant, qui conserve le chemin rapide $O(1)$ et délègue éligibilité et choix/sûreté de sortie aux trois aides ci-dessous.

```csharp
    internal TacticalDivisionCommandPhaseResult EvaluateHour(
        long hour,
        IReadOnlyList<Division>? allDivisions)
    {
        var engagement = _battle.Engagement;
        bool supportedEngagement = engagement.Type == EngagementType.ProvinceBattle
            || engagement.Type == EngagementType.MeetingEngagement;
        if (!engagement.IsActive
            || !supportedEngagement
            || (engagement.Type == EngagementType.ProvinceBattle && engagement.Province is null)
            || allDivisions is null)
        {
            var empty = new TacticalDivisionCommandPhaseResult(
                hour, Array.Empty<TacticalDivisionCommandTransition>());
            LastPhase = empty;
            return empty;
        }

        // Chemin rapide O(1) : aucun rapport livré depuis la dernière évaluation
        // et aucune division en retraite ou en encerclement.
        if (_states.Count == 0 && _lastEvaluatedDeliveredHops == _commandStatus.DeliveredHopCount)
        {
            var empty = new TacticalDivisionCommandPhaseResult(
                hour, Array.Empty<TacticalDivisionCommandTransition>());
            LastPhase = empty;
            return empty;
        }

        _lastEvaluatedDeliveredHops = _commandStatus.DeliveredHopCount;
        EnsureDivisionIndexCurrent();

        HashSet<BattleSector>? occupiedSectors = null;
        List<TacticalDivisionCommandTransition>? transitions = null;

        void Record(Division division, TacticalDivisionCommandTransitionKind kind, Province? destination)
        {
            transitions ??= new List<TacticalDivisionCommandTransition>();
            transitions.Add(new TacticalDivisionCommandTransition(hour, division, kind, destination));
        }

        foreach (var division in engagement.Participants)
        {
            if (!IsDivisionEligible(engagement, division))
            {
                continue;
            }

            if (!_battalionsByDivision.TryGetValue(division, out var battalions)
                || !_unitsByDivision.TryGetValue(division, out var units)
                || battalions.Count == 0
                || units.Count == 0)
            {
                continue;
            }

            bool hasState = _states.TryGetValue(division, out var state);
            if (hasState && state!.Status == TacticalDivisionRetreatStatus.Exited)
                continue;

            if (hasState && state!.Status == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                if (HasTransit(units))
                    continue;

                bool destinationStillSafe = state.ExitDestination is { } dest
                    && IsExitDestinationStillSafe(engagement, division, dest, allDivisions);

                if (destinationStillSafe && AreAllLivingUnitsInExitZone(division, units, state.ExitDestination!))
                {
                    state.Status = TacticalDivisionRetreatStatus.ReadyToExit;
                    Record(division, TacticalDivisionCommandTransitionKind.ReachedExitBorder, state.ExitDestination);
                    continue;
                }

                // Route vers le bord interrompue ou sortie devenue hostile :
                // tenter une autre province voisine sûre, sinon basculer en repli encerclé.
                var failedDestination = state.ExitDestination;
                Record(division, TacticalDivisionCommandTransitionKind.RetreatInterrupted, failedDestination);
                state.ExitDestination = null;

                var alternative = SelectExitProvince(engagement, division, allDivisions);
                if (alternative is not null
                    && !ReferenceEquals(alternative, failedDestination)
                    && TryBeginBorderRetreat(division, units, alternative, hour, ref occupiedSectors, state, Record))
                {
                    continue;
                }

                EnterOrMaintainEncircledFallback(division, units, hour, ref occupiedSectors, state, Record);
                continue;
            }

            if (hasState && state!.Status == TacticalDivisionRetreatStatus.ReadyToExit)
            {
                bool destinationStillSafe = state.ExitDestination is { } dest
                    && IsExitDestinationStillSafe(engagement, division, dest, allDivisions);

                if (destinationStillSafe && AreAllLivingUnitsInExitZone(division, units, state.ExitDestination!))
                    continue;

                state.ExitDestination = null;
                var alternative = SelectExitProvince(engagement, division, allDivisions);
                if (alternative is not null
                    && TryBeginBorderRetreat(division, units, alternative, hour, ref occupiedSectors, state, Record))
                {
                    continue;
                }

                EnterOrMaintainEncircledFallback(division, units, hour, ref occupiedSectors, state, Record);
                continue;
            }

            if (hasState && state!.Status == TacticalDivisionRetreatStatus.EncircledFallback)
            {
                if (HasTransit(units))
                    continue;

                var reopened = SelectExitProvince(engagement, division, allDivisions);
                if (reopened is not null
                    && TryBeginBorderRetreat(division, units, reopened, hour, ref occupiedSectors, state, Record))
                {
                    continue;
                }

                TryRegroupIntoRearSector(division, units, hour, ref occupiedSectors);
                continue;
            }

            // Décision initiale : strictement fondée sur les rapports reçus au QG divisionnaire.
            if (!AllBattalionsReportedWithdrawn(division, battalions))
                continue;

            state ??= GetOrCreateState(division);

            if (HasTransit(units))
            {
                state.WaitingTransitBeforeRetreat = true;
                continue;
            }

            state.WaitingTransitBeforeRetreat = false;

            var exitProvince = SelectExitProvince(engagement, division, allDivisions);

            if (exitProvince is not null
                && TryBeginBorderRetreat(division, units, exitProvince, hour, ref occupiedSectors, state, Record))
            {
                continue;
            }

            EnterOrMaintainEncircledFallback(division, units, hour, ref occupiedSectors, state, Record);
        }

        var result = new TacticalDivisionCommandPhaseResult(
            hour,
            transitions is null
                ? Array.Empty<TacticalDivisionCommandTransition>()
                : Array.AsReadOnly(transitions.ToArray()));

        LastPhase = result;
        return result;
    }
```

### 12c — Aides `MeetingEngagement` et réindexation sur `RemovalRevision`

**Emplacement :** Juste avant `EnsureDivisionIndexCurrent()` (ligne 629 avant saisie), remplacer le début d’`EnsureDivisionIndexCurrent()` et insérer les trois aides :

```csharp
    private static bool IsDivisionEligible(Engagement engagement, Division division)
    {
        if (division.IsBroken
            || division.IsRetreating
            || division.Country is null
            || !ReferenceEquals(division.CurrentEngagement, engagement))
        {
            return false;
        }

        return engagement.Type == EngagementType.ProvinceBattle
            ? ReferenceEquals(division.CurrentProvince, engagement.Province)
            : division.Transit is not null;
    }

    private Province? SelectExitProvince(
        Engagement engagement,
        Division division,
        IReadOnlyList<Division> allDivisions)
    {
        if (engagement.Type == EngagementType.ProvinceBattle)
        {
            return EngagementSystem.SelectSafeExitProvince(
                engagement, division, allDivisions, _diplomacy);
        }

        return division.Transit is { Origin: { } origin }
            && EngagementSystem.IsSafeProvinceForCountry(origin, division.Country!, allDivisions, _diplomacy)
            ? origin
            : null;
    }

    private bool IsExitDestinationStillSafe(
        Engagement engagement,
        Division division,
        Province destination,
        IReadOnlyList<Division> allDivisions)
    {
        if (engagement.Type == EngagementType.ProvinceBattle)
        {
            return engagement.Province is { } origin
                && EngagementSystem.IsSafeExitProvince(
                    origin, destination, division.Country!, allDivisions, _diplomacy);
        }

        return division.Transit is { Origin: { } originProvince }
            && ReferenceEquals(destination, originProvince)
            && EngagementSystem.IsSafeProvinceForCountry(destination, division.Country!, allDivisions, _diplomacy);
    }

    private void EnsureDivisionIndexCurrent()
    {
        var deployments = _battle.Deployments;
        if (_indexedRemovalRevision != _battle.RemovalRevision)
        {
            _battalionsByDivision.Clear();
            _unitsByDivision.Clear();
            _seenBattalionsByDivision.Clear();
            _indexedDeploymentCount = 0;
            _indexedRemovalRevision = _battle.RemovalRevision;
        }
        else if (_indexedDeploymentCount == deployments.Count)
        {
            return;
        }

        for (int i = _indexedDeploymentCount; i < deployments.Count; i++)
```

---

## Bloc 13 — `src/WoF.Simulation/Military/Combat/Tactical/Command/TacticalHourlyCombatOrchestrator.cs`

**Emplacement :** Juste après `GetDivisionRetreatStatus(Division division)` (lignes 212–217), avant `GetDivisionExitDestination`.

**Rôle :** Coordonne le nettoyage tactique atomique d’une division extraite pendant la poursuite du combat : fronts de commandement enregistrés, mouvements en cours (`ReactionExecution.RemoveCompanies` **avant** le retrait de `_battle`), déploiements (`_battle.RemoveDivisionDeployments`), perception bilatérale, signatures et géométrie.

```csharp
    internal void ExtractDivision(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);

        for (int i = _registeredCommandFronts.Count - 1; i >= 0; i--)
        {
            var registered = _registeredCommandFronts[i];
            if (ReferenceEquals(registered.Battalion.ParentDivision, division))
            {
                _lastPublishedByRegistration.Remove(registered.Registration);
                _registeredCommandFronts.RemoveAt(i);
            }
        }

        var currentDeployments = _battle.GetDivisionDeployments(division);
        if (currentDeployments.Count > 0)
            ReactionExecution?.RemoveCompanies(currentDeployments);

        var removed = _battle.RemoveDivisionDeployments(division);
        if (removed.Count == 0)
            return;

        _perception.RemoveCompanies(removed);
        _signatures.RemoveCompanies(removed);
        _geometry.RemoveCompanies(removed);
    }
```

---

## Bloc 14 — `tests/WoF.Simulation.Tests/Combat/Tactical/Command/TacticalDivisionCommandTests.cs`

**Emplacement :** Remplacer la méthode `MultiDivisionBattleAllowsExitOfOutnumberedSideAndHoldsSingleAllyAtBorderUntilAllReady` (lignes 307–388) par le bloc suivant, qui migre le test 2 vs 1 vers l’extraction individuelle et ajoute l’aide `CreateSlowMeetingScenario` ainsi que les trois nouveaux tests `MeetingEngagement`.

```csharp
    [Fact]
    public void MultiDivisionBattleExtractsSingleAllyWhileBattleContinuesAndClosesOnLastExit()
    {
        // Partie A : 1 vs 2 (3 participants après renfort ennemi) -> la division seule peut sortir et clore la bataille.
        var engine1 = new SimulationEngine();
        var s1 = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine1, withRegiment: true);
        var built1 = s1.System.AttachPreparedTacticalBattle(
            Prepare(s1), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var orch1 = OrchestratorOf(s1.System, s1.Battle);

        var enemyReinforcement = EngagementBattleTestScenario.Formation(s1.Province, s1.Blue, menPerCompany: 50, companiesPerBattalion: 1);
        engine1.AddDivision(enemyReinforcement);

        engine1.Tick(); // Admission du renfort ennemi dans la zone arrière de Blue (3 participants).
        Assert.Equal(3, s1.Battle.Participants.Count);

        var firstB1 = s1.First.Battalions[0];
        MoveReserveToFront(built1, firstB1);
        ExhaustBattalionUntilCompleted(engine1, built1.Battle, orch1, firstB1);

        for (int i = 0; i < 6 && s1.Battle.IsActive; i++)
            engine1.Tick();

        Assert.False(s1.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch1.GetDivisionRetreatStatus(s1.First));
        Assert.True(s1.First.IsRetreating);
        Assert.Same(s1.Border, s1.First.Transit!.Destination);
        Assert.Same(s1.Blue, s1.Battle.WinnerCountry);

        // Partie B : 2 vs 1 (renfort ami Red) -> First s'extrait individuellement dès son arrivée au bord
        // tandis qu'Ally et Second poursuivent la bataille sans piste fantôme ni perte d'historique.
        var engine2 = new SimulationEngine();
        var s2 = new EngagementBattleTestScenario(menPerCompany: 100, engine: engine2, withRegiment: true);
        var redRear = new Province(3, "Arriere-Rouge", TerrainType.Plains, s2.Red);
        var redDeep = new Province(4, "Profond-Rouge", TerrainType.Plains, s2.Red);
        s2.Border.ConnectTo(redRear);
        redRear.ConnectTo(redDeep);

        var built2 = s2.System.AttachPreparedTacticalBattle(
            Prepare(s2), new TacticalReactionMovementProfile(metersPerHour: 1_000_000));
        var orch2 = OrchestratorOf(s2.System, s2.Battle);

        var ally = EngagementBattleTestScenario.Formation(s2.Border, s2.Red, menPerCompany: 50, companiesPerBattalion: 1, withRegiment: true);
        engine2.AddDivision(ally);
        Assert.True(ally.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        engine2.Tick(); // Admission d'Ally (2 Red vs 1 Blue = 3 participants).
        Assert.Equal(3, s2.Battle.Participants.Count);

        // Placer Ally en première ligne avec une mission de grand secteur.
        var allyBattalion = ally.Battalions[0];
        var allyUnit = Assert.Single(built2.Battle.GetBattalionDeployments(allyBattalion));
        var allyFrontGrand = built2.InitialZones!.EnteringFrontSectorIds[0];
        var allyFrontCell = built2.Layout.Partition.GetSector(allyFrontGrand).Cells
            .First(cell => built2.Layout.TryGetSector(cell, out var s) && !built2.Battle.Deployments.Any(d => ReferenceEquals(d.Sector, s)));
        Relocate(built2, allyUnit, built2.Layout.GetSector(allyFrontCell));
        allyUnit.ApplyMovementArrival(built2.Layout.GetSector(allyFrontCell), CompanyDeploymentRole.FrontLine);
        built2.Battle.BattalionAssessments.SetPriorityGrandSectors(allyBattalion, built2.Layout, [allyFrontGrand]);

        var firstB2 = s2.First.Battalions[0];
        var firstUnits = built2.Battle.GetBattalionDeployments(firstB2).ToArray();
        var blueUnit = built2.Battle.GetBattalionDeployments(s2.Second.Battalions[0])[0];
        var firstPoint = built2.Map.GetPosition(firstUnits[0])!.Point;
        var bluePoint = built2.Map.GetPosition(blueUnit)!.Point;

        // Créer une piste de perception bilatérale (Blue <-> First) avant l'extraction.
        orch2.Perception.Apply(
            engine2.Clock.CurrentHour,
            new[]
            {
                new TacticalObservationEvent(blueUnit, firstUnits[0], firstPoint, firstUnits[0].Sector.Id),
                new TacticalObservationEvent(firstUnits[0], blueUnit, bluePoint, blueUnit.Sector.Id)
            });
        Assert.NotEmpty(orch2.Perception.GetReports(blueUnit));

        // Injecter un paquet en vol à délai long (240 min) issu de First juste avant son extraction
        // afin de vérifier que CommandStatus.Step l'écarte proprement après retrait du réseau.
        var compNode = orch2.CommandStatus!.Network.ForCompany(firstUnits[0]);
        var batNode = orch2.CommandStatus.Network.ForBattalion(firstB2);
        var existingLinks = orch2.CommandStatus.Network.Outgoing(compNode).ToArray();
        foreach (var lnk in existingLinks)
            orch2.CommandStatus.Network.SetOperational(lnk, false);
        orch2.CommandStatus.Network.AddDirectedLink(compNode, batNode, TacticalCommunicationMedium.FieldTelephone, 240);

        MoveReserveToFront(built2, firstB2);
        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, firstB2);

        // Laisser First recevoir Completed, marcher au bord et s'extraire individuellement pendant le combat.
        // Démarrer un renfort de même taille (4 compagnies) juste avant le tick d'extraction afin qu'il arrive
        // sur le même tick (Deployments.Count inchangé) : RemovalRevision doit déclencher la réindexation.
        var replacement = EngagementBattleTestScenario.Formation(s2.Border, s2.Red, menPerCompany: 50, companiesPerBattalion: 4, withRegiment: true);
        engine2.AddDivision(replacement);
        bool replacementStarted = false;
        for (int i = 0; i < 6 && s2.First.CurrentEngagement is not null; i++)
        {
            if (!replacementStarted
                && orch2.GetDivisionRetreatStatus(s2.First) == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                Assert.True(replacement.TryStartMovement(s2.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
                replacementStarted = true;
            }
            engine2.Tick();
        }
        Assert.True(replacementStarted);
        Assert.Same(s2.Battle, replacement.CurrentEngagement);

        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(s2.First));
        Assert.True(s2.Battle.IsActive);
        Assert.Null(s2.First.CurrentEngagement);
        Assert.True(s2.Battle.WasExtractedBeforeEnd(s2.First));
        Assert.True(s2.First.IsRetreating);
        Assert.False(s2.First.IsBroken);
        Assert.Same(s2.Border, s2.First.Transit!.Destination);

        // Vérifier aussi que l'extraction nettoie les mouvements en cours (_pending) si une compagnie transitait encore.
        var movingEngine = new SimulationEngine();
        var movingTestScenario = new EngagementBattleTestScenario(menPerCompany: 50, engine: movingEngine, withRegiment: true);
        var movingBuilt = movingTestScenario.System.AttachPreparedTacticalBattle(
            Prepare(movingTestScenario), new TacticalReactionMovementProfile(metersPerHour: 100));
        var movingOrch = OrchestratorOf(movingTestScenario.System, movingTestScenario.Battle);
        var movingAlly = EngagementBattleTestScenario.Formation(movingTestScenario.Border, movingTestScenario.Red, menPerCompany: 50, companiesPerBattalion: 1);
        movingEngine.AddDivision(movingAlly);
        Assert.True(movingAlly.TryStartMovement(movingTestScenario.Province, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        movingEngine.Tick();
        var movingReserve = movingBuilt.Battle.GetBattalionDeployments(movingTestScenario.First.Battalions[0])
            .First(d => d.Role == CompanyDeploymentRole.Reserve);
        var neighbourSector = movingBuilt.Battle.Battlefield.GetNeighbors(movingReserve.Sector)[0];
        Assert.True(movingOrch.ReactionExecution!.TryOrderAdvance(
            movingTestScenario.First.Battalions[0], movingReserve, neighbourSector, movingEngine.Clock.CurrentHour));
        Assert.True(movingOrch.ReactionExecution.IsMoving(movingReserve));
        Assert.True(movingTestScenario.System.TryRequestDeparture(
            movingTestScenario.Battle, movingTestScenario.First, movingTestScenario.Border,
            new MovementPlan(DurationHours: 2, FuelPerHour: 0), movingEngine.Divisions));
        movingEngine.Tick();
        Assert.True(movingTestScenario.Battle.IsActive);
        Assert.False(movingOrch.ReactionExecution.IsMoving(movingReserve));
        Assert.Empty(movingOrch.ReactionExecution.PendingMovements);

        // Les déploiements, géométrie, perception, signatures et réseau de First sont proprement retirés.
        Assert.Empty(built2.Battle.GetDivisionDeployments(s2.First));
        Assert.All(firstUnits, u => Assert.False(built2.Battle.ContainsDeployment(u)));
        Assert.All(firstUnits, u => Assert.Null(built2.Map.GetPosition(u)));
        Assert.Empty(orch2.Perception.GetReports(blueUnit));
        Assert.Equal(built2.Battle.Deployments.Count, built2.Signatures.Count);
        Assert.Throws<InvalidOperationException>(() => orch2.CommandStatus.Network.ForBattalion(firstB2));
        Assert.True(built2.Battle.RemovalRevision > 0);

        // Ally et Second poursuivent le combat plusieurs heures pendant que First rentre à Border
        // (suffisamment d'heures pour échoir le paquet de 240 min en vol issu de First).
        for (int i = 0; i < 6 || s2.First.IsRetreating; i++)
        {
            if (i >= 16)
                break;
            engine2.Tick();
            Assert.True(s2.Battle.IsActive);
            Assert.Null(s2.First.CurrentEngagement);
        }

        Assert.True(orch2.CommandStatus.DroppedHopCount > 0);
        Assert.Same(s2.Border, s2.First.CurrentProvince);
        Assert.False(s2.First.IsRetreating);

        // Donner un nouvel ordre de marche en 2 étapes à First (Border -> redRear -> redDeep) avant la clôture finale.
        Assert.True(engine2.TryOrderMoveTo(s2.First, redDeep));
        Assert.True(s2.First.IsInTransit);
        Assert.Same(redRear, s2.First.Transit!.Destination);
        Assert.Same(redDeep, s2.First.NextQueuedDestination);
        Assert.True(s2.First.StopMovement());

        // Maintenant Ally et le renfort Replacement décrochent et clôturent la bataille :
        // First garde intact son nouvel ordre et tous les participants (4) figurent dans le rapport.
        var replBattalion = replacement.Battalions[0];
        var replUnits = built2.Battle.GetBattalionDeployments(replBattalion);
        Assert.Equal(4, replUnits.Count);
        var replFrontGrand = built2.InitialZones!.EnteringFrontSectorIds[0];
        var replFrontCells = built2.Layout.Partition.GetSector(replFrontGrand).Cells
            .Where(cell => built2.Layout.TryGetSector(cell, out var sec) && !built2.Battle.Deployments.Any(d => ReferenceEquals(d.Sector, sec)))
            .Take(4)
            .ToArray();
        for (int idx = 0; idx < replUnits.Count; idx++)
        {
            var sec = built2.Layout.GetSector(replFrontCells[idx]);
            Relocate(built2, replUnits[idx], sec);
            replUnits[idx].ApplyMovementArrival(sec, CompanyDeploymentRole.FrontLine);
        }
        built2.Battle.BattalionAssessments.SetPriorityGrandSectors(replBattalion, built2.Layout, [replFrontGrand]);

        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, replBattalion);
        for (int i = 0; i < 6 && replacement.CurrentEngagement is not null; i++)
            engine2.Tick();
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(replacement));
        Assert.True(s2.Battle.IsActive);

        ExhaustBattalionUntilCompleted(engine2, built2.Battle, orch2, allyBattalion);
        for (int i = 0; i < 6 && s2.Battle.IsActive; i++)
            engine2.Tick();

        Assert.False(s2.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, orch2.GetDivisionRetreatStatus(ally));
        Assert.True(ally.IsRetreating);
        Assert.Same(s2.Border, ally.Transit!.Destination);
        Assert.Same(s2.Blue, s2.Battle.WinnerCountry);

        // La clôture finale ne réinitialise ni la route ni le statut de First (déjà extraite).
        Assert.False(s2.First.IsRetreating);
        Assert.Same(redDeep, s2.First.NextQueuedDestination);
        var finalReport = Assert.Single(s2.System.History.Reports);
        Assert.Equal(4, finalReport.Participants.Count);
    }

    private sealed record SlowMeetingScenario(
        SimulationEngine Engine,
        Country Red,
        Country Blue,
        Province Province,
        Province Border,
        Division First,
        Division Second,
        Engagement Battle,
        EngagementBattleBuildResult Built,
        TacticalHourlyCombatOrchestrator Orchestrator);

    private static SlowMeetingScenario CreateSlowMeetingScenario(
        double metersPerHour = 1_000_000,
        int marchDurationHours = 6)
    {
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var province = new Province(1, "Champ", TerrainType.Plains, blue);
        var border = new Province(2, "Voisine", TerrainType.Plains, red);
        province.ConnectTo(border);

        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(province, new[] { new ProvinceNeighborBorder(border.Id, 90, 1) });
        catalog.SetBorders(border, new[] { new ProvinceNeighborBorder(province.Id, 270, 1) });
        var cache = new ProvinceBattlefieldGridCache(catalog);

        var first = EngagementBattleTestScenario.Formation(border, red, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);
        var second = EngagementBattleTestScenario.Formation(province, blue, true, menPerCompany: 100, companiesPerBattalion: 4, withRegiment: true);

        engine.Diplomacy.DeclareWar(red, blue);
        engine.AddDivision(first);
        engine.AddDivision(second);
        engine.Clock.AdvanceOneHour();

        var march = new MovementPlan(DurationHours: marchDurationHours, FuelPerHour: 0);
        Assert.True(first.TryStartMovement(province, march));
        Assert.True(second.TryStartMovement(border, march));
        for (int h = 0; h < marchDurationHours / 2; h++)
        {
            first.AdvanceOneHour();
            second.AdvanceOneHour();
        }

        engine.Engagements.DetectTransitEngagements(new[] { first, second }, currentHour: 1);
        var battle = Assert.Single(engine.Engagements.ActiveEngagements);
        var field = cache.GetOrGenerate(battle);
        Assert.True(EngagementBattleBuilder.TryBuild(field, battle, out var preparation, out _, engine.Diplomacy));
        var built = engine.Engagements.AttachPreparedTacticalBattle(
            preparation!, new TacticalReactionMovementProfile(metersPerHour: metersPerHour));
        var orchestrator = OrchestratorOf(engine.Engagements, battle);

        return new SlowMeetingScenario(engine, red, blue, province, border, first, second, battle, built, orchestrator);
    }

    [Fact]
    public void MeetingEngagementAutonomousRetreatReturnsToOriginForEnteringAndFacingSides()
    {
        // Cas A : Camp entrant (celui dont Transit.Origin == MeetingBorderNeighbor) replie progressivement
        // sur plusieurs heures vers les cases réelles GetBorderCells(origin.Id), puis inverse son transit sans IsBroken.
        var s1 = CreateSlowMeetingScenario(metersPerHour: 100, marchDurationHours: 6);
        var enteringDivision = Assert.Single(s1.Built.InitialZones!.EnteringDivisions);
        var enteringOpponent = ReferenceEquals(enteringDivision, s1.First) ? s1.Second : s1.First;
        var enteringOrigin = enteringDivision.Transit!.Origin;
        Assert.Same(s1.Battle.MeetingBorderNeighbor, enteringOrigin);

        var enteringBattalion = enteringDivision.Battalions[0];
        MoveReserveToFront(s1.Built, enteringBattalion);
        ExhaustBattalionUntilCompleted(s1.Engine, s1.Built.Battle, s1.Orchestrator, enteringBattalion);

        int marchingHours = 0;
        for (int i = 0; i < 60 && s1.Battle.IsActive; i++)
        {
            s1.Engine.Tick();
            if (s1.Orchestrator.GetDivisionRetreatStatus(enteringDivision) == TacticalDivisionRetreatStatus.RetreatingToBorder)
            {
                marchingHours++;
                Assert.Same(s1.Battle, enteringDivision.CurrentEngagement);
            }
        }

        Assert.True(marchingHours >= 2, $"Expected multi-hour meeting retreat march, observed {marchingHours}h.");
        Assert.False(s1.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, s1.Orchestrator.GetDivisionRetreatStatus(enteringDivision));
        Assert.False(enteringDivision.IsBroken);
        Assert.True(enteringDivision.IsRetreating);
        Assert.NotNull(enteringDivision.Transit);
        Assert.Same(enteringOrigin, enteringDivision.Transit!.Destination);
        Assert.Same(enteringOpponent.Country, s1.Battle.WinnerCountry);
        Assert.Null(enteringOpponent.CurrentEngagement);
        Assert.True(enteringOpponent.IsMoving);

        int returnTicks = 0;
        for (int i = 0; i < 10 && enteringDivision.IsRetreating; i++)
        {
            s1.Engine.Tick();
            returnTicks++;
        }

        Assert.True(returnTicks >= 1);
        Assert.Same(enteringOrigin, enteringDivision.CurrentProvince);
        Assert.False(enteringDivision.IsRetreating);
        Assert.False(enteringDivision.IsBroken);

        // Cas B : Camp faisant face (celui dont Transit.Origin == BattlefieldProvince)
        // replie dans ses grands secteurs arrière puis inverse son transit vers BattlefieldProvince.
        var s2 = CreateSlowMeetingScenario(metersPerHour: 1_000_000, marchDurationHours: 6);
        var facingDivision = Assert.Single(s2.Built.InitialZones!.FacingDivisions);
        var facingOpponent = ReferenceEquals(facingDivision, s2.First) ? s2.Second : s2.First;
        var facingOrigin = facingDivision.Transit!.Origin;
        Assert.Same(s2.Battle.BattlefieldProvince, facingOrigin);

        var facingBattalion = facingDivision.Battalions[0];
        MoveReserveToFront(s2.Built, facingBattalion);
        ExhaustBattalionUntilCompleted(s2.Engine, s2.Built.Battle, s2.Orchestrator, facingBattalion);

        for (int i = 0; i < 12 && s2.Battle.IsActive; i++)
            s2.Engine.Tick();

        Assert.False(s2.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited, s2.Orchestrator.GetDivisionRetreatStatus(facingDivision));
        Assert.False(facingDivision.IsBroken);
        Assert.True(facingDivision.IsRetreating);
        Assert.NotNull(facingDivision.Transit);
        Assert.Same(facingOrigin, facingDivision.Transit!.Destination);
        Assert.Same(facingOpponent.Country, s2.Battle.WinnerCountry);

        for (int i = 0; i < 10 && facingDivision.IsRetreating; i++)
            s2.Engine.Tick();

        Assert.Same(facingOrigin, facingDivision.CurrentProvince);
        Assert.False(facingDivision.IsRetreating);
    }

    [Fact]
    public void MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens()
    {
        var s = CreateSlowMeetingScenario(metersPerHour: 1_000_000, marchDurationHours: 6);

        // Rendre la province d'origine de Red (Border) ennemie : pas de sortie sûre possible.
        s.Border.ChangeController(s.Blue);

        var battalion = s.First.Battalions[0];
        MoveReserveToFront(s.Built, battalion);
        ExhaustBattalionUntilCompleted(s.Engine, s.Built.Battle, s.Orchestrator, battalion);

        for (int i = 0; i < 4; i++)
            s.Engine.Tick();

        Assert.True(s.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            s.Orchestrator.GetDivisionRetreatStatus(s.First));
        Assert.Same(s.Battle, s.First.CurrentEngagement);
        Assert.False(s.First.IsRetreating);

        // Réouverture politique de Border mais occupée par une division hostile -> toujours encerclée.
        s.Border.ChangeController(s.Red);
        var blocker = EngagementBattleTestScenario.Formation(s.Border, s.Blue, menPerCompany: 10, companiesPerBattalion: 1);
        s.Engine.AddDivision(blocker);

        s.Engine.Tick();
        Assert.True(s.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.EncircledFallback,
            s.Orchestrator.GetDivisionRetreatStatus(s.First));

        // Libération physique de Border (le bloqueur sort de Border) -> Red évacue et rentre à Border.
        var blueRear = new Province(3, "Arriere-Bleu", TerrainType.Plains, s.Blue);
        s.Border.ConnectTo(blueRear);
        Assert.True(blocker.TryStartMovement(blueRear, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));

        for (int i = 0; i < 12 && s.Battle.IsActive; i++)
            s.Engine.Tick();

        Assert.False(s.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited,
            s.Orchestrator.GetDivisionRetreatStatus(s.First));
        Assert.True(s.First.IsRetreating);
        Assert.Same(s.Border, s.First.Transit!.Destination);
    }

    [Fact]
    public void MeetingEngagementMultiDivisionExtractsSingleAllyWithoutImmediateReengagement()
    {
        var s = CreateSlowMeetingScenario(metersPerHour: 1_000_000, marchDurationHours: 6);

        // Renfort ami Red sur la même liaison Border -> Province (rejoint le MeetingEngagement à H2).
        var ally = EngagementBattleTestScenario.Formation(s.Border, s.Red, menPerCompany: 50, companiesPerBattalion: 1, withRegiment: true);
        s.Engine.AddDivision(ally);
        Assert.True(ally.TryStartMovement(s.Province, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));

        s.Engine.Tick();
        Assert.Equal(3, s.Battle.Participants.Count);
        Assert.Same(s.Battle, ally.CurrentEngagement);

        // First décroche et s'extrait individuellement de la rencontre pendant qu'Ally et Second combattent.
        var firstBattalion = s.First.Battalions[0];
        MoveReserveToFront(s.Built, firstBattalion);
        ExhaustBattalionUntilCompleted(s.Engine, s.Built.Battle, s.Orchestrator, firstBattalion);

        for (int i = 0; i < 6 && s.First.CurrentEngagement is not null; i++)
            s.Engine.Tick();

        Assert.True(s.Battle.IsActive);
        Assert.Equal(TacticalDivisionRetreatStatus.Exited,
            s.Orchestrator.GetDivisionRetreatStatus(s.First));
        Assert.Null(s.First.CurrentEngagement);
        Assert.True(s.Battle.WasExtractedBeforeEnd(s.First));
        Assert.True(s.First.IsRetreating);
        Assert.Same(s.Border, s.First.Transit!.Destination);
        Assert.Empty(s.Built.Battle.GetDivisionDeployments(s.First));

        // Pendant tout son retour sur la liaison (plusieurs ticks), First ne doit être ni réadmise dans
        // cette rencontre ni réengagée par une division ennemie croisée en sens inverse avant 0,5.
        var passerby = EngagementBattleTestScenario.Formation(s.Border, s.Blue, menPerCompany: 10, companiesPerBattalion: 1);
        s.Engine.AddDivision(passerby);
        Assert.True(passerby.TryStartMovement(s.Province, new MovementPlan(DurationHours: 5, FuelPerHour: 0)));

        int returnTicks = 0;
        for (int i = 0; i < 10 && s.First.IsRetreating; i++)
        {
            s.Engine.Tick();
            returnTicks++;
            Assert.True(s.Battle.IsActive);
            Assert.Null(s.First.CurrentEngagement);
            Assert.Empty(s.Built.Battle.GetDivisionDeployments(s.First));
        }

        Assert.True(returnTicks >= 1);
        Assert.Same(s.Border, s.First.CurrentProvince);
        Assert.False(s.First.IsRetreating);

        // Même si First repart sur la liaison et franchit le point de contact (progress = 0.5) alors que
        // la rencontre est encore active, WasExtractedBeforeEnd évite toute ré-entrée incohérente.
        Assert.True(s.First.TryStartMovement(s.Province, new MovementPlan(DurationHours: 2, FuelPerHour: 0)));
        s.Engine.Tick();
        Assert.True(s.Battle.IsActive);
        Assert.Null(s.First.CurrentEngagement);

        // Mettre First en pause sur sa nouvelle marche, puis clore la rencontre (Ally décroche) :
        // ProcessEndedEngagements ne doit pas reprendre (unpause) une division déjà extraite.
        Assert.True(s.First.StopMovement());
        Assert.False(s.First.IsMoving);

        var allyBattalion = ally.Battalions[0];
        var allyUnit = Assert.Single(s.Built.Battle.GetBattalionDeployments(allyBattalion));
        var allyFrontGrand = s.Built.InitialZones!.EnteringFrontSectorIds[0];
        var allyFrontCell = s.Built.Layout.Partition.GetSector(allyFrontGrand).Cells
            .First(cell => s.Built.Layout.TryGetSector(cell, out var sec) && !s.Built.Battle.Deployments.Any(d => ReferenceEquals(d.Sector, sec)));
        Relocate(s.Built, allyUnit, s.Built.Layout.GetSector(allyFrontCell));
        allyUnit.ApplyMovementArrival(s.Built.Layout.GetSector(allyFrontCell), CompanyDeploymentRole.FrontLine);
        s.Built.Battle.BattalionAssessments.SetPriorityGrandSectors(allyBattalion, s.Built.Layout, [allyFrontGrand]);

        ExhaustBattalionUntilCompleted(s.Engine, s.Built.Battle, s.Orchestrator, allyBattalion);
        for (int i = 0; i < 8 && s.Battle.IsActive; i++)
            s.Engine.Tick();

        Assert.False(s.Battle.IsActive);
        Assert.False(s.First.IsMoving);
    }
```

---

## Bloc 15 — Entrée à ajouter en fin de `Journaux_Dev.md`

*(Note : si vous souhaitez aussi conserver une entrée pour le lot d’hygiène `790b6b0` dans `Journaux_Dev.md`, elle reste disponible via `git show 790b6b0:docs/ITERATION_EN_COURS.md`.)*

```markdown
# COMMIT #
**Piste 1 (1a + 1b) — Retraite autonome sur rencontre en transit et extraction individuelle en bataille multi-divisions**

Jusqu’ici, la retraite divisionnaire autonome de l’Étape 2b était limitée aux batailles de province (`ProvinceBattle`), et une division alliée prête au bord dans un combat multi-divisions devait attendre en `ReadyToExit` que tous ses alliés évacuent simultanément. Cette itération étend la retraite autonome progressive aux rencontres sur liaison (`MeetingEngagement`) et introduit l’extraction individuelle propre d’une division pendant que la bataille tactique se poursuit.

### Règle et modifications

- **Retraite divisionnaire autonome sur `MeetingEngagement` (1a).** `TacticalDivisionCommandSystem.EvaluateHour` accepte désormais `EngagementType.MeetingEngagement` aux côtés de `ProvinceBattle`, en conservant son chemin rapide $O(1)$ lorsqu’aucun rapport n’a été livré et qu’aucune division n’est suivie. Les aides `IsDivisionEligible`, `SelectExitProvince` et `IsExitDestinationStillSafe` généralisent la sélection et le suivi de la sortie : en rencontre sur liaison, la province de sortie est `division.Transit.Origin`, vérifiée par la méthode factorisée `EngagementSystem.IsSafeProvinceForCountry` (contrôle politique et absence de division hostile stationnée). Le camp entrant replie progressivement vers ses cases réelles `GetBorderCells(origin.Id)` et le camp faisant face vers ses grands secteurs arrière (`FacingRearSectorIds`), puis passe en `EncircledFallback` si la province d’origine est ennemie ou occupée (avec évacuation dès réouverture). À l’atteinte de `ReadyToExit`, `EngagementSystem.ApplyValidatedTacticalDepartures` appelle `Division.BeginTacticalReturnToOriginRetreat()`, qui vide `PlannedRoute`, inverse `Transit` et place `RetreatPhase` à `MovingToSafety` sans exiger `IsBroken`, permettant un retour progressif sur la liaison jusqu’à `CompleteRetreat()` ; dans `SimulationEngine.ProcessEndedEngagements`, `ResumeTransitAfterEngagement()` n’est appelé que si `!division.IsRetreating`.
- **Extraction individuelle pendant la poursuite du combat (1b).** `EngagementSystem.CanDepart` et `ApplyValidatedTacticalDepartures` suppriment le verrou de clôture obligatoire (`CountCapableCountries(remaining) <= 1`). Lorsque `battleContinues` reste vrai après un départ validé (autonome ou explicite), la division lance immédiatement sa retraite stratégique, quitte l’engagement (`LeaveEngagement`), est enregistrée dans `Engagement._extractedParticipants` (`MarkExtracted` / `WasExtractedBeforeEnd`, tout en restant dans `Participants` pour le `BattleReport` final) et est purgée du champ de bataille tactique par `TacticalHourlyCombatOrchestrator.ExtractDivision(Division)`. `ExtractDivision` retire les fronts enregistrés, annule les mouvements en cours via `TacticalReactionExecutionState.RemoveCompanies` (avant le retrait de `TacticalBattle`, pour respecter `ContainsDeployment` dans `SetInTransit`), supprime les déploiements via `TacticalBattle.RemoveDivisionDeployments` (qui nettoie `DefensiveState` avant `_byCompany.Remove`, puis incrémente `DeploymentRevision` et `RemovalRevision`), et purge `TacticalPerceptionState.RemoveCompanies` (pistes bilatérales observateur et cible), `TacticalSignatureFrame.RemoveCompanies` et `TacticalGeometryMap.RemoveCompanies` (`Revision++`).
- **Invariants de cohérence après extraction.** `TacticalCommunicationNetwork` et `TacticalDivisionCommandSystem` suivent `_battle.RemovalRevision` afin de reconstruire leurs index incrémentaux après un retrait même si un renfort de même taille arrive le même tick (`Deployments.Count` constant), tout en gardant un coût $O(1)$ amorti hors retrait. `TacticalCommandStatusRelay.Step` écarte proprement (`DroppedHopCount++`) tout paquet encore en vol issu d’une division ayant quitté l’engagement ou d’une compagnie retirée du champ de bataille. Enfin, `EngagementSystem` empêche toute ré-entrée ou réengagement immédiat d’une division en retraite ou déjà extraite (`!division.IsRetreating` dans `DetectProvinceEngagements`, `AddReinforcementsToProvinceEngagement` et `DetectTransitEngagements`, et `WasExtractedBeforeEnd` dans les deux chemins de renforts), tandis que `ResolveEngagementIfPossible` et `SimulationEngine.ProcessEndedEngagements` ignorent les divisions déjà extraites afin de préserver leurs nouveaux ordres ultérieurs.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `MultiDivisionBattleExtractsSingleAllyWhileBattleContinuesAndClosesOnLastExit` *(migré)* | Vérifier en 2 vs 1 l’extraction individuelle d’une division alliée (autonome et via `TryRequestDeparture` avec mouvement tactique actif), le nettoyage complet de la bataille, de la géométrie, de la perception bilatérale, des signatures, du réseau et des paquets en vol (240 min), la réindexation via `RemovalRevision` avec renfort de même taille sur le même tick, la préservation d’un nouvel ordre de marche en 2 étapes à la clôture finale et la conservation des 4 participants dans le `BattleReport`. |
| `MeetingEngagementAutonomousRetreatReturnsToOriginForEnteringAndFacingSides` | Prouver la retraite divisionnaire autonome progressive sur `MeetingEngagement` pour le camp entrant (marche tactique multi-heures vers `GetBorderCells`, puis retour inversé sans `IsBroken`) et pour le camp faisant face (repli arrière puis retour vers `BattlefieldProvince`), tandis que le vainqueur poursuit son transit. |
| `MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens` | Vérifier le basculement en `EncircledFallback` sur `MeetingEngagement` lorsque la province d’origine est contrôlée par l’ennemi ou politiquement amie mais occupée par une division hostile, puis l’évacuation et le retour dès libération physique. |
| `MeetingEngagementMultiDivisionExtractsSingleAllyWithoutImmediateReengagement` | Prouver l’extraction individuelle d’une division alliée en `MeetingEngagement` multi-divisions, l’absence de réengagement par une division ennemie croisée en sens inverse pendant le retour (`!IsRetreating`), le refus de ré-entrée à 0,5 (`WasExtractedBeforeEnd`) et l’absence de reprise involontaire (`StopMovement`) à la clôture finale. |
```

---

## Preuves de vérification des blocs avant saisie (18 décembre 2026)

Exécuté dans une copie isolée extraite de `790b6b0` (`scratch/wof_1ab`), sous Debian WSL, SDK .NET `10.0.401` de `global.json`, restauration offline depuis le cache NuGet local :

- **Build Release initial** (`dotnet build PrototypeWoF.slnx -c Release --no-restore`) : **0 avertissement, 0 erreur**.
- **Tests ciblés** (`FullyQualifiedName~TacticalDivisionCommandTests`) : **8/8 réussis** (0 échec, 0 ignoré, 3 s).
- **Mutations jetables (une passe continue sur les 13 fichiers de production) :** **21/21 compilées, 21/21 détectées, 0 survivante, 0 échec de compilation**.
  - `M01_RequireBrokenOnTacticalReturn` (`Division.cs`) : **DETECTED**
  - `M02_SkipReverseOnTacticalReturn` (`Division.cs`) : **DETECTED**
  - `M03_DisableWasExtractedBeforeEnd` (`Engagement.cs`) : **DETECTED**
  - `M04_RemoveExtractedGuardInProcessEnded` (`SimulationEngine.cs`) : **DETECTED**
  - `M05_SkipRemoveDivisionDeployments` (`TacticalBattle.cs`) : **DETECTED**
  - `M06_SkipRemovalRevisionIncrement` (`TacticalBattle.cs`) : **DETECTED**
  - `M07_SkipGeometryRemoveCompanies` (`TacticalGeometryMap.cs`) : **DETECTED**
  - `M08_SkipPerceptionRemoveTargetTracks` (`TacticalPerceptionState.cs`) : **DETECTED**
  - `M09_SkipSignatureRemoveCompanies` (`TacticalSignatureFrame.cs`) : **DETECTED**
  - `M10_SkipNetworkRemovalRevisionRebuild` (`TacticalCommunicationNetwork.cs`) : **DETECTED**
  - `M11_SkipDropExtractedPacketsInStep` (`TacticalCommandStatusRelay.cs`) : **DETECTED**
  - `M12_SkipReactionRemoveCompanies` (`TacticalReactionExecutionState.cs`) : **DETECTED**
  - `M13_RejectMeetingInDivisionCommander` (`TacticalDivisionCommandSystem.cs`) : **DETECTED**
  - `M14_SkipOriginSafetyCheckInMeeting` (`TacticalDivisionCommandSystem.cs`) : **DETECTED**
  - `M15_SkipDivisionIndexRebuildOnRemoval` (`TacticalDivisionCommandSystem.cs`) : **DETECTED**
  - `M16_SkipExtractDivisionBody` (`TacticalHourlyCombatOrchestrator.cs`) : **DETECTED**
  - `M17_RestoreClosingGateInApplyDepartures` (`EngagementSystem.cs`) : **DETECTED**
  - `M18_SkipMeetingBranchInApplyDepartures` (`EngagementSystem.cs`) : **DETECTED**
  - `M19_RemoveIsRetreatingInDetectTransit` (`EngagementSystem.cs`) : **DETECTED**
  - `M20_RemoveWasExtractedInAddMeetingReinforcement` (`EngagementSystem.cs`) : **DETECTED**
  - `M21_RemoveCurrentEngagementGuardInResolve` (`EngagementSystem.cs`) : **DETECTED**
- **Build Release après restauration propre :** **0 avertissement, 0 erreur**.
- **Suite complète de la solution** (`dotnet test PrototypeWoF.slnx -c Release --no-build`) : **1 245/1 245 réussis**, 0 échec, 0 ignoré (17 s).
- **Non vérifié :** rendu natif Windows / Avalonia, suites d’encerclement (tenue prolongée, percée, reddition), plusieurs engagements simultanés dans une même province, raccordement automatique des batailles tactiques à `SimulationEngine.Tick()`.
