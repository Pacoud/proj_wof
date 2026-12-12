# WoF — Azur–Ambre · 1/2 · Tirages déterministes et cohérence des bilans

[Reprise](ETAT_PROJET.md) · [Décision du 12 décembre 2026](CONCEPTION_CHAMP_DE_BATAILLE.md#L288) · [Déterminisme](CONCEPTION_WOF.md#L245)

**Départ `b7c3aca3cabca863c124bd5eef9315cced94fdef`** sur `Combat_Refonte_Universel`. Le guide de la rencontre initiale reste dans `b7c3aca:docs/ITERATION_EN_COURS.md`.

## 1. Saisie et résultat attendu

La saisie du lot A3 et A4 a été vérifiée le 12 décembre 2026. Le guide conserve les blocs du moteur (§2), des tests (§3) et le complément au journal (§5). Le lot totalise six fichiers. Aucun changement dans le client, le générateur général ou les profils du jeu.

Les numéros de ligne désignent le **commit de départ**. Après une insertion, suivre le nom de la méthode et les repères textuels. Conserver les fins de ligne des fichiers C#. Les trois derniers blocs vont à la suite dans l’ordre indiqué. Le §4 distingue les vérifications avant et après saisie.

### Pourquoi les suites se chevauchent

Dans [TacticalDirectFireSystem.cs:402–409](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L402), la graine suivante se trouve un pas plus loin dans la même suite. [DeterministicRandom.cs:17–26](../src/WoF.Simulation/Core/DeterministicRandom.cs#L17) avance exactement de ce pas avant chaque tirage. Ainsi, si la première suite commence par A, B, C, la suivante commence par B, C. Cette égalité se voit en prolongeant les suites, même si les événements du jeu consomment chacun un seul nombre. [Le calcul des graines par cible](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L505) reprend la même formule.

Le rang zéro garde la graine fournie par sa phase. Pour les autres rangs, [le hachage du projet](../src/WoF.Simulation/Core/DeterministicRandom.cs#L83) mélange la graine, le domaine et le rang. Les salves sont déjà rangées dans [la liste des événements exécutés](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L240). Pour leurs conséquences, il faut attribuer un seul rang à chaque cible distincte, même en cas de numéro local commun. Exemple pour trois événements reçus par B, A et B, les deux bilans de cible sont B puis A.

### Ce que voit le créateur

Dans **Démo Tactique → Rencontre Azur–Ambre**, avancer jusqu’à H32. Les compteurs de pertes peuvent encore rester à zéro. Pour distinguer un résultat possible d’une perte oubliée, suivre les contacts individuels, les effets calculés, les pertes appliquées, les disponibles et le bilan de la même heure. Les trois derniers tests contrôlent cette chaîne avec les phases réelles du moteur. Ils complètent [le test de lecture sur rapports construits](../tests/WoF.Simulation.Tests/Combat/Tactical/EngagementBattleAttachmentTests.cs#L555).

## 2. src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs

**Bloc 1** · [ligne 1](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L1)

Remplacer la première ligne vide par cet import.

```csharp
using WoF.Simulation.Core;
```

**Bloc 2** · [avant la ligne 334](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L334)

Insérer avant `TargetGroupContacts`. Les deux méthodes internes servent aussi aux tests sur les suites de nombres. Les constantes correspondent à « SALV » et « EFFT ». Le rang est celui de la salve exécutée ou de la cible distincte, à partir de zéro.

```csharp
    // Le rang zéro garde la graine fournie par sa phase.
    // Les autres départs ne suivent plus le pas du générateur.
    internal static ulong SalvoSeed(ulong seed, int index) =>
        index == 0 ? seed : DeterministicRandom.Hash(seed, 0x53414C56, index);

    internal static ulong TargetSeed(ulong seed, int index) =>
        index == 0 ? seed : DeterministicRandom.Hash(seed, 0x45464654, index);

```

**Bloc 3** · [avant la ligne 397](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L397)

Insérer après la déclaration de `totals` dans `ResolvePersonnelLastPhase`. Le dictionnaire conserve les sommes, la liste fixe les rangs.

```csharp
        var targetOrder = new List<CompanyDeployment>();
```

**Bloc 4** · [lignes 402–403](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L402)

Remplacer le calcul de `salvoSeed` dans la boucle sur les instantanés.

```csharp
            ulong salvoSeed = SalvoSeed(seed, i);
```

**Bloc 5** · [lignes 413–416](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L413)

Remplacer les quatre lignes de `var salvo` à `: salvo;` inclus. Le premier passage fixe le rang, les suivants complètent le même bilan.

```csharp
            var salvo = TargetGroupContacts.From(contact);
            if (totals.TryGetValue(contact.RealTarget, out var current))
            {
                totals[contact.RealTarget] = current.Add(salvo);
            }
            else
            {
                totals.Add(contact.RealTarget, salvo);
                targetOrder.Add(contact.RealTarget);
            }
```

**Bloc 6** · [lignes 426–441](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L426)

Remplacer la boucle `foreach (var entry in totals)` en entier. Conserver la création de `targets` juste avant et celle de `result` juste après.

```csharp
        // Les conséquences utiliseront cet ordre de première apparition.
        foreach (var target in targetOrder)
        {
            var groups = totals[target];
            var frontLine = groups.FrontLine;
            targets.Add(new TacticalPersonnelTargetSummary(
                Target: target,
                ExposedPersonnel: frontLine.Personnel,
                ContactEvents: frontLine.ContactEvents,
                ExpectedDistinctPersonnel:
                    TacticalPersonnelContactResolver.ExpectedDistinct(
                        frontLine.Personnel,
                        frontLine.ContactEvents))
            {
                Sheltered = groups.Sheltered,
                Reserve = groups.Reserve
            });
        }
```

**Bloc 7** · [lignes 505–506](../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireSystem.cs#L505)

Dans `ResolvePersonnelEffectsLastPhase`, remplacer le calcul de `targetSeed`. Plusieurs salves reçues par la même compagnie ont déjà été regroupées à cette étape.

```csharp
            ulong targetSeed = TargetSeed(seed, i);
```

## 3. tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs

**Bloc 8** · [ligne 99](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L99)

À la fin de la signature de `CreateScenario`, remplacer la ligne du paramètre `sectorFeatures`. Les appels existants conservent leurs valeurs par défaut.

```csharp
        SectorFeature sectorFeatures = SectorFeature.None,
        bool secondShooter = false,
        double woundedProbability = 0,
        double testRadius = 10)
```

**Bloc 9** · [ligne 107](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L107)

Remplacer la création de `french` dans `CreateScenario`. Le paramètre `withReserve` ajoute une seconde compagnie physique au bataillon de test.

```csharp
        var french = MakeDivision(france, province, withReserve: secondShooter);
```

**Bloc 10** · [avant la ligne 184](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L184)

Insérer avant la création de `perception` dans `CreateScenario`. La troisième compagnie est déployée après les deux premières, uniquement pour T5.

```csharp
        if (secondShooter)
        {
            // Les cibles des trois événements doivent se succéder dans l’ordre B, A, B.
            var extra = battle.DeployCompany(french.Battalions[0].Companies[1],
                sector, CompanyDeploymentRole.FrontLine);
            geometry.PlaceCompany(extra, new TacticalPoint(0, 10, 100),
                facingDegrees: 90, frontageMeters: 20);
            battle.PersonnelExposure.Set(extra, new TacticalPersonnelExposure(25, 0, 75, 20));
        }

```

**Bloc 11** · [ligne 210](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L210)

Dans le profil de test, remplacer la ligne du rayon. Ce paramètre permet d’employer un second réglage pour T5 et T8 sans modifier les profils du jeu.

```csharp
                effectiveTargetRadiusMeters: testRadius),
```

**Bloc 12** · [ligne 216](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L216)

Dans le constructeur de `TacticalPersonnelEffectProfile` de la même méthode, remplacer uniquement la ligne de la probabilité de blessure.

```csharp
                woundedUnavailableProbability: woundedProbability),
```

**Bloc 13** · [avant la ligne 613](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L613)

Ajouter T1 à T4 avant le `[Fact]` de `Tick_AutomaticallyExecutesCompleteTacticalPipeline`. Le seuil de corrélation est une borne de régression sur cet échantillon fixe.

```csharp
    // T1 et T2. On compare des suites prolongées. Un événement réel
    // peut n'avoir besoin que du premier nombre de sa suite.
    [Fact]
    public void EncounterSalvoStreamsDoNotOverlap() =>
        CheckStreams(TacticalDirectFireSystem.SalvoSeed);

    [Fact]
    public void EncounterTargetStreamsDoNotOverlap() =>
        CheckStreams(TacticalDirectFireSystem.TargetSeed);

    private static void CheckStreams(Func<ulong, int, ulong> derive)
    {
        for (int i = 0; i < 168; i++)
        {
            ulong phase = DeterministicRandom.Hash(12345, i);
            var seen = new HashSet<ulong>();
            for (int rank = 0; rank < 3; rank++)
            {
                ulong state = derive(phase, rank);
                for (int draw = 0; draw < 8; draw++)
                    Assert.True(seen.Add(DeterministicRandom.NextUInt64(ref state)));
            }
        }
    }

    [Fact]
    public void EncounterSeedsKeepFirstRankAndSeparateDomains()
    {
        // Même entrée pour isoler l'effet du domaine.
        const ulong seed = 42;
        Assert.Equal(seed, TacticalDirectFireSystem.SalvoSeed(seed, 0));
        Assert.Equal(seed, TacticalDirectFireSystem.TargetSeed(seed, 0));
        for (int rank = 1; rank <= 2; rank++)
        {
            Assert.Equal(DeterministicRandom.Hash(seed, 0x53414C56, rank),
                TacticalDirectFireSystem.SalvoSeed(seed, rank));
            Assert.Equal(DeterministicRandom.Hash(seed, 0x45464654, rank),
                TacticalDirectFireSystem.TargetSeed(seed, rank));
        }
    }

    [Fact]
    public void EncounterNeighbouringBinomialSamplesAreWeaklyCorrelated()
    {
        // Un défaut de dépendance peut laisser les deux moyennes intactes.
        const int count = 100_000;
        double sx = 0, sy = 0, xx = 0, yy = 0, xy = 0;
        for (int i = 0; i < count; i++)
        {
            ulong phase = DeterministicRandom.Hash(12345, i);
            double x = TacticalImpactResolver.SampleBinomial(40, 0.1,
                TacticalDirectFireSystem.SalvoSeed(phase, 0));
            double y = TacticalImpactResolver.SampleBinomial(40, 0.1,
                TacticalDirectFireSystem.SalvoSeed(phase, 1));
            sx += x;
            sy += y;
            xx += x * x;
            yy += y * y;
            xy += x * y;
        }

        double r = (count * xy - sx * sy)
            / Math.Sqrt((count * xx - sx * sx) * (count * yy - sy * sy));
        Assert.InRange(sx / count, 3.96, 4.04);
        Assert.InRange(sy / count, 3.96, 4.04);
        Assert.InRange(Math.Abs(r), 0, 0.02);
    }

```

**Bloc 14** · [avant la ligne 613](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L613)

Ajouter T5 et T6 à la suite du bloc précédent, toujours avant le même `[Fact]`.

```csharp
    [Fact]
    public void EncounterTargetsFollowFirstAppearanceByReference()
    {
        var s = CreateScenario(secondShooter: true, killedProbability: 0.3, testRadius: 1);
        s.Signatures.Set(s.French, new TacticalUnitSignature(
            TacticalActivity.Stationary, TacticalConcealment.None));
        Assert.Equal(s.French.Company.Id, s.German.Company.Id);
        // Éviter les probabilités égales à 0 ou 1 dans ce témoin de dérivation.
        s.Battle.PersonnelExposure.Set(s.French, new TacticalPersonnelExposure(25, 75, 0, 5));
        s.Battle.PersonnelExposure.Set(s.German, new TacticalPersonnelExposure(25, 75, 0, 100));
        s.Engine.Tick();

        var fire = s.Battle.DirectFire;
        var contacts = fire.LastPersonnelPhase!;
        var effects = fire.LastPersonnelEffectsPhase!;
        Assert.Collection(contacts.Events,
            e => Assert.Same(s.German, e.RealTarget),
            e => Assert.Same(s.French, e.RealTarget),
            e => Assert.Same(s.German, e.RealTarget));
        Assert.Collection(contacts.Targets,
            t => Assert.Same(s.German, t.Target),
            t => Assert.Same(s.French, t.Target));
        Assert.Equal(contacts.Events[0].ContactEvents + contacts.Events[2].ContactEvents,
            contacts.Targets[0].ContactEvents);

        // Vérifier aussi les deux appels réels, au-delà des méthodes de dérivation.
        for (int i = 0; i < contacts.Events.Count; i++)
        {
            var e = contacts.Events[i];
            ulong seed = TacticalDirectFireSystem.SalvoSeed(contacts.Seed, i);
            Assert.Equal(TacticalImpactResolver.SampleBinomial(
                e.RoundsExpended, e.ProbabilityPerRound, seed), e.ContactEvents);
        }
        Assert.Equal(2, effects.Targets.Count);
        for (int i = 0; i < contacts.Targets.Count; i++)
        {
            ulong seed = TacticalDirectFireSystem.TargetSeed(effects.Seed, i);
            Assert.Equal(TacticalPersonnelEffectResolver.Resolve(contacts.Targets[i],
                new TacticalPersonnelEffectProfile(0.3, 0), seed), effects.Targets[i]);
        }
    }

    [Fact]
    public void EncounterExtraCapturesLeaveTheReplayUnchanged()
    {
        using var first = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        using var replay = TacticalPlaytestFactory.CreateProvincePlaytest(encounter: true);
        Assert.True(first.IsActive);
        Assert.Null(first.LastEncounter);
        Assert.Null(replay.LastEncounter);
        for (int hour = 1; hour <= 32 && first.IsActive; hour++)
        {
            // Seule la deuxième partie reçoit ces lectures entre les heures.
            _ = replay.Capture();
            _ = replay.CaptureOverview();
            first.Advance();
            replay.Advance();
            var report = Assert.IsType<TacticalEncounterReport>(first.LastEncounter);
            Assert.Equal(hour, report.Hour);
            Assert.Equal(report, replay.LastEncounter);
            Assert.Equal(first.IsActive, replay.IsActive);
            Assert.Equal(first.Tracking.Position, replay.Tracking.Position);
            Assert.Equal(first.CaptureOverview().Markers.ToArray(),
                replay.CaptureOverview().Markers.ToArray());
        }
    }

```

**Bloc 15** · [avant la ligne 613](../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L613)

Terminer avec la lecture commune et T7 à T9. Les réglages de ces cas isolés ne sortent pas des tests.

```csharp
    // Même lecture que dans la rencontre, alimentée par les phases du vrai tick.
    private static TacticalEncounterReport ReadEncounter(Scenario s)
    {
        var fire = s.Battle.DirectFire;
        long hour = s.Engine.Clock.CurrentHour;
        Assert.Equal(hour, fire.LastPersonnelPhase?.Hour);
        Assert.Equal(hour, fire.LastPersonnelEffectsPhase?.Hour);
        var capture = TacticalEncounterHour.Capture(hour, s.FrenchDivision, s.GermanDivision,
            s.Orchestrator.LastResult, fire.LastPhase, fire.LastCasualtyPhase);
        Assert.NotNull(capture);
        return capture.Report;
    }

    [Fact]
    public void EncounterRealLossesReachTheCompanyExactlyOnce()
    {
        var s = CreateScenario(killedProbability: 0.3, woundedProbability: 0.4);
        var pool = s.German.Company.Composition!.Manpower;
        int before = pool.Current;
        s.Engine.Tick();

        var fire = s.Battle.DirectFire;
        var contact = Assert.Single(fire.LastPersonnelPhase!.Events);
        var effect = Assert.Single(fire.LastPersonnelEffectsPhase!.Targets);
        var applied = Assert.Single(fire.LastCasualtyPhase!.Companies);
        Assert.Same(s.German, contact.RealTarget);
        Assert.Same(s.German, effect.Target);
        Assert.Same(s.German, applied.Target);
        Assert.True(contact.ContactEvents > 0);
        Assert.Equal(contact.ContactEvents, effect.ContactEvents);
        Assert.True(effect.Killed > 0 && effect.WoundedUnavailable > 0);
        Assert.Equal(effect.Killed, applied.Casualties.KilledInAction);
        Assert.Equal(effect.WoundedUnavailable, applied.Casualties.WoundedInAction);
        int expected = before - effect.Killed - effect.WoundedUnavailable;
        Assert.Equal((before, expected), (applied.AvailableBefore, applied.AvailableAfter));
        Assert.Equal(expected, pool.Current);
        var report = ReadEncounter(s);
        Assert.Equal(expected, report.Amber.Available);
        Assert.Equal(report, ReadEncounter(s));
        Assert.Equal(expected, pool.Current);
    }

    [Fact]
    public void EncounterThreeGroupsReachOnlyTheAffectedDivision()
    {
        // Répartition propre au test, pour exercer les trois groupes en une heure.
        var s = CreateScenario(killedProbability: 0.3, woundedProbability: 0.4, testRadius: 1,
            defenseProfile: new TacticalDefenseProfile(1, 1, 1, 0, 0, 0,
                shelterInterceptionFraction: 0, reserveDepthMeters: 3, reserveDefiladeFraction: 0));
        s.Battle.PersonnelExposure.Set(s.German, new TacticalPersonnelExposure(25, 35, 40, 200));
        s.Engine.Tick();

        var fire = s.Battle.DirectFire;
        var e = Assert.Single(fire.LastPersonnelEffectsPhase!.Targets);
        Assert.True(e.Killed + e.WoundedUnavailable > 0);
        Assert.True(e.Sheltered.TotalOperationalCasualties > 0);
        Assert.True(e.Reserve.TotalOperationalCasualties > 0);
        int killed = e.Killed + e.Sheltered.Killed + e.Reserve.Killed;
        int wounded = e.WoundedUnavailable + e.Sheltered.WoundedUnavailable + e.Reserve.WoundedUnavailable;
        int remaining = 100 - killed - wounded;
        var a = Assert.Single(fire.LastCasualtyPhase!.Companies);
        Assert.Equal(e.Sheltered.TotalOperationalCasualties, a.ShelteredLosses);
        Assert.Equal(e.Reserve.TotalOperationalCasualties, a.ReserveLosses);
        Assert.Equal((killed, wounded), (a.Casualties.KilledInAction, a.Casualties.WoundedInAction));
        var result = s.Orchestrator.LastResult!.Value;
        Assert.Equal((killed, wounded), (result.Killed, result.Wounded));
        var totals = s.GermanDivision.GetCurrentResourceTotals().Personnel;
        Assert.Equal((killed, wounded, remaining),
            (totals.KilledInAction, totals.WoundedUnavailable, totals.Available));
        Assert.Equal(remaining, s.German.Company.Composition!.Manpower.Current);
        var report = ReadEncounter(s);
        Assert.Equal(new TacticalSideReport(1, 1, 0, 0, 100), report.Azure);
        Assert.Equal(new TacticalSideReport(0, 0, killed, wounded, remaining), report.Amber);
    }

    [Fact]
    public void EncounterSalvoCanLeaveBothSidesIntact()
    {
        // Le témoin produit des contacts sans incapacité durable.
        var s = CreateScenario(killedProbability: 0);
        s.Engine.Tick();
        var fire = s.Battle.DirectFire;
        Assert.Single(fire.LastPhase!.Events);
        Assert.True(Assert.Single(fire.LastPersonnelPhase!.Events).ContactEvents > 0);
        Assert.Equal(0, Assert.Single(fire.LastPersonnelEffectsPhase!.Targets).TotalOperationalCasualties);
        Assert.Equal(0, Assert.Single(fire.LastCasualtyPhase!.Companies).Casualties.Total);
        var report = ReadEncounter(s);
        Assert.Equal(new TacticalSideReport(1, 1, 0, 0, 100), report.Azure);
        Assert.Equal(new TacticalSideReport(0, 0, 0, 0, 100), report.Amber);
        Assert.Equal(report, ReadEncounter(s));
        Assert.Equal(100, s.German.Company.Composition!.Manpower.Current);
    }

```

## 4. Vérification des blocs et de la saisie

**12 décembre 2026 · Debian WSL · SDK 10.0.401 · Release.** Dans une archive de `b7c3aca` complétée par les blocs ci-dessus, le build donne 0 avertissement et 0 erreur. Les 9 nouveaux tests, les 181 tests ciblés qui les comprennent et les 1 198 tests de la solution passent, aucun ignoré. La [Reprise](ETAT_PROJET.md) consigne la vérification indépendante des fichiers saisis, avec les mêmes résultats avant et après restauration des mutations.

### Mutations jetables

Les 21 mutations ont compilé et ont été détectées par xUnit. Aucune survivante. Chaque modification est isolée puis retirée. M12 et M13 ont été rejouées après correction du repérage des fins de ligne dans le script temporaire. T1 et T4 détectent la même mutation M01, comptée une seule fois.

| Test | Modification à introduire dans la copie et raison de l’échec |
| --- | --- |
| T1 · `EncounterSalvoStreamsDoNotOverlap` | M01. Dans `SalvoSeed`, rétablir `unchecked(seed + (ulong)index * 0x9E3779B97F4A7C15UL)`. Sur trois rangs, les huit premiers nombres de chaque suite ne doivent pas se répéter dans le témoin. |
| T2 · `EncounterTargetStreamsDoNotOverlap` | M02. Même substitution dans `TargetSeed`. Le second contrôle protège la dérivation par cible indépendamment de celle des salves. |
| T3 · `EncounterSeedsKeepFirstRankAndSeparateDomains` | M03. Utiliser « SALV » dans `TargetSeed`. M04 puis M05. Renvoyer `seed + 1` au rang zéro, d’abord pour les salves puis pour les cibles. |
| T4 · `EncounterNeighbouringBinomialSamplesAreWeaklyCorrelated` | M01. Les deux moyennes restent proches de 4, mais la corrélation dépasse la borne. |
| T5 · `EncounterTargetsFollowFirstAppearanceByReference` | M06 et M07. Passer directement `seed` à la place du résultat de chaque dérivation, une à la fois. M08. Insérer les nouvelles cibles en tête. M09. Chercher la première cible de même numéro local pour le cumul. M10. Conserver le cumul précédent sans ajouter la dernière salve. |
| T6 · `EncounterExtraCapturesLeaveTheReplayUnchanged` | M11. Faire avancer la partie dans `Capture()`. M21. À la première capture, remplacer la graine de base utilisée par l’orchestrateur par `DeterministicRandom.Hash(baseSeed, 1)`. Le bilan diverge à H2 pour M21. |
| T7 · `EncounterRealLossesReachTheCompanyExactlyOnce` | M12 et M13. Supprimer puis, séparément, doubler [le débit physique](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelCasualtyApplier.cs#L166). |
| T8 · `EncounterThreeGroupsReachOnlyTheAffectedDivision` | M14. Omettre les tués de la réserve. M15. Mettre les pertes à l’abri à zéro dans le rapport. M16. Inverser les divisions à la lecture. M17. Compter deux fois les blessés. M18. Mettre à zéro le total des tués de l’orchestrateur. |
| T9 · `EncounterSalvoCanLeaveBothSidesIntact` | M19. Imposer un tué à partir d’une personne atteinte. M20. Retirer un homme à chaque lecture du bilan. Le cas témoin doit conserver tous ses disponibles. |

### Résultats sur les tirages

T4 compare 100 000 paires de tirages binomiaux de paramètres `n = 40` et `p = 0,1`. Chaque paire utilise `DeterministicRandom.Hash(12345, i)` pour `i` de 0 à 99 999 et les rangs 0 et 1. La recette a aussi recalculé la série avec l’ancienne formule.

| Dérivation | Moyenne au rang 0 | Moyenne au rang 1 | Corrélation de Pearson |
| --- | ---: | ---: | ---: |
| Ancien pas | 3,99506 | 4,00126 | 0,75265 |
| Hachage après le premier rang | 3,99506 | 3,99778 | 0,00581 |

**Limite du rang zéro.** Le contrôle porte sur les rangs voisins. Dans chaque phase, le rang zéro garde la graine reçue de [l’orchestrateur](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L572). À la lecture du code, les deux masques XOR appliqués en ordre inverse donnent ainsi la même graine pour [les contacts de réserve de la première salve](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelContactResolver.cs#L175) et [le décompte des personnes distinctes en ligne de la première cible](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelEffectResolver.cs#L138). Il faudrait que les deux opérations consomment des tirages pour que cela influe sur le résultat. [Sans contact, le décompte s’arrête immédiatement](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelEffectResolver.cs#L45). Ce cas ne peut donc pas expliquer le zéro de la rencontre standard. Le lot conserve la compatibilité demandée au rang zéro et ne garantit pas l’indépendance entre toutes les phases.

### Recette de la rencontre en copie instrumentée

1. Créer une partie neuve avec [`CreateProvincePlaytest(encounter: true)`](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L103). Vérifier que le bilan est absent à H0. Appeler [`Advance()`](../src/WoF.Simulation/Military/Combat/Tactical/TacticalAdvancePlaytest.cs#L317) une fois par heure jusqu’à H168. Recommencer à l’identique, puis une troisième fois en intercalant `Capture()` et `CaptureOverview()` avant chaque avance. Faire aussi une partie témoin avec `encounter: false`.
2. Dans la copie seulement, lire l’orchestrateur et la bataille de la démo. Contrôler les heures de toutes les phases lues. Rapprocher les cibles par référence dans chaque bataille et comparer entre parties les valeurs en ordre de déploiement. Relever les événements, les trois groupes, les conséquences, les pertes, les effectifs, la cohésion, les missions, les demandes, les positions et les deux colonnes du bilan. Vérifier la variation physique de chaque compagnie, puis les agrégats de sa division.
3. Pour les variantes, remplacer uniquement la graine fournie à [`CreateDefault` dans le rattachement](../src/WoF.Simulation/Military/Combat/EngagementSystem.cs#L1760) par `DeterministicRandom.Hash(baseSeed, i)` pour `i` de 1 à 16. Reconstruire la rencontre à chaque fois. Ne changer ni le terrain ni les placements ni les probabilités. Ces sondes restent extérieures au dépôt.

Les trois parties standard ont donné les mêmes relevés à chaque heure avec la graine de combat `16519524731434421736`. Sur les 168 heures, 336 salves et 1 794 coups comptabilisés, aucun contact individuel et aucune perte. Le témoin d’avance a enregistré zéro salve. Dans les deux scénarios, la réserve est arrivée à H11.

Sur les 16 autres graines, 9 parties n’ont donné aucun contact individuel, 1 a donné un contact sans perte et 6 ont donné des pertes. Les 4 tués et 4 blessés au total se retrouvent dans les applications, les effectifs et les bilans. Avec `i = 2`, les pertes apparaissent à H54, H98 et H168. Ce sont des témoins pour cette version, sans échéance imposée au moteur.

**Interprétation d’A4.** Pour chaque événement de la partie standard, additionner les probabilités marginales des trois groupes données par [TacticalPersonnelContactResolver.cs:177–189](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelContactResolver.cs#L177). En notant cette somme `p` et le nombre de coups `n`, la somme des `n × p` vaut 0,5087 contact attendu sur le parcours observé. À probabilités fixées, sous l’hypothèse de tirages indépendants, le produit des `(1 − p)ⁿ` donne environ 60,1 % de chances de n’avoir **aucun contact individuel**. C’est un repère théorique conditionnel. La probabilité de n’avoir aucune perte inclut aussi les contacts sans incapacité. Aucune anomalie de propagation observée sur ces essais. Le calibrage historique reste ouvert.

### Vérification de la saisie et commandes de reproduction

Repartir d’une nouvelle archive Git, y reporter les deux fichiers C# saisis et les comparer aux blocs. Depuis cette copie, sous Debian WSL avec le SDK de `global.json`, utiliser les commandes suivantes. L’option `--no-restore` du build ne convient qu’après une restauration dans cette copie.

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~TacticalHourlyCombatOrchestratorTests.Encounter'
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~TacticalHourlyCombatOrchestratorTests|FullyQualifiedName~EngagementBattleAttachmentTests|FullyQualifiedName~TacticalBinomialSamplingTests|FullyQualifiedName~TacticalPersonnelContactTests|FullyQualifiedName~TacticalPersonnelEffectsTests|FullyQualifiedName~DeterministicRandomTests'
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Sur les sources saisies, les 21 mutations ont chacune provoqué les échecs prévus. La recette instrumentée a reproduit les résultats ci-dessus dans une copie séparée. Après restauration, les 328 empreintes SHA-256 de la copie de test ont été contrôlées et les deux fichiers C# comparés octet par octet à la saisie. Le build Release et les trois suites sont passés de nouveau. Le rendu natif Windows et les décisions sur A1, A2, A5, A6 et A7 restent hors de ce lot.

## 5. Complément à saisir dans Journaux_Dev.md

Dans [l’entrée « Client — Premier affrontement observable Azur–Ambre »](../Journaux_Dev.md#L9289), conserver le titre **Correctifs Post build et tests** déjà présent [ligne 9311](../Journaux_Dev.md#L9311) et le paragraphe sur les losanges. Après ce paragraphe, ajouter une ligne vide puis le bloc suivant. Conserver la ligne `# COMMIT #` existante en l’état. Le correctif prolonge la même entrée.

```markdown
**Audit Azur–Ambre · A3 et A4 — Tirages et bilans horaires**

L’audit de `b7c3aca` a mis en évidence un décalage d’un tirage entre deux suites voisines. Le pas utilisé pour espacer les graines était aussi celui du générateur. Une seconde question concernait le bilan resté à zéro pendant la rencontre. Il fallait suivre un cas de pertes réelles du début à la fin pour vérifier leur prise en compte.

Dans `TacticalDirectFireSystem`, `SalvoSeed` et `TargetSeed` conservent la graine du premier événement de leur phase. Pour les suivants, `DeterministicRandom.Hash` mélange la graine, un domaine propre aux salves ou aux conséquences et le rang. Les tirages voisins ne démarrent plus systématiquement à un pas d’écart.

`ResolvePersonnelLastPhase` cumule les contacts des trois groupes dans un dictionnaire indexé par référence de déploiement. La liste `targetOrder` garde l’ordre de première apparition des cibles. Deux compagnies de même numéro restent distinctes et les salves reçues par une même compagnie ne lui donnent qu’un rang. `ResolvePersonnelEffectsLastPhase` utilise ce rang pour calculer les conséquences.

Les tests suivent les phases du cycle horaire jusqu’au débit du personnel par `TacticalPersonnelCasualtyApplier`. Ils rapprochent cette variation des totaux de `Division.GetCurrentResourceTotals()` et du bilan lu par `TacticalEncounterHour.Capture`. Une salve peut ne produire aucun contact individuel et un contact peut rester sans incapacité durable. Les probabilités de la rencontre restent inchangées.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `EncounterSalvoStreamsDoNotOverlap` | Détecter la reprise des nombres d’une salve voisine. |
| `EncounterTargetStreamsDoNotOverlap` | Vérifier les suites attribuées aux cibles distinctes. |
| `EncounterSeedsKeepFirstRankAndSeparateDomains` | Préserver le premier rang et vérifier les deux domaines de hachage aux rangs suivants. |
| `EncounterNeighbouringBinomialSamplesAreWeaklyCorrelated` | Détecter une dépendance que les moyennes seules peuvent masquer. |
| `EncounterTargetsFollowFirstAppearanceByReference` | Suivre trois événements vers deux cibles de même numéro et vérifier les graines réellement utilisées. |
| `EncounterExtraCapturesLeaveTheReplayUnchanged` | Comparer heure par heure deux rencontres avec un nombre différent de lectures. |
| `EncounterRealLossesReachTheCompanyExactlyOnce` | Retrouver les pertes du tick dans la compagnie physique et vérifier la stabilité des lectures. |
| `EncounterThreeGroupsReachOnlyTheAffectedDivision` | Comparer les pertes des trois groupes aux totaux horaires et au bilan de la bonne division. |
| `EncounterSalvoCanLeaveBothSidesIntact` | Conserver les effectifs quand les contacts restent sans incapacité durable. |
```
