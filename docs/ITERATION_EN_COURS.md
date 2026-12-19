# Itération en cours — Question n° 1, sous-lot Q1a : repli d’entrée sans `NoEntryBorder` (2A) et ouverture bilatérale en guerre triangulaire (3A)

**Commit de départ :** `2d871c718ec89e4e584a2613ddae3e7d63779a50` (*Fusionner les combats d'une même province en une seule bataille tactique*)  
**Date :** 19 décembre 2026  
**Périmètre validé :** Question n° 1 — Sous-lot **Q1a (2A + 3A)** (7 fichiers de production dont 2 adaptations d’une ligne pour les provinces insulaires + 2 fichiers de tests + `Journaux_Dev.md` + documentation).  
**Suite prévue après commit de Q1a :** Sous-lot **Q1b (1B)** — dissolution des divisions hiérarchiques à effectif nul (`NoCompanies`) et migration de leurs 6 tests d’attente en renfort.

> [!NOTE]
> Deux adaptations d’une ligne (`EngagementDeploymentPlan.cs` et `EngagementCompanyPlacement.cs`) complètent la liste initiale de 5 fichiers de production afin que le repli niveau 2 sur province insulaire (sans aucune entrée dans `Descriptor.Neighbors`) traverse sans exception `EngagementDeploymentPlan.Compute`, `EngagementCompanyPlacement.Compute`, `EngagementBattleBuilder.TryBuild` et `BuildPrepared`.

---

## Règles introduites

1. **Suppression de `NoEntryBorder` et repli déterministe à deux niveaux (`2A`).** Lorsqu’une division entrante n’a ni provenance utilisable ni voisine contrôlée par son pays :
   - **Niveau 1 (poche encerclée / guerre déclarée sur place) :** repli sur la première voisine réelle connue de la grille par `Province.Id` croissant, même ennemie ou neutre.
   - **Niveau 2 (province insulaire sans aucune voisine déclarée sur la grille) :** sélection déterministe d’un arc du bord du cadre (`DeterministicRandom.Hash(ProvinceSeed, EntryDrawDomain, StartHour) % 360UL`, ±`EntryHalfAngleDegrees`, repli sur tout le bord du cadre), avec `BattlefieldProvince` dans `EntryProvinces` / `GetEntryProvince` et le relèvement calculé dans `EntryBearings` / `GetEntryBearing`.
   - `DeploymentZoneRefusal.NoEntryBorder` et `EngagementBattleRefusal.NoEntryBorder` sont retirés.
2. **Ouverture bilatérale déterministe dans `DetectProvinceEngagements` (`3A`).** Avant `DetermineProvinceBattleRoles` et la création de l’`Engagement`, `SelectBilateralParticipants` retient deux coalitions bipartites sans hostilité interne (graine prioritaire : affrontement arrivée vs stationnaire dans l’ordre contrôleur puis `Country.Id`, sinon contrôleur de la province ou plus petit `Country.Id` et son premier ennemi par `Country.Id` croissant ; puis agrégation de tout pays en paix avec un camp et en guerre contre tous les membres de l’autre). Un pays tiers en guerre contre les deux camps (guerre triangulaire) ou contre aucun reste libre et ouvrira la bataille suivante à la clôture.
3. **Garde bilatérale en renfort Legacy (`3A`).** Dans `TryAdmitReinforcement`, branche `!_activeTacticalBattles.ContainsKey(engagement)`, `IsHostileToBothActiveSides` exclut tout renfort hostile à deux participants actifs mutuellement ennemis (en mode tactique, `TryPrepareReinforcement` place déjà ce tiers en `ReinforcementWait` via `ParticipantWithoutSide`).
4. **Protection du contrôle provincial pendant une bataille active (`3A`).** `SimulationEngine.ResolveProvinceControl` sort immédiatement si `Engagements.TryGetActiveBattlefieldEngagement(province, out _)` est vrai : aucune division tierce arrivée libre ou en attente ne peut capturer `Province.Controller` pendant qu’un engagement occupe la province.

---

## 1. `src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementDeploymentZones.cs`

### 1a — Retirer `NoEntryBorder` de `DeploymentZoneRefusal`

**Emplacement :** lignes 17–23 avant saisie — **supprimer** les lignes `NoEntryBorder` et son commentaire XML :

```csharp
    MissingSide,

    /// <summary>L'étendue retenue n'atteint pas la bande du front de l'autre camp.</summary>
    BattlefieldTooShallow,
```

### 1b — Ajouter le domaine de tirage `EntryDrawDomain`

**Emplacement :** juste après `FacingDrawDomain` (ligne 72 avant saisie) :

```csharp
    // Domaine du tirage du camp qui fait face, quand aucun participant ne contrôle la province.
    private const long FacingDrawDomain = 0x46414345; // « FACE »

    // Domaine du tirage du relèvement d'entrée de repli sur une province insulaire sans voisinage.
    private const long EntryDrawDomain = 0x454E5452; // « ENTR »
```

### 1c — Exposer `EntryBearings` et `GetEntryBearing`

**Emplacement :** juste après `public IReadOnlyList<Province> EntryProvinces { get; }` (ligne 80 avant saisie) :

```csharp
    /// <summary>Provinces des bords d'entrée retenus, dans l'ordre des participants.</summary>
    public IReadOnlyList<Province> EntryProvinces { get; }

    /// <summary>Relèvements en degrés des entrées retenues, alignés sur EntryProvinces.</summary>
    internal IReadOnlyList<double> EntryBearings { get; }

    /// <summary>Relèvement en degrés d'une entrée retenue, aligné sur EntryProvinces.</summary>
    internal double GetEntryBearing(Province entry)
    {
        for (int i = 0; i < EntryProvinces.Count; i++)
        {
            if (ReferenceEquals(EntryProvinces[i], entry))
                return EntryBearings[i];
        }

        throw new ArgumentOutOfRangeException(nameof(entry));
    }
```

### 1d — Ajouter `entryBearings` au constructeur privé et actualiser le résumé XML de `GetEntryProvince`

**Emplacement :** constructeur privé (lignes 95–131 avant saisie) :

```csharp
    private EngagementDeploymentZones(
        ProvinceBattlefieldGrid field,
        IReadOnlyList<Province> entryProvinces,
        IReadOnlyList<double> entryBearings,
        Dictionary<Division, Province> entryByDivision,
        IReadOnlyList<Division> entering,
        IReadOnlyList<Division> facing,
        Dictionary<int, int> bandBySector,
        int[] battlefield,
        int[] enteringRear,
        int[] enteringFront,
        int[] facingFront,
        int[] facingRear)
    {
        Field = field;
        EntryProvinces = entryProvinces;
        EntryBearings = entryBearings;
        _entryByDivision = entryByDivision;
        EnteringDivisions = entering;
        FacingDivisions = facing;
        _bandBySector = bandBySector;
        BattlefieldSectorIds = Array.AsReadOnly(battlefield);
        EnteringRearSectorIds = Array.AsReadOnly(enteringRear);
        EnteringFrontSectorIds = Array.AsReadOnly(enteringFront);
        FacingFrontSectorIds = Array.AsReadOnly(facingFront);
        FacingRearSectorIds = Array.AsReadOnly(facingRear);
    }
```

Et sur `GetEntryProvince` (lignes 127–131 avant saisie) :

```csharp
    /// <summary>
    /// Province du bord par lequel entre une division du camp entrant : sa provenance,
    /// la voisine de repli retenue, ou la province du champ elle-même sur une île sans voisinage.
    /// Nulle si elle n'a aucun bord retenu.
    /// </summary>
    public Province? GetEntryProvince(Division division) =>
        _entryByDivision.TryGetValue(division, out var province) ? province : null;
```

### 1e — Repli niveau 1 (poche encerclée) et repli niveau 2 (province insulaire) dans `TryCompute`

**Emplacement :** dans `TryCompute`, juste après le bloc `if (sectors.Length == 0)` de la voisine contrôlée par le pays (ligne 210 avant saisie) :

```csharp
            if (sectors.Length == 0)
            {
                // Repli niveau 1 (poche encerclée / guerre sur place sans voisine amie) :
                // première voisine réelle connue de la grille par identifiant croissant.
                province = engagement.BattlefieldProvince.Neighbours
                    .OrderBy(n => n.Id)
                    .FirstOrDefault(n => BorderSectors(n, out _).Length > 0);
                sectors = BorderSectors(province, out bearing);
            }
```

Puis **remplacer** le bloc `if (startSectors.Count == 0)` (lignes 225–229 avant saisie, qui renvoyait `NoEntryBorder`) par :

```csharp
        if (startSectors.Count == 0)
        {
            // Repli niveau 2 (province insulaire sans aucune voisine déclarée sur la grille) :
            // choisir de façon déterministe un arc du bord du cadre.
            ulong draw = DeterministicRandom.Hash(
                grid.Descriptor.ProvinceSeed, EntryDrawDomain, engagement.StartHour);
            double fallbackBearing = draw % 360UL;

            for (int cell = 0; cell < grid.CellCount; cell++)
            {
                if (!grid.IsFrameBoundary(cell))
                    continue;

                if (AngularGap(BearingOf(grid, cell), fallbackBearing) <= EntryHalfAngleDegrees)
                    startSectors.Add(partition.GetSectorOfCell(cell).Id);
            }

            if (startSectors.Count == 0)
            {
                for (int cell = 0; cell < grid.CellCount; cell++)
                {
                    if (grid.IsFrameBoundary(cell))
                        startSectors.Add(partition.GetSectorOfCell(cell).Id);
                }
            }

            entries.Add(engagement.BattlefieldProvince);
            entryBearings.Add(fallbackBearing);

            foreach (var division in entering)
                entryByDivision[division] = engagement.BattlefieldProvince;
        }
```

### 1f — Passer `entryBearings.AsReadOnly()` à la construction

**Emplacement :** fin de `TryCompute` (ligne 293 avant saisie) :

```csharp
        zones = new EngagementDeploymentZones(
            field,
            entries.AsReadOnly(),
            entryBearings.AsReadOnly(),
            entryByDivision,
            Array.AsReadOnly(entering),
```

---

## 2. `src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementDeploymentPlan.cs`

### 2a — Consommer `zones.EntryBearings` dans `Builder`

**Emplacement :** constructeur `Builder(EngagementDeploymentZones zones, DeploymentPlanOptions options)` (lignes 279–283 avant saisie) — **remplacer** la lecture de `Descriptor.Neighbors` par :

```csharp
            // 3c fournit les relèvements alignés sur EntryProvinces (y compris en repli insulaire).
            _entryBearings = zones.EntryBearings.ToArray();
```

---

## 3. `src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementCompanyPlacement.cs`

### 3a — Consommer `zones.GetEntryBearing`

**Emplacement :** dans `Compute`, boucle `foreach (var (sectors, row, members) in groups)` (lignes 149–150 avant saisie) — **remplacer** `grid.Descriptor.Neighbors.First(...).BearingDegrees` par :

```csharp
            var first = members[0].Battalion;
            bool entering = first.Side == DeploymentSide.Entering;
            double entryBearing = zones.GetEntryBearing(first.Entry);
```

---

## 4. `src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementBattlePreparation.cs`

### 4a — Retirer `NoEntryBorder` de `EngagementBattleRefusal`

**Emplacement :** lignes 6–15 avant saisie — **supprimer** la ligne `NoEntryBorder,` :

```csharp
public enum EngagementBattleRefusal
{
    None,
    MissingSide,
    BattlefieldTooShallow,
    ParticipantWithoutSide,
    LegacyResources,
    NoCompanies,
}
```

---

## 5. `src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementBattleBuilder.cs`

### 5a — Retirer la branche `NoEntryBorder` du `switch` dans `TryBuild`

**Emplacement :** lignes 59–65 avant saisie — **supprimer** `DeploymentZoneRefusal.NoEntryBorder => EngagementBattleRefusal.NoEntryBorder,` :

```csharp
            refusal = zoneRefusal switch
            {
                DeploymentZoneRefusal.MissingSide => EngagementBattleRefusal.MissingSide,
                DeploymentZoneRefusal.BattlefieldTooShallow => EngagementBattleRefusal.BattlefieldTooShallow,
                DeploymentZoneRefusal.ParticipantWithoutSide => EngagementBattleRefusal.ParticipantWithoutSide,
                _ => throw new InvalidOperationException($"Unexpected zone refusal: {zoneRefusal}."),
            };
```

---

## 6. `src/WoF.Simulation/Military/Combat/EngagementSystem.cs`

### 6a — Filtrage bilatéral à l’ouverture dans `DetectProvinceEngagements`

**Emplacement :** lignes 250–256 avant saisie (juste avant `DetermineProvinceBattleRoles`) :

```csharp
            if (involved.Count < 2)
                continue;

            involved = SelectBilateralParticipants(
                province,
                involved,
                arrivalSet
            );

            if (involved.Count < 2)
                continue;

            var roles = DetermineProvinceBattleRoles(
                involved,
                arrivalSet
            );
```

### 6b — Garde bilatérale en mode Legacy dans `TryAdmitReinforcement`

**Emplacement :** lignes 383–388 avant saisie (branche `!_activeTacticalBattles.ContainsKey(engagement)`) :

```csharp
        if (!_activeTacticalBattles.ContainsKey(engagement))
        {
            if (IsHostileToBothActiveSides(engagement, candidate))
                return;

            SynchronizeReinforcementAtContact(engagement, candidate);
            engagement.AddParticipant(candidate, currentHour, role);
            return;
        }
```

### 6c — Ajouter `IsHostileToBothActiveSides` et `SelectBilateralParticipants`

**Emplacement :** juste après `HasHostileParticipant` (ligne 461 avant saisie) :

```csharp
    private bool IsHostileToBothActiveSides(Engagement engagement, Division candidate)
    {
        var hostileActive = engagement.Participants
            .Where(participant =>
                !participant.IsBroken
                && ReferenceEquals(participant.CurrentEngagement, engagement)
                && AreHostile(candidate, participant))
            .ToArray();

        for (int i = 0; i < hostileActive.Length; i++)
        {
            for (int j = i + 1; j < hostileActive.Length; j++)
            {
                if (AreHostile(hostileActive[i], hostileActive[j]))
                    return true;
            }
        }

        return false;
    }

    private List<Division> SelectBilateralParticipants(
        Province province,
        List<Division> involved,
        IReadOnlySet<Division> arrivals)
    {
        Country? seedA = null;
        Country? seedB = null;

        // 1. Si un affrontement arrivée vs unité stationnaire existe, ouvrir sur cette paire
        //    dans un ordre déterministe (contrôleur de province prioritaire en défense, puis Country.Id).
        var arrivingCountries = involved
            .Where(d => arrivals.Contains(d) && d.Country is not null)
            .Select(d => d.Country!)
            .DistinctBy(c => c.Id)
            .OrderBy(c => c.Id)
            .ToArray();

        int? controllerId = province.Controller?.Id;
        var stationaryCountries = involved
            .Where(d => !arrivals.Contains(d) && d.Country is not null)
            .Select(d => d.Country!)
            .DistinctBy(c => c.Id)
            .OrderBy(c => c.Id == controllerId ? 0 : 1)
            .ThenBy(c => c.Id)
            .ToArray();

        foreach (var stationary in stationaryCountries)
        {
            var hostileArriving = arrivingCountries.FirstOrDefault(
                arriving => _diplomacy.AreAtWar(arriving, stationary));

            if (hostileArriving is not null)
            {
                seedA = hostileArriving;
                seedB = stationary;
                break;
            }
        }

        // 2. Sinon (guerre sur place ou arrivées simultanées), ouvrir sur le contrôleur
        //    s'il participe avec un ennemi présent, sinon sur la plus petite paire d'identifiants.
        var allCountries = involved
            .Where(d => d.Country is not null)
            .Select(d => d.Country!)
            .DistinctBy(c => c.Id)
            .OrderBy(c => c.Id)
            .ToArray();

        if (seedA is null || seedB is null)
        {
            var orderedSeeds = allCountries
                .OrderBy(c => c.Id == controllerId ? 0 : 1)
                .ThenBy(c => c.Id)
                .ToArray();

            foreach (var first in orderedSeeds)
            {
                var enemy = allCountries.FirstOrDefault(
                    other => other.Id != first.Id && _diplomacy.AreAtWar(first, other));

                if (enemy is not null)
                {
                    seedA = first;
                    seedB = enemy;
                    break;
                }
            }
        }

        if (seedA is null || seedB is null)
            return new List<Division>();

        // 3. Agréger deux coalitions bipartites sans hostilité interne :
        //    un tiers en guerre contre les deux camps (guerre triangulaire) ou contre aucun
        //    reste hors de cet engagement et attendra son tour.
        var sideA = new List<Country> { seedA };
        var sideB = new List<Country> { seedB };

        foreach (var country in allCountries)
        {
            if (country.Id == seedA.Id || country.Id == seedB.Id)
                continue;

            bool hostileToAnyA = sideA.Any(a => _diplomacy.AreAtWar(country, a));
            bool hostileToAllA = sideA.All(a => _diplomacy.AreAtWar(country, a));
            bool hostileToAnyB = sideB.Any(b => _diplomacy.AreAtWar(country, b));
            bool hostileToAllB = sideB.All(b => _diplomacy.AreAtWar(country, b));

            if (!hostileToAnyA && hostileToAllB)
                sideA.Add(country);
            else if (!hostileToAnyB && hostileToAllA)
                sideB.Add(country);
        }

        var selectedIds = new HashSet<int>(sideA.Select(c => c.Id).Concat(sideB.Select(c => c.Id)));
        return involved
            .Where(division => division.Country is not null && selectedIds.Contains(division.Country.Id))
            .ToList();
    }
```

---

## 7. `src/WoF.Simulation/Core/SimulationEngine.cs`

### 7a — Garde de bataille active dans `ResolveProvinceControl`

**Emplacement :** dans `ResolveProvinceControl`, juste après `Province province = division.CurrentProvince;` (ligne 351 avant saisie) :

```csharp
        Province province =
            division.CurrentProvince;

        if (Engagements.TryGetActiveBattlefieldEngagement(province, out _))
            return;

        Country? controller =
            province.Controller;
```

---

## 8. `tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/EngagementDeploymentZonesTests.cs`

### 8a — Migrer `EntryBorderWithoutGrandSectorOnTheGridIsIgnoredThenRefused`

**Emplacement :** lignes 283–305 avant saisie — **remplacer** toute la méthode par :

```csharp
    [Fact]
    public void EntryBorderWithoutGrandSectorOnTheGridFallsBackToKnownNeighbor()
    {
        // P touche E et C, mais sa grille ne connaît que le bord de E.
        var p = new Province(1, "P", TerrainType.Plains, Blue);
        var e = new Province(2, "E");
        var c = new Province(3, "C");
        p.ConnectTo(e);
        p.ConnectTo(c);
        var grid = ProvinceTerrainGenerator.Generate(new ProvinceTerrainDescriptor(p.Id, Seed,
            TerrainType.Plains, new[] { new ProvinceNeighborBorder(e.Id, 90, 1) }));
        var field = new ProvinceBattlefieldGrid(p, grid, GrandSectorPartition.Build(grid));
        Assert.Empty(grid.GetBorderCells(c.Id));

        var rc = Arrive(c, p, "RC");
        var onlyC = Provincial(p, rc);
        var fallback = Compute(field, onlyC);
        Assert.Equal(new[] { e }, fallback.EntryProvinces);
        Assert.Same(e, fallback.GetEntryProvince(rc));

        var both = Compute(field, Provincial(p, Arrive(c, p, "RC"), Arrive(e, p, "RE")));
        Assert.Equal(new[] { e }, both.EntryProvinces);
        Assert.Equal(2, both.EnteringDivisions.Count);
    }
```

### 8b — Migrer la fin de `DivisionPlacedAtScenarioStartEntersByTheFirstNeighbourItsCountryControls` et ajouter le test insulaire

**Emplacement :** lignes 398–404 avant saisie — **remplacer** le bloc `// Sans voisine contrôlée par son pays, aucun bord : refus.` jusqu’à l’accolade fermante de la méthode par :

```csharp
        // Sans voisine contrôlée par son pays (poche encerclée) : repli niveau 1 sur la première
        // voisine réelle de la grille par identifiant croissant, indépendamment de l'ordre d'ajout.
        var q = new Province(10, "Q", TerrainType.Plains, Blue);
        var high = new Province(20, "High", TerrainType.Plains, Blue);
        var low = new Province(12, "Low", TerrainType.Plains, Blue);
        q.ConnectTo(high);
        q.ConnectTo(low);
        var encircledGrid = ProvinceTerrainGenerator.Generate(new ProvinceTerrainDescriptor(q.Id, Seed,
            TerrainType.Plains,
            new[]
            {
                new ProvinceNeighborBorder(high.Id, 90, 1),
                new ProvinceNeighborBorder(low.Id, 270, 2),
            }));
        var encircledField = new ProvinceBattlefieldGrid(q, encircledGrid, GrandSectorPartition.Build(encircledGrid));
        var encircledRed = new Division("R", q, 100, 100, country: Red);
        var encircledBlue = new Division("B", q, 100, 100, country: Blue);
        var alone = Detected(new[] { encircledRed, encircledBlue }, Array.Empty<Division>(), (Red, Blue));

        var encircledZones = Compute(encircledField, alone);
        Assert.Equal(new[] { low }, encircledZones.EntryProvinces);
        Assert.Same(low, encircledZones.GetEntryProvince(encircledRed));
        Assert.Equal(270, encircledZones.EntryBearings[0]);
    }

    [Fact]
    public void IsolatedIslandWithoutNeighborsUsesDeterministicFrameBoundaryEntry()
    {
        // Repli niveau 2 : province insulaire sans aucune voisine déclarée sur la grille.
        var island = new Province(30, "Ile", TerrainType.Plains, Blue);
        var grid = ProvinceTerrainGenerator.Generate(new ProvinceTerrainDescriptor(
            island.Id, Seed, TerrainType.Plains, Array.Empty<ProvinceNeighborBorder>()));
        var field = new ProvinceBattlefieldGrid(island, grid, GrandSectorPartition.Build(grid));

        static Division WithBattalion(string name, Province province, Country country)
        {
            var division = new Division(name, province, 100, 100, country: country);
            var battalion = new Battalion(1, $"{name}-B1", BattalionType.Infantry);
            battalion.AddCompany(new Company(1, $"{name}-C1", CompanyType.Infantry));
            battalion.AddCompany(new Company(2, $"{name}-C2", CompanyType.Infantry));
            division.AddBattalion(battalion);
            return division;
        }

        EngagementDeploymentZones RunAt(long hour)
        {
            var red = WithBattalion("R", island, Red);
            var blue = WithBattalion("B", island, Blue);
            var battle = new Engagement(1, hour, island);
            battle.AddParticipant(red, hour);
            battle.AddParticipant(blue, hour);
            var zones = Compute(field, battle);
            Assert.Equal(new[] { island }, zones.EntryProvinces);
            Assert.Same(island, zones.GetEntryProvince(red));
            Assert.Single(zones.EntryBearings);
            Assert.InRange(zones.EntryBearings[0], 0, 359);

            // Le plan et le placement des compagnies consomment les relèvements calculés sans voisinage.
            var plan = EngagementDeploymentPlan.Compute(zones, battle);
            var placement = EngagementCompanyPlacement.Compute(plan);
            Assert.Equal(4, placement.Companies.Count);
            Assert.All(plan.Battalions, assignment => Assert.Same(island, assignment.Entry));
            return zones;
        }

        var first = RunAt(hour: 7);
        var second = RunAt(hour: 7);
        Assert.Equal(first.EntryBearings[0], second.EntryBearings[0]);
        Assert.Equal(first.EnteringRearSectorIds, second.EnteringRearSectorIds);
        Assert.Equal(first.FacingRearSectorIds, second.FacingRearSectorIds);

        // Le tirage dépend de l'heure de début (pas une constante fixe).
        var distinctBearings = Enumerable.Range(0, 12)
            .Select(h => RunAt(h).EntryBearings[0])
            .Distinct()
            .ToArray();
        Assert.True(distinctBearings.Length > 1);
    }
```

---

## 9. `tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/EngagementBattlePreparationTests.cs`

### 9a — Ajouter les directives `using` en tête de fichier

**Emplacement :** ligne 1 avant saisie :

```csharp
using WoF.Simulation.Core;
using WoF.Simulation.Diplomacy;
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat;
```

### 9b — Retirer `NoEntryBorder` de `EachRefusalLeavesNoPreparationAndPreservesTheInputs`

**Emplacement :** supprimer `[InlineData(EngagementBattleRefusal.NoEntryBorder)]` (ligne 78 avant saisie) ainsi que les trois lignes du `case EngagementBattleRefusal.NoEntryBorder:` (lignes 99–101 avant saisie).

### 9c — Ajouter les trois nouveaux tests en fin de classe

**Emplacement :** juste avant l’accolade fermante finale `}` (ligne 156 avant saisie) :

```csharp
    [Fact]
    public void EncircledProvinceAndIsolatedIslandPrepareAndBuildTactically()
    {
        // 1. Poche encerclée (aucune voisine contrôlée par le camp entrant) : la préparation réussit.
        var encircled = new EngagementBattleTestScenario();
        encircled.Border.ChangeController(encircled.Blue);

        Assert.True(EngagementBattleBuilder.TryBuild(
            encircled.Field, encircled.Battle, out var encircledReady, out var encircledRefusal, encircled.Diplomacy));
        Assert.Equal(EngagementBattleRefusal.None, encircledRefusal);
        var encircledBuilt = EngagementBattleBuilder.BuildPrepared(encircledReady!);
        Assert.Equal(8, encircledBuilt.Battle.Deployments.Count);

        // 2. Province insulaire sans voisinage déclaré : la préparation et la construction réussissent.
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var island = new Province(40, "Ile", TerrainType.Plains, blue);
        var catalog = new ProvinceTerrainCatalog(20261125);
        catalog.SetBorders(island, Array.Empty<ProvinceNeighborBorder>());
        var cache = new ProvinceBattlefieldGridCache(catalog);
        var diplomacy = new DiplomacySystem();
        diplomacy.DeclareWar(red, blue);
        var system = new EngagementSystem(diplomacy);
        var dRed = EngagementBattleTestScenario.Formation(island, red);
        var dBlue = EngagementBattleTestScenario.Formation(island, blue);
        system.DetectProvinceEngagements(new[] { dRed, dBlue }, currentHour: 1);
        var battle = Assert.Single(system.ActiveEngagements);
        var field = cache.GetOrGenerate(battle);

        Assert.True(EngagementBattleBuilder.TryBuild(field, battle, out var islandReady, out var islandRefusal, diplomacy));
        Assert.Equal(EngagementBattleRefusal.None, islandRefusal);
        var islandBuilt = EngagementBattleBuilder.BuildPrepared(islandReady!);
        Assert.Equal(8, islandBuilt.Battle.Deployments.Count);
    }

    [Fact]
    public void TriangularWarOpensBilateralBattleAndProtectsProvinceControl()
    {
        // 1. Guerre sur place à trois (A vs B vs C) : ouverture bilatérale déterministe,
        //    indépendante de l'ordre des divisions, préparable sans ParticipantWithoutSide.
        static (int[] Countries, EngagementBattleRefusal Refusal) OpenOnSite(bool reverseOrder)
        {
            var red = new Country(1, "Rouge");
            var green = new Country(2, "Vert");
            var blue = new Country(3, "Bleu");
            var p = new Province(1, "P", TerrainType.Plains, blue);
            var border = new Province(2, "E", TerrainType.Plains, red);
            p.ConnectTo(border);
            var catalog = new ProvinceTerrainCatalog(20261125);
            catalog.SetBorders(p, new[] { new ProvinceNeighborBorder(border.Id, 90, 1) });
            catalog.SetBorders(border, new[] { new ProvinceNeighborBorder(p.Id, 270, 1) });
            var cache = new ProvinceBattlefieldGridCache(catalog);

            var diplomacy = new DiplomacySystem();
            diplomacy.DeclareWar(red, blue);
            diplomacy.DeclareWar(red, green);
            diplomacy.DeclareWar(blue, green);
            var system = new EngagementSystem(diplomacy);

            var dRed = EngagementBattleTestScenario.Formation(p, red);
            var dBlue = EngagementBattleTestScenario.Formation(p, blue);
            var dGreen = EngagementBattleTestScenario.Formation(p, green);
            var order = reverseOrder ? new[] { dGreen, dRed, dBlue } : new[] { dBlue, dRed, dGreen };

            system.DetectProvinceEngagements(order, currentHour: 1);
            var battle = Assert.Single(system.ActiveEngagements);
            Assert.False(dGreen.IsEngaged);
            EngagementBattleBuilder.TryBuild(cache.GetOrGenerate(battle), battle, out _, out var refusal, diplomacy);
            return (battle.Participants.Select(d => d.Country!.Id).OrderBy(id => id).ToArray(), refusal);
        }

        var normal = OpenOnSite(reverseOrder: false);
        var reversed = OpenOnSite(reverseOrder: true);
        Assert.Equal(new[] { 1, 3 }, normal.Countries);
        Assert.Equal(normal.Countries, reversed.Countries);
        Assert.Equal(EngagementBattleRefusal.None, normal.Refusal);

        // 2. Arrivées simultanées triangulaires dans SimulationEngine :
        //    Bleu stationné, Vert (en premier dans _divisions) et Rouge arrivent ensemble.
        //    Rouge (Id 1) ouvre contre Bleu (Id 2), Vert reste libre sans voler le contrôle de P.
        var engine = new SimulationEngine();
        var cRed = new Country(1, "Rouge");
        var cBlue = new Country(2, "Bleu");
        var cGreen = new Country(3, "Vert");
        engine.DeclareWar(cRed, cBlue);
        engine.DeclareWar(cRed, cGreen);
        engine.DeclareWar(cBlue, cGreen);

        var prov = new Province(1, "Champ", TerrainType.Plains, cBlue);
        var east = new Province(2, "Est", TerrainType.Plains, cRed);
        var west = new Province(3, "Ouest", TerrainType.Plains, cGreen);
        prov.ConnectTo(east);
        prov.ConnectTo(west);

        var divGreen = EngagementBattleTestScenario.Formation(west, cGreen);
        var divRed = EngagementBattleTestScenario.Formation(east, cRed);
        var divBlue = EngagementBattleTestScenario.Formation(prov, cBlue);
        engine.AddDivision(divGreen);
        engine.AddDivision(divRed);
        engine.AddDivision(divBlue);

        var march = new MovementPlan(DurationHours: 1, FuelPerHour: 0);
        Assert.True(divGreen.TryStartMovement(prov, march));
        Assert.True(divRed.TryStartMovement(prov, march));

        engine.Tick();

        var active = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(new[] { divRed, divBlue }.OrderBy(d => d.Country!.Id),
            active.Participants.OrderBy(d => d.Country!.Id));
        Assert.Equal(EngagementRole.Attacker, active.GetRole(divRed));
        Assert.Equal(EngagementRole.Defender, active.GetRole(divBlue));
        Assert.False(divGreen.IsEngaged);
        Assert.Same(prov, divGreen.CurrentProvince);
        Assert.Same(cBlue, prov.Controller);

        // 3. Un allié compatible (Jaune, en paix avec Rouge et en guerre contre Bleu) rejoint la coalition.
        var cYellow = new Country(4, "Jaune");
        var allyDiplomacy = new DiplomacySystem();
        allyDiplomacy.DeclareWar(cRed, cBlue);
        allyDiplomacy.DeclareWar(cYellow, cBlue);
        allyDiplomacy.DeclareWar(cGreen, cRed);
        allyDiplomacy.DeclareWar(cGreen, cBlue);
        allyDiplomacy.DeclareWar(cGreen, cYellow);
        var allySystem = new EngagementSystem(allyDiplomacy);
        var allyProv = new Province(10, "Coalition", TerrainType.Plains, cBlue);
        var allyBorder = new Province(11, "Bord", TerrainType.Plains, cRed);
        allyProv.ConnectTo(allyBorder);
        var allyCatalog = new ProvinceTerrainCatalog(20261125);
        allyCatalog.SetBorders(allyProv, new[] { new ProvinceNeighborBorder(allyBorder.Id, 90, 1) });
        allyCatalog.SetBorders(allyBorder, new[] { new ProvinceNeighborBorder(allyProv.Id, 270, 1) });
        var allyCache = new ProvinceBattlefieldGridCache(allyCatalog);

        var aRed = EngagementBattleTestScenario.Formation(allyProv, cRed);
        var aBlue = EngagementBattleTestScenario.Formation(allyProv, cBlue);
        var aYellow = EngagementBattleTestScenario.Formation(allyProv, cYellow);
        var aGreen = EngagementBattleTestScenario.Formation(allyProv, cGreen);
        allySystem.DetectProvinceEngagements(new[] { aGreen, aYellow, aRed, aBlue }, currentHour: 1);

        var allyBattle = Assert.Single(allySystem.ActiveEngagements);
        Assert.Equal(new[] { 1, 2, 4 }, allyBattle.Participants.Select(d => d.Country!.Id).OrderBy(id => id).ToArray());
        Assert.False(aGreen.IsEngaged);
        Assert.True(EngagementBattleBuilder.TryBuild(
            allyCache.GetOrGenerate(allyBattle), allyBattle, out _, out var allyRefusal, allyDiplomacy));
        Assert.Equal(EngagementBattleRefusal.None, allyRefusal);
    }

    [Fact]
    public void LegacyTriangularReinforcementIsExcludedWithoutStealingProvinceAndOpensNextBattle()
    {
        // Bataille Legacy déjà active dans P (Rouge vs Bleu) : Vert (en guerre avec les deux) arrive en renfort.
        var engine = new SimulationEngine();
        var red = new Country(1, "Rouge");
        var blue = new Country(2, "Bleu");
        var green = new Country(3, "Vert");
        engine.DeclareWar(red, blue);
        engine.DeclareWar(red, green);
        engine.DeclareWar(blue, green);

        var p = new Province(1, "P", TerrainType.Plains, blue);
        var west = new Province(2, "W", TerrainType.Plains, green);
        p.ConnectTo(west);

        var dRed = new Division("Red", p, 100, 100, country: red);
        var dBlue = new Division("Blue", p, 100, 100, country: blue);
        var dGreen = new Division("Green", west, 100, 100, country: green);
        engine.AddDivision(dRed);
        engine.AddDivision(dBlue);
        engine.AddDivision(dGreen);

        // Heure 1 : ouverture de la bataille Legacy Rouge vs Bleu.
        engine.Tick();
        var initial = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.Equal(EngagementCombatMode.LegacyOperational, engine.Engagements.GetCombatMode(initial));
        Assert.Equal(2, initial.Participants.Count);

        // Vert marche vers P pendant la bataille active.
        Assert.True(dGreen.TryStartMovement(p, new MovementPlan(DurationHours: 1, FuelPerHour: 0)));
        engine.Tick();

        // Vert n'entre pas dans l'engagement bilatéral et ne vole pas le contrôle de P.
        Assert.True(initial.IsActive);
        Assert.False(dGreen.IsEngaged);
        Assert.Same(p, dGreen.CurrentProvince);
        Assert.DoesNotContain(dGreen, initial.Participants);
        Assert.Same(blue, p.Controller);

        // Une fois la bataille terminée (Bleu rompu), Vert ouvre immédiatement la bataille suivante contre Rouge.
        dBlue.LoseOrganization(100);
        engine.Tick();

        Assert.False(initial.IsActive);
        var followUp = Assert.Single(engine.Engagements.ActiveEngagements);
        Assert.NotSame(initial, followUp);
        Assert.Equal(new[] { 1, 3 }, followUp.Participants.Select(d => d.Country!.Id).OrderBy(id => id).ToArray());
    }
```

---

## 10. Entrée à saisir dans `Journaux_Dev.md`

À ajouter en fin de `Journaux_Dev.md` (laisser `# COMMIT #` vide ; le hash sera reporté à l’itération suivante) :

```markdown
# COMMIT #
**Question n° 1 (sous-lot Q1a : 2A + 3A) — Repli d’entrée sans `NoEntryBorder` et ouverture bilatérale en guerre triangulaire**

Avant le raccordement automatique des batailles tactiques dans `SimulationEngine.Tick()` (3e.5a) et le retrait de Legacy, deux refus de préparation pouvaient encore survenir dans un scénario hiérarchique valide : `NoEntryBorder` (poche encerclée sans voisine amie ou province insulaire sans voisinage) et `ParticipantWithoutSide` à l’ouverture d’une guerre triangulaire (`A` vs `B` vs `C` sur une même province). Ce sous-lot supprime `NoEntryBorder` par un repli déterministe à deux niveaux et garantit des engagements provinciaux bilatéraux tout en protégeant le contrôle de la province pendant les combats.

### Règle et modifications

- **Repli d’entrée déterministe à deux niveaux et suppression de `NoEntryBorder` ([EngagementDeploymentZones.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementDeploymentZones.cs), [EngagementDeploymentPlan.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementDeploymentPlan.cs), [EngagementCompanyPlacement.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementCompanyPlacement.cs), [EngagementBattlePreparation.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementBattlePreparation.cs), [EngagementBattleBuilder.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementBattleBuilder.cs)).** Dans `EngagementDeploymentZones.TryCompute`, lorsqu’une division entrante n’a ni provenance utilisable ni voisine contrôlée par son pays, le repli niveau 1 retient la première voisine réelle connue de la grille par `Province.Id` croissant (même ennemie ou neutre). Si la province est insulaire sans aucune voisine déclarée sur la grille, le repli niveau 2 tire de façon déterministe un relèvement `fallbackBearing = DeterministicRandom.Hash(ProvinceSeed, EntryDrawDomain, StartHour) % 360UL`, retient l’arc de cases du bord du cadre dans `±EntryHalfAngleDegrees` (avec repli sur tout le bord du cadre), puis associe `BattlefieldProvince` dans `EntryProvinces` et `entryByDivision` et `fallbackBearing` dans `EntryBearings`. `EngagementDeploymentPlan.Builder` consomme désormais `zones.EntryBearings` et `EngagementCompanyPlacement.Compute` passe par `zones.GetEntryBearing(first.Entry)`, ce qui permet à la chaîne complète (`TryCompute` → `EngagementDeploymentPlan` → `EngagementCompanyPlacement` → `EngagementBattleBuilder.TryBuild` / `BuildPrepared`) de réussir sur une île sans voisinage. `DeploymentZoneRefusal.NoEntryBorder`, `EngagementBattleRefusal.NoEntryBorder` et la branche correspondante dans `EngagementBattleBuilder.TryBuild` sont supprimés.
- **Ouverture bilatérale et protection des renforts triangulaires ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** Dans `DetectProvinceEngagements`, `SelectBilateralParticipants` sélectionne de manière déterministe deux graines hostiles (affrontement arrivée vs stationnaire dans l’ordre contrôleur puis `Country.Id`, sinon contrôleur ou plus petit `Country.Id` avec son premier ennemi par `Country.Id` croissant) puis agrège deux coalitions bipartites sans hostilité interne (un pays rejoint un camp seulement s’il est en paix avec tous ses membres et en guerre contre tous ceux du camp adverse). Un tiers en guerre contre les deux camps ou contre aucun reste libre au lieu de provoquer `ParticipantWithoutSide`, tandis que les alliés compatibles rejoignent leur camp. En mode Legacy (`TryAdmitReinforcement` hors `_activeTacticalBattles`), `IsHostileToBothActiveSides` exclut de même tout renfort hostile à deux participants actifs mutuellement ennemis ; une fois la bataille terminée, le tiers ouvre automatiquement l’engagement suivant contre le survivant.
- **Protection du contrôle provincial en cours de bataille ([SimulationEngine.cs](src/WoF.Simulation/Core/SimulationEngine.cs)).** `ResolveProvinceControl` vérifie désormais `Engagements.TryGetActiveBattlefieldEngagement(province, out _)` et refuse toute capture hors combat tant qu’une bataille occupe la province, empêchant une division tierce non engagée de s’approprier `Province.Controller` pendant un combat actif.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `EntryBorderWithoutGrandSectorOnTheGridFallsBackToKnownNeighbor` (migré) | Vérifier qu’une provenance absente de la grille bascule sur la voisine connue par le repli niveau 1 au lieu de renvoyer `NoEntryBorder`. |
| `DivisionPlacedAtScenarioStartEntersByTheFirstNeighbourItsCountryControls` (migré) | Conserver la priorité aux voisines amies et prouver qu’en poche encerclée sans voisine amie le repli niveau 1 choisit la plus petite `Province.Id` indépendamment de l’ordre d’ajout. |
| `IsolatedIslandWithoutNeighborsUsesDeterministicFrameBoundaryEntry` | Prouver que le repli niveau 2 sur province insulaire sans voisinage est déterministe, varie selon `StartHour`, renseigne `EntryProvinces`/`GetEntryProvince`/`EntryBearings` et traverse `EngagementDeploymentPlan` et `EngagementCompanyPlacement`. |
| `EncircledProvinceAndIsolatedIslandPrepareAndBuildTactically` | Vérifier de bout en bout que `EngagementBattleBuilder.TryBuild` et `BuildPrepared` déploient les compagnies sans refus en poche encerclée et sur province insulaire. |
| `TriangularWarOpensBilateralBattleAndProtectsProvinceControl` | Prouver l’ouverture bilatérale déterministe (sur place avec priorité au contrôleur et en arrivées simultanées indépendamment de l’ordre des divisions), l’intégration d’un allié compatible, l’absence de `ParticipantWithoutSide` et la protection de `Province.Controller` face à un tiers arrivé libre. |
| `LegacyTriangularReinforcementIsExcludedWithoutStealingProvinceAndOpensNextBattle` | Vérifier qu’un tiers triangulaire arrivant pendant une bataille Legacy est exclu sans voler `Province.Controller`, puis ouvre automatiquement la bataille suivante contre le survivant après clôture. |
```

---

## Preuves avant saisie (copie isolée de `2d871c7`)

Environnement : Debian WSL, SDK `10.0.401` ([global.json](../global.json)), configuration `Release`, cache NuGet hors ligne (`--source "$HOME/.nuget/packages" -p:NuGetAudit=false`).

- **Build Release :** `dotnet build PrototypeWoF.slnx -c Release` → **0 avertissement, 0 erreur**.
- **Tests ciblés :** `EngagementDeploymentZonesTests` + `EngagementBattlePreparationTests` → **32 / 32 réussis** (`0` échec, `0` ignoré).
- **Suite complète :** `dotnet test PrototypeWoF.slnx -c Release --no-build` → **1 252 / 1 252 réussis** (`0` échec, `0` ignoré, durée 28 s).
- **Mutations jetables (14 / 14 détectées, 0 survivante, 0 échec de compilation) :**
  - `M01` Désactiver le repli niveau 1 (`EngagementDeploymentZones.cs`) → **DÉTECTÉE**.
  - `M02` Retirer `.OrderBy(n => n.Id)` dans le repli niveau 1 (`EngagementDeploymentZones.cs`) → **DÉTECTÉE**.
  - `M03` Désactiver le repli niveau 2 insulaire (`EngagementDeploymentZones.cs`) → **DÉTECTÉE**.
  - `M04` Fixer `fallbackBearing = 0` dans le repli niveau 2 (`EngagementDeploymentZones.cs`) → **DÉTECTÉE**.
  - `M05` Omettre `entryByDivision` dans le repli niveau 2 (`EngagementDeploymentZones.cs`) → **DÉTECTÉE**.
  - `M06` Revenir à `Descriptor.Neighbors.First(...)` dans `EngagementDeploymentPlan.cs` → **DÉTECTÉE**.
  - `M07` Revenir à `Descriptor.Neighbors.First(...)` dans `EngagementCompanyPlacement.cs` → **DÉTECTÉE**.
  - `M08` Court-circuiter `SelectBilateralParticipants` dans `DetectProvinceEngagements` (`EngagementSystem.cs`) → **DÉTECTÉE**.
  - `M09` Inverser l’ordre des pays arrivants dans `SelectBilateralParticipants` (`EngagementSystem.cs`) → **DÉTECTÉE**.
  - `M10` Ignorer la priorité au contrôleur de province pour les graines sur place (`EngagementSystem.cs`) → **DÉTECTÉE**.
  - `M11` Empêcher l’agrégation d’alliés compatibles dans `SelectBilateralParticipants` (`EngagementSystem.cs`) → **DÉTECTÉE**.
  - `M12` Accepter un tiers hostile aux deux camps dans `SelectBilateralParticipants` (`EngagementSystem.cs`) → **DÉTECTÉE**.
  - `M13` Retirer la garde `IsHostileToBothActiveSides` en mode Legacy dans `TryAdmitReinforcement` (`EngagementSystem.cs`) → **DÉTECTÉE**.
  - `M14` Retirer la garde `TryGetActiveBattlefieldEngagement` dans `SimulationEngine.ResolveProvinceControl` → **DÉTECTÉE**.
- **Après restauration des 14 mutations :** build Release **0 avertissement, 0 erreur** ; **1 252 / 1 252 tests** réussis.

### Non vérifié dans Q1a

- Dissolution des divisions hiérarchiques à effectif nul (`NoCompanies` / arbitrage `1B`, reporté au sous-lot **Q1b**).
- Refus défensifs maintenus hors fonctionnement normal (`MissingSide`, `BattlefieldTooShallow`, `LegacyResources`, `ParticipantWithoutSide` sur construction manuelle d’un `Engagement`).
- Raccordement automatique des batailles tactiques dans `SimulationEngine.Tick()` (**3e.5a**).
- Rendu graphique natif Windows / Avalonia.
