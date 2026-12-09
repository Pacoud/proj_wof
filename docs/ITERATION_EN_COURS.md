# WoF — Rattachement des régiments

**Base de saisie** · `1aa5be72c166e32c0cc80f49cf079310f468e3cd`. Voir la [Reprise](ETAT_PROJET.md).

Le lot rend constructible la chaîne **Division → Régiment → Bataillon → Compagnie**. On ajoute les bataillons au régiment avant de le rattacher à la division. Le rattachement fixe sa liste de bataillons. Une division peut aussi recevoir des bataillons directs avec l’API utilisée par les scénarios existants.

**Repère historique.** Le régiment d’infanterie américain décrit dans la table du 26 février 1944 compte **trois bataillons d’infanterie**. Le test de référence construit ce trio. Dans WoF, le scénario définit le nombre de bataillons. `Division.AddRegiment` exige que le régiment ait au moins un bataillon avant son rattachement. L’organisation des unités propres au régiment relève d’un lot séparé. [War Department, T/O&E 7-11 du 26 février 1944, p. 1](https://www.militaryresearch.org/7-11%2026Feb44.pdf#page=1)

Le créateur a approuvé l’exception de sept fichiers. Les trois sources, le test et le journal sont à saisir ci-dessous. Le guide et la Reprise sont déjà mis à jour. Les numéros de ligne se rapportent à la base de saisie. Dans chaque fichier, suivre les blocs de bas en haut.

## 1. Régiment

Créer `src/WoF.Simulation/Military/Organization/Regiment.cs` avec le contenu suivant. La collection expose les mêmes bataillons avant et après le rattachement.

```csharp
namespace WoF.Simulation.Military.Organization;

public sealed class Regiment
{
    private readonly List<Battalion> _battalions = new();

    public int Id { get; }
    public string Name { get; }
    public Division? ParentDivision { get; private set; }
    public IReadOnlyList<Battalion> Battalions { get; }

    public Regiment(int id, string name)
    {
        if (id <= 0)
            throw new ArgumentOutOfRangeException(nameof(id));

        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Regiment name cannot be empty.", nameof(name));

        Id = id;
        Name = name;
        Battalions = _battalions.AsReadOnly();
    }

    public void AddBattalion(Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);

        // Le rattachement fixe l'ordre et la composition du régiment.
        if (ParentDivision is not null)
            throw new InvalidOperationException("Cannot add battalions to an attached regiment.");

        if (_battalions.Any(existing => existing.Id == battalion.Id))
            throw new InvalidOperationException("Battalion ID already exists in this regiment.");

        battalion.AttachTo(this);
        _battalions.Add(battalion);
    }

    // Division.AddRegiment valide tout le lot avant cet appel.
    internal void AttachTo(Division division) => ParentDivision = division;
}
```

## 2. Parents du bataillon

`src/WoF.Simulation/Military/Organization/Battalion.cs`

Les deux méthodes de rattachement partagent le contrôle de parent unique. Un bataillon peut déjà appartenir à un régiment avant que celui-ci ait une division.

### Bloc 2.1 — lignes 73 à 84

À remplacer

```csharp
    internal void AttachTo(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);

        if (ParentDivision != null)
        {
            throw new InvalidOperationException(
                "Battalion already belongs to a division.");
        }

        ParentDivision = division;
    }
```

À saisir

```csharp
    internal void AttachTo(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        EnsureUnattached();
        _directParentDivision = division;
    }

    internal void AttachTo(Regiment regiment)
    {
        ArgumentNullException.ThrowIfNull(regiment);
        EnsureUnattached();
        ParentRegiment = regiment;
    }

    private void EnsureUnattached()
    {
        // Un régiment en assemblage compte déjà comme parent direct.
        if (_directParentDivision is not null || ParentRegiment is not null)
            throw new InvalidOperationException("Battalion already belongs to a formation.");
    }
```


### Bloc 2.2 — ligne 20

À remplacer

```csharp
    public Division? ParentDivision { get; private set; }
```

À saisir

```csharp
    private Division? _directParentDivision;

    public Regiment? ParentRegiment { get; private set; }

    public Division? ParentDivision => ParentRegiment?.ParentDivision ?? _directParentDivision;
```


## 3. Rattachement dans la division

`src/WoF.Simulation/Military/Division.cs`

Valider le régiment et les conflits avec les bataillons de la division avant de poser le premier lien. `Division.Battalions` reste la vue aplatie des mêmes objets. Le calcul des totaux et les index de pertes continuent à parcourir cette vue.

### Bloc 3.1 — insérer avant la méthode de la ligne 155

À remplacer

```csharp
    public bool TryStartMovement(
```

À saisir

```csharp
    public void AddRegiment(Regiment regiment)
    {
        ArgumentNullException.ThrowIfNull(regiment);

        if (ResourceMode == DivisionResourceMode.Hierarchical)
            throw new InvalidOperationException("Cannot alter an active hierarchical organization.");

        if (regiment.ParentDivision is not null)
            throw new InvalidOperationException("Regiment already belongs to a division.");

        if (regiment.Battalions.Count == 0)
            throw new InvalidOperationException("Regiment has no battalions.");

        if (_regiments.Any(existing => existing.Id == regiment.Id))
            throw new InvalidOperationException("Regiment ID already exists in this division.");

        // La liste propre au régiment garantit déjà l'unicité de ses identifiants.
        var existingBattalionIds = _battalions.Select(battalion => battalion.Id).ToHashSet();
        if (regiment.Battalions.Any(battalion => existingBattalionIds.Contains(battalion.Id)))
            throw new InvalidOperationException("Battalion ID already exists in this division.");

        regiment.AttachTo(this);
        _regiments.Add(regiment);
        _battalions.AddRange(regiment.Battalions);
    }

    public bool TryStartMovement(
```


### Bloc 3.2 — ligne 122

À remplacer

```csharp
        Battalions = _battalions.AsReadOnly();
```

À saisir

```csharp
        Battalions = _battalions.AsReadOnly();
        Regiments = _regiments.AsReadOnly();
```


### Bloc 3.3 — lignes 17 à 19

À remplacer

```csharp
    private readonly List<Battalion> _battalions = new();

    public IReadOnlyList<Battalion> Battalions { get; }
```

À saisir

```csharp
    private readonly List<Regiment> _regiments = new();

    // Vue aplatie de tous les bataillons, dans l'ordre de rattachement à la division.
    private readonly List<Battalion> _battalions = new();

    public IReadOnlyList<Regiment> Regiments { get; }
    public IReadOnlyList<Battalion> Battalions { get; }
```


## 4. Tests de hiérarchie

`tests/WoF.Simulation.Tests/Military/Organization/MilitaryHierarchyTests.cs`

### Bloc 4.1 — insérer avant le test de la ligne 130

À remplacer

```csharp
    [Fact]
    public void LargeHierarchy_CanBeConstructed()
```

À saisir

```csharp
    private static Battalion CreateBattalion(int id) =>
        new Battalion(id, $"Battalion {id}", BattalionType.Infantry);

    [Theory]
    [InlineData(0, "Infantry Regiment", typeof(ArgumentOutOfRangeException))]
    [InlineData(1, " ", typeof(ArgumentException))]
    public void RegimentRequiresPositiveIdAndNonblankName(int id, string name, Type expected)
    {
        Assert.Throws(expected, () => { _ = new Regiment(id, name); });
    }

    [Fact]
    public void DivisionProjectsThreeRegimentalBattalionsInAdditionOrder()
    {
        var division = CreateDivision();
        var battalionView = division.Battalions;
        var regimentView = division.Regiments;
        var directBefore = CreateBattalion(8);
        var directAfter = CreateBattalion(4);
        var third = CreateBattalion(3);
        var first = CreateBattalion(1);
        var second = CreateBattalion(2);
        var company = new Company(1, "A", CompanyType.Infantry);
        first.AddCompany(company);

        // Le régiment de référence américain de 1944 compte trois bataillons.
        // L'ordre choisi pour ce test permet de repérer un tri accidentel.
        var regiment = new Regiment(1, "Infantry Regiment");
        regiment.AddBattalion(third);
        regiment.AddBattalion(first);
        regiment.AddBattalion(second);
        Assert.Null(regiment.ParentDivision);
        Assert.Same(regiment, first.ParentRegiment);
        Assert.Null(first.ParentDivision);

        division.AddBattalion(directBefore);
        division.AddRegiment(regiment);
        division.AddBattalion(directAfter);

        Assert.False(regimentView is IList<Regiment> { IsReadOnly: false });
        Assert.False(regiment.Battalions is IList<Battalion> { IsReadOnly: false });
        Assert.Same(regiment, Assert.Single(regimentView));
        Assert.Same(division, regiment.ParentDivision);
        Assert.Collection(regiment.Battalions,
            battalion => Assert.Same(third, battalion),
            battalion => Assert.Same(first, battalion),
            battalion => Assert.Same(second, battalion));
        Assert.Collection(battalionView,
            battalion => Assert.Same(directBefore, battalion),
            battalion => Assert.Same(third, battalion),
            battalion => Assert.Same(first, battalion),
            battalion => Assert.Same(second, battalion),
            battalion => Assert.Same(directAfter, battalion));
        Assert.All(regiment.Battalions, battalion =>
        {
            Assert.Same(regiment, battalion.ParentRegiment);
            Assert.Same(division, battalion.ParentDivision);
        });
        Assert.Null(directBefore.ParentRegiment);
        Assert.Same(division, directBefore.ParentDivision);
        Assert.Same(first, company.ParentBattalion);
    }

    [Fact]
    public void PhysicalParentsAreExclusiveEvenBeforeDivisionAttachment()
    {
        var firstDivision = CreateDivision("First");
        var secondDivision = CreateDivision("Second");
        var firstRegiment = new Regiment(1, "First");
        var secondRegiment = new Regiment(2, "Second");
        var nested = CreateBattalion(1);
        var direct = CreateBattalion(2);
        firstRegiment.AddBattalion(nested);
        firstDivision.AddBattalion(direct);

        Assert.Throws<InvalidOperationException>(() => secondRegiment.AddBattalion(nested));
        Assert.Throws<InvalidOperationException>(() => firstDivision.AddBattalion(nested));
        Assert.Throws<InvalidOperationException>(() => secondRegiment.AddBattalion(direct));
        Assert.Empty(secondRegiment.Battalions);
        Assert.Same(direct, Assert.Single(firstDivision.Battalions));
        Assert.Same(firstRegiment, nested.ParentRegiment);
        Assert.Null(nested.ParentDivision);
        Assert.Null(direct.ParentRegiment);

        firstDivision.AddRegiment(firstRegiment);
        Assert.Throws<InvalidOperationException>(() => secondDivision.AddRegiment(firstRegiment));
        Assert.Same(firstDivision, firstRegiment.ParentDivision);
        Assert.Same(firstDivision, nested.ParentDivision);
        Assert.Empty(secondDivision.Regiments);
        Assert.Empty(secondDivision.Battalions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegimentAttachmentValidatesAllBattalionIdsBeforeMutation(bool existingIsRegimental)
    {
        var division = CreateDivision();
        var existing = CreateBattalion(1);
        if (existingIsRegimental)
        {
            var owner = new Regiment(1, "Existing");
            owner.AddBattalion(existing);
            division.AddRegiment(owner);
        }
        else
        {
            division.AddBattalion(existing);
        }

        // L'identifiant en conflit arrive après un bataillon admissible.
        var initialRegiments = division.Regiments.ToArray();
        var candidate = new Regiment(2, "Candidate");
        var first = CreateBattalion(2);
        var collision = CreateBattalion(1);
        candidate.AddBattalion(first);
        candidate.AddBattalion(collision);

        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(candidate));
        Assert.Equal(initialRegiments, division.Regiments.ToArray());
        Assert.Same(existing, Assert.Single(division.Battalions));
        Assert.Null(candidate.ParentDivision);
        Assert.All(candidate.Battalions, battalion =>
        {
            Assert.Same(candidate, battalion.ParentRegiment);
            Assert.Null(battalion.ParentDivision);
        });

        var addedAfterFailure = CreateBattalion(3);
        candidate.AddBattalion(addedAfterFailure);
        var other = CreateDivision("Other");
        other.AddRegiment(candidate);
        Assert.Same(other, collision.ParentDivision);
        Assert.Same(other, first.ParentDivision);
        Assert.Same(other, addedAfterFailure.ParentDivision);
    }

    [Fact]
    public void BattalionIdsAreUniqueWithinRegimentAndAcrossDivision()
    {
        var division = CreateDivision();
        var regiment = new Regiment(1, "Infantry Regiment");
        var existing = CreateBattalion(1);
        var duplicate = CreateBattalion(1);
        regiment.AddBattalion(existing);

        Assert.Throws<InvalidOperationException>(() => regiment.AddBattalion(duplicate));
        Assert.Same(existing, Assert.Single(regiment.Battalions));
        Assert.Null(duplicate.ParentRegiment);

        division.AddRegiment(regiment);
        Assert.Throws<InvalidOperationException>(() => division.AddBattalion(duplicate));
        Assert.Same(existing, Assert.Single(division.Battalions));
        Assert.Null(duplicate.ParentDivision);
    }

    [Fact]
    public void RegimentIdsAreUniqueWithinEachDivision()
    {
        var division = CreateDivision();
        var other = CreateDivision("Other");
        var existing = new Regiment(1, "Existing");
        var candidate = new Regiment(1, "Candidate");
        existing.AddBattalion(CreateBattalion(1));
        candidate.AddBattalion(CreateBattalion(2));
        division.AddRegiment(existing);

        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(candidate));
        Assert.Same(existing, Assert.Single(division.Regiments));
        Assert.Single(division.Battalions);
        Assert.Null(candidate.ParentDivision);

        other.AddRegiment(candidate);
        Assert.Same(candidate, Assert.Single(other.Regiments));
        Assert.Same(other, candidate.ParentDivision);
    }

    [Fact]
    public void EmptyRegimentMustBeAssembledBeforeAttachment()
    {
        var division = CreateDivision();
        var regiment = new Regiment(1, "Infantry Regiment");

        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(regiment));
        Assert.Empty(division.Regiments);
        Assert.Empty(division.Battalions);
        Assert.Null(regiment.ParentDivision);

        regiment.AddBattalion(CreateBattalion(1));
        division.AddRegiment(regiment);
        Assert.Same(division, regiment.ParentDivision);
    }

    [Fact]
    public void AttachedRegimentCannotGainBattalionsInLegacyMode()
    {
        var division = CreateDivision();
        var regiment = new Regiment(1, "Infantry Regiment");
        var existing = CreateBattalion(1);
        var late = CreateBattalion(2);
        regiment.AddBattalion(existing);
        division.AddRegiment(regiment);

        Assert.Equal(DivisionResourceMode.Legacy, division.ResourceMode);
        Assert.Throws<InvalidOperationException>(() => regiment.AddBattalion(late));
        Assert.Same(existing, Assert.Single(regiment.Battalions));
        Assert.Same(existing, Assert.Single(division.Battalions));
        Assert.Null(late.ParentRegiment);
        Assert.Null(late.ParentDivision);
    }

    [Fact]
    public void RegimentalBattalionsShareDivisionResourceAndLossAccounting()
    {
        var division = new Division("Division", new Province(1, "Test Province"),
            fuel: 100, ammunition: 100,
            composition: new DivisionComposition(manpower: 40, infantryEquipment: 0, artillery: 0, tanks: 0));
        var regiment = new Regiment(1, "Infantry Regiment");
        var third = CreateBattalion(3);
        var first = CreateBattalion(1);
        var second = CreateBattalion(2);
        var direct = CreateBattalion(4);
        foreach (var battalion in new[] { third, first, second, direct })
        {
            battalion.AddCompany(new Company(1, "A", CompanyType.Infantry,
                new CompanyComposition(manpower: 10)));
        }
        regiment.AddBattalion(third);
        regiment.AddBattalion(first);
        regiment.AddBattalion(second);

        var legacy = division.GetCurrentResourceTotals();
        division.AddRegiment(regiment);
        Assert.Equal(legacy, division.GetCurrentResourceTotals());
        Assert.Equal(30, division.GetHierarchicalResourceTotals().Personnel.Available);
        division.AddBattalion(direct);
        division.EnableHierarchicalResources();
        Assert.Equal(legacy, division.GetCurrentResourceTotals());

        division.ApplyPersonnelCasualties(new PersonnelCasualtyReport(5, 0, 0));

        // Le test utilise quatre pools égaux. Le départage existant suit les identifiants.
        Assert.Equal(8, first.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(9, second.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(9, third.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(9, direct.Companies[0].Composition!.Manpower.Current);
        Assert.Equal(legacy, FormationResourceTotals.Capture(division.Composition));
        var personnel = division.GetCurrentResourceTotals().Personnel;
        Assert.Equal(40, personnel.Authorized);
        Assert.Equal(35, personnel.Available);
        Assert.Equal(5, personnel.KilledInAction);
    }

    [Fact]
    public void HierarchicalActivationProtectsRegimentsAndTheirBattalions()
    {
        var division = new Division("Division", new Province(1, "Test Province"),
            fuel: 100, ammunition: 100,
            composition: new DivisionComposition(manpower: 1, infantryEquipment: 0, artillery: 0, tanks: 0));
        var regiment = new Regiment(1, "Existing");
        var battalion = CreateBattalion(1);
        battalion.AddCompany(new Company(1, "A", CompanyType.Infantry, new CompanyComposition(manpower: 1)));
        regiment.AddBattalion(battalion);
        division.AddRegiment(regiment);
        division.EnableHierarchicalResources();

        var extra = new Regiment(2, "Late");
        var extraBattalion = CreateBattalion(2);
        extra.AddBattalion(extraBattalion);
        var extraCompany = new Company(2, "B", CompanyType.Infantry, new CompanyComposition(manpower: 1));
        Assert.Throws<InvalidOperationException>(() => division.AddRegiment(extra));
        Assert.Throws<InvalidOperationException>(() => battalion.AddCompany(extraCompany));
        Assert.Same(regiment, Assert.Single(division.Regiments));
        Assert.Same(battalion, Assert.Single(division.Battalions));
        Assert.Single(battalion.Companies);
        Assert.Null(extra.ParentDivision);
        Assert.Null(extraBattalion.ParentDivision);
        Assert.Null(extraCompany.ParentBattalion);
    }

    [Fact]
    public void LargeHierarchy_CanBeConstructed()
```


### Bloc 4.2 — ligne 2

À remplacer

```csharp
using WoF.Simulation.Military;
```

À saisir

```csharp
using WoF.Simulation.Military;
using WoF.Simulation.Military.Combat.Losses;
using WoF.Simulation.Military.Composition;
```


## 5. Entrée du journal

`Journaux_Dev.md`. Conserver le hash `1aa5be7` déjà reporté dans l’entrée précédente. Ajouter l’entrée ci-dessous à la fin, avec son propre repère de commit vide.

```markdown
# COMMIT #
### Organisation des troupes — Rattachement des régiments

Une division peut recevoir un régiment assemblé avec ses bataillons. Le cas de référence reprend les trois bataillons du régiment d’infanterie américain de 1944. Le scénario définit la composition du régiment.

**Règle et modifications**

- `Regiment` relie ses bataillons. Son rattachement à une division fixe sa liste de bataillons.
- La division valide le régiment et tous les identifiants avant de le rattacher. Elle expose une vue en lecture seule de l’ensemble de ses bataillons, directs ou régimentaires, dans l’ordre des rattachements.
- Chaque bataillon remonte vers son régiment et vers sa division selon son rattachement. Les compagnies et leurs inventaires restent les objets utilisés par les totaux et l’index des pertes.

**Tests ajoutés et raison d’être**

| Témoin | Raison d’être |
| --- | --- |
| Construction et trois bataillons de référence | Vérifier les métadonnées, les parents par référence et l’ordre de la vue divisionnaire. |
| Parents exclusifs et identifiants | Refuser le double rattachement et les doublons à l’échelle prévue. |
| Rattachement d’un lot contenant une collision | Vérifier le refus atomique face à un bataillon direct ou régimentaire et la possibilité de rattacher ensuite le régiment ailleurs. |
| Assemblage et activation | Refuser un régiment vide, figer le régiment une fois rattaché et préserver le gel après activation des ressources hiérarchiques. |
| Ressources et pertes | Vérifier le parcours des mêmes compagnies, avec et sans régiment, dans les deux modes de ressources. |
```

## 6. Vérification après la saisie

Depuis la racine du dépôt sous Debian WSL, compiler en Release, lancer les tests de hiérarchie puis la suite.

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~MilitaryHierarchyTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Appliquer séparément les mutations dans une copie jetable. Reconstruire et lancer le filtre après chaque changement, puis restaurer les blocs.

| Règle vérifiée | Mutations prévues |
| --- | --- |
| Métadonnées du régiment | Accepter un identifiant nul ou un nom blanc, séparément. |
| Liens et parent unique | Omettre le lien du bataillon à son régiment. Omettre la résolution de sa division via le régiment. Supprimer séparément les gardes du parent régimentaire, du parent direct et du rattachement d’un régiment déjà attaché. |
| Vues de la hiérarchie | Rendre modifiable chacune des deux nouvelles collections. Omettre le régiment de sa vue. Inverser les bataillons dans la vue aplatie. Omettre ou doubler leur ajout, séparément. |
| Identifiants et atomicité | Supprimer successivement les gardes des IDs de bataillon dans le régiment, des IDs de régiment dans la division et des IDs de bataillon dans l’ensemble de la division. Attacher le régiment avant le dernier contrôle. |
| Assemblage et gel | Accepter un régiment vide. Accepter un bataillon ajouté après le rattachement. Accepter un régiment après l’activation des ressources hiérarchiques. |

Les blocs livrés ont été appliqués à une archive de `1aa5be7` sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local. Le build Release a réussi sans avertissement ni erreur. Les 18 cas de hiérarchie, dont 12 nouveaux, et les 1 095 tests de la suite ont réussi, aucun ignoré. Les 20 mutations ont été détectées. Après restauration des blocs, le build et les 1 095 tests ont réussi à nouveau.

L’adoption par les scénarios du jeu, les transferts de bataillons, les réserves régimentaires et le relais du renseignement relèvent de lots distincts.
