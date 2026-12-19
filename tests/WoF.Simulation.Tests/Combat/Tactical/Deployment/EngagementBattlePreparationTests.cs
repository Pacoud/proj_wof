using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class EngagementBattlePreparationTests
{
    // Capturer les valeurs avant l'appel évite de comparer deux vues du même état vivant.
    private static object?[] State(EngagementBattleTestScenario s, Engagement battle)
    {
        var state = new List<object?>
        {
            s.Cache.Count, s.Cache.Contains(s.Province), s.Cache.Contains(s.Border),
            s.System.GetCombatMode(s.Battle), battle.IsActive, battle.EndHour, battle.WinnerCountry,
            battle.BattlefieldProvince, battle.MeetingBorderNeighbor, battle.BattlefieldProvince.Controller,
        };
        foreach (var d in battle.Participants)
        {
            state.Add((d, d.CurrentEngagement, d.CurrentProvince, d.EnteredFrom, d.ResourceMode));
            state.Add((battle.GetRole(d), battle.GetEntryProvince(d), battle.GetJoinHour(d)));
            state.Add((d.Organization, d.Fuel, d.Ammunition, d.GetCurrentResourceTotals()));
            foreach (var b in d.Battalions)
            {
                state.Add((b, b.ParentDivision));
                foreach (var c in b.Companies)
                    state.Add((c, c.ParentBattalion, c.Composition, FormationResourceTotals.Capture(c.Composition!)));
            }
        }
        return state.ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreparationKeepsExactPlacementsAndLeavesTheEngagementInLegacy(bool meeting)
    {
        var s = new EngagementBattleTestScenario(meeting);
        Assert.Equal(meeting ? EngagementType.MeetingEngagement : EngagementType.ProvinceBattle, s.Battle.Type);
        var empty = s.Second.Battalions[0].Companies[0];
        EngagementBattleTestScenario.Empty(empty);
        var before = State(s, s.Battle);

        Assert.True(EngagementDeploymentZones.TryCompute(s.Field, s.Battle, out var zones,
            out _, diplomacy: s.Diplomacy));
        var expected = EngagementCompanyPlacement.Compute(EngagementDeploymentPlan.Compute(zones!, s.Battle))
            .Companies.Where(p => p.Company != empty).ToArray();

        Assert.True(EngagementBattleBuilder.TryBuild(s.Field, s.Battle, out var ready,
            out var refusal, s.Diplomacy));
        Assert.Equal(EngagementBattleRefusal.None, refusal);
        Assert.Same(s.Field, ready.Field);
        Assert.Same(s.Battle, ready.Engagement);
        Assert.Equal(zones!.BattlefieldSectorIds, ready.BattlefieldSectorIds);
        Assert.Equal(expected, ready.Companies.ToArray());
        Assert.Equal(7, ready.Companies.Select(p => p.Company).Distinct().Count());
        Assert.DoesNotContain(ready.Companies, p => p.Company == empty);
        Assert.Throws<NotSupportedException>(() => ((IList<CompanyPlacement>)ready.Companies).Clear());

        foreach (var division in s.Battle.Participants)
        {
            var reserve = Assert.Single(ready.Companies, p =>
                p.Battalion.ParentDivision == division && p.Role == CompanyDeploymentRole.Reserve);
            var rear = zones.EnteringDivisions.Contains(division) ? zones.EnteringRearSectorIds : zones.FacingRearSectorIds;
            Assert.Contains(s.Field.Partition.GetSectorOfCell(reserve.Cell).Id, rear);
        }
        Assert.Equal(before, State(s, s.Battle));
        Assert.Same(s.Field, s.Cache.GetOrGenerate(s.Battle));
        Assert.Equal(EngagementCombatMode.LegacyOperational, s.System.GetCombatMode(s.Battle));
    }

    [Theory]
    [InlineData(EngagementBattleRefusal.LegacyResources)]
    [InlineData(EngagementBattleRefusal.NoCompanies)]
    [InlineData(EngagementBattleRefusal.MissingSide)]
    [InlineData(EngagementBattleRefusal.BattlefieldTooShallow)]
    [InlineData(EngagementBattleRefusal.ParticipantWithoutSide)]
    public void EachRefusalLeavesNoPreparationAndPreservesTheInputs(EngagementBattleRefusal expected)
    {
        var s = new EngagementBattleTestScenario(legacySecond: expected == EngagementBattleRefusal.LegacyResources);
        var battle = s.Battle;
        var field = s.Field;

        switch (expected)
        {
            case EngagementBattleRefusal.NoCompanies:
                foreach (var company in s.Second.Battalions[0].Companies)
                    EngagementBattleTestScenario.Empty(company);
                break;
            case EngagementBattleRefusal.MissingSide:
                // Rencontre au bord de la province, mais aucun participant ne vient de la voisine.
                battle = new Engagement(2, 1, s.Border, s.Province, 0.75);
                battle.AddParticipant(EngagementBattleTestScenario.Formation(s.Province, s.Red), 1);
                battle.AddParticipant(EngagementBattleTestScenario.Formation(s.Province, s.Blue), 1);
                break;
            case EngagementBattleRefusal.BattlefieldTooShallow:
                // Même province, vrai bord d'entrée, trop peu de bandes pour le second front.
                var small = new ProvinceHexGrid(field.Grid.Descriptor, 8, 8);
                ProvinceBorderLayout.Apply(small);
                field = new ProvinceBattlefieldGrid(field.Province, small, GrandSectorPartition.Build(small));
                break;
            case EngagementBattleRefusal.ParticipantWithoutSide:
                var neutral = EngagementBattleTestScenario.Formation(s.Province, new Country(3, "Neutre"));
                battle.AddParticipant(neutral, 1);
                break;
        }

        var before = State(s, battle);
        Assert.False(EngagementBattleBuilder.TryBuild(field, battle, out var ready, out var refusal, s.Diplomacy));
        Assert.Null(ready);
        Assert.Equal(expected, refusal);
        Assert.Equal(before, State(s, battle));
        Assert.Same(s.Field, s.Cache.GetOrGenerate(s.Battle));
    }

    [Fact]
    public void IndependentScenariosGiveTheSameOrderedDecisions()
    {
        static CompanyPlacement[] Prepare()
        {
            var s = new EngagementBattleTestScenario();
            Assert.True(EngagementBattleBuilder.TryBuild(s.Field, s.Battle, out var ready, out _));
            return ready.Companies.ToArray();
        }
        var first = Prepare();
        var second = Prepare();
        Assert.NotSame(first[0].Company, second[0].Company);
        Assert.Equal(first.Select(Key), second.Select(Key));

        static object Key(CompanyPlacement p) =>
            (p.Company.Name, p.Role, p.GrandSectorId, p.Cell, p.Point, p.FacingDegrees, p.FrontageMeters);
    }

    [Fact]
    public void WrongGridEndedEngagementAndDetachedParticipantAreInvalidCalls()
    {
        var s = new EngagementBattleTestScenario();
        var other = new EngagementBattleTestScenario();
        Assert.Throws<ArgumentException>(() =>
            EngagementBattleBuilder.TryBuild(other.Field, s.Battle, out _, out _));

        s.First.LeaveEngagement(s.Battle);
        Assert.Throws<InvalidOperationException>(() =>
            EngagementBattleBuilder.TryBuild(s.Field, s.Battle, out _, out _));

        other.Battle.End(null, 2);
        Assert.Throws<InvalidOperationException>(() =>
            EngagementBattleBuilder.TryBuild(other.Field, other.Battle, out _, out _));
    }
        [Fact]
    public void EncircledProvinceAndIsolatedIslandPrepareAndBuildTactically()
    {
        // 1. Poche encerclée (aucune voisine contrôlée par le camp entrant) : la préparation réussit.
        var encircled = new EngagementBattleTestScenario();
        encircled.Border.ChangeController(encircled.Blue);

        Assert.True(EngagementBattleBuilder.TryBuild(
            encircled.Field, encircled.Battle, out var encircledReady, out var encircledRefusal, encircled.Diplomacy));
        Assert.Equal(EngagementBattleRefusal.None, encircledRefusal);
        var encircledBuilt = EngagementBattleBuilder.BuildPrepared(encircledReady!);
        Assert.Equal(8, encircledBuilt.Battle.Deployments.Count);

        // 2. Province insulaire sans voisinage déclaré : la préparation et la construction réussissent.
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var island = new Province(40, "Ile", TerrainType.Plains, blue);
        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(island, Array.Empty<ProvinceNeighborBorder>());
        var cache = new ProvinceBattlefieldGridCache(catalog);
        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(red, blue);
        var system = new EngagementSystem(diplomacy);
        var dRed = EngagementBattleTestScenario.Formation(island, red);
        var dBlue = EngagementBattleTestScenario.Formation(island, blue);
        system.DetectProvinceEngagements(new[] { dRed, dBlue }, currentHour: 1);
        var battle = Assert.Single(system.ActiveEngagements);
        var field = cache.GetOrGenerate(battle);

        Assert.True(EngagementBattleBuilder.TryBuild(field, battle, out var islandReady, out var islandRefusal, diplomacy));
        Assert.Equal(EngagementBattleRefusal.None, islandRefusal);
        var islandBuilt = EngagementBattleBuilder.BuildPrepared(islandReady!);
        Assert.Equal(8, islandBuilt.Battle.Deployments.Count);
    }

    [Fact]
    public void TriangularWarOpensBilateralBattleAndProtectsProvinceControl()
    {
        // 1. Guerre sur place à trois (A vs B vs C) : ouverture bilatérale déterministe,
        //    indépendante de l'ordre des divisions, préparable sans ParticipantWithoutSide.
        static (int[] Countries, EngagementBattleRefusal Refusal) OpenOnSite(bool reverseOrder)
        {
            var red = new Country(1, "Rouge");
            var green = new Country(2, "Vert");
            var blue = new Country(3, "Bleu");
            var p = new Province(1, "P", TerrainType.Plains, blue);
            var border = new Province(2, "E", TerrainType.Plains, red);
            p.ConnectTo(border);
            var catalog = new ProvinceTerrainCatalog(20261125);
            catalog.SetBorders(p, new[] { new ProvinceNeighborBorder(border.Id, 90, 1) });
            catalog.SetBorders(border, new[] { new ProvinceNeighborBorder(p.Id, 270, 1) });
            var cache = new ProvinceBattlefieldGridCache(catalog);

            var diplomacy = new DiplomacySystem();
            diplomacy.DeclareWar(red, blue);
            diplomacy.DeclareWar(red, green);
            diplomacy.DeclareWar(blue, green);
            var system = new EngagementSystem(diplomacy);

            var dRed = EngagementBattleTestScenario.Formation(p, red);
            var dBlue = EngagementBattleTestScenario.Formation(p, blue);
            var dGreen = EngagementBattleTestScenario.Formation(p, green);
            var order = reverseOrder ? new[] { dGreen, dRed, dBlue } : new[] { dBlue, dRed, dGreen };

            system.DetectProvinceEngagements(order, currentHour: 1);
            var battle = Assert.Single(system.ActiveEngagements);
            Assert.False(dGreen.IsEngaged);
            EngagementBattleBuilder.TryBuild(cache.GetOrGenerate(battle), battle, out _, out var refusal, diplomacy);
            return (battle.Participants.Select(d => d.Country!.Id).OrderBy(id => id).ToArray(), refusal);
        }

        var normal = OpenOnSite(reverseOrder: false);
        var reversed = OpenOnSite(reverseOrder: true);
        Assert.Equal(new[] { 1, 3 }, normal.Countries);
        Assert.Equal(normal.Countries, reversed.Countries);
        Assert.Equal(EngagementBattleRefusal.None, normal.Refusal);

        // 2. Arrivées simultanées triangulaires dans SimulationEngine :
        //    Bleu stationné, Vert (en premier dans _divisions) et Rouge arrivent ensemble.
        //    Rouge (Id 1) ouvre contre Bleu (Id 2), Vert reste libre sans voler le contrôle de P.
        var engine = new SimulationEngine();
        var cRed = new Country(1, "Rouge");
        var cBlue = new Country(2, "Bleu");
        var cGreen = new Country(3, "Vert");
        engine.DeclareWar(cRed, cBlue);
        engine.DeclareWar(cRed, cGreen);
        engine.DeclareWar(cBlue, cGreen);

        var prov = new Province(1, "Champ", TerrainType.Plains, cBlue);
        var east = new Province(2, "Est", TerrainType.Plains, cRed);
        var west = new Province(3, "Ouest", TerrainType.Plains, cGreen);
        prov.ConnectTo(east);
        prov.ConnectTo(west);

        var divGreen = EngagementBattleTestScenario.Formation(west, cGreen);
        var divRed = EngagementBattleTestScenario.Formation(east, cRed);
        var divBlue = EngagementBattleTestScenario.Formation(prov, cBlue);
        engine.AddDivision(divGreen);
        engine.AddDivision(divRed);
        engine.AddDivision(divBlue);

        var march = new MovementPlan(DurationHours: 1, FuelPerHour: 0);
        Assert.True(divGreen.TryStartMovement(prov, march));
        Assert.True(divRed.TryStartMovement(prov, march));

        engine.Tick();

        var active = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(new[] { divRed, divBlue }.OrderBy(d => d.Country!.Id),
            active.Participants.OrderBy(d => d.Country!.Id));
        Assert.Equal(EngagementRole.Attacker, active.GetRole(divRed));
        Assert.Equal(EngagementRole.Defender, active.GetRole(divBlue));
        Assert.False(divGreen.IsEngaged);
        Assert.Same(prov, divGreen.CurrentProvince);
        Assert.Same(cBlue, prov.Controller);

        // 3. Un allié compatible (Jaune, en paix avec Rouge et en guerre contre Bleu) rejoint la coalition.
        var cYellow = new Country(4, "Jaune");
        var allyDiplomacy = new DiplomacySystem();
        allyDiplomacy.DeclareWar(cRed, cBlue);
        allyDiplomacy.DeclareWar(cYellow, cBlue);
        allyDiplomacy.DeclareWar(cGreen, cRed);
        allyDiplomacy.DeclareWar(cGreen, cBlue);
        allyDiplomacy.DeclareWar(cGreen, cYellow);
        var allySystem = new EngagementSystem(allyDiplomacy);
        var allyProv = new Province(10, "Coalition", TerrainType.Plains, cBlue);
        var allyBorder = new Province(11, "Bord", TerrainType.Plains, cRed);
        allyProv.ConnectTo(allyBorder);
        var allyCatalog = new ProvinceTerrainCatalog(20261125);
        allyCatalog.SetBorders(allyProv, new[] { new ProvinceNeighborBorder(allyBorder.Id, 90, 1) });
        allyCatalog.SetBorders(allyBorder, new[] { new ProvinceNeighborBorder(allyProv.Id, 270, 1) });
        var allyCache = new ProvinceBattlefieldGridCache(allyCatalog);

        var aRed = EngagementBattleTestScenario.Formation(allyProv, cRed);
        var aBlue = EngagementBattleTestScenario.Formation(allyProv, cBlue);
        var aYellow = EngagementBattleTestScenario.Formation(allyProv, cYellow);
        var aGreen = EngagementBattleTestScenario.Formation(allyProv, cGreen);
        allySystem.DetectProvinceEngagements(new[] { aGreen, aYellow, aRed, aBlue }, currentHour: 1);

        var allyBattle = Assert.Single(allySystem.ActiveEngagements);
        Assert.Equal(new[] { 1, 2, 4 }, allyBattle.Participants.Select(d => d.Country!.Id).OrderBy(id => id).ToArray());
        Assert.False(aGreen.IsEngaged);
        Assert.True(EngagementBattleBuilder.TryBuild(
            allyCache.GetOrGenerate(allyBattle), allyBattle, out _, out var allyRefusal, allyDiplomacy));
        Assert.Equal(EngagementBattleRefusal.None, allyRefusal);
    }

    [Fact]
    public void LegacyTriangularReinforcementIsExcludedWithoutStealingProvinceAndOpensNextBattle()
    {
        // Bataille Legacy déjà active dans P (Rouge vs Bleu) : Vert (en guerre avec les deux) arrive en renfort.
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var green = new Country(3, "Vert");
        engine.DeclareWar(red, blue);
        engine.DeclareWar(red, green);
        engine.DeclareWar(blue, green);

        var p = new Province(1, "P", TerrainType.Plains, blue);
        var west = new Province(2, "W", TerrainType.Plains, green);
        p.ConnectTo(west);

        var dRed = new Division("Red", p, 100, 100, country: red);
        var dBlue = new Division("Blue", p, 100, 100, country: blue);
        var dGreen = new Division("Green", west, 100, 100, country: green);
        engine.AddDivision(dRed);
        engine.AddDivision(dBlue);
        engine.AddDivision(dGreen);

        // Heure 1 : ouverture de la bataille Legacy Rouge vs Bleu.
        engine.Tick();
        var initial = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementCombatMode.LegacyOperational, engine.Engagements.GetCombatMode(initial));
        Assert.Equal(2, initial.Participants.Count);

        // Vert marche vers P pendant la bataille active.
        Assert.True(dGreen.TryStartMovement(p, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        engine.Tick();

        // Vert n'entre pas dans l'engagement bilatéral et ne vole pas le contrôle de P.
        Assert.True(initial.IsActive);
        Assert.False(dGreen.IsEngaged);
        Assert.Same(p, dGreen.CurrentProvince);
        Assert.DoesNotContain(dGreen, initial.Participants);
        Assert.Same(blue, p.Controller);

        // Une fois la bataille terminée (Bleu rompu), Vert ouvre immédiatement la bataille suivante contre Rouge.
        dBlue.LoseOrganization(100);
        engine.Tick();

        Assert.False(initial.IsActive);
        var followUp = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.NotSame(initial, followUp);
        Assert.Equal(new[] { 1, 3 }, followUp.Participants.Select(d => d.Country!.Id).OrderBy(id => id).ToArray());
    }
}