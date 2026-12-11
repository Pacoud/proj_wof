# WoF — Une carte de bataille à cheval sur deux provinces

Commit de départ `93eac942f520885748c97780be688f30e36dadbe` (`93eac94`, entrée des renforts par leur bord d’origine). Voir la [Reprise](ETAT_PROJET.md).

## Règles à saisir

- Dans un scénario autonome, joindre la bande du bord est d’une province à la bande du bord ouest de l’autre. Le scénario donne la largeur de chaque bande. Le raccord aligne toutes les rangées de deux grilles de même hauteur.
- Une case conserve le terrain, les éléments et l’altitude de la source. Sa provenance se lit par la paire province et indice de case d’origine. Les identifiants locaux sont uniques sur la carte commune.
- Le graphe relie les véritables voisins hexagonaux, y compris les diagonales à la frontière. Les rivières et les ponts intérieurs gardent leurs effets. Les liaisons de la frontière sont ouvertes dans ce lot.
- Le sol s’interpole dans le repère commun. L’itinéraire du moteur peut traverser la frontière dans les deux sens.
- Le scénario conserve l’engagement qu’il a créé, avec la province retenue au premier contact. La carte délimite les cases utilisables de part et d’autre.

## Fichiers du lot

| Fichier | Modification |
| --- | --- |
| `src/WoF.Simulation/Military/Combat/Tactical/CrossProvinceBattlefieldLayout.cs` | Nouveau constructeur et correspondance des cases. Bloc à saisir. |
| `tests/WoF.Simulation.Tests/Combat/Tactical/CrossProvinceBattlefieldLayoutTests.cs` | Tests du raccord et de la provenance. Bloc à saisir. |
| `Journaux_Dev.md` | Entrée de journal à saisir. |
| `docs/CONCEPTION_CHAMP_DE_BATAILLE.md` | Section 1 complétée avec le rôle de la province du contact et celui de la carte. |
| `docs/ETAT_PROJET.md` | Reprise actualisée et lien vers ce guide. |
| `docs/ITERATION_EN_COURS.md` | Blocs, journal et preuves de vérification. |

## 1. Carte commune

Créer `src/WoF.Simulation/Military/Combat/Tactical/CrossProvinceBattlefieldLayout.cs` avec le contenu suivant. Un scénario appelle `Build`, crée sa `TacticalBattle` avec l’engagement du scénario et le `Battlefield` obtenu, puis appelle `DefineGeometry` sur la carte de cette bataille.

```csharp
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
```

## 2. Tests

Créer `tests/WoF.Simulation.Tests/Combat/Tactical/CrossProvinceBattlefieldLayoutTests.cs` avec le contenu suivant.

```csharp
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
```

## 3. Entrée à saisir dans le journal

Compléter le précédent marqueur avec le hash de l’itération déjà commise, `93eac942f520885748c97780be688f30e36dadbe`. Ajouter ensuite ce bloc à la fin de `Journaux_Dev.md`.

```markdown
# COMMIT #
### Combat — Une carte de bataille à cheval sur deux provinces

Un scénario peut maintenant créer une carte commune avec deux bandes de provinces. Le même itinéraire peut partir d’une province et se terminer dans l’autre.

**Règle et modifications**

Le scénario choisit une profondeur sur le bord est d’une grille et sur le bord ouest de l’autre. `CrossProvinceBattlefieldLayout.Build` exige deux provinces distinctes et des grilles de même hauteur. Il recopie les bandes dans un seul repère hexagonal en gardant le terrain, l’altitude, le couvert et les bords intérieurs de rivière avec ou sans pont. Les liaisons à la jonction sont ouvertes.

`TacticalBattlefieldBuilder.Build` transforme la grille locale en secteurs et en liaisons. `DefineGeometry` reprend la géométrie existante, qui interpole le sol entre les centres des cases des deux provinces. `GetSector` et `GetSource` convertissent la paire province et indice source en secteur de la carte et inversement. Deux cases de même indice peuvent ainsi garder des terrains et des altitudes différents. `TacticalRouteFinder` utilise le même graphe pour les trajets locaux et traversants. La province du premier contact reste celle fixée par l’engagement du scénario.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `SameLocalCellIndexKeepsItsOwnSourceAndTerrain` | Distinguer deux indices identiques en conservant la provenance, le terrain, les éléments et l’altitude. |
| `CrossingRouteUsesTheCorrectNeighborInBothDirections` | Vérifier les traversées horizontales et diagonales et la distance d’une liaison. |
| `EvenWestRowHasNoDiagonalToOddEastRowAndRouteIsStable` | Vérifier l’absence de faux voisin et le choix reproductible à distance égale. |
| `RiversAndBridgesStayOnInternalEdgesAndTheJoinIsOpen` | Vérifier les rivières et les ponts internes, ainsi que l’ouverture de la frontière. |
| `GroundInterpolatesAcrossTheJoinWithoutChangingTheContactProvince` | Vérifier l’altitude entre les centres et l’identité de la province du contact. |
| `RejectsInvalidWidthsMismatchedHeightsAndDuplicateProvinceIdentities` | Refuser les bandes ou les grilles incompatibles. |
| `RejectsUnknownOrExcludedCellsAndForeignSectorWithSameIdentifier` | Contrôler les indices d’origine et l’appartenance des secteurs par référence. |
```

## 4. Vérifications après saisie

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~CrossProvinceBattlefieldLayoutTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Jouer les mutations en copie, une par une, puis relancer le build et les deux suites avec les sources restaurées.

| Test visé | Mutations |
| --- | --- |
| `SameLocalCellIndexKeepsItsOwnSourceAndTerrain` | Donner aux cases de l’est leur terrain depuis l’ouest. Arrondir l’altitude du sol. Omettre les éléments du terrain. Renvoyer la province ouest pour une case de l’est. Omettre le décalage d’origine dans la bande ouest. |
| `CrossingRouteUsesTheCorrectNeighborInBothDirections` | Décaler la bande est d’une colonne dans la recherche. Couper la frontière. Supprimer les seules diagonales de jonction. |
| `EvenWestRowHasNoDiagonalToOddEastRowAndRouteIsStable` | Ajouter un voisin diagonal invalide. Inverser le départage par identifiant de `TacticalRouteFinder`. |
| `RiversAndBridgesStayOnInternalEdgesAndTheJoinIsOpen` | Omettre les rivières intérieures. Omettre les ponts. |
| `GroundInterpolatesAcrossTheJoinWithoutChangingTheContactProvince` | Lire l’altitude de la case qui contient le point au lieu d’interpoler. Dans `Engagement`, prendre systématiquement la province ouest pour la rencontre du témoin. |
| `RejectsInvalidWidthsMismatchedHeightsAndDuplicateProvinceIdentities` | Accepter deux grilles de la même province. Accepter une grille est plus haute. |
| `RejectsUnknownOrExcludedCellsAndForeignSectorWithSameIdentifier` | Accepter un indice extérieur à la largeur de la bande. Lire l’identifiant du secteur sans contrôler sa référence. |

## Hors du lot

Le raccordement à la campagne, les routes et rivières à la frontière, l’entrée des renforts, le contrôle provincial, les cartes qui se recouvrent et le tick de combat complet sur cette carte restent à étudier. Le scénario d’essai utilise un raccord est–ouest à hauteur égale.

## 5. Vérification des blocs avant la saisie

Archive jetable de `93eac94` sous Debian WSL, SDK 10.0.401, avec les deux blocs C# de ce guide. Après restauration des mutations, `dotnet build PrototypeWoF.slnx -c Release --no-restore` réussit avec 0 avertissement et 0 erreur. La commande filtrée de la section 4 passe les 11 nouveaux cas. `dotnet test PrototypeWoF.slnx -c Release --no-build` passe les 1 146 tests, aucun ignoré.

Les 18 mutations compilent et chacune fait échouer au moins un test du lot. Aucune ne survit. Les relevés des tests qui échouent figurent dans `benchmark-results/wof-raccord-20261211/mutations.txt`. La vérification de la saisie dans le dépôt reste à faire.

## 6. Coût du raccord à grande échelle

Archive jetable de `93eac94` avec le bloc moteur du guide. Mesure Release séquentielle sans profileur sous Debian 13 WSL, SDK 10.0.401, runtime .NET 10.0.12, 12 processeurs logiques exposés et GC workstation. Terrain synthétique plat, graine `20261122`, grilles sources déjà en mémoire. Un témoin continu a les mêmes dimensions et le même contenu que la carte à deux bandes. À chaque passage, le montage reconstruit le découpage et le graphe. Les six recherches sont chronométrées sur des graphes déjà construits et parcourent deux trajets locaux, deux traversées courtes et deux traversées longues. L’ordre du témoin et du scénario alterne à chaque passage.

Seconde série avec 12 échauffements et 30 passages mesurés. Les temps sont les médianes en millisecondes. Les allocations sont les moyennes par opération complète en Mio. Le maximum conserve la passe la plus lente.

| Cases | Opération | Carte continue (médiane / max) | Deux bandes (médiane / max) | Allocations continue / deux bandes |
| ---: | --- | ---: | ---: | ---: |
| 2 000 | Montage du graphe | 7,84 / 17,59 ms | 7,00 / 28,29 ms | 1,57 / 1,59 Mio |
| 2 000 | Six itinéraires | 2,71 / 12,42 ms | 2,85 / 40,61 ms | 0,84 / 0,84 Mio |
| 18 000 | Montage du graphe | 19,86 / 33,81 ms | 41,19 / 47,19 ms | 14,14 / 14,34 Mio |
| 18 000 | Six itinéraires | 18,37 / 51,55 ms | 14,01 / 23,59 ms | 6,92 / 6,92 Mio |
| 36 000 | Montage du graphe | 64,69 / 95,83 ms | 62,55 / 92,08 ms | 24,26 / 24,67 Mio |
| 36 000 | Six itinéraires | 45,56 / 75,25 ms | 41,47 / 69,83 ms | 10,24 / 10,24 Mio |

Les graphes ont respectivement 5 821, 53 463 et 107 213 liaisons, dont 99, 287 et 287 à la jonction. Les six trajets ont les mêmes suites de cases et les mêmes longueurs que le témoin à chaque passage. À 36 000 cases, les deux traversées longues prennent 249 et 319 liaisons. Les allocations de recherche sont proches à taille égale et augmentent avec la taille de la carte. Les temps des recherches à taille égale restent dispersés. À 18 000 cases, les deux séries observent environ 21 ms supplémentaires au montage. À 36 000 cases, la différence de médiane au montage change de signe entre les deux séries et la copie représente environ 0,41 Mio alloué en plus.

Le montage mesuré s’arrête au graphe et à la correspondance des cases. La génération des grilles sources, la pose de la géométrie, la mémoire conservée, le tick complet et les rafales d’ordres de mouvement restent à mesurer. Les six recherches correspondent à un lot fixe. Elles ne donnent pas le coût d’une heure à 10 000 compagnies.

Source locale du microbenchmark et relevés par passage dans `benchmark-results/wof-raccord-20261211/`. Fichiers `CrossProvinceMicrobenchmark.cs`, `cross-province.jsonl` (4 échauffements et 20 passages) et `cross-province-confirmation.jsonl`. Le moteur mesuré contient le bloc de ce guide, SHA-256 `9b9cfb3e0f290bbe2ed7d4ac9fc22a20c7f89c4b8a63879487a0c425ff977edc`. SHA-256 du microbenchmark `614fcf0a2a03b5af2b80d4e25647408390638fd9c037e5c638ed850d8ebd5dc9`.

Pour rejouer la mesure en archive, y copier le microbenchmark sous `src/WoF.Benchmarks/` et ajouter ce point d’entrée après les imports de `Program.cs`.

```csharp
if (args.Length > 0 && args[0] == "cross-province")
{
    Environment.ExitCode = CrossProvinceMicrobenchmark.Run(args[1..]);
    return;
}
```

```bash
dotnet build src/WoF.Benchmarks/WoF.Benchmarks.csproj -c Release --no-restore
dotnet run --project src/WoF.Benchmarks/WoF.Benchmarks.csproj -c Release --no-build -- cross-province 20 4
dotnet run --project src/WoF.Benchmarks/WoF.Benchmarks.csproj -c Release --no-build -- cross-province 30 12
```
