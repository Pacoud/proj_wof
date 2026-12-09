# WoF — Relais du renseignement par le régiment

**Base de saisie** · `f0af384eda75b8728265ff483d19aacf807b801a`. Voir la [Reprise](ETAT_PROJET.md).

Un rapport de contact publié par une compagnie passe par son bataillon. Si ce bataillon appartient à un régiment, le régiment reçoit le rapport à son tour, puis l’achemine vers la division. Pour un bataillon directement rattaché à la division, le trajet reste le même. Les dates proviennent des liaisons configurées dans le scénario.

Dans le témoin principal, l’émission à la minute 60 donne les réceptions aux minutes 65, 72 et 82. Les nouveaux tronçons du scénario utilisent le messager et le téléphone de campagne. Ce lot couvre le relais utilisé explicitement par un scénario. L’affectation des opérateurs radio du régiment, le raccordement au tick du jeu et les rapports d’état ami relèvent de lots distincts.

Le lot compte six fichiers. Les deux sources, les tests et l’entrée du journal sont à saisir ci-dessous. Le guide et la Reprise sont déjà mis à jour. Les numéros de ligne désignent les emplacements dans le commit de départ. Dans chaque fichier, suivre les blocs de bas en haut.

## 1. Nœud de communication du régiment

`src/WoF.Simulation/Military/Combat/Tactical/TacticalCommunicationNetwork.cs`

Le nœud représente le régiment physique déjà rattaché à une division participante. La présence d’un déploiement rattaché à ce régiment est vérifiée par référence. La règle existante sur les liaisons entre pays s’applique à sa division.

### Bloc 1.1 — résolution de la division, lignes 272 à 273

À remplacer

```csharp
            TacticalCommunicationNodeKind.Division =>
                (Division)node.Formation,
```

À saisir

```csharp
            TacticalCommunicationNodeKind.Division =>
                (Division)node.Formation,

            TacticalCommunicationNodeKind.Regiment =>
                ((Regiment)node.Formation).ParentDivision!,
```

### Bloc 1.2 — insérer avant la méthode de la ligne 129

À remplacer

```csharp
    public TacticalCommunicationNode ForDivision(
```

À saisir

```csharp
    public TacticalCommunicationNode ForRegiment(
        Regiment regiment)
    {
        ArgumentNullException.ThrowIfNull(regiment);

        if (regiment.ParentDivision is null
            || !_battle.Engagement.Participants.Contains(regiment.ParentDivision)
            || !_battle.Deployments.Any(deployment => ReferenceEquals(
                deployment.Company.ParentBattalion?.ParentRegiment, regiment)))
        {
            throw new InvalidOperationException("Regiment is outside this battle.");
        }

        return GetOrCreate(regiment, TacticalCommunicationNodeKind.Regiment);
    }

    public TacticalCommunicationNode ForDivision(
```

### Bloc 1.3 — types de nœuds, lignes 14 à 19

À remplacer

```csharp
public enum TacticalCommunicationNodeKind
{
    Company,
    Battalion,
    Division
}
```

À saisir

```csharp
public enum TacticalCommunicationNodeKind
{
    Company,
    Battalion,
    Division,
    Regiment
}
```

## 2. Réception et relais

`src/WoF.Simulation/Military/Combat/Tactical/TacticalNetworkIntelligenceRelay.cs`

La remise à chaque échelon repose sur la destination du paquet. Un paquet peut transiter par le nœud divisionnaire avant d’arriver au régiment. La remise à la division résulte ensuite du trajet depuis le régiment. Les trois échelons partagent la règle qui compare les dates d’observation pour une même source et une même piste.

### Bloc 2.1 — lecture des rapports, lignes 401 à 439

À remplacer

```csharp
    public IReadOnlyList<TacticalNetworkReport>
        GetBattalionReports(Battalion battalion)
    {
        ArgumentNullException.ThrowIfNull(battalion);
        _network.ForBattalion(battalion);

        if (!_battalionReports.TryGetValue(
            battalion, out var reports))
        {
            return Array.Empty<TacticalNetworkReport>();
        }

        return Array.AsReadOnly(
            reports.Values
                .OrderBy(r => r.SourceBattalionId)
                .ThenBy(r => r.SourceCompanyId)
                .ThenBy(r => r.Contact.TrackId)
                .ToArray());
    }

    public IReadOnlyList<TacticalNetworkReport>
        GetDivisionReports(Division division)
    {
        ArgumentNullException.ThrowIfNull(division);
        _network.ForDivision(division);

        if (!_divisionReports.TryGetValue(
            division, out var reports))
        {
            return Array.Empty<TacticalNetworkReport>();
        }

        return Array.AsReadOnly(
            reports.Values
                .OrderBy(r => r.SourceBattalionId)
                .ThenBy(r => r.SourceCompanyId)
                .ThenBy(r => r.Contact.TrackId)
                .ToArray());
    }
```

À saisir

```csharp
    public IReadOnlyList<TacticalNetworkReport> GetBattalionReports(Battalion battalion)
    {
        _network.ForBattalion(battalion);
        return GetReports(_battalionReports, battalion);
    }

    public IReadOnlyList<TacticalNetworkReport> GetRegimentReports(Regiment regiment)
    {
        _network.ForRegiment(regiment);
        return GetReports(_regimentReports, regiment);
    }

    public IReadOnlyList<TacticalNetworkReport> GetDivisionReports(Division division)
    {
        _network.ForDivision(division);
        return GetReports(_divisionReports, division);
    }

    private static IReadOnlyList<TacticalNetworkReport> GetReports<TFormation>(
        Dictionary<TFormation, Dictionary<(CompanyDeployment Source, int TrackId), TacticalNetworkReport>>
            reportsByFormation,
        TFormation formation)
        where TFormation : class
    {
        if (!reportsByFormation.TryGetValue(formation, out var reports))
            return Array.Empty<TacticalNetworkReport>();

        return Array.AsReadOnly(
            reports.Values
                .OrderBy(report => report.SourceBattalionId)
                .ThenBy(report => report.SourceCompanyId)
                .ThenBy(report => report.Contact.TrackId)
                .ToArray());
    }
```

### Bloc 2.2 — remise et stockage, lignes 294 à 389

À remplacer

```csharp
    private void Deliver(Packet packet, long minute)
    {
        if (packet.Kind == DeliveryKind.OriginDivision)
        {
            StoreDivision(
                packet.OriginDivision,
                packet,
                minute);
            return;
        }

        var battalion =
            (Battalion)packet.Destination.Formation;

        bool accepted = StoreBattalion(
            battalion, packet, minute);

        if (!accepted
            || packet.Kind != DeliveryKind.OriginBattalion)
        {
            return;
        }

        // La division ne peut recevoir ce rapport
        // qu'APRES sa reception par le bataillon.
        var nextPacket = packet with
        {
            Destination = _network.ForDivision(
                packet.OriginDivision),
            Kind = DeliveryKind.OriginDivision
        };

        Dispatch(
            nextPacket,
            _network.ForBattalion(battalion),
            minute);
    }

    private bool StoreBattalion(
        Battalion battalion,
        Packet packet,
        long minute)
    {
        if (!_battalionReports.TryGetValue(
            battalion, out var reports))
        {
            reports = new Dictionary<
                (CompanyDeployment Source, int TrackId),
                TacticalNetworkReport>();

            _battalionReports.Add(battalion, reports);
        }

        var key = (
            Source: packet.Source,
            TrackId: packet.Contact.TrackId);

        if (reports.TryGetValue(key, out var old)
            && old.Contact.LastObservedHour
                >= packet.Contact.LastObservedHour)
        {
            return false;
        }

        reports[key] = CreateReport(packet, minute);
        return true;
    }

    private void StoreDivision(
        Division division,
        Packet packet,
        long minute)
    {
        if (!_divisionReports.TryGetValue(
            division, out var reports))
        {
            reports = new Dictionary<
                (CompanyDeployment Source, int TrackId),
                TacticalNetworkReport>();

            _divisionReports.Add(division, reports);
        }

        var key = (
            Source: packet.Source,
            TrackId: packet.Contact.TrackId);

        if (reports.TryGetValue(key, out var old)
            && old.Contact.LastObservedHour
                >= packet.Contact.LastObservedHour)
        {
            return;
        }

        reports[key] = CreateReport(packet, minute);
    }
```

À saisir

```csharp
    private void Deliver(Packet packet, long minute)
    {
        if (packet.Kind == DeliveryKind.OriginDivision)
        {
            StoreReport(_divisionReports, packet.OriginDivision, packet, minute);
            return;
        }

        if (packet.Kind == DeliveryKind.OriginRegiment)
        {
            var regiment = (Regiment)packet.Destination.Formation;
            if (StoreReport(_regimentReports, regiment, packet, minute))
                DispatchToDivision(packet, _network.ForRegiment(regiment), minute);
            return;
        }

        var battalion = (Battalion)packet.Destination.Formation;
        bool accepted = StoreReport(_battalionReports, battalion, packet, minute);

        // Le partage explicite vers un voisin s'arrête à sa réception.
        if (!accepted || packet.Kind != DeliveryKind.OriginBattalion)
            return;

        var from = _network.ForBattalion(battalion);
        if (battalion.ParentRegiment is Regiment parentRegiment)
        {
            // Le régiment est le prochain destinataire de ce rapport.
            var regimentalPacket = packet with
            {
                Destination = _network.ForRegiment(parentRegiment),
                Kind = DeliveryKind.OriginRegiment
            };
            Dispatch(regimentalPacket, from, minute);
            return;
        }

        DispatchToDivision(packet, from, minute);
    }

    private void DispatchToDivision(
        Packet packet, TacticalCommunicationNode from, long minute)
    {
        var nextPacket = packet with
        {
            Destination = _network.ForDivision(packet.OriginDivision),
            Kind = DeliveryKind.OriginDivision
        };
        Dispatch(nextPacket, from, minute);
    }

    private static bool StoreReport<TFormation>(
        Dictionary<TFormation, Dictionary<(CompanyDeployment Source, int TrackId), TacticalNetworkReport>>
            reportsByFormation,
        TFormation formation,
        Packet packet,
        long minute)
        where TFormation : class
    {
        if (!reportsByFormation.TryGetValue(formation, out var reports))
        {
            reports = new();
            reportsByFormation.Add(formation, reports);
        }

        var key = (Source: packet.Source, TrackId: packet.Contact.TrackId);
        if (reports.TryGetValue(key, out var old)
            && old.Contact.LastObservedHour >= packet.Contact.LastObservedHour)
        {
            return false;
        }

        reports[key] = CreateReport(packet, minute);
        return true;
    }
```

### Bloc 2.3 — stockage par régiment, insérer avant la ligne 69

À remplacer

```csharp
    private long _sequence;
```

À saisir

```csharp
    private readonly Dictionary<
        Regiment,
        Dictionary<
            (CompanyDeployment Source, int TrackId),
            TacticalNetworkReport>>
        _regimentReports =
            new(ReferenceEqualityComparer.Instance);

    private long _sequence;
```

### Bloc 2.4 — destinations des paquets, lignes 20 à 25

À remplacer

```csharp
    private enum DeliveryKind
    {
        OriginBattalion,
        OriginDivision,
        SharedBattalion
    }
```

À saisir

```csharp
    private enum DeliveryKind
    {
        OriginBattalion,
        OriginRegiment,
        OriginDivision,
        SharedBattalion
    }
```

## 3. Tests du relais

`tests/WoF.Simulation.Tests/Combat/Tactical/TacticalCommunicationNeworkTests.cs`

Le fichier conserve son nom actuel. Le filtre ci-dessous utilise le nom de la classe, `TacticalCommunicationNetworkTests`. Les scénarios régimentaires sont des montages réduits qui exercent le réseau. Les scénarios existants continuent d’assembler leurs bataillons directement.

### Bloc 3.1 — insérer avant le test de la ligne 242

À remplacer

```csharp
    [Fact]
    public void Message_ArrivesAtBattalionBeforeDivision()
```

À saisir

```csharp
    private static TacticalCommunicationLink ConnectRegiment(
        Scenario scenario, Regiment regiment, int ingressDelayMinutes = 7)
    {
        var node = scenario.Network.ForRegiment(regiment);
        var ingress = scenario.Network.AddDirectedLink(
            scenario.BattalionNode, node, TacticalCommunicationMedium.Courier, ingressDelayMinutes);
        scenario.Network.AddDirectedLink(
            node, scenario.DivisionNode, TacticalCommunicationMedium.FieldTelephone, delayMinutes: 10);
        return ingress;
    }

    [Fact]
    public void RegimentalReportReachesEachRecipientAtItsOwnMinute()
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var ingress = ConnectRegiment(s, regiment);

        // Le trajet direct existe et arriverait à la division à la minute 75.
        var directRoute = Assert.IsType<TacticalCommunicationRoute>(
            s.Router.FindRoute(s.BattalionNode, s.DivisionNode));
        Assert.Same(s.DivisionNode, Assert.Single(directRoute.Hops).To);
        Assert.Equal(10L, directRoute.TotalMinutes);
        Assert.Equal(TacticalCommunicationNodeKind.Regiment, ingress.To.Kind);

        var observed = Observe(s, hour: 1);
        Assert.True(s.Relay.Publish(s.Source, observed, currentMinute: 60));
        s.Relay.Step(64);
        Assert.Empty(s.Relay.GetBattalionReports(s.BattalionA));
        Assert.Empty(s.Relay.GetRegimentReports(regiment));
        Assert.Empty(s.Relay.GetDivisionReports(s.French));

        s.Relay.Step(65);
        var battalionReport = Assert.Single(s.Relay.GetBattalionReports(s.BattalionA));
        Assert.Equal(65L, battalionReport.ReceivedMinute);
        Assert.Equal(s.BattalionA.Id, battalionReport.SourceBattalionId);
        Assert.Equal(s.Source.Company.Id, battalionReport.SourceCompanyId);
        Assert.Equal(observed with
        {
            IsCurrentlyObserved = false,
            CurrentObservationLevel = null,
            CurrentObservedSectorId = null
        }, battalionReport.Contact);

        s.Relay.Step(71);
        Assert.Empty(s.Relay.GetRegimentReports(regiment));
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        s.Relay.Step(72);
        Assert.Equal(battalionReport with { ReceivedMinute = 72 },
            Assert.Single(s.Relay.GetRegimentReports(regiment)));
        Assert.Empty(s.Relay.GetRegimentReports(s.Enemy.Company.ParentBattalion!.ParentRegiment!));

        s.Relay.Step(81);
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        s.Relay.Step(82);
        Assert.Equal(battalionReport with { ReceivedMinute = 82 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(3L, s.Relay.DeliveredHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegimentalLinkFailureDoesNotUseTheDirectDivisionLink(bool interruptedInFlight)
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var ingress = ConnectRegiment(s, regiment);
        var observed = Observe(s, hour: 1);
        Assert.True(s.Relay.Publish(s.Source, observed, currentMinute: 60));

        if (interruptedInFlight)
            s.Relay.Step(65);

        s.Network.SetOperational(ingress, false);
        s.Relay.Step(100);

        Assert.Equal(65L, Assert.Single(s.Relay.GetBattalionReports(s.BattalionA)).ReceivedMinute);
        Assert.Empty(s.Relay.GetRegimentReports(regiment));
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        Assert.Equal(interruptedInFlight ? 1L : 0L, s.Relay.DroppedHopCount);
        Assert.Equal(interruptedInFlight ? 0L : 1L, s.Relay.RoutingFailureCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Fact]
    public void TransitThroughDivisionDoesNotDeliverTheRegimentalPacket()
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var node = s.Network.ForRegiment(regiment);

        // Pour joindre le régiment, le premier paquet peut emprunter le nœud divisionnaire.
        s.Network.AddDirectedLink(s.DivisionNode, node,
            TacticalCommunicationMedium.Courier, delayMinutes: 50);
        s.Network.AddDirectedLink(node, s.DivisionNode,
            TacticalCommunicationMedium.FieldTelephone, delayMinutes: 10);
        Assert.True(s.Relay.Publish(s.Source, Observe(s, hour: 1), currentMinute: 60));

        s.Relay.Step(75);
        Assert.Equal(2L, s.Relay.DeliveredHopCount);
        Assert.Empty(s.Relay.GetDivisionReports(s.French));
        Assert.Empty(s.Relay.GetRegimentReports(regiment));

        s.Relay.Step(125);
        var regimentalReport = Assert.Single(s.Relay.GetRegimentReports(regiment));
        Assert.Equal(125L, regimentalReport.ReceivedMinute);
        Assert.Equal(1L, regimentalReport.Contact.LastObservedHour);
        Assert.Empty(s.Relay.GetDivisionReports(s.French));

        s.Relay.Step(135);
        Assert.Equal(regimentalReport with { ReceivedMinute = 135 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(4L, s.Relay.DeliveredHopCount);
    }

    [Fact]
    public void OlderPacketCannotReplaceOrLeaveTheRegimentAfterNewerReception()
    {
        var s = CreateScenario(regimental: true);
        var regiment = s.BattalionA.ParentRegiment!;
        var slow = ConnectRegiment(s, regiment, ingressDelayMinutes: 80);
        var first = Observe(s, hour: 1);
        Assert.True(s.Relay.Publish(s.Source, first, currentMinute: 60));
        s.Relay.Step(65);

        // Ce lien plus rapide sert au deuxième paquet. Le premier reste en transit.
        s.Network.AddDirectedLink(s.BattalionNode, slow.To,
            TacticalCommunicationMedium.FieldTelephone, delayMinutes: 2);
        var second = Observe(s, hour: 2);
        Assert.Equal(first.TrackId, second.TrackId);
        Assert.True(s.Relay.Publish(s.Source, second, currentMinute: 120));

        s.Relay.Step(137);
        var newer = Assert.Single(s.Relay.GetRegimentReports(regiment));
        Assert.Equal(127L, newer.ReceivedMinute);
        Assert.Equal(2L, newer.Contact.LastObservedHour);
        Assert.Equal(newer with { ReceivedMinute = 137 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(1, s.Relay.PendingMessageCount);

        s.Relay.Step(145);
        Assert.Equal(newer, Assert.Single(s.Relay.GetRegimentReports(regiment)));
        Assert.Equal(newer with { ReceivedMinute = 137 },
            Assert.Single(s.Relay.GetDivisionReports(s.French)));
        Assert.Equal(5L, s.Relay.DeliveredHopCount);
        Assert.Equal(0, s.Relay.PendingMessageCount);
    }

    [Fact]
    public void RegimentNodeRequiresTheExactRegimentRepresentedInThisBattle()
    {
        var s = CreateScenario(regimental: true);
        var friendly = s.BattalionA.ParentRegiment!;
        var opposing = s.Enemy.Company.ParentBattalion!.ParentRegiment!;
        Assert.Equal(friendly.Id, opposing.Id);

        var friendlyNode = s.Network.ForRegiment(friendly);
        Assert.Same(friendlyNode, s.Network.ForRegiment(friendly));
        Assert.NotSame(friendlyNode, s.Network.ForRegiment(opposing));
        Assert.Throws<InvalidOperationException>(() => s.Network.AddDirectedLink(
            friendlyNode, s.Network.ForDivision(s.German),
            TacticalCommunicationMedium.Courier, delayMinutes: 7));

        // Les deux divisions participent. Seul le régiment ami a ici un déploiement.
        var partialBattle = new TacticalBattle(s.Battle.Engagement, s.Battle.Battlefield);
        partialBattle.DeployCompany(s.Source.Company, s.Source.Sector, CompanyDeploymentRole.FrontLine);
        var partialNetwork = new TacticalCommunicationNetwork(partialBattle);
        Assert.Equal(TacticalCommunicationNodeKind.Regiment, partialNetwork.ForRegiment(friendly).Kind);
        Assert.Throws<InvalidOperationException>(() => partialNetwork.ForRegiment(opposing));

        var foreignScenario = CreateScenario(regimental: true);
        var foreign = foreignScenario.BattalionA.ParentRegiment!;
        Assert.Equal(friendly.Id, foreign.Id);
        Assert.Throws<InvalidOperationException>(() => s.Network.ForRegiment(foreign));
        Assert.Throws<InvalidOperationException>(() => s.Relay.GetRegimentReports(foreign));
    }

    [Fact]
    public void Message_ArrivesAtBattalionBeforeDivision()
```

### Bloc 3.2 — montage des scénarios, lignes 34 à 82

À remplacer

```csharp
    private static Division MakeDivision(
        string name,
        Country country,
        Province province,
        int battalions)
    {
        var division = new Division(
            name,
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower: battalions * 100,
                infantryEquipment: 0,
                artillery: 0,
                tanks: 0));

        for (int i = 1; i <= battalions; i++)
        {
            var battalion = new Battalion(
                i,
                $"Bataillon {i}",
                BattalionType.Infantry);

            battalion.AddCompany(new Company(
                1,
                "Compagnie",
                CompanyType.Infantry,
                new CompanyComposition(manpower: 100)));

            division.AddBattalion(battalion);
        }

        division.EnableHierarchicalResources();
        return division;
    }

    private static Scenario CreateScenario()
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Battle");

        var french = MakeDivision(
            "France", france, province, 2);

        var german = MakeDivision(
            "Germany", germany, province, 1);
```

À saisir

```csharp
    private static Division MakeDivision(
        string name,
        Country country,
        Province province,
        int battalions,
        bool regimental = false)
    {
        var division = new Division(
            name,
            province,
            fuel: 100,
            ammunition: 100,
            country: country,
            composition: new DivisionComposition(
                manpower: battalions * 100,
                infantryEquipment: 0,
                artillery: 0,
                tanks: 0));

        var regiment = regimental ? new Regiment(1, "Régiment 1") : null;

        for (int i = 1; i <= battalions; i++)
        {
            var battalion = new Battalion(
                i,
                $"Bataillon {i}",
                BattalionType.Infantry);

            battalion.AddCompany(new Company(
                1,
                "Compagnie",
                CompanyType.Infantry,
                new CompanyComposition(manpower: 100)));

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

    private static Scenario CreateScenario(bool regimental = false)
    {
        var france = new Country(1, "France");
        var germany = new Country(2, "Germany");
        var province = new Province(1, "Battle");

        var french = MakeDivision(
            "France", france, province, 2, regimental);

        var german = MakeDivision(
            "Germany", germany, province, 1, regimental);
```

## 4. Entrée du journal

`Journaux_Dev.md`. Reporter `f0af384eda75b8728265ff483d19aacf807b801a` dans le repère `# COMMIT #` précédant « Organisation des troupes — Rattachement des régiments » (ligne 8948 à la base). Ajouter l’entrée ci-dessous à la fin, avec son propre repère vide.

Si l’entrée du relais est déjà saisie, reprendre le passage « Règle et modifications » ci-dessous.

```markdown
# COMMIT #
### Renseignement — Relais des rapports de contact par le régiment

Le relais tactique peut acheminer un rapport de contact de la compagnie à son bataillon, puis au régiment et à la division. Chaque échelon enregistre sa propre date de réception. Le scénario fournit les liaisons et leurs délais.

**Règle et modifications**

- `TacticalCommunicationNetwork.ForRegiment` vérifie que la division participe à la bataille et qu’un déploiement appartient à ce régiment. `GetOrCreate` utilise la référence de l’objet `Regiment` comme clé du nœud, ce qui distingue les régiments portant le même identifiant dans des divisions différentes.
- `TacticalNetworkIntelligenceRelay` délègue le choix du trajet à `TacticalMessageRouter`. `Dispatch` inscrit le prochain tronçon dans une `PriorityQueue<InFlight, (long Due, long Sequence)>`, ordonnée par minute d’arrivée puis par numéro de séquence à égalité. `Step` utilise la minute prévue du tronçon pour faire avancer le paquet, et le remet à son destinataire quand le trajet est terminé.
- À réception au bataillon, `Deliver` crée un paquet `OriginRegiment` si le bataillon appartient à un régiment. Une fois le rapport accepté au régiment, `DispatchToDivision` lance le trajet vers la division. Pour un bataillon directement rattaché à la division, cette étape part du bataillon.
- Les trois échelons utilisent `StoreReport`, qui indexe les rapports par déploiement source et identifiant de piste et compare `LastObservedHour` pour écarter les versions anciennes. `CreateReport` conserve le contact et sa provenance dans un `TacticalNetworkReport` et fixe `ReceivedMinute` à la réception par l’échelon.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `RegimentalReportReachesEachRecipientAtItsOwnMinute` | Vérifier les dates des trois réceptions et la provenance, malgré la présence d’une liaison directe plus rapide vers la division. |
| `RegimentalLinkFailureDoesNotUseTheDirectDivisionLink` (deux cas) | Vérifier la coupure du tronçon vers le régiment avant planification et en transit. La copie du bataillon reste disponible. |
| `TransitThroughDivisionDoesNotDeliverTheRegimentalPacket` | Distinguer le passage d’un paquet par la division de sa réception et conserver la date d’observation au-delà d’un changement d’heure. |
| `OlderPacketCannotReplaceOrLeaveTheRegimentAfterNewerReception` | Vérifier qu’une observation retardée ne remplace pas la plus récente et ne déclenche pas une retransmission. |
| `RegimentNodeRequiresTheExactRegimentRepresentedInThisBattle` | Vérifier les références de régiment, l’appartenance à la bataille et le contrôle de pays des liaisons. |
```

## 5. Vérification après la saisie

Depuis la racine du dépôt sous Debian WSL, compiler en Release, lancer les tests du réseau puis la suite.

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~TacticalCommunicationNetworkTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Appliquer les mutations séparément dans une copie jetable. Reconstruire et lancer le filtre après chaque changement, puis restaurer les blocs.

| Règle vérifiée | Mutations prévues |
| --- | --- |
| Réceptions successives et chemin direct existant | Adresser d’emblée le rapport régimentaire à la division. Supprimer la remontée des bataillons directs. |
| Coupure | Utiliser le lien direct si la route vers le régiment est indisponible. |
| Transit et dates | Enregistrer un rapport à la division lors d’un simple transit. Livrer à la minute du pas plutôt qu’à celle de la réception. Réécrire la date d’observation à la réception. |
| Rapport ancien | Accepter un rapport ancien dans la boîte régimentaire. Retransmettre un rapport que cette boîte vient de refuser. |
| Identité et appartenance | Comparer les identifiants de régiment au lieu des références. Utiliser la division comme identité du nœud régimentaire. |

Les blocs livrés ont été appliqués à une archive de `f0af384` sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local. Le build Release a réussi sans avertissement ni erreur. Les 17 cas du réseau, dont 6 nouveaux, et les 1 101 tests de la suite ont réussi, aucun ignoré. Les 10 mutations ont été détectées. Après restauration des blocs, le build et les 1 101 tests ont réussi à nouveau.
