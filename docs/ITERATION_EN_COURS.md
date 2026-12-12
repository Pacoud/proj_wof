# WoF — Le terrain local autour de l’avance

[Reprise](ETAT_PROJET.md) · [Conception du champ de bataille, §8](CONCEPTION_CHAMP_DE_BATAILLE.md#L276)

**Départ `5ec885e15af3f581e3a875ef30dd7ddb2f5dfdce`**, branche `Combat_Refonte_Universel`. Les numéros ci-dessous sont ceux du commit. Au fil des insertions, suivre les noms de méthodes et les repères donnés pour chaque bloc.

## 1. Résultat attendu et ordre de saisie

Ouvrir **Démo Tactique → Bataille de province**. Dès H0, la compagnie apparaît sur le relief de la province. Les bois sont verts, les hauteurs plus claires et le bord est laisse apparaître le fond sombre. À H3 le trajet s’affiche. À H4 la compagnie quitte le départ. On peut comparer l’itinéraire et le terrain à H6 puis observer l’arrivée à H11. **Recommencer** rétablit le même paysage à H0, sans trajet.

Le lot comporte sept fichiers. Saisir les blocs 1 à 3 dans le moteur, 4 à 12 dans la fenêtre, 13 dans les tests, puis l’entrée du journal au §6. Les trois documents sont ce guide, [la Reprise](ETAT_PROJET.md) et [la conception](CONCEPTION_CHAMP_DE_BATAILLE.md). Aucun changement du projet, des dépendances ou du générateur.

La [fabrique de la démo, lignes 101 à 131](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L101) construit la province avec la graine `20261125`. Les blocs utilisent uniquement sa grille partagée en lecture seule. La [recherche de la case, ligne 151](../src/WoF.Simulation/World/Terrain/ProvinceHexGrid.cs#L151) délimite la province. L’[interpolation du sol, lignes 164 à 242](../src/WoF.Simulation/World/Terrain/ProvinceHexGrid.cs#L164) peut fournir une altitude au-delà du dernier hexagone. D’où l’ordre des contrôles dans le bloc 1. Les [caractéristiques de la case, ligne 294](../src/WoF.Simulation/World/Terrain/ProvinceHexGrid.cs#L294) indiquent la présence de bois.

## 2. src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs

**Bloc 1 · Lecture du terrain** · [lignes 16 à 18](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L16)

Insérer entre le dernier paramètre du `record TacticalAdvanceSnapshot` et le commentaire XML de `TacticalAdvancePlaytest`. Les deux nouveaux types sont dans le même espace de noms, à l’extérieur du record et de la classe. L’altitude est celle du sol. Le booléen provient de la caractéristique `Woods`, indépendante du nom donné au terrain.

```csharp
// Valeurs de débogage. La grille de province reste privée et en lecture seule.
public readonly record struct TacticalGroundSample(double ElevationMeters, bool Woods);

public sealed class TacticalLocalTerrain
{
    private readonly ProvinceHexGrid _grid;

    internal TacticalLocalTerrain(ProvinceHexGrid grid) => _grid = grid;

    public TacticalGroundSample? Sample(double xMeters, double yMeters)
    {
        // Au bord, le sol peut encore être interpolé hors de la dernière case.
        if (!_grid.TryGetCellAt(xMeters, yMeters, out int cell)
            || !_grid.TryGetGroundElevation(xMeters, yMeters, out double elevation))
            return null;

        bool woods = (_grid.GetFeatures(cell) & TerrainCellFeature.Woods) != 0;
        return new TacticalGroundSample(elevation, woods);
    }
}

```

**Bloc 2 · Propriété du scénario** · [ligne 35](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L35)

Ajouter sous la propriété `Tracking`, avant le constructeur. Le contrôleur graphique ne reçoit aucune grille modifiable.

```csharp
    public TacticalLocalTerrain Terrain { get; }
```

**Bloc 3 · Grille partagée** · [ligne 49](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L49)

Dans le constructeur, juste après `var grid = preparation.Field.Grid;`, ajouter la ligne suivante. Ce point de lecture reste disponible dès l’ouverture, même quand aucun trajet n’est encore enregistré.

```csharp
        Terrain = new TacticalLocalTerrain(grid);
```

## 3. src/WoF.Client/Prototype/TacticalBattleWindow.cs

**Bloc 4 · Imports** · [ligne 2](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L2)

Ajouter en haut du fichier, en conservant les imports existants. `Marshal.Copy` transfère chaque ligne de couleurs au tampon de l’image.

```csharp
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
```

**Bloc 5 · Actualisation** · [ligne 173](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L173)

Dans `RefreshBattle`, remplacer l’appel `ShowAdvance(playtest.Tracking);`. Le terrain est fourni à l’ouverture, après chaque clic et après reconstruction du scénario.

```csharp
            ShowAdvance(playtest.Tracking, playtest.Terrain);
```

**Bloc 6 · Paramètres du panneau** · [ligne 207](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L207)

Remplacer uniquement la signature de `ShowAdvance`. Garder son accolade ouvrante et son corps.

```csharp
    private void ShowAdvance(TacticalAdvanceSnapshot s, TacticalLocalTerrain terrain)
```

**Bloc 7 · Construction de la vue** · [ligne 235](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L235)

Dans `ShowAdvance`, remplacer la ligne qui crée `new RouteView(s)`. Conserver la chronologie juste en dessous.

```csharp
        content.Children.Add(new RouteView(s, terrain)
        {
            Height = 212, Margin = new Thickness(0, 0, 16, 0)
        });
```

**Bloc 8 · Paramètres de la vue** · [ligne 271](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L271)

Remplacer uniquement la déclaration de la classe imbriquée `RouteView`. Conserver son accolade ouvrante et sa méthode `Render`.

```csharp
    private sealed class RouteView(TacticalAdvanceSnapshot s, TacticalLocalTerrain terrain) : Control
```

**Bloc 9 · Même projection pour le terrain et le trajet** · [lignes 284 à 286](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L284)

Dans `Render`, remplacer la fonction locale `Point Project(...)` par ces quatre lignes. Conserver la définition de `scale` juste au-dessus. `Project` convertit les mètres en coordonnées de la fenêtre. Le bloc 12 utilise la transformation inverse.

```csharp
            double centerX = (west + east) / 2, centerY = (south + north) / 2;
            Point Project(TacticalPoint p) => new(
                w / 2 + (p.XMeters - centerX) * scale,
                h / 2 - (p.YMeters - centerY) * scale);
```

**Bloc 10 · Remplacement du quadrillage** · [lignes 293 à 298](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L293)

Après `dc.FillRectangle(sea, ...)`, remplacer tout le bloc depuis `var grid = new Pen(...)` jusqu’au second `dc.DrawLine(grid, ...)` inclus. Le fond sombre devient visible hors province. Garder une seule déclaration de `step`, utilisée par la barre des 200 m. Conserver `Caption`, les traits et les marqueurs en dessous.

```csharp
            using (dc.PushClip(new RoundedRect(new Rect(0, 0, w, h), 6)))
                DrawTerrain(dc, w, h, centerX, centerY, scale);
            double step = 200 * scale;
```

**Bloc 11 · Contraste des repères** · [ligne 304](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L304)

Dans la fonction locale `Caption`, remplacer la seule ligne `dc.DrawText(...)` par ces trois lignes. Elles ajoutent un fond aux libellés, y compris au nord et à la distance.

```csharp
                var box = new Rect(at.X - text.Width / 2, at.Y - text.Height / 2, text.Width, text.Height);
                dc.FillRectangle(Brush.Parse("#C00A1D29"), box.Inflate(3), 3);
                dc.DrawText(text, box.TopLeft);
```

**Bloc 12 · Dessin du relief et des bois** · [ligne 332](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L332)

Insérer la méthode juste après l’accolade fermante de `Render` et **avant celle de `RouteView`**. La dernière instruction de `Render` est `Caption("200 m", ...)`. `SectorRow` reste en dehors de `RouteView`.

```csharp

        private void DrawTerrain(DrawingContext dc, double w, double h,
            double centerX, double centerY, double scale)
        {
            // Un échantillon au centre de chaque pixel de l'image, dans le repère du trajet.
            int width = (int)Math.Ceiling(w), height = (int)Math.Ceiling(h);
            double dx = w / width / scale, dy = h / height / scale;
            var ground = new TacticalGroundSample?[height, width];
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (int row = 0; row < height; row++)
            {
                double y = centerY - (row + 0.5 - height / 2.0) * dy;
                for (int col = 0; col < width; col++)
                {
                    double x = centerX + (col + 0.5 - width / 2.0) * dx;
                    if (terrain.Sample(x, y) is not { } sample) continue;
                    ground[row, col] = sample;
                    low = Math.Min(low, sample.ElevationMeters);
                    high = Math.Max(high, sample.ElevationMeters);
                }
            }
            if (low > high) return;

            // Le vert se fond progressivement en lisière, sur quelques dizaines de mètres.
            int spacing = Math.Max(1, (int)Math.Round(15 / dx));
            double Forest(int row, int col)
            {
                int trees = 0, count = 0;
                for (int j = row - 4 * spacing; j <= row + 4 * spacing; j += spacing)
                for (int i = col - 4 * spacing; i <= col + 4 * spacing; i += spacing)
                {
                    if (j < 0 || j >= height || i < 0 || i >= width) continue;
                    if (ground[j, i] is not { } neighbor) continue;
                    count++;
                    if (neighbor.Woods) trees++;
                }
                return Math.Clamp((trees / (double)count - 0.25) * 2, 0, 1);
            }

            using var image = new WriteableBitmap(new PixelSize(width, height),
                new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var buffer = image.Lock())
            {
                int[] pixels = new int[width];
                for (int row = 0; row < height; row++)
                {
                    for (int col = 0; col < width; col++)
                    {
                        pixels[col] = 0; // Transparent hors de la province.
                        if (ground[row, col] is not { } sample) continue;
                        double z = sample.ElevationMeters;
                        double t = (z - low) / Math.Max(1, high - low);
                        double forest = Forest(row, col);

                        // Une courbe discrète tous les 2 m. Épaisseur adaptée à la pente.
                        double east = ground[row, Math.Min(col + 1, width - 1)]?.ElevationMeters ?? z;
                        double south = ground[Math.Min(row + 1, height - 1), col]?.ElevationMeters ?? z;
                        double slope = Math.Abs(east - z) + Math.Abs(south - z);
                        double distance = Math.Abs(Math.IEEERemainder(z, 2));
                        double shade = slope > 0 ? 1 - 0.32 * Math.Max(0, 1 - distance / slope) : 1;
                        int r = (int)((63 + 88 * t) * (1 - 0.74 * forest) * shade);
                        int g = (int)((76 + 52 * t + 5 * forest) * shade);
                        int b = (int)((82 + 7 * t - 8 * forest) * shade);
                        pixels[col] = (255 << 24) | (r << 16) | (g << 8) | b;
                    }
                    Marshal.Copy(pixels, 0, buffer.Address + row * buffer.RowBytes, width);
                }
            }
            dc.DrawImage(image, new Rect(0, 0, w, h));
            if (w >= 225)
            {
                string key = $"Bois en vert   ·   {low:0}–{high:0} m";
                if (w >= 430) key += "   ·   Courbes de 2 m";
                var legend = new FormattedText(key,
                    System.Globalization.CultureInfo.CurrentCulture, Avalonia.Media.FlowDirection.LeftToRight,
                    Typeface.Default, 11, Brushes.White);
                var at = new Point(w - legend.Width - 12, 8);
                var box = new Rect(at, new Size(legend.Width, legend.Height));
                dc.FillRectangle(Brush.Parse("#C00A1D29"), box.Inflate(4), 3);
                dc.DrawText(legend, at);
            }
        }
```

L’image ne couvre que le panneau visible. Chaque pixel est lu en mètres avec le nord en haut. Les minima et maxima excluent les points hors province. En terrain plat, la division reste définie et aucune courbe n’est tracée. Le vert s’adoucit au voisinage d’une lisière. Cette transition et les courbes espacées de 2 m sont des conventions d’affichage. La grille, les positions et la chronologie restent intactes. Le verrou du tampon est libéré avant le dessin et l’image est libérée à la sortie de la méthode.

## 4. tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs

Le [scénario des tests, lignes 33 à 53](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L33) utilise la même graine avec des formations plus petites. Son horloge démarre à H1. Les témoins s’appuient sur sa grille et son trajet, sans imposer les coordonnées de la fenêtre.

**Bloc 13 · Trois cas xUnit** · [lignes 353 à 355](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L353)

Insérer les trois `[Fact]` dans `EngagementBattleAttachmentTests`, juste après `AdvancePlaytestDistinguishesAStoppedCompanyFromArrival` et avant l’attribut `[Fact]` de `StalePreparationDoesNotSwitchCombatMode`. Les imports et la méthode `Prepare` existent déjà.

```csharp
    [Fact]
    public void AdvancePlaytestTerrainFollowsTheSlopeBetweenRoutePoints()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        var grid = scenario.Field.Grid;
        var terrain = demo.Terrain;
        demo.Advance(); // H2
        demo.Advance(); // H3, trajet enregistré
        var route = demo.Tracking.Route;
        Assert.True(route.Count > 1);

        // Au quart de la liaison, le relief a déjà changé sur une pente.
        bool slope = false;
        for (int i = 1; i < route.Count; i++)
        {
            var a = route[i - 1];
            var b = route[i];
            double x = a.XMeters + (b.XMeters - a.XMeters) / 4;
            double y = a.YMeters + (b.YMeters - a.YMeters) / 4;
            Assert.True(grid.TryGetGroundElevation(x, y, out double expected));
            var sample = terrain.Sample(x, y);
            Assert.True(sample.HasValue);
            Assert.Equal(expected, sample.Value.ElevationMeters, 6);
            slope |= Math.Abs(expected - a.GroundElevationMeters) > 0.01;
        }
        Assert.True(slope);
    }

    [Fact]
    public void AdvancePlaytestTerrainDistinguishesWoodsFromOpenGround()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        var grid = scenario.Field.Grid;
        bool Wood(int cell) => (grid.GetFeatures(cell) & TerrainCellFeature.Woods) != 0;

        // Choisir la lisière la plus proche du départ, avec terrain ouvert à l'est.
        var start = demo.Tracking.Origin;
        var (forest, open) = Enumerable.Range(0, grid.CellCount)
            .Where(Wood)
            .Select(c => (Wooded: c, East: grid.GetNeighborIndex(c, 0)))
            .Where(pair => pair.East >= 0 && !Wood(pair.East))
            .MinBy(pair => Math.Pow(grid.GetCenterXMeters(pair.Wooded) - start.XMeters, 2)
                         + Math.Pow(grid.GetCenterYMeters(pair.Wooded) - start.YMeters, 2));

        bool? Shown(int cell) => demo.Terrain.Sample(
            grid.GetCenterXMeters(cell), grid.GetCenterYMeters(cell))?.Woods;
        Assert.True(Shown(forest));
        Assert.False(Shown(open));
    }

    [Fact]
    public void AdvancePlaytestTerrainStopsAtTheProvinceEdge()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        var grid = scenario.Field.Grid;
        var start = demo.Tracking.Origin;
        Assert.True(grid.TryGetCellAt(start.XMeters, start.YMeters, out int cell));
        int last = grid.GetRow(cell) * grid.Columns + grid.Columns - 1;
        double x = grid.GetCenterXMeters(last), y = grid.GetCenterYMeters(last);
        double outside = x + 0.75 * ProvinceHexGrid.SpacingMeters;

        // À 150 m du dernier centre, le sol est encore interpolable, la case n'existe plus.
        Assert.NotNull(demo.Terrain.Sample(x, y));
        Assert.False(grid.TryGetCellAt(outside, y, out _));
        Assert.True(grid.TryGetGroundElevation(outside, y, out _));
        Assert.Null(demo.Terrain.Sample(outside, y));
    }

```

## 5. Vérification des blocs avant saisie

Le 12 décembre 2026, dans une copie créée par `git archive 5ec885e` et complétée avec les 13 blocs C# ci-dessus, sous Debian WSL avec le SDK 10.0.401 de [global.json](../global.json). Les commandes suivantes partent de la racine de la copie. Le dossier vide permet à la restauration d’utiliser les paquets déjà disponibles dans le cache NuGet local.

```bash
dotnet --version
mkdir cache-vide
dotnet restore PrototypeWoF.slnx --source "$PWD/cache-vide" -p:NuGetAudit=false
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~AdvancePlaytestTerrain
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~EngagementBattleAttachmentTests|FullyQualifiedName~TacticalHourlyCombatDefaultsTests|FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~TacticalRegimentalOrderRelayTests"
dotnet test PrototypeWoF.slnx -c Release --no-build
```

**Recette Avalonia en copie.** L’instrumentation temporaire lance le scénario et clique sur les boutons de la fenêtre. Elle contrôle les libellés, les positions réelles, les traits et le rendu hors écran de `RouteView`. Elle est retirée avant la compilation finale. Aucun fichier de recette à saisir.

| Moment | Observation reproductible dans Démo Tactique → Bataille de province |
| --- | --- |
| H0, fenêtre 1 040 × 740 | Bois à gauche, avec une clairière au sud. La partie hors province reste sombre à droite. Le départ et l’objectif sont visibles sans itinéraire. |
| H1 à H3 | Le relief reste en place. L’émission à H2 précède l’enregistrement à H3. Les réceptions de 02:07 et 02:18 restent distinctes. |
| H4, fenêtre 800 × 550 | Changer de secteur dans la liste. La compagnie a franchi la première liaison. Les bois, le relief et le suivi restent visibles. |
| H6, retour à 1 040 × 740 | Troisième liaison atteinte. Vérifier la superposition du marqueur, le trait plein et les pointillés. Les altitudes affichées vont de 129 à 143 m, arrondies sur la zone visible. |
| H11, puis Recommencer | Arrivée en 116-89 après huit liaisons. Au retour à H0, le rendu du trajet et du terrain est identique à l’ouverture. Un second parcours donne les mêmes positions. |

Pour reproduire les contrôles d’image, à 1 040 × 740 la zone `RouteView` mesure 484 × 212. Les coordonnées qui suivent sont relatives à cette zone. La recette compare les médianes de couleur de carrés de 5 × 5 pixels autour du bois (78, 75), de la clairière (78, 138), des deux côtés du bord est (406, 138) et (442, 138) et de deux altitudes en plaine (206, 43) et (369, 138). Elle recherche aussi les traits de relief entre les abscisses 192 et 391 à l’ordonnée 100. Ces points appartiennent à cette recette et à cette taille de fenêtre uniquement.

### Mutations jetables

Chaque modification est compilée séparément dans la copie puis annulée. Les lignes du tableau indiquent le contrôle qui échoue.

| N° | Modification | Témoin |
| ---: | --- | --- |
| 1 | Renvoyer 130 m partout | `AdvancePlaytestTerrainFollowsTheSlopeBetweenRoutePoints` |
| 2 | Renvoyer l’altitude du centre de la case | Même test, lecture au quart de la liaison |
| 3 | Supprimer les bois | `AdvancePlaytestTerrainDistinguishesWoodsFromOpenGround` |
| 4 | Déclarer toute la plaine boisée | Même test, voisin dégagé |
| 5 | Prolonger le terrain hors province dès que l’altitude est interpolable | `AdvancePlaytestTerrainStopsAtTheProvinceEdge` |
| 6 | Inverser le nord et le sud du fond | Bois et clairière à H0 |
| 7 | Décaler le fond de 200 m en abscisse | Limite est à H0 |
| 8 | Omettre le dessin du terrain dès le premier clic sur +1 heure | Limite est à H1 |
| 9 | Omettre le terrain après Recommencer | Limite est au retour à H0 |
| 10 | Employer une teinte d’altitude constante | Comparaison des deux points de plaine |
| 11 | Effacer les courbes de niveau | Traits de relief à H0 |
| 12 | Supprimer le vert du rendu tout en gardant les données des bois | Bois et clairière à H0 |

**Résultats de la copie.** Les 12 mutations compilent et sont détectées, dont 5 par xUnit et 7 par la recette graphique. Aucune survivante. Après comparaison des trois fichiers C# restaurés avec les sources testées, la recette passe de nouveau. Après retrait de l’instrumentation et comparaison de `Program.cs` avec l’archive, le build Release donne 0 avertissement et 0 erreur. Les 3 nouveaux cas, les 144 tests ciblés et les 1 182 tests de la solution passent, aucun ignoré.

Ces preuves portent sur les blocs. Après saisie, refaire la vérification en copie sur les trois fichiers C# du créateur. Restent hors de cette vérification le bureau Windows, les performances, le rendu de toute la province, les routes et rivières, les autres compagnies sur la carte, le renseignement du joueur et la campagne.

## 6. Entrée du journal

Les identifiants des deux itérations précédentes sont déjà renseignés dans la copie de travail aux [lignes 9190](../Journaux_Dev.md#L9190) et [9210](../Journaux_Dev.md#L9210). Les conserver. Ajouter à la fin de `Journaux_Dev.md` ce bloc avec sa ligne de commit vide.

```markdown
# COMMIT #
### Client — Afficher le terrain local autour de l’avance

La démo de province permet de situer la compagnie sur le relief dès l’ouverture. On peut suivre son déplacement par rapport aux bois et à la limite du champ pendant toute l’avance.

**Règle et modifications**

`TacticalAdvancePlaytest` crée un `TacticalLocalTerrain` sur la grille de la préparation. Sa méthode `Sample` vérifie d’abord l’appartenance du point à la province avec `TryGetCellAt`. Ce contrôle est nécessaire car `TryGetGroundElevation` peut encore interpoler le sol au-delà de la dernière case. Chaque point valide fournit un `TacticalGroundSample` avec l’altitude interpolée et la présence de bois lue dans `TerrainCellFeature.Woods`. La grille reste privée.

`TacticalBattleWindow.ShowAdvance` transmet cette lecture du terrain et l’instantané de la compagnie à `RouteView`. Dans `DrawTerrain`, la transformation inverse de celle du trajet donne la position en mètres de chaque pixel visible. Le relief est teinté selon les altitudes locales, les bois apparaissent en vert et les points hors province restent transparents. Le tracé, les marqueurs et les repères sont dessinés par-dessus. Le redémarrage reprend le terrain de la nouvelle préparation.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestTerrainFollowsTheSlopeBetweenRoutePoints` | Vérifier le relief entre deux centres sur les liaisons du trajet enregistré. |
| `AdvancePlaytestTerrainDistinguishesWoodsFromOpenGround` | Comparer les deux côtés d’une lisière de la province générée. |
| `AdvancePlaytestTerrainStopsAtTheProvinceEdge` | Laisser vide un point extérieur dont l’altitude reste interpolable. |
| Recette Avalonia en copie | Contrôler le sens du nord, la position du bord, les teintes et la stabilité du terrain pendant le trajet et au redémarrage. |

**Correctifs Post build et tests**

Le premier rendu laissait apparaître un contour hexagonal dans la clairière. `DrawTerrain` adoucit la lisière en tenant compte des échantillons voisins pour calculer la teinte. Des courbes tous les 2 m rendent la pente plus lisible. La recette contrôle la distinction entre la clairière et le bois ainsi que la présence de ces courbes. Le calcul du sol et le couvert de la simulation restent inchangés.
```
