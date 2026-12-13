using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using WoF.Simulation.Military.Combat.Tactical;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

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
    private readonly Button _openEncounter = new() { Content = "Rencontre Azur–Ambre" };
    private readonly Button _nextHour = new() { Content = "+1 heure" };
    private readonly Button _restart = new() { Content = "Recommencer" };
    private readonly Button _retreat = new() { Content = "Ordonner la retraite d’Azur (+1 h)" };
    private ScrollViewer? _encounterScroll;
    private readonly Button _switchView = new() { Content = "Vue provinciale" };
    private readonly ContentControl _province = new()
    {
        IsVisible = false,
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch
    };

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
        actions.Children.Add(_openEncounter);
        actions.Children.Add(_openProvince);
        actions.Children.Add(_nextHour);
        actions.Children.Add(_restart);
        actions.Children.Add(_switchView);
        actions.Children.Add(_retreat);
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
                Grid.SetRow(_province, 1);
        Grid.SetColumnSpan(_province, 2);
        root.Children.Add(_province);

        // Changer de vue conserve l'instance du scénario, l'heure et la sélection.
        void ToggleView()
        {
            if (_playtest is not { } playtest) return;
            bool show = !_province.IsVisible;
            left.IsVisible = rightScroll.IsVisible = !show;
            _province.IsVisible = show;
            _switchView.Content = show ? "Vue locale" : "Vue provinciale";
            if (show) ShowProvince(playtest);
            else _province.Content = null;
        }
        _switchView.Click += (_, _) => ToggleView();

        Content = root;

        _sectorList.SelectionChanged += (_, _) =>
        {
            if (_sectorList.SelectedItem is SectorRow selected)
                ShowSector(selected.Sector);
        };

        _openProvince.Click += (_, _) => StartProvincePlaytest();
        _openEncounter.Click += (_, _) =>
        {
            StartProvincePlaytest(encounter: true);
            ToggleView();
        };
        _nextHour.Click += (_, _) => AdvanceProvincePlaytest();
        _restart.Click += (_, _) => StartProvincePlaytest(_playtest?.IsEncounter == true,
            _playtest?.Weakened == true);
        _retreat.Click += (_, _) =>
        {
            if (_playtest is not { IsActive: true, IsEncounter: true } demo) return;
            int? selected = (_sectorList.SelectedItem as SectorRow)?.Sector.Id;
            bool accepted = demo.TryRetreatAzure();
            _snapshot = demo.Capture();
            RefreshBattle(selected);
            if (!accepted && demo.IsActive) _summary.Text = "Retraite refusée · départ impossible";
        };
            Closed += (_, _) => _playtest?.Dispose();

        RefreshBattle();
    }

    private void StartProvincePlaytest(bool encounter = false, bool weakened = false)
    {
        // La variante est conservée au redémarrage, sans historique ni défilement résiduel.
        _encounterScroll = null;
        var playtest = TacticalPlaytestFactory.CreateProvincePlaytest(encounter, weakened);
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
        _openProvince.IsVisible = _openEncounter.IsVisible = _playtest is null;
        _orders.IsVisible = _playtest is null;
        _nextHour.IsVisible = _playtest is not null;
        _nextHour.IsEnabled = _playtest?.IsActive == true;
        _retreat.IsVisible = _playtest?.IsEncounter == true;
        _retreat.IsEnabled = _playtest?.IsActive == true;
        _restart.IsVisible = _playtest is not null;
        _switchView.IsVisible = _playtest is not null;
        _sectorHeading.Text = _playtest is null ? "Secteurs" : "Secteurs avec déploiement";

        string counts = $"{_snapshot.Sectors.Count:N0} secteurs · " +
            $"{_snapshot.Companies.Count:N0} compagnies déployées";
        if (_playtest is { } playtest)
        {
            ShowAdvance(playtest.Tracking, playtest.Terrain);
            if (_province.IsVisible) ShowProvince(playtest);

            string status = playtest.IsActive ? "En cours" : "Terminée";
            if (playtest.IsEncounter)
            {
                string variant = playtest.Weakened ? " · Azur éprouvé" : "";
                _title.Text = $"Rencontre Azur–Ambre{variant}   ·   H{playtest.Hour}";
                _mode.Text = $"Débogage   ·   {playtest.EncounterStatus}   ·   {counts}";
                _summary.Text = playtest.LastEncounter is { } report
                    ? $"Bilan de H{report.Hour}   ·   Salves exécutées   {report.Azure.Salvos + report.Amber.Salvos}"
                    : "Aucun bilan pour cette heure";
            }
            else
            {
                _mode.Text = $"Débogage — bataille de province · {status}";
                _summary.Text = $"Heure {playtest.Hour} · {playtest.CellCount:N0} hexagones générés · {counts}\n" +
                    $"Cases évaluées pour le contrôle : {playtest.AssessedCells:N0}";
            }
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
    private void ShowAdvance(TacticalAdvanceSnapshot s, TacticalLocalTerrain terrain)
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
            AdvanceStage.Arrived when s.Position != s.Destination => "Avance terminée · position actuelle",
            AdvanceStage.Arrived => "Arrivée",
            AdvanceStage.Refused => "Ordre refusé",
            _ => "Avance interrompue"
        };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(Text($"{s.Formation}  ·  {RoleText(s.Role)}", 13, muted));
        string location = s.Stage == AdvanceStage.Arrived ? s.Sector : $"{s.Sector}  →  {s.Target}";
        body.Children.Add(Text($"{status}   /   {location}", 18, ink, true));

        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,194") };
        content.Children.Add(new RouteView(s, terrain)
        {
            Height = 212, Margin = new Thickness(0, 0, 16, 0)
        });        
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

        Control side = legend;
        if (playtest.IsEncounter)
        {
            var offset = _encounterScroll?.Offset ?? default;
            legend.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
            var scroll = new ScrollViewer
            {
                // Le fond du panneau est sombre, y compris si le bureau utilise le thème clair.
                Content = new ThemeVariantScope
                {
                    RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark, Child = legend
                },
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
            };
            scroll.Loaded += (_, _) => scroll.Offset = offset;
            side = _encounterScroll = scroll;
        }
        Grid.SetColumn(side, 1);
        panel.Children.Add(side);

        void Line(string text, int size, IBrush color, bool bold = false)
        {
            var label = Label(text, size, bold);
            label.Foreground = color;
            legend.Children.Add(label);
        }

        // Les deux couleurs sont propres à la démo Azur / Ambre.
        var muted = Brush.Parse("#B4CAD4");
        int azureCount = overview.Markers.Count(m => m.SameDivision);
        if (playtest.IsEncounter)
        {
            legend.Spacing = 7;
            Line("VUE PROVINCIALE", 12, muted, true);
            var report = playtest.LastEncounter;
            Line(report is null ? "En attente" : $"Bilan de H{report.Hour}", 21, Brushes.White, true);
            var table = new Grid { ColumnDefinitions = new ColumnDefinitions("*,56,56") };
            legend.Children.Add(table);

            // Un tiret distingue le bilan absent d'une heure achevée à zéro.
            void Row(string name, string a, string b)
            {
                int row = table.RowDefinitions.Count;
                table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                void Cell(int column, string value, IBrush color)
                {
                    var text = Label(value, 13, column > 0);
                    text.Foreground = color;
                    text.Margin = new Thickness(0, 3);
                    if (column > 0) text.TextAlignment = TextAlignment.Right;
                    Grid.SetRow(text, row);
                    Grid.SetColumn(text, column);
                    table.Children.Add(text);
                }
                Cell(0, name, muted);
                Cell(1, a, Azure);
                Cell(2, b, Amber);
            }
            void Count(string name, Func<TacticalSideReport, int> read) =>
                Row(name, report is null ? "—" : read(report.Azure).ToString("N0"),
                          report is null ? "—" : read(report.Amber).ToString("N0"));

            Row("Division", "Azur", "Ambre");
            Count("Compagnies actives", s => s.ActiveCompanies);
            Count("Salves", s => s.Salvos);
            Count("Tués", s => s.Killed);
            Count("Blessés", s => s.Wounded);
            Count("Disponibles", s => s.Available);
                        string Total(int value) => report is null ? "—" : value.ToString("N0");
            Row("Tués cumulés", Total(playtest.AzureLosses.Killed), Total(playtest.AmberLosses.Killed));
            Row("Blessés cumulés", Total(playtest.AzureLosses.Wounded), Total(playtest.AmberLosses.Wounded));

            if (playtest.Hour == 0)
            {
                var variant = new Button
                {
                    Content = playtest.Weakened ? "Revenir au cas standard" : "Essayer avec Azur éprouvé"
                };
                variant.Click += (_, _) => StartProvincePlaytest(true, !playtest.Weakened);
                legend.Children.Add(variant);
                Line(playtest.Weakened ? "Azur 1 · cohésions initiales 75 et 0 (réserve)"
                    : "Variante disponible à H0 pour observer le décrochage.", 12, muted);
            }

            Line("◆   Salve ou perte à cette heure", 12, muted);
            Line($"◎   Suivi Azur · {playtest.Tracking.Sector}", 12, Azure);
            // Garder les coordonnées physiques, signaler les positions superposées.
            int shared = overview.Markers.GroupBy(m => m.Position).Count(g => g.Count() > 1);
            if (shared > 0) Line($"Positions partagées sur la carte · {shared}", 12, muted);
            Line("DERNIERS CHANGEMENTS", 12, muted, true);
            if (playtest.Events.Count == 0) Line("Aucune heure écoulée", 12, muted);
            foreach (string entry in playtest.Events.Reverse())
                Line(entry, 12, Brushes.White);

            foreach (var b in playtest.Battalions)
            {
                var color = b.Azure ? Azure : Amber;
                legend.Children.Add(new Separator());
                Line($"{(b.Azure ? "Azur" : "Ambre")} · {b.Name}", 15, color, true);
                Line($"{b.State} · {b.Action}", 13, Brushes.White, true);
                Line($"Cohésion {b.Cohesion:N1} %", 13, muted);
                Line(b.Priority is null ? "Mission levée"
                    : $"Priorité {b.Priority} · capacité {b.Readiness:N1} %", 13, muted);
                foreach (var company in b.Companies)
                {
                    string route = company.Destination is null ? "" : $" → {company.Destination}";
                    Line($"{company.Name} · {RoleText(company.Role)} · {company.Cohesion:N1} %", 12, color);
                    Line($"{company.Sector}{route} · ({company.Position.XMeters:N0}, " +
                        $"{company.Position.YMeters:N0}) m", 12, muted);
                }
            }
        }
        else
        {
            Line("VUE PROVINCIALE", 12, muted, true);
            Line($"{overview.Markers.Count} compagnies", 22, Brushes.White, true);
            Line($"●   Division Azur      {azureCount}", 15, Azure, true);
            Line($"●   Division Ambre   {overview.Markers.Count - azureCount}", 15, Amber, true);
            legend.Children.Add(new Separator());
            Line("◎   COMPAGNIE SUIVIE", 12, Brushes.White, true);
            Line(playtest.Tracking.Formation, 13, muted);
            Line(playtest.Tracking.Sector, 17, Azure, true);
            Line("Bois en vert   ·   Courbes de 10 m", 12, muted);
        }

        _province.Content = new Border
        {
            Background = Brush.Parse("#102735"), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12), Child = panel
        };
    }

    private sealed class RouteView(TacticalAdvanceSnapshot s, TacticalLocalTerrain terrain,
        TacticalProvinceSnapshot? overview = null) : Control
    {        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w < 120 || h < 100) return;

            // Projection en mètres, nord en haut. Une seule échelle pour les deux axes.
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

            Point Project(TacticalPoint p) => new(
                w / 2 + (p.XMeters - centerX) * scale,
                h / 2 - (p.YMeters - centerY) * scale);

            var sea = Brush.Parse("#0A1D29");
            var teal = Brush.Parse("#65E0C1");
            var gold = Brush.Parse("#FFD083");
            var pale = Brush.Parse("#B4CAD4");
            dc.FillRectangle(sea, new Rect(0, 0, w, h), 6);
            using (dc.PushClip(new RoundedRect(new Rect(0, 0, w, h), 6)))
                DrawTerrain(dc, w, h, centerX, centerY, scale);
            double step = 200 * scale;

            void Caption(string value, Point at, IBrush brush)
            {
                var text = new FormattedText(value, System.Globalization.CultureInfo.InvariantCulture,
                    Avalonia.Media.FlowDirection.LeftToRight, Typeface.Default, 11, brush);
                var box = new Rect(at.X - text.Width / 2, at.Y - text.Height / 2, text.Width, text.Height);
                dc.FillRectangle(Brush.Parse("#C00A1D29"), box.Inflate(3), 3);
                dc.DrawText(text, box.TopLeft);            
            }

                        if (overview is not null)
            {
                // Tracer le cercle avant les points pour ne masquer aucun voisin.
                var tracked = overview.Markers.Single(m => m.IsTracked);
                dc.DrawEllipse(null, new Pen(Brushes.White, 1.6), Project(tracked.Position), 8, 8);

                // Un repère par compagnie impliquée. Garder les points à leur position physique.
                foreach (var m in overview.Markers.Where(m => m.Involved))
                {
                    var p = Project(m.Position);
                    var top = m.SameDivision ? new Point(p.X, p.Y - 15) : new Point(p.X - 13, p.Y + 5);
                    dc.DrawLine(new Pen(Brushes.White, 1), p, top);
                    using (dc.PushTransform(Matrix.CreateRotation(Math.PI / 4) *
                        Matrix.CreateTranslation(top.X, top.Y)))
                        dc.FillRectangle(m.SameDivision ? Azure : Amber, new Rect(-3, -3, 6, 6));
                }
                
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
            int spacing = overview is null ? Math.Max(1, (int)Math.Round(15 / dx)) : 1;
            int reach = overview is null ? 4 * spacing : 1;
            double Forest(int row, int col)
            {
                int trees = 0, count = 0;
                for (int j = row - reach; j <= row + reach; j += spacing)
                for (int i = col - reach; i <= col + reach; i += spacing)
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

                        // Espacer les courbes sur la carte de toute la province.
                        double east = ground[row, Math.Min(col + 1, width - 1)]?.ElevationMeters ?? z;
                        double south = ground[Math.Min(row + 1, height - 1), col]?.ElevationMeters ?? z;
                        double slope = Math.Abs(east - z) + Math.Abs(south - z);
                        double distance = Math.Abs(Math.IEEERemainder(z, overview is null ? 2 : 10));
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
            if (overview is null && w >= 225)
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
