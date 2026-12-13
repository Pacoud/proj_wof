using WoF.Simulation.Core;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World.Terrain;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.World;

namespace WoF.Simulation.Military.Combat.Tactical;

public enum AdvanceStage { Waiting, Sent, Moving, Arrived, Refused, Interrupted }

// Lecture de débogage. Aucun objet physique ni ordre modifiable dans la vue.
public sealed record TacticalAdvanceSnapshot(
    string Formation, CompanyDeploymentRole Role, AdvanceStage Stage,
    TacticalPoint Origin, TacticalPoint Destination, TacticalPoint Position,
    string Sector, string Target, IReadOnlyList<TacticalPoint> Route,
    int Reached = 0, long? SentMinute = null, long? RegimentMinute = null,
    long? BattalionMinute = null, long? IssuedHour = null,
    long? FirstMoveHour = null, long? ArrivalHour = null);


// Débogage de la démo à deux divisions.
public readonly record struct TacticalCompanyMarker(
    TacticalPoint Position, bool SameDivision, bool IsTracked, bool Involved = false);

// Les compteurs portent sur une heure. Seul l'effectif disponible est un état courant.
public readonly record struct TacticalSideReport(
    int ActiveCompanies, int Salvos, int Killed, int Wounded, int Available);

public sealed record TacticalEncounterReport(long Hour, TacticalSideReport Azure, TacticalSideReport Amber);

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

// Les références restent dans le moteur. La vue ne reçoit que des valeurs.
internal sealed class TacticalEncounterHour
{
    private readonly HashSet<CompanyDeployment> _involved = new(ReferenceEqualityComparer.Instance);
    internal TacticalEncounterReport Report { get; }
    internal bool Involves(CompanyDeployment company) => _involved.Contains(company);

    internal static TacticalEncounterHour? Capture(long hour, Division azure, Division amber,
        TacticalHourlyCombatResult? result, TacticalFirePhaseResult? activity,
        TacticalCasualtyPhaseResult? applied)
    {
        // Une phase absente ou périmée ne donne pas un bilan à zéro.
        if (result?.Hour != hour || activity?.Hour != hour || applied?.Hour != hour)
            return null;

        return new TacticalEncounterHour(hour, azure, amber, activity, applied);
    }

    private TacticalEncounterHour(long hour, Division azure, Division amber,
        TacticalFirePhaseResult activity, TacticalCasualtyPhaseResult applied)
    {
        TacticalSideReport Read(Division side)
        {
            bool Belongs(CompanyDeployment d) =>
                ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, side);

            var actors = activity.Events.Where(e => Belongs(e.Shooter)).Select(e => e.Shooter).ToArray();
            _involved.UnionWith(actors);
            int killed = 0, wounded = 0;
            foreach (var entry in applied.Companies)
            {
                if (!Belongs(entry.Target) || entry.Casualties.Total == 0) continue;
                _involved.Add(entry.Target);
                killed += entry.Casualties.KilledInAction;
                wounded += entry.Casualties.WoundedInAction;
            }
            return new TacticalSideReport(actors.Distinct(ReferenceEqualityComparer.Instance).Count(),
                actors.Length, killed, wounded, side.GetCurrentResourceTotals().Personnel.Available);
        }

        Report = new TacticalEncounterReport(hour, Read(azure), Read(amber));
    }
}

public sealed record TacticalProvinceSnapshot(
    double CenterXMeters, double CenterYMeters, double WidthMeters, double HeightMeters,
    IReadOnlyList<TacticalCompanyMarker> Markers);

// Valeurs de débogage. La grille de province reste privée et en lecture seule.
public readonly record struct TacticalGroundSample(double ElevationMeters, bool Woods);

public sealed class TacticalLocalTerrain
{
    private readonly ProvinceHexGrid _grid;

    internal TacticalLocalTerrain(ProvinceHexGrid grid) => _grid = grid;

    public TacticalGroundSample? Sample(double xMeters, double yMeters)
    {
        // Au bord, le sol peut encore être interpolé hors de la dernière case.
        if (!_grid.TryGetCellAt(xMeters, yMeters, out int cell)
            || !_grid.TryGetGroundElevation(xMeters, yMeters, out double elevation))
            return null;

        bool woods = (_grid.GetFeatures(cell) & TerrainCellFeature.Woods) != 0;
        return new TacticalGroundSample(elevation, woods);
    }
}

// Le client et les tests rejouent exactement la même province.
public static class TacticalPlaytestFactory
{
    public static TacticalAdvancePlaytest CreateProvincePlaytest(bool encounter = false, bool weakened = false)    {
        var engine = new SimulationEngine();
        var azure = new Country(1, "Azur");
        var amber = new Country(2, "Ambre");
        var province = new Province(1, "Plaine de test", TerrainType.Plains, amber);
        var neighbor = new Province(2, "Province voisine", TerrainType.Plains, azure);
        province.ConnectTo(neighbor);

        // La voisine indique le bord d'entrée. Seule la grille du champ est demandée au cache.
        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(province, [new ProvinceNeighborBorder(neighbor.Id, 90, roadLevel: 1)]);
        catalog.SetBorders(neighbor, [new ProvinceNeighborBorder(province.Id, 270, roadLevel: 1)]);

        var first = CreateDivision("Division Azur", azure, province, supplied: true, withRegiment: true);
        engine.AddDivision(first);
        var second = CreateDivision("Division Ambre", amber, province, supplied: true);
        engine.AddDivision(second);
        engine.Diplomacy.DeclareWar(azure, amber);
        engine.Engagements.DetectProvinceEngagements(engine.Divisions, engine.Clock.CurrentHour);
        var engagement = engine.Engagements.ActiveEngagements.Single();

        var cache = new ProvinceBattlefieldGridCache(catalog);
        var field = cache.GetOrGenerate(engagement);
        if (!EngagementBattleBuilder.TryBuild(
                field, engagement, out var preparation, out var refusal, engine.Diplomacy))
        {
            throw new InvalidOperationException($"La bataille de test ne peut pas être préparée ({refusal}).");
        }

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
    }

    public static Division CreateDivision(
        string name,
        Country country,
        Province province,
        bool supplied = false,
        bool withRegiment = false)
    {
        const int battalionCount = 4;
        const int companiesPerBattalion = 4;
        const int personnelPerCompany = 100;

        var division = new Division(
            name,
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower:
                    battalionCount *
                    companiesPerBattalion *
                    personnelPerCompany,
                infantryEquipment: supplied ? battalionCount * companiesPerBattalion * personnelPerCompany : 0,
                artillery: 0,
                tanks: 0));

        var regiment = withRegiment ? new Regiment(1, "Régiment 1") : null;
        for (int b = 1; b <= battalionCount; b++)
            {
            var battalion = new Battalion(
                b,
                $"Bataillon {b}",
                BattalionType.Infantry);

            for (int c = 1; c <= companiesPerBattalion; c++)
            {
                battalion.AddCompany(new Company(
                    c,
                    $"Compagnie {c}",
                    CompanyType.Infantry,
                    new CompanyComposition(
                        manpower: personnelPerCompany,
                        infantryEquipment: supplied ? personnelPerCompany : 0,
                        ammunition: supplied ? new AmmunitionTotals(smallArms: 1_000) : default)));
            }

            if (regiment is null)
                division.AddBattalion(battalion);
            else
                regiment.AddBattalion(battalion);
        }

        if (regiment is not null)
            division.AddRegiment(regiment);
        division.EnableHierarchicalResources();

        return division;
    }
}

/// <summary>Scénario autonome de province, lancé avant H2.</summary>
public sealed class TacticalAdvancePlaytest : IDisposable
{
    private readonly SimulationEngine _engine;
    private readonly EngagementBattleBuildResult _built;
    private readonly TacticalBattlefieldControlGauge _gauge;
    private readonly TacticalHourlyCombatOrchestrator _orchestrator;
    private readonly TacticalCommunicationNetwork _network;
    private readonly TacticalRegimentalOrderRelay _relay;
    private readonly TacticalRegimentalOrder _order;
    private readonly CompanyDeployment _company;
    private TacticalSectorMovementOrder? _movement;

    public long Hour => _engine.Clock.CurrentHour;
    public int CellCount => _built.Layout.Grid.CellCount;
    public int AssessedCells => _gauge.TotalWeight;
    public bool IsActive => _built.Battle.Engagement.IsActive;
    public TacticalAdvanceSnapshot Tracking { get; private set; }
    public TacticalLocalTerrain Terrain { get; }

    private readonly Division? _amber;
    private TacticalEncounterHour? _encounterHour;
    public bool IsEncounter => _amber is not null;
    public TacticalEncounterReport? LastEncounter => _encounterHour?.Report;
    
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

    public TacticalAdvancePlaytest(SimulationEngine engine,
        EngagementBattlePreparation preparation, Battalion battalion)
        : this(engine, preparation, battalion, null) { }

    internal TacticalAdvancePlaytest(SimulationEngine engine,
        EngagementBattlePreparation preparation, Battalion battalion, Division? amber)
    {
        _engine = engine;
        if (Hour >= 2 || battalion.ParentRegiment is not { ParentDivision: { } division } regiment)
            throw new InvalidOperationException("Expected a regimental battalion before H2.");

        // Le scénario choisit une réserve et une case voisine du front avant rattachement.
        var placements = preparation.Companies.Where(p => ReferenceEquals(p.Battalion, battalion));
        var reserve = placements.Single(p => p.Role == CompanyDeploymentRole.Reserve);
        var front = placements.Where(p => p.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(p => p.Company.Id).First();
        var grid = preparation.Field.Grid;
        Terrain = new TacticalLocalTerrain(grid);
        int targetCell = Enumerable.Range(0, 6).Where(d => grid.CanCross(front.Cell, d))
            .Select(d => grid.GetNeighborIndex(front.Cell, d)).Order()
            .First(cell => preparation.Companies.All(p =>
                !ReferenceEquals(p.Battalion.ParentDivision, division) || p.Cell != cell));

        // Seule la rencontre change un placement initial. La réserve garde son objectif.
        _amber = amber;
        if (amber is not null)
        {
            preparation.EnsureCurrent();
            var prepared = preparation.Companies.ToArray();
            int slot = Array.FindIndex(prepared, p => p.Role == CompanyDeploymentRole.FrontLine
                && ReferenceEquals(p.Battalion.ParentDivision, amber));
            int cell = grid.GetNeighborIndex(front.Cell, 3);
            if (slot < 0 || cell < 0 || cell == targetCell || prepared.Any(p => p.Cell == cell))
                throw new InvalidOperationException("Placement de rencontre indisponible.");

            double x = grid.GetCenterXMeters(cell), y = grid.GetCenterYMeters(cell);
            if (!grid.TryGetGroundElevation(x, y, out double z))
                throw new InvalidOperationException("Altitude de rencontre inconnue.");

            prepared[slot] = prepared[slot] with
            {
                Cell = cell, Point = new TacticalPoint(x, y, z),
                GrandSectorId = preparation.Field.Partition.GetSectorOfCell(cell).Id
            };
            preparation = new EngagementBattlePreparation(preparation.Engagement, preparation.Zones, prepared);
        }

        // Une liaison par heure dans les deux démos. Seule la rencontre approuve les renforts.
        _built = engine.Engagements.AttachPreparedTacticalBattle(preparation,
            new TacticalReactionMovementProfile(ProvinceHexGrid.SpacingMeters),
            allowAutomaticReinforcements: IsEncounter);
        if (!engine.Engagements.TryGetHourlyRegistration(preparation.Engagement, out var registration)
            || registration.SectorControl is not { } control)
            throw new InvalidOperationException("Missing prepared battle registration.");

        _orchestrator = registration.Orchestrator;
        _gauge = control.Control.BattlefieldGauge;
        _company = _built.Battle.FindDeployment(reserve.Company)!;
        var target = _built.Layout.GetSector(targetCell);
        _order = new TacticalRegimentalOrder(division, regiment, battalion, target);
        _network = new TacticalCommunicationNetwork(_built.Battle);
        var middle = _network.ForRegiment(regiment);
        _network.AddDirectedLink(_network.ForDivision(division), middle,
            TacticalCommunicationMedium.Courier, delayMinutes: 7);
        _network.AddDirectedLink(middle, _network.ForBattalion(battalion),
            TacticalCommunicationMedium.Courier, delayMinutes: 11);
        _relay = new TacticalRegimentalOrderRelay(new TacticalMessageRouter(_network));

        var start = _built.Map.GetPosition(_company)!.Point;
        Tracking = new TacticalAdvanceSnapshot(
            $"{division.Name} · {regiment.Name} · {battalion.Name} · {_company.Company.Name}",
            _company.Role, AdvanceStage.Waiting, start, _built.Layout.GetCellCenter(target),
            start, _company.Sector.Name, target.Name, Array.Empty<TacticalPoint>());
        
        if (IsEncounter) PrepareMissions();

    }

    public TacticalBattleSnapshot Capture() => TacticalBattleSnapshotBuilder.Capture(_built.Battle);

    public TacticalProvinceSnapshot CaptureOverview()
    {
        // Les numéros des compagnies se répètent. La carte est indexée par déploiement.
        var markers = _built.Battle.Deployments.Select(d => new TacticalCompanyMarker(
            _built.Map.GetPosition(d)!.Point,
            ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, _order.Division),
            ReferenceEquals(d, _company), _encounterHour?.Involves(d) == true)).ToArray();

        // Inclure les demi-cases au-delà des centres extrêmes sur les deux axes.
        var grid = _built.Layout.Grid;
        return new TacticalProvinceSnapshot(
            grid.FrameCenterXMeters, grid.FrameCenterYMeters,
            2 * grid.FrameCenterXMeters + ProvinceHexGrid.SpacingMeters,
            2 * grid.FrameCenterYMeters + 2 * ProvinceHexGrid.CircumradiusMeters,
            Array.AsReadOnly(markers));
    }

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

    private void AdvanceAndRelay() {
        if (IsActive)
        {
            _engine.Tick();
            
            // Lire les phases achevées avant tout retour anticipé, y compris au dernier tick.
            if (_amber is not null)
            {
                var history = _built.Battle.DirectFire;
                _encounterHour = TacticalEncounterHour.Capture(Hour, _order.Division, _amber,
                    _orchestrator.LastResult, history.LastPhase, history.LastCasualtyPhase);
            }

            if (Tracking.Stage == AdvanceStage.Moving)
                ReadMovement();
        }
        if (!IsActive)
        {
            if (Tracking.Stage is AdvanceStage.Waiting or AdvanceStage.Sent or AdvanceStage.Moving)
                Tracking = Tracking with { Stage = AdvanceStage.Interrupted };
            return;
        }

        if (Hour == 2 && Tracking.Stage == AdvanceStage.Waiting)
        {
            long minute = checked(Hour * 60);
            Tracking = _relay.Issue(_order, minute)
                ? Tracking with { Stage = AdvanceStage.Sent, SentMinute = minute }
                : Tracking with { Stage = AdvanceStage.Refused };
        }
        else if (Tracking.Stage == AdvanceStage.Sent)
        {
            // Les minutes viennent de la réception, même si elle est traitée plus tard.
            var result = _relay.ProcessNextAdvance(_orchestrator, _order.Battalion, _company);
            if (result is null) return;
            Tracking = Tracking with
            {
                RegimentMinute = result.Receipt.RegimentReceivedMinute,
                BattalionMinute = result.Receipt.BattalionReceivedMinute,
                Stage = result.Accepted ? AdvanceStage.Moving : AdvanceStage.Refused
            };
            if (!result.Accepted) return;

            _movement = _orchestrator.ReactionExecution!.PendingMovements
                .Single(m => ReferenceEquals(m.Company, _company));
            Tracking = Tracking with
            {
                IssuedHour = _movement.IssuedHour,
                Route = Array.AsReadOnly(_movement.Route.Select(_built.Layout.GetCellCenter).ToArray())
            };
        }
    }

    private void ReadMovement()
    {
        var movement = _movement!;
        var position = _built.Map.GetPosition(_company)!.Point;
        var end = _orchestrator.LastMovementPhase?.Completed
            .SingleOrDefault(c => ReferenceEquals(c.Order, movement));

        // L'indice suit le secteur réellement atteint. Une interruption ne vaut pas arrivée.
        int reached = Tracking.Reached;
        if (reached + 1 < movement.Route.Count
            && ReferenceEquals(_company.Sector, movement.Route[reached + 1]))
            reached++;

        Tracking = Tracking with
        {
            Position = position, Sector = _company.Sector.Name, Role = _company.Role,
            Reached = reached,
            FirstMoveHour = Tracking.FirstMoveHour ?? (position != Tracking.Origin ? Hour : null),
            Stage = end?.Outcome switch
            {
                TacticalMovementOutcome.Arrived => AdvanceStage.Arrived,
                null => AdvanceStage.Moving,
                _ => AdvanceStage.Interrupted
            },
            ArrivalHour = end?.Outcome == TacticalMovementOutcome.Arrived ? Hour : null
        };
    }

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

    public void Dispose() => _network.Dispose();
}