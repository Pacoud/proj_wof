# WoF — Premier affrontement observable Azur–Ambre

[Reprise](ETAT_PROJET.md) · [Conception du champ de bataille, §8](CONCEPTION_CHAMP_DE_BATAILLE.md#L284)

**Départ `06111b2ad8901312187823ebee69dbd38d7dd883`** sur `Combat_Refonte_Universel`. Les repères de code renvoient à ce commit. Après les premières insertions, se fier aux noms des méthodes.

## 1. Résultat attendu et ordre de saisie

Ouvrir **Démo Tactique → Rencontre Azur–Ambre**. La carte provinciale affiche les 32 compagnies à H0. Les tirets indiquent que la première heure n’est pas achevée. Cliquer sur **+1 heure**. Dans cette province, une compagnie de chaque division a participé à l’échange. Les deux losanges les repèrent et le cercle blanc reste sur la réserve suivie. Chaque division affiche une salve, zéro tué, zéro blessé et 1 600 disponibles.

**Bataille de province** conserve la démo d’avance. Pour comparer les deux scénarios, rouvrir **Démo Tactique** et choisir l’autre bouton. **Recommencer** réinitialise le scénario choisi dans la vue en cours.

Le lot compte huit fichiers. Saisir les quatre fichiers C# des sections 2 à 5 puis l’entrée de [Journaux_Dev.md](../Journaux_Dev.md#L9263) en section 7. Le présent guide, la [Reprise](ETAT_PROJET.md) et la [conception](CONCEPTION_CHAMP_DE_BATAILLE.md#L284) sont déjà préparés. Le guide précédent reste dans `06111b2:docs/ITERATION_EN_COURS.md`.

**Sources du bilan**

- [TacticalHourlyCombatOrchestrator.cs:718–758](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L718) distingue les demandes, les salves exécutées et les pertes. Le bilan par division suit les mêmes conventions.
- [TacticalFireOrder.cs:37–51](../src/WoF.Simulation/Military/Combat/Tactical/TacticalFireOrder.cs#L37) donne les événements exécutés et leur compagnie. Compter une compagnie active une seule fois pour l’heure, même si plusieurs événements la désignent.
- [TacticalPersonnelCasualtyApplier.cs:10–27](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelCasualtyApplier.cs#L10) identifie le destinataire des pertes appliquées. Les sous-totaux par groupe sont déjà compris dans le rapport. [Division.cs:585](../src/WoF.Simulation/Military/Division.cs#L585) fournit la lecture unifiée des ressources.
- [TacticalAdvancePlaytest.cs:134–149](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L134) contient le tick du scénario. Lire le résultat aussitôt après ce tick. Un bilan exige la même heure achevée pour le résultat et les deux phases. Une heure achevée sans activité a des compteurs nuls et conserve les disponibles.

Les nombres observés à H1 servent à reproduire cette scène. Le client ne décide jamais de l’heure de l’échange ou de son résultat. La carte de débogage ne transmet aucun renseignement aux formations.

## 2. src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs

**Bloc 1 · Imports du scénario** ([avant la ligne 2](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L2))

Ajouter ces deux imports après celui de `WoF.Simulation.Core`.

```csharp
using WoF.Simulation.Military.Composition;
using WoF.Simulation.World;
```

**Bloc 2 · Marqueur et bilan de l’heure** ([ligne 21](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L21))

Remplacer la **seconde** ligne du constructeur de `TacticalCompanyMarker`, en conservant la déclaration de la ligne 20. Le bloc ajoute les types de bilan avant `TacticalProvinceSnapshot`. Le jeu de références appartient à une seule heure. Seuls les nombres et le booléen `Involved` sortent du moteur.

```csharp
    TacticalPoint Position, bool SameDivision, bool IsTracked, bool Involved = false);

// Les compteurs portent sur une heure. Seul l'effectif disponible est un état courant.
public readonly record struct TacticalSideReport(
    int ActiveCompanies, int Salvos, int Killed, int Wounded, int Available);

public sealed record TacticalEncounterReport(long Hour, TacticalSideReport Azure, TacticalSideReport Amber);

// Les références restent dans le moteur. La vue ne reçoit que des valeurs.
internal sealed class TacticalEncounterHour
{
    private readonly HashSet<CompanyDeployment> _involved = new(ReferenceEqualityComparer.Instance);
    internal TacticalEncounterReport Report { get; }
    internal bool Involves(CompanyDeployment company) => _involved.Contains(company);

    internal static TacticalEncounterHour? Capture(long hour, Division azure, Division amber,
        TacticalHourlyCombatResult? result, TacticalFirePhaseResult? activity,
        TacticalCasualtyPhaseResult? applied)
    {
        // Une phase absente ou périmée ne donne pas un bilan à zéro.
        if (result?.Hour != hour || activity?.Hour != hour || applied?.Hour != hour)
            return null;

        return new TacticalEncounterHour(hour, azure, amber, activity, applied);
    }

    private TacticalEncounterHour(long hour, Division azure, Division amber,
        TacticalFirePhaseResult activity, TacticalCasualtyPhaseResult applied)
    {
        TacticalSideReport Read(Division side)
        {
            bool Belongs(CompanyDeployment d) =>
                ReferenceEquals(d.Company.ParentBattalion!.ParentDivision, side);

            var actors = activity.Events.Where(e => Belongs(e.Shooter)).Select(e => e.Shooter).ToArray();
            _involved.UnionWith(actors);
            int killed = 0, wounded = 0;
            foreach (var entry in applied.Companies)
            {
                if (!Belongs(entry.Target) || entry.Casualties.Total == 0) continue;
                _involved.Add(entry.Target);
                killed += entry.Casualties.KilledInAction;
                wounded += entry.Casualties.WoundedInAction;
            }
            return new TacticalSideReport(actors.Distinct(ReferenceEqualityComparer.Instance).Count(),
                actors.Length, killed, wounded, side.GetCurrentResourceTotals().Personnel.Available);
        }

        Report = new TacticalEncounterReport(hour, Read(azure), Read(amber));
    }
}
```

**Bloc 3 · Fabrique commune au client et aux tests** ([avant la ligne 47](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L47))

Insérer ce bloc entre la fin de `TacticalLocalTerrain` et le commentaire XML de `TacticalAdvancePlaytest`. Il reprend les [deux méthodes du client](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L101) en un seul exemplaire après la section 3. Le bloc est complet pour permettre le collage. En cas de déplacement manuel, rendre les deux méthodes publiques, ajouter `bool encounter = false`, conserver la seconde division dans `second` et la passer au constructeur seulement pour la rencontre. Garder la graine et les compositions existantes.

```csharp

// Le client et les tests rejouent exactement la même province.
public static class TacticalPlaytestFactory
{
    public static TacticalAdvancePlaytest CreateProvincePlaytest(bool encounter = false)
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

        var first = CreateDivision("Division Azur", azure, province, supplied: true, withRegiment: true);
        engine.AddDivision(first);
        var second = CreateDivision("Division Ambre", amber, province, supplied: true);
        engine.AddDivision(second);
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

        // Le scénario moteur effectue lui-même le rattachement et conserve la jauge.
        return new TacticalAdvancePlaytest(engine, preparation, first.Battalions[0],
            encounter ? second : null);
    }

    public static Division CreateDivision(
        string name,
        Country country,
        Province province,
        bool supplied = false,
        bool withRegiment = false)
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

        var regiment = withRegiment ? new Regiment(1, "Régiment 1") : null;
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

            if (regiment is null)
                division.AddBattalion(battalion);
            else
                regiment.AddBattalion(battalion);
        }

        if (regiment is not null)
            division.AddRegiment(regiment);
        division.EnableHierarchicalResources();

        return division;
    }
}

```

**Bloc 4 · Choix conservé par le scénario** ([lignes 67 à 69](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L67))

Remplacer la ligne vide et la signature du constructeur public. Conserver l’accolade ouvrante et le corps qui suivent. Les appels à trois arguments gardent le comportement du témoin.

```csharp
    private readonly Division? _amber;
    private TacticalEncounterHour? _encounterHour;
    public bool IsEncounter => _amber is not null;
    public TacticalEncounterReport? LastEncounter => _encounterHour?.Report;

    public TacticalAdvancePlaytest(SimulationEngine engine,
        EngagementBattlePreparation preparation, Battalion battalion)
        : this(engine, preparation, battalion, null) { }

    internal TacticalAdvancePlaytest(SimulationEngine engine,
        EngagementBattlePreparation preparation, Battalion battalion, Division? amber)
```

**Bloc 5 · Un seul placement initial différent** ([avant la ligne 87](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L87))

Insérer après le calcul de `targetCell`, juste avant le commentaire de rattachement. Vérifier la préparation avant de la recopier, conformément à [EngagementBattlePreparation.cs:36–67](../src/WoF.Simulation/Military/Combat/Tactical/EngagementBattlePreparation.cs#L36). Le voisin choisi appartient à ce scénario précis. La grille, la compagnie, ses ressources et ses parents restent les mêmes. Une place indisponible est une erreur de scène.

```csharp
        // Seule la rencontre change un placement initial. La réserve garde son objectif.
        _amber = amber;
        if (amber is not null)
        {
            preparation.EnsureCurrent();
            var prepared = preparation.Companies.ToArray();
            int slot = Array.FindIndex(prepared, p => p.Role == CompanyDeploymentRole.FrontLine
                && ReferenceEquals(p.Battalion.ParentDivision, amber));
            int cell = grid.GetNeighborIndex(front.Cell, 3);
            if (slot < 0 || cell < 0 || cell == targetCell || prepared.Any(p => p.Cell == cell))
                throw new InvalidOperationException("Placement de rencontre indisponible.");

            double x = grid.GetCenterXMeters(cell), y = grid.GetCenterYMeters(cell);
            if (!grid.TryGetGroundElevation(x, y, out double z))
                throw new InvalidOperationException("Altitude de rencontre inconnue.");

            prepared[slot] = prepared[slot] with
            {
                Cell = cell, Point = new TacticalPoint(x, y, z),
                GrandSectorId = preparation.Field.Partition.GetSectorOfCell(cell).Id
            };
            preparation = new EngagementBattlePreparation(preparation.Engagement, preparation.Zones, prepared);
        }

```

**Bloc 6 · Participation sur la carte** ([ligne 123](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L123))

Dans `CaptureOverview`, remplacer la fin de la construction du marqueur. Chaque capture conserve la valeur de l’heure considérée.

```csharp
            ReferenceEquals(d, _company), _encounterHour?.Involves(d) == true)).ToArray();
```

**Bloc 7 · Lecture à la fin du tick** ([avant la ligne 139](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L139))

Dans `Advance`, insérer immédiatement après `_engine.Tick()` et avant le suivi du mouvement. Le scénario remplace le bilan à chaque tick, même si la lecture renvoie `null`.

```csharp
            // Lire les phases achevées avant tout retour anticipé, y compris au dernier tick.
            if (_amber is not null)
            {
                var history = _built.Battle.DirectFire;
                _encounterHour = TacticalEncounterHour.Capture(Hour, _order.Division, _amber,
                    _orchestrator.LastResult, history.LastPhase, history.LastCasualtyPhase);
            }
```

## 3. src/WoF.Client/Prototype/TacticalDemoScenario.cs

**Bloc 8 · Imports de l’inspection statique** ([lignes 1 à 9](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L1))

Remplacer tous les imports. L’import statique conserve les appels à `CreateDivision` dans `CreateSnapshot`.

```csharp
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military.Combat;
using WoF.Simulation.Military.Combat.Tactical;
using WoF.Simulation.World;
using static WoF.Simulation.Military.Combat.Tactical.TacticalPlaytestFactory;
```

**Bloc 9 · Retirer les anciennes méthodes** ([lignes 100 à 192](../src/WoF.Client/Prototype/TacticalDemoScenario.cs#L100))

Après la dernière accolade de `CreateSnapshot` à la ligne 99, remplacer toute la fin du fichier par cette seule accolade de classe. Les deux méthodes figurent désormais dans la fabrique de la section 2.

```csharp
}
```

## 4. src/WoF.Client/Prototype/TacticalBattleWindow.cs

**Bloc 10 · Bouton de rencontre** ([avant la ligne 27](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L27))

Insérer après le champ `_openProvince`.

```csharp
    private readonly Button _openEncounter = new() { Content = "Rencontre Azur–Ambre" };
```

**Bloc 11 · Ordre des boutons** ([avant la ligne 75](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L75))

Insérer après `actions.Children.Add(_openProvince)`.

```csharp
        actions.Children.Add(_openEncounter);
```

**Bloc 12 · Bascule réutilisable** ([ligne 135](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L135))

Remplacer uniquement la ligne qui déclare le gestionnaire de `_switchView.Click`. Garder son corps, de l’accolade ouvrante jusqu’à la ligne qui vide `_province.Content`.

```csharp
        void ToggleView()
```

**Bloc 13 · Raccorder la bascule** ([ligne 144](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L144))

Remplacer le `};` qui ferme ce même gestionnaire, juste avant `Content = root`.

```csharp
        }
        _switchView.Click += (_, _) => ToggleView();
```

**Bloc 14 · Ouverture et redémarrage** ([lignes 154 à 156](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L154))

Remplacer les trois branchements qui précèdent `Closed`. La rencontre s’ouvre sur la province. Le bouton de redémarrage relit le choix courant.

```csharp
        _openProvince.Click += (_, _) => StartProvincePlaytest();
        _openEncounter.Click += (_, _) =>
        {
            StartProvincePlaytest(encounter: true);
            ToggleView();
        };
        _nextHour.Click += (_, _) => AdvanceProvincePlaytest();
        _restart.Click += (_, _) => StartProvincePlaytest(_playtest?.IsEncounter == true);
```

**Bloc 15 · Créer la partie** ([lignes 162 à 165](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L162))

Remplacer le début de `StartProvincePlaytest` jusqu’à la création du scénario incluse. Conserver la capture, la libération de l’ancien scénario et le rafraîchissement qui suivent.

```csharp
    private void StartProvincePlaytest(bool encounter = false)
    {
        // Recommencer conserve le choix de la démo et la vue en cours.
        var playtest = TacticalPlaytestFactory.CreateProvincePlaytest(encounter);
```

**Bloc 16 · Masquer les deux choix une fois en partie** ([ligne 187](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L187))

Dans `RefreshBattle`, remplacer l’affectation de `_openProvince.IsVisible`.

```csharp
        _openProvince.IsVisible = _openEncounter.IsVisible = _playtest is null;
```

**Bloc 17 · Résumé dans les deux vues** ([lignes 203 à 205](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L203))

Dans `RefreshBattle`, conserver `string status` et remplacer les affectations de `_mode.Text` et `_summary.Text` du scénario de province.

```csharp
            if (playtest.IsEncounter)
            {
                _title.Text = $"Rencontre Azur–Ambre   ·   H{playtest.Hour}";
                _mode.Text = $"Débogage   ·   {status}   ·   {counts}";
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
```

**Bloc 18 · Tableau à droite de la carte** ([lignes 330 à 338](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L330))

Dans `ShowProvince`, remplacer les lignes de légende de `VUE PROVINCIALE` à `Bois en vert` incluses. Garder les couleurs et `azureCount` juste au-dessus. Une compagnie ayant seulement subi des pertes porte un losange, sans augmenter le nombre de compagnies actives.

```csharp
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
            legend.Children.Add(new Separator());
            Line("◆   Salve ou perte à cette heure", 13, Brushes.White, true);
            Line("◎   Réserve suivie • Azur", 13, Azure, true);
            Line(playtest.Tracking.Sector, 13, muted);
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
```

**Bloc 19 · Losanges des compagnies impliquées** ([avant la ligne 401](../src/WoF.Client/Prototype/TacticalBattleWindow.cs#L401))

Dans `RouteView.Render`, insérer après le tracé du cercle de suivi et avant `var selectedEdge`. Le petit trait relie chaque losange au point physique. Les points sont dessinés en dernier.

```csharp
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
```

## 5. tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs

**Bloc 20 · Quatre cas reproductibles** ([avant la ligne 502](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L502))

Insérer ces tests juste avant l’attribut `[Fact]` de `StalePreparationDoesNotSwitchCombatMode`. Les deux premiers exécutent la démo. Le troisième construit des rapports contrôlés sur des compagnies de test pour distinguer des valeurs qui sont identiques dans la démo. Le dernier isole une heure incomplète.

```csharp
    [Fact]
    public void AdvancePlaytestEncounterKeepsTheOriginalAdvanceAsAControl()
    {
        using var control = TacticalPlaytestFactory.CreateProvincePlaytest();
        using var demo = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        Assert.False(control.IsEncounter);
        Assert.True(demo.IsEncounter);
        Assert.Equal(0, demo.Hour);
        Assert.Null(demo.LastEncounter);
        var before = demo.CaptureOverview().Markers;
        var original = control.CaptureOverview().Markers;
        Assert.Equal(32, before.Count);
        Assert.Equal(16, before.Count(m => m.SameDivision));
        Assert.DoesNotContain(before, m => m.Involved);
        var change = Assert.Single(original.Zip(before), pair => pair.First != pair.Second);
        Assert.False(change.First.SameDivision);
        Assert.False(change.Second.SameDivision);
        Assert.Equal(control.Tracking.Destination, demo.Tracking.Destination);

        control.Advance();
        demo.Advance();
        Assert.Null(control.LastEncounter);
        Assert.DoesNotContain(control.CaptureOverview().Markers, m => m.Involved);
        // Témoin pour cette graine. Les deux divisions agissent, sans perte à H1.
        var side = new TacticalSideReport(1, 1, 0, 0, 1600);
        Assert.Equal(new TacticalEncounterReport(1, side, side), demo.LastEncounter);
        var actors = demo.CaptureOverview().Markers.Where(m => m.Involved).ToArray();
        Assert.Single(actors, m => m.SameDivision);
        Assert.Equal(change.Second.Position, Assert.Single(actors, m => !m.SameDivision).Position);
        Assert.DoesNotContain(actors, m => m.IsTracked);
        Assert.DoesNotContain(before, m => m.Involved);
    }

    [Fact]
    public void AdvancePlaytestEncounterReplaysEachHourAlongsideTheAdvance()
    {
        using var first = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        using var replay = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        for (int hour = 1; hour <= 11; hour++)
        {
            first.Advance();
            replay.Advance();
            var report = Assert.IsType<TacticalEncounterReport>(first.LastEncounter);
            Assert.Equal(hour, report.Hour);
            Assert.Equal(1, report.Azure.Salvos);
            Assert.Equal(1, report.Amber.Salvos);
            Assert.Equal(report, replay.LastEncounter);
            Assert.Equal(first.CaptureOverview().Markers.ToArray(), replay.CaptureOverview().Markers.ToArray());
        }
        Assert.Equal(4L, first.Tracking.FirstMoveHour);
        Assert.Equal(11L, first.Tracking.ArrivalHour);
    }

    [Fact]
    public void AdvancePlaytestEncounterReadsAppliedLossesOnceAndClearsTheNextHour()
    {
        var scenario = new EngagementBattleTestScenario(menPerCompany: 10);
        var built = scenario.System.AttachPreparedTacticalBattle(Prepare(scenario));
        var company = scenario.Second.Battalions[0].Companies[0];
        var target = built.Battle.FindDeployment(company)!;
        // Une seule mutation physique, limitée à cette fixture. Le bilan ne fait que lire.
        var losses = new PersonnelCasualtyReport(2, 3, 0);
        company.Composition!.Manpower.ApplyCasualties(losses);
        var application = new TacticalCompanyCasualtyApplication(target, losses, 10, 5)
            { ShelteredLosses = 1, ReserveLosses = 1 };
        var applied = new TacticalCasualtyPhaseResult(2, [application]);
        var actor = built.Battle.FindDeployment(scenario.First.Battalions[0].Companies[0])!;
        // Deux événements distincts d'une même compagnie dans le journal de test.
        var first = new TacticalFireEvent(2, actor, 1, default, 1, 1);
        var activity = new TacticalFirePhaseResult(2, [], [first, first with { TargetTrackId = 2 }]);
        var result = new TacticalHourlyCombatResult(2, 2, 2, 2, 2, 3);
        TacticalEncounterHour Read() => TacticalEncounterHour.Capture(
            2, scenario.First, scenario.Second, result, activity, applied)!;
        var hour = Read();
        Assert.True(hour.Involves(target));
        Assert.True(hour.Involves(actor));
        Assert.Equal(new TacticalSideReport(1, 2, 0, 0, 40), hour.Report.Azure);
        Assert.Equal(new TacticalSideReport(0, 0, 2, 3, 35), hour.Report.Amber);
        Assert.Equal(hour.Report, Read().Report);
        Assert.Equal(5, company.Composition.Manpower.Current);

        // À l'heure suivante, une demande refusée ne produit aucune salve.
        var denied = new TacticalFireOrderOutcome(TacticalFireOrderStatus.AuthorizationDenied, default);
        var quiet = TacticalEncounterHour.Capture(3, scenario.First, scenario.Second,
            new TacticalHourlyCombatResult(3, 1, 0, 0, 0, 0),
            new TacticalFirePhaseResult(3, [denied], []), new TacticalCasualtyPhaseResult(3, []))!;
        Assert.False(quiet.Involves(actor));
        Assert.False(quiet.Involves(target));
        Assert.Equal(new TacticalSideReport(0, 0, 0, 0, 35), quiet.Report.Amber);
        Assert.Equal(new TacticalSideReport(0, 0, 0, 0, 40), quiet.Report.Azure);
        Assert.True(hour.Involves(target));
    }

    [Fact]
    public void AdvancePlaytestEncounterRejectsMixedHours()
    {
        var scenario = new EngagementBattleTestScenario();
        var result = new TacticalHourlyCombatResult(3, 0, 0, 0, 0, 0);
        var activity = new TacticalFirePhaseResult(3, [], []);
        var applied = new TacticalCasualtyPhaseResult(3, []);
        TacticalEncounterHour? Read(long end, long events, long losses) =>
            TacticalEncounterHour.Capture(3, scenario.First, scenario.Second,
                result with { Hour = end }, activity with { Hour = events }, applied with { Hour = losses });

        Assert.NotNull(Read(3, 3, 3));
        Assert.Null(Read(2, 3, 3));
        Assert.Null(Read(3, 2, 3));
        Assert.Null(Read(3, 3, 2));
    }

```

## 6. Vérification des blocs avant la saisie

**Copie de travail.** Sous Debian WSL, extraire `git archive 06111b2` dans un dossier temporaire. Vérifier `dotnet --version` à la racine de la copie avec le [SDK de global.json](../global.json). Le 12 décembre 2026, le SDK utilisé est 10.0.401. Les paquets sont déjà en cache. Le dossier local `cache-vide` sert de source hors ligne. Après la saisie, reprendre les quatre fichiers réellement saisis dans une nouvelle copie avant de relancer les mêmes vérifications.

```bash
mkdir -p cache-vide
dotnet restore PrototypeWoF.slnx --source "$PWD/cache-vide" -p:NuGetAudit=false
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~AdvancePlaytestEncounter
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~EngagementBattleAttachmentTests|FullyQualifiedName~TacticalHourlyCombatDefaultsTests|FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~TacticalRegimentalOrderRelayTests"
dotnet test PrototypeWoF.slnx -c Release --no-build
```

### Recette graphique

Dans la copie, l’instrumentation temporaire d’Avalonia ouvre la fenêtre, actionne les boutons et rend le contenu hors écran. La recette de l’avance utilise le nouveau nom de fabrique. L’instrumentation reste hors des fichiers à saisir.

| Étape | Observation attendue |
| --- | --- |
| Démo Tactique → Bataille de province | Le témoin s’ouvre en vue locale. Le trajet, le terrain, la sélection et la carte provinciale restent disponibles. |
| Rouvrir Démo Tactique → Rencontre Azur–Ambre | Vue provinciale à H0. Les deux boutons de démarrage disparaissent. Aucune compagnie impliquée. Le tableau affiche des tirets. |
| +1 heure | À H1, deux losanges, un de chaque couleur. Chaque colonne donne 1 compagnie active, 1 salve, 0 tué, 0 blessé et 1 600 disponibles. Le cercle de la réserve est distinct. Vérifier en 1 040 × 740 et en 800 × 550. |
| Vue locale → Vue provinciale | Même instance et même heure. Le résumé des deux salves reste visible. La carte retrouvée est identique à celle de H1. |
| Continuer jusqu’à H11 | La réserve a quitté sa case à H4. Elle atteint la case 116-89 à H11. Le bilan correspond à H11. |
| Recommencer → +1 heure | La rencontre redémarre dans la vue en cours. Les cartes de H0 et H1 sont identiques à celles du premier passage. |

### Tests et mutations jetables

Chaque variante part des mêmes quatre sources. La compiler séparément en Release. Pour les variantes moteur, relancer le filtre `AdvancePlaytestEncounter`. Pour le client, rejouer la recette. Une erreur de compilation ne compte pas comme détection.

| N° | Témoin | Modification isolée qui doit le faire échouer |
| --- | --- | --- |
| 1–3 | `AdvancePlaytestEncounterKeepsTheOriginalAdvanceAsAControl` | Désactiver la rencontre, l’imposer au témoin ou effacer la participation sur la carte. |
| 4–5 | `AdvancePlaytestEncounterReplaysEachHourAlongsideTheAdvance` | Lire systématiquement H1 ou retarder l’ordre de la réserve d’une heure. |
| 6–7 | `AdvancePlaytestEncounterReadsAppliedLossesOnceAndClearsTheNextHour` | Compter les événements comme autant de compagnies ou utiliser les réponses aux demandes comme décompte des salves. |
| 8–12 | Même test | Attribuer les pertes à l’autre division, rajouter les sous-totaux, intervertir tués et blessés, lire l’effectif théorique ou omettre la compagnie touchée des marqueurs. |
| 13–15 | `AdvancePlaytestEncounterRejectsMixedHours` | Supprimer successivement le contrôle d’heure du résultat, de l’activité ou des pertes appliquées. |
| 16–18 | Recette des boutons | Ouvrir le témoin au lieu de la rencontre, omettre la bascule initiale ou perdre le scénario au redémarrage. |
| 19–20 | Recette du tableau | Écrire un zéro à H0 ou afficher les disponibles à la place des blessés. |
| 21–22 | Recette de la carte | Marquer uniquement la réserve ou inverser les couleurs des losanges. |
| 23–24 | Recette du résumé et de la légende | Omettre les salves d’Ambre dans le total ou retirer la légende des losanges. |

**Résultats du 12 décembre 2026 avant saisie.** Le build Release de la copie donne 0 avertissement et 0 erreur. Les 4 nouveaux tests, les 151 tests ciblés et les 1 189 tests de la solution passent, aucun ignoré. Les 24 mutations compilent et sont détectées, dont 15 par xUnit et 9 par la recette Avalonia. Aucune survivante. Après comparaison des quatre fichiers restaurés, la recette repasse. Les cartes de H1 après bascule, de H0 après redémarrage et de H1 après reprise sont identiques aux premières captures correspondantes. Après retrait de l’instrumentation et comparaison de `Program.cs`, le build et les trois suites réussissent de nouveau.

**Portée.** Pendant la recherche de la scène, le relevé instrumenté de H1 à H168 donne à chaque heure une salve par camp, aucune perte et 1 600 disponibles de chaque côté. Le cas de pertes non nulles est vérifié sur un rapport contrôlé dans le test. Aucune modification de la résolution du combat, de la campagne ou de la vue du joueur. Le rendu natif Windows et la saisie dans le dépôt restent à vérifier.

## 7. Entrée du journal

À ajouter à la fin de [Journaux_Dev.md](../Journaux_Dev.md#L9263). Le hash de la vue d’ensemble est déjà renseigné localement. Conserver la ligne du nouveau commit vide.

```markdown
# COMMIT #
### Client — Premier affrontement observable Azur–Ambre

Dans Démo Tactique, la rencontre Azur–Ambre ouvre la carte provinciale sur une seconde situation de départ. On peut suivre les échanges heure par heure tout en retrouvant l’avance de la réserve. Le bouton Bataille de province conserve le scénario d’origine.

**Règle et modifications**

La fabrique `TacticalPlaytestFactory` reprend la création de la province et des divisions de `TacticalDemoScenario`. Le client et les tests lancent ainsi le même scénario. Pour la rencontre, la fabrique fournit à `TacticalAdvancePlaytest` la référence de la division Ambre. Après vérification de la préparation, le scénario modifie un seul placement avant le rattachement. La compagnie conserve ses parents et ses ressources. L’objectif de la réserve d’Azur reste identique.

Après chaque tick, `TacticalEncounterHour.Capture` vérifie que le résultat de l’orchestrateur, les événements exécutés et les pertes appliquées portent la même heure. Les compagnies actives sont comptées par référence au sein de leur division. Les tués et les blessés sont rattachés à la compagnie qui subit les pertes. `Division.GetCurrentResourceTotals()` fournit les disponibles après application. La lecture ne modifie aucun effectif.

`TacticalAdvancePlaytest.CaptureOverview` reporte sur chaque marqueur la participation de cette heure. `TacticalBattleWindow.ShowProvince` affiche le bilan par division et `RouteView` repère les compagnies qui ont exécuté une salve ou subi une perte. À H0, les tirets distinguent l’absence de bilan d’une heure calme. La bascule conserve l’heure et Recommencer reprend le scénario choisi.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestEncounterKeepsTheOriginalAdvanceAsAControl` | Comparer les deux départs et retrouver les deux compagnies de l’échange de H1 sans déplacer la réserve. |
| `AdvancePlaytestEncounterReplaysEachHourAlongsideTheAdvance` | Rejouer la rencontre jusqu’à l’arrivée et comparer les bilans et positions à chaque heure. |
| `AdvancePlaytestEncounterReadsAppliedLossesOnceAndClearsTheNextHour` | Distinguer une compagnie de ses deux événements, lire les pertes du bon côté une seule fois et vérifier l’heure calme qui suit un refus. |
| `AdvancePlaytestEncounterRejectsMixedHours` | Écarter un résultat ou une phase de l’heure précédente. |
| Recette Avalonia en copie | Contrôler les boutons, les deux colonnes, les repères, la bascule et la répétition de la rencontre. |

**Correctifs Post build et tests**

Sur le premier rendu, le losange d’Ambre se confondait avec un point voisin. `RouteView` décale les deux losanges dans des directions différentes et relie chacun à sa compagnie. La recette contrôle leur couleur et leur emplacement dans les deux tailles de fenêtre. Le test du placement utilise directement le prédicat de `Assert.Single` pour lever l’avertissement xUnit2031.
```
