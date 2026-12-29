using WoF.Simulation.Diplomacy;
using WoF.Simulation.World;
using WoF.Simulation.World.Infrastructure;
using WoF.Simulation.Military.Combat.Power;
using WoF.Simulation.Military.Combat.Fuel;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.History;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using WoF.Simulation.Military.Combat.Tactical;

namespace WoF.Simulation.Military.Combat;

public sealed class EngagementSystem
{
    private readonly DiplomacySystem _diplomacy;

    // Batailles tactiques actuellement actives.
    // La cle est l'objet Engagement, pas son numero.
    private readonly Dictionary<Engagement, TacticalBattle>
        _activeTacticalBattles =
            new(ReferenceEqualityComparer.Instance);

  
    // Une bataille préparée garde ensemble son layout et son contrôle.
    // Un orchestrateur seul utilise une entrée sans contrôle des secteurs.
    internal sealed record TacticalHourlyRegistration(
        TacticalHourlyCombatOrchestrator Orchestrator,
        (ProvinceBattlefieldLayout Layout, TacticalSectorOccupationControl Control)? SectorControl)
    {
        internal EngagementBattleBuildResult? PreparedBattle { get; init; }
    }

    private readonly Dictionary<Engagement, TacticalHourlyRegistration>
        _hourlyTacticalRegistrations =
            new(ReferenceEqualityComparer.Instance);

    // L'attente appartient à une division précise au contact d'un engagement précis.
    private sealed record ReinforcementWait(
        Engagement Engagement,
        (TransitState Transit, Province Origin, Province Destination, double Progress)? Contact,
        bool Arrived,
        long LastAttemptHour);

    private readonly Dictionary<Division, ReinforcementWait> _reinforcementWaits =
        new(ReferenceEqualityComparer.Instance);

    // Historique leger du mode choisi.
    // On conserve le fait qu'un engagement termine
    // avait utilise le moteur tactique.
    private readonly HashSet<Engagement>
        _tacticalEngagements =
            new(ReferenceEqualityComparer.Instance);

    // Interdit de migrer un engagement ayant deja
    // ete traite par le calcul operationnel historique.
    private readonly HashSet<Engagement>
        _legacyProcessedEngagements =
            new(ReferenceEqualityComparer.Instance);

    // Protection contre le retraitement d'une
    // meme heure tactique.
    private readonly Dictionary<Engagement, long>
        _lastTacticalProcessedHour =
            new(ReferenceEqualityComparer.Instance);


    
    private readonly record struct CountryCombatSummary(
        int FriendlyTargets,
        int HostileDivisionCount,
        double HostilePressure,
        double HostileSmallArms,
        double HostileArtillery,
        double HostileArmored
    );


    private readonly List<Engagement> _engagements = new();

    private readonly List<Engagement> _endedThisTick = new();

    public IReadOnlyList<Engagement> EndedThisTick =>
            _endedThisTick;

    private int _nextEngagementId = 1;

    public BattleHistory History { get; } = new();


    public IReadOnlyList<Engagement> Engagements =>
        _engagements;

    public IEnumerable<Engagement> ActiveEngagements =>
        _activeEngagementsView;

            
    private readonly List<Engagement> _activeEngagements = new();

    private readonly IReadOnlyList<Engagement> _activeEngagementsView;

    // Index unique par province de champ de bataille : au plus un engagement actif par province.
    // Plusieurs provinces pourront pointer vers le même engagement lors d'un débordement inter-provinces.
    private readonly Dictionary<Province, Engagement> _activeBattlefieldEngagements =
            new(ReferenceEqualityComparer.Instance);

    // Une rencontre peut avoir lieu sur une liaison
    // dans un sens ou dans l'autre.
    private readonly Dictionary< (Province From, Province To),List<Engagement> > _activeMeetingEngagements =
        new(new ProvincePairComparer());

    // Les provinces sont comparées par identité,
    // pas uniquement par leur identifiant numérique.
    private sealed class ProvincePairComparer :
        IEqualityComparer<(Province From, Province To)>
    {
        public bool Equals(
            (Province From, Province To) x,
            (Province From, Province To) y)
        {
            return ReferenceEquals(x.From, y.From)
                && ReferenceEquals(x.To, y.To);
        }

        public int GetHashCode(
            (Province From, Province To) key)
        {
            return HashCode.Combine(
                RuntimeHelpers.GetHashCode(key.From),
                RuntimeHelpers.GetHashCode(key.To)
            );
        }
    }


    public EngagementSystem(
        DiplomacySystem diplomacy)
    {
        _diplomacy = diplomacy ?? throw new ArgumentNullException(
            nameof(diplomacy)
        );

        _activeEngagementsView = 
            _activeEngagements.AsReadOnly();
    }

    private bool AreHostile(
        Division first,
        Division second)
    {
        if (first.Country == null)
            return false;

        if (second.Country == null)
            return false;

        return _diplomacy.AreAtWar(
            first.Country,
            second.Country
        );
    }

    public void DetectProvinceEngagements(
    IEnumerable<Division> divisions,
    long currentHour,
    IReadOnlyCollection<Division>? arrivals = null)
    {

        var arrivalSet =
        arrivals != null
        ? arrivals.ToHashSet()
        : new HashSet<Division>();

       var stationedDivisions =
            divisions
                .Where(
                    division =>
                        division.CurrentProvince != null 
                        && !IsExcludedFromEngagement(division)
                        && !division.IsRetreating
                )
                .ToList();
                
        foreach (var group in stationedDivisions
                    .GroupBy(
                        division =>
                            division.CurrentProvince!
                    ))
        {
            Province province = group.Key;

            var divisionsHere =
                group.ToList();

            _activeBattlefieldEngagements.TryGetValue(
                province,
                out Engagement? existing 
                );

            if (existing != null)
            {
                if (existing.Type == EngagementType.MeetingEngagement)
                {
                    bool hasHostileStationed = divisionsHere.Any(candidate =>
                        !candidate.IsEngaged
                        && !IsExcludedFromEngagement(candidate)
                        && !candidate.IsRetreating
                        && !existing.WasExtractedBeforeEnd(candidate)
                        && HasHostileParticipant(existing, candidate));

                    if (!hasHostileStationed)
                        continue;

                    PromoteMeetingToProvinceBattle(existing);
                }

                AddReinforcementsToProvinceEngagement(
                    existing,
                    divisionsHere,
                    arrivalSet,
                    currentHour
                );

                continue;
            }

            var involved =
                divisionsHere
                    .Where(
                        division =>
                            !division.IsEngaged
                            &&
                            divisionsHere.Any(
                                other =>
                                    !ReferenceEquals(
                                        division,
                                        other
                                    )
                                    &&
                                    AreHostile(
                                        division,
                                        other
                                    )
                            )
                    )
                    .ToList();

           if (involved.Count < 2)
                continue;

            involved = SelectBilateralParticipants(
                province,
                involved,
                arrivalSet
            );

            if (involved.Count < 2)
                continue;

            var roles = DetermineProvinceBattleRoles(
                involved,
                arrivalSet
            );

            var engagement =
                new Engagement(
                    _nextEngagementId++,
                    currentHour,
                    province
                );

            foreach (var division in involved)
            {
                engagement.AddParticipant(
                    division,
                    currentHour,
                    roles[division]
                );
            }

            RegisterEngagement(engagement);
        }
    }

    private EngagementRole DetermineReinforcementRole(
    Engagement engagement,
    Division candidate,
    bool arrived)
    {
        if (candidate.Country == null)
            return EngagementRole.None;

        // Même pays qu'un attaquant existant.
        if (engagement.Attackers.Any(
                attacker =>
                    attacker.Country != null
                    &&
                    attacker.Country.Id
                        == candidate.Country.Id))
        {
            return EngagementRole.Attacker;
        }

        // Même pays qu'un défenseur existant.
        if (engagement.Defenders.Any(
                defender =>
                    defender.Country != null
                    &&
                    defender.Country.Id
                        == candidate.Country.Id))
        {
            return EngagementRole.Defender;
        }

        // Fallback simple pour les cas encore non classifiés.

        if (arrived
            &&
            engagement.Defenders.Any(
                defender =>
                    AreHostile(
                        candidate,
                        defender
                    )))
        {
            return EngagementRole.Attacker;
        }

        if (!arrived
            &&
            engagement.Attackers.Any(
                attacker =>
                    AreHostile(
                        candidate,
                        attacker
                    )))
        {
            return EngagementRole.Defender;
        }

        return EngagementRole.None;
    }


    private void AddReinforcementsToProvinceEngagement(
        Engagement engagement,
        IEnumerable<Division> divisions,
        IReadOnlySet<Division> arrivals,
        long currentHour)
    {
        foreach (var candidate in divisions)
        {
            if (candidate.IsEngaged || IsExcludedFromEngagement(candidate) || candidate.IsRetreating
                || engagement.WasExtractedBeforeEnd(candidate))
                continue;

            if (TryGetValidReinforcementWait(candidate, out var wait))
            {
                if (ReferenceEquals(wait.Engagement, engagement))
                    TryAdmitReinforcement(engagement, candidate, wait.Arrived, currentHour, wait);

                continue;
            }

            bool hostileToParticipant = _activeTacticalBattles.ContainsKey(engagement)
                ? HasHostileParticipant(engagement, candidate)
                : engagement.Participants.Any(participant => AreHostile(candidate, participant));
            if (hostileToParticipant)
                TryAdmitReinforcement(engagement, candidate, arrivals.Contains(candidate), currentHour);
        }
    }

    private void TryAdmitReinforcement(
        Engagement engagement,
        Division candidate,
        bool arrived,
        long currentHour,
        ReinforcementWait? wait = null)
    {
        if (wait is not null && wait.LastAttemptHour >= currentHour)
            return;

        if (currentHour < engagement.StartHour)
            throw new ArgumentOutOfRangeException(nameof(currentHour));

        var role = engagement.Type == EngagementType.ProvinceBattle
            ? DetermineReinforcementRole(engagement, candidate, arrived)
            : EngagementRole.None;

        if (!_activeTacticalBattles.ContainsKey(engagement))
        {
            if (IsHostileToBothActiveSides(engagement, candidate))
                return;

            SynchronizeReinforcementAtContact(engagement, candidate);
            engagement.AddParticipant(candidate, currentHour, role);
            return;
        }

        _hourlyTacticalRegistrations.TryGetValue(engagement, out var registration);
        var built = registration?.PreparedBattle;
        // Une relance en attente reçoit encore le contexte d’arrivée du premier essai.
        Province? arrivalOrigin = arrived && engagement.Type == EngagementType.ProvinceBattle
            ? candidate.EnteredFrom
            : null;

        if (built is null || !EngagementBattleBuilder.TryPrepareReinforcement(
            built, candidate, _diplomacy, out var placements, out _, arrivalOrigin))
        {
            if (wait is null)
            {
                SynchronizeReinforcementAtContact(engagement, candidate);
                var transit = candidate.Transit;
                wait = new ReinforcementWait(
                    engagement,
                    transit is null ? null : (transit, transit.Origin, transit.Destination, transit.Progress),
                    arrived,
                    currentHour);
            }

            _reinforcementWaits[candidate] = wait with { LastAttemptHour = currentHour };
            return;
        }

        // La pose fait suite à l'admission. Vérifier tout le lot avant celle-ci.
        var companies = new HashSet<Company>(ReferenceEqualityComparer.Instance);
        foreach (var placement in placements)
        {
            if (!ReferenceEquals(placement.Company.ParentBattalion, placement.Battalion)
                || !ReferenceEquals(placement.Battalion.ParentDivision, candidate)
                || built.Battle.FindDeployment(placement.Company) is not null
                || !companies.Add(placement.Company))
            {
                throw new InvalidOperationException("The reinforcement contains an invalid company deployment.");
            }

            var sector = built.Layout.GetSector(placement.Cell);
            if (built.Map.GetSectorGeometry(sector) is not { } geometry
                || !geometry.Contains(placement.Point))
            {
                throw new InvalidOperationException("The reinforcement position does not belong to its sector.");
            }
        }

        engagement.AddParticipant(candidate, currentHour, role);
        if (wait is null)
            SynchronizeReinforcementAtContact(engagement, candidate);

        foreach (var placement in placements)
            EngagementBattleBuilder.PlacePreparedCompany(built, placement);

        registration?.Orchestrator.CommandStatus?.RegisterDivisionLinks(candidate);

        ClearReinforcementWait(candidate);
    }

    private static void SynchronizeReinforcementAtContact(Engagement engagement, Division candidate)
    {
        if (engagement.Type == EngagementType.MeetingEngagement)
        {
            SynchronizeDivisionToMeetingPoint(
                candidate, engagement.ConnectionA!, engagement.ConnectionProgress!.Value);
        }
    }

    private static bool IsExcludedFromEngagement(Division division) =>
        division.IsBroken
        || division.IsDissolved
        || division.HasNoDeployableManpower;

    private static bool IsCombatCapable(Division division) =>
        !IsExcludedFromEngagement(division)
        && division.Country is not null;

    private bool HasHostileParticipant(Engagement engagement, Division candidate) =>
        engagement.Participants.Any(participant =>
            !IsExcludedFromEngagement(participant)
            && ReferenceEquals(participant.CurrentEngagement, engagement)
            && AreHostile(candidate, participant));

    private bool IsHostileToBothActiveSides(Engagement engagement, Division candidate)
    {
        var hostileActive = engagement.Participants
            .Where(participant =>
                !IsExcludedFromEngagement(participant)
                && ReferenceEquals(participant.CurrentEngagement, engagement)
                && AreHostile(candidate, participant))
            .ToArray();

        for (int i = 0; i < hostileActive.Length; i++)
        {
            for (int j = i + 1; j < hostileActive.Length; j++)
            {
                if (AreHostile(hostileActive[i], hostileActive[j]))
                    return true;
            }
        }

        return false;
    }

    private List<Division> SelectBilateralParticipants(
        Province province,
        List<Division> involved,
        IReadOnlySet<Division> arrivals)
    {
        Country? seedA = null;
        Country? seedB = null;

        // 1. Si un affrontement arrivée vs unité stationnaire existe, ouvrir sur cette paire
        //    dans un ordre déterministe (contrôleur de province prioritaire en défense, puis Country.Id).
        var arrivingCountries = involved
            .Where(d => arrivals.Contains(d) && d.Country is not null)
            .Select(d => d.Country!)
            .DistinctBy(c => c.Id)
            .OrderBy(c => c.Id)
            .ToArray();

        int? controllerId = province.Controller?.Id;
        var stationaryCountries = involved
            .Where(d => !arrivals.Contains(d) && d.Country is not null)
            .Select(d => d.Country!)
            .DistinctBy(c => c.Id)
            .OrderBy(c => c.Id == controllerId ? 0 : 1)
            .ThenBy(c => c.Id)
            .ToArray();

        foreach (var stationary in stationaryCountries)
        {
            var hostileArriving = arrivingCountries.FirstOrDefault(
                arriving => _diplomacy.AreAtWar(arriving, stationary));

            if (hostileArriving is not null)
            {
                seedA = hostileArriving;
                seedB = stationary;
                break;
            }
        }

        // 2. Sinon (guerre sur place ou arrivées simultanées), ouvrir sur le contrôleur
        //    s'il participe avec un ennemi présent, sinon sur la plus petite paire d'identifiants.
        var allCountries = involved
            .Where(d => d.Country is not null)
            .Select(d => d.Country!)
            .DistinctBy(c => c.Id)
            .OrderBy(c => c.Id)
            .ToArray();

        if (seedA is null || seedB is null)
        {
            var orderedSeeds = allCountries
                .OrderBy(c => c.Id == controllerId ? 0 : 1)
                .ThenBy(c => c.Id)
                .ToArray();

            foreach (var first in orderedSeeds)
            {
                var enemy = allCountries.FirstOrDefault(
                    other => other.Id != first.Id && _diplomacy.AreAtWar(first, other));

                if (enemy is not null)
                {
                    seedA = first;
                    seedB = enemy;
                    break;
                }
            }
        }

        if (seedA is null || seedB is null)
            return new List<Division>();

        // 3. Agréger deux coalitions bipartites sans hostilité interne :
        //    un tiers en guerre contre les deux camps (guerre triangulaire) ou contre aucun
        //    reste hors de cet engagement et attendra son tour.
        var sideA = new List<Country> { seedA };
        var sideB = new List<Country> { seedB };

        foreach (var country in allCountries)
        {
            if (country.Id == seedA.Id || country.Id == seedB.Id)
                continue;

            bool hostileToAnyA = sideA.Any(a => _diplomacy.AreAtWar(country, a));
            bool hostileToAllA = sideA.All(a => _diplomacy.AreAtWar(country, a));
            bool hostileToAnyB = sideB.Any(b => _diplomacy.AreAtWar(country, b));
            bool hostileToAllB = sideB.All(b => _diplomacy.AreAtWar(country, b));

            if (!hostileToAnyA && hostileToAllB)
                sideA.Add(country);
            else if (!hostileToAnyB && hostileToAllA)
                sideB.Add(country);
        }

        var selectedIds = new HashSet<int>(sideA.Select(c => c.Id).Concat(sideB.Select(c => c.Id)));
        return involved
            .Where(division => division.Country is not null && selectedIds.Contains(division.Country.Id))
            .ToList();
    }

    private bool TryGetValidReinforcementWait(
        Division division, [NotNullWhen(true)] out ReinforcementWait? wait)
    {
        if (_reinforcementWaits.TryGetValue(division, out wait)
            && wait.Engagement.IsActive
            && !division.IsEngaged
            && !IsExcludedFromEngagement(division)
            && HasHostileParticipant(wait.Engagement, division))
        {
            if (wait.Contact is { } contact)
            {
                // Relire la position retenue, sans reconstituer le déplacement du tick précédent.
                if (ReferenceEquals(division.Transit, contact.Transit)
                    && ReferenceEquals(contact.Transit.Origin, contact.Origin)
                    && ReferenceEquals(contact.Transit.Destination, contact.Destination)
                    && contact.Transit.Progress == contact.Progress)
                {
                    return true;
                }
            }
            else if (division.Transit is null
                && ReferenceEquals(division.CurrentProvince, wait.Engagement.Province))
            {
                return true;
            }
        }

        wait = null;
        return false;
    }

    internal bool IsWaitingForReinforcement(Division division) =>
        TryGetValidReinforcementWait(division, out _);

    internal void ClearReinforcementWait(Division division) =>
        _reinforcementWaits.Remove(division);

    internal void OnDivisionDissolved(Division division) =>
        ClearReinforcementWait(division);

    internal bool IsInPreparedTacticalEngagement(Division division) =>
        division.CurrentEngagement is { IsActive: true } engagement
        && _hourlyTacticalRegistrations.TryGetValue(engagement, out var registration)
        && registration.PreparedBattle is not null;

    internal bool ShouldAdvanceDivisionMovement(Division division)
    {
        if (IsWaitingForReinforcement(division))
            return false;

        // Un trajet déjà achevé peut être finalisé dès la libération, sans débit supplémentaire.
        bool wasWaiting = _reinforcementWaits.Remove(division);
        return !wasWaiting || division.Transit is not { IsCompleted: true };
    }

    private void AddReinforcementsToTransitEngagements(
    IEnumerable<Division> candidates,
    long currentHour)
    {
        foreach (Division candidate in candidates)
        {
            if (candidate.Transit == null
                || candidate.IsEngaged
                || IsExcludedFromEngagement(candidate))
            {
                continue;
            }

            if (TryGetValidReinforcementWait(candidate, out var wait))
            {
                // La relance vise le contact retenu, pas l'intervalle de mouvement du tick.
                TryAdmitReinforcement(wait.Engagement, candidate, wait.Arrived, currentHour, wait);
                continue;
            }

            TransitState transit = candidate.Transit!;

            var route = (
                From: transit.Origin,
                To: transit.Destination
            );

            if (!_activeMeetingEngagements.TryGetValue(
                route,
                out var meetings))
            {
                continue;
            }


            Engagement? firstEncounter = null;
            double firstContactTime = double.PositiveInfinity;

            foreach (Engagement engagement in meetings)
            {
                if (engagement.WasExtractedBeforeEnd(candidate))
                    continue;
                bool facesEnemy = _activeTacticalBattles.ContainsKey(engagement)
                    ? HasHostileParticipant(engagement, candidate)
                    : engagement.Participants.Any(participant =>
                    !IsExcludedFromEngagement(participant) && AreHostile(candidate, participant));

                if (!facesEnemy)
                    continue;

                if (!TryGetTransitContactTime(
                        candidate.Transit,
                        engagement,
                        out double contactTime))
                {
                    continue;
                }

                // Si plusieurs combats sont sur la liaison,
                // rejoindre le premier rencontré pendant le tick.
                if (contactTime < firstContactTime)
                {
                    firstEncounter = engagement;
                    firstContactTime = contactTime;
                }
            }

            if (firstEncounter == null)
                continue;

            TryAdmitReinforcement(firstEncounter, candidate, arrived: false, currentHour);
        }
    }

    public void DetectTransitEngagements(
    IEnumerable<Division> divisions,
    long currentHour)
    {
        var candidates = divisions
            .Where(division =>
                division.Transit != null
                && !division.IsEngaged
                && !IsExcludedFromEngagement(division)
                && !division.IsRetreating)
            .ToList();

        // Priorité aux combats qui existaient déjà.
        AddReinforcementsToTransitEngagements(candidates, currentHour);

        // Créer les nouvelles rencontres.
        DetectNewTransitEngagements(candidates, currentHour);

        // Une troisième division peut atteindre un combat
        // créé pendant ce même tick.
        AddReinforcementsToTransitEngagements(candidates, currentHour);
    }

    public void DetectNewTransitEngagements(
    IReadOnlyList<Division> moving,
    long currentHour)
    {

        for (int i = 0; i < moving.Count; i++)
        {
            for (int j = i + 1;
                j < moving.Count;
                j++)
            {
                Division first =
                    moving[i];

                Division second =
                    moving[j];

                if (first.IsEngaged
                    || second.IsEngaged
                    || first.Transit is null
                    || second.Transit is null
                    || IsWaitingForReinforcement(first)
                    || IsWaitingForReinforcement(second))
                {
                    continue;
                }

                if (!AreHostile(
                        first,
                        second))
                {
                    continue;
                }

                if (!AreTravellingOppositeDirections(
                        first,
                        second))
                {
                    continue;
                }

                if (!TryCalculateMeetingPoint(
                        first,
                        second,
                        out Province connectionA,
                        out Province connectionB,
                        out  double contactProgress))
                {
                    continue;
                }

                Province battlefieldProvince =
                    BattleTerrainResolver.ResolveMeetingProvince(
                        connectionA,
                        connectionB,
                        contactProgress);

                if (_activeBattlefieldEngagements.TryGetValue(
                        battlefieldProvince,
                        out Engagement? existing))
                {
                    TryMergeTransitPairIntoBattlefieldEngagement(
                        existing,
                        battlefieldProvince,
                        first,
                        second,
                        currentHour);
                    continue;
                }

                 SynchronizeDivisionToMeetingPoint(
                    first,
                    connectionA,
                    contactProgress
                );

                SynchronizeDivisionToMeetingPoint(
                    second,
                    connectionA,
                    contactProgress
                );

                var engagement =
                    new Engagement(
                        _nextEngagementId++,
                        currentHour,
                        connectionA,
                        connectionB,
                        contactProgress
                    );

                engagement.AddParticipant(
                    first,
                    currentHour
                );

                engagement.AddParticipant(
                    second,
                    currentHour
                );

                RegisterEngagement(engagement);
            }
        }
    }

    internal bool TryGetActiveBattlefieldEngagement(
        Province province,
        [NotNullWhen(true)] out Engagement? engagement)
    {
        ArgumentNullException.ThrowIfNull(province);
        return _activeBattlefieldEngagements.TryGetValue(province, out engagement);
    }

    internal bool HasActiveMeetingOnRoute(Province from, Province to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        return _activeMeetingEngagements.ContainsKey((from, to));
    }

    private void TryMergeTransitPairIntoBattlefieldEngagement(
        Engagement existing,
        Province battlefieldProvince,
        Division first,
        Division second,
        long currentHour)
    {
        bool firstEligible = !existing.WasExtractedBeforeEnd(first);
        bool secondEligible = !existing.WasExtractedBeforeEnd(second);
        bool firstHostile = firstEligible && HasHostileParticipant(existing, first);
        bool secondHostile = secondEligible && HasHostileParticipant(existing, second);

        if (!firstHostile && !secondHostile)
            return;

        if (existing.Type == EngagementType.MeetingEngagement)
            PromoteMeetingToProvinceBattle(existing);

        if (firstHostile)
            AdmitTransitDivisionIntoProvinceBattle(existing, battlefieldProvince, first, currentHour);

        if (secondHostile || (secondEligible && HasHostileParticipant(existing, second)))
            AdmitTransitDivisionIntoProvinceBattle(existing, battlefieldProvince, second, currentHour);

        if (!firstHostile && firstEligible && HasHostileParticipant(existing, first))
            AdmitTransitDivisionIntoProvinceBattle(existing, battlefieldProvince, first, currentHour);
    }

    private void AdmitTransitDivisionIntoProvinceBattle(
        Engagement engagement,
        Province battlefieldProvince,
        Division division,
        long currentHour)
    {
        if (division.IsEngaged || IsExcludedFromEngagement(division) || division.IsRetreating || division.Transit is null)
            return;

        division.EnterProvinceFromTransit(battlefieldProvince);
        TryAdmitReinforcement(
            engagement,
            division,
            arrived: division.EnteredFrom is not null,
            currentHour);
    }

    private void PromoteMeetingToProvinceBattle(Engagement engagement)
    {
        if (!engagement.IsActive || engagement.Type != EngagementType.MeetingEngagement)
            return;

        Province a = engagement.ConnectionA!;
        Province b = engagement.ConnectionB!;

        RemoveMeetingFromRoute(a, b, engagement);
        if (!ReferenceEquals(a, b))
            RemoveMeetingFromRoute(b, a, engagement);

        engagement.PromoteToProvinceBattle();

        Province province = engagement.BattlefieldProvince;
        foreach (var participant in engagement.Participants)
        {
            if (ReferenceEquals(participant.CurrentEngagement, engagement)
                && participant.Transit is not null)
            {
                participant.EnterProvinceFromTransit(province);
            }
        }

        // Libérer les attentes en transit attachées à l'ancienne rencontre pour éviter tout gel.
        List<Division>? staleTransitWaits = null;
        foreach (var (waitingDivision, wait) in _reinforcementWaits)
        {
            if (ReferenceEquals(wait.Engagement, engagement) && wait.Contact is not null)
            {
                staleTransitWaits ??= new List<Division>();
                staleTransitWaits.Add(waitingDivision);
            }
        }

        if (staleTransitWaits is not null)
        {
            for (int i = 0; i < staleTransitWaits.Count; i++)
                _reinforcementWaits.Remove(staleTransitWaits[i]);
        }
    }


    private static bool AreTravellingOppositeDirections(
    Division first,
    Division second)
    {
        if (first.Transit == null
            || second.Transit == null)
        {
            return false;
        }

        return
            ReferenceEquals(
                first.Transit.Origin,
                second.Transit.Destination
            )
            &&
            ReferenceEquals(
                first.Transit.Destination,
                second.Transit.Origin
            );
    }

    public void ProcessEngagements(long currentHour)
    {
        ProcessEngagements(currentHour, divisions: null, infrastructureLinks: null);
    }

    internal void ProcessEngagements(
        long currentHour,
        IReadOnlyList<Division>? divisions,
        IReadOnlyList<InfrastructureLink>? infrastructureLinks)
   {
    // Validation complete des engagements tactiques
    // AVANT le traitement d'une bataille historique.
    // Une phase tactique manquante ne doit pas provoquer
    // une mutation partielle d'autres engagements.
    EnsureTacticalHoursReady(currentHour);

    _endedThisTick.Clear();

    foreach (var engagement in _activeEngagements.ToArray())
    {
        if (_activeTacticalBattles.ContainsKey(engagement))
        {
            // IMPORTANT :
            // Les pertes tactiques ont deja ete appliquees
            // directement aux compagnies avant cet appel.
            //
            // Aucun appel au calcul de puissance,
            // de pertes humaines, de pertes de chars
            // ou de pertes d'organisation legacy.
            _lastTacticalProcessedHour[engagement] =
                currentHour;

            var participants = engagement.Participants
                .Where(d => ReferenceEquals(
                    d.CurrentEngagement, engagement))
                .ToList();

            ApplyTacticalBattlefieldControl(engagement);

            var depleted = DissolveOrDeferDepletedParticipants(
                engagement,
                participants,
                isTactical: true);

            ApplyValidatedTacticalDepartures(
                engagement,
                participants,
                currentHour,
                divisions,
                infrastructureLinks);

            // Conserver le traitement operationnel
            // de fin de bataille : vainqueur,
            // historique et liberation des divisions.
            ResolveEngagementIfPossible(
                engagement,
                participants,
                currentHour);

            FinalizeDissolvedParticipants(depleted);

            continue;
        }

        // Une bataille sans simulation tactique
        // conserve temporairement l'ancien moteur.
        _legacyProcessedEngagements.Add(engagement);

        ProcessEngagementTick(
            engagement,
            currentHour);
    }
}


    private CombatPowerProfile CalculateDivisionEffectiveCombatPower(
    Division division,
    Engagement engagement)
    {
        FormationResourceTotals resources =
            division.GetCurrentResourceTotals();

        CombatPowerProfile physicalPower = 
        CompositionCombatPowerCalculator.Calculate(
            resources
        );

        CombatPowerProfile terrainAdjustedPower =
            CombatTerrainModifier.Apply(
                physicalPower,
                engagement.BattleTerrain
        );

        CombatFuelDemandProfile fuelDemand = 
        CompositionCombatFuelCalculator.Calculate(
            resources
        );

        double requestedFuel =
            fuelDemand.Total;

        double consumedFuel =
            division.ConsumeFuel(
                requestedFuel
            );

        double fuelSatisfaction =
            requestedFuel <= 0
            ? 1.0
            : Math.Clamp(
                consumedFuel
                / requestedFuel,
                0.0,
                1.0
            );

        CombatPowerProfile fuelAdjustedPower = 
            CombatFuelModifier.Apply(
                terrainAdjustedPower,
                fuelSatisfaction
            );


     
            return fuelAdjustedPower;
    }

    private void ProcessEngagementTick(
    Engagement engagement,
    long currentHour)
    {
        var participants =
            engagement.Participants
                .Where(
                    division =>
                        ReferenceEquals(
                            division.CurrentEngagement,
                            engagement
                        )
                )
                .ToList();

        if (participants.Count < 2)
        {
            var depletedSingle = DissolveOrDeferDepletedParticipants(
                engagement,
                participants,
                isTactical: false);

            ResolveEngagementIfPossible(
                engagement,
                participants,
                currentHour
            );

            FinalizeDissolvedParticipants(depletedSingle);

            return;
        }

        // =========================================================
        // PHASE 1
        // Calcul de la puissance effective de chaque division.
        //
        // Rien n'est encore appliqué aux participants.
        // =========================================================

        var combatPowers =
            new Dictionary<Division, CombatPowerProfile>();

        // Première phase :
        // calcul simultané de la puissance disponible.
        foreach (var division in participants)
        {
            if (division.IsBroken)
            {
                combatPowers[division] = new CombatPowerProfile(
                    SmallArms : 0,
                    Artillery : 0,
                    Armored : 0
                );

                continue;
            }

            combatPowers[division] =
                CalculateDivisionEffectiveCombatPower(
                    division,
                    engagement
                );
        }

                // Toutes les puissances ont été calculées.
        // Aucun stock humain ou matériel n'a encore
        // subi les pertes de ce tick.
        var countrySummaries =
            BuildCountryCombatSummaries(
                participants,
                combatPowers
            );
  

        // =========================================================
        // PHASE 2
        // Calcul de toutes les conséquences du combat.
        //
        // Toujours aucune modification réelle des divisions.
        // =========================================================

        var organizationLosses =
            new Dictionary<Division, double>();

        var personnelLosses = 
            new Dictionary<Division,PersonnelCasualtyReport>();

        var tankLossExpectations =
            new Dictionary<  Division, TankLossExpectation>();

        var tankCrewPositions =
            new Dictionary< Division,int>();

        // Deuxième phase :
        // calcul des pertes d'organisation.
        foreach (var division in participants)
        {
            tankLossExpectations[division] = TankLossExpectation.None;
            tankCrewPositions[division] = 0;

            if (division.IsBroken
                || division.Country == null)
            {
                organizationLosses[division] = 0;

                personnelLosses[division] = PersonnelCasualtyReport.None;

                continue;
            }

    
    // Toutes les divisions actives d'un même pays
    // partagent la même pression ennemie de départ.
    CountryCombatSummary summary =
        countrySummaries[division.Country.Id];

    // Aucun pays hostile actif :
    if (summary.HostileDivisionCount == 0)
    {
        organizationLosses[division] = 0;

        personnelLosses[division] =
            PersonnelCasualtyReport.None;

        continue;
    }

    int friendlyTargets = summary.FriendlyTargets;

    if (friendlyTargets <= 0)
    {
        organizationLosses[division] = 0;

        personnelLosses[division] =
            PersonnelCasualtyReport.None;

        continue;
    }

    // Même formule qu'avant, mais pression
    // ennemie calculée une seule fois par pays.
    organizationLosses[division] = Math.Round(
        summary.HostilePressure / friendlyTargets,
        2
    );

    // Conserver séparément les composantes :
    // elles interviennent différemment dans
    // les pertes humaines et matérielles.
    var hostilePowerPerTarget =
        new CombatPowerProfile(
            SmallArms:
                summary.HostileSmallArms / friendlyTargets,

            Artillery:
                summary.HostileArtillery / friendlyTargets,

            Armored:
                summary.HostileArmored / friendlyTargets
        );


        FormationResourceTotals resources = division.GetCurrentResourceTotals();


        int crewedTanks =
            Math.Min(
                resources
                    .Tanks
                    .Operational,

                resources.Personnel.Available
                / TankCrewCasualtyCalculator
                    .CrewSize
            );

        int crewPositions =
            crewedTanks
            * TankCrewCasualtyCalculator
                .CrewSize;

        tankCrewPositions[division] = crewPositions;

        int generalExposedManpower =
            Math.Max(
                0,
                resources
                    .Personnel
                    .Available
                - crewPositions
            );


        // -----------------------------------------------------
        // Calcul des pertes humaines.
        //
        // IMPORTANT :
        // elles ne sont toujours PAS appliquées ici.
        // -----------------------------------------------------

        personnelLosses[division] = PersonnelCasualtyCalculator.Calculate(
                hostilePowerPerTarget,generalExposedManpower
            );

        tankLossExpectations[division] = 
            TankLossCalculator.Calculate(
                hostilePowerPerTarget,
                crewedTanks
            );

        }



    // =========================================================
    // PHASE 3
    // Application simultanée des résultats.
    //
    // Tout a été calculé à partir de l'état du début du tick.
    // =========================================================

        foreach (var pair in organizationLosses)
        {
            pair.Key.LoseOrganization(
                pair.Value
            );
        }

        var tankLossResults = new Dictionary<Division, TankLossResult>();

        foreach (var pair in tankLossExpectations)
        {
            tankLossResults[pair.Key] = pair.Key.ApplyExpectedTankLosses(
                pair.Value
            );
        }

        foreach (var division in participants)
        {
            PersonnelCasualtyReport generalLosses = 
                personnelLosses[
                    division
                ];

            TankLossResult tankLosses = 
                tankLossResults[
                    division
                ];

            PersonnelCasualtyReport crewLosses =
            TankCrewCasualtyCalculator
                .Calculate(
                    tankLosses,
                    tankCrewPositions[
                        division
                    ]
                );

            var combinedLosses =
            new PersonnelCasualtyReport(
                KilledInAction:
                    generalLosses.KilledInAction
                    + crewLosses.KilledInAction,

                WoundedInAction:
                    generalLosses.WoundedInAction
                    + crewLosses.WoundedInAction,

                MissingOrCaptured:
                    generalLosses.MissingOrCaptured
                    + crewLosses.MissingOrCaptured
            );

            division.ApplyPersonnelCasualties(
                combinedLosses
                );
        }

    // =========================================================
    // PHASE 4
    // Vérification de la fin éventuelle de l'engagement.
    // =========================================================

        var depleted = DissolveOrDeferDepletedParticipants(
            engagement,
            participants,
            isTactical: false);

        ResolveEngagementIfPossible(
            engagement,
            participants,
            currentHour
        );

        FinalizeDissolvedParticipants(depleted);
    }

    private sealed record Withdrawal(Division Division, Province Destination, MovementPlan Plan,
        IReadOnlyList<Division> Divisions);

    private readonly Dictionary<Engagement, Withdrawal> _withdrawals =
        new(ReferenceEqualityComparer.Instance);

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

    internal static Province? SelectSafeExitProvince(
        Engagement engagement,
        Division division,
        IReadOnlyList<Division> divisions,
        DiplomacySystem diplomacy)
    {
        ArgumentNullException.ThrowIfNull(engagement);
        ArgumentNullException.ThrowIfNull(division);
        ArgumentNullException.ThrowIfNull(divisions);
        ArgumentNullException.ThrowIfNull(diplomacy);

        if (engagement.Type != EngagementType.ProvinceBattle
            || engagement.Province is not { } origin
            || division.Country is not { } country)
        {
            return null;
        }

        if (engagement.GetEntryProvince(division) is { } entry
            && IsSafeExitProvince(origin, entry, country, divisions, diplomacy))
        {
            return entry;
        }

        Province? best = null;
        foreach (var neighbour in origin.Neighbours)
        {
            if (!IsSafeExitProvince(origin, neighbour, country, divisions, diplomacy))
                continue;

            if (best is null || neighbour.Id < best.Id)
                best = neighbour;
        }

        return best;
    }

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
            || engagement.Province is not { } origin
            || !_hourlyTacticalRegistrations.TryGetValue(engagement, out var entry)
            || entry.PreparedBattle is null || unit.Country is null
            || !engagement.Participants.Any(d => ReferenceEquals(d, unit))
            || !CanDivisionPhysicallyDepart(engagement, origin, unit, order.Destination, order.Plan, order.Divisions))
        {
            return false;
        }

        // Tous les participants actifs doivent appartenir à la liste connue du moteur.
        foreach (var participant in engagement.Participants)
        {
            if (!ReferenceEquals(participant.CurrentEngagement, engagement))
                continue;

            if (participant.IsBroken || participant.IsInTransit || participant.IsRetreating
                || !ReferenceEquals(participant.CurrentProvince, origin)
                || !order.Divisions.Any(other => ReferenceEquals(other, participant)))
            {
                return false;
            }
        }

        return true;

    }

    private bool CanDivisionPhysicallyDepart(
        Engagement engagement,
        Province origin,
        Division unit,
        Province destination,
        MovementPlan plan,
        IReadOnlyList<Division> divisions)
    {
        return unit.Country is not null
            && !unit.IsBroken && !unit.IsInTransit && !unit.IsRetreating
            && ReferenceEquals(unit.CurrentEngagement, engagement)
            && ReferenceEquals(unit.CurrentProvince, origin)
            && plan.DurationHours > 0
            && double.IsFinite(plan.FuelPerHour)
            && plan.FuelPerHour >= 0
            && IsSafeExitProvince(origin, destination, unit.Country, divisions, _diplomacy);
    }


    private void ApplyTacticalBattlefieldControl(Engagement engagement)
    {
        if (engagement.Type != EngagementType.ProvinceBattle
            || engagement.Province is not { } province
            || !_hourlyTacticalRegistrations.TryGetValue(engagement, out var registration)
            || registration.SectorControl is not { } sectorControl)
        {
            return;
        }

        if (sectorControl.Control.BattlefieldGauge.Controller is { } controller
            && !ReferenceEquals(province.Controller, controller))
        {
            province.ChangeController(controller);
        }
    }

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

        private List<Division>? DissolveOrDeferDepletedParticipants(
        Engagement engagement,
        List<Division> participants,
        bool isTactical)
    {
        List<Division>? depleted = null;

        for (int i = participants.Count - 1; i >= 0; i--)
        {
            var candidate = participants[i];
            if (!candidate.HasNoDeployableManpower)
                continue;

            depleted ??= new List<Division>();
            depleted.Add(candidate);
            participants.RemoveAt(i);
        }

        if (depleted is null)
            return null;

        bool battleContinues = CountCapableCountries(participants) > 1;
        if (!battleContinues)
            return depleted;

        _hourlyTacticalRegistrations.TryGetValue(engagement, out var registration);
        for (int i = 0; i < depleted.Count; i++)
        {
            var unit = depleted[i];
            unit.LeaveEngagement(engagement);
            engagement.MarkExtracted(unit);
            if (isTactical)
                registration?.Orchestrator.ExtractDivision(unit);
            ClearReinforcementWait(unit);
            unit.Dissolve();
        }

        return depleted;
    }

    private void FinalizeDissolvedParticipants(List<Division>? depleted)
    {
        if (depleted is null)
            return;

        for (int i = 0; i < depleted.Count; i++)
        {
            var unit = depleted[i];
            if (unit.IsDissolved)
                continue;

            ClearReinforcementWait(unit);
            unit.Dissolve();
        }
    }


    private static int CountCapableCountries(IEnumerable<Division> divisions)
    {
        return divisions
            .Where(IsCombatCapable)
            .Select(d => d.Country!.Id)
            .Distinct()
            .Take(2)
            .Count();
    }

    private void ResolveEngagementIfPossible(
    Engagement engagement,
    IReadOnlyCollection<Division> participants,
    long currentHour)
    {
        var combatCapableCountries =
            participants
                .Where(IsCombatCapable)
                .Select(
                    division =>
                        division.Country!
                )
                .GroupBy(
                    country =>
                        country.Id
                )
                .Select(
                    group =>
                        group.First()
                )
                .ToList();

        if (combatCapableCountries.Count > 1)
            return;

        Country? winner =
            combatCapableCountries.Count == 1
                ? combatCapableCountries[0]
                : null;

        if (!engagement.End(winner, currentHour))
            return;
        
        UnregisterEndedEngagement(engagement);

        History.Add(
            BuildBattleReport(engagement)
        );
        
        _endedThisTick.Add(
            engagement
        );

        foreach (var division
                in engagement.Participants)
        {
            if (!ReferenceEquals(division.CurrentEngagement, engagement))
                continue;
            
            division.LeaveEngagement(
                engagement
            );

            // Pour l'instant, aucun participant ne
            // poursuit automatiquement son ancien ordre.
            division.ClearPlannedRoute();
        }
    }


    private static bool TryCalculateMeetingPoint(
    Division first,
    Division second,
    out Province connectionA,
    out Province connectionB,
    out double progressFromA)
    {
        connectionA = null!;
        connectionB = null!;
        progressFromA = 0;

        if (first.Transit == null
            || second.Transit == null)
        {
            return false;
        }

        TransitState firstTransit =
            first.Transit;

        TransitState secondTransit =
            second.Transit;

        if (!AreTravellingOppositeDirections(
                first,
                second))
        {
            return false;
        }

        // Référentiel déterministe :
        // la province ayant l'ID le plus petit = A.
        if (firstTransit.Origin.Id
            < firstTransit.Destination.Id)
        {
            connectionA =
                firstTransit.Origin;

            connectionB =
                firstTransit.Destination;
        }
        else
        {
            connectionA =
                firstTransit.Destination;

            connectionB =
                firstTransit.Origin;
        }

        double firstPrevious =
            GetProgressInReference(
                firstTransit,
                connectionA,
                previous: true
            );

        double firstCurrent =
            GetProgressInReference(
                firstTransit,
                connectionA,
                previous: false
            );

        double secondPrevious =
            GetProgressInReference(
                secondTransit,
                connectionA,
                previous: true
            );

        double secondCurrent =
            GetProgressInReference(
                secondTransit,
                connectionA,
                previous: false
            );

        double firstDelta =
            firstCurrent - firstPrevious;

        double secondDelta =
            secondCurrent - secondPrevious;

        double relativeMovement =
            firstDelta - secondDelta;

        if (Math.Abs(relativeMovement)
            < 0.000001)
        {
            return false;
        }

        double tickFraction =
            (secondPrevious - firstPrevious)
            / relativeMovement;

        if (tickFraction < 0
            || tickFraction > 1)
        {
            return false;
        }

        double contactPosition =
            firstPrevious
            + firstDelta * tickFraction;

        if (contactPosition < 0
            || contactPosition > 1)
        {
            return false;
        }

        progressFromA =
            Math.Clamp(
                contactPosition,
                0,
                1
            );

        return true;
    }


    private static double GetProgressInReference(
    TransitState transit,
    Province referenceOrigin,
    bool previous)
    {
        double progress =
            previous
                ? transit.PreviousProgress
                : transit.Progress;

        if (ReferenceEquals(
                transit.Origin,
                referenceOrigin))
        {
            return progress;
        }

        return 1.0 - progress;
    }

    private static void SynchronizeDivisionToMeetingPoint(
    Division division,
    Province connectionA,
    double progressFromA)
    {
        if (division.Transit == null)
            return;

        TransitState transit =
            division.Transit;

        double progressInOwnDirection =
            ReferenceEquals(
                transit.Origin,
                connectionA
            )
                ? progressFromA
                : 1.0 - progressFromA;

        transit.SynchronizeProgress(
            progressInOwnDirection
        );
    }

    private Dictionary<Division, EngagementRole> DetermineProvinceBattleRoles(
        IReadOnlyCollection<Division> participants,
        IReadOnlySet<Division> arrivals)
    {
        var roles =
            participants.ToDictionary(
                division => division,
                _ => EngagementRole.None
            );

        var arriving =
            participants
                .Where(arrivals.Contains)
                .ToList();

        var stationary =
            participants
                .Where(
                    division =>
                        !arrivals.Contains(division)
                )
                .ToList();

        Country? attackerCountry = null;
        Country? defenderCountry = null;

        foreach (var arrivingDivision in arriving)
        {
            foreach (var stationaryDivision in stationary)
            {
                if (!AreHostile(
                        arrivingDivision,
                        stationaryDivision))
                {
                    continue;
                }

                attackerCountry =
                    arrivingDivision.Country;

                defenderCountry =
                    stationaryDivision.Country;

                break;
            }

            if (attackerCountry != null
                && defenderCountry != null)
            {
                break;
            }
        }

        // Aucun affrontement arrivée vs unité stationnaire :
        // on n'invente pas de rôles.
        if (attackerCountry == null
            || defenderCountry == null)
        {
            return roles;
        }

        foreach (var division in participants)
        {
            if (division.Country == null)
                continue;

            if (division.Country.Id
                == attackerCountry.Id)
            {
                roles[division] =
                    EngagementRole.Attacker;

                continue;
            }

            if (division.Country.Id
                == defenderCountry.Id)
            {
                roles[division] =
                    EngagementRole.Defender;
            }
        }

        return roles;
    }



    private static bool IsOnSameConnection(
    TransitState transit,
    Province a,
    Province b)
    {
        return
            (ReferenceEquals(transit.Origin, a)
            && ReferenceEquals(transit.Destination, b))
            ||
            (ReferenceEquals(transit.Origin, b)
            && ReferenceEquals(transit.Destination, a));
    }

    private static bool TryGetTransitContactTime(
        TransitState transit,
        Engagement engagement,
        out double contactTime)
    {
        const double tolerance = 0.000001;

        contactTime = 0;

        if (engagement.ConnectionA == null
            || engagement.ConnectionB == null
            || engagement.ConnectionProgress == null)
        {
            return false;
        }

        if (!IsOnSameConnection(
                transit,
                engagement.ConnectionA,
                engagement.ConnectionB))
        {
            return false;
        }

        double previous = GetProgressInReference(
            transit,
            engagement.ConnectionA,
            previous: true
        );

        double current = GetProgressInReference(
            transit,
            engagement.ConnectionA,
            previous: false
        );

        double battlePosition =
            engagement.ConnectionProgress.Value;

        double movement = current - previous;

        // Une division déjà exactement au contact
        // peut rejoindre le combat même sans déplacement.
        if (Math.Abs(movement) <= tolerance)
        {
            return Math.Abs(previous - battlePosition)
                <= tolerance;
        }

        double fraction =
            (battlePosition - previous) / movement;

        if (fraction < -tolerance
            || fraction > 1 + tolerance)
        {
            return false;
        }

        contactTime = Math.Clamp(fraction, 0, 1);

        return true;
    }

    private static BattleReport BuildBattleReport(
        Engagement engagement)
    {
        var participantReports =
            engagement.Participants
                .Select(division =>
                    new ParticipantBattleReport(
                        DivisionName: division.Name,
                        CountryId: division.Country?.Id,
                        CountryName:
                            division.Country?.Name ?? "Unknown",
                        Role: engagement.GetRole(division),
                        JoinedAtHour:
                            engagement.GetJoinHour(division),
                        Initial:
                            engagement.GetInitialSnapshot(division),
                        Final:
                            ParticipantBattleSnapshot.Capture(division)
                    )
                )
                .ToArray();

        string location =
            engagement.Type == EngagementType.ProvinceBattle
                ? engagement.Province?.Name ?? "Unknown"
                : $"{engagement.ConnectionA?.Name}" +
                $" ↔ {engagement.ConnectionB?.Name}";

        return new BattleReport(
            EngagementId: engagement.Id,
            Type: engagement.Type,
            Location: location,
            Terrain: engagement.BattleTerrain,
            StartHour: engagement.StartHour,
            EndHour: engagement.EndHour
                ?? throw new InvalidOperationException("Cannot report an active engagement."),
            WinnerCountryId: engagement.WinnerCountry?.Id,
            WinnerCountryName: engagement.WinnerCountry?.Name,
            Participants: participantReports
        );
    }


        
    private Dictionary<int, CountryCombatSummary> BuildCountryCombatSummaries(
            IReadOnlyList<Division> participants,
            IReadOnlyDictionary<Division, CombatPowerProfile>
                combatPowers)
    {
        // Une division représentative par pays
        // et le nombre de divisions non rompues.
        var representatives = new Dictionary<int, Division>();
        var friendlyCounts = new Dictionary<int, int>();

        foreach (var division in participants)
        {
            if (division.IsBroken || division.Country == null)
                continue;

            int countryId = division.Country.Id;

            if (friendlyCounts.TryGetValue(
                countryId, out int count))
            {
                friendlyCounts[countryId] = count + 1;
            }
            else
            {
                friendlyCounts.Add(countryId, 1);
                representatives.Add(countryId, division);
            }
        }

        var summaries =
            new Dictionary<int, CountryCombatSummary>(
                friendlyCounts.Count);

        // Ce calcul est effectué une fois par pays,
        // et non une fois par division.
        foreach (var pair in representatives)
        {
            int countryId = pair.Key;
            Division representative = pair.Value;

            // Conserve l'ordre original des participants
            // et les règles diplomatiques existantes.
            var hostileDivisions = participants
                .Where(other =>
                    !other.IsBroken &&
                    AreHostile(representative, other))
                .ToList();

            // Important : conserver les mêmes opérations
            // Sum que dans le code d'origine, notamment
            // pour les effets des arrondis.
            var summary = new CountryCombatSummary(
                FriendlyTargets: friendlyCounts[countryId],

                HostileDivisionCount: hostileDivisions.Count,

                HostilePressure: hostileDivisions.Sum(
                    other => combatPowers[other].Total),

                HostileSmallArms: hostileDivisions.Sum(
                    other => combatPowers[other].SmallArms),

                HostileArtillery: hostileDivisions.Sum(
                    other => combatPowers[other].Artillery),

                HostileArmored: hostileDivisions.Sum(
                    other => combatPowers[other].Armored)
            );

            summaries.Add(countryId, summary);
        }

        return summaries;
    }

    
    private void RegisterEngagement(Engagement engagement)
    {
        if (!engagement.IsActive)
            throw new InvalidOperationException(
                "Cannot register an ended engagement.");

        if (engagement.Type == EngagementType.ProvinceBattle)
        {
            if (engagement.Province is null)
                throw new InvalidOperationException(
                    "Province battle has no province.");

            RegisterBattlefieldProvince(engagement.BattlefieldProvince, engagement);
        }
        else if (engagement.Type == EngagementType.MeetingEngagement)
        {
            Province a = engagement.ConnectionA
                ?? throw new InvalidOperationException(
                    "Meeting engagement has no origin.");

            Province b = engagement.ConnectionB
                ?? throw new InvalidOperationException(
                    "Meeting engagement has no destination.");

            RegisterBattlefieldProvince(engagement.BattlefieldProvince, engagement);

            AddMeetingToRoute(a, b, engagement);

            if (!ReferenceEquals(a, b))
                AddMeetingToRoute(b, a, engagement);
        }
        else
        {
            throw new InvalidOperationException(
                "Unsupported engagement type.");
        }

        // Conserver l'historique intégral.
        _engagements.Add(engagement);

        // Les engagements restent dans l'ordre
        // croissant de leur création.
        _activeEngagements.Add(engagement);
    }

    private void AddMeetingToRoute(
        Province from,
        Province to,
        Engagement engagement)
    {
        var key = (From: from, To: to);

        if (!_activeMeetingEngagements.TryGetValue(
            key, out var meetings))
        {
            meetings = new List<Engagement>();
            _activeMeetingEngagements.Add(key, meetings);
        }

        meetings.Add(engagement);
    }

    private void UnregisterEndedEngagement(
        Engagement engagement)
    {
        if (engagement.IsActive)
            throw new InvalidOperationException(
                "Cannot unregister an active engagement.");

        if (!_activeEngagements.Remove(engagement))
            throw new InvalidOperationException(
                "Engagement missing from active list.");


        // Liberer les objets tactiques volumineux lorsqu'une
        // bataille se termine. Le mode historique reste
        // memorise dans _tacticalEngagements.
        _activeTacticalBattles.Remove(engagement);
        _lastTacticalProcessedHour.Remove(engagement);
        _hourlyTacticalRegistrations.Remove(engagement);

        UnregisterBattlefieldProvinces(engagement);

        if (engagement.Type == EngagementType.MeetingEngagement)
        {
            Province a = engagement.ConnectionA!;
            Province b = engagement.ConnectionB!;

            RemoveMeetingFromRoute(a, b, engagement);

            if (!ReferenceEquals(a, b))
                RemoveMeetingFromRoute(b, a, engagement);
        }
    }

    private void RegisterBattlefieldProvince(
        Province province,
        Engagement engagement)
    {
        if (!_activeBattlefieldEngagements.TryAdd(province, engagement))
        {
            throw new InvalidOperationException(
                "An active battle already exists here.");
        }
    }

    private void UnregisterBattlefieldProvinces(Engagement engagement)
    {
        Province province = engagement.BattlefieldProvince;

        if (!_activeBattlefieldEngagements.TryGetValue(
            province, out var indexed)
            || !ReferenceEquals(indexed, engagement))
        {
            throw new InvalidOperationException(
                "Battlefield province engagement index is inconsistent.");
        }

        _activeBattlefieldEngagements.Remove(province);
    }

    private void RemoveMeetingFromRoute(
        Province from,
        Province to,
        Engagement engagement)
    {
        var key = (From: from, To: to);

        if (!_activeMeetingEngagements.TryGetValue(
            key, out var meetings)
            || !meetings.Remove(engagement))
        {
            throw new InvalidOperationException(
                "Meeting engagement index is inconsistent.");
        }

        if (meetings.Count == 0)
            _activeMeetingEngagements.Remove(key);
    }

    /// <summary>
    /// Rattache explicitement une bataille préparée avec les réglages horaires standard.
    /// La jauge renvoyée est celle que le cycle horaire actualise.
    /// </summary>
    public EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        out TacticalBattlefieldControlGauge gauge)
    {
        return AttachPreparedTacticalBattle(preparation, battalionReserveMovement: null,
            allowAutomaticReinforcements: false, out gauge);
    }
    
    /// <summary>
    /// Avec un profil, les renforts restent automatiques par défaut.
    /// Le scénario peut les désactiver tout en exécutant les ordres reçus.
    /// </summary>
    internal EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        TacticalReactionMovementProfile? battalionReserveMovement = null,
        bool allowAutomaticReinforcements = true)
    {
        return AttachPreparedTacticalBattle(preparation, battalionReserveMovement,
            allowAutomaticReinforcements, out _);
    }

    private EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        TacticalReactionMovementProfile? battalionReserveMovement,
        bool allowAutomaticReinforcements,
        out TacticalBattlefieldControlGauge gauge)
    {
        var built = EngagementBattleBuilder.BuildPrepared(preparation);
        var battle = built.Battle;
        ulong baseSeed = TacticalHourlyCombatSettings.CombatSeed(
            built.Layout.Grid.Descriptor.ProvinceSeed,
            battle.Engagement.StartHour);
        var settings = TacticalHourlyCombatSettings.CreateDefault(
            baseSeed, battalionReserveMovement, allowAutomaticReinforcements);
        var perception = new TacticalPerceptionState(battle);

        // Le cycle horaire utilise la diplomatie courante de ce système.
        var orchestrator = new TacticalHourlyCombatOrchestrator(
            battle, built.Map, perception, built.Signatures, _diplomacy, settings);

        if (settings.EnableAutomaticReinforcements)
        {
            EngagementBattleBuilder.AssignInitialBattalionMissions(built);
            orchestrator.EnableAutomaticBattalionWithdrawals(built);
        }

        orchestrator.EnableDefaultCommandStatusReporting();

        if (settings.EnableAutomaticReinforcements)
        {
            orchestrator.EnableAutonomousDivisionRetreats(built);
        }        
        // Le même contrôle garde la mémoire des prises entre les heures.
        var control = new TacticalSectorOccupationControl(built.Map, _diplomacy);
        
        // L'attachement valide l'engagement et ouvre l'enregistrement de cette bataille.
        AttachTacticalBattle(battle);
        RegisterTacticalOrchestrator(orchestrator, (built, control));
        gauge = control.BattlefieldGauge;
        return built;
    }

    /// <summary>
    /// Confie definitivement un engagement actif
    /// au moteur tactique pour ses effets militaires.
    /// </summary>
    public void AttachTacticalBattle(TacticalBattle battle)
    {
        ArgumentNullException.ThrowIfNull(battle);

        var engagement = battle.Engagement;

        if (!engagement.IsActive
            || !_activeEngagements.Contains(engagement))
        {
            throw new InvalidOperationException(
                "Tactical battle must belong to an active engagement " +
                "managed by this system.");
        }

        if (_legacyProcessedEngagements.Contains(engagement))
        {
            throw new InvalidOperationException(
                "An engagement already processed by the legacy " +
                "engine cannot be switched mid-battle.");
        }

        if (_tacticalEngagements.Contains(engagement))
        {
            throw new InvalidOperationException(
                "A tactical battle is already attached.");
        }

        if (!_activeBattlefieldEngagements.TryGetValue(
                engagement.BattlefieldProvince, out var indexedOwner)
            || !ReferenceEquals(indexedOwner, engagement))
        {
            throw new InvalidOperationException(
                "Another active battle occupies this battlefield province.");
        }

        _activeTacticalBattles.Add(engagement, battle);
        _tacticalEngagements.Add(engagement);
    }

    /// <summary>
    /// Indique le moteur responsable d'un engagement connu.
    /// </summary>
    public EngagementCombatMode GetCombatMode(
        Engagement engagement)
    {
        ArgumentNullException.ThrowIfNull(engagement);

        if (!_engagements.Contains(engagement))
        {
            throw new InvalidOperationException(
                "Engagement does not belong to this system.");
        }

        return _tacticalEngagements.Contains(engagement)
            ? EngagementCombatMode.Tactical
            : EngagementCombatMode.LegacyOperational;
    }

    /// <summary>
    /// Valide toutes les batailles tactiques avant
    /// que le temps general de simulation n'avance.
    ///
    /// Aucun effet militaire n'est applique ici.
    /// </summary>
    public void EnsureTacticalHoursReady(long currentHour)
    {
        foreach (var pair in _activeTacticalBattles)
        {
            ValidateTacticalHour(
                pair.Key,
                pair.Value,
                currentHour);
        }
    }

    private void ValidateTacticalHour(
        Engagement engagement,
        TacticalBattle battle,
        long currentHour)
    {
        if (!ReferenceEquals(battle.Engagement, engagement)
            || !engagement.IsActive
            || !_activeEngagements.Contains(engagement))
        {
            throw new InvalidOperationException(
                "Inconsistent tactical engagement registration.");
        }

        if (currentHour < engagement.StartHour)
        {
            throw new ArgumentOutOfRangeException(
                nameof(currentHour));
        }

        if (_lastTacticalProcessedHour.TryGetValue(
            engagement, out long previous)
            && currentHour <= previous)
        {
            throw new InvalidOperationException(
                "Tactical engagement hour already processed.");
        }

        var participants = engagement.Participants
            .Where(d => ReferenceEquals(
                d.CurrentEngagement, engagement))
            .ToArray();

        // La fin d'une bataille peut etre geree
        // immediatement s'il ne reste qu'un camp capable
        // de combattre, sans demander une nouvelle salve.
        int capableCountries = CountCapableCountries(participants);

        if (capableCountries <= 1)
            return;

        // Chaque division encore engagee doit disposer
        // d'au moins une compagnie representee dans
        // la bataille tactique. Les renforts non deployes
        // ne doivent pas etre ignores silencieusement.
        var representedDivisions =
            new HashSet<Division>(
                ReferenceEqualityComparer.Instance);

        foreach (var deployment in battle.Deployments)
        {
            var division =
                deployment.Company.ParentBattalion?.ParentDivision;

            if (division is not null)
                representedDivisions.Add(division);
        }

        foreach (var division in participants)
        {
            if (!division.IsBroken
                && !representedDivisions.Contains(division))
            {
                throw new InvalidOperationException(
                    "An engaged division has no tactical deployment.");
            }
        }

        // Le moteur tactique doit avoir acheve toute
        // sa chaine, jusqu'a l'application des pertes.
        if (battle.DirectFire.LastPhase?.Hour != currentHour
            || battle.DirectFire.LastCasualtyPhase?.Hour
                != currentHour)
        {
            throw new InvalidOperationException(
                $"Tactical engagement {engagement.Id} has not " +
                $"completed its casualty phase for hour {currentHour}.");
        }
    }


    /// <summary>Lit l'entrée horaire d'un engagement par référence.</summary>
    internal bool TryGetHourlyRegistration(
        Engagement engagement,
        [NotNullWhen(true)] out TacticalHourlyRegistration? registration)
    {
        return _hourlyTacticalRegistrations.TryGetValue(engagement, out registration);
    }

    /// <summary>
    /// Associe un orchestrateur seul à une bataille déjà rattachée.
    /// </summary>
    internal void RegisterTacticalOrchestrator(
        TacticalHourlyCombatOrchestrator orchestrator)
    {
        RegisterTacticalOrchestrator(orchestrator, prepared: null);
    }

    private void RegisterTacticalOrchestrator(
        TacticalHourlyCombatOrchestrator orchestrator,
        (EngagementBattleBuildResult Battle, TacticalSectorOccupationControl Control)? prepared)
    {
        ArgumentNullException.ThrowIfNull(orchestrator);

        var battle = orchestrator.Battle;
        var engagement = battle.Engagement;

        if (!engagement.IsActive
            || !_activeTacticalBattles.TryGetValue(
                engagement, out var registered)
            || !ReferenceEquals(registered, battle))
        {
            throw new InvalidOperationException(
                "Orchestrator must belong to an attached tactical battle.");
        }

        var registration = new TacticalHourlyRegistration(
            orchestrator, prepared is { } context ? (context.Battle.Layout, context.Control) : null)
        {
            PreparedBattle = prepared?.Battle
        };
        if (!_hourlyTacticalRegistrations.TryAdd(engagement, registration))
        {
            throw new InvalidOperationException(
                "A tactical orchestrator is already registered.");
        }
    }

    /// <summary>
    /// Prepare les heures automatiques avant le tick.
    ///
    /// Les batailles tactiques sans orchestrateur
    /// doivent avoir ete preparees manuellement.
    /// </summary>
    internal void PrepareTacticalHours(long hour)
    {
        PrepareTacticalHours(hour, divisions: null);
    }

    internal void PrepareTacticalHours(long hour, IReadOnlyList<Division>? divisions)
    {
        var automatic = new List<TacticalHourlyRegistration>();

        // Valider tous les cas connus AVANT de lancer
        // la premiere bataille automatique.
        foreach (var pair in _activeTacticalBattles)
        {
            var engagement = pair.Key;
            var battle = pair.Value;

            int capableCountries = CountCapableCountries(
                engagement.Participants.Where(d => ReferenceEquals(d.CurrentEngagement, engagement)));

            // Un engagement sans opposition active
            // peut etre termine par le moteur operationnel.
            if (capableCountries <= 1)
                continue;

            if (TryGetHourlyRegistration(engagement, out var registration))
            {
                registration.Orchestrator.ValidateCanRun(hour);
                if (registration.SectorControl is { } sectorControl)
                    sectorControl.Control.ValidateCanApply(hour, sectorControl.Layout);

                automatic.Add(registration);
            }
            else
            {
                // Conserver l'ancien mode de preparation
                // manuelle des batailles tactiques.
                ValidateTacticalHour(
                    engagement,
                    battle,
                    hour);
            }
        }

        // Toutes les passes sont validées. Appliquer le contrôle
        // aux présences et aux effectifs issus du cycle de la bataille.
        foreach (var registration in automatic)
        {
            registration.Orchestrator.Run(hour, divisions);
            if (registration.SectorControl is { } sectorControl)
                sectorControl.Control.ApplyHourlyControl(hour, sectorControl.Layout);
        }
    }

}

