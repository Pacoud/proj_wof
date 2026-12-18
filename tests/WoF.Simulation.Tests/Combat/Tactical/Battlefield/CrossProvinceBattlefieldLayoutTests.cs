using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.World;
using WoF.Simulation.World.Terrain;
using static WoF.Simulation.Tests.Combat.Tactical.TacticalGridTestFactory;

namespace WoF.Simulation.Tests.Combat.Tactical;

public sealed class CrossProvinceBattlefieldLayoutTests
{
    [Fact]
    public void SameLocalCellIndexKeepsItsOwnSourceAndTerrain()
    {
        var west = CreateSource(10, columns: 4);
        var east = CreateSource(20, columns: 6);
        // La même valeur désigne l'avant-dernière colonne d'A et la
        // première colonne de B, dans les deux cas dans la rangée 1.
        const int sharedCellIndex = 6;
        west.SetTerrain(sharedCellIndex, TerrainType.Forest);
        west.SetElevation(sharedCellIndex, 25.25f);
        west.AddFeature(sharedCellIndex, TerrainCellFeature.Woods | TerrainCellFeature.Road);
        east.SetTerrain(sharedCellIndex, TerrainType.Urban);
        east.SetElevation(sharedCellIndex, 102.75f);
        east.AddFeature(sharedCellIndex, TerrainCellFeature.Buildings);

        var layout = CrossProvinceBattlefieldLayout.Build(west, 2, east, 3);
        var map = CreateMap(layout);
        var westSector = layout.GetSector(10, sharedCellIndex);
        var eastSector = layout.GetSector(20, sharedCellIndex);

        Assert.NotEqual(westSector.Id, eastSector.Id);
        Assert.Equal((10, sharedCellIndex), layout.GetSource(westSector));
        Assert.Equal((20, sharedCellIndex), layout.GetSource(eastSector));
        Assert.Equal(TerrainType.Forest, westSector.DominantTerrain);
        Assert.Equal(TerrainType.Urban, eastSector.DominantTerrain);
        Assert.Equal(SectorFeature.Woods | SectorFeature.Road, westSector.Features);
        Assert.Equal(SectorFeature.Buildings, eastSector.Features);
        Assert.Equal(25.25, map.GetSectorCenterPoint(westSector).GroundElevationMeters);
        Assert.Equal(102.75, map.GetSectorCenterPoint(eastSector).GroundElevationMeters);
        Assert.Same(eastSector, map.FindSectorAt(westSector, map.GetSectorCenterPoint(eastSector)));
        Assert.Equal((2 + 3) * west.Rows, layout.Battlefield.Sectors.Count);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 2)]
    public void CrossingRouteUsesTheCorrectNeighborInBothDirections(int westRow, int eastRow)
    {
        var west = CreateSource(10, columns: 4);
        var east = CreateSource(20, columns: 6);
        var layout = CrossProvinceBattlefieldLayout.Build(west, 1, east, 1);
        var map = CreateMap(layout);
        var start = layout.GetSector(10, Cell(west, 3, westRow));
        var finish = layout.GetSector(20, Cell(east, 0, eastRow));
        var startPoint = map.GetSectorCenterPoint(start);
        var finishPoint = map.GetSectorCenterPoint(finish);

        double spacing = ProvinceHexGrid.SpacingMeters;
        double expectedDx = westRow == eastRow ? spacing : spacing / 2;
        double expectedDy = (eastRow - westRow) * spacing * HexCoord.RowSpacingFactor;
        Assert.Equal(expectedDx, finishPoint.XMeters - startPoint.XMeters, 8);
        Assert.Equal(expectedDy, finishPoint.YMeters - startPoint.YMeters, 8);
        Assert.True(layout.Battlefield.AreConnected(start, finish));

        var outward = TacticalRouteFinder.Find(layout.Battlefield, start, finish, _ => true);
        var returnRoute = TacticalRouteFinder.Find(layout.Battlefield, finish, start, _ => true);
        Assert.Equal(new[] { start, finish }, outward.Sectors);
        Assert.Equal(new[] { finish, start }, returnRoute.Sectors);
        Assert.Equal(spacing, outward.TotalDistanceMeters);
        Assert.Equal(spacing, returnRoute.TotalDistanceMeters);
    }

    [Fact]
    public void EvenWestRowHasNoDiagonalToOddEastRowAndRouteIsStable()
    {
        var west = CreateSource(10, columns: 4);
        var east = CreateSource(20, columns: 6);
        var layout = CrossProvinceBattlefieldLayout.Build(west, 1, east, 1);
        var rebuilt = CrossProvinceBattlefieldLayout.Build(west, 1, east, 1);
        var start = layout.GetSector(10, Cell(west, 3, 0));
        var finish = layout.GetSector(20, Cell(east, 0, 1));

        Assert.False(layout.Battlefield.AreConnected(start, finish));
        Assert.Equal(
            layout.Battlefield.Sectors.Select(sector => (sector.Id, layout.GetSource(sector))).ToArray(),
            rebuilt.Battlefield.Sectors.Select(sector => (sector.Id, rebuilt.GetSource(sector))).ToArray());
        Assert.Equal(
            layout.Battlefield.Connections.Select(connection => (connection.A.Id, connection.B.Id)).ToArray(),
            rebuilt.Battlefield.Connections.Select(connection => (connection.A.Id, connection.B.Id)).ToArray());

        var route = TacticalRouteFinder.Find(layout.Battlefield, start, finish, _ => true);
        var rebuiltRoute = TacticalRouteFinder.Find(
            rebuilt.Battlefield,
            rebuilt.GetSector(10, Cell(west, 3, 0)),
            rebuilt.GetSector(20, Cell(east, 0, 1)),
            _ => true);
        Assert.Equal(new[] { start, layout.GetSector(20, Cell(east, 0, 0)), finish }, route.Sectors);
        Assert.Equal(2 * ProvinceHexGrid.SpacingMeters, route.TotalDistanceMeters);
        Assert.Equal(route.Sectors.Select(layout.GetSource).ToArray(),
            rebuiltRoute.Sectors.Select(rebuilt.GetSource).ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RiversAndBridgesStayOnInternalEdgesAndTheJoinIsOpen(bool bridge)
    {
        var west = CreateSource(10, columns: 4);
        var east = CreateSource(20, columns: 6);
        int westInner = Cell(west, 2, 0);
        int westBorder = Cell(west, 3, 0);
        int eastBorder = Cell(east, 0, 0);
        int eastInner = Cell(east, 1, 0);

        west.SetRiverEdge(west.GetCoord(westInner), 0);
        east.SetRiverEdge(east.GetCoord(eastBorder), 0);
        if (bridge)
        {
            west.SetBridge(westInner, 0);
            east.SetBridge(eastBorder, 0);
        }

        // Chaque source peut marquer son propre bord. La couture du scénario
        // est franchissable tant qu'aucune règle ne raccorde ces marques.
        west.SetRiverEdge(west.GetCoord(westBorder), 0);
        east.SetRiverEdge(east.GetCoord(eastBorder), 3);

        var layout = CrossProvinceBattlefieldLayout.Build(west, 2, east, 2);
        var a = layout.GetSector(10, westInner);
        var b = layout.GetSector(10, westBorder);
        var c = layout.GetSector(20, eastBorder);
        var d = layout.GetSector(20, eastInner);

        Assert.Equal(bridge, layout.Battlefield.AreConnected(a, b));
        Assert.True(layout.Battlefield.AreConnected(b, c));
        Assert.Equal(bridge, layout.Battlefield.AreConnected(c, d));
        if (bridge)
        {
            var route = TacticalRouteFinder.Find(layout.Battlefield, a, d, _ => true);
            Assert.Equal(new[] { a, b, c, d }, route.Sectors);
            Assert.Equal(3 * ProvinceHexGrid.SpacingMeters, route.TotalDistanceMeters);
        }
    }

    [Fact]
    public void GroundInterpolatesAcrossTheJoinWithoutChangingTheContactProvince()
    {
        var west = CreateSource(10, columns: 4, elevation: 10.25f);
        var east = CreateSource(20, columns: 6, elevation: 90.75f);
        var layout = CrossProvinceBattlefieldLayout.Build(west, 2, east, 3);
        var provinceA = new Province(10, "A");
        var provinceB = new Province(20, "B");
        provinceA.ConnectTo(provinceB);
        var engagement = new Engagement(1, 0, provinceA, provinceB, connectionProgress: 0.6);
        var battle = new TacticalBattle(engagement, layout.Battlefield);
        var map = new TacticalGeometryMap(battle);
        layout.DefineGeometry(map);

        var before = layout.GetSector(10, Cell(west, 3, 1));
        var after = layout.GetSector(20, Cell(east, 0, 1));
        var a = map.GetSectorCenterPoint(before);
        var b = map.GetSectorCenterPoint(after);
        Assert.Equal(10.25, a.GroundElevationMeters);
        Assert.Equal(90.75, b.GroundElevationMeters);
        double half = (b.XMeters - a.XMeters) / 2;
        Assert.Equal(30.375, map.GetGroundPoint(before, a.XMeters + half / 2, a.YMeters).GroundElevationMeters, 8);
        Assert.Equal(50.5, map.GetGroundPoint(before, a.XMeters + half, a.YMeters).GroundElevationMeters, 8);
        Assert.Equal(70.625, map.GetGroundPoint(after, b.XMeters - half / 2, b.YMeters).GroundElevationMeters, 8);
        Assert.Same(engagement, map.Battle.Engagement);
        Assert.Same(provinceB, engagement.BattlefieldProvince);
        Assert.Same(provinceA, engagement.MeetingBorderNeighbor);
    }

    [Fact]
    public void RejectsInvalidWidthsMismatchedHeightsAndDuplicateProvinceIdentities()
    {
        var west = CreateSource(10, columns: 4);
        var east = CreateSource(20, columns: 6);
        var tall = CreateSource(20, columns: 6, rows: 4);
        var sameProvinceAsWest = CreateSource(10, columns: 6);

        Assert.Throws<ArgumentNullException>(() => CrossProvinceBattlefieldLayout.Build(null!, 1, east, 1));
        Assert.Throws<ArgumentNullException>(() => CrossProvinceBattlefieldLayout.Build(west, 1, null!, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CrossProvinceBattlefieldLayout.Build(west, 0, east, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CrossProvinceBattlefieldLayout.Build(west, 5, east, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CrossProvinceBattlefieldLayout.Build(west, 1, east, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CrossProvinceBattlefieldLayout.Build(west, 1, east, 7));
        Assert.Throws<ArgumentException>(() => CrossProvinceBattlefieldLayout.Build(west, 1, tall, 1));
        Assert.Throws<ArgumentException>(() => CrossProvinceBattlefieldLayout.Build(west, 1, sameProvinceAsWest, 1));
    }

    [Fact]
    public void RejectsUnknownOrExcludedCellsAndForeignSectorWithSameIdentifier()
    {
        var west = CreateSource(10, columns: 4);
        var east = CreateSource(20, columns: 6);
        var layout = CrossProvinceBattlefieldLayout.Build(west, 1, east, 1);
        var otherLayout = CrossProvinceBattlefieldLayout.Build(west, 1, east, 1);

        Assert.Throws<InvalidOperationException>(() => layout.GetSector(30, 0));
        Assert.Throws<InvalidOperationException>(() => layout.GetSector(10, Cell(west, 2, 0)));
        Assert.Throws<InvalidOperationException>(() => layout.GetSector(20, Cell(east, 1, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.GetSector(10, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => layout.GetSector(20, east.CellCount));
        var original = layout.GetSector(20, Cell(east, 0, 0));
        var foreign = otherLayout.GetSector(20, Cell(east, 0, 0));
        Assert.Equal(original.Id, foreign.Id);
        Assert.Throws<InvalidOperationException>(() => layout.GetSource(foreign));
    }

    private static ProvinceHexGrid CreateSource(int id, int columns, int rows = 3, float elevation = 0)
    {
        var descriptor = new ProvinceTerrainDescriptor(
            id, 1, TerrainType.Plains, Array.Empty<ProvinceNeighborBorder>());
        var grid = new ProvinceHexGrid(descriptor, columns, rows);
        for (int cell = 0; cell < grid.CellCount; cell++)
            grid.SetElevation(cell, elevation);
        return grid;
    }

    private static TacticalGeometryMap CreateMap(CrossProvinceBattlefieldLayout layout)
    {
        var engagement = new Engagement(1, 0, new Province(10, "A"));
        var battle = new TacticalBattle(engagement, layout.Battlefield);
        var map = new TacticalGeometryMap(battle);
        layout.DefineGeometry(map);
        return map;
    }
}