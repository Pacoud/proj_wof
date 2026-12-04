using System.Reflection;
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Combat.Tactical;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class EngagementBattleAttachmentTests
{
    private static EngagementBattlePreparation Prepare(
        EngagementBattleTestScenario scenario, DiplomacySystem? deploymentDiplomacy = null)
    {
        Assert.True(EngagementBattleBuilder.TryBuild(
            scenario.Field, scenario.Battle, out var preparation, out _,
            deploymentDiplomacy ?? scenario.Diplomacy));
        return preparation;
    }

    private static T ReadField<T>(object instance, string name)
    {
        // Observer l'instance enregistrée et ses réglages dans les tests.
        var field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return Assert.IsType<T>(field.GetValue(instance));
    }

    private static TacticalHourlyCombatOrchestrator RegisteredOrchestrator(
        EngagementBattleTestScenario scenario)
    {
        return ReadField<Dictionary<Engagement, TacticalHourlyCombatOrchestrator>>(
            scenario.System, "_hourlyTacticalOrchestrators")[scenario.Battle];
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AttachedBattleCompletesCasualtyPhaseOnNextTick(bool meeting)
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(meeting: meeting, engine: engine);
        Assert.Equal(EngagementCombatMode.LegacyOperational, scenario.System.GetCombatMode(scenario.Battle));
        Assert.Equal(1L, engine.Clock.CurrentHour);

        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));

        Assert.Same(scenario.Battle, built.Battle.Engagement);
        Assert.Equal(EngagementCombatMode.Tactical, scenario.System.GetCombatMode(scenario.Battle));
        Assert.Equal(1L, engine.Clock.CurrentHour);
        Assert.Null(built.Battle.DirectFire.LastPhase);
        Assert.Null(built.Battle.DirectFire.LastCasualtyPhase);

        // Passe par l'enregistrement du système et le chemin normal du tick.
        engine.Tick();

        Assert.Equal(2L, engine.Clock.CurrentHour);
        Assert.Equal(2L, built.Battle.DirectFire.LastPhase?.Hour);
        Assert.Equal(2L, built.Battle.DirectFire.LastCasualtyPhase?.Hour);
    }

    [Fact]
    public void StalePreparationDoesNotSwitchCombatMode()
    {
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8);
        var preparation = Prepare(scenario);
        var company = scenario.First.Battalions[0].Companies[0];
        company.Composition!.Manpower.ApplyCasualties(new PersonnelCasualtyReport(1, 0, 0));

        Assert.Throws<InvalidOperationException>(
            () => scenario.System.AttachPreparedTacticalBattle(preparation));
        Assert.Equal(EngagementCombatMode.LegacyOperational, scenario.System.GetCombatMode(scenario.Battle));

        // Un nouvel essai peut réussir après un refus qui n'a rien enregistré.
        var fresh = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        Assert.Same(scenario.Battle, fresh.Battle.Engagement);
    }

    [Fact]
    public void PreparationFromAnotherSystemIsRejectedEvenWithSameEngagementId()
    {
        var owner = new EngagementBattleTestScenario();
        var foreign = new EngagementBattleTestScenario();
        Assert.Equal(owner.Battle.Id, foreign.Battle.Id);

        Assert.Throws<InvalidOperationException>(
            () => owner.System.AttachPreparedTacticalBattle(Prepare(foreign)));
        Assert.Equal(EngagementCombatMode.LegacyOperational, owner.System.GetCombatMode(owner.Battle));
        Assert.Equal(EngagementCombatMode.LegacyOperational, foreign.System.GetCombatMode(foreign.Battle));
    }

    [Fact]
    public void EngagementAlreadyProcessedByLegacyDoesNotSwitch()
    {
        var scenario = new EngagementBattleTestScenario(menPerCompany: 8);
        scenario.System.ProcessEngagements(2);
        Assert.True(scenario.Battle.IsActive);
        var preparation = Prepare(scenario);

        Assert.Throws<InvalidOperationException>(
            () => scenario.System.AttachPreparedTacticalBattle(preparation));
        Assert.Equal(EngagementCombatMode.LegacyOperational, scenario.System.GetCombatMode(scenario.Battle));
    }

    [Fact]
    public void SecondAttachmentKeepsFirstBattleAndRunsFirstOrchestrator()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine);
        var firstBattle = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario)).Battle;
        var firstOrchestrator = RegisteredOrchestrator(scenario);
        Assert.Same(firstBattle, firstOrchestrator.Battle);
        Assert.Null(firstOrchestrator.LastResult);

        Assert.Throws<InvalidOperationException>(
            () => scenario.System.AttachPreparedTacticalBattle(Prepare(scenario)));

        // Une autre instance peut utiliser la même bataille. Le premier résultat doit être mis à jour.
        engine.Tick();
        Assert.Equal(2L, firstOrchestrator.LastResult?.Hour);
        Assert.Same(firstOrchestrator, RegisteredOrchestrator(scenario));
        Assert.Equal(2L, firstBattle.DirectFire.LastCasualtyPhase?.Hour);
    }

    [Fact]
    public void OrchestratorUsesSystemDiplomacyAndBattleSeed()
    {
        // Une instance distincte peut avoir servi au calcul des placements.
        var scenario = new EngagementBattleTestScenario();
        var deploymentDiplomacy = new DiplomacySystem();
        deploymentDiplomacy.DeclareWar(scenario.Red, scenario.Blue);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario, deploymentDiplomacy));
        var orchestrator = RegisteredOrchestrator(scenario);

        Assert.Same(scenario.Diplomacy, ReadField<DiplomacySystem>(orchestrator, "_diplomacy"));
        var settings = ReadField<TacticalHourlyCombatSettings>(orchestrator, "_settings");
        Assert.Equal(TacticalHourlyCombatSettings.CombatSeed(
            scenario.Field.Grid.Descriptor.ProvinceSeed, scenario.Battle.StartHour), settings.BaseSeed);
        Assert.Equal(500d, settings.Fire.MaxRangeMeters);
        Assert.NotNull(settings.BattalionReactions);
    }
}