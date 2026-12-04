# WoF — Archive des points de reprise (jusqu'au 25 novembre 2026)

Archive sortie de `docs/ETAT_PROJET.md` le 4 décembre 2026, sans réécriture. Ne pas lire en entier : chercher la section utile. Ces sections peuvent contenir des mentions devenues fausses ; le code, `git log` et `Journaux_Dev.md` prévalent. Les chemins cités sans lien (`ETAT_PROJET.md`, `CONCEPTION_WOF.md`…) désignent les fichiers aujourd'hui rangés dans `docs/`.

Les sections suivantes sont reprises telles quelles de la version précédente de ce fichier. Elles contiennent les résultats de vérification de chaque itération et peuvent contenir des mentions devenues fausses (par exemple « pas encore commitée »). Le code, `git log` et le journal prévalent.

## Point de reprise du 25 novembre 2026 — Étape 3d.3 saisie, passation à Codex (Claude Code)

- **État du dépôt.** Branche `Combat_Refonte_Universel`, dernier commit `8fab2aa` (3d.2). 3d.3 est saisie et indexée, mais pas encore commitée : `EngagementDeploymentZones.cs`, `EngagementDeploymentPlan.cs`, `EngagementDeploymentZonesTests.cs` et `Journaux_Dev.md`. Le journal contient les entrées 3d.1, 3d.2 et 3d.3. Le créateur a lancé le build et les tests sur cet état, avec succès. De mon côté, dans une copie de `8fab2aa` avec 3d.3 : 0 avertissement, **955 tests sur 955**.
- **Fichiers hors Git.** `ETAT_PROJET.md` et `CONCEPTION_CHAMP_DE_BATAILLE.md` sont ignorés (`.gitignore`, lignes 27 et 33) : leurs modifications ne vont dans aucun commit.
- **Portée de 3d.3.** `EngagementDeploymentZones.TryCompute` décide les camps quand la détection ne les donne pas. C'est une convention de déploiement provisoire, pas une règle de mission : les rôles de l'engagement, la détection et le combat opérationnel ne changent pas, et aucune mission n'est enregistrée.
  - **Sans rôles.** Le camp du pays qui contrôle la province fait face, s'il participe. Sinon, un tirage désigne ce pays : `DeterministicRandom.Hash(ProvinceSeed, « FACE », heure de début)`, sans dépendre de l'ordre de création des engagements ni de celui des participants. Les divisions en guerre avec ce pays entrent.
  - **Participant sans camp.** Il rejoint le camp avec lequel il n'est pas en guerre ; sinon, nouveau refus `ParticipantWithoutSide`, à revoir si des alliances apparaissent.
  - **Division sans provenance.** Placée au début du scénario, par exemple, elle entre par le bord de la première voisine contrôlée par son pays. `zones.GetEntryProvince` donne le bord retenu, et le plan de 3d.1 l'utilise.
  - **Diplomatie.** C'est le dernier paramètre de `TryCompute`, facultatif. Sans elle, deux pays différents sont tenus pour ennemis. **3e.5a devra passer la diplomatie du moteur, et le tester.**
  - Le test de 3c qui fixait l'ancien refus d'un engagement sans rôles est remplacé ; `MissingSide` reste couvert par une rencontre sans division venue du bord de rencontre.
- **Conception.** La convention est inscrite dans la règle 1 de `CONCEPTION_CHAMP_DE_BATAILLE.md` (ligne 24), avec ce qui reste à revoir : la bataille de rencontre en cas d'arrivée simultanée, quand les compagnies pourront se déplacer, et les alliances. Un point ouvert note que la grille partagée reste en lecture seule ; les tranchées et ponts détruits passeront par une couche propre à chaque bataille.
- **Vérifications de 3d.3** dans une copie de `8fab2aa` : build à 0 avertissement et 0 erreur, **955 tests sur 955**. Dix mutations jetables sont chacune détectées par au moins un test. Livraison : `Téléchargements\Itérations_Jeu\WoF-3d3-camps-sans-roles.txt`.
- **Passation.** La note complète est `Téléchargements\Itérations_Jeu\WoF-passation-Codex-apres-3d3.txt`. Ce qui suit en reprend l'essentiel.
- **Méthode demandée par le créateur.**
  - Une itération = un concept, 3 à 6 fichiers. Proposer le périmètre, attendre l'accord, puis donner les blocs commentés dans `Itérations_Jeu` : c'est le créateur qui les saisit.
  - La consigne de cette passation sur la saisie manuelle des blocs reste valable. Pour `ETAT_PROJET.md`, appliquer la délégation de mise à jour directe précisée dans le point de reprise 3e.1b.
  - Vérifier dans une copie (`git archive HEAD`), en Release sous Debian WSL, puis par mutations jetables.
  - Entrée de journal : paragraphe d'introduction, « Règle et modifications », tableau des tests, sans rubrique « Validation ».
- **Ordre retenu par le créateur.** 3e.1a, 3e.1b, 3e.2a, 3e.2b, 3e.2c, 3e.4, 3e.5a, 3e.5b, puis la fin d'engagement et l'attribution de la province (à placer entre 3e.5b et 3e.6a), 3e.6a, 3e.6b.
- **3e.1, décisions validées.**
  - Coupure en 3e.1a (préparation : vérifications et refus, calcul pur) et 3e.1b (construction à partir d'une préparation valide). Donner les signatures des deux en proposant l'itération.
  - `TryBuild` reçoit la grille (`ProvinceBattlefieldGrid`), pas le cache.
  - Refus en bloc : ceux des zones, plus `LegacyResources` (une division participante n'est pas en `ResourceMode.Hierarchical`) et `NoCompanies`.
  - Compagnie déployable : composition non nulle et `Manpower.Current > 0`, comme le contrôle des secteurs.
  - Exposition provisoire : 25 % exposés, 0 % à l'abri, le reste en retrait, profondeur égale au front, réserves comprises. Constantes nommées, à un seul endroit, marquées « reprises du benchmark de densité, pas de données historiques ».
  - Signatures immobiles, sans dissimulation : limite à réexaminer avant 3e.5.
  - Un fichier d'aide de test partagé, pour les nouveaux tests.
  - Tests : déploiement unique sur la case et le rôle prévus ; aucun objet créé par un refus, y compris ceux de 3c ; division, compagnies, engagement et cache inchangés après refus et après succès ; réserves en zone arrière ; rencontre ; déterminisme ; engagement encore en Legacy.
- **Encore dû au créateur.**
  - 3e.2a : un tableau unique et groupé des réglages repris du benchmark, qui distingue règles militaires et valeurs mécaniques. La graine doit dériver de l'identité de l'engagement, pas de son ordre de création.
  - 3e.2c : la phase de contrôle n'est pas branchée dans l'orchestrateur. `ApplyHourlyControl(hour, layout)` n'est appelé que par le benchmark de densité et les tests.
  - Avant 3e.4 : lire comment le tir et l'évaluation traitent une compagnie à 0 homme, puis proposer un test où un tick ne plante pas. Les déploiements ne sont jamais retirés ; un renfort non déployé ferait lever une exception à l'orchestrateur et à `ValidateTacticalHour`.
  - Avant 3e.5 : (a) chaque raison de refus peut-elle survenir dans un scénario hiérarchique, et que devient l'engagement une fois Legacy retiré ? (b) fin d'un engagement tactique et attribution de la province d'après la jauge ; (c) plusieurs engagements dans une même province : fusion, interdiction ou autre.
  - 3e.5a exige l'accord explicite du créateur (`AGENTS.md`).

## Point de reprise du 25 novembre 2026 — Étape 3d.2 préparée pour saisie (Claude Code)

- **Base.** 3d.1 est intégrée dans `d0ba582`, et l'arbre de travail est propre.
- **Portée de 3d.2.** `EngagementCompanyPlacement.Compute(plan, options)` est dans `Military/Combat/Tactical/`. C'est un calcul pur. Pour chaque compagnie du plan, dans l'ordre du plan, il donne une case de la grille, le point au centre de la case à l'altitude du sol, une orientation (0° au nord, sens horaire) et une largeur de front. En 3e, `layout.GetSector(case)` donnera le secteur de bataille de la case, avant l'appel à `DeployCompany` et `PlaceCompany`.
  - **Groupes.** Les compagnies qui partagent les mêmes grands secteurs et la même rangée forment un groupe, même si elles viennent de bataillons différents. Le groupe suit l'ordre division, bataillon, compagnie, si bien qu'un bataillon y reste contigu.
  - **Rangées, mesurées vers l'ennemi.** La première ligne se place au bord avant de son secteur. Le soutien du camp entrant se place au bord arrière du même secteur. Le soutien du camp d'en face et les réserves se placent au milieu de leur secteur.
  - **Largeur.** La largeur du groupe est découpée en parts égales. Chaque compagnie vise l'axe de sa part et y prend la case libre la mieux placée sur sa rangée ; à défaut, elle prend la case libre la plus proche de cet axe. Une case n'est reprise que si toutes celles du groupe sont prises.
  - **Front.** La largeur de front est celle d'une part, bornée entre `MinCompanyFrontageMeters` (180 m) et `CompanyFrontageMeters` (300 m).
  - **Orientation.** Chaque compagnie regarde le centre de la case la plus proche du front adverse calculé en 3c. Sans front adverse, elle regarde perpendiculairement à son bord d'entrée.
- **Écart avec la proposition.** Je visais d'abord, pour chaque compagnie, la case la plus proche du point formé par le centre de sa part et le bord avant. Or le bord avant d'un grand secteur hexagonal forme une pointe au milieu, qui attirait les deux compagnies de première ligne, placées alors à 173 m l'une de l'autre. Elles visent donc maintenant d'abord l'axe de leur part, puis leur rangée.
- **Vérifications dans une copie de `023a3d4` avec 3d.1**, c'est-à-dire le contenu de `d0ba582`, plus les deux fichiers, sous Debian WSL et en Release : build à 0 avertissement et 0 erreur ; **10 tests ciblés sur 10** ; **950 tests sur 950**. Onze mutations jetables sont chacune détectées par au moins un test.
- **Livraison.** `Téléchargements\Itérations_Jeu\WoF-3d2-placement-des-compagnies.txt` : deux fichiers C# complets, l'entrée du journal et le nom de commit suggéré.
- **Intégration.** 3d.2 est commitée dans `8fab2aa`. Les deux fichiers sont identiques aux blocs, aux espaces près. Sur `8fab2aa`, sous Debian WSL : build Release à 0 avertissement et 0 erreur, **950 tests sur 950**. L'entrée de journal de 3d.2, absente du commit, a été ajoutée ensuite et part avec la saisie de 3d.3.
- **Limites connues.**
  - **Le déploiement ne tient pas compte du terrain.** Les zones (3c), le plan (3d.1) et le placement (3d.2) ignorent le relief, les bois, les localités, les marais et les rivières : une compagnie peut se retrouver en terrain découvert à côté d'un bois, ou de l'autre côté d'une rivière qui traverse son grand secteur.
  - L'orientation vise la zone du front adverse calculée en 3c, pas les positions réelles de l'ennemi.
  - Quand les cases d'un groupe sont toutes prises, plusieurs compagnies partagent une case.
- **Suite proposée.** 3e : construire le champ de bataille, déployer et placer les compagnies selon 3d, rattacher la bataille et son orchestrateur. Il faudra d'abord traiter le cas `MissingSide` et trancher le sort de `TacticalCommandSystem` (voir 3d.1).

## Point de reprise du 25 novembre 2026 — Étape 3d.1 préparée pour saisie (Claude Code)

- **Base.** 3c est intégrée dans `023a3d4`. Le créateur a vérifié la compilation et les tests dans son dépôt ; de mon côté : 0 avertissement, 0 erreur, 921 tests sur 921.
- **Découpage de 3d, demandé par le créateur.** 3d.1 décide les rôles et les grands secteurs de chaque bataillon. 3d.2 placera les compagnies sur les cases et fixera leur orientation.
- **Portée de 3d.1.** `EngagementDeploymentPlan.Compute(zones, engagement, options)` est dans `Military/Combat/Tactical/`. C'est un calcul pur. Il donne, pour chaque bataillon des deux camps, son échelon, ses grands secteurs de front, de soutien et de réserve, et le rôle de chaque compagnie.
  - Réglages nommés (`DeploymentPlanOptions`) : parts des rôles 0,5 / 0,25 / 0,25, dont la somme doit faire 1 ; front d'un bataillon d'un grand secteur (`BattalionFrontSectors`).
  - Arrondi : la première ligne est arrondie au-dessus, la réserve au-dessous, et le soutien prend le reste (1 → 1/0/0, 2 → 1/1/0, 3 → 2/1/0, 4 → 2/1/1). Seules les compagnies de combat sont réparties : infanterie, infanterie motorisée, armes lourdes, blindés, génie. Les autres restent en réserve avec leur bataillon.
  - Lignes : une ligne par bord d'entrée. Chaque grand secteur va à l'entrée dont le relèvement est le plus proche ; pour l'arrière d'en face, on compare au relèvement opposé. Une ligne est triée le long de l'axe perpendiculaire à son entrée. Les divisions entrantes vont sur la ligne de leur provenance, et les bataillons d'en face sont distribués tour à tour entre les lignes.
  - Front : les bataillons qui ont des compagnies de combat forment un bloc centré sur le front. Les bataillons en trop, et ceux sans compagnie de combat, passent en seconde ligne dans la zone arrière, toutes compagnies en réserve.
  - Profondeur : le camp entrant a sa première ligne et son soutien en bande 1, sa réserve en bande 0. Le camp d'en face a son front en bande 3, son soutien en bande 4 et sa réserve dans sa zone arrière. Le soutien et la réserve sont pris juste derrière le bataillon. Toute réserve est dans la zone arrière de son camp.
- **Vérifications dans une copie de `023a3d4`**, avec les deux fichiers, sous Debian WSL et en Release : build à 0 avertissement et 0 erreur ; **19 tests ciblés sur 19** ; **940 tests sur 940**. Onze mutations jetables sont chacune détectées par au moins un test.
- **Livraison.** `Téléchargements\Itérations_Jeu\WoF-3d1-plan-des-bataillons.txt` : deux fichiers C# complets, l'entrée du journal et le nom de commit suggéré.
- **Intégration.** 3d.1 est commitée dans `d0ba582` avec l'entrée du journal. La source est identique au bloc ; les tests ne diffèrent que par des lignes vides. Le créateur a lancé le build et les tests dans son dépôt, avec succès ; je ne les ai pas relancés.
- **Retenu pour 3d.2.**
  - Répartir les compagnies sur la largeur du grand secteur, et non au centre.
  - Placer le soutien du camp entrant dans la moitié arrière du secteur du front.
  - Orienter chaque compagnie vers le front adverse.
- **À trancher en 3e.**
  - `TacticalCommandSystem.CreatePlan` contient une « doctrine provisoire » des rôles, utilisée par la démonstration et ses tests : en attaque, 2 en première ligne, 1 en soutien et le reste en réserve ; en défense, 1 / 1 / le reste. 3d.1 ne la remplace pas encore. Il faudra choisir si l'une remplace l'autre. Si c'est le cas, l'ancien mécanisme sera retiré.
  - Une division sans bataillon ne reçoit aucune ligne du plan. 3e exigera de toute façon des ressources hiérarchiques.
- **Limites connues.**
  - La défense d'en face sur plusieurs lignes est distribuée bataillon par bataillon, sans tenir compte de la longueur des lignes ni de la force adverse.
  - L'arrière du défenseur, sur une province entière, est le bord opposé : sa seconde ligne et ses réserves sont donc loin derrière son front.

## Point de reprise du 25 novembre 2026 — Étape 3c préparée pour saisie (Claude Code)

- **Base.** 3b est intégrée dans `a1d6a18`, avec 907 tests sur 907 dans le dépôt (voir le point 3b ci-dessous).
- **Portée de 3c.** `Division.EnteredFrom` note la province d'où venait le dernier trajet achevé ; après un demi-tour, c'est la province vers laquelle la division était partie. `Engagement.GetEntryProvince` gèle cette provenance pour chaque participant quand il rejoint l'engagement ; sur une liaison, c'est l'origine du trajet. `EngagementDeploymentZones.TryCompute` (`Military/Combat/Tactical/`) donne l'arrière (bande 0) et le front (bande 1) du camp qui entre, puis le front (bande 3, après `InitialEmptyBands` = 1) et l'arrière du camp qui lui fait face. Les bandes sont mesurées en grands secteurs depuis tous les bords d'entrée à la fois. Un bord d'entrée se limite aux cases à 30° au plus du relèvement de la voisine. L'arrière d'en face est le bord du cadre opposé à chaque entrée ; à défaut, la bande la plus éloignée. Le champ couvre la province entière, sauf étendue donnée en paramètre. Les refus se font sans exception : `MissingSide`, `NoEntryBorder`, `BattlefieldTooShallow`.
- **Écart avec la proposition.** L'arrière d'en face devait être « la bande la plus éloignée ». Sur la grille réelle, avec une entrée à l'est, c'est le coin sud-ouest. Le bord opposé a donc été retenu, et la bande la plus éloignée ne sert plus que de repli.
- **Vérifications dans une copie de `a1d6a18`** avec les quatre fichiers, sous Debian WSL, en Release : build à 0 avertissement et 0 erreur ; **14 tests ciblés sur 14** ; **921 tests sur 921**. Quatre mutations jetables (arc entier, arrière réduit à la bande la plus éloignée, provenance non gelée, bandes non propagées) sont chacune détectées par au moins un test.
- **Intégration.** 3c est commitée dans `023a3d4`. Les sources ne diffèrent des blocs que par la mise en forme. `Journaux_Dev.md` porte une modification locale non commitée. Dans le dépôt, sous Debian WSL : `dotnet build PrototypeWoF.slnx -c Release` à 0 avertissement et 0 erreur ; `dotnet test PrototypeWoF.slnx -c Release --no-build` : **921 tests sur 921**, aucun ignoré.
- **Livraison.** `Téléchargements\Itérations_Jeu\WoF-3c-zones-de-deploiement.txt`.
- **À traiter avant le rattachement (3e).** Un engagement sans les deux camps est refusé (`MissingSide`). Cela concerne un engagement de province sans attaquant ni défenseur, par exemple quand toutes les divisions arrivent ensemble, et une rencontre où aucune division ne vient de `MeetingBorderNeighbor`. Ces engagements n'ont pas encore de zones.
- **Limites connues.**
  - Le front d'en face entoure le bord d'entrée en arc, bords du cadre compris, puisque les bandes s'arrondissent autour d'un bord limité.
  - Un attaquant présent depuis longtemps dans la province garde l'`EnteredFrom` de sa dernière arrivée, qui compte comme un bord d'entrée.
  - Un renfort reçoit sa provenance quand il rejoint l'engagement, mais les zones déjà calculées ne sont pas recalculées.
- **Suite.** 3d, découpée en 3d.1 et 3d.2 (voir le point 3d.1 ci-dessus).

## Point de reprise du 25 novembre 2026 — Étape 3b préparée pour saisie (Claude Code)

- **Reprise.** Claude Code prend le relais de Codex, avec le rôle décrit dans `CLAUDE.md`. À la reprise, la branche `Combat_Refonte_Universel` est propre sur `9db1369` (benchmark de densité). 3a est dans `959cd1e`, entrée du journal comprise : la mention « saisie restant à faire » du point 3a plus bas est dépassée. Build Release sous Debian WSL : 0 avertissement, 0 erreur ; **890 tests sur 890** réussis dans le dépôt.
- **Portée de 3b.** `ProvinceTerrainCatalog` (`World/Terrain/`) conserve la graine du monde et les frontières fournies par le scénario. Il les vérifie, puis produit le descripteur. Chaque voisine réelle doit avoir sa frontière, décrite de l'autre côté avec le même nombre de routes et une orientation opposée, à 1° près, tolérance incluse. Les frontières ne peuvent pas être redéfinies. `ProvinceBattlefieldGridCache` (`Military/Combat/Tactical/`) renvoie la grille et les grands secteurs de `Engagement.BattlefieldProvince`, identifiée par référence. Il génère à la première demande, reprend ensuite, et libère sur appel explicite de `Release`. Hors périmètre : choix des grands secteurs selon les bords d'entrée, construction du champ, déploiement, rattachement.
- **Vérifications dans une copie de `9db1369`** avec les quatre fichiers, sous Debian WSL, en Release : build à 0 avertissement et 0 erreur ; **17 tests ciblés sur 17** ; **907 tests sur 907**.
- **Intégration.** 3b est commitée dans `a1d6a18`. Les sources C# sont identiques aux blocs ; les tests ne diffèrent que par des espaces. Le hash de ce commit a été reporté dans `Journaux_Dev.md`, modification locale non commitée. Dans le dépôt, sous Debian WSL : `dotnet build PrototypeWoF.slnx -c Release` à 0 avertissement et 0 erreur ; `dotnet test PrototypeWoF.slnx -c Release --no-build` : **907 tests sur 907**, aucun ignoré.
- **Livraison.** `Téléchargements\Itérations_Jeu\WoF-3b-grille-de-la-province.txt` : quatre fichiers C# complets, entrée du journal et nom de commit suggéré.
- **Suite proposée.** 3c : choisir les grands secteurs selon les bords d'entrée (règle 1) ou le bord de rencontre (`MeetingBorderNeighbor`), puis construire le champ de bataille.

### Pistes d'optimisation notées, non traitées

Ces pistes viennent d'une analyse du benchmark de densité (`9db1369`) menée dans une autre conversation. Aucune n'est à traiter sans demande ni nouvelle mesure.

1. **Le contrôle** coûte environ 9 ms par bataille et par heure, probablement à cause d'allocations à chaque passe.
2. **Les vérifications internes** tournent aussi en Release : 24 ms à 5 000 compagnies.
3. **L'évaluation et les réactions des bataillons** coûtent environ 48 ms à 5 000 compagnies. Il faudrait les évaluer moins souvent, ou sur événement.

Limites de la mesure : le benchmark est immobile et bruité, avec un maximum souvent proche du double de la médiane. Un scénario avec mouvement sera à mesurer à la fin de l'étape 3.

## Mesure avant 3b — 25 novembre 2026 — Heure tactique sur une ou huit provinces

- **Base et livraison.** 3a est intégrée dans `959cd1e`. Mesures sur une copie de ce commit avec trois fichiers de benchmark, moteur inchangé. Le journal du dépôt réel comportait une modification locale. Guide de saisie et bloc pour le journal dans `Téléchargements\Itérations_Jeu\WoF-mesure-densite-959cd1e.txt`.
- **Protocole.** Debian WSL, Ryzen 5 3600, SDK 10.0.401, runtime 10.0.12, GC station de travail, Release, sans profileur externe. Un processus par taille, trois échauffements et onze répétitions séquentielles. Nouvelle bataille à chaque répétition, même terrain et même placement. Heure 1 de l’orchestrateur suivie du contrôle complet. Huit batailles successives de 1 250 compagnies pour la même heure dans le cas multi-provinces. Build Release sans avertissement ni erreur et 890 tests réussis dans la copie.
- **Médianes de l’heure en millisecondes.** Une province : 500 compagnies 25,65 ms, 1 000 compagnies 55,80 ms, 2 000 compagnies 75,10 ms, 3 000 compagnies 92,03 ms, 5 000 compagnies 136,87 ms. Huit provinces, 10 000 compagnies au total : 189,03 ms (min–max 163,64–293,22), dont 59,84 ms de détection, 9,29 ms de tir et conséquences, 72,46 ms de contrôle et 47,44 ms pour le reste. Compteurs fonctionnels identiques entre répétitions pour chaque bataille.
- **Interprétation.** Dès 2 000 compagnies en province unique, le front occupe 24,20 km de largeur. Les effectifs suivants s’ajoutent en profondeur : 258 salves aux trois tailles supérieures. Les huit fronts totalisent 1 881 salves. Ces chiffres décrivent une première heure stationnaire avec effectifs et positions imposés.
- **Résultats.** `benchmark-results/tactical/densite_959cd1e_20261125/Rapport-densite.txt` contient les six lignes, les sous-phases, les compteurs, les paramètres, les commandes exécutées et les empreintes du benchmark. Les fichiers `final-*.jsonl` conservent la campagne de référence, les fichiers `density-*.jsonl` la première campagne avant ajout du détail des sous-phases à l’export. Aucune optimisation effectuée.

## Point de reprise du 25 novembre 2026 — Étape 3a préparée pour saisie

- **Portée.** Les constructeurs d’`Engagement` fixent une fois pour toutes la référence `BattlefieldProvince`, en lecture seule. Pour une rencontre sur liaison, la progression d’origine depuis A désigne A avant 50 % et B dès 50 %. `MeetingBorderNeighbor` mémorise l’autre extrémité. Le terrain provient de la province retenue, même après le déplacement des divisions. La génération de la grille et le déploiement restent à traiter.
- **Vérifications dans la copie de `4d3f1c3`.** Debian WSL, SDK 10.0.401. `dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo` a réussi avec 0 avertissement et 0 erreur. `dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~BattlefieldProvinceTests --nologo` a réussi pour **11 cas sur 11**. `dotnet test PrototypeWoF.slnx -c Release --no-build --no-restore --nologo` a réussi pour **890 tests sur 890**, sans test ignoré. Un test fait réellement arriver en A les deux divisions qui se sont rencontrées en B et vérifie que la province du champ reste B, sans setter même privé.
- **Livraison.** Les blocs de `Téléchargements\Itérations_Jeu\WoF-3a-province-du-champ.txt` reproduisent les trois sources compilées. La saisie des fichiers C# et de l’entrée du journal dans le dépôt du créateur reste à faire.

## Point de reprise du 25 novembre 2026 — Étape 2c.6 intégrée

- **État du dépôt.** 2c.5 figure dans `6d47cdb` et 2c.6 dans `4d3f1c3`. À la reprise, la branche locale et sa référence de suivi pointent sur `4d3f1c3`. Le créateur confirme que l’itération est terminée.
- **Jauge validée.** À la fin de la passe horaire, chaque grand secteur demandé ou voisin inclus apporte à son détenteur le poids de ses cases réelles. Le dénominateur comprend toutes les cases du champ, y compris le poids des grands secteurs sans détenteur. La zone commence avec le contrôleur initial de la province. Prise à 60 % inclus. Si personne n’atteint 60 %, maintien à 40 % inclus et transfert sous 40 % au pays de poids maximal, puis au plus petit identifiant à égalité. Sans détenteur, une première prise exige 60 %. Sans aucun poids national, la zone est sans détenteur.
- **Limite et étape 3.** En 2c.6 la jauge mesure qui tient la zone disputée pendant l’engagement. **L’attribution de la province à la fin de l’engagement, à partir de cette jauge, relève de l’étape 3.**
- **Vérifications dans la copie temporaire.** Debian WSL, SDK 10.0.401. Après correction de l’avertissement xUnit2031, `dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo` a réussi avec 0 avertissement et 0 erreur. `dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~TacticalBattlefieldControlGaugeTests --nologo` a réussi pour **6 tests sur 6**. `dotnet test PrototypeWoF.slnx -c Release --no-build --no-restore --nologo` a réussi pour **879 tests sur 879**, sans test ignoré. Les blocs livrés reproduisent les sources compilées.

## Point de reprise du 25 novembre 2026 — Étape 2c.5 saisie localement

- **État du dépôt.** À la reprise de 2c.6, les trois fichiers C# de 2c.5 sont présents localement et le journal est modifié, au-dessus de `f9317ae`. Le créateur donne son accord pour poursuivre. Les résultats chiffrés ci-dessous proviennent de la copie de préparation.
- **Guides de saisie.** Le créateur a regroupé les guides texte dans `C:\Users\carlo\Downloads\Itérations_Jeu` et demande d’y déposer les prochains.
- **Règle validée.** Un grand secteur hérite du contrôleur initial de la province, éventuellement nul. Un pays doit détenir toutes ses petites cases pour le prendre. Si les cases sont partagées ou si l’une est sans détenteur, le dernier détenteur du grand secteur le conserve. Les secteurs demandés et leurs voisins inclus sont évalués sur la liste de leurs cases réelles, y compris au bord.
- **Ordre horaire.** `TacticalSectorOccupationControl.ApplyHourlyControl` actualise les grands secteurs après les prises par occupation et par encerclement. Ses deux compteurs portent toujours sur les petites cases. `GetGrandSectorController(layout, sector)` lit le détenteur initial ou celui de la dernière passe horaire. La jauge de zone relève d’une étape ultérieure.
- **Vérifications dans la copie.** Debian WSL, SDK 10.0.401, restauration depuis le cache local. `dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo` a réussi avec 0 avertissement et 0 erreur. `dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~TacticalGrandSectorControlTests --nologo` a réussi pour **4 tests sur 4**. `dotnet test PrototypeWoF.slnx -c Release --no-build --no-restore --nologo` a réussi pour **873 tests sur 873**, sans test ignoré. La saisie des blocs du guide reproduit les trois sources compilées.
- **Suite proposée.** 2c.6, jauge de contrôle de la zone disputée calculée sur les grands secteurs inclus après leur mise à jour horaire.

## Point de reprise du 25 novembre 2026 — Étape 2c.4 intégrée et poussée

- **État du dépôt.** Le commit `f9317ae` contient les trois fichiers C# et l’entrée de `Journaux_Dev.md`. Le créateur confirme le push. La branche locale `Combat_Refonte_Universel` et sa référence de suivi `origin/Combat_Refonte_Universel` pointent sur ce commit.
- **Vérification après saisie.** Le créateur confirme que la compilation et les tests ont réussi en Release dans son dépôt. Les décomptes indiqués plus bas proviennent de la copie de préparation.
- **Précision du créateur pour 2c.4.** Après l’occupation de l’heure, l’encerclement parcourt le champ complet. Un parcours en largeur regroupe les cases vides voisines de même détenteur. Cette décision remplace pour l’encerclement la proposition par case isolée et la mise à jour ciblée du choix 11 dans `CONCEPTION_CHAMP_DE_BATAILLE.md`. La passe d’occupation de 2c.3 reste disponible.
- **Règle.** Une poche qui touche le bord de la province ou du champ reste à son détenteur. Pour qu’elle bascule, chaque case du pourtour doit appartenir à un pays en guerre avec lui. Le pays qui détient le plus de cases distinctes du pourtour reçoit toute la poche. À égalité, le plus petit identifiant l’emporte. Les rivières n’interrompent pas le voisinage. Une case sans détenteur peut être prise par occupation. Une compagnie en déroute qui couvre la case, hors trajet et avec du personnel, y compte toujours comme présente.
- **Appel.** `TacticalSectorOccupationControl.ApplyHourlyControl(hour, layout)` applique l’occupation, fige les détenteurs et présences, décide toutes les poches puis écrit les bascules. Il renvoie deux nombres de cases et refuse de retraiter la même heure. L’appel reste explicite. Le contrôle de la province et l’orchestrateur ne sont pas modifiés.
- **Vérifications en copie.** Debian WSL, SDK 10.0.401, restauration depuis le cache local. `dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo` a réussi avec 0 avertissement et 0 erreur. `dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~TacticalSectorEncirclementTests --nologo` a réussi pour **9 cas sur 9**. `dotnet test PrototypeWoF.slnx -c Release --no-build --no-restore --nologo` a réussi pour **869 tests sur 869**, sans test ignoré. Les blocs du guide reproduisent les trois sources compilées.
- **Suite proposée.** Un grand secteur change de main lorsqu’un pays détient toutes ses cases.

## Point de reprise du 25 novembre 2026 — Étape 2c.3 saisie, build Release et tests confirmés par le créateur

- **État réel.** L’itération 2c.3 figure dans le commit `d2db71f` sur `Combat_Refonte_Universel`. À la reprise de 2c.4, `git log -3 --oneline --decorate` place la branche locale et sa référence de suivi `origin/Combat_Refonte_Universel` sur ce commit. Il contient les quatre fichiers C# et l’entrée de `Journaux_Dev.md`.
- **Vérification après saisie.** Le créateur confirme la réussite du build Release et des tests sur son dépôt. Il n’a pas communiqué de décompte pour cette exécution. Les chiffres de la copie de préparation sont consignés ci-dessous.
- **Portée des blocs.** `CompanyDeployment.IsRouted` porte la déroute dans la bataille. Le scénario peut déclencher la déroute et le ralliement sur place. Hors transit, avec du personnel, une compagnie en déroute peut contester une case. Il faut au moins une compagnie apte de son pays pour la prendre. `TacticalSectorOccupationControl` s’initialise à la création de la géométrie provinciale et conserve le détenteur de chaque petit secteur entre les appels explicites à `ApplyOccupation()`. La passe lit la couverture de 2c.2 et la diplomatie. Le détenteur garde une case vide ou disputée. Il la garde aussi lorsqu’un de ses alliés l’occupe seul. Si plusieurs pays peuvent prendre une case sans détenteur ou ennemie, le plus petit identifiant les départage. Le contrôleur provincial reste indépendant.
- **Vérifications en copie.** Debian WSL, SDK 10.0.401, restauration depuis le cache local. `dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo` a réussi avec 0 avertissement et 0 erreur. `dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~TacticalSectorOccupationControlTests --nologo` a réussi pour **10 cas sur 10**. `dotnet test PrototypeWoF.slnx -c Release --no-build --no-restore --nologo` a réussi pour **860 tests sur 860**, sans test ignoré. Les quatre blocs livrés correspondent aux sources compilées. Ces résultats concernent la copie temporaire.
- **Suite proposée à l’époque.** L’encerclement des secteurs vides était décrit case par case. Le point de reprise 2c.4 ci-dessus consigne la décision ultérieure du créateur de traiter des poches entières.

## Point de reprise du 22 novembre 2026 — Champ de bataille, étapes 2c.1 et 2c.2

- **2c.1**, commit `50ff393` sur `Combat_Refonte_Universel`. `HexFrontCoverage.Measure` mesure la longueur horizontale du front dans les hexagones. Une case est couverte dès **20 m**. Une portion située sur une arête commune revient à la case de plus petit indice provincial.
- **2c.2**, commit `767deb7` sur `Combat_Refonte_Universel`. Sur la grille provinciale, `TacticalSectorPresenceIndex.GetCovering` renvoie les déploiements dont le front couvre le secteur. Chaque secteur couvert référence la même compagnie. Les cases hors du champ de bataille sont écartées. `GetAssigned` donne l'affectation principale, y compris quand le front y couvre moins de 20 m. Les champs construits à la main utilisent les enveloppes circulaires.
- **Vérifications.** Dans la copie temporaire de 2c.2 sous Debian WSL (SDK 10.0.401, Release), le build a réussi avec 0 erreur et 0 avertissement. Les 12 tests ciblés et les 850 tests de la solution ont réussi, sans test ignoré. Le créateur a ensuite confirmé que le build et les tests passent après saisie dans son dépôt. Les chiffres ci-dessus proviennent de la copie temporaire.
- **Suite discutée.** 2c.3 traite le contrôle des petits secteurs par occupation. Les compagnies en déroute ou en train de décrocher ne prennent pas de case. Entre alliés, le détenteur conserve la case.

## Point de reprise du 22 novembre 2026 — Champ de bataille, étape 2b

- Parties 1 à 3 de la préparation de 2b, selon les choix du 22 novembre (section « Choix du 22 novembre 2026 pour les étapes 2b et 2c » de `CONCEPTION_CHAMP_DE_BATAILLE.md`) : choix des paires au contact selon la portée de détection, puis mesure vers le front (option b) dans la détection et dans le tir. La couverture exacte des cases et le contrôle des grands secteurs forment l'étape 2c. Rien n'est raccordé aux engagements ni à `SimulationEngine.Tick()`.
- Comportements modifiés :
  - Dès que la géométrie est fournie (la détection), deux compagnies ennemies de secteurs distincts et non reliés forment une paire candidate (`WithinDetectionRange`) si leurs centres sont à moins de max(2,5 × portée visuelle, portée acoustique) plus la moitié de chaque front. Ces paires viennent après les paires d'un même secteur et des secteurs reliés, avant les contacts mobiles ; elles sont triées par secteur puis par ordre de déploiement. Les pistes des passages existants gardent leur numéro. Sur la grille, la détection n'est plus limitée aux cases voisines (200 m).
  - Détection : centre de la cible, puis extrémité gauche, puis extrémité droite de son front. Sur la grille, les extrémités sont au sol ; une extrémité hors du cadre est ignorée. Le premier point vu donne la localisation : sa position arrondie et son secteur (la case vue sur la grille ; sans grille, l'enveloppe au centre le plus proche parmi le secteur principal et ses voisins ; le secteur principal pour le centre). L'audition se mesure au point le plus proche, y compris un centre confondu, à 0 m (écart au plan de 2b, validé par le créateur).
  - Tir : autorisé si l'un des trois points passe la portée, l'arc et la vue ; sinon le refus est celui du centre. Un tir qui vise une extrémité vue touche environ deux fois moins qu'au centre (contrepartie acceptée de l'option b).
  - Deux compagnies au même point se voient et peuvent se tirer dessus par leurs extrémités ; avant 2b, aucune observation.
  - `TacticalContactEvaluator` reste topologique : il n'a pas de profil de détection.
- État Git : préparée dans une copie temporaire du dépôt au-dessus de `b00492c`, puis appliquée par l'utilisateur et commitée dans `966c2a0` sur `Combat_Refonte_Universel`.
- Validation dans la copie temporaire (Debian WSL, SDK 10.0.401, Release) : build complet à 0 erreur et 0 avertissement ; **837 tests réussis sur 837** (815 avant l'étape, 22 nouveaux). Un test existant adapté, avec accord : `NoObstacleFastPathMatchesReferenceSight`, cas des centres confondus (5e-11 m), où la cible est désormais localisée par ses extrémités ; le raccourci sans obstacle y reste comparé à l'évaluateur complet vers le centre. Aucune autre valeur attendue n'a changé. 35 mutations des nouvelles règles : au moins un test échoue pour chacune, sauf deux mutations équivalentes (refus d'un point à 0 m, déjà refusé par les évaluateurs de vue sous 1e-10 m ; marge de 1e-6 m de la sortie anticipée). Sur la branche après application, mêmes 14 fichiers octet pour octet : build complet à 0 erreur et 0 avertissement, **837 tests réussis sur 837**.
- Mesures : Release, sans profileur, exécutions séquentielles. Référence : `b00492c` extrait par `git archive`. Sorties console, non archivées.

  | Mesure | `b00492c` | Étape 2b |
  | --- | ---: | ---: |
  | Détection, `tactical 96 8 200 50` : médiane, 3 lancements alternés | 2,08 à 2,21 ms | 2,53 à 2,61 ms |
  | — allocations par passe | 359,4 Kio | 432,2 Kio |
  | Détection, `tactical 96 1 200 50` : médiane, 3 lancements alternés | 3,73 à 4,23 ms | 3,91 à 4,59 ms |
  | — allocations par passe | 2 829 Kio | 2 899 Kio |
  | Détection en boucle chaude, mêmes scénarios, 8 / 1 secteurs (sonde jetable, 2 lancements) | 0,50 / 4,43 ms | 0,63 à 0,66 / 4,72 à 4,96 ms |
  | Front dense, 960 compagnies : choix des paires (`terrain 20 3`) | — | 9,91 ms, 3 973 Kio |
  | — passe de détection complète | — | 14,80 ms, 3 252 Kio |

  - Benchmark tactique : compteurs identiques (3 168 et 9 216 candidats, 96 rapports par passe, 96 rapports remis à la division) ; aucune paire à portée ne s'ajoute, les secteurs non reliés étant à 3 600 m. En boucle chaude, le passage à portée coûte environ 110 µs (8 secteurs) et 190 µs (1 secteur), dont 16 µs de construction de l'index ; le reste de l'écart vient de la mesure vers le front. Les médianes du benchmark sont plus hautes et plus dispersées que celles de la boucle chaude.
  - Front dense : 4 colonnes de 120 rangées par camp, une case vide entre eux, fronts de 300 m, portée visuelle de 500 m, toutes compagnies immobiles. Aucune paire topologique ; 22 726 paires à portée, dont 3 123 (14 %) à moins de 500 m plus les demi-fronts ; 1 077 localisations. Un rayon propre à chaque paire (option c) en retirerait ici 86 %, moins si des compagnies tirent : reporté à l'étape 3 (voir les limites).
  - Ligne de vue du benchmark `terrain` : mêmes compteurs qu'à l'étape 2a (143 et 56 en plaine, 73 et 126 en collines).
- Limites : un seul rayon de sélection pour toutes les paires, celui d'une cible qui tire sans dissimulation ; sur le front dense immobile, 86 % des paires retenues sont donc au-delà de la portée visuelle simple, et le choix des paires prend 9,91 ms sur une passe de détection de 14,80 ms. Un rayon propre à chaque paire, selon les signatures (option c), est reporté à l'étape 3 par le créateur, pour être jugé sur des batailles réelles ; il demanderait au choix des paires de lire les signatures. Par ailleurs, une compagnie vue par une extrémité est signalée dans la case de cette extrémité, et son bataillon la voit là ; l'index des paires est reconstruit à chaque passe de détection ; une compagnie en transit n'entre que par les contacts mobiles ; Windows et la CI non vérifiés.
- Suite, sur demande : étape 2c (couverture exacte des cases, contrôle des grands secteurs). Option c à l'étape 3.
- Détail : `Journaux_Dev.md`, entrée « Champ de bataille, étape 2b ».

## Point de reprise du 22 novembre 2026 — Champ de bataille, étape 2a

- Parties A, B et D de l'étape 2 de `CONCEPTION_CHAMP_DE_BATAILLE.md`, selon les choix du 22 novembre : liaisons indexées par secteur (index commun), ligne de vue par la grille (sol interpolé, bois 15 m, bâtiments 8 m, pas de 25 m, couvert des cases extrêmes ignoré), positions continues au sol (point d'arrivée facultatif, recul jusqu'au bord du dernier secteur atteint, changement de secteur aux points de passage). L'emprise dans la détection et le tir (option b) et le contrôle des grands secteurs (bascule à 60 %, retour sous 40 %, appel explicite) forment l'étape 2b. Rien n'est raccordé aux engagements ni à `SimulationEngine.Tick()`.
- « Structures du lot 4 » : le document de l'audit n'est pas dans le dépôt. Elles ont été comprises comme l'index des liaisons par secteur et l'index de présence creux ; `TacticalCompanyFootprint` n'est pas modifié.
- Comportements modifiés : sur une grille, toute position est à l'altitude du sol interpolé, y compris le centre d'une case (le correctif de l'étape 1 utilisait l'altitude entière du secteur) ; un mouvement annulé ne ramène plus la compagnie au centre de son secteur. Sans grille, un champ de bataille construit à la main garde l'altitude déclarée de ses secteurs. L'ordre de visite des voisins, des candidats au contact et des itinéraires est inchangé.
- État Git : préparée dans une copie temporaire du dépôt, puis appliquée par l'utilisateur sur `Combat_Refonte_Universel` et commitée dans `b00492c` (« Voisinage indexé, relief integre dans la ligne de vue des unites »), au-dessus de `5b87335`.
- Validation dans la copie temporaire (Debian WSL, SDK 10.0.401, Release) : build complet à 0 erreur et 0 avertissement ; **815 tests réussis sur 815** (787 avant l'étape, 28 nouveaux). Six appels de `RelocateCompany` migrés dans `TacticalReactionExecutionTests` et deux tests de l'étape 1 adaptés dans `TacticalBattlefieldBuilderTests` (altitude du centre, placement décalé au sol), sans changement des valeurs attendues des autres tests. Chaque fonction nouvelle a été retirée une fois : au moins un test échoue à chaque fois. Sur la branche après application, mêmes 24 fichiers octet pour octet : build complet à 0 erreur et 0 avertissement, **815 tests réussis sur 815**.
- Mesures : benchmark `terrain`, Release, 20 répétitions après 3 d'échauffement, sans profileur, exécutions séquentielles, graine `20261122`. Référence : `5b87335` extrait par `git archive`, avec les seules mesures de province entière et d'itinéraire ajoutées au benchmark. Sorties console, non archivées.

  | Mesure | `5b87335` | Étape 2a |
  | --- | ---: | ---: |
  | Champ de 2 035 cases, 5 916 liaisons : médiane | 15,95 ms | 2,39 ms |
  | — allocations | 1 159 Kio | 1 489 Kio |
  | Province entière, 18 000 cases, 53 375 liaisons : médiane | 1 454,89 ms | 37,74 ms |
  | — allocations | 10 233 Kio | 13 601 Kio |
  | Itinéraire d'un bord à l'autre, 124 liaisons : médiane | 13 803,25 ms | 6,95 ms |
  | — allocations | 11 403 Kio | 2 452 Kio |
  | Altitude du sol, 200 000 points : médiane | — | 8,24 ms, 0 octet alloué |
  | Ligne de vue, 200 paires à 1 500 m au plus : médiane en plaine / en collines | — | 0,76 ms / 0,47 ms |

  - Génération des provinces : compteurs fonctionnels identiques entre les deux versions pour les sept types ; temps du même ordre (la première mesure, en plaine, varie de 16 à 50 ms d'une répétition à l'autre).
  - Ligne de vue : en plaine, 143 paires dégagées et 56 masquées par le relief ou le couvert ; en collines, 73 et 126. Une paire dans la même case reste `Unknown`, comme avant. Le benchmark ne sépare pas le sol et le couvert.
  - Les listes par secteur ajoutent environ 30 % d'allocations à la construction. L'itinéraire a la même longueur dans les deux versions (124 liaisons, 24 800 m ; la suite des secteurs n'a pas été comparée) ; avant l'index, chaque secteur visité parcourait les 53 375 liaisons.
- Limites : les points de contact prédits du combat mobile gardent une altitude interpolée en ligne droite (seule leur distance horizontale est utilisée ; les positions appliquées sont au sol) ; une case boisée masque sur tout son hexagone ; un sommet étroit peut être manqué de quelques mètres entre deux échantillons ; Windows et la CI non vérifiés.
- Suite, sur demande : étape 2b (emprise dans la détection et le tir, contrôle des grands secteurs). Lot 2 de l'audit inchangé.
- Détail : `Journaux_Dev.md`, entrée « Champ de bataille, étape 2a ».

### Code remplacé à retirer

| Code | Remplacé par | Retrait prévu |
| --- | --- | --- |
| `TacticalImpactResolver.NextUniform`, devenu un simple relais | `Core/DeterministicRandom.NextUniform` | Lot 2 : ses appelants passent directement par `DeterministicRandom` |

### Composants sans appelant, conservés en attente d'intégration

| Composant | Intégration prévue |
| --- | --- |
| `TacticalSectorPresenceIndex` (creux depuis l'étape 2a) | La couverture exacte des cases est disponible depuis 2c.2. Son utilisation pour le contrôle commence à l'étape 2c.3. |
| `HierarchicalEquipmentLossApplier` | Pertes d'équipement : radios, puis artillerie |
| `ReinforcementTransferService` | Remplacements et logistique |
| `TacticalBattleReportFormatter` | Observation et diagnostic des batailles |
| `ProvinceTerrainGenerator`, `GrandSectorPartition`, `TacticalBattlefieldBuilder`, et depuis l'étape 2a `TacticalTerrainSurface` par `DefineGeometry` (appelés seulement par les tests et le benchmark) | Étape 3 de la conception : champ de bataille de chaque engagement |

## Point de reprise du 22 novembre 2026 — Champ de bataille, étape 1

- Étape 1 de `CONCEPTION_CHAMP_DE_BATAILLE.md` implémentée : grille hexagonale d'une province générée de façon déterministe (`World/Terrain/`), découpage en grands secteurs, et `TacticalBattlefieldBuilder`, qui en tire un champ de bataille avec sa géométrie, utilisable par le moteur actuel. Aucune règle militaire modifiée ; rien n'est raccordé aux engagements ni à `SimulationEngine.Tick()`.
- Le générateur aléatoire SplitMix64 est désormais dans `Core/DeterministicRandom`, avec un hachage enchaîné pour le bruit. `TacticalImpactResolver.NextUniform` y délègue, avec une suite identique.
- État Git : branche `Combat_Refonte_Universel`. L'étape est commitée dans `5b87335` (« Ajout de la grille provinciale et du constructeur tactique »), au-dessus de `09ebe99`.
- Validation Release sur la branche (Debian WSL, SDK 10.0.401) : build complet à 0 erreur et 0 avertissement ; **787 tests réussis sur 787** (730 avant l'étape, 44 tests de l'étape, 13 tests de ses correctifs). Aucune valeur attendue d'un test existant n'a été modifiée.
- Détail : `Journaux_Dev.md`, entrée « Champ de bataille, étape 1 », avec sa section « Correctifs Post build et tests » (validation des profils, altitude du centre d'une case, `DefineGeometry` sans écriture partielle).
- Mesures : benchmark `terrain` de `WoF.Benchmarks`, Release, 20 répétitions après 3 d'échauffement, sans profileur, exécution séquentielle. Elles ont été faites dans une copie temporaire du dépôt, dont les 27 fichiers de l'étape sont identiques octet pour octet à ceux de la branche. Sortie console, non archivée.
  - Génération d'une province entière : médianes de 12 à 28 ms selon le type, la graine et la passe ; 3 711 à 8 706 Kio alloués par génération (octets ÷ 1 024, tels qu'affichés par le benchmark), surtout par les tableaux de l'A*.
  - Construction de 2 035 cases (55 grands secteurs, 5 916 liaisons) : 15,8 à 16,3 ms en médiane sur quatre passes, maximum de 33 à 35 ms, et une fois 129 ms ; 1 159 Kio alloués. L'index de liaisons de `TacticalBattlefield` n'a donc pas été ajouté.
  - Avec 5 répétitions après 1 seul échauffement, la construction mesurait 50 à 137 ms en médiane : ce protocole court n'est pas représentatif.
  - Les compteurs fonctionnels (proportions, localités, rivières, ponts, routes, points de passage, grands secteurs) sont identiques avant et après les correctifs, pour les graines `20261122` et `1`.
- Limites : relief discontinu d'une province à l'autre ; points de passage coïncidant en position relative le long de la frontière, pas en mètres ; une localité sans site disponible n'est pas placée, sans signalement ; `Connect` reste quadratique, donc pas de province entière avant l'étape 2 (limite levée par l'étape 2a). Windows et la CI n'ont pas été vérifiés pour cette étape.
- Suite, sur demande : étape 2 de la conception (voisins et itinéraires par indice, ligne de vue par la grille, emprise branchée, positions continues, contrôle). Lot 2 de l'audit : déplacer `SampleBinomial` vers `Core` et faire appeler `DeterministicRandom` directement. Le lot 4 branchera l'emprise des compagnies.

## Point de reprise du 22 novembre 2026 — Lot qualité 1

- Lot 1 de l'audit qualité (« Retirer le code remplacé ») appliqué sur `14a7140`, sans changement de règle militaire. Les valeurs attendues de `TacticalHourlyCombatOrchestratorTests` sont inchangées.
- Validation Release : build à 0 erreur et 0 avertissement ; **730 tests réussis sur 730**. Point de départ remesuré avant le lot : 756 sur 756.
- Retirés : évaluateurs d'impact « disque gaussien », résolution d'impacts par salve, `TacticalPerceptionSystem`, `TacticalIntelligenceRelay` et `TacticalCommunicationDelays`. Le détail figure dans `Journaux_Dev.md`, entrée « Lot qualité 1 ».
- Suite de l'audit : le lot 2 déplacera `SampleBinomial` et `NextUniform` vers une classe neutre de tirages. Le lot 4 branchera l'emprise des compagnies.
- Après le lot 1, aucun mécanisme remplacé connu ne restait en place. Les listes à jour du code à retirer et des composants sans appelant figurent dans le point de reprise le plus récent, en tête de ce document.

## Point de reprise du 20 novembre 2026 — C2.4d.9n.1

### Acquis et état de validation

- Branche : `feature/c2-1-tactical-battle-core`. Commit de référence : `14a7140` (`14a7140500fe1bea4032c09fefc0b56394315b45`). La branche et le HEAD ont été vérifiés dans le dépôt lors de cette passation ; aucun changement suivi n'était présent avant les modifications documentaires.
- **Dernier état validé communiqué par l'utilisateur : C2.4d.9n.1, 756 tests Release réussis, 0 erreur, 0 avertissement.** Ce bilan est le repère de reprise ; build et tests n'ont pas été relancés pour cette tâche documentaire. Les audits antérieurs à 755/756 décrivent un état intermédiaire.
- Le correctif du scénario de test est bien présent : `CreateScenario(..., double riskThreshold = 30)` transmet `riskThreshold` au profil défensif. Le test avec seuil zéro n'utilise donc plus un seuil de 30 en dur.
- Les points de reprise précédents sont conservés ci-dessous comme historique. Leurs validations, limites et « prochaines étapes » sont datées ; elles ne remplacent pas ce point courant.

### Ce que Claude doit comprendre : 9m à 9n.1

- **Publication par bataillon (9m / 9m.1).** L'enregistrement est facultatif, avant la première heure tactique achevée, avec un bataillon réel et un périmètre explicite de secteurs copié à l'enregistrement. Une situation datée est publiée après la résolution de l'heure, notamment pertes, cohésion et réactions, puis avant l'approbation automatique des renforts existants. La capture réutilise le diagnostic 9l : état des forces amies et seuls renseignements connus des observateurs du bataillon. Aucun renseignement adverse omniscient de 9e/9g n'entre dans cette chaîne.
- **Échecs isolés.** Une exception ordinaire de capture ou un rapport refusé produit un `Failure` pour le bataillon concerné. Les autres bataillons peuvent publier et le tick peut continuer ; cela ne rend pas l'ensemble du tick transactionnel et les exceptions fatales restent exclues.
- **Lecture par clé (9m.2).** Une clé opaque identifie l'enregistrement par identité de référence dans son orchestrateur ; `BattalionId` et les noms ne sont pas des identifiants globaux. Le `TacticalCommandSituationReader` lié à cette clé ne donne accès qu'à son résultat, pour l'heure courante publiée et une bataille active. Clé étrangère ou inconnue : refus ; publication absente, ancienne, future ou bataille terminée : pas de rapport disponible ; capture échouée : résultat avec `Failure`. La phase globale reste réservée au diagnostic interne privilégié.
- **Rétention.** L'orchestrateur ne garde que la dernière phase, sans historique persistant. Un rapport déjà obtenu reste une photographie stable après un changement de déploiement, y compris l'approbation automatique existante ; son ancienne heure ne reste pas lisible via le lecteur lorsque la phase suivante l'a remplacée. La clé n'existe qu'en mémoire.
- **Politique 9n consultative.** Elle reçoit seulement le lecteur lié, pas l'orchestrateur ni les objets militaires vivants. Elle compare les secteurs affaiblis par domination partielle sur trois critères : gravité défensive (`Uncovered` = `UnableToHold` > `AtRisk`), qualité du renseignement actuel/historique et priorité de mission. `Capable` est exclu. Un secteur domine s'il n'est inférieur sur aucun critère et est supérieur sur au moins un ; aucun score pondéré ni départage arbitraire par identifiant n'est ajouté.
- **Recommander ou différer.** Un seul secteur maximal avec au moins un contact actuel, localisé ou suspecté, permet `Recommended`. Plusieurs maximaux donnent `DeferredAmbiguous` ; l'historique seul donne `DeferredNoCurrentContact`. L'absence de secteur faible, de publication ou une capture échouée/incohérente a un résultat explicite. Les compteurs représentent des rapports, jamais des effectifs ennemis. **9n recommande un secteur ; sa traduction en intention puis en ordre militaire reste à concevoir.** Elle ne choisit pas de réserve, ne vérifie pas la faisabilité et ne lance aucun mouvement.
- **Validation avant publication (9n.1).** `PublishCommandSituations()` appelle réellement `ValidateAndFreezeCommandSituation()` dans son `try` et publie sa valeur de retour. Contrôles : métadonnées, heure, `DeploymentRevision`, périmètre exhaustif dans l'ordre enregistré, absence de secteurs étrangers/manquants/supplémentaires/dupliqués/permutés, compteurs et effectifs non négatifs, disponibilité bornée par l'effectif autorisé, readiness finie dans [0, 100], statuts défensifs compatibles avec les seuils du profil et au plus un secteur prioritaire. Chaque ligne est copiée et la collection est figée ; muter le tableau de capture ne change plus la publication ni la recommandation.
- **Cas limites corrigés.** `AtRisk` avec readiness nulle reste valide si `RiskThreshold = 0` et du personnel est disponible ; sans personnel disponible, une readiness positive est refusée. Les défauts interceptés à la publication deviennent des `Failure`, donc `DeferredCaptureFailure` pour la politique, notamment le cas des compteurs négatifs.

### Limites et incertitudes de source à conserver

- La validation structurelle et la clé ne prouvent pas la provenance d'une capture artificiellement injectée : un rapport adverse fabriqué avec les mêmes métadonnées, heure, révision et périmètre peut encore être accepté. Les décisions futures doivent s'appuyer sur le chemin normal de perception/publication ; le point d'injection interne sert aux tests.
- La readiness est contrôlée par intervalle et seuil de statut, mais sa cohérence physique avec le ratio personnel disponible/autorisé n'est pas bornée. L'audit rapporté dans la conversation a accepté 80 de readiness pour 20 personnes disponibles sur 100 autorisées. La borne proposée `readiness <= 100 * disponible / autorisé` (si autorisé > 0) et la garantie de provenance restent des durcissements à concevoir avant des ordres exécutables ; leur implémentation n'est pas acquise.
- Les deux documents réellement examinés sont les fichiers locaux du dépôt. Aucune pièce jointe exploitable n'est exposée dans ce chat ; leur identité avec les anciennes pièces jointes ne peut donc pas être certifiée. La conversation « Reprise du projet WoF » (`6ad92833-6aa8-83eb-86f1-461f68224959`) a été relue via l'accès disponible : il ne restitue pas les images et une réponse ancienne est tronquée, sans curseur vers davantage d'historique.
- Les sources et les passages pertinents de `Journaux_Dev.md` corroborent les mécanismes décrits. Le bilan final de 756 tests provient de la consigne de passation de l'utilisateur ; aucun nouveau journal d'exécution final, statut CI ni benchmark n'a été vérifié ici. Les listes « Validation prévue » du journal ne prouvent pas une exécution.
- Les deux fichiers de passation sont toujours ignorés par Git (`.gitignore`, lignes 26–27) : les transmettre séparément à Claude. Aucun code ni journal de développement n'est modifié par cette tâche, aucun commit n'est créé.

### Reprise C2.4d.9o — proposition, à faire valider avant développement

**Objectif envisagé dans la conversation :** traduire une recommandation 9n en intention de renforcement, vérifier la disponibilité des réserves et la cohérence des demandes, **sans exécuter encore les mouvements**. Cette orientation est une proposition de l'échange précédent ; aucun contrat détaillé ni accord d'implémentation de 9o n'a été retrouvé. Aucun pont de production entre 9n et une demande de renforcement n'a été trouvé dans les sources examinées.

**Périmètre proposé :** partir exclusivement d'une publication valide du bon bataillon et de l'heure attendue, traiter une recommandation `Recommended`, puis produire une intention ou un refus/report explicable selon les réserves et le contrat de demande retenu. Préserver les renseignements propres au bataillon, le déterminisme et l'absence d'effet sur le combat, les ressources, la cohésion et les déploiements.

**Frontière avec l'existant :** 9h/9i possèdent déjà des demandes, une approbation et des mouvements réels, indépendamment de 9n. `TacticalBattalionReinforcementCommandSystem.TryApprove()` appelle `Decide(...Approve...)`, crée un mouvement en attente et démarre le transit. Il ne peut donc pas servir de simple contrôle sans effet pour 9o. Étudier ses règles de disponibilité sans raccorder automatiquement l'intention à cette approbation.

**Fichiers à lire en priorité** (chemins depuis la racine du dépôt) :

- `AGENTS.md`, ce point courant et `Journaux_Dev.md` : 9h/9h.1, 9i/9i.1, 9m/9m.1/9m.2, 9n et ses correctifs 9n.1.
- `src/WoF.Simulation/Military/Combat/TacticalHourlyCombatOrchestrator.cs` : enregistrement, validation/publication, lecteur, ordre des phases et approbation 9i.
- Dans `src/WoF.Simulation/Military/Combat/Tactical/` : `TacticalBattalionCommandSituationSystem.cs`, `TacticalCommandSituationAccess.cs`, `TacticalCommandSituationReader.cs`, `TacticalCommandSituationPhaseResult.cs` et `TacticalBattalionSectorArbitrationPolicy.cs` : contrats de situation, lecture et recommandation.
- Dans ce même dossier : `TacticalBattalionAssessmentSystem.cs` et `TacticalBattalionAssessmentProfile.cs` pour les seuils/readiness ; `TacticalBattalionIntelligenceSystem.cs` et `TacticalBattalionSectorKnowledgeSystem.cs` pour la connaissance autorisée.
- Dans ce même dossier : `TacticalBattalionReaction.cs`, `TacticalBattalionReactionState.cs`, `TacticalBattalionReinforcementCommandSystem.cs` et `TacticalReactionExecutionState.cs` : identité et cycle des demandes, réserves et frontière des mutations.
- `tests/WoF.Simulation.Tests/Combat/Tactical/TacticalReactionExecutionTests.cs` : scénarios et régressions de publication, arbitrage et renforcement existant.

**Premiers tests 9o proposés, à adapter au contrat approuvé ; ils ne sont ni ajoutés ni exécutés :**

1. Une recommandation valide produit une intention associée au bon bataillon, au bon secteur et à l'heure attendue.
2. Aucune intention en cas de décision différée, de publication absente/échouée/périmée, de clé étrangère ou de bataille clôturée.
3. Réserve étrangère, hors bataille, sans personnel, déjà en transit ou déjà engagée dans un mouvement : refus/report motivé selon les critères retenus.
4. Demande étrangère, ancienne, rejouée ou incompatible avec le secteur recommandé : comportement explicite ; répétition d'une évaluation sans double engagement d'une réserve.
5. Même état et mêmes entrées : même résultat, y compris avec plusieurs réserves ; aucun renseignement adverse inconnu du bataillon ne modifie la décision.
6. Aucun mouvement créé ni transit démarré ; positions, ressources, pertes, cohésion, état défensif et rapports publiés inchangés.
7. Conserver les régressions 9m–9m.2 (15 tests présents), 9n (9), 9n.1 (6) et 9i/9i.1 (6), puis valider en Release : build à 0 erreur/0 avertissement et suite complète. Les nombres décrivent les tests existants, pas le total futur après ajout de 9o.

**Décisions à obtenir avant l'implémentation :**

- Format de l'intention, identité et durée de validité ; lien obligatoire ou non avec une demande de réaction existante ; règles contre le rejeu et les doubles demandes.
- Vérifier seulement l'existence d'une réserve admissible ou sélectionner une compagnie précise ; critères de choix entre plusieurs réserves et éventuelle réservation, sans démarrer le transit.
- Inclure ou non connectivité, itinéraire et délai dans 9o ; les coûts de déplacement et l'exécution ne sont pas couverts par la recommandation 9n.
- Traiter la borne physique de readiness et la garantie de provenance dans 9o ou dans un correctif préalable ; préciser leurs tests avant tout futur raccordement à des ordres exécutables.

Première action de Claude : vérifier l'état Git et effectuer un audit en lecture seule des contrats ci-dessus, puis soumettre le contrat 9o et les tests proposés à l'utilisateur. Cette passation n'autorise pas le lancement du développement.

## Point de reprise du 18 novembre 2026

- C2.4d.9a est intégrée dans le commit local `c00c699`. C2.4d.9b.1 fait porter la cohésion persistante par `Company`. Les contextes tactiques relisent la même compagnie et `LastCohesionPhase` publie le bilan horaire.
- Build Release sans avertissement, 606 tests réussis et bilan fonctionnel identique à 9a sur le benchmark full 500 dense, y compris les 500 lignes de cohésion du tick détaillé. Les exports et le rapport sont dans `benchmark-results/tactical-mobile/c2-4d-9b-1/`.
- C2.4d.9b.2 est validée par un test d'intégration du vrai moteur. Le premier engagement est clôturé après rupture française, un second est créé avec un nouvel identifiant et la même Company allemande est redéployée. Cohésion, effectifs et ancien rapport sont conservés. La suppression et les rapports du nouveau contexte repartent de leur état initial.
- Build Release du dépôt sans avertissement, 607 tests réussis le 18 novembre 2026. Seul le fichier de tests de l'orchestrateur change pour 9b.2. Les sources du moteur correspondent au commit local 9b.1 `a4d52b1`.

## Point de reprise du 17 novembre 2026

- Le bloc OPT-C2.4d.8d.5b est clôturé sur 5b.8. Le parcours fusionné, les prédictions limitées à la première passe et l'arrêt des passes sans segment mobile sont conservés. Les expériences de précalcul, de tri `Array.Sort` et de listes séparées sont écartées.
- Build Release sans avertissement, 597 tests réussis et 60 mesures valides en dense. Les compteurs, les premiers contacts et les résultats militaires correspondent à 5b.8. Le protocole et les résultats de clôture sont consignés dans le [README](../../README.md).

## Repère historique du 14 novembre 2026 — Factory et runner de benchmark

- Le runner `tactical-mobile` mesure soit le détecteur seul sur des trajectoires identiques, soit un tick complet avec une bataille reconstruite avant chaque mesure. Il exporte les échantillons, les statistiques, la charge réelle et le contexte Git dans `benchmark-results/tactical-mobile/`.
- Validation des sources locales sur `6ca7491` avec modifications en cours. Build Release sans avertissement et 551 tests réussis, dont 16 cas de la factory et 18 du runner.
- Essais Release du 14 novembre à 100 compagnies, 60 % de mobilité demandée, densité `sparse`, 20 mesures et 5 échauffements, graine 12345. Détecteur : 60 compagnies mobiles, médiane 0,159 ms, p95 0,217 ms. Tick complet : 26 mouvements actifs, 74 contacts confirmés et 100 salves mobiles par tick, médiane 2,701 ms, p95 2,971 ms. Les exports JSON et CSV concordent et les 20 mesures de chaque mode sont valides.
- Prochaine étape : chronométrer le coût des phases du tick. La validation du runner couvre les deux essais à 100 compagnies.

## Point de reprise du 14 novembre 2026

- C2.4d.8c, état local sur la branche `feature/c2-1-tactical-battle-core`, au-dessus de `6ca7491`. Le combat mobile est optionnel et requiert les mouvements simultanés.
- Les compagnies avancent jusqu'au premier contact. Les trajectoires sont recalculées après un arrêt. Seuls les contacts physiquement atteints alimentent la détection et la chaîne de combat commune.
- Le bilan mobile compte les contacts confirmés, les ordres et les salves exécutées. Les effectifs, la consommation de munitions et les pertes restent dans les systèmes existants. En transit, un tireur choisit le contact confirmé le plus tôt parmi les pistes localisées qui permettent une salve. À temps égal, il conserve l'ordre des pistes.
- Build Release réussi sans avertissement. Suite complète de 517 tests réussie. Les tests vérifient aussi la conservation des pertes entre compagnie, bataillon et division et le filtrage de 128 déploiements éloignés.
- Les mesures de temps séparant préparation des mouvements et phases de combat, sur scénarios dispersés ou concentrés à 100, 500, 1 000 et 3 000 compagnies, relèvent de la campagne C2.4d.8d. Le test des compteurs valide le filtrage sur son scénario.

## Point de reprise historique du 11 novembre 2026

- Branche `feature/c2-1-tactical-battle-core`. Le commit de référence `e71d339` contient la grille des contacts en transit de C2.4d.8a. C2.4d.8b est intégrée dans les sources locales.
- `TacticalReactionExecutionState.AdvanceHour()` prépare les trajectoires sur l'état initial de l'heure, résout les rencontres jusqu'à stabilisation, puis applique les mouvements autorisés. Le rapport expose les rencontres prédites, les suspensions et les compteurs du résolveur.
- Le mode simultané s'active par scénario avec `useSimultaneousContacts: true` et un rayon de contact positif. Le mode séquentiel reste le réglage par défaut.
- Validation locale avec `dotnet build PrototypeWoF.slnx -c Release --no-restore --nologo` et `dotnet test PrototypeWoF.slnx -c Release --no-build --no-restore --nologo`. Build sans avertissement ni erreur et 485 tests réussis. Les performances du nouveau mode restent à mesurer.

## Point de reprise historique du 22 octobre 2026

- Branche observée : `feature/c2-1-tactical-battle-core`.
- Dernier commit applicatif observé : `6bd7da4` — « Simulation des morts et blesses apres les tirs au niveau tactique » (C2.4c.5).
- Depuis C2.4a, le dépôt a avancé : munitions, phases de tir, emprise des compagnies, probabilités/protections, impacts, contacts avec les combattants et calcul des conséquences humaines.
- **Application des pertes humaines en cours localement** : modifications préexistantes de `TacticalDirectFireSystem.cs` et nouveau `TacticalPersonnelCasualtyApplier.cs`, non commitées au moment de cette mise à jour.
- Les nouveaux tests d'application ont été réunis avec les tests de calcul dans `TacticalPersonnelEffectsTests.cs`, classe `TacticalPersonnelEffectTests` : **15 tests existants + 9 nouveaux = 24**, tous conservés. Le fichier supplémentaire au nom singulier a été supprimé après transfert de son contenu ; il n'est pas nécessaire de le recréer.
- Validation locale du 22 octobre : compilation du projet de tests en Release réussie, **24 tests ciblés et 385 tests de la suite complète réussis**, sans échec ni test ignoré. Aucun changement de logique des tests ni du moteur par l'assistant lors de ce regroupement. Cette validation porte sur les sources locales, pas sur le seul commit `6bd7da4`.
- Aucun benchmark, lancement Avalonia, build complet du client ni statut CI vérifié lors du regroupement. Aucun commit/push créé. Reprendre à partir de la prochaine demande explicite de l'utilisateur, sans lancer automatiquement une nouvelle itération.

Lors d'une nouvelle session : lire ce document et `AGENTS.md`, vérifier `git status --short` et `git log -5 --oneline`, puis les sources pertinentes. Si le dépôt a avancé, corriger la synthèse avant de s'appuyer sur son ancien état.

## Intention du projet

WoF est un prototype de jeu de simulation militaire avancée. La progression se fait par petites itérations : introduire une mécanique, protéger ses invariants par des tests, l'observer dans une démonstration si nécessaire, puis mesurer avant d'optimiser.

L'utilisateur souhaite comprendre les choix et les modifications, pas seulement recevoir du code. Les échanges ont jusqu'ici souvent utilisé ChatGPT pour proposer les itérations et Codex pour les vérifier, les diagnostiquer et exécuter les tests/benchmarks. Codex peut également implémenter les prochaines demandes directement dans le dépôt. Le code actuel reste la référence : une ancienne proposition GPT ne prouve pas qu'elle a été appliquée.

## Architecture actuelle

| Projet / zone | Rôle |
| --- | --- |
| `src/WoF.Simulation/` | Bibliothèque du moteur : temps, provinces, infrastructures, diplomatie, logistique, mouvements et combat. |
| `Military/Organization/` et `Military/Composition/` dans le moteur | Hiérarchie division/bataillon/compagnie et ressources physiques. |
| `Military/Combat/EngagementSystem.cs` dans le moteur | Engagements opérationnels, résolution divisionnaire et gestion des engagements actifs/historiques. |
| `Military/Combat/Tactical/` dans le moteur | Modèle tactique expérimental réutilisant les engagements, compagnies et ressources existants. |
| `src/WoF.Client/` | Client Avalonia, carte prototype et outils d'inspection tactique. |
| `src/WoF.Client/Prototype/` | Scénarios de démonstration et laboratoire de renseignements tactiques. |
| `src/WoF.Prototype/` | Client console. |
| `src/WoF.Benchmarks/` | Benchmarks opérationnels, historiques et tactiques, indépendants d'Avalonia. |
| `tests/WoF.Simulation.Tests/` | Suite xUnit, dont `Combat/Tactical/` pour les nouvelles mécaniques tactiques. |

### Frontière importante entre opérationnel et tactique

`SimulationEngine.Tick()` fait avancer le temps d'une heure et orchestre notamment engagements, mouvements, rencontres, arrivées, contrôle territorial, retraites, ravitaillement et récupération d'organisation.

`SimulationEngine.Tick()` exécute le combat tactique pour les engagements dont l'orchestrateur tactique a été explicitement enregistré. Les scénarios choisissent les profils optionnels de suppression, de cohésion, d'évaluation, de réaction et de mouvement.

En mode Hierarchical, les ressources physiques sont dans `CompanyComposition` et agrégées vers les bataillons/divisions. Le mode Legacy reste compatible avec `DivisionComposition`. L'activation hiérarchique vérifie la cohérence des stocks ; ne pas supprimer cette garde pour contourner un scénario de test mal initialisé.

## Chemin parcouru

Le détail historique est dans [Journaux_Dev.md](../../Journaux_Dev.md). Ses rubriques « Suite » et « Limites » décrivent la situation à l'époque de chaque entrée : elles ne sont pas toutes des contraintes actuelles.

1. **Fondations opérationnelles** : temps de simulation, déplacements, réseau de provinces, logistique, capacités d'infrastructure, terrain et pathfinding ; puis pays, contrôle territorial et diplomatie.
2. **Combat divisionnaire** : engagements de province ou sur liaison, organisation, résolution simultanée, retraites, récupération, ressources physiques, pertes humaines/blindées et historique des batailles.
3. **Itérations A et B** : hiérarchie Division → Battalion → Company, ressources propres aux compagnies, lectures unifiées, répartition des pertes/renforts et activation contrôlée du mode Hierarchical sans double comptage.
4. **C1 à C1.2d** : benchmarks de charge, instrumentation Git/états militaires/EventSource, agrégations par pays, réduction des allocations des répartiteurs de pertes, puis indexation des engagements actifs par province et liaison.
5. **C2.1** : champ de bataille local, secteurs, déploiements des vraies compagnies, commandement automatisé, décisions inspectables et première visualisation Avalonia.
6. **C2.2** : contacts candidats, positions/orientation, obstacles et lignes de vue ; perception propre à chaque observateur, mémoire des pistes et niveaux `Suspected`, `Located`, `Identified` ; signatures visuelles/acoustiques ; transmissions hiérarchiques, routage et dépendance aux radios/opérateurs physiques.
7. **C2.3a** : laboratoire Avalonia permettant d'observer ces mécaniques et les ruptures/rétablissements de communication. Démonstration de diagnostic, pas interface définitive ni simulation complète des tirs.
8. **C2.3b / C2.3c** : références de performance et profilage CPU/allocations. Les validations répétées d'appartenance apparaissent comme un coût important ; les résultats temporaires de perception/géométrie restent coûteux en allocations.
9. **C2.3c.1** : réutilisation de l'index existant Company → CompanyDeployment pour remplacer des recherches linéaires, en conservant identité de référence et validation avant mutation. Modifications documentées dans les commits `3a49c04` et `e70bba5` ; le second comprend la mise en œuvre mesurée.
10. **C2.4a** : première décision pure d'autorisation des tirs directs, commit `7fb0da6`.
11. **Après C2.4a, jusqu'à C2.4c.5** : munitions (`74c52d6`), phases de tir (`463d8c2`), emprise tactique (`617226f`), probabilités d'impact (`bbd166d`), protections (`9d9cde5`), impacts (`8a83b81`), contacts avec les combattants (`26df117`) et conséquences humaines (`6bd7da4`). L'application effective des pertes aux stocks humains est l'étape locale suivante, couverte par les tests regroupés le 22 octobre.

## Repère historique : périmètre de C2.4a

Cette section décrit les fondations de C2.4a, pas l'ensemble des fonctionnalités ajoutées depuis. Pour le point courant, voir « Point de reprise » et le journal des étapes C2.4 suivantes.

Sources principales :

- [TacticalDirectFireEvaluator.cs](../../src/WoF.Simulation/Military/Combat/Tactical/TacticalDirectFireEvaluator.cs) : profil provisoire portée/arc, statuts de refus et décision `CanFire`.
- [TacticalPerceptionState.cs](../../src/WoF.Simulation/Military/Combat/Tactical/TacticalPerceptionState.cs) : `HasCurrentLocalization()`, interrogation interne de la connaissance actuelle d'un observateur.
- [TacticalDirectFireTests.cs](../../tests/WoF.Simulation.Tests/Combat/Tactical/TacticalDirectFireTests.cs) : huit méthodes `[Fact]` présentes dans le code ; ce comptage n'est pas une preuve d'exécution réussie.

L'évaluateur vérifie notamment bataille/appartenance, ennemis, première ligne, personnel, équipement d'infanterie, localisation actuelle par le tireur, positions, portée, orientation et ligne de vue. Le résultat n'expose pas la référence réelle de la cible dans un rapport public et ne modifie pas l'état militaire.

**Non implémenté par cette étape** : événement de tir effectif, consommation de munitions, projectile, cadence/rechargement, impacts, dégâts/pertes, tir indirect, suppression et commande joueur de tir. C2.4b est envisagée pour les événements de tir, l'affectation d'armes et les munitions avant la résolution reproductible des impacts ; préciser son périmètre avec l'utilisateur avant de coder.

## Dernières validations et performances connues

### Validation locale du regroupement : 22 octobre 2026

Commandes réellement exécutées sous Debian WSL, avec les modifications locales d'application des pertes humaines :

```bash
dotnet build tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-restore
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~TacticalPersonnelEffectTests
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --no-restore
```

Résultats : compilation réussie, 0 avertissement/erreur ; tests ciblés **24/24** ; suite complète **385/385**, sans échec ni test ignoré. Le formatage a été limité au fichier de tests fusionné. Le contenu des 15 anciens tests et des 9 nouveaux, ainsi que les sources du moteur et le journal préexistants, ont été contrôlés comme conservés. Aucun nouveau benchmark n'a été exécuté.

### Validation locale connue : C2.3c.1, le 21 octobre 2026

Compilation Release réussie, 0 avertissement et 0 erreur ; quatre nouveaux tests `TacticalDeploymentMembershipTests` réussis ; suite complète : **290 réussis, 0 échec, 0 ignoré**. Ces résultats précèdent le commit C2.4a et ne certifient pas son nouvel état.

Les quatre tests protègent l'identité exacte du déploiement, le rejet des déploiements étrangers/non enregistrés et le rejet d'une passe de perception invalide sans altération de la mémoire existante.

### Comparaison C2.3b / C2.3c.1

Deux configurations de 96 compagnies par camp (192 de ligne), quatre processus chacune, 50 passes d'échauffement puis 200 mesurées par processus. Huit nouveaux processus, 1 600 passes. Référence C2.3b de la veille, même poste et runtime ; données regroupées sur 800 passes par configuration/version, sans suppression de valeurs extrêmes.

| Secteurs | Détection médiane avant / après (ms) | Baisse médiane | p95 avant / après (ms) | Baisse p95 | Allocations totales avant / après (MiB/passe) |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 | 21,727 / 10,206 | 53,0 % | 26,384 / 13,381 | 49,3 % | 12,24818 / 12,24829 |
| 8 | 3,739 / 2,323 | 37,9 % | 6,809 / 6,651 | 2,3 % | 2,54084 / 2,57691 |

Contrôles conservés : 9 216 / 3 168 contacts candidats, 96 rapports publiés par passe, 96 présents au QG divisionnaire à la fin, aucun message en attente, repli radio vers messager puis restauration conformes. Aucun échec de benchmark.

Réserves : huit secteurs restent non stationnaires après échauffement ; pas d'amélioration robuste du p95 dans ce cas ; allocations stables sur un secteur et en hausse de 1,42 % sur huit ; livraison légèrement plus lente sur huit. Comparaison sur deux jours, charge de fond non contrôlée, seulement quatre processus par configuration. Ce sont des gains observés de **détection**, pas une garantie sur un tick complet, les allocations ou le rendu Avalonia.

Provenance réelle : mesures C2.3c.1 sous HEAD `3a49c042f188c697d98110f9c98597895c7a93a3` **avec modifications locales et empreintes enregistrées**, non attribuables au seul commit. Référence C2.3b sous `247904d9994e53ca59c6c7fb28dcc5f7c7d87815` également avec état local documenté. Les fichiers tactiques de l'optimisation sont ensuite committés dans `e70bba5`.

### Autres jalons

- **C1.2d-History** : comparaison des versions sans/avec index, 50 engagements actifs, 500 divisions et 0 à 10 000 batailles archivées. Le journal rapporte à 10 000 archives une recherche provinciale de 0,880 à 0,072 ms (×12,27), sans gain global sur le tick démontré. Archive versionnée identifiée ci-dessous.
- **C2.3c** : trois captures finales CPU/GC valides, sans événements perdus signalés. Elles motivent l'optimisation d'appartenance ; ne pas utiliser leurs durées comme nouvelle référence sans profileur.
- **CI** : `.github/workflows/ci.yml` restaure, compile et teste en Release sous Ubuntu 24.04 et Windows 2022, avec le SDK de `global.json`, sur push/pull request. Ce n'est pas un déploiement automatique. La présence du workflow ne prouve pas qu'un commit particulier est vert ; vérifier ses jobs au besoin. Aucun statut CI du HEAD observé `6bd7da4` n'est affirmé ici ; les modifications locales ne sont pas certifiées par une ancienne CI.

## Où retrouver les preuves

Les trois dossiers suivants sont des **preuves locales ignorées par Git** et peuvent manquer après un clone. La synthèse ci-dessus reste disponible dans ce document ; pour une analyse détaillée, obtenir aussi les fichiers nécessaires.

- Référence C2.3b : `benchmark-results/tactical/campagne_C2_3b_20261020_1700/` (`RAPPORT.md`, `manifest.json`, sources de référence).
- Profils C2.3c : `benchmark-results/tactical/profiles/run_C2_3c_20261020_185323/` (`RAPPORT_C2_3c.md`, `manifest_final.json`). Capture GC finale dans `captures_gc/` ; une tentative antérieure dans `captures/` est exclue des conclusions.
- Après optimisation : `benchmark-results/tactical/campagne_C2_3c_1_20261021_1558/` (`RAPPORT.md`, `manifest.json`, `analyse.json`, journaux de validation/exécution et provenance). Les CSV/JSON bruts sont listés dans le manifeste.

Archives **déjà versionnées** :

- `tests/WoF.Simulation.Tests/benchmark-archives/WoF_C1.2c_cb1a5b4_reference_20261015.zip`.
- `tests/WoF.Simulation.Tests/benchmark-archives/WoF_C1.2d-History_1500c8e_98c14f9_20261016.zip`.

Ne pas confondre les engagements historiques du moteur avec les archives ZIP de résultats. Ne pas déplacer ces dossiers ni ajouter les traces à Git automatiquement.

## Environnement et commandes de reprise

Solution `PrototypeWoF.slnx`, C# `net10.0`, nullable activé, SDK **10.0.401** épinglé sans roll-forward dans `global.json`. Client Avalonia **12.1.3**, tests xUnit. Vérifier ces fichiers s'ils changent.

Références locales mesurées sous Debian 13 / WSL2, x64, runtime .NET 10.0.12, Ryzen 5 3600 (6 cœurs, 12 processeurs logiques), Server GC désactivé. Pour comparer les performances, conserver l'environnement et documenter toute différence ; ne pas assimiler un résultat Windows ou CI à cette référence.

Depuis la racine, dans le shell .NET/WSL approprié :

```bash
dotnet build PrototypeWoF.slnx -c Release
dotnet test tests/WoF.Simulation.Tests/WoF.Simulation.Tests.csproj -c Release --no-build --filter FullyQualifiedName~TacticalDirectFireTests
dotnet test PrototypeWoF.slnx -c Release --no-build
```

Ces commandes sont des instructions générales de reprise. Les commandes réellement exécutées le 22 octobre sont listées séparément dans la section de validation, avec le filtre `TacticalPersonnelEffectTests`. `--no-build` nécessite une compilation récente dans le même environnement.

Lancement des clients, si demandé :

```bash
dotnet run --project src/WoF.Client/WoF.Client.csproj -c Release
dotnet run --project src/WoF.Prototype/WoF.Prototype.csproj -c Release
```

Mesures tactiques de référence, uniquement si une nouvelle campagne est demandée, après compilation Release :

```bash
dotnet run --project src/WoF.Benchmarks -c Release --no-build -- tactical 96 1 200 50
dotnet run --project src/WoF.Benchmarks -c Release --no-build -- tactical 96 8 200 50
```

Arguments : compagnies **par camp**, secteurs, passes mesurées, passes d'échauffement. Le benchmark exporte encore `Version = "C2.3b"` et des noms `C2_3b_...`, même sur un moteur ultérieur : consigner séparément Git et les empreintes. Les modes `combat`, `stationary` et `history` ont d'autres paramètres ; consulter `Program.cs` / `HistoryBenchmark.cs` plutôt que les deviner. L'option `--wait-for-profiler` sert aux captures, pas aux mesures de référence courantes.

## Consignes de passation et points à surveiller

- Les permissions de mise à jour directe des documents sont énoncées dans `AGENTS.md`.

- Ne pas considérer les captures écran, anciennes commandes GPT ou rubriques « prochaine étape » comme des actions encore à exécuter. La demande actuelle fixe le périmètre.
- L'utilisateur autorise l'exécution des tests demandés sans confirmation répétitive. Cela n'autorise pas à modifier des règles militaires, créer des commits ou pousser des branches sans demande ; les permissions techniques restent applicables.
- Les optimisations d'allocations et une nouvelle indexation spatiale sont reportées jusqu'à un besoin mesuré, pas à implémenter automatiquement en parallèle de C2.4.
- Le journal C2.3c.1 décrit encore des mesures à effectuer ; les chiffres exécutés sont résumés ici. Certaines entrées historiques contiennent des en-têtes incomplets ou des fragments d'instructions GPT destinés au README : ne pas les exécuter comme des consignes actuelles. La remise en forme du journal n'est pas incluse dans le regroupement des tests.
- Au 22 octobre, `.gitignore` exclut explicitement `AGENTS.md` et `ETAT_PROJET.md` : les repères de passation sont donc locaux et doivent être transmis séparément à une nouvelle conversation ou un autre environnement. Ce choix existant n'a pas été modifié pendant le regroupement. Aucun commit/push n'est créé par cette tâche.

## Prompt court pour une nouvelle conversation

> Nous poursuivons WoF. Lis `AGENTS.md` puis `ETAT_PROJET.md`, vérifie l'état Git et les sources utiles avant de te fier à la synthèse. Distingue ce qui est implémenté, effectivement validé et seulement envisagé. Explique en français le plan et les changements, préserve les invariants et les modifications locales. La prochaine tâche est : [décrire précisément la demande]. N'enchaîne pas d'autres itérations et ne crée ni commit ni push sans demande. Si tu n'as pas accès au dépôt, demande les fichiers nécessaires plutôt que d'inventer leur état.


### Convention du journal de développement

Chaque itération principale possède une entrée dans
Journaux_Dev.md.

Lorsqu'une correction est apportée après le build,
les tests ou l'audit de Codex, elle doit être intégrée
à l'entrée de l'itération concernée sous le titre exact :

**Correctifs Post build et tests**

Cette section contient :
- Raisons de la correction.
- Objectifs du correctif.
- Modifications réellement effectuées.
- Tests ajoutés, avec une description très brève de leur rôle.

Ne pas créer systématiquement une entrée principale
séparée pour une sous-itération corrective.

