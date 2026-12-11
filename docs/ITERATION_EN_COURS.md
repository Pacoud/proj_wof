# WoF — Visibilité en lisière boisée

**Base de saisie** · `ee7d2d57d642fbd38a4bd3dfd5c67eb819724d60`, branche `Combat_Refonte_Universel`. [Reprise du projet](ETAT_PROJET.md) · [Règle de conception](CONCEPTION_CHAMP_DE_BATAILLE.md#5-détection-et-tir-sur-la-grille-étape-2-faite)

Deux observateurs à 200 m de la même compagnie peuvent voir des choses différentes. Dans le test de lisière, le regard du premier traverse 10 m de bois jusqu’à la cible, celui du second 190 m. Un autre scénario place un observateur en hauteur. Le relief peut couper la vue ou laisser passer le regard au-dessus du feuillage sur une partie du trajet.

## Règles à saisir

- Pour le centre, puis chacune des deux extrémités du front, appliquer le contrôle visuel au point effectivement examiné. Le terrain agit par la géométrie du trajet. La signature de la compagnie conserve son rôle propre.
- Si le relief et les obstacles laissent passer le regard, additionner les portions boisées dans les cases de départ et d’arrivée sous le sommet du feuillage. Une même portion compte une fois. Le couvert intermédiaire relève du contrôle géométrique existant.
- Le seuil inclusif est une distance **horizontale en mètres**, réglable par le scénario. La valeur de départ proposée est **30 m**, provisoire. La canopée du jeu reprend la hauteur de bois de la grille. Une pente peut faire passer le regard au-dessus du feuillage avant la sortie du bois.
- La première partie du front que l’observateur localise fournit le secteur rapporté. Une compagnie qui tire à portée acoustique peut encore produire un contact suspecté.

**Fichiers du lot (6).** Le créateur saisit les changements dans [TacticalDetectionSystem.cs](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDetectionSystem.cs), [TacticalDetectionTests.cs](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalDetectionTests.cs) et [Journaux_Dev.md](../Journaux_Dev.md). Le guide, [la conception](CONCEPTION_CHAMP_DE_BATAILLE.md) et [la Reprise](ETAT_PROJET.md) portent la documentation. Les numéros ci-dessous renvoient à la base de saisie. Utiliser les extraits comme repères après chaque insertion.

**Repères dans la base.** La boucle de détection examine chaque point du front et enregistre le secteur du premier point vu (`TacticalDetectionSystem.cs:290`, `:312`). Elle traite ensuite l’audition (`:339`). L’évaluateur partagé avec le tir contrôle le relief et le couvert intermédiaire (`TacticalSightEvaluator.cs:357`, `TacticalDirectFireEvaluator.cs:229`). La hauteur des bois est définie dans `TacticalTerrainSurface.cs:16`.

## 1. Profil et détection

Fichier `src/WoF.Simulation/Military/Combat/Tactical/TacticalDetectionSystem.cs`. Pour chaque bloc, remplacer **une fois** l’extrait « Repère » par le bloc « À saisir ».

### 1.1 Importer la grille provinciale

Emplacement dans la base, ligne 2.

Repère

```csharp
using WoF.Simulation.Diplomacy;
```

À saisir

```csharp
using WoF.Simulation.Diplomacy;
using WoF.Simulation.World.Terrain;
```

### 1.2 Régler la profondeur visible

Emplacement dans la base, lignes 13 à 57. Remplacer toutes les propriétés et le constructeur d’origine, depuis `MaxVisualRangeMeters` jusqu’à l’accolade fermante du constructeur incluse. Le commentaire XML de `MaxDetectionRangeMeters` suit ce bloc.

Si la première version du bloc est déjà saisie, rétablir `public double FieldOfViewDegrees { get; }` juste avant `LocalizationCellMeters` et retirer l’accolade ouvrante isolée juste après `MaxVisibleWoodDepthMeters = maxVisibleWoodDepthMeters;`. Le premier `if` sur `maxVisualRangeMeters` suit directement cette affectation après une ligne vide.

Repère

```csharp
    public double MaxVisualRangeMeters { get; }
    public double MaxAcousticRangeMeters { get; }
    public double FieldOfViewDegrees { get; }
    public double LocalizationCellMeters { get; }

    public TacticalDetectionProfile(
        double maxVisualRangeMeters,
        double maxAcousticRangeMeters,
        double fieldOfViewDegrees,
        double localizationCellMeters = 50)
    {
        if (!double.IsFinite(maxVisualRangeMeters)
            || maxVisualRangeMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxVisualRangeMeters));
        }

        if (!double.IsFinite(maxAcousticRangeMeters)
            || maxAcousticRangeMeters < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxAcousticRangeMeters));
        }

        if (!double.IsFinite(fieldOfViewDegrees)
            || fieldOfViewDegrees <= 0
            || fieldOfViewDegrees > 360)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fieldOfViewDegrees));
        }

        if (!double.IsFinite(localizationCellMeters)
            || localizationCellMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(localizationCellMeters));
        }

        MaxVisualRangeMeters = maxVisualRangeMeters;
        MaxAcousticRangeMeters = maxAcousticRangeMeters;
        FieldOfViewDegrees = fieldOfViewDegrees;
        LocalizationCellMeters = localizationCellMeters;
    }
```

À saisir

```csharp
    public double MaxVisualRangeMeters { get; }
    public double MaxAcousticRangeMeters { get; }
    public double FieldOfViewDegrees { get; }
    public double LocalizationCellMeters { get; }
    public double MaxVisibleWoodDepthMeters { get; }

    // Valeur de jeu provisoire. Les appels existants gardent leur signature.
    public TacticalDetectionProfile(
        double maxVisualRangeMeters,
        double maxAcousticRangeMeters,
        double fieldOfViewDegrees,
        double localizationCellMeters = 50)
        : this(maxVisualRangeMeters, maxAcousticRangeMeters, fieldOfViewDegrees,
            localizationCellMeters, maxVisibleWoodDepthMeters: 30)
    {
    }

    public TacticalDetectionProfile(
        double maxVisualRangeMeters,
        double maxAcousticRangeMeters,
        double fieldOfViewDegrees,
        double localizationCellMeters,
        double maxVisibleWoodDepthMeters)
    {
        if (!double.IsFinite(maxVisibleWoodDepthMeters) || maxVisibleWoodDepthMeters < 0)
            throw new ArgumentOutOfRangeException(nameof(maxVisibleWoodDepthMeters));

        MaxVisibleWoodDepthMeters = maxVisibleWoodDepthMeters;

        if (!double.IsFinite(maxVisualRangeMeters)
            || maxVisualRangeMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxVisualRangeMeters));
        }

        if (!double.IsFinite(maxAcousticRangeMeters)
            || maxAcousticRangeMeters < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxAcousticRangeMeters));
        }

        if (!double.IsFinite(fieldOfViewDegrees)
            || fieldOfViewDegrees <= 0
            || fieldOfViewDegrees > 360)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fieldOfViewDegrees));
        }

        if (!double.IsFinite(localizationCellMeters)
            || localizationCellMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(localizationCellMeters));
        }

        MaxVisualRangeMeters = maxVisualRangeMeters;
        MaxAcousticRangeMeters = maxAcousticRangeMeters;
        FieldOfViewDegrees = fieldOfViewDegrees;
        LocalizationCellMeters = localizationCellMeters;
    }
```

### 1.3 Transmettre le réglage pour le point du front examiné

Emplacement dans la base, ligne 307.

Repère

```csharp
                || !HasClearSight(geometry, eye, point, distance))
```

À saisir

```csharp
                || !HasClearSight(geometry, eye, point, distance, profile.MaxVisibleWoodDepthMeters))
```

### 1.4 Recevoir la profondeur visible

Emplacement dans la base, lignes 382 à 386.

Repère

```csharp
    private static bool HasClearSight(
        TacticalGeometryMap geometry,
        TacticalPoint eye,
        TacticalPoint point,
        double distance)
```

À saisir

```csharp
    private static bool HasClearSight(
        TacticalGeometryMap geometry,
        TacticalPoint eye,
        TacticalPoint point,
        double distance,
        double maxWoodDepth)
```

### 1.5 Combiner relief, obstacles et végétation des extrémités

Emplacement dans la base, lignes 399 à 406.

Repère

```csharp
        // Obstacles tracés ou relief : l'evaluateur complet,
        // comme pour le tir.
        return TacticalSightEvaluator.EvaluatePoints(
                geometry,
                eye,
                point).Status
            == TacticalSightStatus.ClearOfKnownObstacles;
    }
```

À saisir

```csharp
        // La même hauteur définit le rayon pour le relief et pour la canopée.
        const double eyeHeight = 1.7;
        if (TacticalSightEvaluator.EvaluatePoints(geometry, eye, point, eyeHeight, eyeHeight)
            .Status != TacticalSightStatus.ClearOfKnownObstacles)
            return false;

        if (geometry.Terrain is not { } terrain)
            return true;

        int startCell = terrain.FindCell(eye.XMeters, eye.YMeters);
        int endCell = terrain.FindCell(point.XMeters, point.YMeters);
        double startEnd = WoodedEndFraction(terrain.Grid, startCell, eye, point);
        double endStart = startCell == endCell ? 1 :
            1 - WoodedEndFraction(terrain.Grid, endCell, point, eye);

        // Réunion des portions boisées. Un regard dans une seule case ou
        // longeant une arête commune compte chaque mètre une seule fois.
        double depth = startEnd >= endStart
            ? DepthBelowCanopy(terrain, eye, point, distance, eyeHeight, 0, 1)
            : DepthBelowCanopy(terrain, eye, point, distance, eyeHeight, 0, startEnd)
                + DepthBelowCanopy(terrain, eye, point, distance, eyeHeight, endStart, 1);

        return depth <= maxWoodDepth + 1e-7; // tolérance en mètres au seuil inclusif
    }

    // Fraction du segment comprise entre une extrémité et sa sortie du bois.
    // Le point de départ est dans la case. Un seul côté par paire de côtés
    // parallèles peut donc être un côté de sortie.
    private static double WoodedEndFraction(
        ProvinceHexGrid grid, int cell, TacticalPoint from, TacticalPoint to)
    {
        if (cell < 0 || (grid.GetFeatures(cell) & TerrainCellFeature.Woods) == 0)
            return 0;

        double x = from.XMeters - grid.GetCenterXMeters(cell);
        double y = from.YMeters - grid.GetCenterYMeters(cell);
        double dx = to.XMeters - from.XMeters;
        double dy = to.YMeters - from.YMeters;
        const double n = HexCoord.RowSpacingFactor; // composante verticale des normales obliques
        double exit = 1;

        Clip(x, dx);
        Clip(0.5 * x + n * y, 0.5 * dx + n * dy);
        Clip(-0.5 * x + n * y, -0.5 * dx + n * dy);
        return Math.Max(0, exit);

        void Clip(double offset, double travel)
        {
            if (travel == 0)
                return;
            double side = Math.CopySign(ProvinceHexGrid.SpacingMeters / 2, travel);
            exit = Math.Min(exit, (side - offset) / travel);
        }
    }

    // Intègre uniquement la partie du rayon située sous le sommet des bois.
    // Le sol est lu aux bornes de tranches courtes. Si le rayon traverse le
    // sommet entre deux bornes, seule la fraction correspondante est comptée.
    private static double DepthBelowCanopy(TacticalTerrainSurface terrain,
        TacticalPoint a, TacticalPoint b, double distance, double eyeHeight,
        double start, double end)
    {
        if (end <= start)
            return 0;

        double meters = (end - start) * distance;
        int slices = Math.Max(1, (int)Math.Ceiling(meters / TacticalTerrainSurface.SightSampleSpacingMeters));
        double sliceMeters = meters / slices;
        double previous = Clearance(start);
        double depth = 0;
        for (int i = 1; i <= slices; i++)
        {
            double current = Clearance(start + (end - start) * i / slices);
            if (previous <= 0 && current <= 0)
                depth += sliceMeters;
            else if ((previous < 0) != (current < 0))
            {
                double below = -Math.Min(previous, current);
                double above = Math.Max(previous, current);
                depth += sliceMeters * below / (below + above);
            }
            previous = current;
        }
        return depth;

        double Clearance(double t)
        {
            double x = a.XMeters + (b.XMeters - a.XMeters) * t;
            double y = a.YMeters + (b.YMeters - a.YMeters) * t;
            double ray = a.GroundElevationMeters + eyeHeight
                + (b.GroundElevationMeters - a.GroundElevationMeters) * t;
            return ray - (terrain.GetGroundElevation(x, y) + TacticalTerrainSurface.WoodsHeightMeters);
        }
    }
```

## 2. Tests

Fichier `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalDetectionTests.cs`.

### 2.1 Imports

À la ligne 7, immédiatement après `using WoF.Simulation.World;`, ajouter les deux lignes suivantes.

```csharp
using WoF.Simulation.World.Terrain;
using static WoF.Simulation.Tests.Combat.Tactical.TacticalGridTestFactory;
```

### 2.2 Scénarios

Ajouter la classe à la fin du fichier, **après la dernière accolade `}` de `TacticalDetectionTests`**, alignée à gauche à la ligne 972 dans la base. La déclaration `public sealed class TacticalWoodlandDetectionTests` commence également en première colonne. Le montage utilise la grille réelle du moteur et interroge la mémoire de l’observateur après `TacticalDetectionSystem.Update`.

Si la nouvelle classe est imbriquée dans l’ancienne, déplacer l’accolade finale de `TacticalDetectionTests` avant la déclaration de `TacticalWoodlandDetectionTests`. Chaque classe aura ainsi ses propres accolades de fermeture et son nom dans l’espace de noms du fichier.

```csharp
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
```

## 3. Journal à saisir

Dans `Journaux_Dev.md`, compléter le repère du lot radio à la ligne 8991 avec `# COMMIT ee7d2d57d642fbd38a4bd3dfd5c67eb819724d60 #`. Ajouter ensuite l’entrée ci-dessous à la fin du journal. Son nouveau repère reste vide.

```markdown
# COMMIT #
### Combat — Visibilité en lisière boisée

Une même compagnie peut être localisée depuis la lisière et rester hors de vue depuis l’autre côté du bois. Sur une pente, la vue dépend aussi de la hauteur du regard au-dessus du feuillage. Le contact localisé se rapporte à la partie du front que l’observateur a effectivement vue.

**Règle et modifications**

- `TacticalDetectionSystem.TryDetect` examine le centre et les extrémités du front. Pour chaque point à portée et dans le champ visuel, `HasClearSight` interroge d’abord `TacticalSightEvaluator.EvaluatePoints`. Le relief, les obstacles du scénario et le couvert intermédiaire peuvent arrêter le regard à ce stade.
- Sur une carte de province, `TacticalTerrainSurface.FindCell` retrouve les deux cases occupées par les extrémités du rayon. Pour chaque extrémité boisée, `WoodedEndFraction` projette le rayon sur les trois axes perpendiculaires aux côtés de l’hexagone. La première sortie délimite la portion boisée. Les intervalles contigus ou superposés sont réunis.
- `DepthBelowCanopy` lit le sol interpolé aux bornes de tranches de 25 m au plus. Il compare le rayon au sommet du feuillage. Quand le regard franchit ce sommet pendant une tranche, une interpolation donne la fraction de longueur parcourue sous les bois. La somme est une distance horizontale.
- `TacticalDetectionProfile.MaxVisibleWoodDepthMeters` fixe la profondeur visible, avec un seuil inclusif de 30 m par défaut, à calibrer. Le constructeur historique délègue à la surcharge qui accepte le réglage de scénario.
- La détection reprend les positions à chaque passe. Elle peut donc retrouver une cible sortie du bois et rapporter le secteur d’une extrémité visible. Un contact uniquement acoustique conserve le niveau suspecté et une position inconnue.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `SameTarget_IsLocatedOnlyFromTheNearWoodlandEdge` | Distinguer les deux regards vers la même compagnie à distance égale. |
| `VisibleFrontEnd_ReportsTheClearingSector` | Localiser le secteur de l’extrémité dégagée quand le centre est masqué. |
| `SameWoodedCell_CountsOnlyTheDistanceBetweenTheUnits` | Compter une case commune une fois et vérifier la borne de 30 m. |
| `DistinctEndCells_AddTheirWoodedLengths` | Additionner deux portions courtes, contiguës ou séparées par une clairière. |
| `MovingOutOfTheWood_ChangesTheNextObservation` | Relire la position après l’arrivée du déplacement, à l’heure suivante. |
| `FiringInsideTheWood_IsHeardWithoutAVisualLocation` | Conserver le contact suspecté d’une cible audible masquée par les bois. |
| `WoodedSlope_AccountsForBothCanopyAndTerrain` | Distinguer le passage partiel dans le feuillage de l’obstruction d’une crête, avec un témoin en terrain ouvert. |
| `InvalidWoodDepthIsRejected` et `ScenarioCanSetTheVisibleWoodDepth` | Valider le réglage du scénario et vérifier son effet sur la détection. |
| `ObliqueEdge_UsesTheActualSideOfTheHexagon` | Vérifier les quatre orientations obliques de la lisière. |

**Correctifs Post build et tests**

- Le premier montage de sortie du bois déplaçait le point sur la carte alors que le déploiement conservait son ancien secteur. `MovingOutOfTheWood_ChangesTheNextObservation` appelle désormais `ApplyMovementArrival` après `RelocateCompany`, comme l’exécution d’un déplacement. Le rapport de l’heure suivante désigne alors la clairière.
- Les deux bois contigus du premier test formaient un seul intervalle. Une mutation qui gardait uniquement la plus longue de deux portions disjointes passait donc ce test. Un cas supplémentaire de `DistinctEndCells_AddTheirWoodedLengths` sépare deux portions boisées de 20 m par une case ouverte. Leur somme doit masquer la cible au seuil de 30 m.
- Deux témoins complètent `WoodedSlope_AccountsForBothCanopyAndTerrain`. Le plateau de 172 m distingue le franchissement interpolé du feuillage d’un simple contrôle au milieu de la tranche. La crête en terrain ouvert isole l’obstruction du sol.
```

## 4. Vérifications après saisie

Exécuter ces commandes depuis la racine, avec le SDK de `global.json`.

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~TacticalWoodlandDetectionTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Rejouer les mutations dans une copie jetable. Pour chaque mutation, repartir des mêmes blocs, changer la règle indiquée, recompiler et lancer le filtre. Après la dernière, rétablir les blocs, recompiler et relancer la suite.

| Test ciblé | Mutation à détecter |
| --- | --- |
| Cas dans la même case et profil | Porter le défaut à 60 m, compter deux fois la portion commune, puis rendre le seuil strict. |
| Validation et profil personnalisé | Accepter les valeurs non finies, accepter une valeur négative, puis forcer 30 m dans l’appel de détection. |
| Points de vue, cumul et sortie du bois | Omettre séparément la case de départ et celle d’arrivée, prendre la plus longue des deux portions de part et d’autre d’une clairière, puis traiter aussi le terrain ouvert comme boisé. |
| Extrémité dégagée | Évaluer toute la visibilité sur le centre de la cible. |
| Quatre orientations obliques | Supprimer successivement chacun des deux tests de projection obliques. |
| Pente et crête | Compter tout le bois quelle que soit la hauteur du regard, ignorer la crête, puis classer chaque tranche entière d’après son milieu. |
| Audition | Supprimer la production du contact suspecté. |

**Limites du modèle.** Les bois sont uniformes à l’intérieur de chaque case boisée. La pente est approchée par interpolation sur des tranches courtes. L’épaisseur visible dépendra à terme du type et de la densité de végétation. Le bâti détaillé, les effets saisonniers et la protection physique contre le tir demandent d’autres lots. Les mesures de la première sonde utilisaient une seule hauteur par portion. Leurs temps caractérisent cette sonde expérimentale.

## 5. Vérification des blocs avant la saisie

Archive de `ee7d2d5` sous Debian WSL, SDK 10.0.401, restauration depuis le cache NuGet local. Le fichier de production reconstitué par les cinq remplacements du guide a été comparé à la copie compilée. Le fichier de tests final a été reconstruit avec les deux blocs de la section 2.

Le build Release de la solution a donné **0 avertissement et 0 erreur**. Le filtre `TacticalWoodlandDetectionTests` a exécuté **25 cas sur 25**, sans cas ignoré. Les **17 mutations** ont chacune fait échouer au moins un de ces tests. Après restauration, le build et les **1 131 tests sur 1 131** ont réussi, aucun ignoré.

### Déplacement d’un front sur trois heures

Comparaison Release du témoin `ee7d2d5` et du code exact du guide. Le scénario temporaire utilise 2 000 compagnies sur une province à pente régulière de 2 %. À H1 elles sont à découvert. À H2 elles se déplacent dans le bois, à des profondeurs différentes. À H3 elles retrouvent leur position initiale. Les localisations comptées sont celles observées pendant l’heure. Les positions sont imposées avant le chronomètre. L’heure mesurée comprend l’orchestrateur et le contrôle territorial.

| Indicateur | H1 · ouvert | H2 · bois | H3 · ouvert |
| --- | ---: | ---: | ---: |
| Localisations témoin / guide | 840 / 840 | 692 / 70 | 840 / 840 |
| Détection médiane témoin / guide (ms) | 12,86 / 9,90 | 13,26 / 12,30 | 11,32 / 11,67 |
| Heure médiane témoin / guide (ms) | 44,56 / 42,92 | 45,16 / 42,24 | 40,41 / 45,02 |

Quatre séries séquentielles, témoin puis guide, guide puis témoin. Chacune comporte 3 échauffements et 11 mesures, soit 22 valeurs par version et par heure. À H2, la détection varie de 10,02 à 37,07 ms pour le témoin et de 10,52 à 39,78 ms pour le guide. Les salves passent de 210 à 70. À H3 les deux versions retrouvent 840 localisations, avec un historique de combats différent. Ces temps décrivent le scénario complet avec sa nouvelle activité. Un scénario sur plusieurs provinces et le calibrage de la végétation restent à vérifier.

Trace locale ignorée par Git, avec les échantillons, les compteurs et les modifications du banc temporaire : `benchmark-results/lisiere-ee7d2d5-guide-mouvement-20261210.json`.
