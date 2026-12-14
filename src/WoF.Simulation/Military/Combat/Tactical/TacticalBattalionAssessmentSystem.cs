
using WoF.Simulation.Military.Organization;

namespace WoF.Simulation.Military.Combat.Tactical;

internal enum TacticalBattalionMissionStatus
{
    Unassigned,
    Capable,
    AtRisk,
    UnableToHold
}

/// <summary>
/// Dérive les capacités du bataillon à partir de ses compagnies,
/// sans recalculer leurs pertes.
/// </summary>
internal sealed record TacticalBattalionAssessment(
    Battalion Battalion,
    int CompanyCount,
    int AuthorizedPersonnel,
    int AvailablePersonnel,
    double Cohesion,
    double CombatReadiness,
    BattleSector? PrioritySector,
    double? PrioritySectorReadiness,
    TacticalBattalionMissionStatus MissionStatus)
{
    internal IReadOnlyList<int> PriorityGrandSectorIds { get; init; } = Array.Empty<int>();
}

/// <summary>
/// Derive les capacites du bataillon a partir de ses
/// compagnies deployees, sans recalculer leurs pertes.
/// </summary>
internal sealed class TacticalBattalionAssessmentSystem
{
    private readonly TacticalBattle _battle;

    private sealed class PriorityMission
    {
        internal BattleSector Anchor { get; }
        internal IReadOnlyList<int> GrandSectorIds { get; }
        private readonly HashSet<BattleSector>? _zoneSectors;

        internal PriorityMission(
            BattleSector anchor,
            IReadOnlyList<int> grandSectorIds,
            HashSet<BattleSector>? zoneSectors)
        {
            Anchor = anchor;
            GrandSectorIds = grandSectorIds;
            _zoneSectors = zoneSectors;
        }

        internal bool IsSingleSector => _zoneSectors is null;

        internal bool Contains(BattleSector sector) =>
            _zoneSectors is null
                ? ReferenceEquals(sector, Anchor)
                : _zoneSectors.Contains(sector);
    }

    private readonly Dictionary<Battalion, PriorityMission>
        _priorities = new(ReferenceEqualityComparer.Instance);

    internal TacticalBattalionAssessmentSystem(
        TacticalBattle battle)
    {
        _battle = battle
            ?? throw new ArgumentNullException(nameof(battle));
    }

    /// <summary>
    /// Configure le secteur que le bataillon doit tenir.
    /// Ce choix pourra venir du commandement tactique.
    /// </summary>
    internal void SetPrioritySector(
        Battalion battalion,
        BattleSector sector)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(sector);

        if (!_battle.Engagement.IsActive)
            throw new InvalidOperationException(
                "Cannot assign a mission to an ended battle.");

        if (!_battle.Battlefield.ContainsSector(sector))
            throw new InvalidOperationException(
                "Priority sector is outside this battlefield.");

        if (_battle.GetBattalionDeployments(battalion).Count == 0)
            throw new InvalidOperationException(
                "Battalion has no deployment in this battle.");

        _priorities[battalion] = new PriorityMission(
            sector, Array.Empty<int>(), zoneSectors: null);
    }

    /// <summary>
    /// Configure les grands secteurs qu'un bataillon doit tenir.
    /// Toutes ses compagnies de première ligne dans ces grands secteurs
    /// contribuent à la capacité de sa mission.
    /// </summary>
    internal void SetPriorityGrandSectors(
        Battalion battalion,
        ProvinceBattlefieldLayout layout,
        IReadOnlyList<int> grandSectorIds,
        BattleSector? anchorSector = null)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(grandSectorIds);

        if (!_battle.Engagement.IsActive)
            throw new InvalidOperationException(
                "Cannot assign a mission to an ended battle.");

        if (!ReferenceEquals(layout.Battlefield, _battle.Battlefield))
            throw new InvalidOperationException(
                "Layout does not belong to this battlefield.");

        var deployments = _battle.GetBattalionDeployments(battalion);
        if (deployments.Count == 0)
            throw new InvalidOperationException(
                "Battalion has no deployment in this battle.");

        if (grandSectorIds.Count == 0)
            throw new ArgumentException(
                "Priority grand sectors cannot be empty.",
                nameof(grandSectorIds));

        var sortedIds = new SortedSet<int>();
        var zoneSectors = new HashSet<BattleSector>(ReferenceEqualityComparer.Instance);

        foreach (int id in grandSectorIds)
        {
            if (!layout.Partition.ContainsSectorId(id))
                throw new InvalidOperationException(
                    "Priority grand sector is outside this battlefield.");

            bool hasBattlefieldCell = false;
            foreach (int cell in layout.Partition.GetSector(id).Cells)
            {
                if (layout.TryGetSector(cell, out var sector))
                {
                    zoneSectors.Add(sector);
                    hasBattlefieldCell = true;
                }
            }

            if (!hasBattlefieldCell)
                throw new InvalidOperationException(
                    "Priority grand sector is outside this battlefield.");

            sortedIds.Add(id);
        }

        BattleSector anchor;
        if (anchorSector is not null)
        {
            if (!_battle.Battlefield.ContainsSector(anchorSector)
                || !zoneSectors.Contains(anchorSector))
            {
                throw new InvalidOperationException(
                    "Anchor sector is outside the priority grand sectors.");
            }

            anchor = anchorSector;
        }
        else
        {
            var frontInZone = deployments.FirstOrDefault(d =>
                d.Role == CompanyDeploymentRole.FrontLine
                && zoneSectors.Contains(d.Sector));

            anchor = frontInZone?.Sector
                ?? layout.CellIndices
                    .Select(layout.GetSector)
                    .First(zoneSectors.Contains);
        }

        _priorities[battalion] = new PriorityMission(
            anchor, Array.AsReadOnly(sortedIds.ToArray()), zoneSectors);
    }

    internal bool IsInPriorityMission(Battalion battalion, BattleSector sector)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(sector);

        return _priorities.TryGetValue(battalion, out var mission)
            && mission.Contains(sector);
    }

    // La prochaine évaluation ne réclamera plus de réserve pour un front abandonné.
    internal void ClearPrioritySector(Battalion battalion)
    {
        if (!_battle.Engagement.IsActive || _battle.GetBattalionDeployments(battalion).Count == 0)
            throw new InvalidOperationException("No active deployment for this battalion.");

        _priorities.Remove(battalion);
    }
    /// <summary>
    /// Recalcule l'etat du bataillon au moment de l'appel.
    /// Aucun cache de cohesion ou de ressources.
    /// </summary>
    internal TacticalBattalionAssessment Evaluate(
        Battalion battalion,
        TacticalBattalionAssessmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(profile);

        var deployments =
            _battle.GetBattalionDeployments(battalion);

        if (deployments.Count == 0)
            throw new InvalidOperationException(
                "Battalion has no tactical deployment.");

        var byCompany = new Dictionary<
            Company,
            CompanyDeployment>(
                ReferenceEqualityComparer.Instance);

        foreach (var deployment in deployments)
        {
            if (!_battle.ContainsDeployment(deployment)
                || !ReferenceEquals(
                    deployment.Company.ParentBattalion,
                    battalion)
                || !byCompany.TryAdd(
                    deployment.Company, deployment))
            {
                throw new InvalidOperationException(
                    "Invalid battalion deployment.");
            }
        }

        _priorities.TryGetValue(
            battalion, out var mission);
        BattleSector? priority = mission?.Anchor;

        double totalWeight = 0;
        double cohesionWeighted = 0;
        double readinessWeighted = 0;

        double priorityWeight = 0;
        double priorityReadinessWeighted = 0;

        foreach (var company in battalion.Companies)
        {
            var pool = company.Composition?.Manpower;
            if (!byCompany.TryGetValue(company, out var deployment))
            {
                if (pool is { Current: > 0 })
                    throw new InvalidOperationException(
                        "Battalion is only partially deployed.");

                // Une compagnie vide conserve sa cohésion et son poids de réserve.
                // Sa capacité est nulle et elle ne contribue à aucun secteur.
                double reserveWeight = (pool?.Authorized ?? 0) * profile.ReserveWeight;
                totalWeight += reserveWeight;
                cohesionWeighted += reserveWeight * company.Cohesion;
                continue;
            }

            if (pool is null)
                throw new InvalidOperationException(
                    "Company has no manpower composition.");

            double cohesion = _battle.Cohesion.Get(deployment);

            double availability = pool.Authorized == 0
                ? 0.0
                : (double)pool.Current / pool.Authorized;

            double companyReadiness =
                deployment.IsInTransit
                ? 0.0
                : cohesion * availability;

            double roleWeight = deployment.Role switch
            {
                CompanyDeploymentRole.FrontLine =>
                    profile.FrontLineWeight,

                CompanyDeploymentRole.Support =>
                    profile.SupportWeight,

                CompanyDeploymentRole.Reserve =>
                    profile.ReserveWeight,

                _ => throw new InvalidOperationException(
                    "Unknown company deployment role.")
            };

            bool holdsPriority =
                mission is not null
                && mission.Contains(deployment.Sector)
                && deployment.Role
                    == CompanyDeploymentRole.FrontLine
                && !deployment.IsInTransit;

            double weight =
                pool.Authorized * roleWeight
                * (holdsPriority
                    ? profile.PriorityFrontMultiplier
                    : 1.0);

            totalWeight += weight;
            cohesionWeighted += weight * cohesion;
            readinessWeighted += weight * companyReadiness;

            if (holdsPriority)
            {
                // Utiliser les effectifs autorises
                // pour ne pas faire disparaitre
                // les compagnies detruites du bilan.
                priorityWeight += pool.Authorized;

                priorityReadinessWeighted +=
                    pool.Authorized * companyReadiness;
            }
        }

        double battalionCohesion = totalWeight > 0
            ? cohesionWeighted / totalWeight
            : 0.0;

        double combatReadiness = totalWeight > 0
            ? readinessWeighted / totalWeight
            : 0.0;

        double? priorityReadiness = priority is null
            ? null
            : priorityWeight > 0
                ? priorityReadinessWeighted / priorityWeight
                : 0.0;

        TacticalBattalionMissionStatus status;

        if (priorityReadiness is null)
        {
            status = TacticalBattalionMissionStatus.Unassigned;
        }
        else if (priorityReadiness.Value
            >= profile.HoldThreshold)
        {
            status = TacticalBattalionMissionStatus.Capable;
        }
        else if (priorityReadiness.Value
            >= profile.RiskThreshold)
        {
            status = TacticalBattalionMissionStatus.AtRisk;
        }
        else
        {
            status = TacticalBattalionMissionStatus.UnableToHold;
        }

        var personnel = battalion.GetResourceTotals().Personnel;

        return new TacticalBattalionAssessment(
            Battalion: battalion,
            CompanyCount: battalion.Companies.Count,
            AuthorizedPersonnel: personnel.Authorized,
            AvailablePersonnel: personnel.Available,
            Cohesion: Math.Clamp(battalionCohesion, 0, 100),
            CombatReadiness: Math.Clamp(combatReadiness, 0, 100),
            PrioritySector: priority,
            PrioritySectorReadiness: priorityReadiness,
            MissionStatus: status)
        {
            PriorityGrandSectorIds = mission?.GrandSectorIds ?? Array.Empty<int>()
        };
    }

    /// <summary>
    /// Evalue une fois chaque bataillon represente
    /// dans cette bataille.
    ///
    /// Les bataillons totalement absents du champ
    /// tactique ne sont pas evalues ici.
    /// </summary>
    internal IReadOnlyList<TacticalBattalionAssessment>
        EvaluateAll(TacticalBattalionAssessmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var seen = new HashSet<Battalion>(
            ReferenceEqualityComparer.Instance);

        var results = new List<TacticalBattalionAssessment>();

        foreach (var deployment in _battle.Deployments)
        {
            var battalion = deployment.Company.ParentBattalion
                ?? throw new InvalidOperationException(
                    "Deployment has no parent battalion.");

            if (!seen.Add(battalion))
                continue;

            results.Add(Evaluate(battalion, profile));
        }

        return Array.AsReadOnly(results.ToArray());
    }



    /// <summary>
    /// Evalue chaque secteur concerne par un bataillon :
    /// secteurs de deploiement et secteur prioritaire.
    ///
    /// Aucun resultat n'est conserve dans Battalion.
    /// Aucune ressource n'est modifiee.
    /// </summary>
    internal IReadOnlyList<TacticalBattalionSectorAssessment>
        EvaluateSectors(
            Battalion battalion,
            TacticalBattalionAssessmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        ArgumentNullException.ThrowIfNull(profile);

        // Reutiliser les validations de couverture
        // complete deja presentes dans Evaluate().
        var battalionAssessment = Evaluate(battalion, profile);
        var deployments =
            _battle.GetBattalionDeployments(battalion);

        _priorities.TryGetValue(
            battalion,
            out var mission);
        BattleSector? priority = mission?.Anchor;

        var relevant = new HashSet<BattleSector>(
            ReferenceEqualityComparer.Instance);

        foreach (var deployment in deployments)
            relevant.Add(deployment.Sector);

        if (priority is not null)
            relevant.Add(priority);

        var reports =
            new List<TacticalBattalionSectorAssessment>();

        // L'ordre de sortie suit celui du champ tactique.
        foreach (var sector in _battle.Battlefield.Sectors)
        {
            if (!relevant.Contains(sector))
                continue;

            int assignedFront = 0;
            int stationaryFront = 0;
            int authorizedFront = 0;
            int availableFront = 0;
            int support = 0;
            int reserve = 0;

            double readinessNumerator = 0;

            foreach (var deployment in deployments)
            {
                if (!ReferenceEquals(
                    deployment.Sector, sector))
                {
                    continue;
                }

                switch (deployment.Role)
                {
                    case CompanyDeploymentRole.Support:
                        support++;
                        break;

                    case CompanyDeploymentRole.Reserve:
                        reserve++;
                        break;

                    case CompanyDeploymentRole.FrontLine:
                    {
                        assignedFront++;

                        // Une compagnie en transit n'occupe
                        // pas encore physiquement le secteur.
                        if (deployment.IsInTransit)
                            break;

                        stationaryFront++;

                        var pool =
                            deployment.Company.Composition!
                                .Manpower;

                        authorizedFront = checked(
                            authorizedFront + pool.Authorized);

                        availableFront = checked(
                            availableFront + pool.Current);

                        // Meme definition que celle utilisee
                        // pour la tenue du secteur prioritaire :
                        // cohesion * proportion disponible,
                        // ponderee par les effectifs autorises.
                        readinessNumerator +=
                            pool.Current
                            * _battle.Cohesion.Get(deployment);

                        break;
                    }

                    default:
                        throw new InvalidOperationException(
                            "Unknown deployment role.");
                }
            }

            double readiness = authorizedFront > 0
                ? Math.Clamp(
                    readinessNumerator / authorizedFront,
                    0.0,
                    100.0)
                : 0.0;

            TacticalBattalionSectorStatus status;

            if (mission is { IsSingleSector: true }
                && ReferenceEquals(sector, priority))
                readiness = battalionAssessment.PrioritySectorReadiness!.Value;

            if (stationaryFront == 0)
            {
                status = TacticalBattalionSectorStatus.Uncovered;
            }
            else if (availableFront == 0)
            {
                status = TacticalBattalionSectorStatus.UnableToHold;
            }
            else if (readiness >= profile.HoldThreshold)
            {
                status = TacticalBattalionSectorStatus.Capable;
            }
            else if (readiness >= profile.RiskThreshold)
            {
                status = TacticalBattalionSectorStatus.AtRisk;
            }
            else
            {
                status = TacticalBattalionSectorStatus.UnableToHold;
            }


            reports.Add(
                new TacticalBattalionSectorAssessment(
                    Battalion: battalion,
                    Sector: sector,
                    IsPrioritySector: mission?.Contains(sector) ?? false,
                    FrontLineAssignments: assignedFront,
                    StationaryFrontLineCompanies:
                        stationaryFront,
                    AuthorizedFrontLinePersonnel:
                        authorizedFront,
                    AvailableFrontLinePersonnel:
                        availableFront,
                    SupportAssignments: support,
                    ReserveAssignments: reserve,
                    FrontLineReadiness: readiness,
                    Status: status));
        }

        return Array.AsReadOnly(reports.ToArray());
    }

    /// <summary>
    /// Retourne les rapports sectoriels de tous les
    /// bataillons representes dans la bataille.
    /// </summary>
    /// 
    internal IReadOnlyList<TacticalBattalionSectorAssessment>
        EvaluateAllSectors(
            TacticalBattalionAssessmentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var seen = new HashSet<Battalion>(
            ReferenceEqualityComparer.Instance);

        var reports =
            new List<TacticalBattalionSectorAssessment>();

        foreach (var deployment in _battle.Deployments)
        {
            var battalion =
                deployment.Company.ParentBattalion
                ?? throw new InvalidOperationException(
                    "Deployment has no parent battalion.");

            if (!seen.Add(battalion))
                continue;

            reports.AddRange(
                EvaluateSectors(battalion, profile));
        }

        return Array.AsReadOnly(reports.ToArray());
    }

}
