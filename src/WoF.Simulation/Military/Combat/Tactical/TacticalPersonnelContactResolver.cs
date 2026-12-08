namespace WoF.Simulation.Military.Combat.Tactical;

internal readonly record struct TacticalPersonnelGroupContact(
    int Personnel,
    double ProbabilityPerRound,
    long ContactEvents);

internal readonly record struct TacticalPersonnelGroupSummary(
    int Personnel,
    long ContactEvents);

/// <summary>
/// Contacts de projectiles avec des silhouettes humaines.
/// Plusieurs contacts peuvent concerner la meme personne.
internal readonly record struct TacticalPersonnelContactEvent(
    long Hour,
    CompanyDeployment Shooter,
    CompanyDeployment RealTarget,
    int TargetTrackId,
    long RoundsExpended,
    int ExposedPersonnel,
    double ProbabilityPerRound,
    long ContactEvents)
{
    // Les champs historiques de ce bilan décrivent la ligne de feu.
    public TacticalPersonnelGroupContact Sheltered { get; init; }
    public TacticalPersonnelGroupContact Reserve { get; init; }
}

/// <summary>
/// Bilan agrege pour UNE compagnie cible.
/// ExpectedDistinctPersonnel est statistique :
/// </summary>
internal readonly record struct TacticalPersonnelTargetSummary(
    CompanyDeployment Target,
    int ExposedPersonnel,
    long ContactEvents,
    double ExpectedDistinctPersonnel)
{
    // Les contacts sont agrégés par compagnie et par groupe.
    public TacticalPersonnelGroupSummary Sheltered { get; init; }
    public TacticalPersonnelGroupSummary Reserve { get; init; }
}

internal sealed record TacticalPersonnelContactPhaseResult(
    long Hour,
    ulong Seed,
    IReadOnlyList<TacticalPersonnelContactEvent> Events,
    IReadOnlyList<TacticalPersonnelTargetSummary> Targets);

/// <summary>
/// Modele de contacts avec une population uniformement
/// distribuee dans une emprise rectangulaire.
///
/// Aucun objet par soldat ou projectile.
/// Aucune application de pertes.
/// </summary>
internal static class TacticalPersonnelContactResolver
{
    internal static TacticalPersonnelContactEvent Resolve(
        TacticalFireSnapshot shot,
        TacticalHitProfile hitProfile,
        TacticalDefenseProfile defenseProfile,
        ulong seed)
    {
        ArgumentNullException.ThrowIfNull(hitProfile);
        ArgumentNullException.ThrowIfNull(defenseProfile);

        var fire = shot.FireEvent
            ?? throw new ArgumentException(
                "Missing fire event.", nameof(shot));

        if (fire.RoundsExpended <= 0
            || shot.RealTarget is null
            || !double.IsFinite(shot.TargetFrontageMeters)
            || shot.TargetFrontageMeters <= 0
            || !double.IsFinite(shot.TargetFacingDegrees)
            || shot.TargetFacingDegrees < 0
            || shot.TargetFacingDegrees >= 360)
        {
            throw new ArgumentException(
                "Invalid population fire snapshot.",
                nameof(shot));
        }

        var population = shot.TargetPersonnel;
        int exposed = population.Exposed;

        if (population.Total < 0
            || population.ExposedDepthMeters <= 0)
        {
            throw new InvalidOperationException(
                "Invalid population distribution.");
        }

        double probability = 0;
        double shelterProbability = 0;
        double reserveProbability = 0;

        if (population.Total > 0)
        {
            double range = shot.ShooterPoint
                .SpatialDistanceTo(shot.ReportedTargetPoint);
            double distanceDispersion =
                hitProfile.DispersionAt100Meters * (range / 100.0);
            double sigma = double.Hypot(
                hitProfile.MinimumDispersionMeters, distanceDispersion);
            if (!double.IsFinite(sigma) || sigma <= 0)
                throw new InvalidOperationException("Invalid firing dispersion.");

            double angle = shot.TargetFacingDegrees * Math.PI / 180.0;
            double lx = Math.Cos(angle);
            double ly = -Math.Sin(angle);
            double fx = Math.Sin(angle);
            double fy = Math.Cos(angle);
            double dx = shot.ReportedTargetPoint.XMeters - shot.RealTargetPoint.XMeters;
            double dy = shot.ReportedTargetPoint.YMeters - shot.RealTargetPoint.YMeters;
            double lateralOffset = dx * lx + dy * ly;
            double forwardOffset = dx * fx + dy * fy;

            double frontage = shot.TargetFrontageMeters;
            double halfWidth = frontage / 2.0;
            double halfDepth = population.ExposedDepthMeters / 2.0;
            double lateralProbability = NormalInterval(
                -halfWidth, halfWidth, lateralOffset, sigma);
            double frontProbability = lateralProbability * NormalInterval(
                -halfDepth, halfDepth, forwardOffset, sigma);
            double silhouetteArea = Math.PI
                * hitProfile.EffectiveTargetRadiusMeters
                * hitProfile.EffectiveTargetRadiusMeters;
            double frontArea = frontage * population.ExposedDepthMeters;
            double frontDensity = exposed * silhouetteArea / frontArea;
            double frontOccupancy = -double.ExpM1(-frontDensity);
            double exposureFactor = defenseProfile.GetExposureFactor(shot.TargetDefense.Stance);
            double interception = defenseProfile.GetInterceptionFraction(shot.TargetDefense.Cover);
            probability = Math.Clamp(frontProbability * frontOccupancy
                * exposureFactor * (1.0 - interception), 0.0, 1.0);

            // L'abri occupe la part du rectangle qui n'a pas produit
            // de contact en ligne. L'interception s'applique aux contacts
            // possibles de ce seul groupe.
            double shelterDensity = population.Sheltered * silhouetteArea / frontArea;
            double shelterOccupancy = -double.ExpM1(-shelterDensity);
            double missedFront = Math.Max(0.0, frontProbability - probability);
            shelterProbability = missedFront * shelterOccupancy
                * (1.0 - defenseProfile.ShelterInterceptionFraction);

            // La profondeur n'est accessible qu'aux coups qui sont restes
            // dans le front et ont manque la ligne comme l'abri.
            double reserveDepth = defenseProfile.ReserveDepthMeters;
            double reserveOccupancy = -double.ExpM1(
                -population.Reserve * silhouetteArea / (frontage * reserveDepth));
            double lateralMiss = lateralProbability
                * Math.Max(0.0, 1.0 - probability - shelterProbability);
            reserveProbability = lateralMiss * reserveOccupancy
                * (1.0 - defenseProfile.ReserveDefiladeFraction);
        }

        // Conserver le tirage historique de la ligne. Les deux probabilités
        // marginales protégées deviennent conditionnelles sur les coups restants.
        long contacts = TacticalImpactResolver.SampleBinomial(
            fire.RoundsExpended, probability, seed);
        long remaining = fire.RoundsExpended - contacts;
        double shelterConditional = probability < 1.0
            ? Math.Clamp(shelterProbability / (1.0 - probability), 0.0, 1.0)
            : 0.0;
        long shelterContacts = TacticalImpactResolver.SampleBinomial(
            remaining, shelterConditional, seed ^ 0xA0761D6478BD642FUL);
        remaining -= shelterContacts;
        double leftoverProbability = 1.0 - probability - shelterProbability;
        double reserveConditional = leftoverProbability > 0.0
            ? Math.Clamp(reserveProbability / leftoverProbability, 0.0, 1.0)
            : 0.0;
        long reserveContacts = TacticalImpactResolver.SampleBinomial(
            remaining, reserveConditional, seed ^ 0xE7037ED1A0B428DBUL);

        return new TacticalPersonnelContactEvent(
            Hour: fire.Hour,
            Shooter: fire.Shooter,
            RealTarget: shot.RealTarget,
            TargetTrackId: fire.TargetTrackId,
            RoundsExpended: fire.RoundsExpended,
            ExposedPersonnel: exposed,
            ProbabilityPerRound: probability,
            ContactEvents: contacts)
        {
            Sheltered = new(population.Sheltered, shelterProbability, shelterContacts),
            Reserve = new(population.Reserve, reserveProbability, reserveContacts)
        };
    }

    /// <summary>
    /// Esperance du nombre de personnes distinctes
    /// selectionnees par K contacts.
    ///
    /// On regroupe d'abord toutes les salves d'une
    /// phase visant la meme compagnie.
    /// </summary>
    internal static double ExpectedDistinct(
        int exposed,
        long contacts)
    {
        if (exposed < 0 || contacts < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(exposed));
        }

        if (exposed == 0 || contacts == 0)
            return 0;

        if (exposed == 1)
            return 1;

        double result = exposed * (
            1.0 - Math.Exp(
                contacts * Math.Log(1.0 - 1.0 / exposed)));

        return Math.Clamp(
            result,
            0.0,
            Math.Min((double)exposed, (double)contacts));
    }

    private static double NormalInterval(
        double lower,
        double upper,
        double mean,
        double sigma)
    {
        double a = (lower - mean) / sigma;
        double b = (upper - mean) / sigma;

        return Math.Clamp(
            NormalCdf(b) - NormalCdf(a),
            0.0,
            1.0);
    }

    /// <summary>
    /// Approximation numerique de la fonction
    /// de repartition normale standard.
    /// </summary>
    private static double NormalCdf(double x)
    {
        double absolute = Math.Abs(x);
        double t = 1.0 / (1.0 + 0.2316419 * absolute);

        double polynomial = t * (
            0.319381530 + t * (
            -0.356563782 + t * (
             1.781477937 + t * (
            -1.821255978 + t * 1.330274429))));

        double tail =
            Math.Exp(-0.5 * absolute * absolute)
            / Math.Sqrt(2.0 * Math.PI)
            * polynomial;

        return x >= 0
            ? 1.0 - tail
            : tail;
    }
}
