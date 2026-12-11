
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using WoF.Simulation.Military.Combat.Tactical;

namespace WoF.Client.Prototype;

public sealed class TacticalBattleWindow : Window
{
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
