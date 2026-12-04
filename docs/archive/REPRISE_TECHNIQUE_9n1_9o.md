# WoF — Point de reprise technique et prochaine itération à discuter

> **Archivé le 4 décembre 2026.** Point de reprise du 21–22 novembre, sur une ancienne branche. Les écarts encore valables sont repris dans `docs/CONCEPTION_WOF.md`, section 16. Ne pas utiliser comme point de reprise.

**Complément à `CONCEPTION_WOF.md`, non substitut à l'inspection du code et aux directives actuelles de `AGENTS.md` / `ETAT_PROJET.md`.**

## Mise à jour du 22 novembre 2026

**État du dépôt observé par Claude le 21 novembre :** branche `feature/c2-1-tactical-battle-core`, HEAD `14a7140`, seule modification locale dans `.gitignore`. Claude n'a ni compilé ni lancé les tests ; les 756 tests restent la dernière validation déclarée.

**Décisions qui touchent 9o** (détail en tête de `CONCEPTION_WOF.md`) :

- Un échelon régiment s'ajoute entre la division et le bataillon. La question « qui porte l'intention » se pose donc à trois échelons.
- Proposition non validée : chaque échelon engage sa propre réserve, et une demande remonte à l'échelon supérieur quand il n'en a plus.
- L'état des compagnies amies doit arriver par des rapports avec délais. La readiness d'un rapport devrait donc être calculée à partir de ces rapports, et non de l'état réel. Ça éclaire la limite connue n° 2 (readiness de 80 pour 20 hommes disponibles) : la provenance d'un rapport devient celle de sa chaîne de transmission.

**Écarts entre la conception et le code relevés par Claude** (à traiter dans des itérations dédiées, pas dans 9o) :

| Écart | Où |
| --- | --- |
| Aucun champ de bataille généré automatiquement : tous sont construits à la main (démos, benchmarks, tests). C'est le préalable au combat universel et au retrait du Legacy. | `TacticalBattlefield`, `Province` (un seul `TerrainType`) |
| Le relief des secteurs traversés ne masque pas la vue ; seuls les obstacles tracés à la main bloquent. | `TacticalSightEvaluator` |
| L'emprise des compagnies existe et est testée, mais n'est utilisée par aucun système. | `TacticalSectorPresenceIndex`, `TacticalCompanyFootprint` |
| L'évaluation des bataillons lit directement l'état réel de leurs compagnies. | `TacticalBattalionAssessmentSystem` |
| Chaque compagnie de première ligne tire chaque heure sur toute cible localisée, sans posture ni discipline de feu. | `TacticalHourlyCombatOrchestrator.BuildFireOrders` |
| Une vingtaine de grandeurs codées « par heure » : la durée du tick n'est pas un paramètre. | Profils de mouvement, récupération, carburant |
| Liaisons entre secteurs rangées dans une liste plate reparcourue à chaque recherche ; ne tient pas à 15 000 secteurs. | `TacticalBattlefield`, `TacticalRouteFinder` |

Un audit de qualité plus détaillé (lots 1 à 5) existe dans le document « WoF — Audit qualité et optimisation du moteur (brief pour agents) ». Il a été établi au commit `60b8688`. Le lot 4 y est présenté comme facultatif ; il devient une condition du passage à l'échelle.

## Référence de travail vérifiée (d'après la dernière déclaration du créateur)

- Branche : `feature/c2-1-tactical-battle-core`.
- Commit : **`14a7140`**.
- Itération : **C2.4d.9n.1**.
- Validation : **756/756 tests réussis en Release**, **0 erreur**, **0 avertissement**.
- Cette déclaration figure dans [B:M0357](../passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0357) et a été répétée lors de la passation. **Le présent dossier ne relance pas la suite ni n'inspecte ce commit Git.** Les anciens résultats 755/756 et 750/750 décrivent des états antérieurs, pas le dernier état déclaré.

## Système existant et contrats à comprendre

### 1. Rapports tactiques de bataillon

Les étapes 9j–9l ont séparé les informations de renseignement des références vivantes du monde ennemi et agrégé une **situation défensive amie par secteur** et la présence de rapports ennemis connus. L'état local inclut les secteurs du périmètre, leur mission prioritaire, statut défensif, entreprises de première ligne, personnels, readiness et niveaux d'observation. Les contacts hors périmètre sont distingués. Les comptes désignent des **rapports**, pas un nombre certain de formations ennemies indépendantes.

### 2. Publication à un point temporel précis

9m capture le rapport **une seule fois à un point stable de l'heure**, après le combat et la phase cohésion, avant l'approbation automatique des réactions 9i. Un échec de ce diagnostic facultatif doit produire une `Failure` et ne pas bloquer l'horloge alors que les effets militaires irréversibles du tick ont déjà été appliqués. Source : [B:M0337–M0341](../passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0337).

### 3. Clé et lecture bornée

9m.2 établit une inscription opaque de commandement (`TacticalCommandSituationRegistration`) puis un lecteur (`TacticalCommandSituationReader`) lié à cette clé. `ReadCommandSituation(key, expectedHour)` ne doit donner que la publication enregistrée pour cette inscription, dans la bataille active et l'heure demandée. La politique 9n ne doit jamais recevoir directement l'orchestrateur ni la publication globale qui regroupe potentiellement les deux camps.

### 4. Arbitrage consultatif 9n

`TacticalBattalionSectorArbitrationPolicy` classe les secteurs vulnérables suivant une **comparaison partielle / dominance de Pareto**, pas un score artificiel :

- Gravité : `Uncovered` et `UnableToHold` sont équivalents et plus graves que `AtRisk`; `Capable` n'est pas candidat faible.
- Renseignement : `CurrentLocalized` est plus fort que `CurrentSuspected`, puis historique / inconnu ; un contact seulement périmé ne suffit pas à déclencher une recommandation.
- Priorité de mission : troisième dimension de comparaison.
- Une recommandation n'est émise que si **un unique secteur** reste non dominé, vulnérable et appuyé par un renseignement courant suffisant. Sinon : report avec cause explicite, sans invention d'effectifs ennemis. Les compteurs de rapports ne produisent pas un score de menace.
- **La sortie est une recommandation de secteur, non un ordre, non une réservation de réserve et non un mouvement.**

Source : [B:M0348](../passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0348).

### 5. 9n.1 : validation et figement AVANT mise à disposition

`ValidateAndFreezeCommandSituation` est appelé par `PublishCommandSituations` pour rejeter notamment :

- Périmètre manquant, permuté, doublonné ou enrichi artificiellement.
- Révision de déploiement périmée, heure / métadonnées incohérentes.
- Compteurs négatifs, statuts défensifs ou readiness impossibles selon le profil.
- Tableau source mutable : les secteurs sont copiés et exposés via une collection figée, pour empêcher un changement de recommandation après publication.

Les refus deviennent des échecs de capture, pas des politiques ayant à corriger des rapports bruts malformés.

**Attention au seuil zéro :** `AtRisk` peut légitimement avoir une readiness de zéro quand `RiskThreshold == 0` et qu'il reste des effectifs disponibles. `UnableToHold` sans hommes disponibles doit avoir readiness zéro. L'un des derniers échecs provenait d'un `30` resté en dur dans l'auxiliaire de test au lieu du paramètre `riskThreshold`, puis la validation finale a été déclarée comme acquise.

## Limites connues (injections artificielles, pas nécessairement capture normale)

1. Un snapshot injecté peut usurper un autre bataillon si heure, révision, périmètre et métadonnées coïncident. **Les métadonnées ne prouvent pas la provenance de la capture.**
2. Une readiness de `80` avec seulement `20` effectifs disponibles sur `100` autorisés peut franchir la validation actuelle même si elle paraît impossible au regard du calcul normal. Une vérification bornante en fonction des effectifs pourra être discutée, mais doit être fondée sur la formule de readiness réellement utilisée.
3. Les séries JSON/transport antérieures ont présenté des anomalies de sérialisation (notamment coordonnées d'un point) ; elles ne sont pas une garantie d'interopérabilité. Ne pas convertir directement ces DTO en protocole externe sans tests d'aller-retour.
4. Le renseignement enregistré dans le moteur n'implique pas toujours une latence de transmission identique à celle de tous les échelons ; distinguer intelligence tactique instantanée et relais/radios.

Source : [B:M0348–M0355](../passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0348) ; discussions de clôture 9n.1.

## Prochaine itération **envisagée** : C2.4d.9o

**Statut : seulement un cadrage, NON approuvé comme spécification détaillée.**

### Objectif possible

Faire passer la recommandation 9n à une **intention de renforcer un secteur**, sans déplacer une compagnie, sans prélever des hommes et sans approuver automatiquement un ordre dans 9o. Garder séparées les étapes :

`Rapport borné → arbitrage consultatif → intention → vérification/autorisation ultérieure → mouvement exécuté selon les règles physiques`.

### Périmètre à proposer au créateur

1. Définir un résultat typé d'intention (cible, mission, bataillon demandeur, référence d'heure/de publication, statut et raison du refus ou de l'abstention).
2. Une intention n'existe que lorsque l'arbitrage est `Recommended` ; tout autre statut demeure sans effet militaire.
3. Ne pas nommer ni promettre de réserve réelle si elle n'a pas été évaluée par les systèmes autorisés : une demande de renforcer un secteur n'est pas la preuve qu'une compagnie y est disponible.
4. Conserver l'isolement de l'accès aux renseignements : le producteur d'intentions ne reçoit qu'un lecteur de situation borné et la recommandation associée, jamais un inventaire ennemi réel.
5. Capturer une référence stable à la publication. Si le déploiement, la bataille ou l'heure change, l'intention doit pouvoir devenir périmée et être revalidée à l'exécution future.
6. Aucun effet secondaire sur les stocks, la cohésion, le déploiement ou l'horloge ; pas de concurrence avec l'approbation 9i.

**Ces points sont une proposition prudente de mise en œuvre, pas des décisions déjà acceptées.**

### Fichiers à LIRE en priorité dans le dépôt actuel

- `ETAT_PROJET.md`, `AGENTS.md`, `Journaux_Dev.md`, éventuels journaux historiques.
- `src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs` : inscription, publication, horloge, capture, validation, accès par clé, renforcement automatique 9i.
- `src/WoF.Simulation/Military/Combat/Tactical/TacticalBattalionSectorArbitrationPolicy.cs` : dominance et contrats de l'arbitrage.
- Les fichiers de `src/WoF.Simulation/Military/Combat/Tactical/` définissant les rapports d'intelligence, les snapshots de situation et la politique/validation de commandement, en localisant **leurs vrais noms** dans le dépôt.
- Les classes de renforcement/reaction existantes (notamment `TacticalBattalionReinforcementCommandSystem` et `TacticalReactionExecutionState`) avant de concevoir une API de commande.
- `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalReactionExecutionTests.cs` et les tests 9m/9n/9i effectivement présents ; examiner leurs helpers et conventions plutôt que supposer l'emplacement des nouvelles suites.

### Premiers TESTS PROPOSÉS — à convenir avant implémentation

1. Publication courante, unique secteur faible avec contact actuel → **une intention consultative** vers le même secteur, sans changement d'état des formations.
2. `DeferredNoCurrentContact`, `DeferredAmbiguous`, `DeferredNoPublication`, `DeferredCaptureFailure`, `NoWeakSector` → **aucune intention**.
3. Situation d'un autre bataillon (même ID local et noms) → aucune fuite ni intention à partir de cette situation.
4. Nouvelle heure ou nouvelle révision après recommandation → intention obsolète / refus de consommation, sans recapture tacite ni mutation.
5. Absence de réserve ou réserve inaccessible → pas de confirmation de faisabilité et surtout pas de mouvement ; le code reste consultatif.
6. Deux évaluations identiques de la même publication → résultats déterministes ; ordre de parcours sans effet.
7. Suite existante 9i/9m/9n intacte ; build et tests **Release**, zéro avertissement, diagnostics en lecture seule sur copie temporaire si nécessaire.

### Décisions à demander explicitement au créateur AVANT 9o

- L'intention dit-elle uniquement « renforcer le secteur X », ou peut-elle désigner un type/volume de renfort souhaité ? Avec quelles données autorisées ?
- Qui produit et porte l'intention : politique du bataillon, contrôleur divisionnaire ou nouvelle couche de commandement ?
- Durée de vie : valide seulement dans l'heure publiée ou jusqu'à un nouvel ordre sous conditions ?
- 9o s'arrête-t-elle strictement à l'intention, ou inclut-elle une prévalidation **sans engagement** de la disponibilité des réserves ? (Les mouvements restent exclus.)
- Quel contrat d'annulation, d'idempotence et de résolution des conflits faudra-t-il avant 9p / l'autorisation effective ?
- Faut-il durcir dès maintenant la preuve d'origine des snapshots et la formule des bornes de readiness, ou planifier ces contrôles juste avant le passage aux ordres exécutables ?

**Ne pas coder de réponse implicite à ces questions.**

## Conditions de passation / workflow

- La branche locale ou son commit vérifié fait foi pour l'implémentation, pas un extrait ancien de conversation ni une version GitHub plus ancienne.
- Écrire les nouvelles itérations dans `Journaux_Dev.md` avec un correctif post-build dans la section **`Correctifs Post build et tests`** de l'entrée principale.
- L'utilisateur garde la main sur les fichiers et demande généralement du code et des emplacements prêts à copier. Un audit demandé à Codex est normalement **en lecture seule** et ne doit ni écrire ni créer de commit.
- Maintenir tests déterministes, séparation des responsabilités et source unique des ressources physiques.
