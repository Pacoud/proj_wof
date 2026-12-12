# WoF — État du projet et passation

## Reprise au 11 décembre 2026 — De la division au bataillon, via le régiment

**À lire avant de reprendre :** `CLAUDE.md` (rôle), `AGENTS.md` (invariants), puis `CONCEPTION_CHAMP_DE_BATAILLE.md` (règles validées, sections 6 à 9) et cette page. Le détail des itérations jusqu'à 3d.3, avec leurs résultats de vérification, est dans `archive/ETAT_PROJET_archive.md`.

### Dépôt

- Branche `Combat_Refonte_Universel`, dernier commit d’itération `7ee74d93c9d40a29eac59edfaac7143f46bb6ae1` (premier ordre d’avance du bataillon à la compagnie). Le rangement et le versionnement des documents ont été commités dans `f1912ba`.
- **Relais d’ordres par le régiment, saisi localement.** Le [guide](ITERATION_EN_COURS.md) part de `7ee74d9`. Dans un réseau configuré par le scénario, la division adresse un ordre d’avance à un bataillon par son régiment. Le relais contrôle les rattachements et le secteur par référence, consigne la minute de remise au régiment, puis adresse le bataillon. Ce dernier retire son ordre une seule fois. Une coupure ou une route absente interrompt l’envoi.
- **Vérification du relais.** Archive de `7ee74d9` sous Debian WSL, SDK 10.0.401, complétée par les deux fichiers saisis. Après ajout d’un témoin départageant les échéances égales, les 16 mutations sont détectées. Après restauration, le build Release donne 0 avertissement et 0 erreur. Les 13 nouveaux cas, les 30 tests ciblés et les 1 166 tests de la suite passent, aucun ignoré. Les fichiers compilés sont identiques à la saisie.
- **Premier ordre d’avance intégré dans `7ee74d9`.** Son guide part de `33f8dbe` et reste dans `7ee74d9:docs/ITERATION_EN_COURS.md`. Un scénario à mouvement activé fournit un bataillon, sa compagnie et son secteur de destination. Le moteur vérifie l’appartenance et l’itinéraire avant de mettre la compagnie en transit. La progression débute à l’heure suivante. La compagnie conserve son rattachement et son rôle. Une seule avance peut être acceptée dans la bataille. Le raccordement au client et la mise en scène d’un premier contact restent à faire.
- **Vérification du commit `7ee74d9`.** Dans une archive du commit sous Debian WSL avec le SDK 10.0.401, le build Release donne 0 avertissement et 0 erreur. Les 7 cas du lot, les 223 tests des trois classes ciblées et les 1 153 tests de la solution passent, aucun ignoré. Les 11 mutations compilent et chacune est détectée. Après restauration, les trois fichiers C# sont identiques au commit et le build ainsi que les trois suites passent de nouveau.
- **Vérification des blocs d’avance avant la saisie.** Les résultats sur l’archive de `33f8dbe` complétée par les blocs figurent en section 6 de `7ee74d9:docs/ITERATION_EN_COURS.md`.
- **Suite du commandement.** Le réseau configuré transmet les rapports de contact vers la division et les ordres d’avance vers le bataillon. Il reste à raccorder la réception au choix d’une compagnie par le bataillon et à l’heure d’exécution du déplacement.
- **Bataille de province pas à pas intégrée dans `33f8dbe`.** Son guide part de `4c5fed9` et reste dans `33f8dbe:docs/ITERATION_EN_COURS.md`. Depuis **Démo Tactique**, un scénario autonome utilise la grille de 125 × 144 cases (18 000 hexagones) et le cycle horaire d’une bataille préparée. La vue Débogage affiche les secteurs de déploiement, les compagnies et la jauge de contrôle. **+1 heure** actualise l’état. **Recommencer** retrouve la grille et les déploiements initiaux. Le créateur a ouvert la vue et montré son affichage à l’heure zéro.
- **Vérification des blocs avant la saisie.** Archive de `4c5fed9` sous Debian WSL, SDK 10.0.401. Les recettes du scénario et des boutons Avalonia passent. La jauge passe de 0 à 18 000 au premier tick et revient à zéro au redémarrage. Les 8 mutations sont détectées. Après restauration et retrait de l’instrumentation, le build Release passe avec 0 avertissement et 0 erreur, ainsi que les 37 cas ciblés et les 1 146 tests de la suite, aucun ignoré.
- **Correction après la saisie du lot client.** Le premier build signalait `CS1061` sur la surcharge de `AttachPreparedTacticalBattle` avec `out`, saisie avec `internal`. Le créateur a rétabli `public`. Dans une archive de `4c5fed9` complétée par les trois fichiers C# identiques à la saisie corrigée, le build Release réussit sans avertissement ni erreur, ainsi que les 37 cas ciblés et les 1 146 tests de la suite, aucun ignoré. Les recettes du scénario et des boutons Avalonia passent et détectent les 8 mutations rejouées sur la saisie.
- **Carte de scénario entre deux provinces intégrée.** Son guide part de `93eac94` et reste dans `4c5fed9:docs/ITERATION_EN_COURS.md`. Deux bandes est–ouest à hauteur égale forment une carte où les secteurs gardent leur provenance. Le relief est commun et les itinéraires franchissent la frontière. Le scénario conserve la province de son premier contact. Le raccordement à la campagne, les routes et rivières à la frontière, les renforts et le contrôle provincial restent à étudier sur cette carte.
- **Vérification de la saisie de la carte interprovinciale.** Archive de `4c5fed9` sous Debian WSL, SDK 10.0.401. Le build Release donne 0 avertissement et 0 erreur. Les 11 cas ciblés et les 1 146 tests de la suite passent, aucun ignoré. Les 18 mutations compilent et sont détectées. Après restauration, le build et les deux suites réussissent à nouveau. Les preuves avant saisie sur `93eac94` et la matrice des mutations restent dans le guide de `4c5fed9`.
- **Coût de la carte à deux bandes.** À 36 000 cases, les six itinéraires ont les mêmes suites de cases que le témoin. La seconde série donne 41,47 ms et 10,24 Mio alloués pour le lot de six recherches sur la carte à deux bandes, contre 45,56 ms et 10,24 Mio sur la carte continue. À 18 000 cases, les deux séries observent une médiane environ 21 ms plus haute pour le montage de la carte jointe. Le guide de `4c5fed9` donne les passes lentes et les limites. Le tick complet avec des milliers de compagnies reste à mesurer.
- **Entrée des renforts par leur bord d’origine intégrée.** Son guide part de `06cd32c` et reste dans `93eac94:docs/ITERATION_EN_COURS.md`. Une division qui arrive dans une bataille tactique de province déjà préparée entre par le bord de sa province d’origine. Le lot entier attend si le bord manque ou que les centres libres ne suffisent pas. La relance vise le même bord. La coexistence des engagements et le chevauchement restent à étudier.
- **Vérification du commit `93eac94`.** Dans une archive du commit sous Debian WSL avec le SDK 10.0.401, le filtre de rattachement passe 37 cas, dont 4 nouveaux. Les 5 mutations sont détectées sur les sources saisies. Après restauration, le build Release de la solution donne 0 avertissement et 0 erreur. Les 37 cas ciblés et les 1 135 tests de la suite passent, aucun ignoré. Les preuves avant saisie restent dans `93eac94:docs/ITERATION_EN_COURS.md`.
- **Visibilité en lisière boisée intégrée dans `06cd32c`.** Le guide d’origine est conservé dans `06cd32c:docs/ITERATION_EN_COURS.md`. Il couvre l’épaisseur boisée pour chaque point du front, le cumul des portions et le passage du regard au-dessus du feuillage sur une pente. Le seuil de 30 m constitue un réglage de scénario provisoire. Dans une archive de `06cd32c` sous Debian WSL avec le SDK 10.0.401, le build Release donne 0 avertissement et 0 erreur et les 1 131 tests de la solution passent, aucun ignoré.
- **Vérification des blocs de la lisière avant saisie.** Avec ces blocs sur une archive de `ee7d2d5`, sous Debian WSL avec le SDK 10.0.401, le build Release donne 0 avertissement et 0 erreur. Les 25 cas de lisière et les 1 131 tests de la suite passent, aucun ignoré. Les 17 mutations sont détectées. Le build et la suite ont été rejoués après restauration. Les mutations restent à rejouer sur `06cd32c`.
- **Essai de mouvement de la lisière.** Avec 2 000 compagnies à découvert, puis dans le bois, puis revenues à leur position initiale, le guide donne 840, 70 et 840 localisations contre 840, 692 et 840 sur le témoin. Les médianes de détection dans le bois sont de 12,30 ms et 13,26 ms, avec une forte dispersion et des nombres de contacts et de salves différents. Protocole et résultats dans `06cd32c:docs/ITERATION_EN_COURS.md`, section « Déplacement d’un front sur trois heures ».
- **Radio régimentaire intégrée.** Dans un réseau configuré par le scénario, une compagnie de transmissions ou de quartier général du régiment peut servir son nœud radio. Le test suit une réception radio puis une transmission par messager après la perte du service radio. Son guide est conservé dans `ee7d2d5:docs/ITERATION_EN_COURS.md`.
- **Vérification du commit radio.** Dans une archive de `ee7d2d5` sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local, le build Release donne **0 avertissement et 0 erreur**, les **14 cas radio** (dont 5 nouveaux) et les **1 106 tests** de la suite passent, aucun ignoré. Les **12 mutations** sont détectées sur les sources saisies. Après restauration, le build et la suite passent de nouveau.
- **Relais régimentaire intégré.** Dans un scénario au réseau explicite, un rapport de contact emprunte les destinations bataillon, régiment et division, avec une date de réception propre à chacune. Le guide de cette itération est conservé dans `feb55be:docs/ITERATION_EN_COURS.md`.
- **Vérification du relais régimentaire.** Les trois fichiers C# de `feb55be` correspondent à la saisie vérifiée, après normalisation des fins de ligne. Dans une archive de `f0af384` complétée par ces fichiers, sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local, le build Release donne **0 avertissement et 0 erreur**, les **17 cas du réseau** (dont 6 nouveaux) et les **1 101 tests** de la suite passent, aucun ignoré. Les **10 mutations** sont détectées. Après restauration, le build et la suite passent de nouveau.
- **Régiments intégrés.** Une division peut rattacher un régiment en bloc. `Division.Battalions` expose les mêmes bataillons, directs ou régimentaires, dans l’ordre des rattachements. Le témoin à trois bataillons reprend l’organisation du régiment d’infanterie américain de 1944. Le scénario fournit la composition. Le guide de cette itération est conservé dans `f0af384:docs/ITERATION_EN_COURS.md`.
- **Vérification du commit régiments.** Dans une archive de `f0af384` sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local, le build Release donne **0 avertissement et 0 erreur**, les **18 cas de hiérarchie** (dont 12 nouveaux) et les **1 095 tests** de la suite passent, aucun ignoré. Les **20 mutations** sont détectées sur les sources saisies. Après restauration, le build et la suite passent de nouveau.
- **Réserve du bataillon.** Lors du rattachement d’une bataille tactique préparée, le scénario peut fournir un profil qui active l’approbation et le mouvement de renfort. Il attribue le secteur prioritaire séparément. Le test d’intégration suit le même déploiement jusqu’à l’arrivée. Le guide de cette itération est conservé dans `1aa5be7:docs/ITERATION_EN_COURS.md`.
- **Vérification du commit.** Dans une archive de `1aa5be7` sous Debian WSL avec le SDK 10.0.401 et le cache NuGet local, le build Release donne **0 avertissement et 0 erreur**, les **33 cas de rattachement** et les **1 083 tests** de la suite passent, aucun ignoré. Les deux nouveaux cas détectent les **3 mutations** prévues. Après restauration du commit, le build et les 1 083 tests passent à nouveau.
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

### 3e.2c — Commit vérifié en copie

- **Guide.** `Téléchargements\Itérations_Jeu\WoF-3e2c-controle-horaire-des-secteurs.txt` réunit les blocs commentés de `EngagementSystem.cs`, `TacticalSectorOccupationControl.cs`, `EngagementBattleAttachmentTests.cs` et l'entrée du journal.
- **Vérification des blocs.** Archive de `f1912ba` sous Debian WSL, SDK 10.0.401 et cache NuGet local. Le build Release donne **0 avertissement et 0 erreur**, le filtre `FullyQualifiedName~EngagementBattleAttachmentTests` passe **16 cas sur 16** (9 nouveaux) et la suite passe **1 007 tests sur 1 007**, aucun ignoré.
- **Mutations jetables sur les blocs.** **15 sur 15** détectées. Remplacer la diplomatie du seul contrôle fait notamment échouer l'assertion d'identité sur cette instance. Après rétablissement des blocs, le build et les 1 007 tests réussissent de nouveau.
- **Vérification de la saisie.** Dans une archive de `2ce8604` sous Debian WSL avec le SDK 10.0.401, le build Release donne **0 avertissement et 0 erreur**, les **16 cas ciblés** et les **1 007 tests** de la suite passent, aucun ignoré. Les **15 mutations** sont également détectées sur les sources saisies. Après restauration, le build et les 1 007 tests réussissent de nouveau.

### Préalable à 3e.4 — Évaluation des compagnies vides

- **Guide.** `Téléchargements\Itérations_Jeu\WoF-3e4-prealable-bataillons.txt` contient les blocs de l'évaluateur et les deux tests de tick, ainsi que l'ajout à saisir dans « Correctifs Post build et tests » de 3e.1b.
- **Vérification des blocs.** Dans une archive de `2ce8604` sous Debian WSL avec le SDK 10.0.401, le build Release donne **0 avertissement et 0 erreur**. Les **18 tests de rattachement**, les **44 tests de l'évaluateur** et les **1 009 tests** de la suite passent, aucun ignoré.
- **Mutations jetables.** **9 sur 9** détectées. Le test exige exactement **75** de capacité de combat et **85** de cohésion. La capacité passe à **100** si la compagnie vide est écartée, à **60** avec le poids du soutien et à **50** avec celui de la première ligne. Après restauration des blocs, le build et les 1 009 tests réussissent de nouveau.
- **Saisie locale vérifiée le 5 décembre.** Dans une archive de `2ce8604` avec l'évaluateur et les tests réellement saisis, le build Release donne **0 avertissement et 0 erreur**, les **18 tests de rattachement**, les **44 tests de l'évaluateur** et les **1 009 tests** de la suite passent. Les **9 mutations** sont également détectées sur les sources saisies. L'ajout au journal figure dans les correctifs de 3e.1b.

### 3e.4a — Commit vérifié en copie

- **Guide.** `Téléchargements\Itérations_Jeu\WoF-3e4a-placement-renforts.txt` réunit les blocs de `EngagementBattlePreparation.cs`, `EngagementBattleBuilder.cs`, `EngagementBattleConstructionTests.cs` et l'entrée du journal. Le plan réutilise les zones initiales, place les compagnies en réserve dans leur arrière et refuse le lot entier si les centres disponibles ne suffisent pas.
- **Vérification.** Archive de `2ce8604` sous Debian WSL avec le préalable réellement saisi, SDK 10.0.401. Le build Release donne **0 avertissement et 0 erreur**. Les **35 cas de construction** (15 nouveaux) et les **1 024 tests** de la suite passent, aucun ignoré. Les **17 mutations** sont détectées. Après restauration, le build et les 1 024 tests réussissent de nouveau.
- **Vérification de la saisie.** Dans une archive de `0fff8bd` sous Debian WSL, le build Release donne **0 avertissement et 0 erreur**, les **35 cas de construction** et les **1 024 tests** de la suite passent, aucun ignoré. Les **17 mutations** sont détectées sur les sources saisies. Après restauration, le build et les 1 024 tests réussissent de nouveau.

### 3e.4b — Commit vérifié en copie

- **Guide.** `Téléchargements\Itérations_Jeu\WoF-3e4b-admission-renforts.txt` réunit les blocs de `EngagementSystem.cs`, `SimulationEngine.cs`, `EngagementBattleAttachmentTests.cs` et l'entrée du journal. Les deux chemins d'arrivée admettent le lot complet ou enregistrent l'attente. La relance vise l'engagement retenu, et un ordre de retrait en province ne lève l'attente qu'au départ effectif.
- **Vérification des blocs.** Archive de `0fff8bd` sous Debian WSL, SDK 10.0.401. Le build Release donne **0 avertissement et 0 erreur**. Les **31 tests de rattachement** (13 nouveaux) et la suite de **1 037 tests** passent, aucun ignoré. Les **23 mutations** sont détectées. Après restauration, le build et les 1 037 tests réussissent de nouveau.
- **Vérification du commit.** Archive de `87fdc85` sous Debian WSL, SDK 10.0.401, avec restauration depuis le cache NuGet local. Le build Release donne **0 avertissement et 0 erreur**. Le filtre `FullyQualifiedName~EngagementBattleAttachmentTests` passe **31 cas sur 31** et la suite passe **1 037 tests sur 1 037**, aucun ignoré. Les **23 mutations** sont détectées sur les sources saisies. Après restauration, le build et les 1 037 tests réussissent de nouveau.

### Complément horaire au quart — Préalable intégré

- **Périmètre.** Le créateur a explicitement validé un seul lot de **huit fichiers**, documents et journal compris, par exception à la limite habituelle de six.
- **Guide.** `WoF-complement-exposition.txt` contient les blocs commentés de `TacticalPersonnelExposure.cs`, `EngagementBattleBuilder.cs`, `TacticalHourlyCombatOrchestrator.cs`, `TacticalHourlyCombatOrchestratorTests.cs` et l’entrée du journal. Les trois documents de conception et de reprise sont actualisés localement.
- **Règle.** En début de cycle, après les mouvements et la préparation des contacts mobiles et avant les ordres de tir, le moteur complète depuis leur réserve les répartitions enregistrées de première ligne, hors transit et sans déroute. La cible est commune au déploiement initial et au complément. Le transfert laisse intacts l’effectif physique, les hommes à l’abri et la profondeur.
- **Vérification des blocs.** Archive de `87fdc85` sous Debian WSL, SDK 10.0.401 et cache NuGet local. Build Release à **0 avertissement et 0 erreur**, **98 cas ciblés sur 98** dans les tests de l’orchestrateur et de la construction, et **1 056 tests sur 1 056**, aucun ignoré. Les **19 cas ajoutés** comprennent une usure partielle de 24 hommes et une arrivée réelle de mouvement à 10 % complétée jusqu’au quart.
- **Mutations jetables.** **21 sur 21** détectées. Le déplacement avant l’arrivée laisse 10 exposés au lieu de 25 et fait échouer le témoin. Après restauration, les 1 056 tests passent de nouveau. La permutation avec la préparation du contact mobile est classée équivalente pour une répartition déjà enregistrée. Un contact qui rend explicite une ancienne répartition implicite peut changer l’éligibilité au complément. Ce cas est hors matrice.
- **Vérification fonctionnelle.** `tactical-density 500` sur les blocs conserve les compteurs du commit de référence aux 14 passages (3 échauffements et 11 mesures), dont 361 rapports, 89 salves, 2 670 coups et 1 tué. Chaque passage crée une bataille neuve et joue uniquement la première heure. Relancer le benchmark sur le commit réellement saisi.
- **Vérification de la saisie.** Copie exacte de l’index des huit fichiers sur `87fdc85`, Debian WSL, SDK 10.0.401 et cache NuGet local. Le build Release donne **0 avertissement et 0 erreur**, et les **1 056 tests sur 1 056** passent, aucun ignoré. Le commit `51d7460` contient exactement les fichiers indexés qui ont été vérifiés.

### Ligne de feu, abri et profondeur sous protection partielle — Intégrée dans `3937ddd`

- **Périmètre.** Le créateur a explicitement validé un seul lot de quatorze fichiers, par exception à la limite habituelle de six. Sept fichiers de production, trois de tests, trois documents et le journal. Le guide livré pour ce lot contenait les blocs commentés et l’entrée du journal, qui rappelle cette décision.
- **Règle.** Seule la ligne de feu sert les armes. Les hommes à l’abri partagent son emprise et une bande distincte représente la réserve en profondeur. Les deux groupes restent vulnérables sous protection partielle. Les pertes sont calculées et imputées par groupe. Le complément au quart puise dans la réserve survivante.
- **Vérification en copie.** Sur une archive de `51d7460` sous Debian WSL, les blocs compilent en Release avec **0 avertissement et 0 erreur**, et **1 081 tests sur 1 081** passent, aucun ignoré. À 300 m, avec 33 hommes par groupe et les réglages par défaut, les probabilités par coup valent environ 0,0287938 % en ligne, 0,00287855 % à l'abri et 0,00287847 % en réserve. Le témoin vérifie aussi que la probabilité conditionnelle de l'abri vaut 10 % de celle de la ligne. Le témoin décentré vérifie l'effet de la part latérale sur la réserve.
- **Vérification après la saisie.** Le créateur a confirmé que la suite passe après la correction du tick manquant dans le test du complément. La copie jetable de sa saisie avec ce correctif donne **1 081 tests réussis**, aucun ignoré, et un build Release sans avertissement ni erreur.
- **Mutations jetables sur les blocs.** Les tests ciblés détectent les **27 mutations sur 27**. Les témoins couvrent notamment l'ordre des tirages, la protection des groupes, le débit physique unique et le complément limité à la réserve survivante.
- **Adaptations des tests.** Le témoin du rapport sans pertes utilise une létalité et une indisponibilité nulles. À zéro exposé, un autre témoin vérifie séparément que l'abri et la réserve peuvent être touchés. Le test d'application des pertes garde son bilan historique de 13 tués et 20 blessés en ligne pour 60 coups consommés en ligne. Un témoin distinct vérifie l'addition des pertes des groupes. Les cas du complément conservent 24 tués puis 19 exposés et 25 tués puis 18 exposés. Le montage avec zéro homme à l'abri part de 75 réservistes et en garde 57 au tir suivant.
- **Compteurs en copie.** Les 14 passages de `tactical-density 500` donnent les mêmes compteurs avant et après, avec 361 rapports, 89 ordres et 89 salves, 2 670 coups, 1 tué, 510 prises par occupation et 0 par encerclement. Une bataille conservée pendant 12 heures, à graine identique, donne les mêmes compteurs à chaque heure dans les deux copies. Le cumul est de 19 293 coups, 1 tué et 1 blessé, tous deux en ligne. L’abri et la réserve n’enregistrent aucune perte dans ce scénario. Leur vulnérabilité est vérifiée par des témoins dédiés.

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
| 3e.2c | `2ce8604` | Contrôle horaire des secteurs après le combat |
| 3e.4a | `0fff8bd` | Préparation du placement des renforts et correctif d'évaluation des compagnies vides |
| 3e.4b | `87fdc85` | Admission et attente des renforts en province et sur liaison |
| Complément horaire | `51d7460` | Reconstitution de la ligne de feu au quart à partir de la réserve de compagnie |
| Ligne de feu, abri et profondeur | `3937ddd` | Protection partielle et pertes de tir direct par groupe |
| Réserve du bataillon | `1aa5be7` | Approbation et mouvement d’une compagnie de réserve sur option, dans une bataille tactique préparée |

Un appel explicite à `AttachPreparedTacticalBattle` rattache la bataille à l'`EngagementSystem`. Le tick existant exécute ensuite l'orchestrateur enregistré. La détection continue à créer les engagements en mode Legacy.

### Suite, dans l'ordre retenu par le créateur

Le placement des divisions qui arrivent dans une bataille de province déjà préparée est intégré et vérifié. Pour le chantier des engagements, l'ordre prévu est 3e.5a, 3e.5b, puis la fin d'engagement et l'attribution de la province (à placer), 3e.6a et 3e.6b. Le contenu de ces étapes est dans `CONCEPTION_CHAMP_DE_BATAILLE.md`, section 8.

- **Suite du chantier régiments.** Le relais et l’affectation explicite des opérateurs radio du régiment sont vérifiés dans des scénarios autonomes. La démonstration du client utilise encore une liaison directe entre bataillon et division (`TacticalIntelligenceDemoScenario.cs:202`). La désignation automatique des opérateurs, le raccordement au cycle de jeu et les rapports d’état ami restent à cadrer. Voir la section « Renseignement et vue du joueur » de [CONCEPTION_WOF.md](CONCEPTION_WOF.md#renseignement-et-vue-du-joueur).
- **Vérifications restantes sur `3937ddd`.** Les mutations et les mesures de la ligne de feu, de l'abri et de la profondeur portent sur les blocs avant saisie. Pour terminer la vérification sur ce commit, rejouer les mutations, `tactical-density 500` et la comparaison sur plusieurs heures. Les autres préalables de la section 8 restent à trancher avant de proposer le raccordement automatique de 3e.5a. La section 9 demande aussi de reprendre les signatures de mouvement et la dissimulation. La section 10 laisse ouverte la source des relèvements entre provinces.
- **Échec tardif d'un tick.** Si une bataille termine le combat et le contrôle à H, puis qu'une autre échoue avant l'avance de l'horloge, la première a déjà consommé H. Sa garde d'heure refuse alors une relance au même H. La reprise après cet échec est hors du périmètre de 3e.2c.
- **Avant 3e.4.** Deux diagnostics ciblés sur une archive de `2ce8604` confirment deux cas. Un tick complet réussit après que toutes les compagnies d'une division déjà déployée sont tombées à zéro et que leur exposition a été synchronisée. Si une compagnie est à zéro dès la préparation d'un bataillon mixte, elle n'est pas déployée et le premier tick est refusé avec « Battalion is only partially deployed. ». L'orchestrateur et `ValidateTacticalHour` refusent aussi une division engagée dépourvue de déploiement.
- **Arrivée d'un renfort avant 3e.4.** Deux diagnostics Release sur une archive de `2ce8604` ont exercé une arrivée en province et un contact sur liaison. Dans les deux cas, la division rejoint l'engagement à l'heure 2 avec sa provenance enregistrée et aucun déploiement. À l'heure suivante, `ValidateCanRun` refuse la division non représentée et l'horloge reste à 2.
- **Départ au segment suivant.** Un diagnostic Release sur une archive de `0fff8bd` confirme qu'un renfort de province déjà admis peut commencer le segment suivant à la fin de son tick d'arrivée s'il en avait un en file. Le test part d'un vrai trajet de la province voisine, puis vérifie que la division est engagée et a pourtant déjà démarré le segment suivant à l'heure 2.
- **Perception d'un déploiement ajouté.** Deux diagnostics Release sur une archive de `0fff8bd` ajoutent manuellement un renfort après une première passe. Au tick suivant, la perception accepte sa référence en réserve et l'observateur ne dispose d'aucune localisation du renfort. Dans le témoin où il passe en première ligne et se trouve devant un observateur ennemi à 10 m, la passe produit une localisation actuelle de ce déploiement et un rapport à l'heure attendue.
- **Avant 3e.5, réponses dues.** Le sort des engagements refusés après le retrait de Legacy, la fin d'un engagement tactique et l'attribution de la province, et la coexistence d'engagements dans une même province. Voir la section 8 de `CONCEPTION_CHAMP_DE_BATAILLE.md`.
- **3e.5a** exige l'accord explicite du créateur. Elle devra passer et tester la diplomatie du moteur (sans elle, deux pays différents sont tenus pour ennemis).

### Limites connues

- **Renfort en attente sur liaison.** La division en attente reste exclue de la création de nouvelles rencontres. Une colonne ennemie peut donc franchir le point d'attente sans déclencher de rencontre avec elle. La colonne reste soumise aux règles de contact du combat déjà présent.
- **Pause de trajet après une rencontre.** À la clôture, le moteur appelle `ResumeTransitAfterEngagement` pour les participants non brisés. Si leur trajet existe encore, il reprend même si le joueur l'avait mis en pause avant l'admission. La conservation de la pause en 3e.4b concerne l'attente avant admission. La reprise des trajets après combat reste à traiter séparément.
- Les réglages de la protection de l'abri et de la profondeur sont provisoires. La posture ordinaire du jeu est debout et le couvert est nul. Le feu indirect reste hors de ce modèle.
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
