# WoF — Suivre une avance dans la démo tactique Avalonia

[Reprise](ETAT_PROJET.md) · Départ `af4cbd0b159932110b367754446edb1015fc65b7`. Les lignes indiquées correspondent à ce commit. Après une insertion, utiliser les noms et les limites précisées sous chaque titre.

## 1. Résultat attendu

Dans **Démo Tactique → Bataille de province**, observer la compagnie d’Azur indépendamment du secteur sélectionné. Avancer avec **+1 heure**. L’ordre part à H2, arrive au régiment à 02:07 puis au bataillon à 02:18. À H3 le trajet apparaît, mais la position n’a pas changé. À H4 la compagnie quitte le départ. **Recommencer** rétablit H0 sans héritage du trajet précédent.

La vue de débogage affiche le mouvement d’une compagnie réelle. Le scénario désigne une réserve et un objectif voisin de son front. Le profil de la démo couvre une liaison par heure, sans approbation automatique des renforts. Chaque tick reste suivi du traitement explicite de la réception. Le [relais](../src/WoF.Simulation/Military/Combat/Tactical/TacticalRegimentalOrderRelay.cs#L128) et le [rattachement interne](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L1743) restent dans le moteur. La vue ne reçoit aucune référence physique dans ses instantanés.

**Saisie** dans quatre fichiers C# et `Journaux_Dev.md`. Les trois documents du lot sont le guide, la Reprise et [la conception](CONCEPTION_CHAMP_DE_BATAILLE.md). Aucun changement de dépendance, de campagne ou de règle militaire.

## 2. src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs

**Bloc 1 · fichier complet**

Créer le fichier suivant dans le moteur. Copier la totalité du bloc, y compris les `using`, le type énuméré et le `record` avant la classe. L’objet possède le réseau et sa durée de vie correspond à celle de la démo.

```csharp
using WoF.Simulation.Core;
using WoF.Simulation.Military.Organization;
using WoF.Simulation.World.Terrain;

namespace WoF.Simulation.Military.Combat.Tactical;

public enum AdvanceStage { Waiting, Sent, Moving, Arrived, Refused, Interrupted }

// Lecture de débogage. Aucun objet physique ni ordre modifiable dans la vue.
public sealed record TacticalAdvanceSnapshot(
    string Formation, CompanyDeploymentRole Role, AdvanceStage Stage,
    TacticalPoint Origin, TacticalPoint Destination, TacticalPoint Position,
    string Sector, string Target, IReadOnlyList<TacticalPoint> Route,
    int Reached = 0, long? SentMinute = null, long? RegimentMinute = null,
    long? BattalionMinute = null, long? IssuedHour = null,
    long? FirstMoveHour = null, long? ArrivalHour = null);

/// <summary>Scénario autonome de province, lancé avant H2.</summary>
public sealed class TacticalAdvancePlaytest : IDisposable
{
    private readonly SimulationEngine _engine;
    private readonly EngagementBattleBuildResult _built;
    private readonly TacticalBattlefieldControlGauge _gauge;
    private readonly TacticalHourlyCombatOrchestrator _orchestrator;
    private readonly TacticalCommunicationNetwork _network;
    private readonly TacticalRegimentalOrderRelay _relay;
    private readonly TacticalRegimentalOrder _order;
    private readonly CompanyDeployment _company;
    private TacticalSectorMovementOrder? _movement;

    public long Hour => _engine.Clock.CurrentHour;
    public int CellCount => _built.Layout.Grid.CellCount;
    public int AssessedCells => _gauge.TotalWeight;
    public bool IsActive => _built.Battle.Engagement.IsActive;
    public TacticalAdvanceSnapshot Tracking { get; private set; }

    public TacticalAdvancePlaytest(SimulationEngine engine,
        EngagementBattlePreparation preparation, Battalion battalion)
    {
        _engine = engine;
        if (Hour >= 2 || battalion.ParentRegiment is not { ParentDivision: { } division } regiment)
            throw new InvalidOperationException("Expected a regimental battalion before H2.");

        // Le scénario choisit une réserve et une case voisine du front avant rattachement.
        var placements = preparation.Companies.Where(p => ReferenceEquals(p.Battalion, battalion));
        var reserve = placements.Single(p => p.Role == CompanyDeploymentRole.Reserve);
        var front = placements.Where(p => p.Role == CompanyDeploymentRole.FrontLine)
            .OrderBy(p => p.Company.Id).First();
        var grid = preparation.Field.Grid;
        int targetCell = Enumerable.Range(0, 6).Where(d => grid.CanCross(front.Cell, d))
            .Select(d => grid.GetNeighborIndex(front.Cell, d)).Order()
            .First(cell => preparation.Companies.All(p =>
                !ReferenceEquals(p.Battalion.ParentDivision, division) || p.Cell != cell));

        // Une liaison par heure dans cette démo. Le bataillon attend l'ordre transmis.
        _built = engine.Engagements.AttachPreparedTacticalBattle(preparation,
            new TacticalReactionMovementProfile(ProvinceHexGrid.SpacingMeters),
            allowAutomaticReinforcements: false);
        if (!engine.Engagements.TryGetHourlyRegistration(preparation.Engagement, out var registration)
            || registration.SectorControl is not { } control)
            throw new InvalidOperationException("Missing prepared battle registration.");

        _orchestrator = registration.Orchestrator;
        _gauge = control.Control.BattlefieldGauge;
        _company = _built.Battle.FindDeployment(reserve.Company)!;
        var target = _built.Layout.GetSector(targetCell);
        _order = new TacticalRegimentalOrder(division, regiment, battalion, target);
        _network = new TacticalCommunicationNetwork(_built.Battle);
        var middle = _network.ForRegiment(regiment);
        _network.AddDirectedLink(_network.ForDivision(division), middle,
            TacticalCommunicationMedium.Courier, delayMinutes: 7);
        _network.AddDirectedLink(middle, _network.ForBattalion(battalion),
            TacticalCommunicationMedium.Courier, delayMinutes: 11);
        _relay = new TacticalRegimentalOrderRelay(new TacticalMessageRouter(_network));

        var start = _built.Map.GetPosition(_company)!.Point;
        Tracking = new TacticalAdvanceSnapshot(
            $"{division.Name} · {regiment.Name} · {battalion.Name} · {_company.Company.Name}",
            _company.Role, AdvanceStage.Waiting, start, _built.Layout.GetCellCenter(target),
            start, _company.Sector.Name, target.Name, Array.Empty<TacticalPoint>());
    }

    public TacticalBattleSnapshot Capture() => TacticalBattleSnapshotBuilder.Capture(_built.Battle);

    public void Advance()
    {
        if (IsActive)
        {
            _engine.Tick();
            if (Tracking.Stage == AdvanceStage.Moving)
                ReadMovement();
        }
        if (!IsActive)
        {
            if (Tracking.Stage is AdvanceStage.Waiting or AdvanceStage.Sent or AdvanceStage.Moving)
                Tracking = Tracking with { Stage = AdvanceStage.Interrupted };
            return;
        }

        if (Hour == 2 && Tracking.Stage == AdvanceStage.Waiting)
        {
            long minute = checked(Hour * 60);
            Tracking = _relay.Issue(_order, minute)
                ? Tracking with { Stage = AdvanceStage.Sent, SentMinute = minute }
                : Tracking with { Stage = AdvanceStage.Refused };
        }
        else if (Tracking.Stage == AdvanceStage.Sent)
        {
            // Les minutes viennent de la réception, même si elle est traitée plus tard.
            var result = _relay.ProcessNextAdvance(_orchestrator, _order.Battalion, _company);
            if (result is null) return;
            Tracking = Tracking with
            {
                RegimentMinute = result.Receipt.RegimentReceivedMinute,
                BattalionMinute = result.Receipt.BattalionReceivedMinute,
                Stage = result.Accepted ? AdvanceStage.Moving : AdvanceStage.Refused
            };
            if (!result.Accepted) return;

            _movement = _orchestrator.ReactionExecution!.PendingMovements
                .Single(m => ReferenceEquals(m.Company, _company));
            Tracking = Tracking with
            {
                IssuedHour = _movement.IssuedHour,
                Route = Array.AsReadOnly(_movement.Route.Select(_built.Layout.GetCellCenter).ToArray())
            };
        }
    }

    private void ReadMovement()
    {
        var movement = _movement!;
        var position = _built.Map.GetPosition(_company)!.Point;
        var end = _orchestrator.LastMovementPhase?.Completed
            .SingleOrDefault(c => ReferenceEquals(c.Order, movement));

        // L'indice suit le secteur réellement atteint. Une interruption ne vaut pas arrivée.
        int reached = Tracking.Reached;
        if (reached + 1 < movement.Route.Count
            && ReferenceEquals(_company.Sector, movement.Route[reached + 1]))
            reached++;

        Tracking = Tracking with
        {
            Position = position, Sector = _company.Sector.Name, Role = _company.Role,
            Reached = reached,
            FirstMoveHour = Tracking.FirstMoveHour ?? (position != Tracking.Origin ? Hour : null),
            Stage = end?.Outcome switch
            {
                TacticalMovementOutcome.Arrived => AdvanceStage.Arrived,
                null => AdvanceStage.Moving,
                _ => AdvanceStage.Interrupted
            },
            ArrivalHour = end?.Outcome == TacticalMovementOutcome.Arrived ? Hour : null
        };
    }

    public void Dispose() => _network.Dispose();
}
```

## 3. [TacticalDemoScenario.cs](../src/WoF.Client/Prototype/TacticalDemoScenario.cs)

**Bloc 2 · [ligne 101](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L101)**

Remplacer uniquement la signature de `CreateProvincePlaytest`. Garder l’accolade et la création du moteur.

```csharp
    internal static TacticalAdvancePlaytest CreateProvincePlaytest()
```

**Bloc 3 · [ligne 115](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L115)**

Remplacer la ligne qui crée et ajoute la division Azur de la province. Conserver la division Ambre juste après.

```csharp
        var first = CreateDivision("Division Azur", azure, province, supplied: true, withRegiment: true);
        engine.AddDivision(first);
```

**Bloc 4 · [lignes 129 à 155](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L129)**

Remplacer depuis `var battle = engine.Engagements.AttachPreparedTacticalBattle` jusqu’à l’accolade finale de la classe imbriquée `ProvincePlaytest` comprise. La nouvelle classe moteur la remplace. La méthode suivante doit être `CreateDivision`.

```csharp
        // Le scénario moteur effectue lui-même le rattachement et conserve la jauge.
        return new TacticalAdvancePlaytest(engine, preparation, first.Battalions[0]);
    }
```

**Bloc 5 · [ligne 161](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L161)**

Remplacer la dernière ligne de la signature de `CreateDivision`. Les appels de la démo statique conservent leurs valeurs par défaut.

```csharp
        bool supplied = false,
        bool withRegiment = false)
```

**Bloc 6 · [ligne 182](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L182)**

Remplacer la ligne du `for` des bataillons par ces deux lignes.

```csharp
        var regiment = withRegiment ? new Regiment(1, "Régiment 1") : null;
        for (int b = 1; b <= battalionCount; b++)
```

**Bloc 7 · [lignes 201 à 204](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L201)**

Remplacer depuis `division.AddBattalion(battalion);` jusqu’à `division.EnableHierarchicalResources();` inclus. Le rattachement se fait une seule fois par bataillon.

```csharp
            if (regiment is null)
                division.AddBattalion(battalion);
            else
                regiment.AddBattalion(battalion);
        }

        if (regiment is not null)
            division.AddRegiment(regiment);
        division.EnableHierarchicalResources();
```

## 4. [TacticalBattleWindow.cs](../src/WoF.Client/Prototype/TacticalBattleWindow.cs)

**Bloc 8 · [ligne 12](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L12)**

Remplacer le champ `_playtest` par les deux champs.

```csharp
    private TacticalAdvancePlaytest? _playtest;
    private readonly ContentControl _follow = new()
    {
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
    };
```

**Bloc 9 · [lignes 104 à 106](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L104)**

Remplacer depuis `var rightScroll` jusqu’à `Content = _details,` inclus. Conserver `Margin` et la suite. Le suivi reste au-dessus des détails, indépendamment du secteur sélectionné.

```csharp
        var inspection = new StackPanel();
        inspection.Children.Add(_follow);
        inspection.Children.Add(_details);
        var rightScroll = new ScrollViewer
        {
            Content = inspection,
```

**Bloc 10 · [après la ligne 124](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L124)**

Insérer juste après `_restart.Click += ...` dans le constructeur, avant `RefreshBattle();`.

```csharp
        Closed += (_, _) => _playtest?.Dispose();
```

**Bloc 11 · [ligne 134](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L134)**

Remplacer l’affectation `_playtest = playtest;` dans `StartProvincePlaytest`.

```csharp
        _playtest?.Dispose();
        _playtest = playtest;
```

**Bloc 12 · [après la ligne 162](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L162)**

Insérer au début du `if (_playtest is { } playtest)` de `RefreshBattle`, avant `string status`.

```csharp
            ShowAdvance(playtest.Tracking);
```

**Bloc 13 · [après la ligne 193](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L193)**

Insérer ces deux membres après l’accolade de fin de `RefreshBattle`, avant `private sealed record SectorRow`. `RouteView` est une classe imbriquée dans `TacticalBattleWindow`.

```csharp
    // Le suivi reste indépendant du secteur sélectionné dans la liste.
    private void ShowAdvance(TacticalAdvanceSnapshot s)
    {
        var ink = Brush.Parse("#F2F9FB");
        var muted = Brush.Parse("#B4CAD4");
        var accent = Brush.Parse("#65E0C1");
        TextBlock Text(string text, double size, IBrush color, bool bold = false)
        {
            var label = Label(text, size, bold);
            label.Foreground = color;
            return label;
        }

        string status = s.Stage switch
        {
            AdvanceStage.Waiting => "En attente",
            AdvanceStage.Sent => "En transmission",
            AdvanceStage.Moving when s.FirstMoveHour is null => "Avance enregistrée",
            AdvanceStage.Moving => "En transit",
            AdvanceStage.Arrived => "Arrivée",
            AdvanceStage.Refused => "Ordre refusé",
            _ => "Avance interrompue"
        };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(Text($"{s.Formation}  ·  {RoleText(s.Role)}", 13, muted));
        string location = s.Stage == AdvanceStage.Arrived ? s.Sector : $"{s.Sector}  →  {s.Target}";
        body.Children.Add(Text($"{status}   /   {location}", 18, ink, true));

        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,194") };
        content.Children.Add(new RouteView(s) { Height = 212, Margin = new Thickness(0, 0, 16, 0) });
        var history = new StackPanel { Spacing = 9, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        Grid.SetColumn(history, 1);
        content.Children.Add(history);
        history.Children.Add(Text("CHRONOLOGIE", 11, accent, true));

        void Event(string name, long? minute)
        {
            string stamp = minute is long m ? $"{m / 60:00}:{m % 60:00}" : "—";
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("52,*") };
            row.Children.Add(Text(stamp, 13, minute.HasValue ? accent : muted, true));
            var label = Text(name, 13, minute.HasValue ? ink : muted);
            Grid.SetColumn(label, 1);
            row.Children.Add(label);
            history.Children.Add(row);
        }
        Event("Émission", s.SentMinute);
        Event("Reçu au régiment", s.RegimentMinute);
        Event("Reçu au bataillon", s.BattalionMinute);
        Event("Enregistrement", s.IssuedHour * 60);
        Event("Premier mouvement", s.FirstMoveHour * 60);
        Event("Arrivée", s.ArrivalHour * 60);
        body.Children.Add(content);
        body.Children.Add(Text(s.Route.Count == 0
            ? (s.Stage is AdvanceStage.Waiting or AdvanceStage.Sent
                ? "Position et objectif du scénario · itinéraire en attente"
                : "Aucun itinéraire enregistré")
            : $"{s.Reached} / {s.Route.Count - 1} liaisons   ·   Trajet parcouru en trait plein   ·   Suite en pointillés",
            12, muted));
        _follow.Content = new Border
        {
            Background = Brush.Parse("#102735"), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 16), Child = body
        };
    }

    private sealed class RouteView(TacticalAdvanceSnapshot s) : Control
    {
        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w < 120 || h < 100) return;

            // Projection en mètres, nord en haut. Une seule échelle pour les deux axes.
            var points = s.Route.Append(s.Origin).Append(s.Destination).Append(s.Position).ToArray();
            double west = points.Min(p => p.XMeters), east = points.Max(p => p.XMeters);
            double south = points.Min(p => p.YMeters), north = points.Max(p => p.YMeters);
            double scale = Math.Min((w - 92) / Math.Max(1, east - west),
                                    (h - 86) / Math.Max(1, north - south));
            Point Project(TacticalPoint p) => new(
                w / 2 + (p.XMeters - (west + east) / 2) * scale,
                h / 2 - (p.YMeters - (south + north) / 2) * scale);

            var sea = Brush.Parse("#0A1D29");
            var teal = Brush.Parse("#65E0C1");
            var gold = Brush.Parse("#FFD083");
            var pale = Brush.Parse("#B4CAD4");
            dc.FillRectangle(sea, new Rect(0, 0, w, h), 6);
            var grid = new Pen(Brush.Parse("#1A3442"), 1);
            double step = 200 * scale;
            for (double x = w / 2 % step; x < w; x += step)
                dc.DrawLine(grid, new Point(x, 0), new Point(x, h));
            for (double y = h / 2 % step; y < h; y += step)
                dc.DrawLine(grid, new Point(0, y), new Point(w, y));

            void Caption(string value, Point at, IBrush brush)
            {
                var text = new FormattedText(value, System.Globalization.CultureInfo.InvariantCulture,
                    Avalonia.Media.FlowDirection.LeftToRight, Typeface.Default, 11, brush);
                dc.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));
            }

            var done = new Pen(teal, 3);
            var remaining = new Pen(pale, 2, DashStyle.Dash);
            for (int i = 1; i < s.Route.Count; i++)
            {
                var a = Project(s.Route[i - 1]);
                var b = Project(s.Route[i]);
                dc.DrawLine(i <= s.Reached ? done : remaining, a, b);
                dc.DrawEllipse(i <= s.Reached ? teal : pale, null, b, 3, 3);
            }

            var start = Project(s.Origin);
            var goal = Project(s.Destination);
            var current = Project(s.Position);
            dc.DrawEllipse(sea, new Pen(pale, 2), start, 8, 8);
            dc.DrawRectangle(sea, new Pen(gold, 2), new Rect(goal.X - 8, goal.Y - 8, 16, 16));
            dc.DrawEllipse(Brush.Parse("#4465E0C1"), null, current, 14, 14);
            dc.DrawEllipse(teal, new Pen(Brushes.White, 2), current, 6, 6);
            double offset = start.Y <= goal.Y ? -21 : 21;
            Caption("DÉPART", new Point(start.X, start.Y + offset), pale);
            Caption("OBJECTIF", new Point(goal.X, goal.Y - offset), gold);
            Caption("N ↑", new Point(20, 15), pale);
            // Repère de distance dans le coin opposé au départ.
            double left = start.X < w / 2 ? w - step - 14 : 14;
            dc.DrawLine(new Pen(pale, 2), new Point(left, h - 12), new Point(left + step, h - 12));
            Caption("200 m", new Point(left + step / 2, h - 25), pale);
        }
    }

```

## 5. [EngagementBattleAttachmentTests.cs](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs)

**Bloc 14 · [après la ligne 256](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L256)**

Insérer les trois tests dans `EngagementBattleAttachmentTests` après `PreparedBattleMovesReserveOnlyOnReceivedOrder`, avant le `[Fact]` de `StalePreparationDoesNotSwitchCombatMode`.

```csharp
    [Fact]
    public void AdvancePlaytestTracksTheActualCompanyUntilArrival()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        var initial = demo.Tracking;
        Assert.Equal(AdvanceStage.Waiting, initial.Stage);
        Assert.Equal(built.Map.GetPosition(reserve)!.Point, initial.Origin);

        demo.Advance(); // H2
        Assert.Equal(120L, demo.Tracking.SentMinute);
        Assert.Equal(AdvanceStage.Sent, demo.Tracking.Stage);
        Assert.Null(demo.Tracking.BattalionMinute);
        Assert.Empty(demo.Tracking.Route);

        demo.Advance(); // H3
        var issued = demo.Tracking;
        Assert.Equal(127L, issued.RegimentMinute);
        Assert.Equal(138L, issued.BattalionMinute);
        Assert.Equal(3L, issued.IssuedHour);
        Assert.Null(issued.FirstMoveHour);
        Assert.Equal(initial.Origin, issued.Position);
        Assert.True(issued.Route.Count > 2);
        Assert.Equal(issued.Destination, issued.Route[^1]);

        // Un instantané à chaque tick, comparé directement au déploiement.
        for (int i = 1; i < issued.Route.Count; i++)
        {
            demo.Advance();
            var view = demo.Tracking;
            Assert.Equal(4L, view.FirstMoveHour);
            Assert.Equal(i, view.Reached);
            Assert.Equal(built.Map.GetPosition(reserve)!.Point, view.Position);
            Assert.Equal(view.Position, view.Route[i]);
            Assert.Equal(reserve.Sector.Name, view.Sector);
            Assert.Equal(reserve.IsInTransit, view.Stage == AdvanceStage.Moving);
        }

        Assert.Equal(AdvanceStage.Arrived, demo.Tracking.Stage);
        Assert.Equal(demo.Hour, demo.Tracking.ArrivalHour);
        var arrival = demo.Tracking;
        demo.Advance();
        Assert.Equal(arrival, demo.Tracking);
        Assert.Equal(0, issued.Reached);
        Assert.Equal(AdvanceStage.Waiting, initial.Stage);
        Assert.Null(initial.SentMinute);
    }

    [Fact]
    public void AdvancePlaytestDoesNotDrawARouteForARefusedOrder()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        demo.Advance();
        Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve).SetRouted(true);
        demo.Advance();
        Assert.Equal(138L, demo.Tracking.BattalionMinute);
        Assert.Equal(AdvanceStage.Refused, demo.Tracking.Stage);
        Assert.Null(demo.Tracking.IssuedHour);
        Assert.Empty(demo.Tracking.Route);
        Assert.Equal(demo.Tracking.Origin, demo.Tracking.Position);
    }

    [Fact]
    public void AdvancePlaytestDistinguishesAStoppedCompanyFromArrival()
    {
        var engine = new SimulationEngine();
        var scenario = new EngagementBattleTestScenario(engine: engine, withRegiment: true);
        var battalion = scenario.First.Battalions[0];
        using var demo = new TacticalAdvancePlaytest(engine, Prepare(scenario), battalion);
        var built = RegisteredHour(scenario.System, scenario.Battle).PreparedBattle!;
        demo.Advance(); // H2
        demo.Advance(); // H3
        demo.Advance(); // H4
        var reserve = Assert.Single(built.Battle.GetBattalionDeployments(battalion),
            d => d.Role == CompanyDeploymentRole.Reserve);
        Assert.True(reserve.IsInTransit);
        // L'indisponibilité touche l'effectif physique et sa répartition tactique.
        double depth = built.Battle.PersonnelExposure.Get(reserve).ExposedDepthMeters;
        EngagementBattleTestScenario.Empty(reserve.Company);
        built.Battle.PersonnelExposure.Set(reserve, new TacticalPersonnelExposure(0, 0, 0, depth));
        demo.Advance();
        Assert.Equal(AdvanceStage.Interrupted, demo.Tracking.Stage);
        Assert.Null(demo.Tracking.ArrivalHour);
        Assert.Equal(built.Map.GetPosition(reserve)!.Point, demo.Tracking.Position);
        Assert.NotEqual(demo.Tracking.Destination, demo.Tracking.Position);
    }

```

## 6. Recette et vérification avant saisie

### Parcours à reproduire dans Avalonia

1. Ouvrir **Démo Tactique** puis **Bataille de province**. La vue Débogage affiche H0, 18 000 cases et 32 compagnies. Vérifier le départ, l’objectif et l’absence de trajet et de dates.
2. Avancer avec **+1 heure**. À H2 seule l’émission à 02:00 est datée. À H3 lire les remises de 02:07 et 02:18, puis l’enregistrement de 03:00. Le trajet est entièrement en pointillés. Le marqueur reste au départ.
3. À H4 vérifier le premier changement de position, puis cliquer sur un autre secteur dans la liste. Le suivi reste sur la compagnie 4 du bataillon 1 du régiment 1 d’Azur. À H6, trois des huit liaisons apparaissent en trait plein.
4. À H11 vérifier le marqueur sur l’objectif, les huit liaisons parcourues et l’heure d’arrivée. Avancer encore une fois. L’arrivée reste visible.
5. Cliquer sur **Recommencer**. Vérifier H0, la jauge initiale, le départ et la chronologie vierge. Rejouer les onze heures et comparer les positions.

Trajet observé dans la démo avant et après redémarrage, avec les noms de cases du client et la graine 20261125. Ces valeurs servent de repères de recette. Les règles du moteur et le dessin ne dépendent pas de ces numéros.

| Heure | H3 | H4 | H5 | H6 | H7 | H8 | H9 | H10 | H11 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Case | 122-85 | 121-85 | 120-85 | 119-85 | 118-85 | 118-86 | 117-87 | 117-88 | 116-89 |

### Commandes et résultats

Le 12 décembre 2026, extraction des quatorze blocs C# dans une copie créée par `git archive af4cbd0` sous Debian WSL. SDK 10.0.401 de [global.json:3-4](../global.json#L3), dépendances du cache NuGet local. Commandes dans la copie après application des blocs.

```bash
dotnet --version
mkdir cache-vide
dotnet restore PrototypeWoF.slnx --source "$PWD/cache-vide" -p:NuGetAudit=false
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~AdvancePlaytest
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~EngagementBattleAttachmentTests|FullyQualifiedName~TacticalHourlyCombatDefaultsTests|FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~TacticalRegimentalOrderRelayTests"
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Le test d’interruption doit actualiser la répartition des hommes après avoir vidé l’effectif. L’essai initial a déclenché le contrôle de cohérence de [TacticalPersonnelExposure.cs:109-118](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelExposure.cs#L109). Le bloc 14 contient la correction.

La recette automatisée temporaire de la copie reprend les clics de `ProvincePlaytestRecipe` du lot `33f8dbe`. Elle initialise Avalonia sans fenêtre visible, déclenche les événements des vrais boutons, inspecte les libellés, compare les positions après redémarrage et vérifie le rendu de `RouteView` à H3, H6 et H11. Rendus inspectés à 1 040 × 740 et 800 × 550. Le point d’entrée instrumenté et la recette sont réservés à la copie. Ne pas les saisir dans le projet. Un essai manuel sur le bureau Windows reste à faire.

### Mutations jetables

Les neuf premières mutations ciblent la classe moteur et les sept suivantes la fenêtre. Chaque mutation a été recompilée séparément. La colonne de droite donne un contrôle qui l’a détectée.

| N° | Modification | Témoin |
| ---: | --- | --- |
| 1 | Émettre à H3 au lieu de H2 | Émission à H2 |
| 2 | Remplacer la minute de livraison par celle du traitement | Réception à 138 min |
| 3 | Déplacer le marqueur dès l’enregistrement | Position inchangée à H3 |
| 4 | Figer le suivi au départ | Comparaison au déploiement |
| 5 | Confondre enregistrement et premier mouvement | Premier déplacement à H4 |
| 6 | Maintenir le transit après l’arrivée | Arrivée conservée |
| 7 | Annoncer le départ après un refus | Refus après déroute |
| 8 | Traiter une interruption comme une arrivée | Indisponibilité en transit |
| 9 | Oublier les étapes réellement atteintes | Indice du secteur atteint |
| 10 | Omettre le rafraîchissement du suivi après un clic | État à H2 |
| 11 | Dessiner la compagnie à son point de départ | Position du marqueur à H6 |
| 12 | Dessiner la suite du trajet en trait plein | Pointillés à H6 |
| 13 | Inverser parcours effectué et restant | Couleur des deux portions à H6 |
| 14 | Avancer au lieu de recommencer | Retour à H0 |
| 15 | Afficher deux fois la date du bataillon | Horaires des deux remises |
| 16 | Réutiliser l’ancien instantané de la bataille | Nouvel instantané après le clic |

**16 mutations détectées sur 16**, aucune survivante. Après comparaison des quatre fichiers restaurés avec les blocs, les recettes du scénario et de la fenêtre passent de nouveau. Après retrait de l’instrumentation et restitution de `Program.cs`, le build Release donne **0 avertissement et 0 erreur**, les **3 nouveaux cas**, les **141 tests ciblés** et les **1 179 tests** de la solution passent, aucun ignoré.

Ces résultats concernent les blocs du guide. Refaire la vérification en copie après la saisie des quatre fichiers C#.

## 7. Entrée du journal

À la [ligne 9190 de Journaux_Dev.md](../Journaux_Dev.md#L9190), compléter la ligne de commit de l’entrée précédente avec `af4cbd0`. À la fin du journal, ajouter le bloc suivant en laissant vide la nouvelle ligne de commit.

```markdown
# COMMIT #
### Client — Suivre une avance dans la démo tactique Avalonia

Dans la bataille de province, la vue Débogage suit une compagnie d’Azur depuis l’émission d’un ordre par la division jusqu’à son arrivée. Le choix d’un autre secteur dans la liste reste indépendant de la compagnie suivie.

**Règle et modifications**

`TacticalDemoScenario.CreateProvincePlaytest` rattache les bataillons d’Azur à un régiment et confie la préparation à `TacticalAdvancePlaytest`. Cette classe du moteur reprend les responsabilités de l’ancien `ProvincePlaytest` imbriqué dans le client. Elle conserve l’accès à l’heure, à la jauge et à l’instantané de la bataille. Elle désigne une compagnie de réserve du premier bataillon et un secteur voisin de son front. Le profil de la démo permet de suivre une liaison par heure, sans approbation automatique des renforts.

`Advance` exécute un tick du moteur. À H2, le relais émet un ordre vers le régiment, puis le bataillon. Après le tick H3, `ProcessNextAdvance` fournit les deux minutes de remise et la décision. Le scénario retrouve l’ordre de mouvement par référence au déploiement. `ReadMovement` observe la position dans la carte, le secteur atteint et la fin effective de ce mouvement. Une interruption conserve la dernière position observée et laisse l’heure d’arrivée vide.

`TacticalAdvanceSnapshot` contient des valeurs et un trajet en lecture seule. `TacticalBattleWindow.ShowAdvance` présente la formation et la chronologie. `RouteView` projette les points en mètres avec une échelle commune aux deux axes et le nord en haut. Le parcours effectué apparaît en trait plein et la suite en pointillés. Le marqueur utilise la position fournie par le moteur. Le redémarrage libère le réseau précédent et recrée la bataille à H0. La fermeture libère aussi le réseau.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestTracksTheActualCompanyUntilArrival` | Distinguer les dates de transmission, l’enregistrement et le premier pas, puis comparer chaque position à celle du déploiement physique et conserver l’arrivée au tick suivant. |
| `AdvancePlaytestDoesNotDrawARouteForARefusedOrder` | Vérifier qu’une compagnie en déroute donne un refus après réception sans trajet ni déplacement. |
| `AdvancePlaytestDistinguishesAStoppedCompanyFromArrival` | Vérifier qu’une compagnie devenue indisponible en transit ne donne aucune fausse arrivée. |
| Recette Avalonia en copie | Contrôler les clics, les dates, le rendu du trajet, la sélection indépendante, le redémarrage et le rejeu. |

**Correctifs Post build et tests**

Le témoin d’interruption rendait la compagnie indisponible en vidant son effectif physique tout en conservant la répartition tactique antérieure. Le contrôle de cohérence bloquait alors le tick avant la lecture du mouvement. Le test relève la profondeur initiale puis met aussi à zéro les trois groupes avec `PersonnelExposure.Set`. Le moteur peut ainsi signaler l’interruption réelle. Les règles de mouvement restent inchangées.

La recette de rendu a aussi conduit à raccourcir la légende du trajet et à n’afficher qu’une fois le secteur atteint à l’arrivée.
```
