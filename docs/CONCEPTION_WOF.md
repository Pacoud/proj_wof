# WoF — Vision, principes et décisions de conception

**Document de conception pour tous les agents — reconstitué depuis l'export des conversations, complété le 22 novembre 2026 avec les décisions prises avec Claude, puis rafraîchi le 4 décembre 2026.**

Ce document expose **ce que WoF doit devenir**, non simplement ce que les classes C# font déjà. Pour l'état du code, consulter `ETAT_PROJET.md` (même dossier `docs/`) ; pour le terrain tactique, `CONCEPTION_CHAMP_DE_BATAILLE.md`. Les écarts connus entre cette conception et le code sont regroupés en section 16.

## Comment lire ce document

- **[RETENU]** : souhait explicitement confirmé par le créateur ou orientation adoptée dans la discussion.
- **[PRINCIPE]** : contrainte architecturale réaffirmée et cohérente avec les orientations retenues.
- **[ENVISAGÉ]** : idée discutée favorablement mais encore à spécifier, prioriser ou valider.
- **[ILLUSTRATIF]** : ordre de grandeur, exemple pédagogique ou suggestion de l'assistant, **pas** un engagement de conception.
- **[ÉTAT RAPPORTÉ]** : implémentation ou validation rapportée dans les conversations, à comparer avec la branche et le commit effectivement disponibles.

Les transcriptions sont rangées dans le dossier local `passation/`, ignoré par Git. **[C:22-11]** désigne les décisions prises avec Claude les 21 et 22 novembre 2026, non transcrites. Les sources renvoient à deux transcriptions intégrales des **messages visibles** : **A** = « Concevoir un prototype stratégique » (septembre–octobre 2026), **B** = « Reprise du projet WoF » (octobre–novembre 2026). Une référence comme `[A:M0214]` identifie une intervention datée, avec son lien dans le fichier joint.

> **Règle de fidélité :** une suggestion même très détaillée de l'ancien assistant n'est pas une décision du créateur tant que celui-ci ne l'a pas approuvée. Ne jamais transformer une idée ouverte en fonctionnalité obligatoire.

## Décisions des 21–22 novembre 2026 — prioritaires sur les sections suivantes

Ces décisions ont été prises par le créateur avec Claude, les 21 et 22 novembre 2026. Elles sont notées **[C:22-11]**. Elles ne figurent pas dans les transcriptions A et B. **En cas de contradiction avec une section plus ancienne de ce document, elles prévalent.** Les passages anciens concernés portent la mention *[MODIFIÉ le 22 nov.]*.

### Vocabulaire spatial

| Terme retenu | Taille de référence | Correspondance dans les sections plus anciennes |
| --- | --- | --- |
| Province | environ 25 km de côté | Province |
| Grand secteur | environ 1 à 1,5 km | « Secteur » (§4) |
| Petit secteur | environ 200 m, case hexagonale | « Position » (§4), `BattleSector` dans le code actuel |
| Zone arrière | hors des grands secteurs de combat, dans la province | « Arrière » des schémas de B:M0022 |

### Terrain et espace

- **[RETENU] Une bataille correspond à une province.** Plusieurs grands secteurs peuvent former ensemble une grande bataille. Il n'y a pas de bataille qui s'étende sur plusieurs provinces pour l'instant ; c'est une piste **[ENVISAGÉ]** pour plus tard. Cette décision remplace le champ de bataille local à chaque bataille décrit en B:M0022.
- **[RETENU] Taille des provinces : environ 25 km de côté, variable selon le terrain.** Environ 15 km dans les villes et les montagnes, 40 à 50 km dans les steppes et les déserts. Trois raisons :
    - Le front d'une division doit y tenir : 6 à 10 km en défense, 2 à 5 km en attaque.
    - L'artillerie divisionnaire, qui portait à environ 11 à 12 km, doit pouvoir tirer depuis la zone arrière sans sortir de la province.
    - Traverser une province prend environ une journée de marche.
- **[RETENU] Les grands secteurs mesurent environ 1 à 1,5 km**, l'ordre de grandeur du front d'un bataillon en défense (730 à 1 370 m dans le manuel américain FM 7-5 de 1940, cité en B:M0022). Une province en compte quelques centaines, et chacun regroupe plusieurs dizaines de petits secteurs.
- **[RETENU] Les petits secteurs forment une grille hexagonale régulière d'environ 200 m.** Chaque case porte son propre terrain, et les voisins se calculent au lieu d'être stockés. Une rivière est un bord de case infranchissable, sauf aux ponts. La grille est un **index de simulation, invisible pour le joueur** (voir « Interface »).
- **[RETENU] Emprise des compagnies** (confirmation de C2.4b.3, B:M0029–M0034). Une compagnie a un secteur principal, et son front peut couvrir les petits secteurs voisins, sans être dupliquée. Une compagnie tenant 300 à 550 m de front couvre donc 2 à 3 petits secteurs. `TacticalCompanyFootprint` et `TacticalSectorPresenceIndex` doivent être branchés dans la détection, le tir et le contrôle des secteurs, et non supprimés.
- **[RETENU] Le terrain se définit au niveau le plus fin ; l'échelle supérieure le résume.**
    - Le type de la province sert de consigne au générateur.
    - Chaque grand secteur est décrit par son terrain dominant, son altitude moyenne et ses éléments (rivière, route, localité, forêt, crête).
    - Les petits secteurs sont générés conformément à leur grand secteur.
    - Le terrain de la province est un résumé de ses grands secteurs ; l'échelle stratégique s'en sert, notamment pour les vitesses de déplacement.
    - Les éléments linéaires (rivières, routes, voies ferrées, crêtes) sont tracés d'abord à l'échelle de la province, comme des lignes continues, pour ne pas s'arrêter net à la frontière d'un secteur.
- **[RETENU] Le terrain est régénéré de façon déterministe à partir d'une graine, et seules les modifications sont stockées.** On sauvegarde les tranchées, les ponts détruits, les ruines et le contrôle des secteurs. Le terrain n'est généré que là où il y a des troupes. Ni les petits ni les grands secteurs ne sont conservés en permanence pour toute la carte : l'Europe jusqu'à l'Oural en compterait environ 6 millions de grands et 250 millions de petits.
- **[ENVISAGÉ] Source du terrain.** Des données géographiques réelles à terme. D'abord, une génération semi-aléatoire, éventuellement assistée par IA à partir de cartes topographiques. La reproduction fidèle de lieux réels passe au second plan pour l'instant.
- **[RETENU] Le relief masque la vue.** La ligne de vue parcourt les cases qu'elle traverse et compare leur altitude : un secteur montagneux cache la plaine qui se trouve derrière lui. Ce n'est pas implémenté au commit `14a7140`, où seuls les obstacles tracés à la main (`LineObstacles`) bloquent la vue.
- **[RETENU] Chaque camp dispose d'une zone arrière dans la province**, hors des grands secteurs de combat.
    - Elle accueille les réserves, les QG, l'artillerie divisionnaire, les dépôts et l'évacuation des blessés.
    - Elle n'est pas intouchable : l'aviation et l'artillerie lourde peuvent la frapper, et elle devient exposée quand les grands secteurs qui la couvrent sont perdus.
    - Elle est l'endroit où brancher l'évacuation des blessés et l'approvisionnement des compagnies.

### Hiérarchie et commandement

- **[RETENU] Ajout d'un échelon régiment : `Division → Régiment → Bataillon → Compagnie`.** Historiquement, le régiment coordonnait ses bataillons et disposait de ses propres armes d'appui. Pour le renseignement, c'est un relais de plus, avec son délai. Remplace la hiérarchie du §3.
- **[RETENU] Le joueur ne donne que des ordres de déplacement à ses divisions.** Le combat se déroule ensuite en cascade, et le QG décide. Plus de manœuvre pour le joueur est **[ENVISAGÉ]** à terme.
- **[RETENU] La mission découle du déplacement.** Une division qui entre dans une province tenue par l'ennemi reçoit une mission d'attaque ; celle qui s'y trouve déjà, une mission de défense. Si les deux arrivent en même temps, c'est une bataille de rencontre. L'avantage du défenseur vient uniquement de causes physiques (s'enterrer progressivement, posture, terrain), jamais d'un bonus de statut. C'est compatible avec la règle des batailles de rencontre du §8.
- **[RETENU] La posture de tir dépend de la mission.** Une compagnie en attaque tire pour avancer. Une compagnie en défense tire surtout quand elle est attaquée, ou sur une cible d'occasion. La discipline de feu ménage les munitions, et les secteurs calmes existent. Ce n'est pas le cas au commit `14a7140`, où chaque compagnie de première ligne tire chaque heure sur toute cible localisée.
- **[RETENU] Un bataillon peut recevoir un ou plusieurs grands secteurs** de la division, tant que ça reste réaliste et ne fait pas exploser les calculs.
- **[RETENU — 9 décembre 2026] Le bataillon engage ses propres compagnies de réserve.** Il décide d'engager une compagnie de sa réserve et lui donne l'ordre de rejoindre le secteur à renforcer. La compagnie conserve son rattachement au bataillon.
- **[ENVISAGÉ] Les réserves des échelons supérieurs.** Le régiment pourrait engager son bataillon de réserve, et la division son régiment ou ses bataillons de réserve. La remontée d'une demande en l'absence de réserve au bataillon reste à décider.

### Bataille, contrôle et fin

- **[RETENU] Deux divisions ennemies dans une même province sont toujours en engagement.** Le contact et les tirs émergent ensuite de la détection, selon le terrain et la météo. Une compagnie cachée bénéficie d'un avantage de surprise : elle tire déjà la première, et un bonus de premier contact reste **[ENVISAGÉ]**.
- **[RETENU] Contrôle des secteurs.**
    - Un petit secteur appartient au dernier camp qui l'a occupé seul, ou à défaut au contrôleur initial de la province.
    - Un petit secteur vide entièrement entouré par l'ennemi change de main.
    - Un grand secteur change de main quand un camp contrôle tous ses petits secteurs.
    - La province change de main à un seuil de grands secteurs contrôlés. La valeur du seuil et une hystérésis, pour éviter les bascules à chaque heure, sont **[ENVISAGÉ]**.
- **[ENVISAGÉ] Flanc.** Le contrôle d'un grand secteur procure des avantages ou désavantages vis-à-vis des secteurs voisins, sans effondrement automatique de tous les bataillons. Ça prolonge §9.
- **[RETENU] Un bataillon décroche** sur ordre, ou quand la cohésion de ses compagnies s'est effondrée. Il reste dans la province, dans la zone arrière.
- **[RETENU] L'engagement ne se termine que de deux façons :** sur ordre explicite de retraite, ou sur décision du QG divisionnaire quand tous ses bataillons ont décroché ou que le combat lui paraît perdu. Ce jugement repose sur sa vision partielle de la situation.
- **[RETENU] Encerclement et reddition.** Un bataillon dont la route de repli est coupée tient, cherche à percer ou se rend. La reddition alimente `MissingOrCaptured`.
- **[RETENU] L'organisation divisionnaire devient une valeur dérivée** de la cohésion des formations subordonnées, et non un compteur indépendant. Ça précise l'entrée [ENVISAGÉ] du §9 ; voir aussi B:M0242.
- **[RETENU] Le combat Legacy est un reliquat**, et non le niveau basse résolution du §5. Il sera retiré quand chaque engagement recevra automatiquement son champ de bataille et le déploiement de ses compagnies. La résolution fine viendra plus tard, pour les terrains complexes seulement (villes, montagnes, points très défendables).

### Renseignement et vue du joueur

- **[RETENU] Le joueur ne voit que ce qui est remonté** des compagnies vers les bataillons, puis les régiments, puis la division. Sa vue est la somme de ce que savent ses QG divisionnaires. Rien n'est encore décidé au-dessus de la division. Zoomer ne change ni le déroulement ni l'information.
- **[RETENU] Les forces amies sont connues par des rapports, avec des délais** qui dépendent des moyens de transmission et de la doctrine. Une compagnie détruite mais non signalée reste affichée comme une présence fantôme. Au commit `14a7140`, l'évaluation des bataillons lit encore directement l'état réel de leurs compagnies.

### Interface

- **[RETENU le 29 décembre 2026] Godot .NET (C#) pour le client graphique de WoF.** La simulation reste indépendante du moteur graphique. Une comparaison avec Stride reste facultative.
- **[RETENU] La grille hexagonale est invisible.**
    - Le terrain est affiché de façon continue (relief, rivières, routes, localités), à partir des mêmes données que la simulation.
    - Les unités ont des positions continues, sans alignement sur les centres de cases.
    - Le front et le contrôle sont dessinés par des lignes lissées, jamais par des cases coloriées.

### Temps, échelle et performance

- **[RETENU] Jeu solo.** Le déterminisme sur une seule machine suffit pour les tests, les replays et les sauvegardes. Le multijoueur est une perspective lointaine, qui demanderait alors une arithmétique contrôlée.
- **[RETENU] Temps réel avec pause, tick d'une heure par défaut.** Un tick de 30 minutes est **[ENVISAGÉ]**. Proposition : faire de la durée du tick un paramètre, car une vingtaine de grandeurs sont aujourd'hui exprimées « par heure ».
- **[ILLUSTRATIF — cible de travail] Environ 10 000 compagnies actives par tick.** Seelow représente de l'ordre de 5 000 à 10 000 compagnies, et un front complet de batailles simultanées le même ordre de grandeur. Conditions pour y arriver :
    - générer le terrain à la demande ;
    - utiliser des structures indexées, car les listes de liaisons parcourues à chaque recherche ne tiennent pas à 15 000 secteurs ;
    - faire dépendre le coût d'une heure des compagnies actives, jamais du nombre de secteurs ;
    - indexer la ligne de vue par la grille ;
    - paralléliser les batailles indépendantes, chacune avec sa propre graine.
- **[RETENU] Calibrage historique.**
    - Comparer les pertes et les vitesses d'avance à des scénarios de référence. Les travaux de Dupuy donnent environ 1 à 2 % de pertes par jour pour une division en combat soutenu ; ce chiffre est à vérifier dans les sources.
    - L'artillerie et les mortiers ont causé la majorité des pertes. Les armes légères doivent donc être calibrées sur leur seule part des pertes, pas sur le total.

### Priorités de développement

1. **[RETENU] Un système de combat universel et fonctionnel.** Génération automatique du champ de bataille de chaque engagement, déploiement automatique, chaîne horaire complète, remontée des conséquences et fin de bataille. C'est la condition pour retirer le combat Legacy.
2. **[RETENU] L'artillerie immédiatement après.** Des batteries placées en zone arrière tirent sur les petits secteurs, guidées par des observateurs reliés par les transmissions. Les mortiers peuvent servir de premier tir indirect, avec la même architecture.
3. **[RETENU] Les types de compagnies, dans l'ordre :** mitrailleuses, mortiers, antichar, antiaérien, puis blindés. Le génie sera représenté, mais sa forme reste ouverte. Proposition : traiter l'antiaérien après l'aviation, sinon il n'aura pas de cible.
4. **[ENVISAGÉ] La nuit et la météo**, pièces clés du combat des compagnies, plus tard.
5. **[ENVISAGÉ] L'aviation et la marine**, plus tard.

### Précisions du 25 novembre 2026

Décisions prises avec les agents pendant les étapes 2c et 3. Le détail et les valeurs sont dans `CONCEPTION_CHAMP_DE_BATAILLE.md`. Elles précisent les décisions des 21–22 novembre sans les contredire.

- **[RETENU] Contrôle des secteurs.** L'encerclement agit sur des poches de cases vides, pas sur des cases isolées. Un grand secteur garde son détenteur tant qu'un pays ne tient pas toutes ses cases. La jauge est pondérée par le nombre de cases réelles. Le contrôle est recalculé en entier à chaque passe, sans mise à jour ciblée. La déroute est reportée : le moteur ne la déclenche pas encore. La province ne change pas de main pendant l'engagement.
- **[RETENU] Provenance et bord d'entrée.** La provenance d'une division est gelée dans l'engagement quand elle le rejoint. Le bord d'entrée vaut ±30° autour du relèvement de la province voisine.
- **[RETENU, provisoire] Engagement sans rôles.** Quand la détection ne donne pas les deux camps (arrivées simultanées, guerre déclarée entre divisions déjà présentes), le camp du pays qui contrôle la province fait face, sinon un tirage déterministe en désigne un. C'est une convention de déploiement, pas une règle de mission : aucune mission n'est enregistrée. Pour une arrivée simultanée, la bataille de rencontre reste à concevoir, quand les compagnies pourront se déplacer.
- **[RETENU] Refus en bloc.** Une division participante sans ressources hiérarchiques fait refuser toute la bataille, qui reste alors en combat Legacy, pour ne jamais mélanger les deux sources de ressources. Ce que devient un engagement refusé quand Legacy sera retiré reste à décider.
- **[ILLUSTRATIF] Exposition des compagnies déployées.** La cible est le quart inférieur de l'effectif courant, avec un minimum d'un homme tant que l'effectif est positif. Au déploiement, personne n'est à l'abri. Le complément horaire approuvé avant le raccordement automatique réutilise cette cible pour la première ligne, en puisant dans la réserve interne. La valeur est provisoire. Voir `CONCEPTION_CHAMP_DE_BATAILLE.md`, section 8.
- **[RETENU] Ligne de feu, abri et réserve de compagnie.** La ligne de feu sert les armes. Les hommes à l’abri partagent son emprise et la réserve occupe une bande arrière sur le même front. Le tir direct peut atteindre les deux groupes protégés. Les pertes sont imputées par groupe et le complément au quart utilise la réserve survivante. Voir la section 8 de `CONCEPTION_CHAMP_DE_BATAILLE.md`.
- **[RETENU] Ordre de l'étape 3.** 3e.2a, 3e.2b, 3e.2c, 3e.4, 3e.5a, 3e.5b, fin d'engagement et attribution de la province, 3e.6a, 3e.6b. Le raccordement automatique (3e.5a) exige l'accord explicite du créateur.

## 1. Le cœur de la vision

**[RETENU] WoF est un jeu de grande stratégie militaire plus réaliste et détaillé que *Hearts of Iron IV* (notamment avec l'inspiration *BlackICE*), tout en restant intéressant à jouer.** Dès la première discussion, le créateur demandait quelles mécaniques devraient changer pour réaliser cet objectif. La Seconde Guerre mondiale a ensuite été choisie explicitement comme période de référence initiale. Cela n'impose pas de rendre tout le moteur intrinsèquement dépendant de cette période. Sources : [A:M0013](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0013), [A:M0214](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0214), [A:M0216](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0216).

**[RETENU] Ne pas remplacer un combat abstrait par un combat abstrait avec davantage de paramètres.** La différence recherchée est *causale* : les événements découlent de la composition, des positions, de la manœuvre, de la perception, de la logistique, de la météo, de la cohésion, des moyens de feu, du commandement et des pertes. Une division n'est pas simplement un nombre de puissance d'attaque ou de défense. Un résultat doit pouvoir s'expliquer par ce qui a eu lieu à l'intérieur des formations et sur le terrain. Source : [A:M0214–M0217](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0214).

**[PRINCIPE] Simuler des systèmes militaires interconnectés plutôt qu'une collection de bonus.** Les effets doivent remonter des niveaux physiques et tactiques vers les résultats opérationnels et stratégiques. Exemples conceptuels : météo → portance des sols / visibilité → mobilité, observation et appuis → tempo et décisions ; pertes réelles → compagnie → capacité d'un bataillon → comportement d'une division. Ces chaînes sont une ambition de conception, pas nécessairement des mécanismes déjà implémentés. Source : [A:M0215](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0215).

**[RETENU] Conserver la jouabilité stratégique.** Le réalisme ne doit pas obliger le joueur à commander directement des centaines de compagnies. Le joueur doit voir l'effet de ses décisions de doctrine, de matériel et de logistique dans les combats détaillés. Source : [A:M0326](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0326).

## 2. Ce qu'est une « bataille » dans WoF

**[RETENU] Une bataille n'est ni une unique formule ni un état homogène affectant toutes les divisions.** Elle est un ensemble évolutif d'affrontements locaux qui peuvent commencer, cesser, reprendre, se rejoindre et s'influencer. La bataille peut comporter simultanément des secteurs calmes, des secteurs où l'attaque échoue, une percée locale, des réserves en mouvement et des positions encore tenues. Sources : [A:M0218](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0218), [A:M0219](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0219).

**[RETENU] Les divisions entrent en contact à l'échelle de la carte ; les bataillons conduisent les engagements tactiques ; les compagnies constituent les unités physiques de combat.** Ce sont des responsabilités complémentaires, pas trois systèmes de pertes indépendants. Le créateur a demandé que la bataille puisse réunir environ une dizaine d'affrontements locaux dans un exemple, avec des localités, des environnements et des résultats différents selon les unités engagées ; ce **nombre n'est pas une limite fixe**. Source : [A:M0218](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0218).

**[PRINCIPE] Dissocier les concepts d'opération, de bataille, de secteur et d'affrontement local** : un secteur décrit une portion du terrain, pas forcément un affrontement unique ; plusieurs engagements peuvent se succéder dans un même secteur, ou engager plusieurs bataillons. L'ancien moteur d'`Engagement` stratégique devait être migré progressivement plutôt que supprimé d'un coup. Source : [A:M0219](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0219).

**[ENVISAGÉ] Phases de combat, chaînes de commandement humaines, météo granulaire, doctrines et personnalité des généraux.** Le créateur les a explicitement cités comme dimensions qu'il voudrait intégrer « tout ce qui peut l'être » à terme. Rien ne fixe encore un modèle détaillé et approuvé pour ces dimensions. Source : [A:M0214](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0214).

**[ILLUSTRATIF] Un combat peut mener à une percée sans pertes massives, ou à des pertes massives sans percée ; les bataillons voisins peuvent réagir aux changements de ligne.** Le moteur doit permettre ces résultats à partir des états et positions des forces, pas les imposer par des événements scriptés. Source : [A:M0217–M0219](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0217).

## 3. Les échelons militaires et la source unique de réalité

**[RETENU] Hiérarchie de base : `Division → Battalion → Company`.** Le bataillon est l'**échelon élémentaire de commandement tactique** ; la compagnie possède les effectifs, les armements, le matériel, les ressources, la position et les états tactiques dont dépendent réellement les interactions de combat. Le fait que les compagnies portent les tirs et les pertes ne signifie pas que le joueur doive les commander directement. Sources : [A:M0218–M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0218), [A:M0326–M0327](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0326). *[MODIFIÉ le 22 nov. : un échelon régiment s'intercale entre la division et le bataillon ; voir « Décisions des 21–22 novembre 2026 ».]*

**[PRINCIPE] Une ressource physique ne peut pas exister deux fois.** Hommes, véhicules, radios, armes, munitions, dommages et pertes doivent être comptés à un seul endroit vivant, puis agrégés aux niveaux supérieurs. En mode hiérarchique, les stocks des compagnies sont autoritaires ; les totaux des bataillons et divisions sont des agrégations. Les anciennes ressources divisionnaires de compatibilité ne sont pas un deuxième stock indépendant. Source : [A:M0436](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0436).

**[PRINCIPE] Distinguer formation physique et déploiement tactique.** Une compagnie conserve son identité et son inventaire quel que soit le secteur et la bataille ; un objet de déploiement décrit seulement où et comment elle agit. Ses effectifs ne sont pas recopiés dans une nouvelle réserve « tactique ». La cohésion, ses dommages et autres états pérennes doivent persister entre les batailles lorsque la logique le demande. Sources : [A:M0227](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0227), [B:M0251](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0251).

**[PRINCIPE] Les identifiants de bataillons et compagnies peuvent être locaux à leur hiérarchie.** Des identifiants numériques égaux ne prouvent jamais que deux formations sont identiques ; utiliser des références d'identité ou des identités composées appropriées. Source : [A:M0436](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0436).

**[ILLUSTRATIF] Une division d'environ 10 000 hommes** sert à tester la montée en charge, en comparant à des batailles historiques réunissant des millions d'hommes ; ce n'est pas une taille universelle ou garantie de chaque division. Source : [A:M0228](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0228).

## 4. Le champ de bataille hybride : décision structurante

**[RETENU] Modèle hybride : graphe de secteurs/positions + géométrie locale.** Le créateur a explicitement demandé d'approfondir cette solution et de la développer en priorité. Source : [A:M0220](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0220), [A:M0226](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0226).

La distinction essentielle : **le graphe exprime où les formations peuvent se déplacer et quels itinéraires sont ouverts ; la géométrie exprime ce qu'elles peuvent voir, atteindre et influencer.** Être voisins dans le graphe ne signifie ni se voir, ni pouvoir se tirer dessus. Les obstacles, les distances, les altitudes et l'orientation font la différence. Source : [A:M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0221).

**[PRINCIPE] Une zone ou un secteur n'appartient pas nécessairement à une seule formation.** Plusieurs compagnies ou bataillons peuvent occuper des positions d'un même secteur, tandis qu'un bataillon peut répartir ses compagnies entre plusieurs positions ; le secteur n'a pas « une compagnie = une case ». L'occupation doit respecter des contraintes de présence, d'accès et de compatibilité des positions, pas une équivalence comptable rigide. Source : [A:M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0221).

**[PRINCIPE] Secteur, position, compagnie et engagement sont distincts.** Une forêt de grande taille peut être un secteur comportant une lisière, une clairière et un carrefour ; les conditions de tir d'une position ne sont pas celles de toutes les positions de la forêt. Les compagnies peuvent être en première ligne, soutien, réserve ou repli. Source : [A:M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0221).

**[ENVISAGÉ] Les géométries doivent pouvoir devenir plus riches (2,5D, élévation, couvert, bâtiments, rues, lignes de vue, axes de franchissement).** Les schémas et classes proposés dans les premières conversations sont des modèles de départ, non un schéma final imposé au code. Source : [A:M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0221).

**[ILLUSTRATIF] Taille d'un secteur / nombre de secteurs :** différents exemples ont été évoqués (quelques secteurs pour un laboratoire ; certains découpages de l'ordre de 200 mètres ; dizaines à milliers de secteurs selon l'échelle). Aucun ne constitue une constante globale approuvée. Le nombre et la taille des secteurs doivent découler de la géographie, de la résolution choisie et des besoins de calcul, pas d'une correspondance fixe avec les effectifs. Sources : [A:M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0221), [A:M0229](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0229). *[MODIFIÉ le 22 nov. : tailles de référence retenues — province d'environ 25 km, grand secteur d'environ 1 à 1,5 km, petit secteur d'environ 200 m en grille hexagonale ; voir « Décisions des 21–22 novembre 2026 ».]*

## 5. Ultra-fine simulation et grands champs de bataille

**[RETENU] Priorité immédiate au modèle hybride ; l'ultra-fine est une perspective future.** Le créateur a proposé de conserver une résolution plus fine pour les grandes villes, les Alpes, les détroits et d'autres terrains exceptionnellement complexes, mais a explicitement demandé de ne pas l'implémenter avant le socle hybride. Sources : [A:M0222–M0226](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0222).

**[PRINCIPE] Le raffinement devrait dépendre d'abord de la complexité physique et militaire, pas du prestige historique du lieu.** Stalingrad, Paris, Cologne, cols et franchissements servent d'exemples, pas d'exceptions codées par nom de bataille. La topologie et les effets physiques sont plus importants que la célébrité d'un lieu. Source : [A:M0225](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0225).

**[RETENU] L'architecture doit supporter des batailles massives**, y compris comme référence de conception des affrontements tels que les hauteurs de Seelow. Il faut les représenter par une mosaïque d'engagements locaux qui coexistent et interagissent, sans instancier un objet Soldat pour chacun des millions d'hommes engagés. Sources : [A:M0228–M0231](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0228).

**[PRINCIPE] Un seul état physique, différents niveaux de résolution.** Le niveau de détail ne doit pas dupliquer les stocks ni créer deux batailles incompatibles. Il ne devrait pas changer simplement parce que l'utilisateur zoome. Une résolution locale plus précise pourra être introduite par phases, sans casser la chronologie et les états de la bataille globale. Source : [A:M0225](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0225).

**[ENVISAGÉ] Résolution adaptable, réveil des secteurs actifs, fréquence réduite dans les zones calmes, données géométriques spécialisées.** Les mécanismes précis de bascule d'une résolution à l'autre et leurs garanties de conservation/déterminisme restent à concevoir et benchmarker. La performance historique rapportée par le prototype ne démontre pas encore la scalabilité d'un conflit mondial complet. Sources : [A:M0225](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0225), [A:M0229–M0231](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0229).

## 6. Commandement : le joueur ordonne, les formations exécutent

**[RETENU] Pour le développement actuel, le joueur donne des ordres aux DIVISIONS, pas directement aux bataillons/compagnies.** Les niveaux inférieurs sont commandés automatiquement et les décisions sont observables dans l'interface. Une intervention manuelle sur un bataillon pourra être envisagée plus tard, facultativement, mais ce n'est pas la boucle de jeu initiale. Le créateur l'a formulé sans ambiguïté. Source : [A:M0326](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0326).

**[PRINCIPE] Le commandement automatisé doit être séparé de la résolution des combats.** Une IA choisit une mission, une posture ou un déplacement ; le moteur commun applique les contraintes physiques et les effets. Un futur commandement manuel pourra remplacer une intention mais pas les lois de simulation. Source : [A:M0327](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0327).

**[PRINCIPE] Visualisation en plusieurs niveaux :** carte stratégique avec divisions/provinces/engagements ; vue de bataille avec secteurs, bataillons, lignes et réserves ; inspection des compagnies et de leurs états. Ce sont les lectures proposées et acceptées en principe, pas une interface graphiquement finalisée. La vue ennemie doit respecter le renseignement effectivement connu. Source : [A:M0327](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0327).

**[ENVISAGÉ] Doctrines, caractère des chefs, sous-officiers, discipline, initiative, risques pris, latence et compréhension des ordres.** Ces facteurs doivent agir par les décisions, communications et possibilités physiques, pas uniquement par des multiplicateurs abstraits. Leurs paramètres et leur ordre de priorité restent ouverts. Sources : [A:M0214–M0215](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0214).

## 7. Renseignement, radio et brouillard de guerre

**[RETENU] Le renseignement est local et imparfait.** Il faut distinguer présence réelle de l'ennemi, observation, contact suspecté/localisé/identifié, mémoire ancienne, transmission vers les échelons et situation connue du bataillon. Un contact peut être perdu, devenu périmé ou n'avoir jamais été communiqué à l'unité appelée à décider. Sources : [A:M0369–M0387](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0369), [B:M0348](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0348).

**[RETENU] La propagation des informations ne doit pas être instantanée, universelle ou à délai fixe.** Le créateur a souligné que la présence de radios, leurs destructions ou les pénuries doivent affecter la rapidité et parfois la possibilité de transmission, y compris vers des bataillons voisins. Des solutions par messager ont été explorées et des systèmes de transmission testés dans le prototype. Sources : [A:M0385](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0385), [A:M0387](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0387), [A:M0436](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0436).

**[PRINCIPE] Ne pas fournir à l'IA un raccourci vers l'état réel de l'adversaire.** Un bataillon qui décide de déplacer des réserves doit consulter un rapport issu de son propre périmètre de perception et de commandement. Ne jamais transmettre à une politique une phase globale contenant les deux camps si elle n'a besoin que de sa propre situation. Source : [B:M0348](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0348).

**[ENVISAGÉ] Pertes de contact, faux négatifs, incertitudes, rapports divergents et décisions erronées mais légitimes.** Le projet vise à faire en sorte qu'une bonne décision à partir de mauvaises informations puisse échouer, sans que le moteur ait « triché ». Cette ambition dépasse la première politique d'arbitrage 9n.

## 8. Combat granulaire : causalité et simultanéité

**[PRINCIPE] Une interaction physique suit une chaîne identifiable :** autorisation du tir → acquisition d'une cible connue → orientation et portée → visibilité/obstacles → mobilisation des armes et munitions → tir → impact éventuel → pertes du personnel/matériel → effets sur les capacités → conséquences sur les échelons supérieurs. Il faut garder les états, responsabilités et tests séparés. Sources : [A:M0436](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0436), [B:M0233–M0239](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0233).

**[PRINCIPE] Les effets d'un intervalle doivent être cohérents et reproductibles.** Les actions ne doivent pas dépendre accidentellement de l'ordre de parcours des compagnies. Les dommages sont accumulés avant application lorsque c'est nécessaire pour simuler des actions simultanées ; l'ordre « tireur A résolu avant B » ne doit pas accorder une victoire artificielle à A. Source : [A:M0325](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0325).

**[RETENU] Les pertes doivent être attribuées aux compagnies réellement touchées**, non réparties arbitrairement sur toute la division. Les blindés comprennent du matériel et des équipages : endommager ou perdre un char n'est pas la même chose que tuer automatiquement tous ses hommes. Le créateur a demandé de représenter séparément les pertes physiques et d'en rapprocher la nature des réalités statistiques historiques. Sources : [A:M0165](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0165), [A:M0170–M0173](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0170).

**[PRINCIPE] Les facteurs de terrain sont contextuels.** Dans un meeting engagement, aucun camp n'a automatiquement le rôle « attaquant » ou « défenseur » donnant des bonus liés au statut, mais le terrain doit toujours avoir des effets réels sur les types de formations — des blindés en montagne peuvent être désavantagés. La localisation du contact sur un axe entre provinces doit tenir compte de la progression des unités. Sources : [A:M0126–M0132](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0126). *[Précisé le 22 nov. : hors bataille de rencontre, la division qui entre dans une province tenue par l'ennemi reçoit une mission d'attaque et celle déjà présente une mission de défense ; l'avantage du défenseur reste physique, jamais un bonus de statut.]*

**[RETENU] Les forces en contact hostile ne doivent pas se traverser comme si rien ne se passait.** Les rencontres sur un axe et les renforts tardifs doivent être prises en compte. Le créateur a signalé des cas limites de croisement et de captation de province malgré une bataille, qui ont nourri les tests et correctifs. Sources : [A:M0092–M0096](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0092), [A:M0187](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0187), [A:M0201](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0201).

## 9. Cohésion, organisation, suppression, et percées locales

**[RETENU] À l'échelle des compagnies, la cohésion représente leur état de capacité et de désorganisation tactique, persistant entre les engagements ; la suppression est une pression tactique distincte et plus transitoire.** L'organisation divisionnaire héritée existe à une autre échelle et il faut éviter de faire deux compteurs indépendants qui se contredisent. Le créateur a accepté de conserver le terme *cohésion* pour la compagnie, avec des conséquences qui remontent vers bataillon/division. Sources : [B:M0236–M0244](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0236).

**[RETENU COMME DIRECTION, pas comme fonctionnalité achevée] Une rupture locale doit pouvoir exposer d'autres unités.** Le créateur a proposé des secteurs et bataillons voisins qui deviennent vulnérables après une percée, donnant une forme émergente de flanc exposé. La distinction cruciale, retenue dans la discussion : **ne pas infliger immédiatement des dégâts ou un malus magique aux voisins** ; une percée doit créer des positions ou accès nouveaux, une menace d'enveloppement, une communication coupée, etc., que les unités peuvent ou non exploiter. Sources : [B:M0238–M0240](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0238).

**[RETENU — implémenté en mode hiérarchique, Étape 2c] Articulation des indicateurs entre division et compagnies.** En mode `Hierarchical`, `Division.Organization` est dérivée à la lecture depuis `Company.Cohesion`, pondérée par l’effectif théorique (`Manpower.Authorized`, repli moyenne simple si poids nul), mise à l’échelle sur `MaxOrganization` et bornée dans `[0, MaxOrganization]`, sans jamais activer `IsBroken` automatiquement ni doubler la récupération (`Division.RecoverOrganization` renvoie `0`, la récupération passe uniquement par `CompanyCohesionRecoverySystem`). Le mode `Legacy` conserve son champ dédié tant que le moteur Legacy reste présent. Sources : [B:M0236–M0244](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0236). *[Précisé le 22 nov. et validé le 18 déc. 2026.]*

**[RETENU] Un état `Broken` ne doit pas devenir un seuil générique empêchant de combattre dès que l'organisation descend sous une valeur arbitraire.** Le créateur souhaitait réserver cet état surtout à la défaite/rupture et laisser une division retraitée récupérer immédiatement de l'organisation selon les règles de récupération, même si elle restera fragile si réengagée trop vite. Source : [A:M0120](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0120).

## 10. Mobilité, contrôle des provinces et retraite

**[PRINCIPE] Déplacement sur un graphe de provinces et liaisons réelles :** pas de saut non justifié entre provinces éloignées ; interpréter les routes, le terrain et les itinéraires. La consommation de carburant est liée au déplacement effectif au cours des ticks, pas débitée totalement lors du simple ordre. Sources : [A:M0070–M0078](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0070), [A:M0094](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0094).

**[RETENU] Une division doit pouvoir s'arrêter ou faire demi-tour en transit.** La position physique et le pourcentage de progression doivent rester cohérents lorsqu'on inverse l'origine et la destination. En cas de défaite, une retraite vers un territoire allié sûr a été privilégiée, idéalement sans ennemi immédiatement adjacent. Sources : [A:M0074](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0074), [A:M0104–M0115](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0104).

**[PRINCIPE] Batailles, retraites, province contrôlée et logistique doivent être synchronisées avec le cycle stratégique.** Une division engagée ne doit pas capturer magiquement la province parce qu'un ennemi est déjà engagé ailleurs. Les unités doivent réévaluer contacts, ravitaillements, mouvement et récupération selon la chronologie du tick. Sources : [A:M0201–M0203](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0201).

## 11. Grande échelle, performances, déterminisme

**[RETENU] La simulation est destinée à grandir beaucoup au-delà du prototype.** Les benchmarks avec 100, 500 et 1 000 formations/compagnies visent à éviter de découvrir trop tard un algorithme explosif. Les métriques réelles doivent être regardées sur plusieurs exécutions, scénarios clairsemés et concentrés, avec allocations, P95 et coût du tick. Sources : [A:M0259–M0318](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0259), [B:M0225–M0232](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0225).

**[PRINCIPE] Optimiser les goulets d'étranglement prouvés, sans figer prématurément un moteur dont les mécaniques militaires sont incomplètes.** Le créateur a explicitement remis en question le fait d'optimiser un système de combat encore transitoire. L'itération de benchmark/profilage a ensuite été interrompue pour revenir au combat. Sources : [A:M0318–M0321](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0318), [A:M0424–M0431](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0424).

**[PRINCIPE] Éviter un coût en O(n²) global pour tous les objets.** Indexation spatiale, candidats potentiels, cache/localisation des interactions, séparations entre diagnostics et coûts militaires ; vérifier que les optimisations ne changent pas les conséquences militaires. Sources : [A:M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0221), [B:M0227–M0232](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0227).

**[PRINCIPE] Le déterminisme est un contrat de développement.** À état initial, paramètres, graine, pas de temps et ordres identiques, les décisions et pertes doivent être reproductibles ; pas de dépendance accidentelle à l'ordre de collection, au rendu UI, à des effets secondaires de capture/diagnostic ni à des recaptures faites à des moments différents de l'heure.

## 12. Interface et observabilité

**[RETENU] Un prototype Avalonia doit permettre de voir réellement le résultat de la simulation**, même avec une carte fictive et un aspect très simple. Le créateur a demandé des marqueurs pour les batailles et rencontres, des informations de survol dynamiques et un registre historique des pertes de bataille. Sources : [A:M0179–M0185](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0179), [A:M0191–M0211](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0191).

**[PRINCIPE] La vue ne doit pas être une seconde simulation ni tricher sur les informations ennemies.** L'interface consomme des snapshots et événements de simulation ; elle ne doit pas recalculer la réalité tactique avec des règles indépendantes ni révéler toutes les positions de l'ennemi.

**[ENVISAGÉ] Présentation progressive de la bataille jusqu'aux compagnies, causes des pertes, cohésion, ordres, réserves et raisons d'échec.** L'observabilité est une exigence conceptuelle ; son rendu exact est à spécifier. Sources : [A:M0326–M0327](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0326).

## 13. Méthode de développement souhaitée par le créateur

**[RETENU — 22 novembre 2026 au soir, précisé les 25 novembre, 3 et 9 décembre 2026] Retour à des itérations petites et structurées.** Après les étapes 1, 2a et 2b, conçues et écrites en grande partie par Claude Code (environ 7 000 lignes en deux jours), le créateur a constaté qu'il ne pouvait plus assimiler ce qui était fait. La méthode suivante prévaut sur les paragraphes historiques de cette section.
- un seul concept par itération, 3 à 6 fichiers (documentation comprise), quelques centaines de lignes au plus ;
- l'agent (Claude Code ou Codex) propose d'abord le périmètre et attend l'accord du créateur. Il écrit ensuite les blocs commentés, leurs emplacements et l'entrée du journal dans le [guide de saisie](ITERATION_EN_COURS.md), avec le rôle des tests. Le créateur commite le guide avec le lot. Au lot suivant, le contenu est remplacé et Git conserve la version précédente.
- le créateur conserve la saisie du code, des tests et du journal, ainsi que les commits, selon les permissions précisées dans `AGENTS.md`.
- l'agent vérifie chaque itération dans une copie du dépôt (`git archive HEAD`), en Release sous Debian WSL, puis par mutations jetables (chaque règle doit faire échouer au moins un test), et rapporte les résultats réels ;
- une conversation claude.ai sert de conseil et de relecture : elle examine les propositions de l'agent et rédige le message de retour ;
- depuis le 3 décembre, le créateur autorise les agents à reporter directement les décisions validées dans les documents de conception de WoF et à actualiser `ETAT_PROJET.md`, sans demander un nouvel accord.

*[Remplace la consigne du 22 novembre selon laquelle le code était écrit dans une conversation claude.ai et Claude Code se limitait à valider.]*

**[RETENU] Développer par itérations testables, tout en gardant la compréhension et le contrôle du code.** L'utilisateur préfère que l'assistant explique quoi créer, où placer les méthodes, quels tests écrire et quel effet fonctionnel obtenir. Il ne souhaitait pas que Codex ou un script modifie l'intégralité du projet sans contrôle. Sources : [A:M0232](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0232), [A:M0338](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0338), [B:M0258](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0258).

**[RETENU] Les audits de Codex doivent, lorsqu'ils sont sollicités, rester en lecture seule** : analyser le dépôt, utiliser éventuellement une copie temporaire, produire une validation Release et transmettre diagnostics et chiffres, sans modifier la branche réelle ni committer. La suite et les correctifs sont décidés ensuite. Source : [B:M0348–M0357](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0348).

**[RETENU] Pour chaque itération majeure, produire une entrée dans `Journaux_Dev.md`.** Sous « Règle et modifications », expliquer la règle puis la mise en œuvre. Décrire le rôle des classes, leur collaboration et les structures de données lorsque cela éclaire le résultat. Adapter la longueur au mécanisme selon les repères d’`AGENTS.md`. Les correctifs post-build/tests doivent rester dans **la même entrée principale**, sous **`Correctifs Post build et tests`**, avec raisons, objectifs, modifications, tests ajoutés et validation. Éviter des pseudo-itérations principales pour de simples correctifs. Privilégier un journal relativement concis, fonctionnel et architectural, avec intérêt des tests, plutôt qu'un énorme récit. Sources : [A:M0341](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0341), [A:M0364–M0366](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0364), [B:M0266](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0266).

**[RETENU] Demander des itérations cohérentes plutôt que de fragmenter artificiellement une même fonctionnalité en de très nombreux morceaux.** Les résultats doivent être vérifiables après chaque passage. Source : [B:M0266](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0266).

## 14. Plan de transition architecturale A / B / C / D : attention au nom

Le plan original de **changement de paradigme du combat** n'est pas identique à la famille de sous-itérations C2.4a/b/c/d. La récapitulation historique explicite donne :

1. **A — Military Hierarchy Foundation** : hiérarchie Division/Battalion/Company et identités.
2. **B — Resource Accounting** : stocks physiques uniques et agrégations hiérarchiques.
3. **C — Military Scale Benchmark** : tester coût mémoire, ticks, pertes, agrégations et croissance des coûts.
4. **D — Tactical Battlefield Foundation** : secteurs, géométrie, déploiements, visibilité, commandement et socle du combat.

Source : [A:M0436](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0436). Les sous-itérations C2.4 relatives au tir ont prolongé cette fondation. **Ne pas traiter la phase D comme entièrement terminée au seul motif que sa structure existe.**

## 15. Une question centrale pour toute nouvelle mécanique

Avant d'ajouter une règle, Claude doit pouvoir répondre :

1. Quel phénomène réel ou quelle décision militaire la règle représente-t-elle ?
2. À quelle échelle agit-elle et qui en détient l'état physique ?
3. Qui est autorisé à la décider et quelles informations possède-t-il *à ce moment-là* ?
4. Quel terrain, quelle géométrie, quelles communications et quelles ressources contraignent son effet ?
5. Quelles conséquences sont appliquées une seule fois, puis agrégées vers les niveaux supérieurs ?
6. Comment reproduire, tester, observer et profiler l'effet ?
7. L'idée est-elle **retendue** par le créateur ou seulement suggérée dans une ancienne réponse ?

**Synthèse : WoF doit rester une grande stratégie dans laquelle les batailles crédibles émergent d'une simulation tactique hiérarchique, spatialisée, non omnisciente, physiquement cohérente, vérifiable et jouable.**

## 16. Écarts connus entre la conception et le code

Relevé du 4 décembre 2026, repris de l'ancien `REPRISE_TECHNIQUE_9n1_9o.md` (archivé dans `archive/`) et revérifié dans le code. Les écarts de ce relevé résolus depuis (champ de bataille généré, relief qui masque la vue, emprise des compagnies utilisée, liaisons indexées) n'y figurent plus. Chaque écart se traite dans une itération dédiée.

| Écart | Où |
| --- | --- |
| L'évaluation des bataillons lit l'état réel de leurs compagnies (`Composition.Manpower`), alors que la conception veut des rapports avec délais. | `TacticalBattalionAssessmentSystem` |
| Chaque compagnie de première ligne tire chaque heure sur toute cible localisée, sans posture ni discipline de feu ; les autres rôles ne tirent qu'en contact mobile. | `TacticalHourlyCombatOrchestrator.BuildFireOrders` |
| Une vingtaine de grandeurs sont codées « par heure » : la durée du tick n'est pas un paramètre. | Profils de mouvement, récupération, carburant |
| Un rapport de situation injecté peut usurper un autre bataillon si heure, révision, périmètre et métadonnées coïncident : les métadonnées ne prouvent pas la provenance. | Validation 9n.1 (`ValidateAndFreezeCommandSituation`) |
| Une readiness de 80 avec 20 hommes disponibles sur 100 passe la validation ; une borne fondée sur la formule réelle de readiness reste à discuter. | Validation 9n.1 |

**Piste non engagée : C2.4d.9o.** Faire passer une recommandation de l'arbitrage 9n à une *intention de renforcer un secteur*, avant toute autorisation de mouvement. Le recours à cette étape reste à valider. Les questions sur le contenu, le porteur et la durée de vie de l'intention, la prévalidation des réserves, l'annulation et la provenance des rapports sont dans `archive/REPRISE_TECHNIQUE_9n1_9o.md`. L'autorité du bataillon sur l'engagement de sa propre réserve est validée (voir « Hiérarchie et commandement »).
