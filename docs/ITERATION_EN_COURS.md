# WoF — Lot d’hygiène · Indépendance des graines de phases PRNG (A-03) et clôture `d6469b0`

[Reprise](ETAT_PROJET.md) · [Décision du 12–13 décembre 2026](CONCEPTION_CHAMP_DE_BATAILLE.md#L288) · [Règle de déterminisme](CONCEPTION_WOF.md)

**Départ `d6469b0dfec70a8b7f5d15e4bc4d5d5c4331a21b`** sur `Combat_Refonte_Universel`. Le guide du lot 2/2 précédent reste consultable avec `git show d6469b0:docs/ITERATION_EN_COURS.md`.

## 1. Saisie et comportement attendu

Le créateur a validé le 13 décembre 2026 ce lot d’hygiène de six fichiers, avant d’aborder le rapatriement des missions de bataillon sur grands secteurs et du décrochage collectif dans le moteur générique (Étape 1).

Saisir les cinq blocs C# des §2 et §3 puis la mise à jour du journal du §5. Le présent guide, la Reprise ([ETAT_PROJET.md](ETAT_PROJET.md)) et la conception du champ de bataille ([CONCEPTION_CHAMP_DE_BATAILLE.md](CONCEPTION_CHAMP_DE_BATAILLE.md)) sont déjà mis à jour. Aucun fichier à créer. Conserver les imports, l’encodage et les fins de ligne de chaque fichier.

Les numéros de ligne désignent **le commit de départ (`d6469b0`)**. Après les premières insertions, suivre les repères textuels.

**Problème corrigé (A-03).** Dans [TacticalHourlyCombatOrchestrator.cs:572–597](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L572), les deux phases horaires étaient jusqu’ici amorcées par :

- `phaseSeed = unchecked(_settings.BaseSeed + (ulong)hour * 0x9E3779B97F4A7C15UL)` ;
- phase contacts : `phaseSeed ^ 0xA0761D6478BD642FUL` (`C1`) ;
- phase effets : `phaseSeed ^ 0xE7037ED1A0B428DBUL` (`C2`).

Or les résolveurs conservent la graine telle quelle au rang zéro (`SalvoSeed(seed, 0) == seed`, `TargetSeed(seed, 0) == seed`) et appliquent eux-mêmes `^ C1` et `^ C2` dans [TacticalPersonnelContactResolver.cs:168,175](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelContactResolver.cs#L168) et [TacticalPersonnelEffectResolver.cs:138,145](../src/WoF.Simulation/Military/Combat/Tactical/TacticalPersonnelEffectResolver.cs#L138). Deux défauts en résultaient au rang zéro :

1. **Collision inter-phases** : `(phaseSeed ^ C1) ^ C2 == (phaseSeed ^ C2) ^ C1`, donc le flux `Salvo0.Sheltered` et le flux `Target0.Killed` partageaient exactement la même suite (`r = 1,00000`).
2. **Corrélation inter-heures** : `(phaseSeed ^ C2) ^ C2 == phaseSeed`, qui avance par pas `Gamma = 0x9E3779B97F4A7C15UL` identique à celui de [DeterministicRandom.cs:17–26](../src/WoF.Simulation/Core/DeterministicRandom.cs#L17). Les tirages `Target0.Killed` des heures `H` et `H + 1` se chevauchaient avec un décalage d’un rang (`r = 0,75504` sur 100 000 paires).

**Règle retenue.** `TacticalHourlyCombatOrchestrator` dérive désormais chaque graine de phase horaire via `DeterministicRandom.Hash(_settings.BaseSeed, domaine, hour)`, avec deux domaines distincts :

- `PersonnelContactsPhaseDomain = 0x434E5443` (`« CNTC »`) via `PersonnelContactsPhaseSeed(baseSeed, hour)` ;
- `PersonnelEffectsPhaseDomain = 0x45464650` (`« EFFP »`) via `PersonnelEffectsPhaseSeed(baseSeed, hour)`.

Les dérivations internes des résolveurs (`SalvoSeed(seed, 0) == seed`, `TargetSeed(seed, 0) == seed`, domaines `SALV` et `EFFT`), les probabilités et le déterminisme restent inchangés. Comme prévu par [CONCEPTION_CHAMP_DE_BATAILLE.md:288](CONCEPTION_CHAMP_DE_BATAILLE.md#L288), les valeurs exactes de tirage d’une version à l’autre peuvent changer : un seul test existant (`ExposureAfterPartialOrTotalLossIsCompletedBeforeTheNextFire`) fixait le nombre de coups pour atteindre 24 puis 25 exposés à H2 sur la graine 12345 ; le bloc 4 ajuste ses deux `[InlineData]` pour conserver exactement la couverture perte partielle (23 tués sur 25, `nextExposed = 19`) et perte totale (25 tués sur 25, `nextExposed = 18`).

## 2. src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs

### Bloc 1 · Importer `WoF.Simulation.Core`

[TacticalHourlyCombatOrchestrator.cs:2](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L2) · **Avant la ligne 2** (`using WoF.Simulation.Diplomacy;`). Rend `DeterministicRandom.Hash` accessible dans l’orchestrateur.

```csharp
using WoF.Simulation.Core;
```

### Bloc 2 · Dériver les graines de phases par domaine haché

[TacticalHourlyCombatOrchestrator.cs:366](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L366) · **Avant la ligne 366** (juste avant le commentaire XML de `ValidateCanRun(long hour)`). Ajoute les deux domaines `CNTC` / `EFFP` et leurs méthodes `internal static`.

```csharp
    // Chaque phase horaire utilise un domaine de hachage propre.
    // Évite l'annulation XOR et le décalage Gamma au rang zéro entre phases et heures.
    private const long PersonnelContactsPhaseDomain = 0x434E5443; // « CNTC »
    private const long PersonnelEffectsPhaseDomain = 0x45464650;  // « EFFP »

    internal static ulong PersonnelContactsPhaseSeed(ulong baseSeed, long hour) =>
        DeterministicRandom.Hash(baseSeed, PersonnelContactsPhaseDomain, hour);

    internal static ulong PersonnelEffectsPhaseSeed(ulong baseSeed, long hour) =>
        DeterministicRandom.Hash(baseSeed, PersonnelEffectsPhaseDomain, hour);
```

### Bloc 3 · Utiliser les graines hachées dans `Run(long hour)`

[TacticalHourlyCombatOrchestrator.cs:572–597](../src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs#L572) · **Remplacer les lignes 572 à 597** (depuis `ulong phaseSeed = unchecked(` jusqu’à `seed: phaseSeed ^ 0xE7037ED1A0B428DBUL);`). Supprime l’addition `BaseSeed + hour * Gamma` et les XOR manuels.

```csharp
        // 4. Contacts entre projectiles et personnel.
        var contactsMark = timer?.Start();

        _battle.DirectFire.ResolvePersonnelLastPhase(
            _settings.Hit,
            _settings.Defense,
            seed: PersonnelContactsPhaseSeed(_settings.BaseSeed, hour));

        if (contactsMark is { } contactsStart)
        {
            timer!.Stop(
                TacticalBenchmarkPhase.PersonnelContacts,
                contactsStart);
        }

        // 5. Calcul des effets humains.
        var effectsMark = timer?.Start();

        _battle.DirectFire.ResolvePersonnelEffectsLastPhase(
            _settings.Effects,
            seed: PersonnelEffectsPhaseSeed(_settings.BaseSeed, hour));
```

## 3. tests/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs

### Bloc 4 · Recaler le témoin de complément horaire sur les nouvelles graines

[TacticalHourlyCombatOrchestratorTests.cs:348–359](../src/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L348) · **Remplacer les lignes 348 à 359**. Avec les graines hachées à H2 (graine 12345, 8 armes), 64 coups donnent une perte partielle de 23 exposés sur 25 (`nextExposed = (100 - 23) / 4 = 19`) et 96 coups atteignent la perte totale des 25 exposés (`nextExposed = (100 - 25) / 4 = 18`).

```csharp
    // Complément horaire à partir de la répartition courante.
    [Theory]
    [InlineData(8, 23, 19)]
    [InlineData(12, 25, 18)]
    public void ExposureAfterPartialOrTotalLossIsCompletedBeforeTheNextFire(
        int roundsPerWeapon,
        int firstKilled,
        int nextExposed)
    {
        // H=2, graine de l'aide 12345 et 8 armes. Le tir atteint
        // 23 exposés avec 64 coups et les 25 exposés avec 96 coups.
```

### Bloc 5 · Ajouter les 4 tests d’indépendance des graines de phase

[TacticalHourlyCombatOrchestratorTests.cs:692](../src/WoF.Simulation.Tests/Combat/Tactical/TacticalHourlyCombatOrchestratorTests.cs#L692) · **Avant la ligne 692** (après `EncounterNeighbouringBinomialSamplesAreWeaklyCorrelated`, juste avant `[Fact]` de `EncounterTargetsFollowFirstAppearanceByReference`).

```csharp
    [Fact]
    public void HourlyPhaseSeedsUseDistinctHashedDomains()
    {
        const ulong baseSeed = 42;
        const ulong highBitBase = baseSeed ^ (1UL << 62);
        const long hour = 7;
        const long highBitHour = hour | (1L << 60);

        ulong contacts = TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, hour);
        ulong effects = TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour);

        Assert.Equal(DeterministicRandom.Hash(baseSeed, 0x434E5443, hour), contacts);
        Assert.Equal(DeterministicRandom.Hash(baseSeed, 0x45464650, hour), effects);
        Assert.NotEqual(contacts, effects);
        Assert.NotEqual(contacts, TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(highBitBase, hour));
        Assert.NotEqual(contacts, TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, highBitHour));
        Assert.NotEqual(effects, TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(highBitBase, hour));
        Assert.NotEqual(effects, TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, highBitHour));
    }

    [Fact]
    public void RankZeroContactAndEffectStreamsDoNotCollideAcrossPhases()
    {
        // Vérifie l'absence de collision au rang zéro avec les constantes XOR des resolveurs.
        const ulong baseSeed = 12345;
        const ulong c1 = 0xA0761D6478BD642FUL;
        const ulong c2 = 0xE7037ED1A0B428DBUL;
        const ulong c3 = 0x8EBC6AF09C88C6E3UL;

        for (long hour = 1; hour <= 168; hour++)
        {
            ulong salvo0 = TacticalDirectFireSystem.SalvoSeed(
                TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, hour), 0);
            ulong target0 = TacticalDirectFireSystem.TargetSeed(
                TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour), 0);

            ulong[] starts =
            [
                salvo0, salvo0 ^ c1, salvo0 ^ c2,
                target0 ^ c1, target0 ^ c2, target0 ^ c3
            ];

            var seen = new HashSet<ulong>();
            foreach (ulong start in starts)
            {
                ulong state = start;
                for (int draw = 0; draw < 8; draw++)
                    Assert.True(seen.Add(DeterministicRandom.NextUInt64(ref state)));
            }
        }
    }

    [Fact]
    public void RankZeroConsecutiveHourKilledStreamsAreWeaklyCorrelated()
    {
        const ulong baseSeed = 12345;
        const ulong c2 = 0xE7037ED1A0B428DBUL;
        const int count = 100_000;
        double sx = 0, sy = 0, xx = 0, yy = 0, xy = 0;

        for (long hour = 1; hour <= count; hour++)
        {
            ulong a = TacticalDirectFireSystem.TargetSeed(
                TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour), 0) ^ c2;
            ulong b = TacticalDirectFireSystem.TargetSeed(
                TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, hour + 1), 0) ^ c2;
            double x = TacticalImpactResolver.SampleBinomial(40, 0.1, a);
            double y = TacticalImpactResolver.SampleBinomial(40, 0.1, b);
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

    [Fact]
    public void RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases()
    {
        var s = CreateScenario(killedProbability: 0.3, woundedProbability: 0.3);
        const ulong baseSeed = 12345;

        s.Engine.Tick();
        long h1 = s.Engine.Clock.CurrentHour;
        ulong c1 = s.Battle.DirectFire.LastPersonnelPhase!.Seed;
        ulong e1 = s.Battle.DirectFire.LastPersonnelEffectsPhase!.Seed;
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, h1), c1);
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, h1), e1);
        Assert.NotEqual(c1, e1);

        s.Engine.Tick();
        long h2 = s.Engine.Clock.CurrentHour;
        ulong c2 = s.Battle.DirectFire.LastPersonnelPhase!.Seed;
        ulong e2 = s.Battle.DirectFire.LastPersonnelEffectsPhase!.Seed;
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelContactsPhaseSeed(baseSeed, h2), c2);
        Assert.Equal(TacticalHourlyCombatOrchestrator.PersonnelEffectsPhaseSeed(baseSeed, h2), e2);
        Assert.NotEqual(c1, c2);
        Assert.NotEqual(e1, e2);
    }
```

## 4. Vérifier les blocs puis la saisie

### Vérification préalable en copie de travail isolée

**Contrôle du 13 décembre 2026 avant saisie.** Dans une archive Git de `d6469b0` complétée par les cinq blocs C# ci-dessus sous Debian WSL, SDK 10.0.401 de [global.json](../global.json) :

| Vérification des blocs | Résultat dans la copie |
|---|---|
| Compilation Release de la solution | 0 avertissement, 0 erreur |
| 4 nouveaux tests d’indépendance PRNG | 4 réussis, 0 échoué, 0 ignoré |
| Classe `TacticalHourlyCombatOrchestratorTests` | 94 réussis, 0 échoué, 0 ignoré |
| Suite complète `PrototypeWoF.slnx` | 1 216 réussis, 0 échoué, 0 ignoré |
| Mutations jetables (M1 à M8), une à la fois | 8 compilées, 8 détectées, 0 survivante |
| Build et suite complète après restauration | 0 avertissement, 0 erreur ; 1 216 réussis, 0 ignoré |

**Non vérifié.** Ce lot ne modifie ni le modèle de létalité, ni les paramètres d’exposition/couvert, ni le scénario Azur–Ambre, ni le client Avalonia ; le rendu natif Windows n’est pas couvert par cette vérification.

### Après saisie du créateur

Vérifier `git log -1`, `git status --short`, la saisie des deux fichiers C# et la mise à jour de `Journaux_Dev.md`. Dans le dépôt (ou une copie isolée) sous Debian WSL avec le SDK 10.0.401 :

```bash
dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~HourlyPhaseSeedsUseDistinctHashedDomains|FullyQualifiedName~RankZeroContactAndEffectStreamsDoNotCollideAcrossPhases|FullyQualifiedName~RankZeroConsecutiveHourKilledStreamsAreWeaklyCorrelated|FullyQualifiedName~RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases'
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~TacticalHourlyCombatOrchestratorTests'
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Rejouer ensuite une par une les 8 mutations jetables dans une copie (recompiler à chaque fois ; un défaut de compilation ne compte pas comme détection ; restaurer entre chaque mutation) :

| N° | Changement jetable dans `TacticalHourlyCombatOrchestrator.cs` | Test qui doit échouer |
|---|---|---|
| M1 | Utiliser le même domaine `PersonnelContactsPhaseDomain` dans `PersonnelEffectsPhaseSeed` | `HourlyPhaseSeedsUseDistinctHashedDomains` |
| M2 | Ignorer `baseSeed` (passer `0UL`) dans `PersonnelContactsPhaseSeed` | `HourlyPhaseSeedsUseDistinctHashedDomains` |
| M3 | Ignorer `hour` (passer `0L`) dans `PersonnelEffectsPhaseSeed` | `HourlyPhaseSeedsUseDistinctHashedDomains` |
| M4 | Restaurer l’ancien XOR `unchecked(baseSeed + (ulong)hour * 0x9E3779B97F4A7C15UL) ^ 0xA0761D6478BD642FUL` et `^ 0xE7037ED1A0B428DBUL` dans les deux helpers | `RankZeroContactAndEffectStreamsDoNotCollideAcrossPhases` |
| M5 | Remplacer `PersonnelEffectsPhaseSeed` par `unchecked(baseSeed + (ulong)hour * 0x9E3779B97F4A7C15UL) ^ 0xE7037ED1A0B428DBUL` (pas Gamma au rang zéro) | `RankZeroConsecutiveHourKilledStreamsAreWeaklyCorrelated` |
| M6 | Dans `Run`, passer `_settings.BaseSeed` directement à `ResolvePersonnelLastPhase` | `RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases` |
| M7 | Dans `Run`, passer `PersonnelContactsPhaseSeed(_settings.BaseSeed, hour)` à `ResolvePersonnelEffectsLastPhase` | `RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases` |
| M8 | Dans `Run`, passer `hour: 0` aux deux appels de graine de phase | `RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases` |

## 5. Mise à jour à saisir dans `Journaux_Dev.md`

1. À [Journaux_Dev.md:9340](../Journaux_Dev.md#L9340), remplacer la ligne `# COMMIT Correctif (Second) #` par :

```markdown
# COMMIT d6469b0dfec70a8b7f5d15e4bc4d5d5c4331a21b #
```

2. À la fin du fichier (après la ligne 9374 `EncounterHistoryIsDatedAndReadOnlyAcrossReplays`), ajouter le bloc suivant en laissant la ligne `# COMMIT #` vide :

```markdown

# COMMIT #
**Hygiène PRNG (A-03) et clôture documentaire `d6469b0` — Graines de phases horaires indépendantes**

À la suite de l’audit indépendant de `d6469b0`, ce lot d’hygiène supprime la collision inter-phases et la corrélation inter-heures au rang zéro dans `TacticalHourlyCombatOrchestrator`, et clôt la passation temporaire Azur–Ambre avant le chantier d’architecture du commandement.

**Règle et modifications**

`TacticalHourlyCombatOrchestrator` introduit deux domaines de hachage distincts, `PersonnelContactsPhaseDomain` (`0x434E5443`, « CNTC ») et `PersonnelEffectsPhaseDomain` (`0x45464650`, « EFFP »), exposés via `PersonnelContactsPhaseSeed(ulong baseSeed, long hour)` et `PersonnelEffectsPhaseSeed(ulong baseSeed, long hour)`. Les deux méthodes délèguent à `DeterministicRandom.Hash(baseSeed, domaine, hour)` pour obtenir deux graines indépendantes à chaque heure.

Dans `TacticalHourlyCombatOrchestrator.Run(long hour)`, l’ancien calcul `phaseSeed = _settings.BaseSeed + (ulong)hour * 0x9E3779B97F4A7C15UL` suivi de `^ 0xA0761D6478BD642FUL` et `^ 0xE7037ED1A0B428DBUL` est remplacé par des appels directs aux deux méthodes hachées. Comme `TacticalPersonnelContactResolver` et `TacticalPersonnelEffectResolver` réutilisent ces mêmes constantes XOR au rang zéro (où `SalvoSeed(seed, 0) == seed` et `TargetSeed(seed, 0) == seed`), le hachage par domaine garantit qu’aucune annulation XOR n’aligne `Salvo0.Sheltered` sur `Target0.Killed` et qu’aucun pas `Gamma` ne décale d’un rang les tirages `Target0.Killed` d’une heure sur la suivante. Le déterminisme et les dérivations par rang (`SALV`, `EFFT`) sont conservés. Les deux `[InlineData]` de `ExposureAfterPartialOrTotalLossIsCompletedBeforeTheNextFire` sont recalés (64 coups → 23 tués sur 25, 96 coups → 25 tués sur 25) pour garder exactement les cas de perte partielle et totale avec les nouvelles graines.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `HourlyPhaseSeedsUseDistinctHashedDomains` | Vérifier les deux domaines `CNTC` et `EFFP` et la sensibilité des deux graines à `baseSeed` et `hour`. |
| `RankZeroContactAndEffectStreamsDoNotCollideAcrossPhases` | Vérifier sur 168 heures l’absence de collision au rang zéro entre les flux de contacts et les flux d’effets après application des constantes XOR des résolveurs. |
| `RankZeroConsecutiveHourKilledStreamsAreWeaklyCorrelated` | Détecter sur 100 000 paires d’heures consécutives toute réapparition du chevauchement par pas `Gamma` sur le flux `Target0.Killed`. |
| `RunPassesHashedPhaseSeedsToPersonnelAndEffectPhases` | Confirmer de bout en bout que `Run` transmet bien les deux graines hachées distinctes et variables selon l’heure aux phases stockées dans `DirectFire`. |
```
