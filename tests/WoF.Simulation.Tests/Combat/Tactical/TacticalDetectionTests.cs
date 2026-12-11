
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.Military.Composition;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;
using static WoF.Simulation.Tests.Combat.Tactical.TacticalGridTestFactory;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class TacticalDetectionTests
{
    private sealed record Scenario(
        TacticalBattle Battle,
        TacticalGeometryMap Geometry,
        DiplomacySystem Diplomacy,
        TacticalPerceptionState Perception,
        CompanyDeployment Observer,
        CompanyDeployment SecondObserver,
        CompanyDeployment Target,
        Division French,
        Division German);

    private static Division MakeDivision(
        string name,
        Country country,
        Province province,
        int companies)
    {
        var division = new Division(
            name, province,
            fuel: 100, ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower: companies * 100,
                infantryEquipment: 0,
                artillery: 0,
                tanks: 0));

        var battalion = new Battalion(
            1, "Bataillon", BattalionType.Infantry);

        for (int i = 1; i <= companies; i++)
        {
            battalion.AddCompany(new Company(
                i,
                $"Compagnie {i}",
                CompanyType.Infantry,
                new CompanyComposition(manpower: 100)));
        }

        division.AddBattalion(battalion);
        division.EnableHierarchicalResources();
        return division;
    }

    private static Scenario CreateScenario(
        double targetX = 123,
        double targetY = 17,
        double observerFacing = 90,
        bool placeTarget = true)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Battle");

        var french = MakeDivision(
            "France", france, province, 2);

        var german = MakeDivision(
            "Germany", germany, province, 1);

        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(france, germany);

        var engagements = new EngagementSystem(diplomacy);

        engagements.DetectProvinceEngagements(
            new[] { french, german },
            currentHour: 1);

        var engagement =
            Assert.Single(engagements.ActiveEngagements);

        var field = new TacticalBattlefield();
        var sector = new BattleSector(
            1, "Secteur", TerrainType.Hills);

        field.AddSector(sector);

        var battle = new TacticalBattle(
            engagement, field);

        var observer = battle.DeployCompany(
            french.Battalions[0].Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var secondObserver = battle.DeployCompany(
            french.Battalions[0].Companies[1],
            sector,
            CompanyDeploymentRole.FrontLine);

        var target = battle.DeployCompany(
            german.Battalions[0].Companies[0],
            sector,
            CompanyDeploymentRole.FrontLine);

        var geometry = new TacticalGeometryMap(battle);
        geometry.DefineSector(
            sector, 0, 0, radiusMeters: 500);

        geometry.PlaceCompany(
            observer,
            new TacticalPoint(0, 0, 100),
            observerFacing,
            frontageMeters: 40);

        if (placeTarget)
        {
            geometry.PlaceCompany(
                target,
                new TacticalPoint(targetX, targetY, 100),
                facingDegrees: 90,
                frontageMeters: 40);
        }

        return new Scenario(
            battle,
            geometry,
            diplomacy,
            new TacticalPerceptionState(battle),
            observer,
            secondObserver,
            target,
            french,
            german);
    }

    private static TacticalSignatureFrame Frame(
        Scenario s,
        TacticalActivity activity,
        TacticalConcealment concealment)
    {
        var frame = new TacticalSignatureFrame(s.Battle);

        frame.Set(
            s.Target,
            new TacticalUnitSignature(
                activity,
                concealment));

        return frame;
    }

    private static TacticalDetectionProfile Profile(
        double visual = 200,
        double acoustic = 300,
        double fov = 120)
    {
        return new TacticalDetectionProfile(
            maxVisualRangeMeters: visual,
            maxAcousticRangeMeters: acoustic,
            fieldOfViewDegrees: fov,
            localizationCellMeters: 50);
    }

    private static void Update(
        Scenario s,
        TacticalSignatureFrame frame,
        long hour,
        TacticalDetectionProfile? profile = null)
    {
        TacticalDetectionSystem.Update(
            s.Battle,
            s.Geometry,
            s.Diplomacy,
            s.Perception,
            frame,
            hour,
            profile ?? Profile());
    }

    private static void AddRidge(Scenario s)
    {
        s.Geometry.AddLineObstacle(
            new TacticalLineObstacle(
                1,
                "Crête",
                TacticalLineObstacleKind.Ridge,
                50, -30,
                50, 30,
                topElevationMeters: 120));
    }

    [Fact]
    public void MissingSignature_DoesNotAssumeExposedUnit()
    {
        var s = CreateScenario();

        var emptyFrame = new TacticalSignatureFrame(
            s.Battle);

        Update(s, emptyFrame, hour: 1);

        Assert.Empty(s.Perception.GetReports(s.Observer));
    }

    [Fact]
    public void ConcealedStationaryUnit_CanBeRevealedByFiring()
    {
        var s = CreateScenario();

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.Strong),
            hour: 1,
            profile: Profile(acoustic: 0));

        // Portee effective :
        // 200 * 1.0 * 0.25 = 50 m.
        Assert.Empty(s.Perception.GetReports(s.Observer));

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Firing,
                TacticalConcealment.Strong),
            hour: 2,
            profile: Profile(acoustic: 0));

        // Portee effective :
        // 200 * 2.5 * 0.25 = 125 m.
        var report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            report.CurrentObservationLevel);

        Assert.Equal(2L, report.LastLocatedHour);
    }

    [Fact]
    public void FiringBehindRidge_IsHeardButNotLocalized()
    {
        var s = CreateScenario();
        AddRidge(s);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Firing,
                TacticalConcealment.None),
            hour: 1);

        var report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Suspected,
            report.BestKnownLevel);

        Assert.Null(report.LastKnownPosition);
        Assert.Null(report.LastLocatedHour);
        Assert.Null(report.EstimatedCompanyType);

        Assert.True(report.IsCurrentlyObserved);
    }

    [Fact]
    public void FiringOutsideView_IsAudibleWithoutVisualContact()
    {
        var s = CreateScenario(observerFacing: 270);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Firing,
                TacticalConcealment.None),
            hour: 1);

        var report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        // L'observateur regarde a l'ouest,
        // la cible se trouve a l'est.
        Assert.Equal(
            TacticalKnowledgeLevel.Suspected,
            report.CurrentObservationLevel);

        Assert.Null(report.LastKnownPosition);
    }

    [Fact]
    public void VisualObservation_DoesNotRevealExactCoordinates()
    {
        var s = CreateScenario();

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1);

        var report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        var realPoint =
            s.Geometry.GetPosition(s.Target)!.Point;

        Assert.Equal(
            new TacticalPoint(123, 17, 100),
            realPoint);

        Assert.Equal(
            new TacticalPoint(100, 0, 100),
            report.LastKnownPosition);

        Assert.NotEqual(
            realPoint,
            report.LastKnownPosition);

        Assert.Equal(
            50.0,
            report.PositionUncertaintyMeters);

        Assert.Null(report.EstimatedCompanyType);
        Assert.Equal(1L, report.LastLocatedHour);
    }

    [Fact]
    public void VisualAndAcousticSignals_ProduceOnlyOneTrack()
    {
        var s = CreateScenario();

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Firing,
                TacticalConcealment.None),
            hour: 1);

        var reports =
            s.Perception.GetReports(s.Observer);

        var report = Assert.Single(reports);

        // La vision fournit une localisation.
        // Elle prend le pas sur la suspicion sonore.
        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            report.CurrentObservationLevel);

        Assert.NotNull(report.LastKnownPosition);
    }

    [Fact]
    public void Movement_IncreasesVisualDetectability()
    {
        var s = CreateScenario(
            targetX: 170,
            targetY: 0);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 150,
                acoustic: 0));

        Assert.Empty(s.Perception.GetReports(s.Observer));

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Moving,
                TacticalConcealment.None),
            hour: 2,
            profile: Profile(
                visual: 150,
                acoustic: 0));

        // Portee visuelle : 150 * 1.4 = 210 m.
        Assert.Single(
            s.Perception.GetReports(s.Observer));
    }

    [Fact]
    public void BeyondVisualAndAcousticRange_NoContactIsCreated()
    {
        var s = CreateScenario(
            targetX: 350,
            targetY: 0);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Firing,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 100,
                acoustic: 200));

        // Vision : 100 * 2.5 = 250 m.
        // Audition : 200 m.
        // Distance reelle : 350 m.
        Assert.Empty(s.Perception.GetReports(s.Observer));
    }

    [Fact]
    public void SilentAfterFiring_MakesOldReportStale()
    {
        var s = CreateScenario();
        AddRidge(s);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Firing,
                TacticalConcealment.Strong),
            hour: 1);

        var initial = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Suspected,
            initial.BestKnownLevel);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.Strong),
            hour: 2);

        var stale = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(initial.TrackId, stale.TrackId);
        Assert.Equal(1L, stale.LastObservedHour);
        Assert.False(stale.IsCurrentlyObserved);
        Assert.Null(stale.CurrentObservationLevel);
    }

    [Fact]
    public void Observation_DoesNotSpreadOrDamageMilitaryUnits()
    {
        var s = CreateScenario();

        var frenchBefore =
            s.French.GetCurrentResourceTotals();

        var germanBefore =
            s.German.GetCurrentResourceTotals();

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Firing,
                TacticalConcealment.None),
            hour: 1);

        Assert.Single(s.Perception.GetReports(s.Observer));

        // Le second observateur n'a pas de position
        // geometrique, ni de rapport automatiquement
        // partage par le premier.
        Assert.Empty(
            s.Perception.GetReports(s.SecondObserver));

        Assert.Equal(
            frenchBefore,
            s.French.GetCurrentResourceTotals());

        Assert.Equal(
            germanBefore,
            s.German.GetCurrentResourceTotals());

        Assert.Equal(3, s.Battle.Deployments.Count);
    }

    [Fact]
    public void InvalidInputs_AreRejectedBeforeUpdatingMemory()
    {
        var s = CreateScenario();
        var other = CreateScenario();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TacticalUnitSignature(
                (TacticalActivity)999,
                TacticalConcealment.None));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Profile(visual: -10));

        var foreignFrame = Frame(
            other,
            TacticalActivity.Firing,
            TacticalConcealment.None);

        Assert.Throws<InvalidOperationException>(() =>
            Update(s, foreignFrame, hour: 1));

        var localFrame = Frame(
            s,
            TacticalActivity.Stationary,
            TacticalConcealment.None);

        Assert.Throws<InvalidOperationException>(() =>
            localFrame.Set(
                other.Target,
                new TacticalUnitSignature(
                    TacticalActivity.Firing,
                    TacticalConcealment.None)));

        Assert.Empty(s.Perception.GetReports(s.Observer));

        // On verifie aussi la progression temporelle.
        Update(s, localFrame, hour: 5);

        Assert.Throws<InvalidOperationException>(() =>
            Update(s, localFrame, hour: 4));
    }




    [Theory]
    [InlineData(200.0, true)]
    [InlineData(200.01, false)]
    public void OptimizedDetectionPreservesVisualRangeBoundary(
        double targetDistance,
        bool expectedDetection)
    {
        var s = CreateScenario(
            targetX: targetDistance,
            targetY: 0);

        var frame = Frame(
            s,
            TacticalActivity.Stationary,
            TacticalConcealment.None);

        Update(
            s,
            frame,
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0,
                fov: 360));

        var reports = s.Perception.GetReports(s.Observer);

        if (expectedDetection)
        {
            var report = Assert.Single(reports);

            Assert.Equal(
                TacticalKnowledgeLevel.Located,
                report.CurrentObservationLevel);
        }
        else
        {
            Assert.Empty(reports);
        }
    }



    [Fact]
    public void OptimizedDetectionPreservesAcousticOnlyContact()
    {
        var s = CreateScenario(
            targetX: 123,
            targetY: 17,
            observerFacing: 270);

        AddRidge(s);

        var frame = Frame(
            s,
            TacticalActivity.Firing,
            TacticalConcealment.Strong);

        Update(
            s,
            frame,
            hour: 1,
            profile: Profile(
                visual: 20,
                acoustic: 300,
                fov: 90));

        var report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Suspected,
            report.CurrentObservationLevel);

        Assert.Null(report.LastKnownPosition);
        Assert.Null(report.LastLocatedHour);
        Assert.True(report.IsCurrentlyObserved);
    }



    [Fact]
    public void OptimizedDetectionPreservesBidirectionalObservations()
    {
        var s = CreateScenario();

        var frame = Frame(
            s,
            TacticalActivity.Firing,
            TacticalConcealment.None);

        // L'observateur francais possede lui aussi
        // une signature visible par son adversaire.
        frame.Set(
            s.Observer,
            new TacticalUnitSignature(
                TacticalActivity.Stationary,
                TacticalConcealment.None));

        Update(
            s,
            frame,
            hour: 1,
            profile: Profile(
                visual: 250,
                acoustic: 300,
                fov: 360));

        var frenchReport = Assert.Single(
            s.Perception.GetReports(s.Observer));

        var germanReport = Assert.Single(
            s.Perception.GetReports(s.Target));

        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            frenchReport.CurrentObservationLevel);

        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            germanReport.CurrentObservationLevel);

        // La deuxieme compagnie francaise n'a
        // pas de position geometrique.
        Assert.Empty(
            s.Perception.GetReports(s.SecondObserver));

        Assert.NotNull(frenchReport.LastKnownPosition);
        Assert.NotNull(germanReport.LastKnownPosition);
    }


    [Fact]
    public void DetectionSnapshotDoesNotPersistAcrossHours()
    {
        var s = CreateScenario(
            targetX: 170,
            targetY: 0);

        var firstFrame = Frame(
            s,
            TacticalActivity.Stationary,
            TacticalConcealment.Strong);

        Update(
            s,
            firstFrame,
            hour: 1,
            profile: Profile(visual: 150, acoustic: 0));

        Assert.Empty(s.Perception.GetReports(s.Observer));

        var secondFrame = Frame(
            s,
            TacticalActivity.Moving,
            TacticalConcealment.None);

        Update(
            s,
            secondFrame,
            hour: 2,
            profile: Profile(visual: 150, acoustic: 0));

        var report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            report.CurrentObservationLevel);

        Assert.Equal(2L, report.LastLocatedHour);

        // Plus aucune signature observable.
        Update(
            s,
            new TacticalSignatureFrame(s.Battle),
            hour: 3,
            profile: Profile(visual: 150, acoustic: 0));

        report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.False(report.IsCurrentlyObserved);
        Assert.Equal(2L, report.LastLocatedHour);
    }



    [Fact]
    public void DetectionSnapshotPreservesDirectionalVisibility()
    {
        var s = CreateScenario(
            targetX: 100,
            targetY: 0,
            observerFacing: 90);

        var frame = Frame(
            s,
            TacticalActivity.Stationary,
            TacticalConcealment.None);

        frame.Set(
            s.Observer,
            new TacticalUnitSignature(
                TacticalActivity.Stationary,
                TacticalConcealment.None));

        Update(
            s,
            frame,
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0,
                fov: 90));

        // L'observateur regarde vers l'est.
        var observedTarget = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            observedTarget.CurrentObservationLevel);

        // La cible regarde aussi vers l'est.
        // L'observateur se trouve derriere elle.
        Assert.Empty(s.Perception.GetReports(s.Target));
    }


    [Theory]
    [InlineData(123.0, 17.0, true)]
    // Centres confondus : la vue vers le centre reste inconnue.
    [InlineData(5e-11, 0.0, false)]
    public void NoObstacleFastPathMatchesReferenceSight(
        double targetX,
        double targetY,
        bool expectedCenterVisible)
    {
        var s = CreateScenario(
            targetX: targetX,
            targetY: targetY,
            observerFacing: 90);

        Assert.Empty(s.Geometry.LineObstacles);

        var reference = TacticalSightEvaluator.Evaluate(
            s.Geometry,
            s.Observer,
            s.Target);

        Assert.Equal(
            expectedCenterVisible,
            reference.Status ==
                TacticalSightStatus.ClearOfKnownObstacles);

        // Le raccourci sans obstacle donne la même réponse que
        // l'évaluateur complet, vers le centre.
        var a = s.Geometry.GetPosition(s.Observer)!.Point;
        var b = s.Geometry.GetPosition(s.Target)!.Point;

        Assert.Equal(
            expectedCenterVisible,
            TacticalSightEvaluator.IsClearWithoutObstacles(
                a, b, a.HorizontalDistanceTo(b)));

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0,
                fov: 360));

        // Dans les deux cas, la cible est localisée : par son centre,
        // ou, centres confondus, par les extrémités de son front, à
        // 20 m (option b, choix 5 de l'étape 2b ; avant 2b, aucune
        // observation dans ce cas).
        var report = Assert.Single(
            s.Perception.GetReports(s.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            report.CurrentObservationLevel);
    }

    [Fact]
    public void FastPathDoesNotBypassRealObstacles()
    {
        var s = CreateScenario();

        AddRidge(s);

        Assert.NotEmpty(s.Geometry.LineObstacles);

        var reference = TacticalSightEvaluator.Evaluate(
            s.Geometry,
            s.Observer,
            s.Target);

        Assert.Equal(
            TacticalSightStatus.BlockedByObstacle,
            reference.Status);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0));

        Assert.Empty(
            s.Perception.GetReports(s.Observer));
    }



    [Fact]
    public void FullCircleFieldOfViewDetectsBehindObserver()
    {
        var fullCircle = CreateScenario(
            targetX: 100,
            targetY: 0,
            observerFacing: 270);

        Update(
            fullCircle,
            Frame(
                fullCircle,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0,
                fov: 360));

        var report = Assert.Single(
            fullCircle.Perception.GetReports(
                fullCircle.Observer));

        Assert.Equal(
            TacticalKnowledgeLevel.Located,
            report.CurrentObservationLevel);

        // Meme position, mais champ limite a 90°.
        var narrow = CreateScenario(
            targetX: 100,
            targetY: 0,
            observerFacing: 270);

        Update(
            narrow,
            Frame(
                narrow,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0,
                fov: 90));

        Assert.Empty(
            narrow.Perception.GetReports(narrow.Observer));
    }

    [Fact]
    public void FullCircleFieldOfViewStillRespectsObstacles()
    {
        var s = CreateScenario();
        AddRidge(s);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0,
                fov: 360));

        Assert.Empty(
            s.Perception.GetReports(s.Observer));
    }

    [Fact]
    public void FullCircleFieldOfViewStillRespectsRange()
    {
        var s = CreateScenario(
            targetX: 350,
            targetY: 0,
            observerFacing: 270);

        Update(
            s,
            Frame(
                s,
                TacticalActivity.Stationary,
                TacticalConcealment.None),
            hour: 1,
            profile: Profile(
                visual: 200,
                acoustic: 0,
                fov: 360));

        Assert.Empty(
            s.Perception.GetReports(s.Observer));
    }

    public sealed class TacticalWoodlandDetectionTests
    {
    // Rangée paire, centres à x = 200 × colonne, lisières est/ouest à ±100 m.
    private const int Row = 4;

    private static GridBattle Field(Func<double, bool> woods,
        Func<double, double>? elevation = null)
    {
        return CreateBattle(CreateGrid(9, 9,
            (x, _) => elevation?.Invoke(x) ?? 0,
            (x, _) => woods(x) ? TerrainCellFeature.Woods : TerrainCellFeature.None));
    }

    private static TacticalPerceptionState Observe(GridBattle field, CompanyDeployment target,
        TacticalActivity activity = TacticalActivity.Stationary,
        TacticalPerceptionState? perception = null, long hour = 1, TacticalDetectionProfile? profile = null)
    {
        var signatures = new TacticalSignatureFrame(field.Battle);
        signatures.Set(target, new TacticalUnitSignature(activity, TacticalConcealment.None));
        perception ??= new TacticalPerceptionState(field.Battle);
        TacticalDetectionSystem.Update(field.Battle, field.Map, field.Diplomacy, perception,
            signatures, hour, profile ?? new TacticalDetectionProfile(1000, 1000, 360));
        return perception;
    }

    [Fact]
    public void SameTarget_IsLocatedOnlyFromTheNearWoodlandEdge()
    {
        var field = Field(x => x == 800);
        var west = Place(field, field.French, 0, 3, Row, dx: -90);
        var east = Place(field, field.French, 1, 5, Row, dx: -90);
        var target = Place(field, field.German, 0, 4, Row, dx: -90);

        // Même cible en x = 710, même distance de 200 m. Les deux regards
        // traversent respectivement 10 m et 190 m dans sa case boisée.
        var state = Observe(field, target);
        Assert.Equal(TacticalKnowledgeLevel.Located,
            Assert.Single(state.GetReports(west)).CurrentObservationLevel);
        Assert.Empty(state.GetReports(east));
    }

    [Fact]
    public void VisibleFrontEnd_ReportsTheClearingSector()
    {
        var field = Field(x => x == 800);
        var observer = Place(field, field.French, 0, 2, Row);
        var target = Place(field, field.German, 0, 4, Row,
            facingDegrees: 0, frontageMeters: 250);

        // Centre en x = 800, extrémité ouest en x = 675 dans la clairière.
        var report = Assert.Single(Observe(field, target).GetReports(observer));
        var clearing = field.Layout.GetSector(Cell(field.Grid, 3, Row));
        Assert.Equal(TacticalKnowledgeLevel.Located, report.CurrentObservationLevel);
        Assert.Equal(clearing.Id, report.CurrentObservedSectorId);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void SameWoodedCell_CountsOnlyTheDistanceBetweenTheUnits(int distance, bool visible)
    {
        var field = Field(x => x == 800);
        var observer = Place(field, field.French, 0, 4, Row);
        var target = Place(field, field.German, 0, 4, Row, dx: distance);

        var reports = Observe(field, target).GetReports(observer);
        if (visible)
            Assert.Equal(TacticalKnowledgeLevel.Located, Assert.Single(reports).CurrentObservationLevel);
        else
            Assert.Empty(reports);
    }

    [Theory]
    [InlineData(true, false, true, 4)]
    [InlineData(false, true, true, 4)]
    [InlineData(true, true, false, 4)]
    [InlineData(true, true, false, 5)]
    public void DistinctEndCells_AddTheirWoodedLengths(bool westWood, bool eastWood,
        bool visible, int eastColumn)
    {
        var field = Field(x => (westWood && x == 600) || (eastWood && x == 200 * eastColumn));
        var observer = Place(field, field.French, 0, 3, Row, dx: 80);
        var target = Place(field, field.German, 0, eastColumn, Row, dx: -80);

        // Deux portions de 20 m, contiguës ou séparées par une case ouverte.
        var reports = Observe(field, target).GetReports(observer);
        if (visible)
            Assert.Equal(TacticalKnowledgeLevel.Located, Assert.Single(reports).CurrentObservationLevel);
        else
            Assert.Empty(reports);
    }

    [Fact]
    public void MovingOutOfTheWood_ChangesTheNextObservation()
    {
        var field = Field(x => x == 800);
        var observer = Place(field, field.French, 0, 2, Row);
        var target = Place(field, field.German, 0, 4, Row);
        var state = Observe(field, target);
        Assert.Empty(state.GetReports(observer));

        var clearing = field.Layout.GetSector(Cell(field.Grid, 3, Row));
        field.Map.RelocateCompany(target, clearing, field.Layout.GetCellCenter(clearing));
        target.ApplyMovementArrival(clearing, target.Role);
        Observe(field, target, perception: state, hour: 2);
        var report = Assert.Single(state.GetReports(observer));
        Assert.Equal(TacticalKnowledgeLevel.Located, report.CurrentObservationLevel);
        Assert.Equal(clearing.Id, report.CurrentObservedSectorId);
    }

    [Fact]
    public void FiringInsideTheWood_IsHeardWithoutAVisualLocation()
    {
        var field = Field(x => x == 800);
        var observer = Place(field, field.French, 0, 3, Row);
        var target = Place(field, field.German, 0, 4, Row);
        var report = Assert.Single(Observe(field, target, TacticalActivity.Firing).GetReports(observer));

        Assert.Equal(TacticalKnowledgeLevel.Suspected, report.CurrentObservationLevel);
        Assert.Null(report.LastKnownPosition);
    }

    [Theory]
    [InlineData(0, 0, true, false)]
    [InlineData(120, 0, true, false)]
    [InlineData(172, 0, true, false)]
    [InlineData(240, 0, true, true)]
    [InlineData(240, 250, true, false)]
    [InlineData(240, 250, false, false)]
    public void WoodedSlope_AccountsForBothCanopyAndTerrain(
        double observerPlateau, double ridgeHeight, bool wooded, bool visible)
    {
        // Observateur en x = 400, cible en x = 800. La case boisée de la
        // cible commence en x = 700. Du plateau à 120 m, le regard traverse
        // environ 44 m sous la canopée ; à 240 m, environ 22 m.
        var field = Field(x => wooded && x == 800, x => x <= 400 ? observerPlateau :
            x == 600 ? ridgeHeight : 0);
        var observer = Place(field, field.French, 0, 2, Row);
        var target = Place(field, field.German, 0, 4, Row);
        var sight = TacticalSightEvaluator.Evaluate(field.Map, observer, target);

        Assert.Equal(ridgeHeight > 0 ? TacticalSightStatus.BlockedByTerrain :
            TacticalSightStatus.ClearOfKnownObstacles, sight.Status);
        var reports = Observe(field, target).GetReports(observer);
        if (visible)
            Assert.Equal(TacticalKnowledgeLevel.Located, Assert.Single(reports).CurrentObservationLevel);
        else
            Assert.Empty(reports);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidWoodDepthIsRejected(double depth)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TacticalDetectionProfile(1000, 0, 360, 50, depth));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(40, true)]
    public void ScenarioCanSetTheVisibleWoodDepth(double depth, bool visible)
    {
        var field = Field(x => x == 800);
        var observer = Place(field, field.French, 0, 4, Row);
        var target = Place(field, field.German, 0, 4, Row, dx: 40);
        var profile = new TacticalDetectionProfile(1000, 0, 360, 50, depth);

        var reports = Observe(field, target, profile: profile).GetReports(observer);
        Assert.Equal(visible, reports.Any(r => r.CurrentObservationLevel == TacticalKnowledgeLevel.Located));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    public void ObliqueEdge_UsesTheActualSideOfTheHexagon(int direction)
    {
        var field = Field(x => x == 800);
        var grid = field.Grid;
        int cell = Cell(grid, 4, Row);
        int near = grid.GetNeighborIndex(cell, direction);
        int far = grid.GetNeighborIndex(cell, HexCoord.Opposite(direction));
        var nearObserver = Place(field, field.French, 0, grid.GetColumn(near), grid.GetRow(near));
        var farObserver = Place(field, field.French, 1, grid.GetColumn(far), grid.GetRow(far));

        // Le point visé est à 80 m du centre vers le côté oblique choisi.
        var target = Place(field, field.German, 0, 4, Row, frontageMeters: 1,
            dx: 0.4 * (grid.GetCenterXMeters(near) - grid.GetCenterXMeters(cell)),
            dy: 0.4 * (grid.GetCenterYMeters(near) - grid.GetCenterYMeters(cell)));
        var state = Observe(field, target);
        Assert.Equal(TacticalKnowledgeLevel.Located,
            Assert.Single(state.GetReports(nearObserver)).CurrentObservationLevel);
        Assert.Empty(state.GetReports(farObserver));
    }
}


}
