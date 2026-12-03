using WoF.Simulation.Military.Combat.Tactical;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalHourlyCombatDefaultsTests
{
    [Fact]
    public void DefaultsMatchApprovedDensitySettings()
    {
        var settings = TacticalHourlyCombatSettings.CreateDefault(0);

        // Perception, tir et dispersion. La maille décrit la précision du renseignement.
        Assert.Equal(500d, settings.Detection.MaxVisualRangeMeters);
        Assert.Equal(0d, settings.Detection.MaxAcousticRangeMeters);
        Assert.Equal(160d, settings.Detection.FieldOfViewDegrees);
        Assert.Equal(50d, settings.Detection.LocalizationCellMeters);
        Assert.Equal(500d, settings.Fire.MaxRangeMeters);
        Assert.Equal(160d, settings.Fire.FireArcDegrees);
        Assert.Equal(10, settings.MaxWeaponsPerCompany);
        Assert.Equal(3, settings.RoundsPerWeapon);
        Assert.Equal(2d, settings.Hit.MinimumDispersionMeters);
        Assert.Equal(1d, settings.Hit.DispersionAt100Meters);
        Assert.Equal(0.5, settings.Hit.EffectiveTargetRadiusMeters);

        // Postures, protections et effets sur un combattant ayant subi un contact.
        Assert.Equal(1d, settings.Defense.StandingExposureFactor);
        Assert.Equal(0.75, settings.Defense.CrouchedExposureFactor);
        Assert.Equal(0.5, settings.Defense.ProneExposureFactor);
        Assert.Equal(0d, settings.Defense.VegetationInterceptionFraction);
        Assert.Equal(0d, settings.Defense.BuildingInterceptionFraction);
        Assert.Equal(0d, settings.Defense.EntrenchmentInterceptionFraction);
        Assert.Equal(0.2, settings.Effects.KilledProbability);
        Assert.Equal(0.3, settings.Effects.WoundedUnavailableProbability);
        Assert.Equal(0.5, settings.Effects.NoLastingIncapacityProbability);

        // Ces profils sont facultatifs dans le constructeur général et actifs ici.
        var suppression = Assert.IsType<TacticalSuppressionProfile>(settings.Suppression);
        Assert.Equal(10d, suppression.DangerMarginMeters);
        Assert.Equal(2d, suppression.PressurePerThreateningRound);
        Assert.Equal(10d, suppression.RecoveryPerHour);
        Assert.Equal(0.8, suppression.MaxFireReductionFraction);

        var cohesion = Assert.IsType<TacticalCohesionProfile>(settings.Cohesion);
        Assert.Equal(1.5, cohesion.LossPerCasualtyPercent);
        Assert.Equal(40d, cohesion.SustainedSuppressionThreshold);
        Assert.Equal(0.1, cohesion.LossPerExcessPressurePoint);
        Assert.Equal(3d, cohesion.RecoveryPerQuietHour);
        Assert.Equal(20d, cohesion.RecoverySuppressionCeiling);
        Assert.Equal(0.5, cohesion.MaxFireReductionFraction);

        var assessment = Assert.IsType<TacticalBattalionAssessmentProfile>(settings.BattalionAssessment);
        Assert.Equal(3d, assessment.FrontLineWeight);
        Assert.Equal(2d, assessment.SupportWeight);
        Assert.Equal(1d, assessment.ReserveWeight);
        Assert.Equal(2d, assessment.PriorityFrontMultiplier);
        Assert.Equal(60d, assessment.HoldThreshold);
        Assert.Equal(30d, assessment.RiskThreshold);

        var reactions = Assert.IsType<TacticalBattalionReactionProfile>(settings.BattalionReactions);
        Assert.Equal(2, reactions.CriticalConfirmationHours);
        Assert.Equal(2, reactions.RecoveryConfirmationHours);
        Assert.Equal(10d, reactions.RecoveryMargin);
        Assert.Null(settings.ReactionMovement);
        Assert.False(settings.EnableMobileCombat);
        Assert.False(settings.EnableAutomaticReinforcements);
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(ulong.MaxValue)]
    public void DefaultsKeepCallerSeed(ulong seed)
    {
        Assert.Equal(seed, TacticalHourlyCombatSettings.CreateDefault(seed).BaseSeed);
    }

    [Fact]
    public void CombatSeedChangesWithProvinceOnly()
    {
        // Les deux provinces ont les mêmes 32 bits de poids faible.
        var first = TacticalHourlyCombatSettings.CombatSeed(37UL, 12L);
        var second = TacticalHourlyCombatSettings.CombatSeed(37UL + (1UL << 32), 12L);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void CombatSeedChangesWithStartHourOnly()
    {
        // Même province. La deuxième heure dépasse la capacité d'un entier 32 bits.
        var first = TacticalHourlyCombatSettings.CombatSeed(37UL, 12L);
        var second = TacticalHourlyCombatSettings.CombatSeed(37UL, 12L + (1L << 32));
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void CombatSeedMatchesKnownVector()
    {
        // Valeur de référence indépendante du code appelé. Elle fige aussi le domaine CMBT.
        Assert.Equal(0xBCFE953FBE851931UL, TacticalHourlyCombatSettings.CombatSeed(37UL, 12L));
    }
}