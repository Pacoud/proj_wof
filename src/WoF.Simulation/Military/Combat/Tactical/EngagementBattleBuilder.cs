using System.Diagnostics.CodeAnalysis;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;

namespace WoF.Simulation.Military.Combat.Tactical;

/// <summary>État propre à une construction. Le layout conserve la grille de province partagée.</summary>
public sealed record EngagementBattleBuildResult(
    TacticalBattle Battle,
    ProvinceBattlefieldLayout Layout,
    TacticalGeometryMap Map,
    TacticalSignatureFrame Signatures)
{
    internal EngagementDeploymentZones? InitialZones { get; init; }
}

/// <summary>Motif d'un refus de placement d'un renfort dans une bataille existante.</summary>
internal enum EngagementReinforcementRefusal
{
    None,
    LegacyResources,
    NoCompanies,
    ParticipantWithoutSide,
    NotEnoughRearPositions,
    NotEnoughEntryPositions,
}

/// <summary>Prépare le déploiement de tous les participants à partir d'une grille déjà obtenue.</summary>
public static class EngagementBattleBuilder
{
    // Réglages provisoires repris du benchmark de densité, pas de données historiques.
    // Le minimum d'un exposé à la construction étend la règle aux très petits effectifs.
    private const int InitialSheltered = 0;

    public static bool TryBuild(
        ProvinceBattlefieldGrid field,
        Engagement engagement,
        [NotNullWhen(true)] out EngagementBattlePreparation? preparation,
        out EngagementBattleRefusal refusal,
        DiplomacySystem? diplomacy = null)
    {
        ArgumentNullException.ThrowIfNull(engagement);
        ArgumentNullException.ThrowIfNull(field);
        preparation = null;

        // Préconditions de TacticalBattle et DeployCompany. Un engagement terminé ou une
        // appartenance incohérente signale un appel invalide du moteur.
        if (!engagement.IsActive)
            throw new InvalidOperationException("Cannot prepare an ended engagement.");

        if (engagement.Participants.Any(d => !ReferenceEquals(d.CurrentEngagement, engagement)))
            throw new InvalidOperationException("A participant belongs to another engagement.");

        // Le calcul de 3c vérifie aussi l'identité de la province. Ses refus gardent leur sens.
        if (!EngagementDeploymentZones.TryCompute(
            field, engagement, out var zones, out var zoneRefusal, diplomacy: diplomacy))
        {
            refusal = zoneRefusal switch
            {
                DeploymentZoneRefusal.MissingSide => EngagementBattleRefusal.MissingSide,
                DeploymentZoneRefusal.NoEntryBorder => EngagementBattleRefusal.NoEntryBorder,
                DeploymentZoneRefusal.BattlefieldTooShallow => EngagementBattleRefusal.BattlefieldTooShallow,
                DeploymentZoneRefusal.ParticipantWithoutSide => EngagementBattleRefusal.ParticipantWithoutSide,
                _ => throw new InvalidOperationException($"Unexpected zone refusal: {zoneRefusal}."),
            };
            return false;
        }

        // Vérification division par division, avant toute construction de bataille.
        foreach (var division in engagement.Participants)
        {
            if (division.ResourceMode != DivisionResourceMode.Hierarchical)
            {
                refusal = EngagementBattleRefusal.LegacyResources;
                return false;
            }

            if (!division.Battalions.SelectMany(b => b.Companies).Any(IsDeployable))
            {
                refusal = EngagementBattleRefusal.NoCompanies;
                return false;
            }
        }

        // Conserver le rôle, la case et l'ordre calculés en 3d. La place d'une compagnie
        // vide reste inoccupée ; personne ne change de rôle à cette étape.
        var plan = EngagementDeploymentPlan.Compute(zones!, engagement);
        var placement = EngagementCompanyPlacement.Compute(plan);
        preparation = new EngagementBattlePreparation(engagement, zones!,
            placement.Companies.Where(p => IsDeployable(p.Company)));
        refusal = EngagementBattleRefusal.None;
        return true;
    }

       /// <summary>Construit une bataille indépendante avec les décisions figées en 3e.1a.</summary>
    public static EngagementBattleBuildResult BuildPrepared(EngagementBattlePreparation preparation)
    {
        ArgumentNullException.ThrowIfNull(preparation);
        // Les opérations tactiques sont séquentielles. Vérifier toute la préparation
        // avant de créer le premier secteur ou de déployer la première compagnie.
        preparation.EnsureCurrent();
        var field = preparation.Field;
        var layout = TacticalBattlefieldBuilder.Build(field.Grid, field.Partition, preparation.BattlefieldSectorIds);
        var battle = new TacticalBattle(preparation.Engagement, layout.Battlefield);
        var map = new TacticalGeometryMap(battle);
        layout.DefineGeometry(map);
        var signatures = new TacticalSignatureFrame(battle);

        var built = new EngagementBattleBuildResult(battle, layout, map, signatures)
        {
            InitialZones = preparation.Zones,
        };

        foreach (var placement in preparation.Companies)
            PlacePreparedCompany(built, placement);

        return built;
    }

        /// <summary>
    /// Attribue à chaque bataillon de première ligne la mission sur ses grands secteurs réels.
    /// Les bataillons sans compagnie de première ligne restent sans mission (réserve).
    /// Tout est validé avant la première écriture.
    /// </summary>
    internal static void AssignInitialBattalionMissions(EngagementBattleBuildResult built)
    {
        ArgumentNullException.ThrowIfNull(built);

        var battle = built.Battle;
        var layout = built.Layout;

        if (!battle.Engagement.IsActive)
            throw new InvalidOperationException("Cannot assign missions to an ended battle.");

        if (!ReferenceEquals(battle.Battlefield, layout.Battlefield))
            throw new InvalidOperationException("Layout does not belong to this tactical battle.");

        var planned = new List<(Battalion Battalion, int[] GrandSectorIds, BattleSector Anchor)>();
        var seen = new HashSet<Battalion>(ReferenceEqualityComparer.Instance);

        foreach (var deployment in battle.Deployments)
        {
            var battalion = deployment.Company.ParentBattalion
                ?? throw new InvalidOperationException("Deployment has no parent battalion.");

            if (!seen.Add(battalion))
                continue;

            var units = battle.GetBattalionDeployments(battalion);
            BattleSector? anchor = null;
            var grandSectors = new SortedSet<int>();

            foreach (var unit in units)
            {
                if (unit.Role != CompanyDeploymentRole.FrontLine)
                    continue;

                anchor ??= unit.Sector;
                int cell = layout.GetCellIndex(unit.Sector);
                grandSectors.Add(layout.Partition.GetSectorOfCell(cell).Id);
            }

            if (anchor is not null)
                planned.Add((battalion, grandSectors.ToArray(), anchor));
        }

        foreach (var (battalion, grandSectorIds, anchor) in planned)
        {
            battle.BattalionAssessments.SetPriorityGrandSectors(
                battalion, layout, grandSectorIds, anchor);
        }
    }

    /// <summary>Installe le placement individuel d'une compagnie appartenant à l'engagement.</summary>
    internal static void PlacePreparedCompany(EngagementBattleBuildResult built, CompanyPlacement placement)
    {
        var battle = built.Battle;
        var deployment = battle.DeployCompany(placement.Company, built.Layout.GetSector(placement.Cell), placement.Role);
        built.Map.PlaceCompany(deployment, placement.Point, placement.FacingDegrees, placement.FrontageMeters);
        built.Signatures.Set(deployment, new(TacticalActivity.Stationary, TacticalConcealment.None));

        // La préparation retient les effectifs positifs, réserves comprises.
        int current = placement.Company.Composition!.Manpower.Current;
        int exposed = TacticalPersonnelExposure.CalculateTargetExposed(current);
        battle.PersonnelExposure.Set(deployment, new TacticalPersonnelExposure(
            exposed, InitialSheltered, current - exposed - InitialSheltered, placement.FrontageMeters));
    }

    /// <summary>Prépare le placement entier d'un renfort dans le champ déjà construit.</summary>
    internal static bool TryPrepareReinforcement(
        EngagementBattleBuildResult built,
        Division division,
        DiplomacySystem diplomacy,
        [NotNullWhen(true)] out IReadOnlyList<CompanyPlacement>? placements,
        out EngagementReinforcementRefusal refusal,
        Province? arrivalOrigin = null)
    {
        ArgumentNullException.ThrowIfNull(built);
        ArgumentNullException.ThrowIfNull(division);
        ArgumentNullException.ThrowIfNull(diplomacy);

        var engagement = built.Battle.Engagement;
        var layout = built.Layout;
        var zones = built.InitialZones;
        if (!engagement.IsActive
            || zones is null
            || !ReferenceEquals(zones.Field.Province, engagement.BattlefieldProvince)
            || !ReferenceEquals(zones.Field.Grid, layout.Grid)
            || !ReferenceEquals(zones.Field.Partition, layout.Partition)
            || !ReferenceEquals(built.Battle.Battlefield, layout.Battlefield)
            || !ReferenceEquals(built.Map.Battle, built.Battle)
            || !ReferenceEquals(built.Signatures.Battle, built.Battle)
            || built.Map.Terrain is not { HasSectorMap: true } terrain
            || !ReferenceEquals(terrain.Grid, layout.Grid)
            || layout.CellIndices.Count != layout.Battlefield.Sectors.Count)
        {
            throw new InvalidOperationException("Reinforcement requires an active battle and its original placement context.");
        }

        if (division.IsEngaged || division.IsBroken
            || engagement.Participants.Any(participant => ReferenceEquals(participant, division)))
        {
            throw new InvalidOperationException("Reinforcement requires a division free to join the engagement.");
        }

        DeploymentSide? approach = null;
        if (engagement.Type == EngagementType.MeetingEngagement)
        {
            var transit = division.Transit;
            if (transit is null
                || !((ReferenceEquals(transit.Origin, engagement.ConnectionA)
                      && ReferenceEquals(transit.Destination, engagement.ConnectionB))
                     || (ReferenceEquals(transit.Origin, engagement.ConnectionB)
                         && ReferenceEquals(transit.Destination, engagement.ConnectionA))))
            {
                throw new InvalidOperationException("Reinforcement must be travelling on the meeting connection.");
            }

            approach = ReferenceEquals(transit.Origin, engagement.MeetingBorderNeighbor)
                ? DeploymentSide.Entering
                : DeploymentSide.Facing;
        }
        else if (!ReferenceEquals(division.CurrentProvince, engagement.Province))
        {
            throw new InvalidOperationException("Reinforcement must be in the engagement province.");
        }

        placements = null;
        if (division.ResourceMode != DivisionResourceMode.Hierarchical)
        {
            refusal = EngagementReinforcementRefusal.LegacyResources;
            return false;
        }

        var companies = division.Battalions.SelectMany(battalion => battalion.Companies
            .Where(IsDeployable)
            .Select(company => (Battalion: battalion, Company: company))).ToArray();
        if (companies.Length == 0)
        {
            refusal = EngagementReinforcementRefusal.NoCompanies;
            return false;
        }

        var side = GetReinforcementSide(zones, division, diplomacy, approach);
        if (side is null)
        {
            refusal = EngagementReinforcementRefusal.ParticipantWithoutSide;
            return false;
        }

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

        var oppositeFront = (entering ? zones.FacingFrontSectorIds : zones.EnteringFrontSectorIds).ToHashSet();
        var targets = layout.CellIndices
            .Where(cell => oppositeFront.Contains(layout.Partition.GetSectorOfCell(cell).Id))
            .Select(cell => (layout.Grid.GetCenterXMeters(cell), layout.Grid.GetCenterYMeters(cell)))
            .ToArray();

        var planned = new CompanyPlacement[companies.Length];
        for (int i = 0; i < companies.Length; i++)
        {
            var (battalion, company) = companies[i];
            var (cell, grandSectorId, point) = slots[i];
            double facing = EngagementCompanyPlacement.FaceNearest(point.XMeters, point.YMeters, targets, 0);
            planned[i] = new CompanyPlacement(company, battalion, CompanyDeploymentRole.Reserve,
                grandSectorId, cell, point, facing, CompanyPlacementOptions.DefaultCompanyFrontageMeters);
        }

        placements = Array.AsReadOnly(planned);
        refusal = EngagementReinforcementRefusal.None;
        return true;
    }

    private static DeploymentSide? GetReinforcementSide(
        EngagementDeploymentZones zones, Division division, DiplomacySystem diplomacy, DeploymentSide? approach)
    {
        var country = division.Country;
        if (country is null)
            return null;

        bool BelongsTo(IReadOnlyList<Division> camp) => camp.Any(member => member.Country?.Id == country.Id);
        bool AtWarWith(IReadOnlyList<Division> camp) =>
            camp.Any(member => member.Country is { } other && diplomacy.AreAtWar(country, other));

        if (approach is null)
        {
            bool belongsToEntering = BelongsTo(zones.EnteringDivisions);
            bool belongsToFacing = BelongsTo(zones.FacingDivisions);
            if (belongsToEntering && belongsToFacing)
                return null;
            if (belongsToEntering)
                return DeploymentSide.Entering;
            if (belongsToFacing)
                return DeploymentSide.Facing;
        }

        bool atWarWithEntering = AtWarWith(zones.EnteringDivisions);
        bool atWarWithFacing = AtWarWith(zones.FacingDivisions);
        if (atWarWithEntering == atWarWithFacing)
            return null;

        DeploymentSide diplomaticSide = atWarWithEntering ? DeploymentSide.Facing : DeploymentSide.Entering;
        return approach is null || approach == diplomaticSide ? diplomaticSide : null;
    }

    private static bool IsDeployable(Company company) => company.Composition?.Manpower.Current > 0;
}