using WoF.Simulation.Military;
using WoF.Simulation.Time;
using WoF.Simulation.Logistics;
using WoF.Simulation.World;
using WoF.Simulation.World.Infrastructure;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Retreat;
using WoF.Simulation.Military.Recovery;


namespace WoF.Simulation.Core;

public sealed class SimulationEngine
{

    public RetreatSystem Retreats { get; }

    public SupplyNetwork SupplyNetwork { get; } = new();

    private readonly List<Division> _divisions = new();

    private readonly List<Division> _dissolvedThisTick = new();

    public IReadOnlyList<Division> DissolvedThisTick => _dissolvedThisTick;

    public SimulationClock Clock { get; } = new();

    public EngagementSystem Engagements { get; }

    public OrganizationRecoverySystem OrganizationRecovery { get; }

    internal CompanyCohesionRecoverySystem CompanyCohesionRecovery
    {
        get;
    }

    public DiplomacySystem Diplomacy { get; } = new();

    private readonly List<SupplyDepot> _supplyDepots = new();

    public IReadOnlyList<SupplyDepot> SupplyDepots => _supplyDepots;

    public IReadOnlyList<Division> Divisions => _divisions;

    public void AddDivision(Division division)
    {
        if (division.IsDissolved)
            return;

        if (!_divisions.Contains(division))
        {
            _divisions.Add(division);
        }
    }

    public void Tick()
    {
        _dissolvedThisTick.Clear();
        PurgeDissolvedAndDepletedUnengagedDivisions();

        long nextHour = checked(Clock.CurrentHour+1);
        
        
        // Execute automatiquement les batailles dotees
        // d'un orchestrateur et valide les batailles
        // encore preparees manuellement.
       Engagements.PrepareTacticalHours(nextHour, _divisions);
        
        
        //Refuse un tick incomplet avant d'avancer le temps
        Engagements.EnsureTacticalHoursReady(nextHour);

        Clock.AdvanceOneHour();

        Engagements.ProcessEngagements(Clock.CurrentHour, _divisions, SupplyNetwork.Links);

        PurgeDissolvedAndDepletedUnengagedDivisions();

        var arrivals = new List<Division>();

        foreach (var division in _divisions)
        {
            if (Engagements.ShouldAdvanceDivisionMovement(division))
                division.AdvanceOneHour();
        }

        Engagements.DetectTransitEngagements(
            _divisions,
            Clock.CurrentHour
        );

        foreach (var division in _divisions)
        {
            if (!Engagements.IsWaitingForReinforcement(division) && division.FinalizeArrival())
            {
                arrivals.Add(
                    division
                );
            }
        }

        // Une division peut être arrivée dans une
        // province déjà occupée par l'ennemi.
        Engagements.DetectProvinceEngagements(
            _divisions,
            Clock.CurrentHour,
            arrivals
        );

        ProcessEndedEngagements();

        // Capture uniquement par des unités
        // capables d'occuper normalement le terrain.
        foreach (var division in arrivals)
        {
            if (division.IsEngaged || Engagements.IsWaitingForReinforcement(division))
                continue;
            
            if (division.IsBroken)
                continue;
            
            if (division.IsRetreating)
                continue;
            
            ResolveProvinceControl(
                division
            );
            

        }
        // Retour sur la province d'origine terminé ?
        // Chercher maintenant une destination arrière.
        ProcessRetreatTransitions();

        // Une division venant d'arriver dans une province
        // peut être ravitaillée.
        SupplyNetwork.ProcessFuelSupply(
            _supplyDepots,
            _divisions
        );

        // Puis elle peut commencer son segment suivant.
        StartQueuedMovements();

        OrganizationRecovery.ProcessRecovery(
            _divisions
        );


        CompanyCohesionRecovery.ProcessRecovery(
            Clock.CurrentHour,
            _divisions,
            Engagements.EndedThisTick);

    }

    private void StartQueuedMovements()
    {   
        foreach (var division in _divisions)
        {
            if(division.IsRetreating)
            {

            if (division.RetreatPhase == RetreatPhase.MovingToSafety)
            {
            TryStartNextRetreatSegment(
                division
            );
            }
            continue;
            }
            if (division.IsInTransit)
                continue;

            if (division.NextQueuedDestination == null)
                continue;

            TryStartNextSegment(division);
        }
    }

    public void AddSupplyDepot(SupplyDepot depot)
    {
    if (!_supplyDepots.Contains(depot))
    {
        _supplyDepots.Add(depot);
    }
    }

    public void AddInfrastructureLink(InfrastructureLink link)
    {
        SupplyNetwork.AddLink(link);
    }

    public bool StopDivisionMovement(
        Division division)
    {
        return division.StopMovement();
    }

    public bool ResumeDivisionMovement(
        Division division)
    {
        return division.ResumeMovement();
    }

    public bool TryOrderMoveTo(
    Division division,
    Province destination)
    {
        if (division.IsEngaged || division.IsBroken
            || (division.IsInTransit && Engagements.IsWaitingForReinforcement(division)))
            return false;

        Province? routingStart =
            GetRoutingStart(division);

        if (routingStart == null)
            return false;

        var path =
            MilitaryPathfinder.FindFastestPath(
                routingStart,
                destination,
                SupplyNetwork.Links,
                division.Type,
                division.Country,
                Diplomacy
            );

        if (path == null)
            return false;

        // Le premier élément est la province de départ du calcul.
        return ApplyValidatedRoute(division, path.Skip(1));
    }

    private Province? GetRoutingStart(
    Division division)
    {
        if (division.IsInTransit)
        {
            return division.Transit!.Destination;
        }

        return division.CurrentProvince;
    }


    private bool TryStartNextSegment(Division division)
    {
        if (division.IsInTransit
            || Engagements.IsWaitingForReinforcement(division)
            || Engagements.IsInPreparedTacticalEngagement(division))
            return false;

        if (division.CurrentProvince is not Province origin
            || division.NextQueuedDestination is not Province destination)
            return false;

        if (!TryStartMovementSegment(division, origin, destination))
            return false;

        division.ConfirmNextSegmentStarted();
        return true;
    }

    private bool TryStartMovementSegment(Division division, Province origin, Province destination)
    {
        MovementPlan plan = MovementSystem.CreateMovementPlan(
            origin, destination, SupplyNetwork.Links, division.Type);
        return division.TryStartMovement(destination, plan);
    }

    private bool ApplyValidatedRoute(Division division, IEnumerable<Province> destinations)
    {
        if (Engagements.IsWaitingForReinforcement(division))
        {
            // Un retrait de province ne remplace la file qu'après un vrai départ.
            if (division.CurrentProvince is not Province origin || division.IsInTransit)
                return false;

            var route = destinations.ToArray();
            if (route.Length == 0
                || ReferenceEquals(route[0], origin)
                || !TryStartMovementSegment(division, origin, route[0]))
                return false;

            Engagements.ClearReinforcementWait(division);
            division.ReplacePlannedRoute(route.Skip(1));
            return true;
        }

        division.ReplacePlannedRoute(destinations);
        if (!division.IsInTransit)
            TryStartNextSegment(division);

        return true;
    }

    public bool TryOrderExplicitPath(
    Division division,
    IReadOnlyList<Province> waypoints)
    {
        if (division.IsEngaged || division.IsBroken
            || (division.IsInTransit && Engagements.IsWaitingForReinforcement(division)))
            return false;

        if (waypoints.Count == 0)
            return false;

        Province? start =
            GetRoutingStart(division);

        if (start == null)
            return false;

        Province current = start;

        // On valide tout avant de modifier
        // l'ordre existant.
        for (int i = 0; i < waypoints.Count; i++)
        {
            Province waypoint = waypoints[i];

            if (!current.IsNeighbourOf(waypoint))
                return false;

            bool isFinal = i == waypoints.Count - 1;

            bool accessAllowed =
                isFinal? MilitaryAccessRules.CanEnterAsDestination(
                    division.Country,
                    waypoint,
                    Diplomacy
                )
            
            : MilitaryAccessRules.CanTraverse(
                division.Country,
                waypoint,
                Diplomacy
            );

            if(!accessAllowed)
                return false;

            current = waypoint;
        }

        return ApplyValidatedRoute(division, waypoints);
    }

    private void ResolveProvinceControl(
    Division division)
    {
        if (division.CurrentProvince == null)
            return;

        if (division.Country == null)
            return;

        Province province =
            division.CurrentProvince;
        
        if (Engagements.TryGetActiveBattlefieldEngagement(province, out _))
            return;

        Country? controller =
            province.Controller;

        if (controller == null)
        {
            province.ChangeController(
                division.Country
            );

            return;
        }

        if (ReferenceEquals(
                controller,
                division.Country))
        {
          return;
            
        }

        if(!Diplomacy.AreAtWar(
            division.Country,
            controller
        ))
        {
            return;
        }

        province.ChangeController(
            division.Country
        );
    }

    public bool DeclareWar(
        Country first,
        Country second)
    {
        return Diplomacy.DeclareWar(
            first,
            second
        );
    }

    public bool MakePeace(
        Country first,
        Country second)
    {
        return Diplomacy.MakePeace(
            first,
            second
        );
    }


    public SimulationEngine()
        : this(0.0)
    {
    }

    public SimulationEngine(double cohesionRecoveryPerHour)
    {
        Retreats = new RetreatSystem(Diplomacy);

        Engagements = new EngagementSystem(Diplomacy);

        OrganizationRecovery =
            new OrganizationRecoverySystem(Diplomacy);

        CompanyCohesionRecovery =
            new CompanyCohesionRecoverySystem(
                Diplomacy,
                cohesionRecoveryPerHour);
    }



    private void ProcessEndedEngagements()
    {
        foreach (var engagement
                in Engagements.EndedThisTick)
        {
            // Une bataille de province remportée
            // transfère maintenant réellement le contrôle.
            if (engagement.Type
                    == EngagementType.ProvinceBattle
                &&
                engagement.Province != null
                &&
                engagement.WinnerCountry != null)
            {
                engagement.Province.ChangeController(
                    engagement.WinnerCountry
                );
            }

            foreach (var division
                    in engagement.Participants)
            {
                if (engagement.WasExtractedBeforeEnd(division) || division.IsDissolved)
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
        }
    }

    private bool TryStartNextRetreatSegment(
    Division division)
    {
        if (!division.IsRetreating)
            return false;

        if (division.IsInTransit)
            return false;

        if (division.CurrentProvince == null)
            return false;

        Province? destination =
            division.NextQueuedDestination;

        if (destination == null)
        {
            division.CompleteRetreat();
            return false;
        }

        MovementPlan plan =
            MovementSystem.CreateMovementPlan(
                division.CurrentProvince,
                destination,
                SupplyNetwork.Links,
                division.Type
            );

        bool started =
            division.TryStartRetreatMovement(
                destination,
                plan
            );

        if (started)
        {
            division.ConfirmNextSegmentStarted();
        }

        return started;
    }

        private void PurgeDissolvedAndDepletedUnengagedDivisions()
    {
        bool anyRemoved = false;

        for (int i = 0; i < _divisions.Count; i++)
        {
            var division = _divisions[i];
            if (!division.IsDissolved)
            {
                if (division.IsEngaged || !division.HasNoDeployableManpower)
                    continue;

                Engagements.OnDivisionDissolved(division);
                division.Dissolve();
            }

            _dissolvedThisTick.Add(division);
            anyRemoved = true;
        }

        if (anyRemoved)
            _divisions.RemoveAll(division => division.IsDissolved);
    }

    private void ProcessRetreatTransitions()
    {
        foreach (var division in _divisions)
        {
            if (division.RetreatPhase
                != RetreatPhase.ReturningToOrigin)
            {
                continue;
            }

            if (division.IsInTransit)
                continue;

            if (division.CurrentProvince == null)
                continue;

            Retreats.ContinueRetreatToSafety(
                division,
                _divisions
            );
        }
    }



}
