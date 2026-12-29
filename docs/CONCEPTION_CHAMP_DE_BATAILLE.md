# WoF — Conception du champ de bataille provincial

**Statut.** Conception validée par le créateur le 22 novembre 2026, avec Claude, puis complétée du 23 au 25 novembre 2026 pendant les étapes 2c et 3. Elle complète la section « Décisions des 21–22 novembre 2026 » de `CONCEPTION_WOF.md`, qui reste la référence pour la vision d'ensemble. Version reconstituée le 25 novembre 2026 à partir du dépôt (commit `c2da69a`, branche `Combat_Refonte_Universel`), de `Journaux_Dev.md` et des guides d'itération. **Le code et les résultats d'exécution font foi** : en cas d'écart entre ce document et le code, signaler l'écart au lieu de choisir.

**Où en est-on.** Les étapes 1, 2a, 2b et 2c sont faites. Dans l'étape 3, les itérations 3a à 3e.2c sont intégrées. Le correctif sur les bataillons et le calcul des placements de 3e.4a sont intégrés dans `0fff8bd`. L'admission et l'attente des renforts de 3e.4b sont intégrées dans `87fdc85`. Voir la section 8 et `ETAT_PROJET.md`.

**Pour l'agent qui implémente.** Une itération à la fois, sur demande explicite, selon `AGENTS.md` et `CLAUDE.md`. Revérifier chaque nom de classe et de méthode cité ici dans le code actuel avant de l'utiliser. Si une itération oblige à modifier une valeur attendue d'un test existant, s'arrêter et le signaler. Toute décision prise en conversation est reportée ici.

## 1. Décisions de structure

| Sujet | Décision |
| --- | --- |
| Échelle | Une bataille rattachée à la campagne utilise une province (environ 25 km de côté dans un cadre local standard). Voir l'essai de carte de scénario ci-dessous. |
| Petits secteurs | Grille hexagonale régulière, 200 m entre les centres de deux cases voisines. Une case correspond au front d'une section ; une compagnie (180 à 550 m de front selon le FM 7-5) s'étend donc sur 2 à 3 cases grâce à son emprise. Environ 18 000 cases par province (125 colonnes sur 144 lignes). |
| Grands secteurs | Hexagones réguliers de 37 cases (rayon 3), larges d'environ 1,4 km, soit environ 490 par province. Les grands secteurs coupés par le bord du cadre restent partiels. Le découpage qui suit le terrain viendra plus tard. |
| Zone arrière | Les grands secteurs du bord ami de chaque camp. Ils sont sur la même grille, donc atteignables par l'artillerie et exposés si le front cède. |
| Voisinage des provinces | Chaque province voisine se voit attribuer le bord du cadre situé dans sa direction (relèvement depuis la province). |
| Grille invisible | La grille est un index de simulation. Le joueur voit un terrain continu, des positions continues et un front dessiné en lignes lissées. |
| Stockage | La grille entière d'une province est générée au premier engagement qui la demande (environ 150 Ko, quelques millisecondes), puis reprise tant qu'elle n'est pas libérée. Elle est régénérée à l'identique depuis sa graine. Seules les modifications sont à sauvegarder : tranchées, ponts détruits, ruines, contrôle. |
| Grille partagée | Tous les engagements d'une province reprennent la même instance. Elle reste **en lecture seule** après sa génération. Quand les tranchées et les ponts détruits arriveront, leurs modifications passeront par une couche propre à chaque bataille, pour permettre le calcul parallèle bataille par bataille. |

### Carte de scénario entre deux provinces

Décision du 11 décembre 2026 pour un essai autonome côté moteur. Le scénario choisit une bande sur le bord est d'une province et une bande sur le bord ouest de l'autre. Il fixe leur profondeur en colonnes. Les deux grilles ont le même nombre de rangées, raccordées dans l'ordre du sud au nord. Les bandes forment une seule carte hexagonale. Les hexagones qui partagent un côté à la frontière deviennent voisins, ce qui permet au calcul d'itinéraire de passer d'une bande à l'autre.

Chaque case conserve son terrain, son altitude, ses éléments de terrain et sa provenance, donnée par la province et l'indice de la case dans sa grille d'origine. Le sol de la carte s'interpole entre les centres, y compris à la jonction. Les rivières et les ponts intérieurs à chaque bande conservent leurs effets. Pour l'essai, les liaisons de la jonction sont ouvertes.

L'engagement du scénario garde la province retenue au premier contact. L'ensemble des deux bandes délimite la carte utilisée pour les itinéraires. La règle des 21–22 novembre continue de s'appliquer à la préparation des engagements de campagne. L'essai laisse à concevoir le raccordement des routes et rivières à la frontière, l'arrivée des renforts, le contrôle provincial et la coexistence des cartes.

## 2. Règles de fonctionnement

1. **Hors bataille, une division est simplement « dans la province ».** La grille n'existe que pendant un engagement. À son début :
    - une division qui vient d'arriver se déploie dans les grands secteurs du bord par lequel elle est entrée ;
    - une division déjà présente se déploie face à cette arrivée, avec ses réserves en zone arrière.
    - **Convention provisoire de déploiement (3d.3), quand la détection ne donne pas les deux camps.** Ce n'est pas une règle de mission : aucune mission n'est enregistrée, car la mission découle du déplacement. Le camp du pays qui contrôle la province fait face, s'il participe ; sinon, un tirage déterministe, tiré de la graine de la province et de l'heure de début de l'engagement, désigne ce pays. Les divisions en guerre avec lui entrent, par leur provenance. Une division sans provenance, par exemple placée au début du scénario, entre par le bord de la première voisine contrôlée par son pays. Un participant sans camp rejoint le camp avec lequel il n'est pas en guerre ; sinon, la bataille est refusée. **À revoir** : pour une arrivée simultanée, la conception dit « bataille de rencontre », qui n'aura de sens que lorsque les compagnies pourront se déplacer ; la règle des participants sans camp est à revoir si des alliances apparaissent.
2. **En campagne, une bataille de rencontre sur une liaison se joue dans la grille d'une des deux provinces**, choisie selon la progression des divisions (règle du 30 septembre, A:M0128). Si la rencontre a lieu à 60 % du trajet de A vers B, elle se joue dans B, près de son bord face à A. Le choix est fixé une fois pour toutes à la création de l'engagement (3a) : A avant 50 % de progression depuis A, B dès 50 %.
3. **Les éléments linéaires se raccordent d'une province à l'autre.** Chaque frontière a sa propre graine, dérivée des identifiants des deux provinces, dans un ordre fixe. Les points de passage des routes et des rivières tombent ainsi au même endroit des deux côtés, sans qu'une province ait besoin de l'autre pour se générer.
4. **Générateur de terrain, première version.** À partir du type de terrain et de la graine de la province, il produit le relief, les bois, les marais, des rivières, les routes qui relient les localités, et quelques localités dont les cases portent l'attribut « bâtiments ». Le type de terrain fixe les proportions.
5. **Rivières.** Une rivière est une suite de bords de cases infranchissables, sauf là où une route la traverse : c'est un pont. Les gués et les petits cours d'eau viendront plus tard.
6. **Hasard.** Le générateur utilise le générateur SplitMix64 du projet, `Core/DeterministicRandom`. Pour le bruit, il hache la graine, puis chaque coordonnée, sans état : la valeur d'une case ne dépend pas de l'ordre de parcours. Pas de `System.Random`. Une même graine doit toujours produire une grille identique.

### Valeurs de la première version du générateur

Validées par le créateur le 22 novembre 2026, lors de l'étape 1. Elles sont portées par `TerrainGenerationProfile` (relief et localités) et `ProvinceBorderLayout` (rivières).

| Type de province | Amplitude du relief | Villages | Bourgs | Villes |
| --- | --- | --- | --- | --- |
| Plaine | 30 m | 15 à 25 | 1 | — |
| Forêt | 80 m | 4 à 6 | — | — |
| Collines | 150 m | 8 à 12 | — | — |
| Montagne | 800 m | 3 à 5 | — | — |
| Marais | 10 m | 3 à 5 | — | — |
| Désert | 60 m | 1 à 2 | — | — |
| Urbain | 30 m | 6 à 10 | — | 1 |

- **Amplitude du relief** : écart entre la case la plus basse et la plus haute de la province.
- **Taille des localités** : un village couvre 1 à 3 cases, un bourg 5 à 10, une ville 300 à 500, soit environ 12 à 20 km².
- **Espacement des localités** : au moins 20 cases entre le centre d'une ville et celui d'une autre localité, 12 pour un bourg, 5 pour un village. Entre deux localités, c'est le plus grand des deux espacements qui s'applique.
- **Rivières** : chaque frontière est franchie par une rivière avec une probabilité de 0,3, tirée de la graine de la frontière. Deux points de passage sont reliés par une rivière qui traverse la province. Un point de passage resté seul donne une rivière qui naît à une source, sur une hauteur. Une province a donc de 0 à 3 rivières, environ une en moyenne.

## 3. Modèle de données

Noms du code actuel, à revérifier avant usage.

| Élément | Rôle |
| --- | --- |
| `ProvinceTerrainDescriptor` | Description permanente et légère d'une province : identifiant, graine, `TerrainType` dominant, relèvement de chaque province voisine. |
| `ProvinceTerrainCatalog` (3b) | Conserve la graine du monde et les frontières de chaque province, fournies par le scénario. Vérifie que chaque voisine réelle a sa frontière, et que l'autre côté décrit la même frontière : même nombre de routes, orientations opposées à 1° près, passage par 0°/360° compris. Les frontières ne peuvent pas être redéfinies, pour qu'une grille déjà générée reste identique à sa régénération. |
| `HexCoord` | Coordonnée axiale `(q, r)` d'une case ; voisins, distance, centre en mètres dans le repère local de la province. |
| `ProvinceHexGrid` | La grille générée : tableaux parallèles indexés par case (pas un objet par case) : altitude, `TerrainType`, éléments (`SectorFeature`), bords de rivière (6 bits), grand secteur. |
| `GrandSectorPartition` | Regroupe les cases en grands secteurs. |
| `ProvinceBattlefieldGridCache` (3b) | Renvoie, pour un engagement, la grille de `BattlefieldProvince` et son découpage. Génère à la première demande, reprend ensuite la même instance, libère sur appel explicite de `Release`. Pas de compteur d'utilisation. |
| `TacticalBattlefieldBuilder`, `ProvinceBattlefieldLayout` | Font le lien avec le moteur tactique : à partir de la grille et d'un ensemble de grands secteurs, créent les `BattleSector`, les liaisons de `TacticalBattlefield` et la géométrie de `TacticalGeometryMap`. |

Emplacements : la grille, le générateur, le découpage et le catalogue sont dans `src/WoF.Simulation/World/Terrain/` ; le moteur tactique (constructeur de champ, contrôle, déploiement, perception, tir, commandement, communications, diagnostics et cache de grilles) est réparti en sept sous-dossiers fonctionnels (`Battlefield/`, `Deployment/`, `Perception/`, `Fire/`, `Command/`, `Communications/`, `Diagnostics/`) dans `src/WoF.Simulation/Military/Combat/Tactical/`, à namespace unique `WoF.Simulation.Military.Combat.Tactical`. Les tests suivent le même découpage miroir dans `tests/WoF.Simulation.Tests/World/Terrain/` et `Combat/Tactical/` (les deux aides partagées `EngagementBattleTestScenario.cs` et `TacticalGridTestFactory.cs` restant à la racine de `Combat/Tactical/`).

Correspondance avec le moteur tactique :
- une case devient un `BattleSector` ;
- deux cases voisines deviennent une liaison de 200 m, sauf si un bord de rivière les sépare sans pont ;
- la géométrie d'une case est un cercle centré sur la case, de rayon égal au rayon circonscrit de l'hexagone (environ 115,5 m), pour qu'une compagnie puisse être placée n'importe où dans la case.

## 4. Contrôle des secteurs (étape 2c, faite)

Règles communes :
- un camp est un pays ; « seul » signifie qu'aucun pays en guerre avec lui n'est présent ;
- **la province ne change pas de main pendant l'engagement** : `Province.Controller` reste inchangé. Elle change de main à la fin de l'engagement, comme aujourd'hui (la règle de fin est à concevoir, section 8). Le contrôle des cases n'accorde aucun avantage défensif ;
- **le contrôle est recalculé en entier à chaque passe horaire, sans mise à jour ciblée** (décision du 25 novembre 2026, qui remplace la « mise à jour creuse » prévue le 22 novembre) ; une mise à jour ciblée ne viendra qu'après une mesure qui la justifie ;
- la passe se fait par un appel explicite, `TacticalSectorOccupationControl.ApplyHourlyControl(hour, layout)`, qui refuse de retraiter la même heure. Depuis 3e.2c, `EngagementSystem.PrepareTacticalHours` l'appelle après le cycle de combat de chaque bataille équipée.

### 4.1 Petits secteurs : occupation (2c.1 à 2c.3)

- **Emprise.** Une case est couverte à partir de 20 m de front dans son hexagone (seuil inclusif, `MinimumFrontCoverageMeters`). Une portion exactement sur une arête commune revient à la case de plus petit indice provincial. Un contact ponctuel avec un sommet compte pour 0 m.
- **Occupants.** Occupent une case les compagnies du même pays dont le front la couvre, qui ont du personnel et qui sont hors trajet, quel que soit leur rôle.
- **Déroute.** Une compagnie en déroute ou en train de décrocher ne prend pas de case, mais sa présence physique reste : elle peut encore contester la présence d'un ennemi. Le moteur ne déclenche pas la déroute : le scénario la pilote par `SetRouted`. La logique de déroute est reportée.
- **Prise.** Un occupant apte peut prendre une case vacante de détenteur ou appartenant à un ennemi. Si deux pays présents sont en guerre, le détenteur garde la case. Entre alliés, le détenteur conserve la case, même en son absence (cette décision prévaut sur l'ancien départage entre alliés). Quand plusieurs pays peuvent effectivement prendre la case, le plus petit identifiant de pays départage.
- **Mémoire.** Une case appartient au dernier camp qui l'a occupée seul, ou à défaut au contrôleur initial de la province. Quitter une case ne la restitue pas.

### 4.2 Petits secteurs : poches vides encerclées (2c.4)

- **L'encerclement agit sur des poches de cases vides, pas sur des cases isolées** (décision du 25 novembre 2026). Une poche réunit toutes les cases vides voisines de même détenteur.
- Si une case du pourtour est tenue par ce pays ou par un de ses alliés, toute la poche reste à son détenteur. Elle reste aussi en place si elle touche le bord du champ ou une case sans détenteur.
- Quand tout le pourtour est ennemi, le pays qui en tient le plus de cases reçoit la poche. Une case du pourtour compte une fois, même si elle touche plusieurs membres. À égalité, le plus petit identifiant de pays l'emporte.
- Une poche n'est encerclée que si les six voisines de ses cases font partie du champ de bataille ; une rivière ne joue aucun rôle.
- L'encerclement se juge sur le contrôle obtenu après l'occupation de l'heure, sans réaction en chaîne dans la même heure. Toutes les poches sont décidées sur la même carte figée, puis appliquées ensemble.

### 4.3 Grands secteurs (2c.5)

- Au début de la bataille, chaque grand secteur hérite du contrôleur initial de la province, éventuellement nul.
- À la fin de chaque passe horaire, un pays prend le grand secteur s'il tient **toutes** ses petites cases. Sinon, le grand secteur garde son dernier détenteur. La règle s'applique aussi aux grands secteurs voisins inclus dans le champ et aux secteurs partiels du bord, avec leurs seules cases réelles.

### 4.4 Jauge de la zone disputée (2c.6)

- La jauge mesure **qui tient les grands secteurs du champ de bataille**, tous ceux du champ (demandés et voisins). `TacticalSectorOccupationControl` n’actualise que la jauge elle-même ; depuis l’Étape 2c, `EngagementSystem.ProcessEngagements` transfère le contrôle de la province en cours de bataille dès que `BattlefieldGauge.Controller` bascule sur un pays non nul.
- **Elle est pondérée par le nombre de cases réelles** : un grand secteur complet pèse 37, un secteur de bord de 4 cases pèse 4. Les secteurs sans détenteur restent dans le poids total.
- La jauge commence avec le contrôleur initial de la province. Un pays prend la zone dès 60 %. En l'absence de prise à 60 %, le détenteur garde la zone à partir de 40 %. Sous 40 %, elle va au pays le mieux placé, puis au plus petit identifiant à égalité. Sans détenteur, une première prise exige 60 %. Si tous les poids sont nuls, la zone devient sans détenteur. Les comparaisons se font en entiers, pour que les seuils soient exacts. Les poids sont disponibles à partir de la première passe.
- Elle est consultable par `BattlefieldGauge`, entre deux passes.

## 5. Détection et tir sur la grille (étape 2, faite)

**Décision de conception du 10 décembre 2026 — visibilité dans le terrain occupé.** La contribution du terrain à la visibilité d’une troupe doit découler de ce qui s’interpose entre l’observateur et la partie de son front qu’il regarde. La signature propre de la compagnie reste distincte de cet effet. Deux observateurs peuvent donc percevoir différemment la même compagnie au même instant.

**Lisière boisée et pente, lot approuvé pour la saisie.** Pour chaque point du front encore visible après le contrôle du relief et des obstacles, l’acquisition visuelle tient compte de la distance horizontale effectivement parcourue dans les bois des cases de départ et d’arrivée sous le sommet du feuillage. Une même portion compte une fois. En lisière, un observateur peut localiser l’extrémité dégagée du front alors que le centre de la compagnie reste masqué. Sur une pente, le regard peut franchir le sommet du feuillage sur une partie du trajet. Une crête intermédiaire continue de masquer ce qui se trouve derrière elle. Le guide propose un seuil de 30 m inclus par défaut, réglable et à calibrer. La géométrie des rues et des îlots bâtis reste à définir.

La ligne de vue traverse les cases et compare l'altitude de la ligne à celle de chaque case, plus la hauteur des bois et des bâtiments : un secteur montagneux cache la plaine qui se trouve derrière lui. Les obstacles tracés à la main restent pris en compte. Les voisins et les itinéraires se calculent par indice. L'emprise d'une compagnie est branchée dans la détection, le tir et le contrôle ; la protection n'est jamais comptée deux fois. Classes de référence : `TacticalSightEvaluator` (ligne de vue), `TacticalRouteFinder` (itinéraires), `TacticalCompanyFootprint` et `TacticalSectorPresenceIndex` (emprise), `TacticalCompanySpatialIndex` (index spatial), `TacticalGeometryMap.Measure` et `RelocateCompany` (positions continues : une compagnie qui change de case n'est plus replacée au centre exact).

**Paires candidates au contact choisies selon la portée** (consigne du 22 novembre 2026). Deux cases voisines ne sont distantes que de 200 m : les paires ne se limitent plus aux cases voisines. Elles sont choisies à une distance au plus égale à la portée de détection, au moyen d'un index spatial, dans un ordre déterministe. Cet ordre fixe la numérotation des pistes, donc la cible retenue au tir : il ne doit dépendre ni de l'ordre interne de l'index ni d'une collection à ordre non garanti. La distance entre les positions des deux compagnies est comparée à la portée augmentée de la demi-largeur du front de chacune (`CompanyTacticalPosition.FrontageMeters / 2`) : une compagnie dont une partie du front est à portée n'est pas manquée.

**Mesure vers le front** (option (b), 22 novembre 2026). La détection et le tir mesurent vers le centre de la compagnie cible, puis vers les extrémités de son front, dans cet ordre. La compagnie qui observe signale la position qu'elle a réellement vue. Contrepartie acceptée : un tir qui vise une extrémité touche moins qu'un tir qui vise le centre, puisque `TacticalPersonnelContactResolver` lit l'écart entre le point visé et le centre réel.

| N° | Sujet | Choix (22 novembre 2026) |
| --- | --- | --- |
| 1 | Rayon de sélection des paires | La plus grande valeur entre 2,5 fois `MaxVisualRangeMeters` (une compagnie qui tire, sans dissimulation) et `MaxAcousticRangeMeters`, augmentée de la demi-largeur du front de chaque compagnie. Un rayon propre à chaque paire, selon les signatures, seulement si le benchmark dense le justifie. |
| 2 | Champs de bataille concernés | La sélection par portée s'applique partout où la géométrie est fournie, sur la grille comme sur un champ construit à la main. `TacticalContactDetector.Detect`, sans géométrie, reste topologique. |
| 3 | Ordre des paires | Les passages actuels restent identiques : même secteur, puis secteurs reliés. Les nouvelles paires, à portée mais dans des secteurs distincts et non reliés, viennent ensuite, avant les contacts mobiles. |
| 4 | Emprise sur la grille | Les cases réellement traversées par le front, et non plus les cercles circonscrits. Un champ construit à la main garde les cercles. |
| 5 | Compagnies au même point | Elles se détectent par les extrémités de leur front. |
| 6 | Secteur signalé | La case du point vu. |
| 7 | Audition | Distance au point le plus proche : centre ou extrémités. Un point confondu avec l'observateur, à 0 m, est entendu. |
| 8 | Tir refusé | Si aucun point ne passe, le statut obtenu sur le centre. |

**Limite connue : un seul rayon pour toutes les paires.** Le rayon du choix 1 suppose que la cible tire, sans dissimulation. Un rayon propre à chaque paire (option (c)) demanderait au choix des paires de lire les signatures. Mesure sur le front dense du benchmark `terrain` (960 compagnies immobiles, fronts de 300 m, portée visuelle de 500 m) : 22 726 paires à portée, dont 14 % seulement à moins de 500 m plus les demi-fronts ; le choix des paires prend 9,91 ms. L'option (c) retirerait ici 86 % des paires, moins quand des compagnies tirent. **À réexaminer sur des batailles réelles (3e.6b).**

## 6. Déploiement d'un engagement — préparation et construction

Tout ce qui suit est un calcul pur, ou la construction d'objets neufs. Rien n'est rattaché au moteur et rien dans le monde n'est modifié.

**3a — Province du champ** (`959cd1e`). `Engagement.BattlefieldProvince` est fixée à la création de l'engagement, en lecture seule, et reste lisible après la fin du combat. Pour une rencontre sur liaison, `MeetingBorderNeighbor` mémorise l'autre extrémité de la liaison.

**3b — Grille de la province** (`a1d6a18`). Voir `ProvinceTerrainCatalog` et `ProvinceBattlefieldGridCache` (section 3).

**3c — Zones de déploiement** (`023a3d4`).
- `Division.EnteredFrom` note, à l'arrivée, la province d'où venait le trajet (nulle pour une division placée au départ). Après un demi-tour, c'est la province vers laquelle la division était partie.
- **La provenance d'une division est gelée dans l'engagement** quand elle le rejoint : `Engagement.GetEntryProvince`. Dans une province, c'est `EnteredFrom` ; sur une liaison, l'origine du trajet en cours.
- `EngagementDeploymentZones.TryCompute` renvoie les zones, ou faux avec une raison, sans exception : `MissingSide`, `BattlefieldTooShallow`, `ParticipantWithoutSide` (3d.3 ; `NoEntryBorder` a été retiré en Q1a au profit d’un repli déterministe sur la première voisine réelle de la grille puis sur un arc du bord du cadre en province insulaire). Dans une province, les attaquants entrent et les défenseurs font face ; sur une liaison, les divisions venues de `MeetingBorderNeighbor` entrent.
- **Le bord d'entrée vaut ±30° autour du relèvement de la voisine**, vu du centre de la province.
- Les grands secteurs sont rangés en bandes depuis tous les bords d'entrée à la fois : arrière entrant en bande 0, front entrant en bande 1, une bande vide (`InitialEmptyBands`), front d'en face en bande 3. L'arrière d'en face est le bord du cadre opposé à chaque entrée, au-delà de ce front ; à défaut, la bande la plus éloignée. Le champ couvre la province entière, sauf étendue donnée en paramètre.

**3d.1 — Plan des bataillons** (`d0ba582`). `EngagementDeploymentPlan.Compute`.
- Les parts des rôles sont de 0,5 (première ligne), 0,25 (soutien) et 0,25 (réserve), et font 1. Arrondi : la première ligne au-dessus, la réserve au-dessous, le soutien reçoit le reste (1 compagnie : 1/0/0 ; 2 : 1/1/0 ; 3 : 2/1/0 ; 4 : 2/1/1). Seules les compagnies de combat sont réparties ; les autres restent en réserve avec leur bataillon.
- Chaque bataillon de première ligne tient un grand secteur du front (`BattalionFrontSectors`, 1), en un bloc centré. Les bataillons en trop et ceux sans compagnie de combat passent en seconde ligne, toutes compagnies en réserve.
- Une zone se découpe en une ligne par bord d'entrée : un grand secteur va à l'entrée dont le relèvement est le plus proche du sien. Les divisions entrantes vont sur la ligne de leur bord d'entrée ; les bataillons d'en face sont distribués tour à tour entre les lignes.
- Profondeur : le camp entrant n'a que deux bandes ; sa première ligne et son soutien partagent le secteur du front, sa réserve est en bande 0. Le camp d'en face a son soutien en bande 4 et sa réserve dans sa zone arrière. **Toute réserve est dans la zone arrière de son camp.**

**3d.2 — Placement des compagnies** (`8fab2aa`). `EngagementCompanyPlacement.Compute` donne à chaque compagnie une case, un point au centre de la case à l'altitude du sol, une orientation (0° au nord, sens horaire) et une largeur de front.
- Les compagnies qui partagent les mêmes grands secteurs et la même rangée forment un groupe, même si elles viennent de bataillons différents. Le groupe suit l'ordre division, bataillon, compagnie : **un bataillon y reste contigu**.
- Rangées, mesurées vers l'ennemi : la première ligne au bord avant de ses grands secteurs, le soutien du camp entrant au bord arrière du même secteur, le soutien du camp d'en face et les réserves au milieu de leur secteur.
- La largeur du groupe est découpée en parts égales. Chaque compagnie vise l'axe de sa part et y prend la case libre la mieux placée sur sa rangée ; à défaut, la case libre la plus proche. Viser d'abord l'axe évite que la pointe avant d'un grand secteur hexagonal attire toutes les compagnies au milieu.
- **La largeur de front est celle d'une part, bornée entre 180 et 300 m** (`MinCompanyFrontageMeters`, `CompanyFrontageMeters`).
- **Chaque compagnie regarde le centre de la case la plus proche du front adverse calculé en 3c**. Sans front adverse, elle regarde perpendiculairement à son bord d'entrée.

**3d.3 — Camps sans rôles** (`ab2cc98`). Convention provisoire de la règle 1 (section 2). `TryCompute` reçoit la diplomatie en dernier paramètre facultatif ; sans elle, deux pays différents sont tenus pour ennemis. **3e.5a devra passer la diplomatie du moteur et le tester.**

**3e.1a — Préparation** (`fda1513`). `EngagementBattleBuilder.TryBuild` reçoit la grille déjà obtenue, pas le cache : un refus ne touche à rien.
- Refus en bloc, sans bataille partielle : ceux des zones, plus `LegacyResources` (une division participante n'a pas `ResourceMode == Hierarchical`, condition de `DeployCompany`) et `NoCompanies` (une division sans compagnie déployable). On ne mélange jamais les deux sources de ressources.
- Compagnie déployable : composition non nulle et `Manpower.Current > 0`, comme dans le contrôle des secteurs. Une compagnie sans homme n'est pas déployée et sa place reste libre ; les autres gardent leurs rôles et positions de 3d.
- Un engagement terminé, une grille d'une autre province ou un participant détaché sont des erreurs d'appel (exception).
- `EngagementBattlePreparation` rassemble l'engagement, la grille, les grands secteurs du champ et les placements dans l'ordre de construction.

**3e.1b — Construction** (`c2da69a`). `EngagementBattleBuilder.BuildPrepared` crée un champ propre à la bataille sur la grille partagée, déploie chaque compagnie physique une seule fois (case, rôle, point, orientation, front) et renvoie la bataille, la correspondance cases-secteurs, la carte et les signatures.
- **Préparation périmée.** La préparation mémorise les participants et l'effectif courant de chaque compagnie, y compris celles à zéro. `BuildPrepared` lève une exception si l'engagement a pris fin, si un participant a changé, ou si un effectif individuel diffère (même de 7 à 6, ou de 0 à 1). Elle se construit dans la même opération de simulation que sa préparation.
- Chaque construction valide crée une bataille indépendante. L'engagement reste en mode Legacy.
- Signatures : immobiles, sans dissimulation (limite, section 9).
- **Exposition initiale** (provisoire). Le quart inférieur de l'effectif courant, avec un minimum d'un homme si l'effectif est positif. La règle couvre toute compagnie déployée, réserves comprises. Aucun homme à l'abri, le reste en retrait. La profondeur est égale au front préparé. La cible donne 25 exposés sur 100 hommes, 2 sur 8 et 1 sur 7, 3 ou 1. À zéro exposé, la ligne ne reçoit aucun contact et la compagnie ne tire pas. L'orchestrateur plafonne le nombre d'armes engagées au nombre d'exposés. Dans le modèle à trois groupes du §8, l'abri et la réserve restent vulnérables.

## 7. Valeurs provisoires à connaître

| Valeur | Où | Origine |
| --- | --- | --- |
| Seuil de couverture d'une case : 20 m | `MinimumFrontCoverageMeters` | Décision de 2c.1 |
| Jauge : prise à 60 %, maintien à 40 % | `TacticalBattlefieldControlGauge` | Décision de 2c |
| Bord d'entrée : ±30° | `EngagementDeploymentZones` | Décision de 3c |
| Bande vide entre les fronts | `InitialEmptyBands` | 3c |
| Parts des rôles : 0,5 / 0,25 / 0,25 ; front d'un bataillon : 1 grand secteur | `DeploymentPlanOptions` | 3d.1 |
| Front d'une compagnie : 300 m, plancher 180 m | `CompanyPlacementOptions` | 3d.2 ; plage du FM 7-5 |
| Exposition : 25 %, minimum 1, 0 à l'abri | `EngagementBattleBuilder` | Reprise du benchmark de densité, pas de données historiques ; minimum validé en 3e.1b |
| Protection des groupes : 90 % d'interception d'abri, 300 m de profondeur arrière, 90 % de défilement | `TacticalDefenseProfile` | Valeurs provisoires de l'itération à trois groupes, sans calibrage |
| Tirage du camp qui fait face | `EngagementDeploymentZones` | `DeterministicRandom.Hash(ProvinceSeed, « FACE », heure de début)` ; arbitrage sans sens militaire |
| Délais montants d’état ami (Courier) : 20 min C→B, 25 min B→R, 30 min R→D, 55 min B→D sans régiment | `TacticalCommandCommunicationProfile` | Valeurs provisoires de l’Étape 2a (sans avantage artificiel au saut d’exception) |

### Réglages du combat horaire (3e.2a)

`TacticalHourlyCombatSettings.CreateDefault(ulong baseSeed)` centralise les réglages provisoires du benchmark de densité. L'appelant choisit la graine. Le benchmark utilise la fabrique avec sa graine historique. Le jeu l'appelle depuis 3e.2b, dans `EngagementSystem.AttachPreparedTacticalBattle`.

| Nature | Groupe | Valeurs retenues |
| --- | --- | --- |
| Règle militaire | Détection | Portée visuelle de base 500 m, acoustique 0 m (désactivée), champ de vision 160°. |
| Règle militaire | Tir direct | Portée 500 m, arc 160°, maximum 10 armes par compagnie, 3 coups par arme. |
| Règle militaire | Dispersion | Minimum 2 m, écart supplémentaire 1 m à 100 m, rayon individuel effectif 0,5 m. |
| Règle militaire | Défense | Facteurs d'exposition debout 1, accroupi 0,75, couché 0,5. Interception par végétation, bâtiment et retranchement à 0. |
| Règle militaire | Personnel ayant subi un contact | 20 % de décès, 30 % de blessure avec indisponibilité, solde de 50 % sans incapacité durable. |
| Règle militaire | Suppression | Marge 10 m, pression +2 par projectile menaçant, récupération 10 points/h, réduction maximale du tir 80 %. |
| Règle militaire | Cohésion | Perte de 1,5 point par point de pourcentage de pertes. Seuil de pression soutenue 40 et perte de 0,1 point par point excédentaire. Récupération de 3 points par heure calme si la suppression est au plus de 20. Réduction maximale du tir 50 %. |
| Règle militaire | Évaluation du bataillon | Poids première ligne 3, soutien 2, réserve 1. Front prioritaire ×2. Seuil de tenue 60, seuil de risque 30. |
| Règle militaire | Réactions du bataillon | Confirmation de l'état critique 2 h, confirmation de rétablissement 2 h, marge de rétablissement 10 points. |
| Mécanique | Localisation | Maille de 50 m pour la position rapportée. |
| Mécanique | Options | Évaluation et réactions actives. Mouvement de réaction absent, combat mobile et renforts automatiques désactivés. |
| Mécanique | Graine | Le benchmark fournit sa graine historique `Seed + (ulong)field.Province.Id`. Le jeu utilise `CombatSeed(provinceSeed, startHour)`. La règle de dérivation par salve et par cible figure au §8. |

`CombatSeed(ulong provinceSeed, long startHour)` renvoie `DeterministicRandom.Hash(provinceSeed, 0x434D4254, startHour)`. Le domaine fixe « CMBT » est distinct du domaine « FACE » des camps. La province apporte la graine dérivée du monde et de son identifiant. Deux engagements dans la même province à la même heure simulée ont la même graine de base, quel que soit leur ordre de création. Le raccordement au moteur a été fait en 3e.2b.

## 8. Ce qui reste à faire, dans l'ordre retenu par le créateur

La règle d'un engagement sans rôles (ancien 3e.3) a été traitée avant 3e, en 3d.3.

| Itération | Contenu |
| --- | --- |
| 3e.5a | Raccordement automatique à la détection. **Exige l'accord explicite du créateur** (`AGENTS.md`). Passer et tester la diplomatie du moteur. |
| 3e.5b | Libération de la grille (`Release`) quand plus aucun engagement actif n'a cette province. |
| 3e.6a | Retrait de l'ancien : `TacticalCommandSystem` (doctrine provisoire des rôles) et combat Legacy dans les scénarios hiérarchiques ; migration ou suppression de ses tests. |
| 3e.6b | Mesure avec mouvement ; rayon de sélection des paires propre à chaque paire (option (c)) ; coût de `EngagementBattleBuilder` pour une province pleine (environ 1 250 compagnies), à comparer au montage manuel du benchmark. |

### Rattachement explicite et contrôle horaire

En 3e.2b, `EngagementSystem.AttachPreparedTacticalBattle` reçoit une préparation et appelle `BuildPrepared`, qui en vérifie l'actualité. Il crée la perception et l'orchestrateur avec les réglages de 3e.2a et la diplomatie courante de l'`EngagementSystem`, y compris quand une autre instance de diplomatie a servi au calcul des placements. Il appelle ensuite `AttachTacticalBattle` et `RegisterTacticalOrchestrator`. Le résultat renvoyé sert à inspecter la bataille construite. La détection automatique reste prévue en 3e.5a.

Depuis 3e.2c, le registre horaire de l'`EngagementSystem` regroupe l'orchestrateur et, pour les batailles issues de `AttachPreparedTacticalBattle`, une paire contenant le `Layout` et une instance de `TacticalSectorOccupationControl`. Le contrôle est construit avec la carte préparée et la diplomatie courante du système, avant l'appel à `AttachTacticalBattle`. L'instance conserve la mémoire des prises entre les heures. Le système retire l'entrée du registre à la fin de l'engagement. En Étape 2c, `EngagementSystem.ApplyTacticalBattlefieldControl` lit la jauge dans `ProcessEngagements` avant `ApplyValidatedTacticalDepartures` et `ResolveEngagementIfPossible`, transférant ainsi le contrôle provincial en cours de bataille et avant tout retrait du registre.

La méthode interne `TacticalSectorOccupationControl.ValidateCanApply(hour, layout)` vérifie, sans muter le contrôle, que l'engagement est encore actif, puis réutilise `EnsureLayout` et les vérifications d'heure. `PrepareTacticalHours` rejette ces erreurs de précondition avant le premier combat du tick, puis appelle `ApplyHourlyControl` après le cycle de chaque bataille équipée. Les batailles traitées manuellement sans orchestrateur et celles sautées faute d'opposition active (`capableCountries <= 1`) passent cette heure sans contrôle horaire. Les orchestrateurs enregistrés seuls continuent à exécuter leur cycle de combat.

**Évaluation des compagnies vides, préalable à 3e.4.** Une compagnie sans personnel et sans déploiement contribue à l'évaluation globale de son bataillon avec sa propre cohésion, une capacité de combat nulle et son effectif autorisé pondéré au poids de réserve. Le bilan d'effectif reste celui du bataillon physique. Les rapports par secteur se fondent sur les déploiements présents. Une compagnie ayant du personnel requiert un déploiement. La saisie locale du correctif a été vérifiée en copie.

**Placement des renforts (3e.4a, `0fff8bd`).** Les compagnies ayant du personnel sont préparées en réserve dans l'arrière figé de leur camp. Le plan parcourt les centres des cases par indice croissant, en écartant les points déjà enregistrés dans la carte. Il refuse le lot entier si l'arrière est absent ou qu'il manque des centres disponibles. Le front individuel reprend le réglage de 300 m et l'orientation vise le centre le plus proche du front adverse initial.

En province, un pays déjà présent dans un seul camp le conserve. Un pays tiers hostile à un seul camp rejoint le camp opposé. Sur liaison, le côté de l'origine du trajet doit correspondre au camp donné par la diplomatie. Le calcul du plan conserve les zones, les positions et les participants de la bataille. Depuis 3e.4b, le moteur utilise ce plan lors de l'admission du renfort.

**Admission et attente des renforts (3e.4b, `87fdc85`).** Une bataille tactique rattachée depuis une préparation conserve le résultat construit dans le registre horaire. À l'heure de l'arrivée, l'`EngagementSystem` valide le lot avant d'admettre la division, de fixer sa provenance et de poser ses compagnies. Elles entrent dans le cycle tactique de l'heure suivante. Un lot refusé et un renfort arrivé dans une bataille tactique sans résultat construit conduisent tous deux à l'attente, hors des participants.

L'attente est liée à la division et à l'engagement par référence. En province, le moteur empêche la capture et le départ du segment suivant. Un ordre explicite de sortie lève l'attente si le premier segment démarre. Si le départ échoue, l'ordre renvoie faux et la file précédente est conservée. Le segment en file d'une division admise reste en attente pendant l'engagement tactique préparé.

Sur liaison, le renfort attend au point de contact. Pendant cette attente, le moteur suspend l'avance et la finalisation du trajet et conserve la pause manuelle. L'engagement enregistré reçoit directement la relance, au plus une fois par heure, à partir de l'heure suivante. La relance en province conserve le contexte d'arrivée initial. L'admission ou la disparition du contact lève l'attente. Un trajet déjà achevé peut alors se finaliser sans débit supplémentaire. En province, la libération ne rejoue pas l'ancienne capture d'arrivée.

**Complément horaire au quart (`51d7460`).** À chaque cycle, après les mouvements et la préparation des contacts mobiles et avant les ordres de tir, le moteur complète les compagnies en première ligne, hors transit et sans déroute, qui ont déjà une répartition enregistrée. La cible reprend le calcul de l'exposition initiale. En dessous de la cible, le moteur transfère les hommes manquants de la réserve interne, dans la limite de cette réserve. L'effectif physique, les hommes à l'abri et la profondeur restent identiques. Une compagnie à la cible ou au-dessus conserve sa répartition. Une répartition implicite reste à zéro exposé. Le calcul se fonde sur la répartition courante à l'heure du tir.

**Ligne de feu, abri et profondeur sous protection partielle (`3937ddd`).** La ligne de feu sert les armes et reçoit l'essentiel des contacts du tir direct à effectifs comparables avec les réglages par défaut. Le moteur tire d'abord ces contacts avec la probabilité historique et la graine de la salve. Les hommes à l'abri occupent la même emprise. Leur interception réduit proportionnellement la probabilité de les toucher après le calcul de leur occupation. Le moteur tire leurs contacts parmi les coups restants avec une graine dérivée. À graine de salve identique, l'abri et la réserve laissent ainsi le tirage de la ligne de feu identique.

La réserve occupe une bande de profondeur configurable en mètres, derrière la ligne de feu et sur le même front. La probabilité par coup est le produit de la part de coups qui reste dans le front, de `1 − p_ligne − p_abri`, de l'occupation de la réserve dans la bande et de `1 − défilement`. La dispersion selon la profondeur reste utilisée pour la ligne et l'abri. Les contacts de réserve sont tirés parmi les coups encore restants avec une troisième graine. Les trois tirages binomiaux successifs donnent au plus un contact par coup. Les hommes à l'abri et en réserve restent vulnérables et ne servent pas les armes. Le complément puise dans la réserve survivante.

La protection réduit les contacts possibles sans les annuler quand le tir peut atteindre la position. Chaque facteur de posture est strictement positif et au plus égal à un. Les fractions d'interception et de défilement vont de zéro inclus à un exclu. Se protéger ne réduit pas le nombre d'armes engagées. Les contacts et les pertes sont calculés par groupe. Les pertes sont appliquées une fois à l'effectif physique, puis imputées au groupe concerné dans la répartition. Les valeurs d'abri et de profondeur sont provisoires.

L'infanterie américaine de la Seconde Guerre mondiale prévoyait souvent deux sections en avant et une en soutien dans la compagnie, ou deux compagnies de tête et une de réserve au bataillon selon la situation. La réserve pouvait entre autres être engagée en contre-attaque. Les manuels d'époque décrivent aussi la dispersion et le tir rasant, qui expliquent qualitativement pourquoi certains coups restent dangereux au-delà de la ligne de feu. La bande du jeu et ses réglages représentent ces effets à l'échelle d'une compagnie. [FM 7-10, §§66 et 77–78](https://www.ibiblio.org/hyperwar/USA/ref/FM/FM7-10/FM7-10-3.html) · [FM 23-6, manuel de 1942](https://6thcorpscombatengineers.com/docs/FieldManualsWWII/FM%2023-6%20%28%20Basic%20Field%20Manual%20U.S.%20Rifle%2C%20Caliber%20.30%20M1917%20.pdf#page=182)

**De l’ordre reçu à la première avance (décision du 12 décembre 2026, intégré dans `cfbacca`).** Dans un scénario au réseau explicite, le bataillon reçoit l’ordre transmis par son régiment. Le scénario désigne une compagnie déjà déployée dans la même bataille active et rattachée par référence au bataillon destinataire. Une erreur de désignation laisse la réception disponible. Le secteur de destination vient de l’ordre reçu.

Le scénario traite les réceptions à l’ouverture puis après chaque cycle horaire achevé. Les minutes de remise au régiment et au bataillon restent exactes. La frontière horaire est incluse. Une remise à la minute 78 ou 120 permet d’enregistrer l’avance à H2, avec une première progression à H3. À la minute 121, ces deux étapes passent à H3 et H4. Si le traitement est différé, le scénario utilise l’heure tactique courante, sans rattrapage de mouvement.

Chaque appel retire au plus la première réception disponible pour ce bataillon. Un refus de mouvement consomme aussi la réception. Un nouvel ordre explicite peut alors être tenté. Le témoin suit l’ordre original et le même déploiement jusqu’au premier changement de position.

**Ordre d’avance sur une bataille de province préparée (décision du 12 décembre 2026, intégré dans `af4cbd0`).** Le scénario peut fournir un profil de mouvement tout en désactivant l’approbation automatique des renforts du bataillon. Sans profil, le mouvement et cette approbation restent désactivés. Avec le profil seul, le scénario conserve le comportement antérieur, qui autorise les deux. Les réglages standard de la section 7 restent inchangés.

Quand le scénario désactive cette approbation, une demande de renfort peut toujours apparaître. Elle laisse la réserve disponible. Le scénario peut alors désigner cette compagnie pour exécuter un ordre reçu vers un autre secteur. Elle suit les liaisons de la grille préparée et conserve son rôle et son rattachement jusqu’à l’arrivée. Le scénario fixe la destination et appelle explicitement le relais après le tick.

**Suivi d’une avance dans la démo Avalonia (décision du 12 décembre 2026, intégré dans `5ec885e`).** La vue Débogage de la bataille de province suit une réserve d’Azur indépendamment du secteur sélectionné. Le scénario émet un seul ordre à H2, vers une case voisine du front. Il utilise un réseau explicite, une liaison de terrain par heure et le mouvement sans approbation automatique des renforts. Chaque clic sur « +1 heure » exécute un tick puis actualise le suivi. « Recommencer » reconstruit la bataille et le réseau à H0.

La chronologie distingue l’émission, les deux remises en minutes, l’enregistrement de l’avance, le premier déplacement et l’arrivée. Le départ et l’objectif sont ceux du scénario. L’itinéraire ne devient visible qu’après acceptation. Le trait plein indique les liaisons parcourues, les pointillés les liaisons restantes. La position et le secteur proviennent du même déploiement. Un refus ne crée aucun trajet. Un mouvement interrompu ne donne aucune heure d’arrivée.

**Terrain local autour de l’avance (décision du 12 décembre 2026, intégré dans `e792553`).** Dès H0, la vue Débogage représente le relief et les bois de la grille de la bataille dans le cadre du trajet. Elle utilise la même échelle en mètres et le même centre pour le terrain, la compagnie et l’itinéraire, nord en haut. Le fond reste visible pendant l’avance et se retrouve après redémarrage. Le scénario peut afficher le terrain avant de connaître l’itinéraire.

Le terrain s’arrête aux points qui appartiennent à une case de la province. À la limite, le calcul du sol peut encore interpoler une altitude à l’extérieur. Ces points restent vides. Les nuances d’altitude et les lisières adoucies permettent de lire le relief et les bois sans tracer la grille. Les courbes de niveau espacées de 2 m sont un réglage d’affichage de la démo. Le rendu ne modifie ni le terrain ni les déplacements.

**Vue d’ensemble de la bataille provinciale (décision du 12 décembre 2026, intégrée dans `06111b2`).** Depuis la vue locale, le bouton « Vue provinciale » affiche le relief, les bois et les compagnies des deux divisions de la démo. Le cadrage englobe la province entière. La carte garde le nord en haut et une échelle commune aux deux axes. La vue provinciale utilise une barre de 5 km et des courbes de niveau tous les 10 m. Le détail local garde sa barre de 200 m et ses courbes de 2 m.

La carte de débogage place chaque compagnie sur son point physique, y compris entre deux centres de secteurs. La division et la compagnie suivie sont reconnues par référence. Deux couleurs distinguent Azur et Ambre. Un cercle et un bord blanc signalent le point suivi. Le rayon des points proches diminue sans déplacer leur centre. La bascule conserve le scénario, l’heure et le secteur sélectionné. Chaque tick renouvelle les positions. « Recommencer » reconstruit la bataille à H0 dans la vue en cours.

**Premier affrontement observable Azur–Ambre (décision du 12 décembre 2026, intégré dans `b7c3aca`).** La démo de province garde le scénario d’avance. Un second choix, « Rencontre Azur–Ambre », ouvre directement la carte provinciale. La rencontre réutilise la même grille, les mêmes compagnies et le même ordre de réserve. Un seul placement initial d’Ambre diffère. L’heure de l’échange et ses conséquences découlent du moteur. « Recommencer » relance le scénario choisi dans la vue en cours.

Après chaque heure achevée, la vue Débogage indique pour chaque division le nombre de compagnies distinctes ayant exécuté une salve, le nombre de salves exécutées, les tués et blessés effectivement comptabilisés pour cette heure et l’effectif encore disponible. Le résultat et les deux phases doivent dater de la même heure. Des tirets signalent l’absence de bilan, notamment à H0. Une heure achevée sans activité donne des compteurs nuls et indique l’effectif courant. Un losange signale chaque compagnie ayant exécuté une salve ou subi une perte pendant cette heure. Le cercle de la compagnie suivie reste indépendant. Ces repères sont réservés au débogage.

**Tirages et cohérence des bilans (A3 et A4, décision du 12 décembre 2026, intégré dans `edb823a`, complété dans `c155cff`).** Les deux phases horaires dérivent leur graine de phase via `DeterministicRandom.Hash(graineDeBase, domaineDePhase, heure)` avec deux domaines propres (« CNTC » pour les contacts, « EFFP » pour les effets), ce qui évite toute annulation XOR ou corrélation par pas `Gamma` au rang zéro entre phases et heures consécutives. Chaque phase conserve ensuite sa graine pour le rang zéro. Pour les rangs suivants, le moteur utilise `DeterministicRandom.Hash(graineDePhase, domaine, rang)`. Le domaine « SALV » numérote les salves exécutées dans leur ordre d’exécution. Le domaine « EFFT » numérote les déploiements cibles distincts dans leur ordre de première apparition. Les contacts d’une même cible, reconnue par référence, sont regroupés avant le calcul des conséquences. La graine de base du §7 et les probabilités restent inchangées. Les résultats d’une version à l’autre peuvent changer.

Une salve peut ne produire aucun contact individuel. Un contact peut aussi rester sans incapacité durable. Les pertes des trois groupes doivent se retrouver une seule fois dans la compagnie touchée puis dans les agrégats de sa division. Le bilan de l’heure reprend les pertes appliquées. À entrées et graine identiques dans une même version, multiplier les captures laisse les décisions, les pertes et les bilans inchangés.

**Réaction et décrochage des bataillons dans la rencontre (A1, A2, A5, A6 et A7, décision du 12 décembre 2026, intégré dans `d6469b0`).** Cette décision complète la démo de `b7c3aca`. Les deux démonstrations gardent l’ordre unique de H2 et son suivi. Seule la rencontre reçoit des missions locales et l’approbation automatique des renforts. Chaque bataillon reçoit à H0 la case de sa première compagnie de première ligne, dans l’ordre des déploiements après le placement d’Ambre. La mission locale reste indépendante d’un rôle stratégique d’attaque ou de défense. Les réglages standard du §7 restent inchangés.

La réaction porte sur la capacité du secteur prioritaire. La cohésion d’une compagnie, la cohésion pondérée du bataillon et cette capacité sont trois lectures distinctes. Les seuils de tenue, de risque et de rétablissement du §7 restent applicables. Une rupture confirmée après deux heures consécutives sous 30 % entraîne une demande de renfort. Il faut distinguer la demande, le mouvement accepté, son interruption éventuelle et son arrivée effective. Aucune compagnie ne cumule deux mouvements.

Une réserve arrivée peut suffire à stabiliser le secteur. La rencontre exige deux **nouvelles** heures consécutives sous 30 % après son arrivée pour ordonner le décrochage. Une heure à 30 % ou davantage remet ce compteur à zéro, même si le rapport indique encore une rupture. En rupture confirmée sans réserve disponible, le bataillon peut décrocher dès que ses mouvements en cours sont terminés et que la capacité reste sous le seuil. Aucune déroute automatique ne découle d’une seule cohésion nulle.

Le scénario attribue à chaque compagnie une place distincte dans l’arrière initial de son camp, autour de la position de départ de sa réserve. Le moteur vérifie l’appartenance, l’occupation et les trajets de toutes les compagnies disposant encore de personnel avant le premier départ. Si le lot est accepté, le bataillon abandonne sa mission. Ses compagnies se déplacent réellement et prennent le rôle de réserve à l’arrivée. Un obstacle rencontré en chemin peut encore interrompre un mouvement. Le bilan signale un repli bloqué. La zone arrière reste dans la province et ne garantit aucune immunité.

Le décrochage d’un bataillon et une heure sans salve laissent la bataille ouverte. L’ordre explicite de retraite d’Azur consomme une dernière heure de la rencontre et engage le déplacement de sa division vers la province amie voisine. Un départ refusé avant le tick laisse l’heure et la bataille inchangées. Le système vérifie de nouveau le départ à la résolution. Un départ effectif clôture cette rencontre à deux divisions, conserve les deux participants dans l’historique et laisse Ambre tenir la province. Le [traitement du vainqueur dans SimulationEngine.cs:429–446](../src/WoF.Simulation/Core/SimulationEngine.cs#L429) reste applicable ; la règle générale d’attribution provinciale par la jauge est désormais en place (Étape 2c).

La vue de débogage conserve les bilans horaires et ajoute les pertes cumulées, les états des huit bataillons, le détail des compagnies et les 24 derniers changements datés. Les relevés du développeur restent hors du renseignement du joueur. Un cas complémentaire à H0 permet d’observer une réserve insuffisante sans programmer les dates des événements. « Recommencer » reconstruit la variante choisie à H0.

**Missions de bataillon par grand secteur et décrochage collectif dans le moteur (décisions des 13–14 décembre 2026 : Étape 1a intégrée dans `4765bac`, Étape 1b intégrée dans `bd2570c` et vérifiée en copie).** Le bataillon agit à l’échelle du grand secteur (~1,4 km, 37 cases), tandis que chaque compagnie gère sa tranche de 200 m (`BattleSector`). Une mission de bataillon sur un ou plusieurs grands secteurs agrège dans sa capacité prioritaire toutes ses compagnies de première ligne stationnaires présentes dans ces grands secteurs, sans écraser la capacité individuelle de chaque tranche de 200 m dans les rapports sectoriels. Le suivi de réaction reste stable tant que le bataillon garde la même mission (ancre et grands secteurs) et se réinitialise lors d’un changement de grand secteur. Lors d’une demande de renfort en rupture confirmée, la compagnie de réserve cible de façon déterministe la tranche de 200 m stationnaire la plus affaiblie du grand secteur (à égalité, plus petit identifiant de secteur). `EngagementBattleBuilder.AssignInitialBattalionMissions` fournit l’attribution générique des grands secteurs initiaux aux bataillons de première ligne, en laissant les bataillons de réserve sans mission ; `SetPrioritySector` reste le cas à une case unique pour les champs synthétiques.

En Étape 1b, lorsque `EngagementSystem.AttachPreparedTacticalBattle` active le mouvement tactique et les renforts automatiques, le moteur attribue automatiquement les missions de grand secteur et active `TacticalBattalionWithdrawalCommandSystem` en fin d’heure dans `TacticalHourlyCombatOrchestrator.Run`. Ce service suit les renforts approuvés, compte deux nouvelles heures consécutives sous `RiskThreshold` après arrivée (ou décroche immédiatement en rupture confirmée sans réserve disponible hors transit), choisit dynamiquement les cases arrière libres grand secteur par grand secteur (~37 cases, coût $O(1)$ par bataillon calme) et délègue le mouvement collectif à `TacticalReactionExecutionState.TryWithdrawBattalion`. `TacticalAdvancePlaytest` ne pilote plus ni les missions ni le décrochage et se limite à un adaptateur de lecture ; la rencontre place les deux compagnies de front d’Ambre 1 face aux deux compagnies de front d’Azur 1.

**Commandement divisionnaire, initiative locale, retraite progressive et pont stratégique (arbitrages des 16–18 décembre 2026 : Étape 2a intégrée dans `9bfc3b1`, Étape 2b intégrée dans `60fb570`, Étape 2c intégrée dans `a9ab467`).**
- **Initiative des échelons subordonnés.** L’absence d’ordre concret émanant de la division ne bloque jamais les compagnies, bataillons ni régiments : chaque échelon conserve sa capacité à agir de son propre chef sur son périmètre (tranche de 200 m, grand secteur, coordination régimentaire).
- **Chaîne de remontée événementielle (2a, intégrée dans `9bfc3b1`).** `TacticalCommandStatusRelay` fait remonter sur `TacticalCommunicationNetwork` + `TacticalMessageRouter` les rapports d’état datés des compagnies (`Compagnie → Bataillon → Régiment → Division`) et des bataillons (`Bataillon → Régiment → Division`), avec délais de transmission (20 / 25 / 30 / 55 min en `Courier`, aucune livraison instantanée dans l’heure), présence fantôme à effectif nul et traitement strictement événementiel ($O(\text{changements})$ pour tenir des milliers de compagnies sans surcoût sur les unités calmes ; index incrémental $O(1)$ dans `TacticalCommunicationNetwork`). Un saut direct (par exemple `Bataillon → Division` sans régiment affecté, ou nœud intermédiaire absent du réseau) est admis comme cas d’exception (`DirectFallbackHopCount`), sans jamais court-circuiter une liaison coupée vers un échelon existant. `EngagementSystem.AttachPreparedTacticalBattle` active cette remontée par défaut et `TryAdmitReinforcement` raccorde automatiquement chaque division de renfort admise.
- **Décision de retraite divisionnaire et déplacement progressif (2b intégrée dans `60fb570`, étendue par Piste 1 dans `d3c2d7f`).** En bataille de province (`ProvinceBattle`) comme en rencontre sur liaison (`MeetingEngagement`), `TacticalDivisionCommandSystem` évalue chaque division uniquement à partir des rapports reçus par son QG dans `TacticalCommandStatusRelay` (chemin rapide $O(1)$ sans nouvelle livraison ni division suivie) et ordonne la retraite lorsque tous ses bataillons déployés ont rapporté `HasWithdrawn == true`. En `ProvinceBattle`, la sortie vise une province voisine amie sûre (`EngagementSystem.SelectSafeExitProvince`, source unique partagée avec `CanDepart`) ; en `MeetingEngagement`, elle vise `division.Transit.Origin`, vérifiée par la méthode partagée `EngagementSystem.IsSafeProvinceForCountry`. La retraite s’effectue progressivement en deux temps : évacuation tactique des compagnies survivantes vers les cases réelles `GetBorderCells(exitProvince.Id)` (ou les grands secteurs arrière `FacingRearSectorIds` pour le camp faisant face en rencontre) via `TacticalReactionExecutionState.TryOrderDivisionRetreat` (factorisé avec `TryWithdrawBattalion`), puis transit stratégique progressif (`ReadyToExit` → `BeginRetreat` + `TryStartRetreatMovement` en bataille de province, ou `Division.BeginTacticalReturnToOriginRetreat` sans `IsBroken` en `MeetingEngagement`). En combat multi-divisions, une division prête (ou sur ordre explicite `TryRequestDeparture`) s’extrait individuellement dès que la bataille continue (`Engagement.MarkExtracted`, `TacticalHourlyCombatOrchestrator.ExtractDivision` qui purge déploiements, mouvements en cours, perception bilatérale, signatures et géométrie, réindexation via `TacticalBattle.RemovalRevision`, filtrage des paquets en vol dans `TacticalCommandStatusRelay.Step`, protection contre le réengagement immédiat et conservation dans le `BattleReport` final).
- **Encerclement sans sortie sûre (2b intégrée dans `60fb570`, étendue aux `MeetingEngagement` dans `d3c2d7f`).** Si aucune sortie amie sûre n’existe — ou si l’itinéraire tactique vers le bord est coupé en chemin (`RetreatInterrupted`) —, la division passe en `EncircledFallback`, reste engagée sur place et replie ses compagnies survivantes dans un grand secteur libre de sa zone arrière (via les utilitaires partagés de `TacticalBattalionWithdrawalCommandSystem`). Dès qu’un corridor ami sûr (ou la province d’origine en `MeetingEngagement`) se rouvre et est libre de toute division hostile, le QG bascule vers `RetreatingToBorder`. Les suites d’encerclement (tenue prolongée, percée, reddition) viendront ultérieurement.
- **Organisation dérivée et attribution provinciale par la jauge (2c, intégrée dans `a9ab467`).** En mode `Hierarchical`, `Division.Organization` est dérivée à la lecture depuis `Company.Cohesion` pondérée par `Manpower.Authorized` (repli moyenne simple si poids nul), ramenée sur `MaxOrganization` et bornée dans `[0, MaxOrganization]`, sans auto-`IsBroken` et avec source unique de récupération (`Division.RecoverOrganization` renvoie `0`, la récupération passe par `CompanyCohesionRecoverySystem`). Dans `EngagementSystem.ProcessEngagements`, `ApplyTacticalBattlefieldControl` synchronise `Province.Controller` **en cours de bataille** dès que `BattlefieldGauge.Controller` d’une `ProvinceBattle` bascule sur un pays non nul (60 % prise / 40 % maintien), conserve le contrôleur courant si la jauge est `null`, n’affecte pas les `MeetingEngagement`, et laisse `SimulationEngine.ProcessEndedEngagements` attribuer la province au `WinnerCountry` survivant à la clôture (même sous 60 % de la jauge) ou conserver la jauge en cas de clôture sans vainqueur.
- **Ordre des travaux.** **2a** (`9bfc3b1`) → **2b** (`60fb570`) → **2c** (`a9ab467`) → lot d’hygiène structurel (`790b6b0`, `Combat/Tactical/` réorganisé en 7 sous-dossiers) → **Piste 1 (1a + 1b)** (`d3c2d7f`, retraite autonome sur `MeetingEngagement` et extraction individuelle en bataille multi-divisions) → **Question n° 3** (`2d871c7`, cohérence « une bataille = une province », fusion et promotion sur `BattlefieldProvince`) → **Question n° 1 — Q1a** (`f210913`, repli d’entrée 2A sans `NoEntryBorder` et ouverture bilatérale 3A) → **Q1b** (1B, dissolution à effectif nul, saisie vérifiée, prête à commiter).

**Questions à trancher avant 3e.5**
1. **Refus et retrait de Legacy — réglé (`f210913` pour Q1a, Q1b saisi et vérifié par `diff`, prêt à commiter).**
   - `NoCompanies` (**arbitrage 1B**, sous-lot Q1b saisi et vérifié) : une division hiérarchique dont l’effectif courant tombe à `0` (`HasNoDeployableManpower`, court-circuit $O(1)$) est dissoute définitivement (`Division.Dissolve()`, retrait de `SimulationEngine.Divisions`, `DissolvedThisTick`, extraction en 2 vs 1 ou clôture immédiate en 1 vs 1 dans `EngagementSystem`) au lieu de rester en instance fantôme. `NoCompanies` demeure comme garde défensive pure dans `EngagementBattleBuilder`.
   - `NoEntryBorder` (**arbitrage 2A**, intégré dans `f210913`) : refus supprimé ; repli déterministe à deux niveaux dans `EngagementDeploymentZones` (niveau 1 : première voisine réelle connue de la grille par `Province.Id` croissant ; niveau 2 sur province insulaire sans voisinage : arc déterministe du bord du cadre sur `EntryDrawDomain` + `StartHour`, consommé via `EntryBearings` / `GetEntryBearing` dans `EngagementDeploymentPlan` et `EngagementCompanyPlacement`).
   - `ParticipantWithoutSide` (**arbitrage 3A**, intégré dans `f210913`) : `EngagementSystem.DetectProvinceEngagements` ouvre sur deux coalitions bipartites déterministes sans hostilité interne ; un tiers en guerre contre les deux camps reste libre (exclu en renfort Legacy via `IsHostileToBothActiveSides`, en `ReinforcementWait` en mode tactique) sans pouvoir capturer `Province.Controller` pendant la bataille active (`SimulationEngine.ResolveProvinceControl`), puis ouvre automatiquement la bataille suivante après clôture. `ParticipantWithoutSide` demeure comme garde défensive sur une construction manuelle incohérente.
   - `LegacyResources`, `MissingSide`, `BattlefieldTooShallow` : gardes défensives conservées (impossibles en scénario hiérarchique normal sur grilles valides).
2. **Fin d'engagement — réglé pour le périmètre avant 3e.5 (`60fb570`, `a9ab467`, `d3c2d7f`).** La retraite progressive autonome du QG et l’encerclement (`ProvinceBattle` + `MeetingEngagement`), l’extraction individuelle d’une division en bataille multi-divisions et l’attribution provinciale par la jauge sont en place. Seules les suites d’encerclement (tenue prolongée, percée, reddition) restent à concevoir ultérieurement.
3. **Plusieurs engagements dans une même province — réglé (`2d871c7`).** `EngagementSystem` impose au plus un engagement actif par `BattlefieldProvince` via l’index unifié `_activeBattlefieldEngagements` (index `Province → Engagement`, laissé ouvert à un futur débordement inter-provinces de type `CrossProvinceBattlefieldLayout`). Lorsqu’un croisement en transit ou une arrivée/garnison hostile survient sur une `BattlefieldProvince` déjà occupée par un engagement, aucun second engagement n’est créé : s’il s’agissait d’un `MeetingEngagement`, il est promu atomiquement en `ProvinceBattle` (`Engagement.PromoteToProvinceBattle`, `Division.EnterProvinceFromTransit`, nettoyage de `_activeMeetingEngagements` et des `ReinforcementWait` en transit), et les divisions hostiles éligibles rejoignent l’unique bataille (en entrant par `GetBorderCells(Origin.Id)` ou en zone arrière). Une division neutre ne déclenche pas de promotion, et une paire de camps tiers indépendants n’ouvre pas de second engagement sur la même `BattlefieldProvince`.

## 9. Limites connues

- **Avance sur ordre reçu.** La règle du §8 suppose un appel explicite du scénario et un profil de mouvement actif. La limite d’une avance acceptée par bataille demeure. Le suivi Avalonia est réservé au débogage. La vue provinciale du §8 est limitée aux deux scénarios de débogage à deux divisions. Elle n’écarte pas les points exactement superposés. Le zoom libre, la sélection sur la carte, les routes et rivières, le contrôle territorial sur la carte et la vue du joueur soumise au renseignement restent à traiter. La vitesse d’une liaison par heure sert à observer chaque passage. La sélection autonome de la compagnie ou de la destination et le branchement automatique à la campagne restent ouverts.
- **Exposition après les pertes et profondeur.** Le complément horaire utilise le quart inférieur fixe de l'effectif courant. L'arrivée d'un mouvement et la préparation d'un contact mobile utilisent une fraction configurable arrondie au supérieur. La profondeur initiale de la ligne de feu est égale à la largeur du front. Cette valeur est à calibrer, car elle détermine aussi le début de la bande arrière. La posture ordinaire du jeu est debout et son couvert est nul. Le feu indirect n'est pas modélisé dans cette chaîne. Les relevés médicaux américains attribuaient la majorité des pertes étudiées en Europe et en Méditerranée à l'artillerie et aux mortiers. [Étude médicale de l'armée américaine](https://achh.army.mil/history/book-wwii-woundblstcs-chapter1/)
- **Signatures immobiles et sans dissimulation** pour toutes les compagnies, comme dans le benchmark. La dissimulation selon le terrain et le mouvement des compagnies sont à reprendre avant 3e.5.
- Le déploiement (3c à 3d.3) **ne tient pas compte du terrain**.
- L'orientation vise la zone du front adverse de 3c, pas les positions réelles de l'ennemi.
- L'arrière du défenseur, sur une province entière, est le bord opposé, loin de son front.
- **Aucune mission n'est enregistrée** pour les engagements sans rôles : la mission découle du déplacement.
- Sans alliances dans `DiplomacySystem`, un participant sans camp est refusé s'il est en guerre avec les deux camps ou avec aucun.
- Le benchmark de densité mesure des troupes immobiles : 137 ms pour 5 000 compagnies dans une province, 189 ms pour 10 000 compagnies sur huit provinces, en Release, sans profileur, bruité. Pistes à explorer plus tard, sans mesure nouvelle : les allocations du contrôle (environ 9 ms par bataille et par heure), les vérifications internes (24 ms à 5 000 compagnies), l'évaluation et les réactions des bataillons (environ 48 ms à 5 000 compagnies). Un benchmark avec mouvement est à refaire à la fin de l'étape 3, et le calcul par bataille en parallèle est prévu.

## 10. Points ouverts

- La façon d'obtenir les relèvements des provinces voisines dans le moteur : aujourd'hui, seul le client Avalonia place les provinces à l'écran (`MapProvince`) ; le descripteur les reçoit en entrée.
- Le découpage des grands secteurs selon le terrain (après la version régulière).
- Le rendu continu du terrain pour le joueur, hors du périmètre de ces étapes.
- La place exacte des gués, des petits cours d'eau et des ponts détruits.
- Le scénario à trois pays du contrôle n'est retenu que s'il tient en un seul test.
