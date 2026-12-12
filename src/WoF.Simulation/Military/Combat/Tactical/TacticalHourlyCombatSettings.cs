using WoF.Simulation.Core;

namespace WoF.Simulation.Military.Combat.Tactical;

/// <summary>
/// Configuration experimentale du cycle de tir horaire.
/// Ne represente pas encore une doctrine historique.
/// </summary>
internal sealed class TacticalHourlyCombatSettings
{
    internal TacticalDetectionProfile Detection { get; }
    internal TacticalDirectFireProfile Fire { get; }
    internal TacticalHitProfile Hit { get; }
    internal TacticalDefenseProfile Defense { get; }
    internal TacticalPersonnelEffectProfile Effects { get; }
    internal TacticalSuppressionProfile? Suppression { get; }
    internal TacticalCohesionProfile? Cohesion { get; }
    internal TacticalBattalionAssessmentProfile? BattalionAssessment
    {
        get;
    }

    internal TacticalBattalionReactionProfile? BattalionReactions
    {
        get;
    }

    internal TacticalReactionMovementProfile? ReactionMovement
    {
        get;
    }


    internal int MaxWeaponsPerCompany { get; }
    internal int RoundsPerWeapon { get; }
    internal ulong BaseSeed { get; }
    internal bool EnableMobileCombat { get; }   
    internal bool EnableAutomaticReinforcements { get; }

    private const long CombatSeedDomain = 0x434D4254;

    /// <summary>Graine de base d'un combat, à partir de la province et de l'heure simulée de début.</summary>
    internal static ulong CombatSeed(ulong provinceSeed, long startHour) =>
        DeterministicRandom.Hash(provinceSeed, CombatSeedDomain, startHour);

    /// <summary>
    /// Réglages provisoires issus du benchmark de densité.
    /// Le profil active le mouvement. Le scénario peut garder la main sur les renforts.
    /// </summary>
    internal static TacticalHourlyCombatSettings CreateDefault(
        ulong baseSeed,
        TacticalReactionMovementProfile? battalionReserveMovement = null,
        bool allowAutomaticReinforcements = true)
    {
        return new TacticalHourlyCombatSettings(
            detection: new TacticalDetectionProfile(
                maxVisualRangeMeters: 500, maxAcousticRangeMeters: 0,
                fieldOfViewDegrees: 160, localizationCellMeters: 50),
            fire: new TacticalDirectFireProfile(maxRangeMeters: 500, fireArcDegrees: 160),
            hit: new TacticalHitProfile(
                minimumDispersionMeters: 2, dispersionAt100Meters: 1, effectiveTargetRadiusMeters: 0.5),
            defense: new TacticalDefenseProfile(
                standingExposureFactor: 1, crouchedExposureFactor: 0.75, proneExposureFactor: 0.5,
                vegetationInterceptionFraction: 0, buildingInterceptionFraction: 0,
                entrenchmentInterceptionFraction: 0),
            effects: new TacticalPersonnelEffectProfile(
                killedProbability: 0.2, woundedUnavailableProbability: 0.3),
            maxWeaponsPerCompany: 10, roundsPerWeapon: 3, baseSeed: baseSeed,
            suppression: new TacticalSuppressionProfile(
                dangerMarginMeters: 10, pressurePerThreateningRound: 2,
                recoveryPerHour: 10, maxFireReductionFraction: 0.8),
            cohesion: new TacticalCohesionProfile(
                lossPerCasualtyPercent: 1.5, sustainedSuppressionThreshold: 40,
                lossPerExcessPressurePoint: 0.1, recoveryPerQuietHour: 3,
                recoverySuppressionCeiling: 20, maxFireReductionFraction: 0.5),
            battalionAssessment: new TacticalBattalionAssessmentProfile(
                frontLineWeight: 3, supportWeight: 2, reserveWeight: 1,
                priorityFrontMultiplier: 2, holdThreshold: 60, riskThreshold: 30),
            battalionReactions: new TacticalBattalionReactionProfile(
                criticalConfirmationHours: 2, recoveryConfirmationHours: 2, recoveryMargin: 10),
            // Sans profil, aucune exécution. Avec profil, conserver le choix du scénario.
            reactionMovement: battalionReserveMovement,
            enableMobileCombat: false,
            enableAutomaticReinforcements:
                battalionReserveMovement is not null && allowAutomaticReinforcements);
    }

    internal TacticalHourlyCombatSettings(
        TacticalDetectionProfile detection,
        TacticalDirectFireProfile fire,
        TacticalHitProfile hit,
        TacticalDefenseProfile defense,
        TacticalPersonnelEffectProfile effects,
        int maxWeaponsPerCompany,
        int roundsPerWeapon,
        ulong baseSeed,
        TacticalSuppressionProfile? suppression = null,
        TacticalCohesionProfile? cohesion = null,
        TacticalBattalionAssessmentProfile? battalionAssessment = null,
        TacticalBattalionReactionProfile? battalionReactions = null,
        TacticalReactionMovementProfile? reactionMovement = null,
        bool enableMobileCombat = false,
        bool enableAutomaticReinforcements = false )
    {
        Detection = detection
            ?? throw new ArgumentNullException(nameof(detection));
        Fire = fire
            ?? throw new ArgumentNullException(nameof(fire));
        Hit = hit
            ?? throw new ArgumentNullException(nameof(hit));
        Defense = defense
            ?? throw new ArgumentNullException(nameof(defense));
        Effects = effects
            ?? throw new ArgumentNullException(nameof(effects));

        if (maxWeaponsPerCompany <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(maxWeaponsPerCompany));

        if (roundsPerWeapon <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(roundsPerWeapon));

        MaxWeaponsPerCompany = maxWeaponsPerCompany;
        RoundsPerWeapon = roundsPerWeapon;
        BaseSeed = baseSeed;
        Suppression = suppression;

        if (cohesion is not null && suppression is null)
        {
            throw new ArgumentException(
                "Cohesion requires the suppresion system",
                nameof(cohesion)
            );
        }

        Cohesion = cohesion;


        if (battalionAssessment is not null && cohesion is null )
        {
            throw new ArgumentException (
                "Battalion assessment requires company cohesion",
                nameof(battalionAssessment)
            );
        }

        BattalionAssessment = battalionAssessment;



        if (battalionReactions is not null
            && battalionAssessment is null)
        {
            throw new ArgumentException(
                "Battalion reactions require battalion assessment.",
                nameof(battalionReactions));
        }

        if (battalionReactions is not null)
        {
            battalionReactions.ValidateFor(battalionAssessment!);
        }

        BattalionReactions = battalionReactions;



        if (reactionMovement is not null
            && battalionReactions is null)
        {
            throw new ArgumentException(
                "Reaction movement requires battalion reactions.",
                nameof(reactionMovement));
        }

        ReactionMovement = reactionMovement;


        if (enableAutomaticReinforcements
            && (battalionReactions is null
                || reactionMovement is null))
        {
            throw new ArgumentException(
                "Automatic reinforcements require battalion " +
                "reactions and tactical movement.",
                nameof(enableAutomaticReinforcements));
        }

        EnableAutomaticReinforcements =
            enableAutomaticReinforcements;

        if (enableMobileCombat
        && (reactionMovement is null
        || !reactionMovement.UseSimultaneousContacts
        || reactionMovement.TransitContactDistanceMeters <= 0
        || suppression is null
        || cohesion is null))
    {
        throw new ArgumentException(
            "Mobile combat requires simultaneous movements, " +
            "a contact radius, suppression and cohesion.",
            nameof(enableMobileCombat));
    }

    EnableMobileCombat = enableMobileCombat;


    }





}
