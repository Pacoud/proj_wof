# WoF — Vue d’ensemble de la bataille provinciale

[Reprise](ETAT_PROJET.md) · [Conception du champ de bataille, §8](CONCEPTION_CHAMP_DE_BATAILLE.md#L280)

**Départ `e7925536d0cd7cef4806b49cf4bb53b50601f1b8`**, branche `Combat_Refonte_Universel`. Tous les numéros de ligne renvoient à ce commit. Après les premières insertions, utiliser les noms et les limites donnés sous chaque titre.

## 1. Résultat attendu et ordre de saisie

Dans **Démo Tactique → Bataille de province**, cliquer sur **Vue provinciale**. Les deux divisions apparaissent sur la même province. Le point de la compagnie suivie a un bord blanc et un cercle de repérage. Avancer jusqu’à H8 puis choisir **Vue locale**. La chronologie revient à la même heure, avec cinq liaisons parcourues sur huit. Le changement de vue ne déclenche aucun tick.

Ce lot de sept fichiers comprend trois fichiers C#, `Journaux_Dev.md`, ce guide, [la Reprise](ETAT_PROJET.md) et [la conception](CONCEPTION_CHAMP_DE_BATAILLE.md). Saisir les blocs 1 et 2 dans le moteur, 3 à 13 dans la fenêtre et 14 dans les tests. Ajouter ensuite l’entrée du journal au §6. Les contrôles temporaires du §5 restent dans la copie de vérification.

**Pourquoi une capture séparée.** L’[instantané général, lignes 28 à 41](../src/WoF.Simulation/Military/Combat/Tactical/TacticalBattleSnapshot.cs#L28) donne le secteur. La [carte, lignes 395 à 405](../src/WoF.Simulation/Military/Combat/Tactical/TacticalGeometryMap.cs#L395) donne la position du déploiement, y compris [entre deux centres, lignes 484 à 516](../src/WoF.Simulation/Military/Combat/Tactical/TacticalGeometryMap.cs#L484). La [démo, lignes 115 à 117](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L115) a deux divisions et [réutilise les numéros de compagnie dans chaque bataillon, lignes 141 à 172](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L141). Seule la démo de débogage reçoit la nouvelle capture. La vue du joueur reste soumise au renseignement.

## 2. src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs

**Bloc 1 · Les valeurs de la capture** · [ligne 16](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L16)

Insérer entre la fin de `TacticalAdvanceSnapshot` et le commentaire qui précède `TacticalGroundSample`. Garder les deux nouveaux types au niveau de l’espace de noms. `SameDivision` signifie que la compagnie appartient à la division qui a donné l’ordre.

```csharp
// Débogage de la démo à deux divisions. Aucun déploiement vivant dans la capture.
public readonly record struct TacticalCompanyMarker(
    TacticalPoint Position, bool SameDivision, bool IsTracked);

public sealed record TacticalProvinceSnapshot(
    double CenterXMeters, double CenterYMeters, double WidthMeters, double HeightMeters,
    IReadOnlyList<TacticalCompanyMarker> Markers);

```

Les [centres du cadre, lignes 75 à 79](../src/WoF.Simulation/World/Terrain/ProvinceHexGrid.cs#L75) sont exprimés en mètres. Les [dimensions des hexagones, lignes 16 à 23](../src/WoF.Simulation/World/Terrain/ProvinceHexGrid.cs#L16) permettent de reconstituer la largeur et la hauteur totales sans coder en dur les dimensions de la province de test.

**Bloc 2 · Lecture de la province** · [ligne 106](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L106)

Dans `TacticalAdvancePlaytest`, ajouter cette méthode après `Capture()` et avant `Advance()`. La liste reprend l’ordre des déploiements. Les limites tiennent compte de la largeur des cases et des pointes au nord et au sud.

```csharp
    public TacticalProvinceSnapshot CaptureOverview()
    {
        // Les numéros des compagnies se répètent. La carte est indexée par déploiement.
        var markers = _built.Battle.Deployments.Select(d => new TacticalCompanyMarker(
            _built.Map.GetPosition(d)!.Point,
            ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, _order.Division),
            ReferenceEquals(d, _company))).ToArray();

        // Inclure les demi-cases au-delà des centres extrêmes sur les deux axes.
        var grid = _built.Layout.Grid;
        return new TacticalProvinceSnapshot(
            grid.FrameCenterXMeters, grid.FrameCenterYMeters,
            2 * grid.FrameCenterXMeters + ProvinceHexGrid.SpacingMeters,
            2 * grid.FrameCenterYMeters + 2 * ProvinceHexGrid.CircumradiusMeters,
            Array.AsReadOnly(markers));
    }

```

## 3. src/WoF.Client/Prototype/TacticalBattleWindow.cs

**Bloc 3 · Bouton et panneau** · [ligne 28](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L28)

Après la déclaration de `_restart`, ajouter ces deux champs. Le panneau se déploiera sur les deux colonnes de la fenêtre.

```csharp
    private readonly Button _switchView = new() { Content = "Vue provinciale" };
    private readonly ContentControl _province = new()
    {
        IsVisible = false,
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch
    };
```

**Bloc 4 · Ajout aux commandes** · [ligne 69](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L69)

Dans le constructeur, entre `actions.Children.Add(_restart);` et `header.Children.Add(actions);`, ajouter la ligne suivante.

```csharp
        actions.Children.Add(_switchView);
```

**Bloc 5 · Changement de vue** · [ligne 121](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L121)

Toujours dans le constructeur, après `root.Children.Add(rightScroll);` et avant `Content = root;`, insérer ce bloc. Le gestionnaire connaît les deux contrôles existants `left` et `rightScroll`. Leur masquage conserve la sélection.

```csharp
        Grid.SetRow(_province, 1);
        Grid.SetColumnSpan(_province, 2);
        root.Children.Add(_province);

        // Changer de vue conserve l'instance du scénario, l'heure et la sélection.
        _switchView.Click += (_, _) =>
        {
            if (_playtest is not { } playtest) return;
            bool show = !_province.IsVisible;
            left.IsVisible = rightScroll.IsVisible = !show;
            _province.IsVisible = show;
            _switchView.Content = show ? "Vue locale" : "Vue provinciale";
            if (show) ShowProvince(playtest);
            else _province.Content = null;
        };

```

**Bloc 6 · Ouverture, progression et redémarrage** · [lignes 169 à 175](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L169)

Dans `RefreshBattle`, remplacer de `_sectorHeading.Text = ...` jusqu’à `ShowAdvance(playtest.Tracking, playtest.Terrain);` **inclus**. Reprendre ensuite le code existant à `string status = playtest.IsActive ...`. L’accolade de ce `if` se ferme dans le code conservé.

```csharp
        _switchView.IsVisible = _playtest is not null;
        _sectorHeading.Text = _playtest is null ? "Secteurs" : "Secteurs avec déploiement";

        string counts = $"{_snapshot.Sectors.Count:N0} secteurs · " +
            $"{_snapshot.Companies.Count:N0} compagnies déployées";
        if (_playtest is { } playtest)
        {
            ShowAdvance(playtest.Tracking, playtest.Terrain);
            if (_province.IsVisible) ShowProvince(playtest);
```

**Bloc 7 · Légende et carte** · [ligne 276](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L276)

Remplacer **la ligne entière** de déclaration de `RouteView`, y compris son accolade ouvrante sur la même ligne. Le bloc contient les deux couleurs, `ShowProvince` et la nouvelle déclaration de `RouteView`. Le code existant reprend directement à `public override void Render(DrawingContext dc)`. Le paramètre facultatif permet à l’appel local de garder ses deux arguments.

```csharp
    private static readonly IBrush Azure = Brush.Parse("#54E1FF");
    private static readonly IBrush Amber = Brush.Parse("#FFB443");

    private void ShowProvince(TacticalAdvancePlaytest playtest)
    {
        var overview = playtest.CaptureOverview();
        var panel = new Grid { ColumnDefinitions = new ColumnDefinitions("*,280") };
        panel.Children.Add(new RouteView(playtest.Tracking, playtest.Terrain, overview)
        {
            MaxWidth = 560, MaxHeight = 560
        });

        var legend = new StackPanel
        {
            Spacing = 12, Margin = new Thickness(12, 0, 20, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        Grid.SetColumn(legend, 1);
        panel.Children.Add(legend);
        void Line(string text, int size, IBrush color, bool bold = false)
        {
            var label = Label(text, size, bold);
            label.Foreground = color;
            legend.Children.Add(label);
        }

        // Les deux couleurs sont propres à la démo Azur / Ambre.
        var muted = Brush.Parse("#B4CAD4");
        int azureCount = overview.Markers.Count(m => m.SameDivision);
        Line("VUE PROVINCIALE", 12, muted, true);
        Line($"{overview.Markers.Count} compagnies", 22, Brushes.White, true);
        Line($"●   Division Azur      {azureCount}", 15, Azure, true);
        Line($"●   Division Ambre   {overview.Markers.Count - azureCount}", 15, Amber, true);
        legend.Children.Add(new Separator());
        Line("◎   COMPAGNIE SUIVIE", 12, Brushes.White, true);
        Line(playtest.Tracking.Formation, 13, muted);
        Line(playtest.Tracking.Sector, 17, Azure, true);
        Line("Bois en vert   ·   Courbes de 10 m", 12, muted);

        _province.Content = new Border
        {
            Background = Brush.Parse("#102735"), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12), Child = panel
        };
    }

    private sealed class RouteView(TacticalAdvanceSnapshot s, TacticalLocalTerrain terrain,
        TacticalProvinceSnapshot? overview = null) : Control
    {
```

**Bloc 8 · Cadrage** · [lignes 283 à 288](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L283)

Dans `Render`, remplacer les lignes de `var points = ...` à `double centerX = ...` inclus. Garder la fonction locale `Point Project(TacticalPoint p)` juste en dessous. Elle applique aux deux vues une échelle identique sur les axes X et Y.

```csharp
            double centerX, centerY, scale;
            if (overview is { } province)
            {
                // La vue d'ensemble reste cadrée sur les limites du terrain.
                centerX = province.CenterXMeters;
                centerY = province.CenterYMeters;
                scale = Math.Min((w - 32) / province.WidthMeters, (h - 32) / province.HeightMeters);
            }
            else
            {
                var points = s.Route.Append(s.Origin).Append(s.Destination).Append(s.Position).ToArray();
                double west = points.Min(p => p.XMeters), east = points.Max(p => p.XMeters);
                double south = points.Min(p => p.YMeters), north = points.Max(p => p.YMeters);
                centerX = (west + east) / 2;
                centerY = (south + north) / 2;
                scale = Math.Min((w - 92) / Math.Max(1, east - west),
                                 (h - 86) / Math.Max(1, north - south));
            }
```

**Bloc 9 · Marqueurs, nord et distance** · [ligne 312](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L312)

Après la fermeture de la fonction locale `Caption` et avant `var done = new Pen(teal, 3);`, insérer la branche provinciale. Son `return` laisse à la vue locale le dessin détaillé de l’itinéraire.

```csharp
            if (overview is not null)
            {
                // Tracer le cercle avant les points pour ne masquer aucun voisin.
                var tracked = overview.Markers.Single(m => m.IsTracked);
                dc.DrawEllipse(null, new Pen(Brushes.White, 1.6), Project(tracked.Position), 8, 8);
                var selectedEdge = new Pen(Brushes.White, 0.9);
                var edge = new Pen(sea, 0.65);
                foreach (var marker in overview.Markers)
                {
                    var color = marker.SameDivision ? Azure : Amber;
                    // Réduire uniquement les points proches, sans décaler leur centre.
                    double radius = 3.4;
                    foreach (var other in overview.Markers)
                    {
                        double distance = marker.Position.HorizontalDistanceTo(other.Position);
                        if (distance > 0) radius = Math.Min(radius, 0.4 * distance * scale);
                    }
                    dc.DrawEllipse(color, marker.IsTracked ? selectedEdge : edge,
                        Project(marker.Position), radius, radius);
                }

                Caption("N ↑", new Point(22, 17), pale);
                double bar = 5_000 * scale;
                dc.DrawLine(new Pen(Brushes.White, 2), new Point(16, h - 10), new Point(16 + bar, h - 10));
                Caption("5 km", new Point(16 + bar / 2, h - 24), Brushes.White);
                return;
            }

```

Le rayon maximal est de 3,4 unités d’affichage. La limite à 40 % de la distance projetée au voisin le plus proche laisse un espace entre les deux disques. La couleur et le centre restent attachés à la compagnie. Deux positions strictement superposées ne sont pas séparées par cette règle.

**Bloc 10 · Alignement de la méthode** · [ligne 339](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L339)

La première ligne de `DrawTerrain` est très décalée dans le commit de départ. Remplacer cette première ligne uniquement pour l’aligner sur `Render`. Conserver la ligne suivante `double centerX, double centerY, double scale)`.

```csharp
        private void DrawTerrain(DrawingContext dc, double w, double h,
```

**Bloc 11 · Lecture des lisières** · [lignes 362 à 367](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L362)

Dans `DrawTerrain`, remplacer de `int spacing = ...` jusqu’à la seconde boucle `for (int i = ...)` incluse. Conserver l’accolade d’ouverture et le corps de la boucle en dessous. La vue locale garde ses 9 × 9 échantillons. Le fond provincial utilise les 3 × 3 échantillons voisins, car chaque pixel couvre davantage de terrain.

```csharp
            int spacing = overview is null ? Math.Max(1, (int)Math.Round(15 / dx)) : 1;
            int reach = overview is null ? 4 * spacing : 1;
            double Forest(int row, int col)
            {
                int trees = 0, count = 0;
                for (int j = row - reach; j <= row + reach; j += spacing)
                for (int i = col - reach; i <= col + reach; i += spacing)
```

**Bloc 12 · Courbes de niveau** · [lignes 392 à 396](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L392)

Remplacer le commentaire `// Une courbe discrète tous les 2 m...` et les quatre lignes suivantes, jusqu’à `double distance = ...` inclus. Conserver le calcul de `shade` et les couleurs.

```csharp
                        // Espacer les courbes sur la carte de toute la province.
                        double east = ground[row, Math.Min(col + 1, width - 1)]?.ElevationMeters ?? z;
                        double south = ground[Math.Min(row + 1, height - 1), col]?.ElevationMeters ?? z;
                        double slope = Math.Abs(east - z) + Math.Abs(south - z);
                        double distance = Math.Abs(Math.IEEERemainder(z, overview is null ? 2 : 10));
```

**Bloc 13 · Légende du relief** · [ligne 407](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L407)

Remplacer la seule condition `if (w >= 225)` après `dc.DrawImage(...)`. La vue provinciale a déjà sa légende dans le panneau latéral.

```csharp
            if (overview is null && w >= 225)
```

## 4. tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs

Le [scénario xUnit, lignes 41 à 53](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L41) installe les deux divisions à H1, avec des [identifiants locaux réutilisés, lignes 78 à 84](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleTestScenario.cs#L78). Il comporte moins de compagnies que la démo. Le premier test compare les déploiements réels de ce scénario, sans imposer le nombre 32.

La [démo avance d’une liaison par heure, lignes 78 à 81](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L78). Le deuxième test prépare donc un point intermédiaire après l’acceptation à H3. Il utilise [GetGroundPoint, ligne 548](../src/WoF.Simulation/Military/Combat/Tactical/TacticalGeometryMap.cs#L548) puis [MoveCompanyAlongConnection, ligne 491](../src/WoF.Simulation/Military/Combat/Tactical/TacticalGeometryMap.cs#L491) et s’arrête à la lecture. Le troisième test suit le véritable tick H3 → H4 sans préparation intermédiaire.

**Bloc 14 · Trois cas xUnit** · [ligne 426](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L426)

Insérer les trois tests entre la fin de `AdvancePlaytestTerrainStopsAtTheProvinceEdge` et l’attribut `[Fact]` de `StalePreparationDoesNotSwitchCombatMode`. Les imports et la méthode `Prepare` existent déjà.

```csharp
    [Fact]
    public void AdvancePlaytestOverviewKeepsBothDivisionsWithRepeatedCompanyIds()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        var deployments = built.Battle.Deployments;
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        var view = demo.CaptureOverview();

        // Les deux divisions possèdent une compagnie avec le numéro de la réserve.
        Assert.Contains(deployments, d => d.Company.Id == reserve.Company.Id
            && ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, scenario.Second));
        Assert.Equal(deployments.Count, view.Markers.Count);
        Assert.Single(view.Markers, m => m.IsTracked);
        for (int i = 0; i < deployments.Count; i++)
        {
            var d = deployments[i];
            var marker = view.Markers[i];
            Assert.Equal(built.Map.GetPosition(d)!.Point, marker.Position);
            Assert.Equal(ReferenceEquals(d, reserve), marker.IsTracked);
            Assert.Equal(ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, scenario.First),
                marker.SameDivision);
        }
    }

    [Fact]
    public void AdvancePlaytestOverviewReadsThePointBetweenSectors()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        demo.Advance(); // H2
        demo.Advance(); // H3, ordre accepté
        Assert.True(reserve.IsInTransit);

        // Placer la compagnie à mi-liaison pour la seule lecture de la carte.
        var a = demo.Tracking.Route[0];
        var b = demo.Tracking.Route[1];
        var point = built.Map.GetGroundPoint(reserve.Sector,
            (a.XMeters + b.XMeters) / 2, (a.YMeters + b.YMeters) / 2);
        built.Map.MoveCompanyAlongConnection(reserve, point);
        Assert.NotEqual(demo.Tracking.Position, point);
        Assert.Equal(point, Assert.Single(demo.CaptureOverview().Markers, m => m.IsTracked).Position);
    }

    [Fact]
    public void AdvancePlaytestOverviewMovesOnlyTheTrackedCompanyAndKeepsThePreviousView()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), scenario.First.Battalions[0]);
        demo.Advance(); // H2
        demo.Advance(); // H3
        var before = demo.CaptureOverview();
        var frozen = before.Markers.ToArray();

        demo.Advance(); // H4, premier déplacement réel
        var after = demo.CaptureOverview();
        Assert.Equal(frozen, before.Markers.ToArray());
        var previous = Assert.Single(before.Markers, m => m.IsTracked);
        var current = Assert.Single(after.Markers, m => m.IsTracked);
        Assert.NotEqual(previous.Position, current.Position);
        Assert.Equal(demo.Tracking.Position, current.Position);
        Assert.Equal(frozen.Where(m => !m.IsTracked), after.Markers.Where(m => !m.IsTracked));
    }

```

## 5. Vérification des blocs avant la saisie

Le 12 décembre 2026, les 14 blocs ont été insérés dans une copie créée par `git archive e792553` sous Debian WSL. Le SDK de [global.json](../global.json) est le 10.0.401. Les commandes suivantes partent de la racine de la copie. Le dossier vide sert de source locale, avec les paquets déjà présents dans le cache NuGet.

```bash
dotnet --version
mkdir cache-vide
dotnet restore PrototypeWoF.slnx --source "$PWD/cache-vide" -p:NuGetAudit=false
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~AdvancePlaytestOverview
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~EngagementBattleAttachmentTests|FullyQualifiedName~TacticalHourlyCombatDefaultsTests|FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~TacticalRegimentalOrderRelayTests"
dotnet test PrototypeWoF.slnx -c Release --no-build
```

### Recette graphique

La recette temporaire de la copie utilise les boutons de la fenêtre Avalonia et le rendu hors écran. Elle contrôle aussi le scénario initial et la vue locale. Aucun code de recette à saisir.

| Étape à reproduire | Observation |
| --- | --- |
| Démo Tactique | Le bouton de bascule est masqué dans la démonstration indépendante. |
| Bataille de province à H0, 1 040 × 740 | Choisir le troisième secteur de la liste puis cliquer sur **Vue provinciale**. La carte montre la province entière, 16 points Azur et 16 points Ambre. Le cercle blanc indique la réserve d’Azur. Le compteur reste à H0. |
| +1 heure jusqu’à H4 | Le point suivi atteint la case 121-85. Les autres compagnies restent en place. Le nord est en haut et la barre représente 5 km. |
| H8 en 1 040 × 740 puis en 800 × 550 | La compagnie suivie est en 118-86. La voisine à 200 m se trouve à gauche. Vérifier les deux centres colorés dans le cercle, avec un bord blanc sur le point suivi. |
| À H8, revenir à la vue locale | Retrouver la sélection, la chronologie et les cinq liaisons parcourues sur huit. Retourner à la vue provinciale puis avancer jusqu’à H11. |
| Recommencer en vue provinciale | Le bouton propose toujours **Vue locale**. La province revient à H0. La vue locale retrouve la position de départ sans itinéraire enregistré. |

La recette projette les 32 positions de la carte physique à partir des centres extrêmes de la grille. Elle vérifie une couleur de division à chaque centre attendu, le cercle du suivi, le bord nord, le terrain et la barre de 5 km. À H8, les deux centres distants de 200 m sont séparés à l’écran d’environ 4,1 unités en grande fenêtre et 2,6 en compacte. La recette vérifie aussi la surface colorée autour de ces deux points. Elle retrouve une paire à 200 m à H9 et H11.

L’image provinciale de H8 reste identique après un aller-retour entre les vues. Après redémarrage, celle de H0 est identique à l’image initiale. La comparaison des rendus locaux avec ceux du commit `e792553` donne des images identiques à H0, H3, H6, H11 et en vue compacte à H4.

### Mutations jetables

Chaque modification est compilée séparément puis annulée dans la copie.

| N° | Modification | Contrôle qui échoue |
| ---: | --- | --- |
| 1 | Regrouper les marqueurs par numéro de compagnie | `AdvancePlaytestOverviewKeepsBothDivisionsWithRepeatedCompanyIds` |
| 2 | Identifier la réserve par son numéro seul | Unicité de la compagnie suivie dans le même test |
| 3 | Attribuer tous les marqueurs à la division suivie | Appartenance de chaque déploiement dans le même test |
| 4 | Replacer chaque marqueur au centre de son secteur | `AdvancePlaytestOverviewReadsThePointBetweenSectors` |
| 5 | Figer le point suivi au départ à partir de H4 | `AdvancePlaytestOverviewMovesOnlyTheTrackedCompanyAndKeepsThePreviousView` |
| 6 | Réécrire le tableau partagé avec la capture de H3 | Conservation de la capture dans le même test |
| 7 | Imposer l’échelle locale à la province | Cercle hors de la position attendue à H0 |
| 8 | Donner la couleur Azur aux deux divisions | Couleur d’un point Ambre à H0 |
| 9 | Retirer le cercle et le bord blanc | Repérage à H0 |
| 10 | Conserver le rayon maximal pour les deux voisins | Surface des points à H8 |
| 11 | Reconstruire la bataille à la bascule | Identité du scénario |
| 12 | Garder la première image à chaque tick | Position physique à H4 |
| 13 | Dessiner une barre de 200 m sous le libellé de 5 km | Extrémité de la barre |
| 14 | Sélectionner le premier secteur au retour | Conservation du troisième secteur à H8 |
| 15 | Omettre le dessin du terrain provincial | Couleur du fond de carte |
| 16 | Garder l’image de H11 après Recommencer | Position du cercle à H0 |

**Résultats de la copie.** Les 16 mutations compilent et sont détectées, dont 6 par xUnit et 10 par la recette Avalonia. Aucune survivante. Les trois sources restaurées sont identiques aux sources testées. La recette repasse. Après retrait de l’instrumentation et comparaison de `Program.cs` avec l’archive, le build Release donne 0 avertissement et 0 erreur. Les 3 nouveaux tests, les 147 tests ciblés et les 1 185 tests de la solution passent, aucun ignoré.

Ces preuves concernent les blocs avant saisie. Vérifier la saisie en copie après modification des trois fichiers C#. Le bureau Windows et les performances à grande échelle restent à vérifier. Cette démo couvre deux divisions et des positions distinctes. Les superpositions exactes, le zoom libre, la sélection sur la carte, les routes et rivières, le contrôle territorial et le renseignement du joueur restent hors du lot.

## 6. Entrée du journal

La [ligne 9238 de Journaux_Dev.md](../Journaux_Dev.md#L9238) contient déjà localement le hash de `e792553`. Le conserver. Ajouter le bloc suivant à la fin du journal en laissant vide la nouvelle ligne de commit.

```markdown
# COMMIT #
### Client — Vue d’ensemble de la bataille provinciale

Dans la démo de province, on peut passer du suivi local de la compagnie à une carte de toute la province. La vue Débogage distingue les deux divisions et permet de retrouver la compagnie suivie à la même heure dans les deux vues.

**Règle et modifications**

`TacticalAdvancePlaytest.CaptureOverview` parcourt les déploiements de la bataille dans leur ordre et lit chaque position avec `TacticalGeometryMap.GetPosition`. Un `TacticalCompanyMarker` conserve le point, l’appartenance à la division qui a donné l’ordre et l’indication de suivi. Les deux comparaisons par référence évitent toute confusion entre les compagnies de même numéro. Chaque `TacticalProvinceSnapshot` possède son propre tableau en lecture seule et les dimensions de la province, bords des cases compris.

Dans `TacticalBattleWindow`, la bascule masque ou réaffiche les contrôles locaux sans recréer le scénario ni avancer l’horloge. `ShowProvince` prépare la carte et sa légende. `RefreshBattle` renouvelle la capture en vue provinciale après un tick ou un redémarrage. La sélection du secteur reste indépendante du suivi.

`RouteView` utilise le même repère pour les points et le terrain. Le cadrage provincial prend les limites de la grille, garde le nord en haut et utilise un repère de 5 km. `DrawTerrain` réduit le voisinage utilisé pour adoucir les bois et espace les courbes de niveau de 10 m dans cette vue. La vue locale conserve son repère de 200 m, ses courbes de 2 m et son trajet détaillé.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestOverviewKeepsBothDivisionsWithRepeatedCompanyIds` | Retrouver chaque déploiement des deux divisions et une seule compagnie suivie malgré les numéros répétés. |
| `AdvancePlaytestOverviewReadsThePointBetweenSectors` | Vérifier qu’une compagnie placée à mi-liaison reste affichée à son point physique. |
| `AdvancePlaytestOverviewMovesOnlyTheTrackedCompanyAndKeepsThePreviousView` | Suivre le premier déplacement à H4, vérifier les autres points et conserver intacte l’image de H3. |
| Recette Avalonia en copie | Contrôler le cadrage, les couleurs, la mise à jour des positions, la bascule et le redémarrage. |

**Correctifs Post build et tests**

Sur le premier rendu, un rayon commun calculé pour deux compagnies distantes de 200 m rendait tous les marqueurs trop petits. `RouteView` réduit désormais le rayon en fonction du voisin le plus proche de chaque compagnie. Le point suivi conserve un bord blanc et un cercle de repérage. La recette vérifie les deux centres et la surface colorée de la paire à H8 dans les deux tailles de fenêtre.
```
