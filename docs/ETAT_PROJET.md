# WoF — État du projet et passation

## Reprise au 4 décembre 2026 — Blocs de 3e.2c vérifiés en copie

**À lire avant de reprendre :** `CLAUDE.md` (rôle), `AGENTS.md` (invariants), puis `CONCEPTION_CHAMP_DE_BATAILLE.md` (règles validées, sections 6 à 9) et cette page. Le détail des itérations jusqu'à 3d.3, avec leurs résultats de vérification, est dans `archive/ETAT_PROJET_archive.md`.

### Dépôt

- Branche `Combat_Refonte_Universel`, dernier commit `f1912baa5d1c62ab19136e1ba9b8c2453843d27b` (rangement et versionnement des documents). Le dernier commit C# vérifié est `6b71547d7f39133841e7f12df74a3c14f029f1dd` (3e.2b). Ses trois fichiers C# ont les mêmes empreintes que les fichiers testés lors de cette vérification.
- **Documents (4 décembre).** Les documents de pilotage sont versionnés dans `docs/`. `AGENTS.md` et `CLAUDE.md` sont versionnés à la racine. `docs/passation/` reste hors Git.
- **Preuve sur le commit 3e.1b.** Le 3 décembre, dans une archive de `c2da69a` sous Debian WSL (SDK 10.0.401, Release), le build de la solution a donné 0 avertissement et 0 erreur. La suite a réussi **985 tests sur 985**, aucun ignoré. Les 22 mutations détectées lors de la préparation de 3e.1b portaient sur la copie précédente.

### 3e.2a — Commit vérifié en copie

- **Guide et conception.** Le guide `Téléchargements\Itérations_Jeu\WoF-3e2a-reglages-et-graine.txt` contient les blocs livrés. Le tableau des réglages et la règle de graine sont consignés dans la section 7 de `CONCEPTION_CHAMP_DE_BATAILLE.md`.
- **Réglages et graine.** `TacticalHourlyCombatSettings.CreateDefault(ulong baseSeed)` conserve la graine fournie. `CombatSeed(ulong provinceSeed, long startHour)` calcule indépendamment `DeterministicRandom.Hash(provinceSeed, 0x434D4254, startHour)` (domaine « CMBT »). À province et heure de début identiques, la graine est identique. Le benchmark appelle uniquement la fabrique avec `Seed + (ulong)field.Province.Id`. La composition des deux appels côté jeu relève de 3e.2b.
- **Vérifications du guide.** Dans l'archive de `c2da69a` avec ces blocs, build Release à 0 avertissement et 0 erreur, **6 nouveaux cas sur 6**, **991 tests sur 991**. Le test du tableau fige chaque valeur et les options. Les deux témoins de variation changent une seule entrée dans ses bits de poids fort. Un vecteur connu fige le domaine et l'ordre du hachage.
- **Vérification du commit.** Dans une archive de `7a0c7b5` sous Debian WSL avec le SDK 10.0.401, le build Release de la solution a donné **0 avertissement et 0 erreur**. Le filtre `FullyQualifiedName~TacticalHourlyCombatDefaultsTests` a exécuté **6 cas sur 6** avec succès. La suite complète a réussi **991 tests sur 991**, aucun ignoré. La restauration s'est faite à partir du cache NuGet local. Les mutations et le benchmark ci-dessous portent sur les blocs du guide.
- **Mutations jetables.** 49 sur 49 détectées par les tests ciblés, dont 38 changements de valeur numérique, 3 changements d'options et 8 altérations de graine. Après rétablissement des blocs, le build et les 991 tests ont de nouveau réussi.
- **Compatibilité du benchmark.** `tactical-density 500` avant et après dans la copie, 3 échauffements et 11 passages mesurés. Mêmes compteurs à chacun des 14 passages (361 rapports, 89 ordres, 89 salves, 2 670 coups, 1 tué, 0 blessé, 510 prises par occupation, 0 par encerclement), mêmes rôles et couloirs. Contrôle fonctionnel sur une province. Les commandes et le détail des vérifications figurent dans le guide.

### 3e.2b — Saisie vérifiée en copie

- **Guide.** `Téléchargements\Itérations_Jeu\WoF-3e2b-rattachement-tactique.txt` contient les blocs saisis dans `EngagementSystem.cs`, l'aide `EngagementBattleTestScenario.cs`, les tests `EngagementBattleAttachmentTests.cs` et l'entrée du journal.
- **Règle validée.** `AttachPreparedTacticalBattle` construit depuis la préparation, crée la perception et l'orchestrateur avec la diplomatie du système et la graine province–heure, puis rattache et enregistre la bataille à la demande. Le résultat permet d'inspecter la bataille.
- **Vérifications.** Archive de `7a0c7b5` avec les blocs, Debian WSL, SDK 10.0.401, Release. Build à **0 avertissement et 0 erreur**, **7 nouveaux cas sur 7**, **998 tests sur 998**. Les **9 mutations** sont détectées. Sans enregistrement, les ticks des deux types de bataille sont refusés. Avec remplacement du seul orchestrateur, le tick s'exécute et le premier orchestrateur reste sans résultat, ce que le test détecte. Après rétablissement des blocs, le build et les 998 tests passent à nouveau.
- **Vérification de la saisie au 4 décembre.** Le créateur confirme que les tests passent sur sa copie. Dans une archive de `7a0c7b5` avec les trois fichiers C# réellement saisis, sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local, le build Release donne **0 avertissement et 0 erreur**, le filtre `FullyQualifiedName~EngagementBattleAttachmentTests` passe **7 cas sur 7** et la suite passe **998 tests sur 998**, aucun ignoré. Les mutations ci-dessus portent sur le guide.

### 3e.2c — Blocs vérifiés en copie, à saisir

- **Guide.** `Téléchargements\Itérations_Jeu\WoF-3e2c-controle-horaire-des-secteurs.txt` réunit les blocs commentés de `EngagementSystem.cs`, `TacticalSectorOccupationControl.cs`, `EngagementBattleAttachmentTests.cs` et l'entrée du journal.
- **Vérification des blocs.** Archive de `f1912ba` sous Debian WSL, SDK 10.0.401 et cache NuGet local. Le build Release donne **0 avertissement et 0 erreur**, le filtre `FullyQualifiedName~EngagementBattleAttachmentTests` passe **16 cas sur 16** (9 nouveaux) et la suite passe **1 007 tests sur 1 007**, aucun ignoré.
- **Mutations jetables.** **15 sur 15** détectées. Remplacer la diplomatie du seul contrôle fait notamment échouer l'assertion d'identité sur cette instance. Après rétablissement des blocs, le build et les 1 007 tests réussissent de nouveau.

### Itérations de l'étape 3, avec leur commit

| Itération | Commit | Contenu |
| --- | --- | --- |
| 2c.1 à 2c.3 | `50ff393`, `767deb7`, `d2db71f` | Longueur du front par case, compagnies couvrant chaque case, contrôle des petits secteurs par occupation |
| 2c.4 | `f9317ae` | Encerclement des poches vides |
| 2c.5 | `6d47cdb` | Contrôle des grands secteurs |
| 2c.6 | `4d3f1c3` | Jauge pondérée de la zone disputée |
| 3a | `959cd1e` | Province du champ fixée à la création de l'engagement |
| Mesure | `9db1369` | Benchmark de densité (une et huit provinces) |
| 3b | `a1d6a18` | Catalogue des frontières et cache de grilles |
| 3c | `023a3d4` | Provenance gelée, zones de déploiement |
| 3d.1 | `d0ba582` | Plan des bataillons : échelon, grands secteurs, rôles |
| 3d.2 | `8fab2aa` | Placement et orientation des compagnies |
| 3d.3 | `ab2cc98` | Camps de déploiement d'un engagement sans rôles |
| 3e.1a | `fda1513` | Préparation du déploiement (`EngagementBattleBuilder.TryBuild`) |
| 3e.1b | `c2da69a` | Construction de la bataille (`BuildPrepared`) |
| 3e.2a | `7a0c7b5` | Réglages du combat horaire et graine déterministe |
| 3e.2b | `6b71547` | Rattachement explicite au combat tactique |

Un appel explicite à `AttachPreparedTacticalBattle` rattache la bataille à l'`EngagementSystem`. Le tick existant exécute ensuite l'orchestrateur enregistré. La détection continue à créer les engagements en mode Legacy.

### Suite, dans l'ordre retenu par le créateur

L'ordre prévu est 3e.2c, 3e.4, 3e.5a, 3e.5b, puis la fin d'engagement et l'attribution de la province (à placer), 3e.6a et 3e.6b. Le contenu de chaque itération est dans `CONCEPTION_CHAMP_DE_BATAILLE.md`, section 8.

- **Point de reprise.** Saisir les blocs 3e.2c, puis vérifier les fichiers réellement saisis avant d'aborder 3e.4.
- **3e.2c.** Le périmètre précisé prévoit une seule entrée du registre horaire par engagement, avec l'orchestrateur et, selon le mode de rattachement, le `Layout` et le contrôle. Valider chaque passe avant le premier combat du tick et appliquer le contrôle après le combat de la bataille. Les cas sans passe sont précisés dans la section 8 de la conception du champ de bataille.
- **Échec tardif d'un tick.** Si une bataille termine le combat et le contrôle à H, puis qu'une autre échoue avant l'avance de l'horloge, la première a déjà consommé H. Sa garde d'heure refuse alors une relance au même H. La reprise après cet échec est hors du périmètre de 3e.2c.
- **Avant 3e.4.** Lire comment le tir et l'évaluation traitent une compagnie à 0 homme, puis proposer un test où un tick ne plante pas quand toutes les compagnies d'une division sont à 0. Les déploiements ne sont jamais retirés d'une `TacticalBattle` ; l'orchestrateur et `ValidateTacticalHour` lèvent une exception pour une division engagée sans déploiement, donc un renfort non déployé ferait planter le tick.
- **Avant 3e.5, réponses dues** (détail dans `CONCEPTION_CHAMP_DE_BATAILLE.md`, section 8) : (a) que devient un engagement refusé une fois Legacy retiré ; (b) fin d'un engagement tactique et attribution de la province ; (c) plusieurs engagements dans une même province ; (d) la relève des exposés.
- **3e.5a** exige l'accord explicite du créateur. Elle devra passer et tester la diplomatie du moteur (sans elle, deux pays différents sont tenus pour ennemis).

### Limites connues

- Pas de relève des exposés : une compagnie dont tous les exposés sont tués ne subit plus de perte de personnel par tir direct. À traiter avant 3e.5.
- Signatures immobiles et sans dissimulation ; déploiement sans prise en compte du terrain ; orientation vers la zone du front adverse, pas vers les positions réelles.
- `TacticalCommandSystem` contient une doctrine provisoire des rôles ; son sort est à trancher en 3e.6a. Aucune mission n'est enregistrée pour les engagements sans rôles.

### Performance connue (Release, Debian WSL, sans profileur, troupes immobiles, bruité)

Médianes de l'heure tactique, benchmark `tactical-density` : 137 ms pour 5 000 compagnies dans une province ; 189 ms pour 10 000 compagnies sur huit provinces (dont 72 ms de contrôle). Pistes non traitées, à ne faire que sur demande et après nouvelle mesure : allocations du contrôle, vérifications internes (24 ms à 5 000 compagnies), évaluation et réactions des bataillons. Un benchmark avec mouvement est à refaire à la fin de l'étape 3 ; le calcul par bataille en parallèle est prévu.

### Code remplacé à retirer

| Code | Remplacé par | Retrait prévu |
| --- | --- | --- |
| `TacticalImpactResolver.NextUniform`, devenu un simple relais | `Core/DeterministicRandom.NextUniform` | Lot 2 : ses appelants (`TacticalImpactResolver`, `TacticalPersonnelEffectResolver`, `TacticalBinomialSamplingTests`) passent directement par `DeterministicRandom` |

### Composants sans appelant, conservés en attente d'intégration

Relevé du 4 décembre 2026. Le générateur de terrain, le découpage en grands secteurs, `TacticalBattlefieldBuilder`, `TacticalTerrainSurface` et `TacticalSectorPresenceIndex` ont désormais des appelants dans le moteur (étapes 2c et 3e) et sortent de cette liste.

| Composant | Intégration prévue |
| --- | --- |
| `HierarchicalEquipmentLossApplier` | Pertes d'équipement : radios, puis artillerie |
| `ReinforcementTransferService` | Remplacements et logistique |
| `TacticalBattleReportFormatter` | Observation et diagnostic des batailles |

### Méthode

Voir `AGENTS.md` (« Méthode d'itération ») et `CLAUDE.md`.

### Archive

Les points de reprise antérieurs, avec les résultats de vérification de chaque itération jusqu'à 3d.3, sont dans [archive/ETAT_PROJET_archive.md](archive/ETAT_PROJET_archive.md). Ne pas la lire en entier.
