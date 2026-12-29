using WoF.Simulation.World;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Retreat;
using WoF.Simulation.Military.Composition;
using System.Collections.ObjectModel;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.Military.Combat.Losses;

namespace WoF.Simulation.Military;

public sealed class Division
{
    public string Name { get; }

    public DivisionComposition Composition { get; }

    private readonly List<Regiment> _regiments = new();

    // Vue aplatie de tous les bataillons, dans l'ordre de rattachement à la division.
    private readonly List<Battalion> _battalions = new();

    public IReadOnlyList<Regiment> Regiments { get; }

    public IReadOnlyList<Battalion> Battalions { get; }

    public double Fuel { get; private set; }
    
    public double FuelCapacity {get;}

    public double MaxOrganization { get; }

    private double _legacyOrganization;

    public double Organization =>
        ResourceMode == DivisionResourceMode.Hierarchical
            ? ComputeHierarchicalOrganization()
            : _legacyOrganization;

    public double Ammunition { get; private set; }

    private HierarchicalLossTarget[]? _hierarchicalLossTargets;

    public Country? Country { get; }

    public Engagement? CurrentEngagement { get; private set; }

    public Province? CurrentProvince { get; private set; }

    /// <summary>
    /// Province d'où venait le dernier trajet achevé, notée à l'arrivée.
    /// Nulle pour une division placée au départ. Après un demi-tour,
    /// c'est la province vers laquelle elle était partie.
    /// </summary>
    public Province? EnteredFrom { get; private set; }

    public TransitState? Transit { get; private set; }

    public MovementRoute? PlannedRoute { get; private set; }

    public Province? NextQueuedDestination =>
    PlannedRoute?.NextWaypoint;

    public bool IsBroken { get; private set; }

    public bool IsDissolved { get; private set; }

    internal bool HasNoDeployableManpower
    {
        get
        {
            if (ResourceMode != DivisionResourceMode.Hierarchical)
                return false;

            for (int b = 0; b < _battalions.Count; b++)
            {
                var companies = _battalions[b].Companies;
                for (int c = 0; c < companies.Count; c++)
                {
                    if (companies[c].Composition is { Manpower.Current: > 0 })
                        return false;
                }
            }

            return true;
        }
    }

    public bool IsInTransit =>
    Transit != null;

    public bool IsMoving => Transit != null && !Transit.IsPaused;

    public bool IsEngaged =>
    CurrentEngagement != null;

    public RetreatPhase RetreatPhase { get; private set; }
    = RetreatPhase.None;

    public DivisionResourceMode ResourceMode { get; private set; }
    = DivisionResourceMode.Legacy;

    // Cet accumulateur doit vivre aussi longtemps
    // que la division utilise le modèle hiérarchique.
    private HierarchicalTankLossApplier? _hierarchicalTankLosses;

    public bool IsRetreating =>
    RetreatPhase != RetreatPhase.None;

    public IReadOnlyList<Province> QueuedDestinations =>
    PlannedRoute?.RemainingWaypoints
    ?? Array.Empty<Province>();

    public DivisionType Type {get; }


    public double MissingFuel =>
    Math.Max(0, FuelCapacity - Fuel);

    public Division(
        string name,
        Province position,
        double fuel,
        double ammunition,
        double fuelCapacity = 100,
        DivisionType type = DivisionType.Infantry,
        Country? country = null,
        double maxOrganization = 100,
        DivisionComposition? composition = null)
    {
        if (maxOrganization <= 0)
            {
                throw new ArgumentOutOfRangeException(
                nameof(maxOrganization)
                );
            }

        Name = name;
        CurrentProvince = position;

        Fuel = fuel;
        Ammunition = ammunition;
        FuelCapacity = fuelCapacity;

        Type = type;
        Country = country;

        MaxOrganization = maxOrganization;
        _legacyOrganization = maxOrganization;

        Composition = 
        composition ?? PrototypeDivisionCompositionFactory.Create(
            type
        );

        Battalions = _battalions.AsReadOnly();
        Regiments = _regiments.AsReadOnly();
            }

    
    public void AddBattalion(Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);

        
        if (ResourceMode == DivisionResourceMode.Hierarchical)
        {
            throw new InvalidOperationException(
                "Cannot alter an active hierarchical organization.");
        }

        if (battalion.ParentDivision != null)
        {
            throw new InvalidOperationException(
                "Battalion already belongs to a division.");
        }

        if (_battalions.Any(b => b.Id == battalion.Id))
        {
            throw new InvalidOperationException(
                "Battalion ID already exists in this division.");
        }

        battalion.AttachTo(this);

        _battalions.Add(battalion);
    }

    public void AddRegiment(Regiment regiment)
    {
        ArgumentNullException.ThrowIfNull(regiment);

        if (ResourceMode == DivisionResourceMode.Hierarchical)
            throw new InvalidOperationException("Cannot alter an active hierarchical organization.");

        if (regiment.ParentDivision is not null)
            throw new InvalidOperationException("Regiment already belongs to a division.");

        if (regiment.Battalions.Count == 0)
            throw new InvalidOperationException("Regiment has no battalions.");

        if (_regiments.Any(existing => existing.Id == regiment.Id))
            throw new InvalidOperationException("Regiment ID already exists in this division.");

        // La liste propre au régiment garantit déjà l'unicité de ses identifiants.
        var existingBattalionIds = _battalions.Select(battalion => battalion.Id).ToHashSet();
        if (regiment.Battalions.Any(battalion => existingBattalionIds.Contains(battalion.Id)))
            throw new InvalidOperationException("Battalion ID already exists in this division.");

        regiment.AttachTo(this);
        _regiments.Add(regiment);
        _battalions.AddRange(regiment.Battalions);
    }

    public bool TryStartMovement(
        Province destination,
        MovementPlan plan)
    {   
        return TryStartMovementInternal(
            destination,
            plan,
            allowBroken: false
        );
    }

    internal bool TryStartRetreatMovement(
        Province destination,
        MovementPlan plan)

    {
        if (!IsRetreating)
            return false;

        return TryStartMovementInternal(
            destination,
            plan,
            allowBroken: true
        );
    }

    private bool TryStartMovementInternal(
        Province destination,
        MovementPlan plan,
        bool allowBroken)
    { 
        if (IsDissolved)
            return false;

        if (IsInTransit)
            return false;

        if (CurrentProvince == null)
            return false;

        if (IsBroken && !allowBroken)
            return false;

        if (!CurrentProvince.IsNeighbourOf(destination))
            return false;

        if (plan.DurationHours <= 0)
            return false;

        if (plan.FuelPerHour < 0)
            return false;

        if (!allowBroken && Fuel < plan.FuelPerHour)
            return false;
        
        Province origin = CurrentProvince;

        Transit = new TransitState(
            origin,
            destination,
            plan
        );
        
        CurrentProvince = null;

        return true;
    }

    public void AdvanceOneHour()
    {
        if (Transit == null)
            return;

        Transit.BeginTick();

        if (IsEngaged)
            return;

        if (Transit.IsPaused)
            return;

        double fuelNeeded =
            Transit.FuelPerHour;

        if (IsRetreating)
        {
            ConsumeFuel(fuelNeeded);
        }
        else 
        {
            if (Fuel < fuelNeeded)
            {
                Transit.Pause();
                return;
            }

        ConsumeFuel(fuelNeeded);
        }

        Transit.AdvanceOneHour();
        

    }

    public double ReceiveFuel(double amount)
    {
        if (amount <= 0)
        return 0;

    double availableSpace = FuelCapacity - Fuel;

    if (availableSpace <= 0)
        return 0;

    double received = Math.Min(amount, availableSpace);

    Fuel += received;

    return received;
    }

    public void ReplacePlannedRoute(
    IEnumerable<Province> destinations)
    {
        var route = destinations.ToList();

        PlannedRoute =
            route.Count == 0
                ? null
                : new MovementRoute(route);
    }

    public void ConfirmNextSegmentStarted()
    {
        if (PlannedRoute == null)
            return;

        PlannedRoute.ConsumeNextWaypoint();

        if (PlannedRoute.IsEmpty)
        {
            PlannedRoute = null;
        }
    }

    public void ClearPlannedRoute()
    {
        PlannedRoute = null;
    }


    public DivisionOperationalState OperationalState
    {
        get
        {
            if (IsEngaged)
                return DivisionOperationalState.Engaged;
            
            if (IsRetreating)
                return DivisionOperationalState.Retreating;

            if (IsBroken)
                return DivisionOperationalState.Broken;

            if (Transit == null)
                return DivisionOperationalState.Stationary;

            if (Transit.IsPaused)
                return DivisionOperationalState.Paused;

            return DivisionOperationalState.Moving;
        }
    }

    internal void JoinEngagement(
    Engagement engagement)
    {   
        if (IsBroken || IsDissolved)
            return;

        if (CurrentEngagement != null)
            return;

        CurrentEngagement = engagement;

        if (Transit != null)
        {
            Transit.Pause();
        }
    }

    public double ConsumeFuel(
    double amount)
    {
        if (amount <= 0)
            return 0;

        double consumed =
            Math.Min(amount, Fuel);

        Fuel = Math.Round(
            Fuel - consumed,
            2
        );

        return consumed;
    }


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

    internal void LeaveEngagement(
    Engagement engagement)
    {
        if (!ReferenceEquals(
                CurrentEngagement,
                engagement))
        {
            return;
        }

        CurrentEngagement = null;
    }

    internal void Dissolve()
    {
        if (IsDissolved)
            return;

        if (IsEngaged)
        {
            throw new InvalidOperationException(
                "Cannot dissolve a division that is still engaged.");
        }

        IsDissolved = true;
        IsBroken = false;
        RetreatPhase = RetreatPhase.None;
        PlannedRoute = null;
        Transit = null;
        CurrentProvince = null;
        EnteredFrom = null;
    }

    internal void BeginRetreat(
    IEnumerable<Province> route)
    {
        ClearPlannedRoute();

        ReplacePlannedRoute(route);

        RetreatPhase =
            RetreatPhase.MovingToSafety;
    }

    internal void CompleteRetreat()
    {
        if (IsInTransit)
            return;

        if (NextQueuedDestination != null)
            return;

        RetreatPhase =
            RetreatPhase.None;

        IsBroken = false;
    }


    public bool StopMovement()
    {
        if (IsRetreating)
            return false;

        if (Transit == null)
            return false;

        if (Transit.IsPaused)
            return false;

        Transit.Pause();

        return true;
    }

        public bool ResumeMovement()
    {   
        if (IsBroken)
            return false;   

        if (Transit == null)
            return false;

        if (!Transit.IsPaused)
            return false;

        if (Fuel < Transit.FuelPerHour)
            return false;

        Transit.Resume();

        return true;
    }

    internal bool BeginReturnToOriginRetreat()
    {
        if (!IsBroken)
            return false;

        if (Transit == null)
            return false;

        ClearPlannedRoute();

        Transit.Reverse();

        RetreatPhase =
            RetreatPhase.ReturningToOrigin;

        return true;
    }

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

    internal void ResumeTransitAfterEngagement()
    {
        if (IsBroken)
            return;

        if (Transit == null)
            return;

        Transit.Resume();
    }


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

    internal bool FinalizeArrival()
    {
        if (Transit == null)
            return false;

        if (!Transit.IsCompleted)
            return false;

        if (IsEngaged)
            return false;

        CurrentProvince =
            Transit.Destination;

        // Après un demi-tour (TransitState.Reverse), Origin est l'ancienne destination.
        EnteredFrom = Transit.Origin;

        Transit = null;

        return true;
    }
    
    internal void EnterProvinceFromTransit(Province province)
    {
        ArgumentNullException.ThrowIfNull(province);

        if (Transit == null)
        {
            throw new InvalidOperationException(
                "Cannot enter a province from transit when no transit is active.");
        }

        if (!ReferenceEquals(Transit.Origin, province)
            && !ReferenceEquals(Transit.Destination, province))
        {
            throw new InvalidOperationException(
                "Target province does not belong to the active transit connection.");
        }

        EnteredFrom = ReferenceEquals(Transit.Origin, province)
            ? null
            : Transit.Origin;
        CurrentProvince = province;
        Transit = null;
    }


        
    public FormationResourceTotals GetHierarchicalResourceTotals()
    {
        if (_battalions.Count == 0)
        {
            throw new InvalidOperationException(
                "Division has no battalions.");
        }

        var totals = default(FormationResourceTotals);

        foreach (var battalion in _battalions)
        {
            totals += battalion.GetResourceTotals();
        }

        return totals;
    }

    
    public FormationResourceTotals GetCurrentResourceTotals()
    {
        return ResourceMode switch 
        {
            DivisionResourceMode.Legacy => FormationResourceTotals.Capture(Composition),

        
        DivisionResourceMode.Hierarchical => GetHierarchicalResourceTotals(),

        _=> throw new InvalidOperationException("Unknown resource mode.")
        };

    }

        
    public void EnableHierarchicalResources()
    {
        if (ResourceMode != DivisionResourceMode.Legacy)
        {
            throw new InvalidOperationException(
                "Hierarchical resources are already enabled.");
        }

        if (IsEngaged || IsInTransit || IsRetreating)
        {
            throw new InvalidOperationException(
                "Cannot switch resources during military operations.");
        }

        // Vérifie aussi que tous les bataillons et
        // compagnies possèdent une composition valide.
        FormationResourceTotals hierarchical =
            GetHierarchicalResourceTotals();

        FormationResourceTotals legacy =
            FormationResourceTotals.Capture(Composition);

        // Pendant cette migration, aucune ressource
        // ne doit apparaître ou disparaître à l'activation.
        if ((hierarchical with { Ammunition = default}) != legacy)
        {
            throw new InvalidOperationException(
                "Hierarchical and legacy resources do not match.");
        }

        var targets = HierarchicalLossTargetIndex.Build(this);

        // Les validations précédentes ont réussi.
        // La structure sera verrouillée après activation.
        _hierarchicalLossTargets = targets;

        _hierarchicalTankLosses =
            new HierarchicalTankLossApplier(this);

        ResourceMode = DivisionResourceMode.Hierarchical;
    }


    
    internal void ApplyPersonnelCasualties(
        PersonnelCasualtyReport casualties)
    {
        if (ResourceMode == DivisionResourceMode.Legacy)
        {
            Composition.Manpower.ApplyCasualties(casualties);
            return;
        }

        HierarchicalPersonnelLossApplier.ApplyInPlace(
            this,
            casualties
        );
    }

    internal TankLossResult ApplyExpectedTankLosses(
        TankLossExpectation expected)
    {
        if (ResourceMode == DivisionResourceMode.Legacy)
        {
            return Composition.Tanks.ApplyExpectedLosses(
                expected
            );
        }

        var applier = _hierarchicalTankLosses
            ?? throw new InvalidOperationException(
                "Hierarchical tank accounting is not initialized.");

        return applier.ApplyToPools(expected);
    }


        
    internal HierarchicalLossTarget[] GetLossTargets()
    {
        if (ResourceMode == DivisionResourceMode.Hierarchical)
        {
            return _hierarchicalLossTargets
                ?? throw new InvalidOperationException(
                    "Hierarchical loss index is not initialized.");
        }

        // Compatibilité avec les tests et les divisions
        // qui n'ont pas encore activé la hiérarchie.
        // Leur structure peut encore être modifiée.
        return HierarchicalLossTargetIndex.Build(this);
    }





}
