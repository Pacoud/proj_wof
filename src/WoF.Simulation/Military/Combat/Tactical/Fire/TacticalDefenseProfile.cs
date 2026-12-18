
namespace WoF.Simulation.Military.Combat.Tactical;

/// <summary>
/// Coefficients provisoires d'exposition et
/// d'interception par les protections.
/// Ils ne sont pas encore calibres historiquement.
/// </summary>
internal sealed class TacticalDefenseProfile
{
    public double StandingExposureFactor { get; }
    public double CrouchedExposureFactor { get; }
    public double ProneExposureFactor { get; }
    public double VegetationInterceptionFraction { get; }
    public double BuildingInterceptionFraction { get; }
    public double EntrenchmentInterceptionFraction { get; }
    // Valeurs provisoires. La profondeur de la bande arrière est en mètres.
    public double ShelterInterceptionFraction { get; }
    public double ReserveDepthMeters { get; }
    public double ReserveDefiladeFraction { get; }

    internal TacticalDefenseProfile(
        double standingExposureFactor,
        double crouchedExposureFactor,
        double proneExposureFactor,
        double vegetationInterceptionFraction,
        double buildingInterceptionFraction,
        double entrenchmentInterceptionFraction,
        double shelterInterceptionFraction = 0.90,
        double reserveDepthMeters = 300,
        double reserveDefiladeFraction = 0.90)
    {
        ValidateStance(standingExposureFactor);
        ValidateStance(crouchedExposureFactor);
        ValidateStance(proneExposureFactor);

        ValidateInterception(vegetationInterceptionFraction);
        ValidateInterception(buildingInterceptionFraction);
        ValidateInterception(entrenchmentInterceptionFraction);
        ValidateInterception(shelterInterceptionFraction);
        ValidateInterception(reserveDefiladeFraction);

        if (!double.IsFinite(reserveDepthMeters) || reserveDepthMeters <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(reserveDepthMeters), "Reserve depth must be positive and finite.");

        StandingExposureFactor = standingExposureFactor;
        CrouchedExposureFactor = crouchedExposureFactor;
        ProneExposureFactor = proneExposureFactor;

        VegetationInterceptionFraction =
            vegetationInterceptionFraction;

        BuildingInterceptionFraction =
            buildingInterceptionFraction;

        EntrenchmentInterceptionFraction =
            entrenchmentInterceptionFraction;
        ShelterInterceptionFraction = shelterInterceptionFraction;
        ReserveDepthMeters = reserveDepthMeters;
        ReserveDefiladeFraction = reserveDefiladeFraction;
    }

    private static void ValidateStance(double value)
    {
        if (!double.IsFinite(value) || value <= 0 || value > 1)
            throw new ArgumentOutOfRangeException(nameof(value), "Stance factor must be in (0, 1].");
    }

    private static void ValidateInterception(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value >= 1)
            throw new ArgumentOutOfRangeException(nameof(value), "Interception fraction must be in [0, 1).");
    }

    internal double GetExposureFactor(TacticalStance stance)
    {
        return stance switch
        {
            TacticalStance.Standing =>
                StandingExposureFactor,

            TacticalStance.Crouched =>
                CrouchedExposureFactor,

            TacticalStance.Prone =>
                ProneExposureFactor,

            _ => throw new ArgumentOutOfRangeException(
                nameof(stance))
        };
    }

    internal double GetInterceptionFraction(TacticalCover cover)
    {
        return cover switch
        {
            TacticalCover.None => 0,

            TacticalCover.Vegetation =>
                VegetationInterceptionFraction,

            TacticalCover.Building =>
                BuildingInterceptionFraction,

            TacticalCover.Entrenchment =>
                EntrenchmentInterceptionFraction,

            _ => throw new ArgumentOutOfRangeException(
                nameof(cover))
        };
    }
}
