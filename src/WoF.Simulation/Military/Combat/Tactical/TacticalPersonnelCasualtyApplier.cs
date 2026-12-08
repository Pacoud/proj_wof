
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Composition;

namespace WoF.Simulation.Military.Combat.Tactical;

/// <summary>
/// Pertes effectivement appliquees a une compagnie.
/// </summary>
internal sealed record TacticalCompanyCasualtyApplication(
    CompanyDeployment Target,
    PersonnelCasualtyReport Casualties,
    int AvailableBefore,
    int AvailableAfter)
{
    // Le total physique est porté par Casualties. Ces décomptes indiquent
    // quelle part de ce total doit être retirée de chaque groupe protégé.
    internal int ShelteredLosses { get; init; }
    internal int ReserveLosses { get; init; }
}

/// <summary>
/// Compte rendu d'une phase de pertes appliquees.
/// </summary>
internal sealed record TacticalCasualtyPhaseResult(
    long Hour,
    IReadOnlyList<TacticalCompanyCasualtyApplication> Companies);

/// <summary>
/// Applique les pertes tactiques directement aux
/// PersonnelPool des compagnies.
///
/// Toutes les validations de ressources sont
/// effectuees avant la premiere mutation.
/// </summary>
internal static class TacticalPersonnelCasualtyApplier
{
    private readonly record struct PreparedApplication(
        PersonnelPool Pool,
        TacticalCompanyCasualtyApplication Report);

    internal static TacticalCasualtyPhaseResult Apply(
        TacticalBattle battle,
        TacticalPersonnelEffectsPhaseResult effects,
        IReadOnlyDictionary<CompanyDeployment, TacticalPersonnelExposure>
            exposureAtFire)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(exposureAtFire);
        ArgumentNullException.ThrowIfNull(effects.Targets);

        if (effects.Hour < battle.Engagement.StartHour)
        {
            throw new InvalidOperationException(
                "Casualty phase precedes the engagement.");
        }

        var seen = new HashSet<CompanyDeployment>(
            ReferenceEqualityComparer.Instance);

        var prepared = new List<PreparedApplication>(
            effects.Targets.Count);

        // PASSE 1 : valider la phase entiere.
        // Aucune ressource militaire n'est modifiee.
        foreach (var effect in effects.Targets)
        {
            var target = effect.Target;

            if (target is null
                || !battle.ContainsDeployment(target))
            {
                throw new InvalidOperationException(
                    "Casualty target belongs to another battle.");
            }

            if (!seen.Add(target))
            {
                throw new InvalidOperationException(
                    "Duplicate company casualty report.");
            }

            if (!exposureAtFire.TryGetValue(target, out var original))
            {
                throw new InvalidOperationException(
                    "No firing snapshot for casualty target.");
            }

            ValidateEffect(effect);

            if (effect.ExposedPersonnel != original.Exposed
                || effect.Sheltered.Personnel != original.Sheltered
                || effect.Reserve.Personnel != original.Reserve)
            {
                throw new InvalidOperationException(
                    "Effect populations do not match the firing snapshot.");
            }

            PersonnelPool pool =
                target.Company.Composition!.Manpower;

            // Si une autre source a modifie les hommes
            // depuis le tir, nous refusons d'appliquer
            // aveuglement des pertes supplementaires.
            if (pool.Current != original.Total)
            {
                throw new InvalidOperationException(
                    "Company manpower changed since the fire phase.");
            }

            // Même à effectif total constant, un transfert entre groupes
            // rendrait impossible d'imputer les pertes au groupe qui a été touché.
            var current = battle.PersonnelExposure.Get(target);
            if (current.Exposed != original.Exposed
                || current.Sheltered != original.Sheltered
                || current.Reserve != original.Reserve)
            {
                throw new InvalidOperationException(
                    "Company personnel were redistributed since the fire phase.");
            }

            var casualties = new PersonnelCasualtyReport(
                KilledInAction: checked(effect.Killed + effect.Sheltered.Killed
                    + effect.Reserve.Killed),
                WoundedInAction: checked(effect.WoundedUnavailable
                    + effect.Sheltered.WoundedUnavailable + effect.Reserve.WoundedUnavailable),
                MissingOrCaptured: 0);

            int total = effect.TotalOperationalCasualties;

            if (total > pool.Current)
            {
                throw new InvalidOperationException(
                    "Casualties exceed available manpower.");
            }

            prepared.Add(new PreparedApplication(
                pool,
                new TacticalCompanyCasualtyApplication(
                    Target: target,
                    Casualties: casualties,
                    AvailableBefore: pool.Current,
                    AvailableAfter: pool.Current - total)
                {
                    ShelteredLosses = effect.Sheltered.TotalOperationalCasualties,
                    ReserveLosses = effect.Reserve.TotalOperationalCasualties
                }));
        }

        // Preparer un resultat immuable avant toute
        // modification physique.
        var reports = Array.AsReadOnly(
            prepared.Select(p => p.Report).ToArray());

        var result = new TacticalCasualtyPhaseResult(
            Hour: effects.Hour,
            Companies: reports);

        // PASSE 2 : appliquer aux stocks existants.
        foreach (var item in prepared)
        {
            if (item.Report.Casualties.Total > 0)
            {
                // Un seul débit physique pour les trois groupes.
                item.Pool.ApplyCasualties(
                    item.Report.Casualties);
            }
        }

        return result;
    }
    private static void ValidateEffect(
        TacticalPersonnelEffectResult effect)
    {
        ValidateGroup(new TacticalPersonnelGroupEffect(
            effect.ExposedPersonnel, effect.ContactEvents, effect.DistinctStruck,
            effect.Killed, effect.WoundedUnavailable, effect.NoLastingIncapacity));
        ValidateGroup(effect.Sheltered);
        ValidateGroup(effect.Reserve);
    }

    private static void ValidateGroup(TacticalPersonnelGroupEffect effect)
    {
        if (effect.Personnel < 0
            || effect.ContactEvents < 0
            || effect.DistinctStruck < 0
            || effect.Killed < 0
            || effect.WoundedUnavailable < 0
            || effect.NoLastingIncapacity < 0)
        {
            throw new InvalidOperationException(
                "Negative personnel effect value.");
        }

        if (effect.Personnel == 0 && effect.ContactEvents > 0)
        {
            throw new InvalidOperationException(
                "Contacts cannot exist in an empty personnel group.");
        }

        if (effect.DistinctStruck > effect.Personnel
            || effect.DistinctStruck > effect.ContactEvents)
        {
            throw new InvalidOperationException(
                "Distinct struck exceed contacts or group personnel.");
        }

        long categorized =
            (long)effect.Killed
            + effect.WoundedUnavailable
            + effect.NoLastingIncapacity;

        if (categorized != effect.DistinctStruck)
        {
            throw new InvalidOperationException(
                "Personnel effect categories do not balance.");
        }
    }
}
