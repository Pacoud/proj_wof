
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using WoF.Simulation.Military.Combat.Tactical;

namespace WoF.Client.Prototype;

public sealed class TacticalBattleWindow : Window
{
    private TacticalBattleSnapshot _snapshot;
    private TacticalAdvancePlaytest? _playtest;
    private readonly ContentControl _follow = new()
    {
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch
    };    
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

        var inspection = new StackPanel();
        inspection.Children.Add(_follow);
        inspection.Children.Add(_details);
        var rightScroll = new ScrollViewer
        {
            Content = inspection,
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
        Closed += (_, _) => _playtest?.Dispose();

        RefreshBattle();
    }

    private void StartProvincePlaytest()
    {
        // La même fabrique sert à l'ouverture et au redémarrage du scénario.
        var playtest = TacticalDemoScenario.CreateProvincePlaytest();
        _snapshot = playtest.Capture();
        _playtest?.Dispose();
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
            ShowAdvance(playtest.Tracking);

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

    private sealed record SectorRow(TacticalSectorSnapshot Sector, int CompanyCount)
    {
        public override string ToString() => $"{Sector.Name} — {CompanyCount} compagnies";
    }

    private void ShowSector(TacticalSectorSnapshot sector)
    {
        _details.Children.Clear();
        _details.Children.Add(
            Label(sector.Name, 22, true));

        _details.Children.Add(Label(
            $"Terrain : {sector.Terrain}\n" +
            $"Altitude : {sector.ElevationMeters} m\n" +
            $"Caractéristiques : {sector.Features}",
            13));

        var connections = _snapshot.Connections
            .Where(c =>
                c.SectorAId == sector.Id ||
                c.SectorBId == sector.Id)
            .Select(c =>
            {
                int neighborId =
                    c.SectorAId == sector.Id
                        ? c.SectorBId
                        : c.SectorAId;

                return $"{SectorName(neighborId)} " +
                       $"({c.DistanceMeters:0} m)";
            })
            .ToArray();

        _details.Children.Add(Label(
            "Liaisons : " +
            (connections.Length == 0
                ? "Aucune"
                : string.Join(", ", connections)),
            13));

        _details.Children.Add(new Separator());

        var companies = _snapshot.Companies
            .Where(c => c.SectorId == sector.Id)
            .OrderBy(c => c.ParticipantIndex)
            .ThenBy(c => c.BattalionId)
            .ThenBy(c => c.CompanyId)
            .ToArray();

        _details.Children.Add(Label(
            $"Formations présentes : {companies.Length} compagnies",
            16, true));

        // Les identifiants des bataillons sont locaux
        // à chaque division.
        var groups = companies.GroupBy(c =>
            (c.ParticipantIndex, c.BattalionId));

        foreach (var group in groups)
        {
            var first = group.First();

            var block = new StackPanel
            {
                Spacing = 5
            };

            block.Children.Add(Label(
                $"{first.CountryName ?? "Pays inconnu"} — " +
                $"{first.DivisionName}",
                14, true));

            block.Children.Add(
                Label(first.BattalionName, 13, true));

            foreach (var company in group)
            {
                block.Children.Add(Label(
                    $"{company.CompanyName} — " +
                    $"{RoleText(company.Role)}\n" +
                    $"Personnel : {company.PersonnelAvailable:N0} · " +
                    $"Chars opérationnels : {company.OperationalTanks}\n" +
                    $"Affectation : {ReasonText(company.AssignmentReason)}",
                    12));
            }

            _details.Children.Add(new Border
            {
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Gray,
                Child = block
            });
        }

        if (companies.Length == 0)
            _details.Children.Add(
                Label("Aucune compagnie déployée.", 13));

        if (_playtest is null)
        {
            _details.Children.Add(new Separator());
            _details.Children.Add(Label(
                "La présence de formations opposées dans un secteur " +
                "ne constitue pas encore un affrontement calculé.",
                12));
        }
    }

    private string SectorName(int sectorId)
    {
        return _snapshot.Sectors
            .FirstOrDefault(s => s.Id == sectorId)
            ?.Name ?? $"Secteur #{sectorId}";
    }

    private static string PostureText(
        TacticalPosture posture) =>
        posture switch
        {
            TacticalPosture.Attack => "Attaque",
            TacticalPosture.Defend => "Défense",
            _ => "Inconnue"
        };

    private static string RoleText(
        CompanyDeploymentRole role) =>
        role switch
        {
            CompanyDeploymentRole.FrontLine => "Première ligne",
            CompanyDeploymentRole.Support => "Soutien",
            CompanyDeploymentRole.Reserve => "Réserve",
            _ => "Inconnu"
        };

    private static string ReasonText(
        TacticalAssignmentReason? reason) =>
        reason switch
        {
            TacticalAssignmentReason.PriorityObjective =>
                "Objectif prioritaire",
            TacticalAssignmentReason.SecondaryObjective =>
                "Objectif secondaire",
            TacticalAssignmentReason.DivisionReserve =>
                "Réserve divisionnaire",
            null => "Origine non documentée",
            _ => "Raison inconnue"
        };

    private static TextBlock Label(
        string text,
        double size = 14,
        bool bold = false)
    {
        return new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold
                ? FontWeight.Bold
                : FontWeight.Normal,
            TextWrapping = TextWrapping.Wrap
        };
    }
}
