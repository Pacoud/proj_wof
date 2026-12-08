namespace WoF.Simulation.Military.Combat.Tactical;

internal readonly record struct TacticalPersonnelGroupEffect(
    int Personnel,
    long ContactEvents,
    int DistinctStruck,
    int Killed,
    int WoundedUnavailable,
    int NoLastingIncapacity)
{
    internal int TotalOperationalCasualties =>
        checked(Killed + WoundedUnavailable);
}

/// <summary>
/// Consequences simulees sur UNE compagnie cible.
/// Ce bilan reste interne et n'applique pas encore
/// les pertes au PersonnelPool.
/// </summary>
internal readonly record struct TacticalPersonnelEffectResult(
    CompanyDeployment Target,
    int ExposedPersonnel,
    long ContactEvents,
    int DistinctStruck,
    int Killed,
    int WoundedUnavailable,
    int NoLastingIncapacity)
{
    // Les champs historiques restent ceux de la ligne de feu.
    internal TacticalPersonnelGroupEffect Sheltered { get; init; }
    internal TacticalPersonnelGroupEffect Reserve { get; init; }

    internal int TotalOperationalCasualties =>
        checked(Killed + WoundedUnavailable
            + Sheltered.TotalOperationalCasualties
            + Reserve.TotalOperationalCasualties);
}

/// <summary>
/// Consequences d'une phase de contacts.
/// </summary>
internal sealed record TacticalPersonnelEffectsPhaseResult(
    long Hour,
    ulong Seed,
    IReadOnlyList<TacticalPersonnelEffectResult> Targets);
