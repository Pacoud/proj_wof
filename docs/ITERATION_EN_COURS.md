# WoF — Une bataille de province pas à pas

Commit de départ `4c5fed99310c501fb947def6e02c9d922f6589c4` (`4c5fed9`, carte à cheval sur deux provinces). Voir la [Reprise](ETAT_PROJET.md).

## Règles à saisir

- Dans **Démo Tactique**, le bouton **Bataille de province** ouvre un scénario autonome sur une province fictive. Le scénario demande au cache la grille standard de cette province, soit **125 colonnes × 144 rangées et 18 000 hexagones**. La province voisine du catalogue fournit la direction du bord d’entrée.
- Deux divisions hiérarchiques du scénario utilisent la préparation, le rattachement et le cycle horaire du moteur. La vue **Débogage** affiche les formations des deux camps, leurs secteurs de déploiement, leurs rôles et leurs effectifs. Les 18 000 cases sont dans le champ de bataille. La liste donne accès aux seuls secteurs qui accueillent un déploiement.
- **+1 heure** joue un tick complet et recapture l’état. Le scénario commence à l’heure 0. La jauge de contrôle, à zéro à l’ouverture, prend en compte les 18 000 cases au premier tick.
- **Recommencer** recrée le scénario avec la même graine et les mêmes données initiales. Le bouton horaire est disponible tant que l’engagement est actif.

## Fichiers du lot

| Fichier | Modification |
| --- | --- |
| `src/WoF.Simulation/Military/Combat/EngagementSystem.cs` | Rattachement explicite avec réglages standard et lecture de la jauge. |
| `src/WoF.Client/Prototype/TacticalDemoScenario.cs` | Génération de la province et création de la session de test. |
| `src/WoF.Client/Prototype/TacticalBattleWindow.cs` | Contrôles horaires et rafraîchissement de l’inspecteur. |
| `docs/ETAT_PROJET.md` | Reprise et résultats de vérification. |
| `docs/ITERATION_EN_COURS.md` | Blocs à saisir et recette. |
| `Journaux_Dev.md` | Entrée de journal à saisir. |

## 1. Rattachement explicite

Fichier `src/WoF.Simulation/Military/Combat/EngagementSystem.cs`. Remplacer le commentaire XML de la méthode interne `AttachPreparedTacticalBattle` et sa signature. Garder l’accolade suivie de `var built = EngagementBattleBuilder.BuildPrepared(preparation);` et le reste du corps.

La première surcharge ci-dessous, celle qui reçoit `out TacticalBattlefieldControlGauge gauge`, commence par **`public`**. Le projet `WoF.Client` l’appelle depuis une autre assembly. La surcharge suivante, avec le profil de mouvement facultatif, garde le mot-clé `internal`.

```csharp
    /// <summary>
    /// Rattache explicitement une bataille préparée avec les réglages horaires standard.
    /// La jauge renvoyée est celle que le cycle horaire actualise.
    /// </summary>
    public EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        out TacticalBattlefieldControlGauge gauge)
    {
        return AttachPreparedTacticalBattle(preparation, battalionReserveMovement: null, out gauge);
    }

    /// <summary>
    /// Construit et rattache la bataille préparée.
    /// Le scénario peut activer les renforts du bataillon avec un profil de mouvement.
    /// </summary>
    internal EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        TacticalReactionMovementProfile? battalionReserveMovement = null)
    {
        return AttachPreparedTacticalBattle(preparation, battalionReserveMovement, out _);
    }

    private EngagementBattleBuildResult AttachPreparedTacticalBattle(
        EngagementBattlePreparation preparation,
        TacticalReactionMovementProfile? battalionReserveMovement,
        out TacticalBattlefieldControlGauge gauge)
```

Dans le corps de cette dernière surcharge, ajouter cette ligne après `RegisterTacticalOrchestrator(orchestrator, (built, control));` et avant `return built;`.

```csharp
        gauge = control.BattlefieldGauge;
```

Le client reçoit la jauge du contrôle enregistré avec la bataille. La surcharge interne permet toujours aux scénarios qui l’utilisent de fournir leur profil de mouvement des réserves.

## 2. Scénario de province

Fichier `src/WoF.Client/Prototype/TacticalDemoScenario.cs`. Ajouter `using WoF.Simulation.Core;` avant `using WoF.Simulation.Diplomacy;`, puis `using WoF.Simulation.World.Terrain;` après `using WoF.Simulation.World;`.

Insérer ces membres après `CreateSnapshot` et avant `CreateDivision`.

```csharp
    internal static ProvincePlaytest CreateProvincePlaytest()
    {
        var engine = new SimulationEngine();
        var azure = new Country(1, "Azur");
        var amber = new Country(2, "Ambre");
        var province = new Province(1, "Plaine de test", TerrainType.Plains, amber);
        var neighbor = new Province(2, "Province voisine", TerrainType.Plains, azure);
        province.ConnectTo(neighbor);

        // La voisine indique le bord d'entrée. Seule la grille du champ est demandée au cache.
        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(province, [new ProvinceNeighborBorder(neighbor.Id, 90, roadLevel: 1)]);
        catalog.SetBorders(neighbor, [new ProvinceNeighborBorder(province.Id, 270, roadLevel: 1)]);

        engine.AddDivision(CreateDivision("Division Azur", azure, province, supplied: true));
        engine.AddDivision(CreateDivision("Division Ambre", amber, province, supplied: true));
        engine.Diplomacy.DeclareWar(azure, amber);
        engine.Engagements.DetectProvinceEngagements(engine.Divisions, engine.Clock.CurrentHour);
        var engagement = engine.Engagements.ActiveEngagements.Single();

        var cache = new ProvinceBattlefieldGridCache(catalog);
        var field = cache.GetOrGenerate(engagement);
        if (!EngagementBattleBuilder.TryBuild(
                field, engagement, out var preparation, out var refusal, engine.Diplomacy))
        {
            throw new InvalidOperationException($"La bataille de test ne peut pas être préparée ({refusal}).");
        }

        var battle = engine.Engagements.AttachPreparedTacticalBattle(preparation, out var gauge);
        return new ProvincePlaytest(engine, battle, gauge);
    }

    internal sealed class ProvincePlaytest
    {
        private readonly SimulationEngine _engine;
        private readonly EngagementBattleBuildResult _battle;
        private readonly TacticalBattlefieldControlGauge _gauge;

        internal ProvincePlaytest(
            SimulationEngine engine, EngagementBattleBuildResult battle, TacticalBattlefieldControlGauge gauge)
        {
            _engine = engine;
            _battle = battle;
            _gauge = gauge;
        }

        internal long Hour => _engine.Clock.CurrentHour;
        internal int CellCount => _battle.Layout.Grid.CellCount;
        internal int AssessedCells => _gauge.TotalWeight;
        internal bool IsActive => _battle.Battle.Engagement.IsActive;

        internal TacticalBattleSnapshot Capture() => TacticalBattleSnapshotBuilder.Capture(_battle.Battle);

        internal void Advance() => _engine.Tick();
    }
```

Remplacer `CreateDivision` jusqu’à son accolade de fermeture. Conserver l’accolade qui ferme `TacticalDemoScenario`.

```csharp
    private static Division CreateDivision(
        string name,
        Country country,
        Province province,
        bool supplied = false)
    {
        const int battalionCount = 4;
        const int companiesPerBattalion = 4;
        const int personnelPerCompany = 100;

        var division = new Division(
            name,
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower:
                    battalionCount *
                    companiesPerBattalion *
                    personnelPerCompany,
                infantryEquipment: supplied ? battalionCount * companiesPerBattalion * personnelPerCompany : 0,
                artillery: 0,
                tanks: 0));

        for (int b = 1; b <= battalionCount; b++)
        {
            var battalion = new Battalion(
                b,
                $"Bataillon {b}",
                BattalionType.Infantry);

            for (int c = 1; c <= companiesPerBattalion; c++)
            {
                battalion.AddCompany(new Company(
                    c,
                    $"Compagnie {c}",
                    CompanyType.Infantry,
                    new CompanyComposition(
                        manpower: personnelPerCompany,
                        infantryEquipment: supplied ? personnelPerCompany : 0,
                        ammunition: supplied ? new AmmunitionTotals(smallArms: 1_000) : default)));
            }

            division.AddBattalion(battalion);
        }

        division.EnableHierarchicalResources();

        return division;
    }
```

## 3. Fenêtre de débogage

Fichier `src/WoF.Client/Prototype/TacticalBattleWindow.cs`. Remplacer le bloc depuis le champ `_snapshot` jusqu’à la déclaration `private void ShowSector(int index)`, accolade et premières lignes comprises. S’arrêter à la ligne vide avant `_details.Children.Add(` qui précède `Label(sector.Name, 22, true)`. Cette instruction et la suite de `ShowSector` restent après le bloc.

```csharp
    private TacticalBattleSnapshot _snapshot;
    private TacticalDemoScenario.ProvincePlaytest? _playtest;
    private readonly TextBlock _title;
    private readonly TextBlock _mode;
    private readonly TextBlock _summary;
    private readonly TextBlock _sectorHeading;
    private readonly StackPanel _details;
    private readonly StackPanel _orders = new() { Spacing = 9 };
    private readonly ListBox _sectorList;
    private readonly Button _openProvince = new() { Content = "Bataille de province" };
    private readonly Button _nextHour = new() { Content = "+1 heure" };
    private readonly Button _restart = new() { Content = "Recommencer" };

    public TacticalBattleWindow(
        TacticalBattleSnapshot snapshot)
    {
        _snapshot = snapshot
            ?? throw new ArgumentNullException(nameof(snapshot));

        Title = "WoF - Inspection tactique C2.1d";
        Width = 1040;
        Height = 740;
        MinWidth = 800;
        MinHeight = 550;

        var root = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("270,*"),
            RowDefinitions = new RowDefinitions("Auto,*"),
            Margin = new Thickness(16)
        };

        var header = new StackPanel
        {
            Spacing = 5,
            Margin = new Thickness(0, 0, 0, 16)
        };

        _title = Label("", 23, true);
        _mode = Label("", 13);
        _summary = Label("", 13);
        header.Children.Add(_title);
        header.Children.Add(_mode);
        header.Children.Add(_summary);

        var actions = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 8
        };
        actions.Children.Add(_openProvince);
        actions.Children.Add(_nextHour);
        actions.Children.Add(_restart);
        header.Children.Add(actions);

        Grid.SetColumnSpan(header, 2);
        root.Children.Add(header);

        var left = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            Margin = new Thickness(0, 0, 12, 0)
        };

        _sectorHeading = Label("", 18, true);
        left.Children.Add(_sectorHeading);
        _sectorList = new ListBox { Margin = new Thickness(0, 9, 0, 9) };
        Grid.SetRow(_sectorList, 1);
        left.Children.Add(_sectorList);

        Grid.SetRow(_orders, 2);
        left.Children.Add(_orders);
        _orders.Children.Add(new Separator());
        _orders.Children.Add(Label("Ordres divisionnaires", 16, true));

        foreach (var order in snapshot.Orders)
        {
            _orders.Children.Add(Label(
                $"{order.DivisionName}\n" +
                $"Posture : {PostureText(order.Posture)}\n" +
                $"Priorité : {SectorName(order.PrioritySectorId)}\n" +
                $"Réserve : {order.ReserveBattalions} bataillon(s)",
                12));
        }

        Grid.SetRow(left, 1);
        root.Children.Add(left);

        _details = new StackPanel
        {
            Spacing = 12
        };

        var rightScroll = new ScrollViewer
        {
            Content = _details,
            Margin = new Thickness(12, 0, 0, 0)
        };

        Grid.SetRow(rightScroll, 1);
        Grid.SetColumn(rightScroll, 1);
        root.Children.Add(rightScroll);

        Content = root;

        _sectorList.SelectionChanged += (_, _) =>
        {
            if (_sectorList.SelectedItem is SectorRow selected)
                ShowSector(selected.Sector);
        };

        _openProvince.Click += (_, _) => StartProvincePlaytest();
        _nextHour.Click += (_, _) => AdvanceProvincePlaytest();
        _restart.Click += (_, _) => StartProvincePlaytest();

        RefreshBattle();
    }

    private void StartProvincePlaytest()
    {
        // La même fabrique sert à l'ouverture et au redémarrage du scénario.
        var playtest = TacticalDemoScenario.CreateProvincePlaytest();
        _snapshot = playtest.Capture();
        _playtest = playtest;
        RefreshBattle();
    }

    private void AdvanceProvincePlaytest()
    {
        if (_playtest is not { IsActive: true } playtest)
            return;

        int? selectedId = (_sectorList.SelectedItem as SectorRow)?.Sector.Id;
        playtest.Advance();
        _snapshot = playtest.Capture();
        RefreshBattle(selectedId);
    }

    private void RefreshBattle(int? selectedId = null)
    {
        _title.Text = $"Bataille #{_snapshot.EngagementId}";
        _openProvince.IsVisible = _playtest is null;
        _orders.IsVisible = _playtest is null;
        _nextHour.IsVisible = _playtest is not null;
        _nextHour.IsEnabled = _playtest?.IsActive == true;
        _restart.IsVisible = _playtest is not null;
        _sectorHeading.Text = _playtest is null ? "Secteurs" : "Secteurs avec déploiement";

        string counts = $"{_snapshot.Sectors.Count:N0} secteurs · " +
            $"{_snapshot.Companies.Count:N0} compagnies déployées";
        if (_playtest is { } playtest)
        {
            string status = playtest.IsActive ? "En cours" : "Terminée";
            _mode.Text = $"Débogage — bataille de province · {status}";
            _summary.Text = $"Heure {playtest.Hour} · {playtest.CellCount:N0} hexagones générés · {counts}\n" +
                $"Cases évaluées pour le contrôle : {playtest.AssessedCells:N0}";
        }
        else
        {
            _mode.Text = "Démonstration tactique indépendante — aucun calcul de pertes tactiques actif.";
            _summary.Text = counts;
        }

        var deploymentsBySector = _snapshot.Companies
            .GroupBy(company => company.SectorId)
            .ToDictionary(group => group.Key, group => group.Count());

        // Dans la province générée, la liste sert à retrouver les compagnies déployées.
        var rows = _snapshot.Sectors
            .Where(sector => _playtest is null || deploymentsBySector.ContainsKey(sector.Id))
            .Select(sector => new SectorRow(sector, deploymentsBySector.GetValueOrDefault(sector.Id)))
            .ToArray();

        _details.Children.Clear();
        _sectorList.SelectedItem = null;
        _sectorList.ItemsSource = rows;
        _sectorList.SelectedItem = rows.FirstOrDefault(row => row.Sector.Id == selectedId)
            ?? rows.FirstOrDefault();

        if (rows.Length == 0)
            _details.Children.Add(Label("Aucun secteur à afficher.", 13));
    }

    private sealed record SectorRow(TacticalSectorSnapshot Sector, int CompanyCount)
    {
        public override string ToString() => $"{Sector.Name} — {CompanyCount} compagnies";
    }

    private void ShowSector(TacticalSectorSnapshot sector)
    {
        _details.Children.Clear();
```

À la fin de `ShowSector`, après le message « Aucun… » affiché pour un secteur vide (`"Aucune compagnie déployée."`), remplacer le séparateur et le message qui commence par « La présence de formations opposées » par ce bloc. Conserver l’accolade de fin de méthode.

```csharp
        if (_playtest is null)
        {
            _details.Children.Add(new Separator());
            _details.Children.Add(Label(
                "La présence de formations opposées dans un secteur " +
                "ne constitue pas encore un affrontement calculé.",
                12));
        }
```

## 4. Recette après saisie

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~EngagementBattleAttachmentTests
dotnet test PrototypeWoF.slnx -c Release --no-build
dotnet run --project src/WoF.Client/WoF.Client.csproj -c Release --no-build
```

| Geste ou vérification | Résultat attendu | Mutation jetable |
| --- | --- | --- |
| Ouvrir **Démo Tactique**, puis **Bataille de province**. | Les quatre secteurs de la démonstration sont d’abord disponibles. Le bouton ouvre le scénario et affiche **Débogage**, l’heure 0, 18 000 hexagones et 32 compagnies. | Enlever le branchement du bouton **Bataille de province**. |
| Vérifier le terrain ouvert. | La grille mesure 125 × 144. Le champ contient 18 000 secteurs et la liste se limite aux secteurs qui accueillent une compagnie. Le détail donne le terrain, le rôle et l’effectif. | Enlever une colonne dans le générateur. Supprimer le filtre de la liste des secteurs. |
| Choisir un secteur puis cliquer deux fois sur **+1 heure**. | Les heures affichées sont successivement 1 et 2. La sélection reste sur le même secteur tant qu’il est dans la liste. La jauge passe de 0 à 18 000 au premier passage. La fenêtre reçoit un nouvel instantané à chaque heure. | Fournir une jauge indépendante de celle du moteur. Jouer deux ticks par clic. Garder l’ancien instantané. Omettre le rafraîchissement des contrôles. |
| Cliquer sur **Recommencer**, puis sur **+1 heure**. | L’heure et la jauge reviennent à 0, le terrain et les déploiements reproduisent l’état initial. Le clic suivant redonne 1 h et 18 000 cases évaluées. | Rafraîchir la bataille courante à la place de la recréer. |

Pour la recette instrumentée en copie, le fichier local `benchmark-results/wof-client-province/ProvincePlaytestRecipe.cs` inspecte les données du scénario et déclenche les vrais événements `Click` des boutons. Il vérifie aussi la recapture de l’instantané, y compris si aucun effectif n’a changé. `install-copy.sh` lui donne deux points d’entrée temporaires dans `Program.cs`. L’exécution de la recette Avalonia initialise le client sans afficher de fenêtre. La saisie se vérifie aussi dans une copie du commit du créateur, avec le build, les deux suites, puis les mutations jetables.

## 5. Entrée à saisir dans le journal

Compléter le marqueur de l’entrée de la carte interprovinciale avec `4c5fed99310c501fb947def6e02c9d922f6589c4`. Ajouter ensuite ce bloc à la fin de `Journaux_Dev.md`.

```markdown
# COMMIT #
### Client — Une bataille de province pas à pas

La fenêtre de démonstration tactique peut maintenant ouvrir un scénario autonome. On peut avancer d’une heure et inspecter les formations déployées et le travail du contrôle de terrain.

**Règle et modifications**

`TacticalDemoScenario.CreateProvincePlaytest` crée les deux divisions hiérarchiques du scénario et demande au `ProvinceBattlefieldGridCache` la grille de la province. Le générateur utilise la graine du scénario et remplit les 18 000 hexagones du cadre standard. `EngagementBattleBuilder.TryBuild` calcule le déploiement avec la diplomatie de la session. La surcharge publique d’`EngagementSystem.AttachPreparedTacticalBattle` réutilise le rattachement explicite et rend accessible la jauge de contrôle de cette bataille.

`ProvincePlaytest.Advance` appelle `SimulationEngine.Tick`. `TacticalBattleWindow` recapture ensuite les secteurs et les compagnies et affiche l’état de la jauge actualisée par le moteur. L’inspecteur de débogage liste les secteurs qui contiennent des déploiements. Le bouton **Recommencer** appelle de nouveau la fabrique de scénario, ce qui régénère le même terrain et les mêmes déploiements avec une horloge et une jauge neuves.

**Tests ajoutés et raison d’être**

| Recette | Raison d’être |
| --- | --- |
| Ouverture et taille du scénario | Vérifier que la fenêtre ouvre la bataille et que le moteur reçoit la grille complète de 125 × 144 cases. |
| Pas horaire et lecture de la jauge | Vérifier qu’un clic exécute une heure de simulation et que l’inspecteur lit le résultat du contrôle. |
| Instantané et sélection | Vérifier que les détails se fondent sur un nouvel état après le tick et conservent le secteur inspecté. |
| Redémarrage | Vérifier que le scénario retrouve le terrain, les déploiements et l’heure de départ. |

**Correctifs Post build et tests**

La compilation du client a signalé `CS1061` sur l’appel à `AttachPreparedTacticalBattle`. La surcharge avec `out TacticalBattlefieldControlGauge` doit être publique pour que l’appel depuis `WoF.Client` soit accessible. Le correctif rétablit le mot-clé `public` prévu dans le bloc moteur.
```

## 6. Vérification des blocs avant la saisie

Sur une archive de `4c5fed9` avec les blocs, sous Debian WSL avec le SDK 10.0.401, le build Release de la solution réussit avec 0 avertissement et 0 erreur. La recette vérifie 125 × 144 cases, 53 463 liaisons et 32 compagnies, puis rejoue quatre ticks et compare le terrain, les liaisons et les déploiements après redémarrage. Sur ces quatre heures, la dotation en munitions reste à 32 000. L’effet horaire observable dans cet essai est donc la mise à jour de la jauge de contrôle.

La recette Avalonia exécute les événements `Click` des boutons sur les vraies instances de contrôles, puis lit leurs états et leurs textes. Elle vérifie l’ancienne démonstration, l’ouverture du scénario, deux pas horaires, les nouveaux instantanés, la sélection, le redémarrage et le premier pas rejoué. Les 8 mutations compilent et chacune est détectée par l’une des recettes. Aucune ne survit.

Après restauration et retrait de l’instrumentation temporaire, `dotnet build PrototypeWoF.slnx -c Release --no-restore` réussit avec 0 avertissement et 0 erreur. Le filtre `FullyQualifiedName~EngagementBattleAttachmentTests` passe les 37 cas et `dotnet test PrototypeWoF.slnx -c Release --no-build` passe les 1 146 tests, aucun ignoré.

## 7. Vérification du correctif de saisie

Une archive de `4c5fed9` complétée par les trois fichiers C# saisis reproduit `CS1061` dans `TacticalDemoScenario.cs` avec `dotnet build src/WoF.Client/WoF.Client.csproj -c Release`. Avec la seule correction `internal` → `public` sur la surcharge avec `out`, `dotnet build PrototypeWoF.slnx -c Release` réussit sous Debian WSL avec 0 avertissement et 0 erreur. Les trois sources corrigées sont identiques aux sources locales. Les 37 cas ciblés et les 1 146 tests de la suite passent, aucun ignoré.

Les recettes du scénario et des boutons Avalonia passent aussi avec la saisie corrigée. Les 8 mutations rejouées sur ces sources compilent et sont toutes détectées. Les deux recettes repassent après restauration. Le rendu de la fenêtre complète à l’écran reste à vérifier.

## Hors du lot

Le scénario est un inspecteur de débogage sur une province. Le rendu de la carte, le déclenchement depuis la campagne, la bataille sur deux provinces dans le client, la fin tactique et le brouillard de guerre côté joueur restent à éprouver dans leurs lots respectifs.
