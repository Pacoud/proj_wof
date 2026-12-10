# WoF — Opérateur radio du régiment

**Base de saisie** · `feb55be94aa5ea8f2d5ea46dd7e92cd1135fdbc2`. Voir la [Reprise](ETAT_PROJET.md).

Le scénario affecte une compagnie physique de transmissions ou de quartier général au nœud du régiment. Son bataillon doit appartenir à ce régiment. Les stocks de la compagnie servent directement à déterminer la disponibilité de la radio.

Le test utilise une radio de 7 minutes et un messager de 40 minutes pour le même tronçon vers le régiment. Le premier rapport atteint le régiment à la minute 72. Après la perte de la dernière radio ou du dernier opérateur, le rapport suivant l’atteint par messager à la minute 165. Ces délais servent à distinguer les deux chemins dans un scénario de test.

Le lot compte cinq fichiers. Le fichier de production, le fichier de tests et l’entrée du journal sont à saisir ci-dessous. Le guide et la Reprise sont déjà mis à jour. Les numéros de ligne désignent les emplacements dans le commit de départ. Dans le fichier de tests, suivre les blocs de bas en haut.

## 1. Affectation au nœud régimentaire

`src/WoF.Simulation/Military/Combat/Tactical/TacticalRadioReadiness.cs`

Le contrôle reprend la règle d’identité et de type avant que `BindRadioOperator` enregistre la compagnie. L’affectation utilise ensuite les abonnements existants aux pools et les contrôles physiques déjà utilisés par les liaisons radio.

### Bloc 1.1 — validation de l’affectation, avant la ligne 129

À remplacer

```csharp
            TacticalCommunicationNodeKind.Division =>
```

À saisir

```csharp
            TacticalCommunicationNodeKind.Regiment =>
                ReferenceEquals(node.Formation, parentBattalion.ParentRegiment)
                && radioOperator.Type is CompanyType.Signals or CompanyType.Headquarters,

            TacticalCommunicationNodeKind.Division =>
```

## 2. Tests d’affectation et de changement de trajet

`tests/WoF.Simulation.Tests/Combat/Tactical/TacticalRadioReadinessTests.cs`

Le montage régimentaire ajoute une compagnie opératrice dédiée dans un autre bataillon du même régiment que la compagnie source. La compagnie d’un second régiment sert de témoin de refus. Les cas existants utilisent le montage par défaut. La perte affecte le maillon régimentaire du scénario et les deux autres nœuds restent servis par leurs opérateurs.

### Bloc 2.1 — insérer avant le test de la ligne 218

À remplacer

```csharp
    [Fact]
    public void RadioRequiresBoundOperationalEquipment()
```

À saisir

```csharp
    private static TacticalCommunicationLink ConnectRegimentRadio(Scenario s, Regiment regiment)
    {
        var node = s.Network.ForRegiment(regiment);
        var radio = s.Network.AddDirectedLink(s.BattalionNode, node,
            TacticalCommunicationMedium.Radio, delayMinutes: 7);
        s.Network.AddDirectedLink(s.BattalionNode, node,
            TacticalCommunicationMedium.Courier, delayMinutes: 40);
        s.Network.AddDirectedLink(node, s.DivisionNode,
            TacticalCommunicationMedium.FieldTelephone, delayMinutes: 10);
        return radio;
    }

    [Theory]
    [InlineData(CompanyType.Signals)]
    [InlineData(CompanyType.Headquarters)]
    public void RegimentalRadioUsesAnOperatorFromAnotherBattalionOfItsRegiment(CompanyType operatorType)
    {
        var s = CreateScenario(regimentalOperatorType: operatorType);
        var regimental = Assert.IsType<RegimentalOperators>(s.Regimental);
        var radio = ConnectRegimentRadio(s, regimental.Regiment);
        Assert.NotSame(s.Infantry.ParentBattalion, regimental.Operator.ParentBattalion);
        Assert.Same(regimental.Regiment, regimental.Operator.ParentBattalion!.ParentRegiment);
        Assert.False(s.Network.CanUse(radio));
        var before = s.French.GetCurrentResourceTotals();
        long version = s.Network.Version;

        s.Network.BindRadioOperator(radio.To, regimental.Operator);

        Assert.True(s.Network.CanUse(radio));
        Assert.Equal(version + 1, s.Network.Version);
        Assert.Equal(before, s.French.GetCurrentResourceTotals());
    }

    [Fact]
    public void InvalidRegimentalOperatorsDoNotReplaceAnExistingBinding()
    {
        var s = CreateScenario(regimentalOperatorType: CompanyType.Signals);
        var regimental = Assert.IsType<RegimentalOperators>(s.Regimental);
        var radio = ConnectRegimentRadio(s, regimental.Regiment);
        var foreignScenario = CreateScenario(regimentalOperatorType: CompanyType.Headquarters);
        var foreign = Assert.IsType<RegimentalOperators>(foreignScenario.Regimental);
        Assert.Same(s.French, regimental.OtherRegimentOperator.ParentBattalion!.ParentDivision);
        Assert.NotSame(regimental.Regiment, regimental.OtherRegimentOperator.ParentBattalion.ParentRegiment);
        Assert.Equal(regimental.Regiment.Id, foreign.Regiment.Id);
        Assert.NotSame(regimental.Regiment, foreign.Regiment);

        s.Network.BindRadioOperator(radio.To, regimental.Operator);
        var before = s.French.GetCurrentResourceTotals();
        long version = s.Network.Version;

        Assert.Throws<InvalidOperationException>(() => s.Network.BindRadioOperator(radio.To, s.Infantry));
        Assert.Throws<InvalidOperationException>(() => s.Network.BindRadioOperator(radio.To,
            regimental.OtherRegimentOperator));
        Assert.Throws<InvalidOperationException>(() => s.Network.BindRadioOperator(radio.To, foreign.Operator));

        Assert.True(s.Network.CanUse(radio));
        Assert.Equal(version, s.Network.Version);
        Assert.Equal(before, s.French.GetCurrentResourceTotals());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LosingRegimentalRadioOrOperatorsShiftsLaterReportsToTheCourier(bool loseOperators)
    {
        var s = CreateScenario(regimentalOperatorType: CompanyType.Signals);
        var regimental = Assert.IsType<RegimentalOperators>(s.Regimental);
        var radio = ConnectRegimentRadio(s, regimental.Regiment);
        s.Network.BindRadioOperator(radio.To, regimental.Operator);
        var first = Observe(s, hour: 1);
        Assert.True(s.Relay.Publish(s.Source, first, currentMinute: 60));
        s.Relay.Step(82);
        var firstAtRegiment = Assert.Single(s.Relay.GetRegimentReports(regimental.Regiment));
        Assert.Equal(72L, firstAtRegiment.ReceivedMinute);
        Assert.Equal(firstAtRegiment with { ReceivedMinute = 82 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));

        var composition = regimental.Operator.Composition!;
        var before = s.French.GetCurrentResourceTotals();
        var legacyBefore = FormationResourceTotals.Capture(s.French.Composition);
        long version = s.Network.Version;
        var fastRoute = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(s.BattalionNode, radio.To));
        Assert.Same(radio, Assert.Single(fastRoute.Hops));

        if (loseOperators)
        {
            composition.Manpower.ApplyCasualties(new PersonnelCasualtyReport(0, 10, 0));
        }
        else
        {
            // Le réseau garde le chemin en cache tant qu’il reste une radio utilisable.
            Assert.Equal(1, composition.Radios.ApplyLoss(1));
            Assert.Equal(version, s.Network.Version);
            Assert.Same(fastRoute, s.Router.FindRoute(s.BattalionNode, radio.To));
            Assert.Equal(1, composition.Radios.ApplyLoss(1));
        }

        Assert.Equal(version + 1, s.Network.Version);
        Assert.False(s.Network.CanUse(radio));
        Assert.True(s.Network.CanUse(s.CompanyRadio));
        Assert.True(s.Network.CanUse(s.BattalionRadio));
        var fallback = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(s.BattalionNode, radio.To));
        Assert.Equal(40L, fallback.TotalMinutes);
        Assert.Equal(TacticalCommunicationMedium.Courier, Assert.Single(fallback.Hops).Medium);
        var after = s.French.GetCurrentResourceTotals();
        Assert.Equal(before.Radios.Available - (loseOperators ? 0 : 2), after.Radios.Available);
        Assert.Equal(before.Personnel.Available - (loseOperators ? 10 : 0), after.Personnel.Available);
        Assert.Equal(legacyBefore, FormationResourceTotals.Capture(s.French.Composition));

        var second = Observe(s, hour: 2);
        Assert.True(s.Relay.Publish(s.Source, second, currentMinute: 120));
        s.Relay.Step(164);
        Assert.Equal(firstAtRegiment, Assert.Single(s.Relay.GetRegimentReports(regimental.Regiment)));
        s.Relay.Step(165);
        var secondAtRegiment = Assert.Single(s.Relay.GetRegimentReports(regimental.Regiment));
        Assert.Equal(2L, secondAtRegiment.Contact.LastObservedHour);
        Assert.Equal(165L, secondAtRegiment.ReceivedMinute);
        s.Relay.Step(174);
        Assert.Equal(firstAtRegiment with { ReceivedMinute = 82 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        s.Relay.Step(175);
        Assert.Equal(secondAtRegiment with { ReceivedMinute = 175 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));

        if (loseOperators)
            Assert.Equal(1, composition.Manpower.ReturnWoundedToDuty(1));
        else
            Assert.Equal(1, composition.Radios.Reinforce(1));

        Assert.Equal(version + 2, s.Network.Version);
        Assert.True(s.Network.CanUse(radio));
        var restored = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(s.BattalionNode, radio.To));
        Assert.Same(radio, Assert.Single(restored.Hops));
        Assert.Equal(7L, restored.TotalMinutes);
    }

    [Fact]
    public void RadioRequiresBoundOperationalEquipment()
```

### Bloc 2.2 — retour du scénario, lignes 195 à 196

À remplacer

```csharp
            companyRadio,
            battalionRadio);
```

À saisir

```csharp
            companyRadio,
            battalionRadio,
            regimentalOperators);
```

### Bloc 2.3 — rattachement des compagnies et bataillons, lignes 84 à 87

À remplacer

```csharp
        battalion.AddCompany(infantry);
        battalion.AddCompany(signals);
        french.AddBattalion(battalion);
        french.EnableHierarchicalResources();
```

À saisir

```csharp
        battalion.AddCompany(infantry);
        battalion.AddCompany(signals);
        RegimentalOperators? regimentalOperators = null;

        if (regimentalOperatorType is CompanyType operatorType)
        {
            // Le régiment utilise un opérateur distinct de ceux du bataillon et de la division.
            var regiment = new Regiment(1, "Régiment source");
            var support = new Battalion(2, "Soutien du régiment", BattalionType.Support);
            var radioOperator = new Company(1, "Opérateur régimentaire", operatorType,
                new CompanyComposition(manpower: supportPersonnel, radios: supportRadios));
            support.AddCompany(radioOperator);
            regiment.AddBattalion(battalion);
            regiment.AddBattalion(support);
            french.AddRegiment(regiment);

            var otherRegiment = new Regiment(2, "Autre régiment");
            var otherSupport = new Battalion(3, "Soutien de l’autre régiment", BattalionType.Support);
            var otherOperator = new Company(1, "Autre opérateur", CompanyType.Signals,
                new CompanyComposition(manpower: supportPersonnel, radios: supportRadios));
            otherSupport.AddCompany(otherOperator);
            otherRegiment.AddBattalion(otherSupport);
            french.AddRegiment(otherRegiment);
            regimentalOperators = new RegimentalOperators(regiment, radioOperator, otherOperator);
        }
        else
        {
            french.AddBattalion(battalion);
        }

        french.EnableHierarchicalResources();
```

### Bloc 2.4 — paramètres et composition du scénario, lignes 32 à 50

À remplacer

```csharp
    private static Scenario CreateScenario(
        bool enablePhysicalChecks = true)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Champ de bataille");

        var french = new Division(
            "Division française",
            province,
            fuel: 100,
            ammunition: 100,
            country: france,
            composition: new DivisionComposition(
                manpower: 130,
                infantryEquipment: 0,
                artillery: 0,
                tanks: 0,
                radios: 4));
```

À saisir

```csharp
    private static Scenario CreateScenario(
        bool enablePhysicalChecks = true,
        CompanyType? regimentalOperatorType = null)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Champ de bataille");
        const int supportPersonnel = 10;
        const int supportRadios = 2;
        int supportCompanies = regimentalOperatorType.HasValue ? 2 : 0;

        var french = new Division(
            "Division française",
            province,
            fuel: 100,
            ammunition: 100,
            country: france,
            composition: new DivisionComposition(
                manpower: 130 + supportCompanies * supportPersonnel,
                infantryEquipment: 0,
                artillery: 0,
                tanks: 0,
                radios: 4 + supportCompanies * supportRadios));
```

### Bloc 2.5 — fin du type Scenario, lignes 29 à 30

À remplacer

```csharp
        TacticalCommunicationLink CompanyRadio,
        TacticalCommunicationLink BattalionRadio);
```

À saisir

```csharp
        TacticalCommunicationLink CompanyRadio,
        TacticalCommunicationLink BattalionRadio,
        RegimentalOperators? Regimental);

    private sealed record RegimentalOperators(
        Regiment Regiment,
        Company Operator,
        Company OtherRegimentOperator);
```

## 3. Entrée du journal

`Journaux_Dev.md`. Le repère du relais précédent (ligne 8969 à la base) reçoit `feb55be94aa5ea8f2d5ea46dd7e92cd1135fdbc2`. S’il contient déjà ce hash dans la copie locale, le conserver. Ajouter cette entrée à la fin, avec son propre repère vide.

```markdown
# COMMIT #
### Renseignement — Affectation d’un opérateur radio au régiment

Un scénario peut affecter au nœud du régiment une compagnie de transmissions ou de quartier général issue de ce régiment. Quand le contrôle physique est actif, la radio du régiment dépend des ressources de cette compagnie.

**Règle et modifications**

- Dans `TacticalCommunicationNetwork.ValidateAssignment`, le cas `Regiment` compare par référence le `ParentRegiment` du bataillon de l’opérateur au régiment du nœud. Les types admis sont `Signals` et `Headquarters`. Le contrôle précède le remplacement d’une affectation déjà enregistrée.
- `BindRadioOperator` enregistre la compagnie physique dans le dictionnaire `_radioOperators`. `Attach` réutilise la surveillance de ses pools de personnel et de radios dans `_radioWatches`. Ainsi, plusieurs nœuds liés à une même compagnie observent les mêmes ressources.
- Avec le contrôle physique actif, `IsPhysicallyAvailable` demande deux extrémités prêtes pour une liaison radio. `HasUsableRadio` lit les effectifs et les radios disponibles. Quand l’un de ces stocks passe à zéro ou redevient positif et change la disponibilité, `OnOperatorResourcesChanged` incrémente `Version`.
- `TacticalMessageRouter` utilise cette version pour actualiser son cache de trajets. Dans le scénario de test, le routeur retient la liaison par messager vers le même nœud régimentaire après la perte du service radio. Le rapport suivant garde donc son destinataire et arrive selon le délai de cette liaison.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `RegimentalRadioUsesAnOperatorFromAnotherBattalionOfItsRegiment` (deux cas) | Vérifier les deux types admis, l’activation explicite du service et l’intégrité des stocks lors de l’affectation. |
| `InvalidRegimentalOperatorsDoNotReplaceAnExistingBinding` | Vérifier le refus de l’infanterie du régiment, d’une compagnie d’un autre régiment de la même division et d’un régiment étranger au même identifiant. |
| `LosingRegimentalRadioOrOperatorsShiftsLaterReportsToTheCourier` (deux cas) | Vérifier le premier trajet par radio, les effets des pertes sur les stocks et le cache, l’arrivée du rapport suivant par messager et le retour de la radio après rétablissement du service. |
```

## 4. Vérification après la saisie

Depuis la racine du dépôt sous Debian WSL, compiler en Release, lancer les tests de disponibilité radio puis la suite.

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~TacticalRadioReadinessTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Appliquer les mutations séparément dans une copie jetable. Reconstruire et lancer le filtre après chaque changement, puis restaurer les blocs.

| Règle vérifiée | Mutations prévues |
| --- | --- |
| Types et appartenance | Supprimer le cas régiment. Retirer séparément chacun des deux types admis, puis supprimer le filtre de type. Comparer les divisions au lieu des régiments, puis comparer les identifiants au lieu des références. |
| Affectation et stock | Débiter une radio lors de l’affectation au nœud régimentaire. |
| Disponibilité physique | Maintenir le nœud régimentaire prêt après la perte. Ignorer séparément le stock de radios et le personnel disponible. |
| Trajets en cache | Conserver la version du réseau lors d’une bascule de disponibilité. Incrémenter la version même lorsqu’il reste une radio utilisable. |

Les blocs livrés ont été appliqués à une archive de `feb55be` sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local. Le build Release a réussi sans avertissement ni erreur. Les 14 cas radio, dont 5 nouveaux, et les 1 106 tests de la suite ont réussi, aucun ignoré. Les 12 mutations ont été détectées. Après restauration des blocs, le build et les 1 106 tests ont réussi à nouveau.

La désignation automatique des opérateurs et le raccordement des transmissions au cycle de jeu relèvent de lots distincts.
