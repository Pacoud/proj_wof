using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Military.Combat.Tactical;

/// <summary>
/// Carte de scénario qui joint le bord est d'une province au bord ouest
/// d'une autre. Les deux bandes occupent toute la hauteur des grilles.
/// </summary>
public sealed class CrossProvinceBattlefieldLayout
{
    private readonly ProvinceBattlefieldLayout _layout;
    private readonly Band _west;
    private readonly Band _east;

    public TacticalBattlefield Battlefield => _layout.Battlefield;

    private CrossProvinceBattlefieldLayout(
        ProvinceBattlefieldLayout layout, Band west, Band east)
    {
        _layout = layout;
        _west = west;
        _east = east;
    }

    public static CrossProvinceBattlefieldLayout Build(
        ProvinceHexGrid west, int westColumns,
        ProvinceHexGrid east, int eastColumns)
    {
        ArgumentNullException.ThrowIfNull(west);
        ArgumentNullException.ThrowIfNull(east);
        if (westColumns <= 0 || westColumns > west.Columns)
            throw new ArgumentOutOfRangeException(nameof(westColumns));
        if (eastColumns <= 0 || eastColumns > east.Columns)
            throw new ArgumentOutOfRangeException(nameof(eastColumns));
        if (west.Rows != east.Rows)
            throw new ArgumentException("The grids must have the same number of rows.", nameof(east));
        if (west.Descriptor.ProvinceId == east.Descriptor.ProvinceId)
            throw new ArgumentException("The grids must come from distinct provinces.", nameof(east));

        int columns = checked(westColumns + eastColumns);
        _ = checked(columns * west.Rows);
        var westBand = new Band(
            west.Descriptor.ProvinceId, west.Columns, west.Columns - westColumns, westColumns);
        var eastBand = new Band(east.Descriptor.ProvinceId, east.Columns, 0, eastColumns);

        // Le repère joint reprend les rangées décalées de la grille existante.
        // Son descripteur est requis par la grille locale sans porter la provenance des cases.
        var descriptor = new ProvinceTerrainDescriptor(
            west.Descriptor.ProvinceId, west.Descriptor.WorldSeed, west.Descriptor.DominantTerrain, []);
        var grid = new ProvinceHexGrid(descriptor, columns, west.Rows);
        CopyBand(west, westBand, grid, destinationColumn: 0);
        CopyBand(east, eastBand, grid, destinationColumn: westColumns);

        // Tous les grands secteurs de la grille locale appartiennent à cette carte de scénario.
        var partition = GrandSectorPartition.Build(grid);
        var layout = TacticalBattlefieldBuilder.Build(grid, partition, partition.Sectors.Select(s => s.Id));
        return new CrossProvinceBattlefieldLayout(layout, westBand, eastBand);
    }

    public BattleSector GetSector(int provinceId, int sourceCell)
    {
        Band band = provinceId == _west.ProvinceId ? _west : _east;
        if (provinceId != band.ProvinceId)
            throw new InvalidOperationException("Province does not belong to this battlefield.");
        if (sourceCell < 0 || sourceCell >= band.SourceColumns * _layout.Grid.Rows)
            throw new ArgumentOutOfRangeException(nameof(sourceCell));

        int row = sourceCell / band.SourceColumns;
        int column = sourceCell % band.SourceColumns - band.FirstColumn;
        if (column < 0 || column >= band.Width)
            throw new InvalidOperationException("Cell is not in the selected province band.");

        int offset = provinceId == _west.ProvinceId ? 0 : _west.Width;
        return _layout.GetSector(row * _layout.Grid.Columns + offset + column);
    }

    /// <summary>Retrouve la province et l'indice de la grille d'origine.</summary>
    public (int ProvinceId, int CellIndex) GetSource(BattleSector sector)
    {
        int cell = _layout.GetCellIndex(sector);
        int row = _layout.Grid.GetRow(cell);
        int column = _layout.Grid.GetColumn(cell);
        if (column < _west.Width)
            return (_west.ProvinceId, row * _west.SourceColumns + _west.FirstColumn + column);

        return (_east.ProvinceId, row * _east.SourceColumns + column - _west.Width);
    }

    public void DefineGeometry(TacticalGeometryMap map) => _layout.DefineGeometry(map);

    private static void CopyBand(
        ProvinceHexGrid source, Band band, ProvinceHexGrid destination, int destinationColumn)
    {
        int lastColumn = band.FirstColumn + band.Width;
        for (int row = 0; row < source.Rows; row++)
        {
            for (int column = band.FirstColumn; column < lastColumn; column++)
            {
                int sourceCell = row * source.Columns + column;
                int destinationCell = row * destination.Columns + destinationColumn + column - band.FirstColumn;
                destination.SetElevation(destinationCell, source.GetElevation(sourceCell));
                destination.SetTerrain(destinationCell, source.GetTerrain(sourceCell));
                destination.AddFeature(destinationCell, source.GetFeatures(sourceCell));

                // Copier une seule fois les bords intérieurs. Le raccord est ouvert.
                for (int direction = 0; direction < HexCoord.DirectionCount / 2; direction++)
                {
                    if (!source.IsRiverEdge(sourceCell, direction))
                        continue;

                    int neighbor = source.GetNeighborIndex(sourceCell, direction);
                    if (neighbor < 0)
                        continue;
                    int neighborColumn = source.GetColumn(neighbor);
                    if (neighborColumn < band.FirstColumn || neighborColumn >= lastColumn)
                        continue;

                    destination.SetRiverEdge(destination.GetCoord(destinationCell), direction);
                    if (source.HasBridge(sourceCell, direction))
                        destination.SetBridge(destinationCell, direction);
                }
            }
        }
    }

    private readonly record struct Band(int ProvinceId, int SourceColumns, int FirstColumn, int Width);
}