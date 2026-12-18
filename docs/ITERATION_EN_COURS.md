# Itération en cours — Lot d’hygiène structurel : réorganisation de `Combat/Tactical/`

- **Commit de départ :** `a9ab4678c9eeff85cf284066bacf974beb008c80` (Étape 2c — `Division.Organization` dérivée et transfert provincial par la jauge).
- **Date :** 18 décembre 2026.
- **Nature du lot :** Déplacements purs via `git mv` (**151 renommages**, 0 ligne de code C# modifiée, conservation des namespaces `WoF.Simulation.Military.Combat.Tactical` et `WoF.Simulation.Tests.Combat.Tactical`).

---

## Arborescence appliquée

### `src/WoF.Simulation/Military/Combat/Tactical/` (93 fichiers répartis, 0 à la racine)

| Sous-dossier | Nombre | Contenu |
|---|---:|---|
| `Battlefield/` | 19 | `BattleSector`, `CrossProvinceBattlefieldLayout`, `ProvinceBattlefieldGridCache`, `ProvinceBattlefieldLayout`, `TacticalBattle`, `TacticalBattlefield`, `TacticalBattlefieldBuilder`, `TacticalBattlefieldControlGauge`, `TacticalCompanyFootprint`, `TacticalCompanySpatialIndex`, `TacticalGeometryMap`, `TacticalGrandSectorControl`, `TacticalLineObstacle`, `TacticalPoint`, `TacticalRouteFinder`, `TacticalSectorEncirclement`, `TacticalSectorOccupationControl`, `TacticalSectorPresenceIndex`, `TacticalTerrainSurface` |
| `Deployment/` | 8 | `CompanyDeployment`, `DivisionTacticalOrder`, `EngagementBattleBuilder`, `EngagementBattlePreparation`, `EngagementCompanyPlacement`, `EngagementDeploymentPlan`, `EngagementDeploymentZones`, `TacticalCommandSystem` |
| `Perception/` | 12 | `TacticalBattalionIntelligenceSystem`, `TacticalBattalionSectorKnowledgeSystem`, `TacticalContactDetector`, `TacticalContactEvaluator`, `TacticalDetectionSystem`, `TacticalFirstMobileContactSolver`, `TacticalKnowledgeLevel`, `TacticalMobileEngagementState`, `TacticalPerceptionState`, `TacticalSightEvaluator`, `TacticalSignatureFrame`, `TacticalSimultaneousContactDetector` |
| `Fire/` | 20 | `TacticalCohesionProfile`, `TacticalCohesionState`, `TacticalDefenseProfile`, `TacticalDefensiveDisposition`, `TacticalDefensiveState`, `TacticalDirectFireEvaluator`, `TacticalDirectFireSystem`, `TacticalFireOrder`, `TacticalFireSnapshot`, `TacticalHitProfile`, `TacticalImpactResolver`, `TacticalPersonnelCasualtyApplier`, `TacticalPersonnelContactResolver`, `TacticalPersonnelEffectProfile`, `TacticalPersonnelEffectResolver`, `TacticalPersonnelEffects`, `TacticalPersonnelExposure`, `TacticalSuppressionProfile`, `TacticalSuppressionResolver`, `TacticalSuppressionState` |
| `Command/` | 24 | `TacticalHourlyCombatOrchestrator` *(rapatrié depuis `Military/Combat/`)*, `TacticalHourlyCombatSettings`, `TacticalAutomaticReinforcementPhaseResult`, `TacticalBattalionAssessmentProfile`, `TacticalBattalionAssessmentSystem`, `TacticalBattalionCommandSituationSystem`, `TacticalBattalionFrontContinuitySystem`, `TacticalBattalionFrontExposureSystem`, `TacticalBattalionFrontFirePressureSystem`, `TacticalBattalionFrontFragilitySystem`, `TacticalBattalionReaction`, `TacticalBattalionReactionProfile`, `TacticalBattalionReactionState`, `TacticalBattalionReinforcementCommandSystem`, `TacticalBattalionSectorArbitrationPolicy`, `TacticalBattalionSectorAssessment`, `TacticalBattalionWithdrawalCommandSystem`, `TacticalCommandSituationAccess`, `TacticalCommandSituationPhaseResult`, `TacticalCommandSituationReader`, `TacticalDivisionCommandSystem`, `TacticalReactionExecutionState`, `TacticalReactionMovementProfile`, `TacticalSimultaneousMovementResolver` |
| `Communications/` | 6 | `TacticalCommandStatusRelay`, `TacticalCommunicationNetwork`, `TacticalMessageRouter`, `TacticalNetworkIntelligenceRelay`, `TacticalRadioReadiness`, `TacticalRegimentalOrderRelay` |
| `Diagnostics/` | 4 | `TacticalAdvancePlaytest`, `TacticalBattleReportFormatter`, `TacticalBattleSnapshot`, `TacticalPhaseTimingRecorder` |

### `tests/WoF.Simulation.Tests/Combat/Tactical/` (58 fichiers répartis en miroir + 2 aides à la racine)

- **Racine (2 aides partagées)** : `EngagementBattleTestScenario.cs`, `TacticalGridTestFactory.cs`.
- **`Battlefield/` (16)**, **`Deployment/` (8)**, **`Perception/` (9)**, **`Fire/` (9)**, **`Command/` (9**, incluant la normalisation `TacticalHourlyCombatDefaultTests.Cs` → `TacticalHourlyCombatDefaultTests.cs`**)**, **`Communications/` (4)**, **`Diagnostics/` (3)**.

---

## Entrée à ajouter en fin de `Journaux_Dev.md`

```markdown
---

## 18 décembre 2026 — Lot d’hygiène structurel : réorganisation de `Combat/Tactical/`

# COMMIT #

Le dossier `src/WoF.Simulation/Military/Combat/Tactical/` ayant atteint 92 fichiers à plat (et 60 côté tests), ce lot range l’ensemble du module tactique en sept sous-dossiers fonctionnels sans aucune modification fonctionnelle ni changement de namespace.

### Règle et modifications

- **Réorganisation par `git mv` à namespace constant.** Les 92 fichiers de `src/WoF.Simulation/Military/Combat/Tactical/` ainsi que `TacticalHourlyCombatOrchestrator.cs` (rapatrié depuis `src/WoF.Simulation/Military/Combat/`, déjà dans le namespace `WoF.Simulation.Military.Combat.Tactical`) ont été classés en sept sous-dossiers : `Battlefield/` (19), `Deployment/` (8), `Perception/` (12), `Fire/` (20), `Command/` (24), `Communications/` (6) et `Diagnostics/` (4).
- **Miroir côté tests et normalisation d’extension.** Les 58 suites de `tests/WoF.Simulation.Tests/Combat/Tactical/` ont été rangées dans les mêmes sept sous-dossiers (`Battlefield/` 16, `Deployment/` 8, `Perception/` 9, `Fire/` 9, `Command/` 9, `Communications/` 4, `Diagnostics/` 3), en laissant les deux aides partagées (`EngagementBattleTestScenario.cs` et `TacticalGridTestFactory.cs`) à la racine de `Combat/Tactical/`. L’extension de `TacticalHourlyCombatDefaultTests.Cs` a été normalisée en `.cs`. Aucune ligne de code C# n’a été modifiée (`151` renommages Git purs).

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| *(Aucun nouveau test — lot purement structurel)* | La suite complète existante (`1 242` tests) et le build Release confirment la non-régression à l’identique après déplacement. |
```

---

## Preuves de vérification (18 décembre 2026)

Exécuté directement sur la copie de travail réorganisée (Debian WSL, SDK .NET `10.0.401` de `global.json`) :

- **Contrôle Git** (`git diff --cached --shortstat -- src/ tests/`) : **151 fichiers renommés, 0 insertion, 0 suppression** (`0` fichier restant à la racine de `src/.../Tactical/`, uniquement les 2 aides partagées à la racine de `tests/.../Tactical/`).
- **Build Release** (`dotnet build PrototypeWoF.slnx -c Release`) : **0 avertissement, 0 erreur**.
- **Suite complète** (`dotnet test PrototypeWoF.slnx -c Release --no-build`) : **1 242/1 242 réussis**, 0 échec, 0 ignoré.
