# COMMIT  b7cabff7ed2690a999eb44053939ef7ce7dbca74 -- #   
pathfinding (arbres de graphes), le ravitaillement traverse plusieurs provinces 

- Recherche automatique d’un chemin logistique entre un dépôt et une division.
- Parcours du réseau de provinces à l’aide d’un algorithme de type BFS.
- Représentation d’un chemin logistique complet avec plusieurs `SupplyRoute`.
- Calcul de la capacité maximale d’un chemin selon son maillon le plus faible.
- Consommation de la capacité de chaque route traversée lors du transfert de carburant.
- Partage de la capacité d’un même chemin entre plusieurs divisions.
- Gestion du cas où aucun chemin logistique n’existe.


# COMMIT  47da8f214851e333d5e22797109ae7498c3f69b0 # 
-recherche du chemin offrant la meilleure capacité logistique ;
-prise en compte du maillon le plus faible de chaque trajet ;
-utilisation des capacités restantes pendant le tick, et non uniquement des capacités nominales ;
-possibilité d’utiliser automatiquement un chemin alternatif lorsqu’une branche du réseau est saturée ;
-partage des capacités du réseau entre plusieurs divisions ;
-ajout de tests validant le choix du meilleur trajet et l’utilisation d’itinéraires alternatifs.


# COMMIT e5a4805fba5bcf83d65ab0a474b49c0cebcab0de # 

-Le réseau logistique ne repose plus uniquement sur des liaisons abstraites définies par une capacité arbitraire.
Les SupplyRoute possèdent désormais un type d’infrastructure et un niveau, à partir desquels leur capacité de transport est calculée automatiquement.

ajout de InfrastructureType ;
distinction entre route et voie ferrée ;
ajout d’un niveau d’infrastructure ;
calcul automatique de la capacité à partir du type et du niveau ;
conservation de la compatibilité avec l’algorithme de recherche du meilleur chemin ;
ajout de tests vérifiant qu’une voie ferrée transporte davantage qu’une route de même niveau ;
ajout de tests vérifiant qu’une infrastructure de niveau supérieur possède une capacité plus élevée.


# COMMIT 2c3930d3553cd4600083ad2f3e8b4c0d079ee734  #

L'infrastructure a été refactorisée afin de ne plus appartenir exclusivement au système logistique.

La classe `SupplyRoute` a été remplacée par une représentation plus générale appelée `InfrastructureLink`. Une même liaison d'infrastructure peut désormais être utilisée par plusieurs systèmes de simulation.

### Refactoring

- remplacement de `SupplyRoute` par `InfrastructureLink` ;
- déplacement des types d'infrastructure hors du module logistique ;
- remplacement de `FuelCapacityPerHour` par `TransportCapacityPerHour` ;
- adaptation du réseau logistique et de l'algorithme de widest path aux nouvelles infrastructures ;
- remplacement des anciennes collections de routes par des collections de liens d'infrastructure.

### Déplacement militaire

Le temps de déplacement d'une division entre deux provinces voisines dépend désormais de la qualité de l'infrastructure routière.

Valeurs provisoires du prototype :

- aucune route : 6 heures ;
- route niveau 1 : 5 heures ;
- route niveau 2 : 4 heures ;
- route niveau 3 : 3 heures.

Les valeurs sont actuellement arbitraires et servent uniquement à valider le comportement de la simulation.

Les voies ferrées n'accélèrent pas encore le déplacement militaire normal. Elles sont actuellement utilisées principalement par le système logistique et feront ultérieurement l'objet d'un système spécifique de transport stratégique.

### Architecture

Une même infrastructure influence désormais plusieurs systèmes :

InfrastructureLink
├── Logistics
└── Military Movement

Cette évolution permet d'éviter de maintenir des représentations différentes d'une même infrastructure selon le système qui l'utilise.

### Tests ajoutés

- vérification qu'une route de niveau supérieur réduit le temps de déplacement ;
- vérification du temps de déplacement sans route ;
- vérification qu'une voie ferrée n'accélère pas le mouvement normal ;
- test d'intégration confirmant que `SimulationEngine` utilise l'infrastructure pour déterminer la durée réelle du déplacement.


## FIN COMMIT ##

# COMMIT 3e4775dc26bb00d8a0533110e712325739d21adc # 
## Itération — Prise en compte du terrain dans les déplacements

Les provinces possèdent désormais un type de terrain influençant la durée des déplacements militaires.

### Terrains implémentés

Les premiers types de terrain disponibles sont :

- Plains
- Forest
- Hills
- Mountain
- Marsh
- Desert
- Urban

Une province est considérée comme `Plains` par défaut afin de conserver la compatibilité avec les scénarios et tests précédents.

### Calcul du déplacement

La durée d'un déplacement dépend désormais de deux facteurs :

1. la qualité de l'infrastructure routière ;
2. le terrain de la province de destination.

La durée obtenue grâce à l'infrastructure est multipliée par un coefficient propre au terrain.

Valeurs provisoires :

Plains   : x1.00
Urban    : x1.15
Desert   : x1.20
Forest   : x1.30
Hills    : x1.40
Marsh    : x1.60
Mountain : x2.00

## Fin COMMIT ##

# COMMIT a542ebd7712a61e343e9f466b790d23d10bd217a  # 
## Itération — Types de divisions et profils de mobilité

Les divisions disposent désormais d'un type influençant leur vitesse de déplacement et leur sensibilité aux différents terrains.

### Types actuellement implémentés

- `Infantry`
- `Motorized`
- `Armored`

Le type `Infantry` est utilisé par défaut afin de conserver la compatibilité avec les scénarios et tests précédents.

### Mobilité

Chaque type de division possède désormais un multiplicateur de mobilité de base.

Valeurs provisoires :

Infantry  : x1.00
Motorized : x0.60
Armored   : x0.70

Un coefficient inférieur permet de réduire la durée du déplacement.

Les unités motorisées et blindées bénéficient donc d'une mobilité supérieure sur les terrains favorables.

### Interaction avec le terrain

Les pénalités de terrain dépendent maintenant du type de division.

Les formations motorisées et blindées sont particulièrement pénalisées par les terrains difficiles tels que :

- les forêts ;
- les collines ;
- les marais ;
- les montagnes.

Une formation blindée peut ainsi être plus rapide qu'une division d'infanterie en plaine mais devenir plus lente dans un environnement montagneux.

### Architecture

Le calcul de déplacement prend désormais en compte :

- l'infrastructure ;
- le terrain ;
- le type de division.

Le `SimulationEngine` transmet le type de la division au `MovementSystem`, qui reste responsable du calcul de la durée.

### Tests ajoutés

- vérification qu'une division motorisée se déplace plus rapidement qu'une division d'infanterie sur terrain favorable ;
- vérification de la forte pénalité des formations blindées en montagne ;
- vérification que les divisions sans type explicitement indiqué sont considérées comme de l'infanterie ;
- test d'intégration vérifiant que le `SimulationEngine` utilise correctement le type de division.


## FIN COMMIT ##







# COMMIT a5eef014051efbcabce385f4e88b8666ad6979c8 #
## Itération — Calcul dynamique de la consommation de carburant

Le coût en carburant des déplacements militaires n'est désormais plus représenté par une valeur fixe.

Un déplacement génère maintenant un `MovementPlan` contenant :

- sa durée estimée ;
- son coût total en carburant.

### Facteurs pris en compte

La consommation dépend actuellement de :

- la durée du déplacement ;
- le type de division ;
- le terrain de destination ;
- la qualité de l'infrastructure routière.

Le calcul utilisé par le prototype est :

FuelCost =
BaseFuelConsumptionPerHour
× MovementDuration
× TerrainFuelMultiplier
× InfrastructureFuelMultiplier

### Types de divisions

Les consommations horaires provisoires sont :

Infantry  : 1.0 unité/h
Motorized : 2.5 unités/h
Armored   : 4.0 unités/h

Les formations motorisées et blindées nécessitent donc davantage de carburant pour leurs déplacements.

### Effet du terrain

Les terrains difficiles augmentent également la consommation.

Valeurs provisoires :

Plains   : x1.00
Urban    : x1.10
Desert   : x1.15
Forest   : x1.20
Hills    : x1.25
Marsh    : x1.40
Mountain : x1.50

Le terrain influence à la fois la durée du trajet et son coût énergétique.

### Effet des routes

La qualité des routes influence désormais également l'efficacité énergétique :

aucune route : x1.25
Road L1      : x1.10
Road L2      : x0.95
Road L3      : x0.85

Une infrastructure routière de meilleure qualité réduit donc le temps de déplacement ainsi que la consommation de carburant.

### MovementPlan

Une nouvelle structure `MovementPlan` rassemble les informations nécessaires à l'exécution d'un mouvement :

MovementPlan
├── DurationHours
└── FuelCost

Le `MovementSystem` est responsable de la création du plan tandis que la division vérifie uniquement qu'elle dispose des ressources nécessaires pour l'exécuter.

### Intégration avec la logistique

Le carburant transporté par le réseau logistique alimente directement les réserves utilisées par les divisions lors de leurs mouvements.

Une division ne disposant pas de suffisamment de carburant ne peut plus commencer son déplacement.

Cette évolution relie donc directement le système logistique au système de mouvement militaire.

### Tests ajoutés

- comparaison de la consommation entre infanterie, motorisée et blindée ;
- vérification de l'augmentation de consommation en terrain difficile ;
- vérification de la réduction de consommation offerte par une meilleure route ;
- vérification qu'une division ne peut pas commencer un mouvement sans suffisamment de carburant ;
- maintien des règles précédentes de durée de déplacement.



# COMMIT 950d5d522955b739760fa020abcdf76527e6bd88 # 

## Itération — Consommation progressive et contrôle du déplacement

Le système de mouvement a été modifié afin que le carburant ne soit plus consommé intégralement au moment où un ordre est donné.

La consommation est désormais appliquée progressivement à chaque tick de simulation.

### MovementPlan

Le `MovementPlan` contient maintenant :

- la durée totale du déplacement ;
- la consommation de carburant par heure.

Il expose également une estimation du coût total du trajet.

MovementPlan
├── DurationHours
├── FuelPerHour
└── EstimatedFuelCost

Le coût estimé n'est plus retiré au départ du mouvement.

### Consommation par tick

Lorsqu'une division est en déplacement, chaque tick :

1. vérifie que la division dispose de suffisamment de carburant ;
2. retire la consommation correspondant à une heure de déplacement ;
3. réduit le temps restant du trajet d'une heure.

Le carburant n'est donc consommé que lorsque la division progresse réellement.

### Arrêt manuel

Une division en mouvement peut désormais recevoir un ordre d'arrêt.

Lorsqu'elle est stoppée :

- sa progression est conservée ;
- son temps restant ne diminue plus ;
- elle ne consomme plus de carburant ;
- son ordre de déplacement reste actif mais en pause.

Une commande de reprise permet ensuite de continuer le même trajet sans perdre la progression déjà effectuée.

### Panne de carburant

Une division n'a plus besoin de posséder au départ la totalité du carburant nécessaire au trajet.

Elle doit uniquement disposer de suffisamment de carburant pour commencer le premier tick.

Si son carburant devient insuffisant pendant le déplacement :

- la progression s'arrête automatiquement ;
- le carburant restant n'est pas consommé ;
- l'ordre est placé en pause ;
- la division reste considérée comme étant en transit.

Cette évolution permet désormais à un problème logistique de provoquer directement l'arrêt d'une opération militaire.

### États de déplacement

Deux états sont maintenant distingués :

`IsMoving`
: la division progresse actuellement et consomme du carburant.

`IsInTransit`
: la division possède encore un ordre de déplacement en cours, qu'elle soit en mouvement ou en pause.

Cette distinction empêche notamment une division arrêtée en transit d'être considérée comme stationnée normalement dans sa province d'origine.

### Intégration avec le ravitaillement

Le réseau logistique ignore désormais toutes les divisions dont `IsInTransit` est vrai.

Une division arrêtée au milieu d'un trajet ne peut donc pas être ravitaillée comme si elle était toujours stationnée dans sa province d'origine.

Le ravitaillement des unités en transit fera l'objet d'une évolution ultérieure.

### Tests ajoutés

- vérification qu'aucun carburant n'est consommé au moment où l'ordre de déplacement est donné ;
- vérification de la consommation à chaque tick ;
- vérification qu'une division stoppée ne consomme plus de carburant ;
- vérification qu'une division stoppée ne progresse plus ;
- vérification de la reprise d'un déplacement interrompu ;
- vérification de l'arrêt automatique lorsqu'une division manque de carburant pendant son trajet.

# COMMIT 08a9b5413369d3950252867fdcc775bef419c43e # 
## Itération — Représentation explicite des divisions en transit

Le système de mouvement a été refactorisé afin qu'une division en déplacement ne soit plus considérée comme étant toujours présente dans sa province d'origine.

Une division possède désormais deux états géographiques mutuellement exclusifs :

- stationnée dans une province ;
- en transit sur une liaison entre deux provinces.

### TransitState

L'ancien `MovementOrder` est remplacé par un `TransitState` représentant la position physique de la division pendant son déplacement.

Un état de transit contient notamment :

- la province d'origine ;
- la province de destination ;
- la durée totale ;
- le temps écoulé ;
- le temps restant ;
- la progression entre 0 et 1 ;
- la consommation horaire de carburant ;
- l'état de pause.

Exemple :

Origin = A
Destination = B
Progress = 0.40

représente une division ayant parcouru 40 % de la liaison entre A et B.

### Position des divisions

Une division stationnée possède :

CurrentProvince != null
Transit = null

Une division en déplacement possède :

CurrentProvince = null
Transit != null

Une division n'est donc jamais simultanément considérée comme étant dans une province et sur une liaison.

### Progression

La progression est calculée à partir du temps déjà parcouru :

Progress = ElapsedHours / TotalHours

Une division arrêtée conserve sa progression exacte et peut reprendre son déplacement au même endroit.

### Arrivée

Lorsque la progression atteint 100 % :

- l'état de transit est supprimé ;
- la province de destination devient `CurrentProvince`.

La division redevient alors une unité stationnée.

### Ordres donnés pendant un transit

Une division déjà en transit ne peut pas bifurquer directement vers une troisième province.

Si elle se déplace de A vers B et reçoit un ordre vers C :

A -> B -> C

l'ordre vers C est enregistré comme destination en attente.

La division :

1. termine la liaison A -> B ;
2. atteint B ;
3. commence automatiquement le trajet B -> C.

Pour cette version du prototype, C doit être directement voisine de B. Le calcul d'itinéraires sur plusieurs provinces sera implémenté ultérieurement.

### Intégration avec la logistique

Une division en transit n'est plus considérée comme présente dans sa province d'origine.

Elle ne peut donc pas utiliser le ravitaillement local d'une province tant que son déplacement n'est pas terminé.

### Préparation des futurs combats

La représentation explicite de la progression permet désormais de connaître la position relative de plusieurs divisions présentes sur une même liaison.

Cette architecture permettra ultérieurement de détecter :

- les rencontres entre deux forces se déplaçant en sens opposé ;
- les unités arrêtées sur une liaison ;
- les combats de rencontre ;
- les interceptions pendant un déplacement.

Aucun système de combat n'est encore implémenté.

### Tests ajoutés

- vérification qu'une division quitte réellement sa province au début du mouvement ;
- vérification de la progression à chaque tick ;
- vérification de l'arrivée correcte dans la province de destination ;
- vérification de la conservation de la progression lors d'un arrêt ;
- vérification de l'enregistrement d'une destination future ;
- vérification de l'enchaînement automatique de deux déplacements successifs.

# COMMIT 6755774d2781e54e8a01ad2ebbdc6a2cc7f81ebf #

## Itération — Pathfinding militaire et itinéraires explicites

Le système de mouvement permet désormais de donner des ordres vers des provinces non directement adjacentes.

Le moteur construit automatiquement une succession de déplacements entre provinces voisines.

### Pathfinding automatique

Un `MilitaryPathfinder` a été ajouté afin de rechercher l'itinéraire le plus rapide entre deux provinces.

L'algorithme utilisé est actuellement Dijkstra.

Contrairement à une recherche basée uniquement sur le nombre de provinces traversées, le coût de chaque liaison correspond au temps réel de déplacement calculé par le `MovementSystem`.

Le pathfinding prend donc indirectement en compte :

- le type de division ;
- le terrain ;
- la qualité des infrastructures routières.

Un trajet contenant davantage de provinces peut être sélectionné s'il est plus rapide qu'un itinéraire plus direct traversant un terrain difficile.

### Exemple

Deux itinéraires sont disponibles :

A -> B -> D
15 heures

A -> C -> E -> D
9 heures

Le moteur sélectionne automatiquement :

A -> C -> E -> D

même si ce trajet traverse davantage de provinces.

### MovementRoute

Une division peut désormais conserver une file de provinces à traverser.

Exemple :

A -> B -> C -> D

Pendant le transit A -> B, les destinations restantes sont :

C -> D

À l'arrivée en B, le moteur peut automatiquement commencer le segment suivant.

### Ordres reçus pendant un transit

Lorsqu'une division reçoit une nouvelle destination pendant qu'elle se trouve sur une liaison, son trajet actuel n'est pas interrompu.

Le calcul du nouvel itinéraire commence depuis la province qu'elle est actuellement en train de rejoindre.

Une division située à 40 % de A -> B doit donc atteindre B avant de pouvoir emprunter une nouvelle branche du réseau.

### Itinéraires explicites

Le moteur accepte également un itinéraire entièrement défini par le joueur.

Exemple :

A -> C -> F -> G -> D

Dans ce mode, aucun pathfinding automatique n'est effectué : le moteur respecte la succession de provinces fournie.

Chaque paire de provinces successives doit être adjacente.

Cette fonctionnalité est conçue pour permettre ultérieurement à l'interface graphique de laisser le joueur tracer manuellement le trajet d'une division sur la carte.


# COMMIT 3fdf17480ebbdf0b9501cb1382a4e8e07c22e16b #
## Itération — Appartenance et contrôle territorial des provinces

Les provinces disposent désormais d'une identité territoriale distinguant leur propriétaire de la puissance qui les contrôle militairement.

### Country

Une première entité `Country` a été introduite.

Elle contient actuellement uniquement :

- un identifiant ;
- un nom.

Les systèmes politiques, économiques et diplomatiques seront ajoutés ultérieurement.

### Propriétaire d'une province

Chaque province peut posséder un `Owner`.

Le propriétaire représente l'appartenance politique ou historique du territoire.

Cette valeur n'est pas automatiquement modifiée lors d'une occupation militaire.

### Contrôleur d'une province

Chaque province possède également un `Controller`.

Le contrôleur représente la puissance exerçant actuellement le contrôle militaire du territoire.

Lors de la création d'une province, le contrôleur est par défaut identique au propriétaire.

### Occupation

Lorsqu'une division appartenant à un autre pays termine son déplacement dans une province, le contrôle de celle-ci est transféré au pays de la division.

Exemple :

Avant :

Owner      = Germany
Controller = Germany

Après l'arrivée d'une division française :

Owner      = Germany
Controller = France

Le territoire est donc considéré comme occupé sans modifier son propriétaire politique.

### Nationalité des divisions

Les divisions peuvent désormais appartenir à un `Country`.

Cette information permettra progressivement de déterminer :

- les territoires amis ;
- les territoires ennemis ;
- les droits de passage ;
- les engagements militaires ;
- les changements de contrôle territorial.

### Intégration avec le mouvement

Le `SimulationEngine` détecte désormais lorsqu'une division termine un transit.

À son arrivée, le moteur vérifie le contrôleur actuel de la province et met à jour le contrôle territorial si nécessaire.

La capture n'a lieu qu'à l'arrivée effective dans la province et non au début du déplacement.

### Tests ajoutés

- vérification que le contrôleur initial correspond au propriétaire ;
- vérification qu'un changement de contrôle ne modifie pas le propriétaire ;
- vérification qu'une division arrivant dans une province ennemie en prend le contrôle ;
- vérification qu'un déplacement entre provinces déjà contrôlées par le même pays ne modifie pas leur appartenance.


# COMMIT 2e4617c163cceb18caf3548adbac98b69bb0595d #

## Itération — États de guerre et restrictions territoriales

Le système territorial prend désormais en compte les relations de guerre entre pays.

Les provinces ne sont plus considérées comme librement accessibles par toutes les divisions.

### DiplomacySystem

Un premier système diplomatique a été introduit.

Il permet actuellement de gérer :

- la déclaration de guerre ;
- la fin d'une guerre ;
- la vérification de l'état de guerre entre deux pays.

Les guerres sont symétriques :

si France est en guerre avec Germany, Germany est également en guerre avec France.

### Définition d'un territoire ennemi

L'hostilité d'une province dépend de son `Controller`.

Une province est considérée comme ennemie lorsqu'elle est contrôlée par un pays actuellement en guerre avec le pays auquel appartient la division.

Le `Owner` n'est donc pas utilisé pour déterminer l'accès militaire immédiat.

### Accès territorial

Les premières règles d'accès militaire sont :

- territoire contrôlé par son propre pays : accessible ;
- territoire non contrôlé : accessible ;
- territoire contrôlé par un pays neutre : interdit ;
- territoire ennemi : accessible uniquement comme objectif final d'une offensive.

### Restriction du pathfinding

Le pathfinding militaire ne peut pas utiliser une province ennemie comme simple province intermédiaire.

Exemple :

France       Germany       Germany

A ---------- B ----------- C

Même en état de guerre, un ordre direct de A vers C n'est pas encore autorisé car B est une province ennemie non contrôlée.

Le joueur doit d'abord capturer B :

A -> B

puis, une fois :

Controller(B) = France

un nouvel ordre vers C devient possible.

Cette règle empêche le pathfinding de planifier des déplacements profonds à travers un territoire ennemi comme s'il était déjà sécurisé.

### Territoires neutres

Une division ne peut pas entrer dans une province contrôlée par un pays avec lequel elle n'est pas en guerre.

Cela empêche notamment le pathfinding automatique et les itinéraires explicites de traverser un pays neutre.

Les alliances et droits de passage ne sont pas encore implémentés.

### Itinéraires explicites

Les itinéraires tracés manuellement par le joueur utilisent désormais les mêmes règles d'accès territorial que le pathfinding automatique.

Un itinéraire manuel ne peut donc pas être utilisé pour contourner les restrictions politiques ou militaires du moteur.

### Capture territoriale

Une division ne prend désormais le contrôle d'une province étrangère que si son pays est en guerre avec le pays qui la contrôle.

La distinction entre `Owner` et `Controller` reste conservée.

Exemple :

avant :

Owner      = Germany
Controller = Germany

après occupation française :

Owner      = Germany
Controller = France

### Tests ajoutés

- vérification de la symétrie d'un état de guerre ;
- vérification qu'un territoire neutre est inaccessible ;
- vérification qu'une province ennemie peut être ciblée pendant une guerre ;
- vérification qu'une province ennemie ne peut pas être utilisée comme étape intermédiaire ;
- vérification que la capture territoriale nécessite un état de guerre ;
- vérification que les itinéraires explicites respectent les restrictions territoriales.


# COMMIT 9be38eff2f74877cebe9297ec2cef1a948bd9595 # 

## Itération — Détection des engagements militaires et consommation de combat

Le moteur peut désormais détecter un contact hostile entre divisions et créer un état d'engagement militaire.

Cette itération introduit la première frontière entre les systèmes de mouvement et de combat, sans encore calculer les pertes ou déterminer un vainqueur.

### États opérationnels

Les divisions disposent désormais d'un état opérationnel dérivé de leur situation :

- `Stationary`
- `Moving`
- `Paused`
- `Engaged`

Lorsqu'un contact hostile est détecté, les divisions concernées passent automatiquement dans l'état `Engaged`.

### Engagement

Une nouvelle entité `Engagement` représente un contact militaire actif.

Un engagement contient actuellement :

- un identifiant ;
- l'heure de début ;
- les divisions participantes ;
- son emplacement ;
- son état actif.

Deux types de localisation sont actuellement possibles :

- une province ;
- une liaison entre deux provinces.

Aucune résolution de combat n'est encore effectuée.

### Défense d'une province

Lorsqu'une division arrive dans une province contenant une force appartenant à un pays ennemi :

1. la capture automatique de la province est interrompue ;
2. un engagement est créé ;
3. l'attaquant et le défenseur passent dans l'état `Engaged`.

Le contrôle territorial reste donc inchangé tant que l'engagement n'est pas résolu.

### Rencontre sur une liaison

Deux divisions ennemies se déplaçant en sens opposé sur la même liaison peuvent désormais se rencontrer pendant un tick.

La détection utilise leur progression précédente et actuelle afin de déterminer si leurs trajectoires se sont croisées.

Exemple :

Tick précédent :

France = 25 %
Germany = 75 %

Tick suivant :

France = 50 %
Germany = 50 %

Un engagement est alors créé sur la liaison.

### Suspension du mouvement

Lorsqu'une division entre en combat :

- son `TransitState` est conservé ;
- sa progression est suspendue ;
- son itinéraire futur n'est pas exécuté ;
- sa position relative sur la liaison est conservée.

Cette architecture permettra ultérieurement de reprendre, annuler ou transformer le mouvement après la résolution du combat.

### Consommation de carburant au combat

L'arrêt du mouvement ne signifie pas l'arrêt de la consommation de carburant.

Les divisions engagées utilisent désormais une consommation horaire de combat provisoire :

Infantry  : 0.8 unité/h
Motorized : 3.0 unités/h
Armored   : 5.0 unités/h

Cette consommation remplace la consommation de déplacement pendant l'engagement.

### Manque de carburant pendant un combat

Une division ne quitte pas un engagement lorsqu'elle manque de carburant.

Si son stock est insuffisant :

- elle consomme le carburant restant ;
- son stock peut atteindre zéro ;
- l'engagement continue.

Les pénalités militaires liées au manque de carburant seront introduites lors de la résolution réelle des combats.

### Logistique

Les divisions engagées sont temporairement exclues du ravitaillement logistique normal.

Un futur système pourra différencier :

- ravitaillement normal ;
- ravitaillement d'une unité en transit ;
- ravitaillement d'une formation engagée au combat.

### Intégration avec le SimulationEngine

Chaque tick traite maintenant notamment :

1. la consommation de carburant des engagements déjà actifs ;
2. les déplacements ;
3. la détection des rencontres sur les liaisons ;
4. la détection des forces hostiles dans une même province ;
5. la capture des provinces uniquement en l'absence d'opposition ;
6. le ravitaillement ;
7. la reprise éventuelle des itinéraires non engagés.

### Tests ajoutés

- vérification qu'un défenseur ennemi empêche la capture automatique d'une province ;
- vérification de la création d'un engagement dans une province contestée ;
- vérification de la rencontre de deux divisions ennemies sur une liaison ;
- vérification de l'arrêt de la progression pendant un engagement ;
- vérification de la consommation horaire de carburant au combat ;
- vérification qu'une division reste engagée même lorsque son carburant atteint zéro.


# COMMIT bd02cf1e0dd5d92027807c9a2a4c11fdcf9f1964 # 
## Itération — Organisation et première résolution des engagements

Les engagements militaires peuvent désormais évoluer et se terminer grâce à l'introduction d'une valeur d'organisation pour chaque division.

Cette itération constitue la première forme de résolution des combats du prototype.

### Organisation

Chaque division possède désormais :

- une organisation maximale ;
- une organisation actuelle.

Par défaut :

MaxOrganization = 100
Organization = 100

L'organisation représente de manière abstraite la cohésion, la coordination et la capacité immédiate d'une formation à continuer le combat.

Une division dont l'organisation atteint zéro devient `Broken`.

### Nouvel état opérationnel

Un nouvel état a été ajouté :

`Broken`

Une division brisée :

- n'est plus capable de poursuivre normalement le combat ;
- ne peut plus recevoir d'ordre de mouvement ;
- ne peut pas reprendre un mouvement suspendu.

La retraite des formations brisées sera implémentée ultérieurement.

### Pression de combat

Chaque type de division génère pour l'instant une pression organisationnelle abstraite.

Valeurs provisoires :

Infantry  : 6.0
Motorized : 7.5
Armored   : 10.0

Ces valeurs ne représentent pas encore des données historiques et servent uniquement à construire le premier modèle de résolution.

### Influence du carburant

La puissance de combat dépend désormais de la quantité de carburant réellement disponible pendant le tick.

Une division qui reçoit tout le carburant nécessaire combat à pleine efficacité.

Une division manquant de carburant voit son efficacité diminuer.

Efficacité minimale provisoire sans carburant :

Infantry  : 85 %
Motorized : 50 %
Armored   : 25 %

Une formation blindée sans carburant reste donc engagée mais perd une grande partie de sa capacité offensive.

### Résolution simultanée

Les pressions de combat de toutes les divisions sont calculées avant l'application des pertes d'organisation.

Cela évite qu'un camp obtienne artificiellement un avantage uniquement parce qu'il est traité en premier dans la boucle de simulation.

### Supériorité numérique

La pression totale d'un camp est répartie entre les formations adverses.

Une supériorité numérique commence ainsi à produire naturellement un avantage organisationnel.

Exemple simplifié :

2 divisions à 6 points de pression
contre
1 division à 6 points.

Le défenseur reçoit 12 points de pression tandis que les deux divisions adverses se partagent les 6 points opposés.

### Fin d'un engagement

Après chaque tick de combat, le moteur vérifie quels pays disposent encore d'au moins une division dont l'organisation est supérieure à zéro.

Si un seul pays reste capable de combattre :

- l'engagement se termine ;
- ce pays est enregistré comme vainqueur ;
- les participants quittent l'état `Engaged`.

Si aucune formation ne reste opérationnelle, l'engagement peut se terminer sans vainqueur.

### Itinéraires après combat

Pour cette première version, les itinéraires planifiés des participants sont supprimés lors de la fin d'un engagement.

Aucune division ne reprend donc automatiquement son ancienne progression après une bataille.

Le comportement post-combat sera traité avec les futurs systèmes de retraite et de poursuite.

### Intégration avec le carburant

Un tick d'engagement traite maintenant :

1. la consommation de carburant de combat ;
2. l'efficacité résultante de chaque division ;
3. la pression de combat ;
4. les pertes d'organisation ;
5. la détection des formations brisées ;
6. la résolution éventuelle de l'engagement.

### Tests ajoutés

- vérification de la perte d'organisation pendant un engagement ;
- vérification qu'une formation blindée disposant de carburant inflige davantage de pression qu'une formation à sec ;
- vérification du passage à l'état `Broken` lorsque l'organisation atteint zéro ;
- vérification de la fin d'un engagement lorsqu'un seul camp reste opérationnel ;
- vérification qu'une division brisée ne peut plus recevoir d'ordre de mouvement.



# COMMIT 5b6a0e8a5a82eb70724dae27ffbb0633535ba7c5 # 
## Itération — Retraite automatique des divisions brisées

Les divisions dont l'organisation atteint zéro ne restent désormais plus indéfiniment sur le champ de bataille.

Une formation brisée tente automatiquement de se replier vers une province amie située à l'arrière du front.

### État Retreating

Un nouvel état opérationnel `Retreating` a été introduit.

Une division en retraite :

- reste considérée comme `Broken` ;
- ne peut pas recevoir d'ordres de mouvement normaux ;
- suit automatiquement un itinéraire calculé par le moteur ;
- ne peut pas interrompre volontairement sa retraite.

Une fois arrivée à destination, elle quitte l'état `Retreating` mais reste `Broken` tant que son organisation n'a pas récupéré.

### Recherche d'une province de retraite

Un `RetreatPathfinder` recherche automatiquement une destination valide.

Une province de retraite doit actuellement :

- être contrôlée par le pays de la division ;
- ne pas contenir de division ennemie capable de combattre.

Le moteur préfère ensuite une province qui n'est adjacente à aucune province contenant une force ennemie capable de combattre.

Parmi les destinations répondant à ce critère, la province accessible la plus proche est sélectionnée.

### Fallback

Si aucune province réellement sûre n'existe, le moteur sélectionne la province amie valide la plus proche.

Une division ne reste donc pas sur le champ de bataille simplement parce qu'aucune destination parfaite n'est disponible.

### Exemple

Front :

Enemy
  |
Battlefield -- Rear 1 -- Rear 2

`Rear 1` est contrôlée par le pays vaincu mais reste adjacente à la force ennemie présente sur le champ de bataille.

`Rear 2` n'est plus adjacente à l'ennemi.

Le chemin sélectionné est donc :

Battlefield -> Rear 1 -> Rear 2

### Mouvement forcé

Une retraite utilise le système de déplacement existant mais constitue un mouvement forcé.

Une division brisée peut donc effectuer une retraite alors qu'elle ne peut plus recevoir d'ordre de déplacement normal.

### Carburant pendant la retraite

Une division tente de consommer le carburant normalement requis pendant son repli.

Contrairement au mouvement normal, une quantité insuffisante de carburant ne bloque pas complètement la retraite.

Cette abstraction représente provisoirement :

- l'abandon de matériel ;
- le remorquage ;
- la marche à pied ;
- les mouvements d'urgence.

Les conséquences matérielles d'une retraite sans carburant seront modélisées ultérieurement.

### Conséquences territoriales d'une victoire

Lorsqu'un engagement dans une province se termine avec un vainqueur, le contrôle de la province est désormais transféré au pays vainqueur.

Les formations brisées du camp perdant commencent ensuite leur repli vers l'arrière.

### Sélection des routes

La retraite utilise pour l'instant une recherche basée principalement sur :

1. la sécurité de la destination ;
2. la distance en nombre de provinces.

La qualité des routes n'est pas encore utilisée comme critère principal de sélection d'une destination de retraite.

### Tests ajoutés

- vérification qu'une province non adjacente à l'ennemi est préférée ;
- vérification de l'utilisation d'une province de fallback lorsqu'aucune destination parfaitement sûre n'existe ;
- vérification du déclenchement automatique d'une retraite après une défaite ;
- vérification de l'arrivée d'une division brisée dans une province arrière ;
- vérification du transfert de contrôle territorial au vainqueur.

# COMMIT 437194afa3ede04370d9e9ea8708c4fe85274a8c # 
## Itération — Retraite après un engagement sur une liaison

Le système de retraite prend désormais en charge les divisions brisées lors d'un combat ayant lieu entre deux provinces.

Une division vaincue au milieu d'une liaison n'est plus téléportée vers une province.

### Inversion du TransitState

`TransitState` peut désormais inverser son origine et sa destination tout en conservant exactement la position physique de la division.

Exemple :

A -> B
Progress = 40 %

devient :

B -> A
Progress = 60 %

La division reste au même emplacement sur la liaison.

Pour un trajet de cinq heures :

avant :

ElapsedHours   = 2
RemainingHours = 3

après inversion :

ElapsedHours   = 3
RemainingHours = 2

La division met donc exactement deux heures à revenir vers la province qu'elle avait quittée.

### Phases de retraite

La retraite distingue maintenant plusieurs phases :

- `None`
- `ReturningToOrigin`
- `MovingToSafety`

Lorsqu'une division est brisée lors d'un engagement sur une liaison, elle passe d'abord en :

`ReturningToOrigin`

Elle fait demi-tour sur la liaison et retourne vers sa province de départ.

Une fois cette province atteinte, le `RetreatPathfinder` recherche une province arrière sûre et la division passe en :

`MovingToSafety`

### Vainqueur d'un combat sur une liaison

Une division victorieuse non brisée reprend le transit qui avait été suspendu par l'engagement.

Le comportement devient donc :

Winner:
resume current transit

Loser:
reverse current transit
-> return to origin
-> retreat toward safe rear

Les itinéraires futurs restent supprimés après un engagement ; seul le segment interrompu du vainqueur est repris.

### Absence de téléportation

Une division vaincue ne change jamais instantanément de province.

Sa position intermédiaire est conservée grâce au progrès du `TransitState`.

La retraite utilise donc le même système temporel de déplacement que les mouvements militaires ordinaires.

### Capture territoriale

Une division brisée ou en retraite ne peut pas capturer une province simplement parce qu'elle y arrive pendant son repli.

Les changements de contrôle territorial restent réservés aux unités capables d'occuper normalement le territoire.

### Interaction avec le système de retraite existant

Après le retour à la province d'origine :

1. le moteur détecte la fin du transit inverse ;
2. le `RetreatPathfinder` recherche une destination arrière ;
3. un itinéraire de retraite est créé ;
4. la division poursuit automatiquement son repli ;
5. elle quitte l'état `Retreating` une fois arrivée à sa destination finale.

### Tests ajoutés

- vérification que l'inversion d'un `TransitState` conserve la position physique ;
- vérification de l'inversion de l'origine et de la destination ;
- vérification qu'une division brisée sur une liaison retourne vers sa province de départ ;
- vérification que le vainqueur reprend son transit interrompu ;
- vérification du passage de `ReturningToOrigin` vers `MovingToSafety`.

# COMMIT 29ec5fbf1bdff88e094ef4cc2d70b9f754044fce # 

## Itération — Récupération progressive de l'organisation

Les divisions peuvent désormais récupérer progressivement leur organisation après un combat.

Cette évolution permet à une formation brisée de redevenir opérationnelle après une période de repos dans une zone arrière sûre.


### État Broken
`Broken` ne représente pas directement un faible niveau d'organisation.

Il représente une formation ayant rompu au combat et se trouvant dans un état de déroute.

Une division devient `Broken` lorsque son organisation atteint zéro pendant un engagement.

Elle reste `Broken` pendant sa retraite.

Une fois sa retraite terminée dans une province arrière valide, elle quitte immédiatement l'état `Broken`, même si son niveau d'organisation reste très faible.

La faiblesse d'une formation récemment retraitée n'est donc pas représentée par une interdiction artificielle de combattre, mais directement par son faible niveau d'organisation.

Une division remise en ligne trop rapidement pourra ainsi être engagée normalement mais risque de rompre presque immédiatement si elle subit une nouvelle pression ennemie.

### Conditions de récupération

Une division ne récupère son organisation que si :

- elle est stationnée dans une province ;
- elle n'est pas engagée ;
- elle n'est pas en transit ;
- elle n'est pas en retraite ;
- la province est contrôlée par son propre pays ;
- aucune force ennemie capable de combattre n'est présente dans la province ou dans une province adjacente.

Une formation située directement au contact du front ne peut donc pas se réorganiser normalement.

### Tests ajoutés

- récupération progressive dans une province amie sûre ;
- maintien de l'état `Broken` sous le seuil de réorganisation ;
- sortie de l'état `Broken` lorsque le seuil est atteint ;
- absence de récupération lorsqu'une force ennemie se trouve à proximité ;
- absence de récupération pendant un déplacement ;
- limitation de l'organisation à sa valeur maximale.

# COMMIT 72d38c1a27ee5e32c0e5cbdd281a790aa579bf1f # 
## Itération — Terrain des engagements et localisation des combats de rencontre

Le système de combat distingue désormais explicitement les combats ayant lieu dans une province des rencontres entre forces se déplaçant sur une liaison.

### Types d'engagement

Deux types d'engagement sont actuellement représentés :

- `ProvinceBattle`
- `MeetingEngagement`

Un `ProvinceBattle` correspond à un combat ayant lieu directement dans une province.

Un `MeetingEngagement` correspond à la rencontre de deux formations sur une liaison entre deux provinces.

Aucune distinction attaquant/défenseur n'est encore appliquée aux combats de rencontre.

### Terrain de bataille

Chaque engagement possède désormais un `BattleTerrain`.

Pour un combat dans une province :

`BattleTerrain = Province.Terrain`

Pour une rencontre sur une liaison, le terrain dépend de la position exacte du contact entre les deux provinces.

### Calcul du point de rencontre

Le moteur utilise la progression précédente et actuelle des deux divisions afin de déterminer le moment précis où leurs trajectoires se croisent pendant le tick.

La position du contact est représentée par une valeur comprise entre :

0.0 = province A
1.0 = province B

Cette méthode permet de calculer correctement la rencontre même lorsque les deux divisions se déplacent à des vitesses différentes.

### Détermination du terrain sur une liaison

La liaison est actuellement divisée en deux zones abstraites :

0.00 à 0.50 :
terrain de la province A

0.50 à 1.00 :
terrain de la province B

Exemple :

A = Mountain
B = Plains

Contact à 60 % :

BattleTerrain = Plains

Cette abstraction permet d'utiliser les terrains déjà définis pour les provinces sans introduire une nouvelle carte de terrain propre aux liaisons.

### Modificateurs de terrain par type de division

Le terrain affecte désormais la pression de combat produite par chaque division.

Les différents types de formations ne réagissent pas de la même manière au terrain.

Les blindés sont notamment très efficaces en terrain ouvert mais fortement pénalisés dans les montagnes, marais, forêts et zones urbaines.

Exemple de prototype :

Armored + Plains :
BasePressure × 1.15

Armored + Mountain :
BasePressure × 0.45

Infantry + Mountain :
BasePressure × 0.90

Une division disposant d'une puissance de base supérieure peut donc devenir moins efficace qu'une formation plus légère lorsque le terrain lui est défavorable.

### Meeting Engagement

Dans un combat de rencontre :

- aucun camp n'est automatiquement considéré comme attaquant ou défenseur ;
- les deux camps combattent sur le même terrain ;
- chaque division reçoit néanmoins le modificateur correspondant à son propre type.

Le terrain reste donc déterminant sans introduire un avantage défensif artificiel.

### Province Battle

Les combats de province utilisent également les modificateurs de terrain propres aux différents types de divisions.

La distinction attaquant/défenseur et les bonus défensifs seront introduits dans une itération séparée.

### Tests ajoutés

- calcul d'un point de rencontre à 60 % d'une liaison ;
- sélection du terrain de la province correspondant au point de contact ;
- utilisation du terrain de la province lors d'un `ProvinceBattle` ;
- vérification de la forte pénalité des blindés en montagne ;
- vérification que le terrain modifie effectivement la pression organisationnelle produite pendant un combat.

# COMMIT b43fdc5a876f6d12f7934d8dc9350d06296d024e # 

## Itération — Synchronisation physique des Meeting Engagements

Le calcul précis du point de rencontre introduit précédemment est désormais également appliqué à la position réelle des divisions sur une liaison.

### Progression fractionnaire

`TransitState` peut maintenant représenter une progression continue sur une liaison.

`ElapsedHours` et `RemainingHours` utilisent des valeurs fractionnaires, ce qui permet de représenter des positions telles que :

- 55.5 %
- 57.5 %
- 63.27 %

au lieu d'être limité aux positions correspondant à des ticks entiers.

### Synchronisation au point de contact

Lorsqu'un `MeetingEngagement` est détecté, les deux divisions sont désormais repositionnées exactement au point de rencontre calculé.

Exemple :

France :
50 % -> 75 %

Allemagne :
60 % -> 40 %
dans le référentiel commun A -> B.

Point de contact calculé :

55.556 %

Après détection :

France A -> B :
Progress = 55.556 %

Allemagne B -> A :
Progress = 44.444 %

Les deux valeurs représentent exactement le même emplacement physique.

### Pause de l'engagement

Une fois leur progression synchronisée, les deux formations sont mises en pause par leur entrée dans l'engagement.

Elles ne conservent donc plus artificiellement la position atteinte à la fin du tick après avoir dépassé leur véritable point de rencontre.

### Retraite après un combat sur liaison

`TransitState.Reverse()` prend désormais correctement en charge les positions fractionnaires.

Une division vaincue peut faire demi-tour depuis le point exact du combat sans téléportation ou perte de précision.

### Limite temporelle actuelle

La simulation reste basée sur des ticks horaires.

La position du contact est calculée à l'intérieur du tick, mais la consommation de carburant du mouvement reste actuellement traitée à l'échelle du tick complet.

Une éventuelle résolution sous-horaire des événements sera étudiée ultérieurement.

### Maintenance du dépôt

Un fichier `.gitignore` a été ajouté afin d'exclure les artefacts de compilation .NET.

Les dossiers `bin/` et `obj/` précédemment suivis par Git ont été retirés de l'index tout en restant disponibles localement.

# COMMIT 3722d32f4f1740478a7e8f3247493d80e478d1e2 #
## Itération — Identification des attaquants et défenseurs

Les engagements ayant lieu dans une province peuvent désormais distinguer les forces attaquantes des forces défenseuses lorsque l'origine du combat est connue.

### EngagementRole

Chaque participant peut désormais posséder l'un des rôles suivants :

- `None`
- `Attacker`
- `Defender`

Les rôles sont stockés directement dans l'`Engagement`.

### Province Battle

Lorsqu'une division termine son mouvement dans une province contenant déjà une force ennemie stationnaire :

- le pays de la formation arrivante constitue le camp attaquant ;
- le pays de la formation déjà stationnée constitue le camp défenseur.

Les autres divisions appartenant à ces mêmes pays héritent du rôle correspondant.

Cette approche évite de considérer automatiquement toute division arrivée pendant le tick comme attaquante, notamment lorsqu'un renfort du défenseur arrive simultanément.

### Meeting Engagement

Les engagements ayant lieu sur une liaison restent symétriques.

Aucun participant à un `MeetingEngagement` n'est automatiquement considéré comme attaquant ou défenseur.

Leur rôle reste :

`EngagementRole.None`

### Provenance des rôles

`SimulationEngine` conservait déjà la liste des divisions ayant terminé un transit pendant le tick.

Cette information est désormais transmise à `EngagementSystem` afin de distinguer une formation venant d'entrer dans la province d'une formation déjà présente.

Le rôle n'est donc pas déduit arbitrairement du propriétaire ou du contrôleur de la province.

### Cas sans historique de mouvement

Lorsque plusieurs divisions ennemies sont directement présentes dans une même province sans qu'une arrivée puisse être identifiée, aucun rôle artificiel n'est attribué.

Cela permet notamment aux scénarios de tests construits directement dans une province de rester neutres.

### Renforts

Les renforts rejoignant une bataille de province héritent du rôle déjà associé à leur pays lorsque celui-ci est connu.

### Effets sur le combat

Cette itération introduit uniquement l'identification des rôles.

Aucun bonus ou malus de combat n'est encore associé à `Attacker` ou `Defender`.

Les effets défensifs, retranchements et autres modificateurs seront introduits séparément.

### Tests ajoutés

- une division arrivant dans une province ennemie est identifiée comme attaquante ;
- une division ennemie déjà stationnée est identifiée comme défenseuse ;
- un `MeetingEngagement` ne possède aucun attaquant ou défenseur ;
- un combat créé sans historique d'arrivée ne reçoit pas de rôles arbitraires.


# COMMIT 4c8d3a52bf4e4662d52dbec8097873c0165ea1b0 # 
## Itération — Première représentation physique de la composition des divisions

Le modèle des divisions commence à évoluer d'un système reposant principalement sur des types abstraits vers une représentation physique de leur composition.

### DivisionComposition

Chaque division possède désormais une `DivisionComposition`.

La première version représente quatre éléments :

- manpower ;
- infantry equipment ;
- artillery ;
- tanks.

Ces catégories constituent volontairement une première abstraction et seront enrichies ultérieurement.

### StrengthPool

Chaque composant est représenté par un `StrengthPool`.

Un pool distingue :

Authorized

la quantité théorique correspondant à l'effectif ou à la dotation normale de la division ;

Current

la quantité réellement disponible.

Il expose également :

Missing

et :

AvailabilityRatio

afin de représenter simplement le niveau de complétude d'une formation.

### Pertes

`ApplyLoss()` retire une quantité d'un pool sans jamais permettre de valeur négative.

La méthode retourne la perte réellement appliquée.

Une perte supérieure aux effectifs disponibles ramène donc simplement le pool à zéro.

### Renforts

`Reinforce()` permet de réintroduire du personnel ou du matériel.

La quantité présente ne peut jamais dépasser la dotation autorisée.

Cette mécanique constituera plus tard le point de connexion avec les systèmes de remplacement, de production et de logistique.

### Compatibilité avec DivisionType

`DivisionType` reste actuellement présent car les systèmes existants de mouvement, consommation de carburant et combat l'utilisent encore.

Un `PrototypeDivisionCompositionFactory` fournit temporairement une composition par défaut aux types :

Infantry
Motorized
Armored

afin de conserver la compatibilité avec les scénarios et tests existants.

Ces compositions provisoires ne constituent pas encore des données historiques ou définitives.

### Composition explicite

Une division peut désormais recevoir directement une composition spécifique lors de sa création.

Il devient donc possible de représenter des formations ayant une structure différente même lorsqu'elles partagent encore le même `DivisionType`.

### Effets sur le combat

La composition physique n'influence pas encore la résolution des combats.

Cette séparation est volontaire : cette itération introduit uniquement le modèle de données nécessaire au futur système de combat physique.

### Tests ajoutés

Les tests vérifient notamment :

- l'initialisation à l'effectif théorique ;
- l'impossibilité d'obtenir une quantité négative ;
- l'impossibilité de dépasser la dotation autorisée ;
- l'application correcte des pertes ;
- l'application correcte des renforts ;
- l'utilisation d'une composition explicite par une division ;
- la conservation de la compatibilité avec les types de divisions existants.


# COMMIT 089611517d8a4ae64949e57e7e85fb42936724c7 # 
## Itération — Puissance de combat dérivée de la composition physique

La puissance de base d'une division n'est désormais plus déterminée directement par son `DivisionType`.

Elle est dérivée de sa composition physique actuelle.

### CombatPowerProfile

La puissance brute d'une formation est séparée en plusieurs composantes :

- `SmallArms`
- `Artillery`
- `Armored`

La propriété `Total` représente pour l'instant la somme de ces composantes et peut être utilisée par le système de combat existant.

Cette séparation prépare des interactions futures spécifiques au terrain, à l'armure, à l'antichar et aux différentes catégories de munitions.

### Puissance des armes légères

La contribution `SmallArms` dépend du nombre d'équipements d'infanterie réellement utilisables.

Le nombre utilisable est actuellement limité par le personnel disponible.

Une formation possédant davantage de fusils que d'hommes ne bénéficie donc pas de la puissance des armes sans opérateurs disponibles.

### Artillerie et chars

L'artillerie et les chars produisent une puissance propre en fonction de leur quantité présente dans la division.

Leur efficacité est également provisoirement modulée par la disponibilité globale du personnel afin de représenter la nécessité de disposer d'équipages.

### Disparition du BaseCombatPressure par type

Les anciennes valeurs :

Infantry = 6
Motorized = 7.5
Armored = 10

ne déterminent plus directement la puissance de base.

Une division blindée est désormais puissante parce qu'elle possède réellement des chars, de l'artillerie et du personnel.

### Pertes matérielles

Les valeurs `Current` des `StrengthPool` influencent immédiatement la puissance calculée.

Une division passant de :

180 tanks

à :

90 tanks

voit donc naturellement diminuer sa composante blindée sans changer de `DivisionType`.

### Pertes humaines

La réduction du manpower diminue également la capacité à employer les armes et équipements présents.

Cette représentation des équipages reste provisoire et sera raffinée lorsque le modèle distinguera davantage les différentes fonctions du personnel.

### Intégration au combat

Le système de combat utilise désormais :

Composition
→ Raw Combat Power
→ Fuel Effectiveness
→ Terrain Modifier
→ Effective Combat Pressure

Les pertes physiques ne sont pas encore générées automatiquement par les combats.

La composition influence donc déjà le résultat d'une bataille, mais elle n'est pas encore modifiée par celle-ci.

### Compatibilité temporaire

`DivisionType` reste utilisé par plusieurs systèmes existants :

- mouvement ;
- consommation de carburant ;
- modificateurs globaux de terrain.

Ces dépendances seront progressivement remplacées par des propriétés dérivées de la composition.

### Limites actuelles

- les coefficients de puissance sont provisoires ;
- le terrain affecte encore toute la division via `DivisionType` ;
- les munitions ne modifient pas encore la puissance ;
- aucune distinction entre modèles individuels de chars, canons ou armes n'existe ;
- les pertes physiques de combat ne sont pas encore calculées ;
- le personnel spécialisé et les équipages ne sont pas encore représentés.

# COMMIT be06ab7157d4c772adefc0077e0cb6d7952bab4c # 
## Itération — Modificateurs de terrain par composante de combat

Le terrain n'est désormais plus appliqué globalement à une division selon son `DivisionType`.

Il affecte séparément les différentes composantes de sa puissance de combat.

### TerrainCombatModifiers

Chaque terrain définit actuellement trois coefficients :

- SmallArms
- Artillery
- Armored

Exemple pour la montagne :

SmallArms = 0.90
Artillery = 0.75
Armored = 0.45

Les valeurs restent provisoires et servent actuellement à établir le comportement du modèle.

### Application composante par composante

Le `CombatPowerProfile` brut issu de la composition est transformé par le terrain avant le calcul de la pression finale.

Exemple :

SmallArms = 2.50
Artillery = 1.08
Armored = 6.30

en montagne devient approximativement :

SmallArms = 2.25
Artillery = 0.81
Armored = 2.84

La puissance totale effective résulte ensuite de la somme de ces composantes.

### Disparition du terrain basé sur DivisionType

`DivisionType` ne détermine plus directement l'effet du terrain sur la puissance de combat.

Deux divisions possédant le même `DivisionType` mais des compositions différentes peuvent désormais réagir différemment au même terrain.

### Formations mixtes

Une formation contenant à la fois de l'infanterie, de l'artillerie et des chars ne reçoit plus un malus global de formation blindée.

Chaque composante conserve son comportement propre.

Cela permet aux formations mixtes de produire naturellement des résultats différents sans nécessiter de nouveaux types de divisions.

### Meeting Engagement et Province Battle

Les deux types d'engagement continuent d'utiliser le `BattleTerrain` déjà déterminé par le moteur.

La différence réside uniquement dans la manière dont ce terrain agit sur les composantes physiques de chaque formation.

### Compatibilité

`DivisionType` reste actuellement utilisé par :

- le mouvement ;
- la consommation de carburant ;
- l'efficacité liée au carburant.

Son rôle dans le calcul direct du terrain de combat est supprimé.

### Limites actuelles

- les coefficients de terrain restent provisoires ;
- le carburant affecte encore globalement toute la puissance de la division ;
- les munitions ne sont pas encore différenciées par catégorie ;
- SmallArms, Artillery et Armored restent des catégories agrégées ;
- l'effet du rôle Attacker/Defender n'est pas encore appliqué à la résolution du combat.


# COMMIT 58a9c4a9456e2c1193a8568fb9ab8cd00db7432f #
## Itération — Consommation et effets du carburant dérivés de la composition

Le carburant utilisé pendant un combat n'est désormais plus déterminé directement par `DivisionType`.

La consommation est dérivée des équipements réellement présents dans la division.

### Trucks

La composition physique représente désormais également les camions.

Les camions ne produisent pas directement de puissance de feu, mais contribuent à la consommation de carburant et prépareront les futurs systèmes de mobilité et de logistique.

### Demande de carburant

Le moteur calcule une demande de carburant de combat à partir des quantités actuellement disponibles de :

- trucks ;
- artillery ;
- tanks.

Chaque catégorie possède une consommation provisoire propre.

La perte de véhicules ou de chars réduit donc naturellement la consommation future de la formation.

### Personnel disponible

La demande de carburant est modulée par la disponibilité du personnel.

Du matériel sans équipage ne produit ni puissance de combat normale ni consommation opérationnelle complète.

### Fuel Satisfaction

La quantité réellement consommée est comparée à la demande de carburant.

Le ratio obtenu est appelé `fuelSatisfaction`.

Une satisfaction de :

1.0

signifie que toute la demande a été fournie.

Une satisfaction de :

0.0

signifie qu'aucun carburant demandé n'a pu être fourni.

### Effets composante par composante

Le manque de carburant n'affecte plus toute la division uniformément.

Les effets actuels à zéro carburant sont approximativement :

SmallArms = 95 % de l'efficacité normale
Artillery = 70 %
Armored = 20 %

Les chars sont donc beaucoup plus sensibles au manque de carburant que l'infanterie à pied.

### Suppression de la dépendance au DivisionType

Les anciennes méthodes déterminant :

- le carburant de combat par type ;
- l'efficacité minimale par type ;

ont été supprimées.

La consommation et l'effet du carburant sont désormais dérivés de la composition physique et des composantes de puissance.

### Chaîne de calcul du combat

La pression de combat suit désormais :

Composition
→ CombatPowerProfile brut
→ modificateurs de terrain par composante
→ calcul de la demande de carburant
→ satisfaction de la demande
→ modificateurs de carburant par composante
→ pression de combat totale

### Compatibilité temporaire

`DivisionType` reste encore utilisé pour le mouvement et sa consommation de carburant.

La consommation de déplacement sera migrée ultérieurement vers un modèle dérivé de la composition.

### Limites actuelles

- toutes les catégories utilisent encore un réservoir commun ;
- aucune priorité de distribution du carburant entre équipements n'existe ;
- les camions sont encore représentés comme une catégorie agrégée ;
- la consommation de déplacement dépend encore de `DivisionType` ;
- les valeurs de consommation et les coefficients d'efficacité restent provisoires.


# COMMIT 9db0f034ad61f964f34afb66a88283ad737e02aa  #
## Itération — Pertes humaines physiques au combat

Le combat commence désormais à produire des pertes physiques persistantes en plus des pertes d'organisation.

### PersonnelPool

Le manpower d'une division n'est plus représenté par un simple `StrengthPool`.

Le nouveau `PersonnelPool` distingue :

- personnel actuellement apte au combat ;
- tués au combat ;
- blessés actuellement indisponibles ;
- nombre cumulé de blessés ;
- disparus ou prisonniers.

### KIA et WIA

Les pertes causées directement par les combats sont actuellement réparties entre :

Killed In Action
Wounded In Action

La proportion initiale est calibrée autour des ordres de grandeur historiques de la Seconde Guerre mondiale.

Les disparus et prisonniers ne sont pas générés par le feu normal : ils seront liés ultérieurement aux retraites, encerclements et redditions.

### Sources des pertes

La capacité à produire des pertes humaines dépend séparément de :

SmallArms
Artillery
Armored

L'artillerie reçoit actuellement une pondération supérieure afin de refléter son importance historique dans la production des pertes sur les champs de bataille de la Seconde Guerre mondiale.

### Calibration générale

Le coefficient de pertes initial est choisi afin qu'un affrontement soutenu entre formations comparables produise un ordre de grandeur proche des taux historiques observés pour une division en ligne.

Les combats beaucoup plus intenses devront pouvoir atteindre les taux constatés lors des journées de combat sévère.

### Application simultanée

Toutes les pertes d'une heure sont calculées avant leur application.

Les deux camps combattent donc avec l'état qu'ils possédaient au début du tick.

### Blessés

Les blessés quittent immédiatement le manpower disponible mais ne sont pas considérés comme des pertes permanentes.

Le système permet déjà leur retour au service via `ReturnWoundedToDuty()`.

La durée de récupération et le risque de mort des blessures ne sont pas encore simulés.

### Limites actuelles

- les coefficients restent une première calibration ;
- le hasard statistique n'est pas encore introduit ;
- les blessures ne possèdent pas encore de gravité ;
- la qualité du service médical n'est pas encore prise en compte ;
- les MIA/POW seront calculés lors des retraites et redditions ;
- les pertes matérielles seront traitées séparément afin de distinguer matériel endommagé, détruit, abandonné et capturé.


# COMMIT 3aab73e386013d486391fd9ef0821e68c303196b # 
## Itération — Pertes blindées et équipages

Le système de pertes physiques représente désormais les premiers dommages matériels au combat.

Cette première version se concentre volontairement sur les chars.

### TankPool

Les chars ne sont plus représentés par un simple `StrengthPool`.

Le nouveau `TankPool` distingue :

- `Operational`
- `Damaged`
- `Destroyed`

`Destroyed` représente un cumul historique tandis que `Operational` et `Damaged` décrivent les véhicules actuellement détenus par la division.

### Chars endommagés

Un char endommagé reste physiquement présent dans la formation mais cesse de contribuer :

- à la puissance blindée ;
- à la consommation normale de carburant de combat.

Une future mécanique permettra leur réparation.

### Chars détruits

Un char détruit quitte définitivement l'inventaire actuel de la division.

Les remplacements futurs pourront restaurer la dotation opérationnelle sans effacer le compteur historique des véhicules détruits.

### Pertes fractionnaires

Les pertes matérielles attendues peuvent être inférieures à une unité par heure.

Le moteur conserve donc des accumulateurs fractionnaires.

Exemple :

0.20 char détruit attendu par heure

Après plusieurs ticks, l'accumulation produit une destruction physique réelle.

Cette méthode permet de conserver un moteur déterministe sans supprimer les événements rares par arrondi.

### Sources des pertes blindées

La première version considère :

- `Armored` comme principale source de pertes antichars ;
- `Artillery` comme source secondaire de dégâts et destructions ;
- `SmallArms` comme incapable de détruire directement les chars.

Une future composante `AntiTank` affinera fortement ce modèle.

### Équipages

Les chars touchés peuvent désormais produire des pertes humaines parmi leurs équipages.

Un char détruit présente un risque beaucoup plus important pour son équipage qu'un char seulement endommagé.

Une perte de char ne signifie cependant jamais automatiquement la mort de tout son équipage.

### Prévention du double comptage

Les équipages affectés aux chars sont retirés du manpower soumis au calcul général des pertes humaines.

Les pertes d'équipage sont ensuite calculées séparément à partir des dommages réels subis par les chars.

### Limites actuelles

- les équipages restent stockés dans le `PersonnelPool` global ;
- la réaffectation de nouveaux équipages est encore implicite ;
- aucune distinction entre modèles de chars n'existe ;
- la taille d'équipage est provisoirement fixée à cinq personnes ;
- les chars endommagés ne sont pas encore réparés automatiquement ;
- les véhicules abandonnés ou capturés ne sont pas encore représentés ;
- les canons, camions et équipements d'infanterie utilisent encore `StrengthPool`.

# COMMIT f383b3d304d08b29e0c0c6fe663774e32847c69d #
## Itération — Premier client graphique Avalonia

Un premier client graphique desktop a été ajouté au prototype WoF.

### WoF.Client

Un nouveau projet `WoF.Client` utilisant Avalonia affiche désormais l'état du moteur de simulation.

Le client référence directement `WoF.Simulation` et n'implémente aucune logique militaire propre.

### Carte prototype

Un scénario fictif composé de neuf provinces permet de visualiser :

- les provinces ;
- leurs connexions ;
- leur terrain ;
- leur contrôleur ;
- les divisions présentes.

Les coordonnées d'affichage sont conservées dans le client et ne font pas partie du modèle `Province`.

### Divisions

Les divisions françaises et allemandes sont représentées directement sur la carte.

Lorsqu'une division est en transit, sa position graphique est interpolée entre la province d'origine et la province de destination à partir de `Transit.Progress`.

La position visuelle correspond donc à la position calculée par le moteur.

### Commandement

Le joueur peut :

- sélectionner une division française ;
- sélectionner une province ;
- donner un ordre de mouvement ;
- faire avancer la simulation d'une heure ;
- réinitialiser le scénario.

Les ordres utilisent directement `SimulationEngine.TryOrderMoveTo()`.

### Inspection

Le panneau latéral affiche notamment :

- état opérationnel ;
- position ;
- organisation ;
- carburant ;
- manpower disponible ;
- KIA cumulés ;
- WIA indisponibles.

### Objectif

Cette interface n'a pas encore vocation à représenter l'apparence finale du jeu.

Elle constitue un visualisateur interactif permettant de tester et observer directement les mécaniques du moteur de simulation.

### Limites actuelles

- carte en graphe simplifiée ;
- aucune génération procédurale ;
- aucune caméra ou zoom ;
- pas de multisélection ;
- pas de véritable système graphique de pions militaires ;
- pas encore d'affichage spécifique des engagements ;
- le client lit encore directement les objets publics du moteur.


# COMMIT 56bbc54b6f2ca16db95ef09cede22bf0001781ff #
## Itération — Visualisation des engagements, dépôts et commandement des deux camps

Le client graphique Avalonia permet désormais d'observer plus clairement le déroulement des combats et de commander l'un ou l'autre camp.

### Commandement des deux camps

L'interface permet maintenant de choisir le camp commandé.

Le sélecteur de divisions se met à jour en fonction du pays sélectionné, et il est également possible de sélectionner directement une division sur la carte, ce qui bascule automatiquement le commandement sur son camp.

### Dépôts

Le scénario prototype contient désormais des dépôts de ravitaillement visibles sur la carte.

Chaque dépôt possède :

- une province ;
- un stock de carburant ;
- un débit de transfert horaire.

Ces dépôts sont ajoutés au moteur de simulation et peuvent ravitailler les divisions stationnaires connectées par le réseau logistique.

### Marqueurs de bataille

Les engagements sont maintenant visibles directement sur la carte :

- une bataille en province est affichée par un marqueur au-dessus de la province ;
- un engagement sur liaison est affiché par un marqueur positionné au point moyen des unités engagées sur cette liaison.

### Informations enrichies

L'inspecteur latéral affiche toujours l'état général d'une unité, avec en plus un meilleur suivi du matériel blindé :

- chars opérationnels ;
- chars endommagés ;
- chars détruits.

L'inspection d'une province indique également si un dépôt s'y trouve.

### Objectif

Cette itération renforce la valeur du prototype comme outil d'observation du moteur :

- visualiser les combats ;
- tester le ravitaillement ;
- observer le comportement des deux camps ;
- déboguer plus facilement les situations de mouvement et d'engagement.

## Correction — Détection des rencontres lors d'une arrivée

Un cas limite permettait précédemment à deux divisions ennemies de se traverser sur une liaison.

Le problème apparaissait lorsqu'une division terminait son mouvement vers une province pendant le même tick qu'une division ennemie quittait cette province dans la direction opposée.

### Cause

Une division atteignant 100 % de progression supprimait immédiatement son `TransitState`.

La détection des `MeetingEngagements` intervenant ensuite, le moteur ne possédait plus la trajectoire de cette division et ne pouvait plus détecter le croisement.

### Nouvelle séquence

La finalisation des arrivées est désormais séparée du déplacement.

Le tick suit maintenant l'ordre :

1. avance des mouvements ;
2. détection des engagements sur liaison ;
3. finalisation des arrivées restantes ;
4. détection des engagements en province.

Une division peut donc temporairement posséder un transit terminé (`Progress = 1.0`) jusqu'à la fin de la phase de détection des collisions.

### Résultat

Une division proche de sa destination ne peut plus traverser une unité ennemie quittant cette destination pendant le même tick.

Le point exact de rencontre déjà calculé par le moteur est utilisé pour synchroniser les deux formations avant la création du `MeetingEngagement`.


# COMMIT dfecee58e228b3eb220d27f144a5dc4bed786a2d # 

Un bug sur l'interface graphique avalonia faisait que l'UI de l'engagement divisions était tout en noir, rendant les valeurs invisibles, 
un premier commit révélant certaines valeurs (terrain, pourcentage de l'avancée entre les deux terrains (interengagements))

Egalement, en testant l'interface Avalonia, cela a révélé un bug coté code, lorsqu'un engagement avait lieu en 
interprovince et qu'une division tierce croisait le chemin de cet engagement, elle ne s'engageait pas dans le combat en question, cela a été géré par 
- AddReinforcementsToTransitEngagements() 

Qui gère ce nouveau cas précisément 


# COMMIT 2c5da9200ec1faad6abd78b065c10a3101efd62a #
## Itération — Battle Ledger : historique des batailles

Cette itération introduit les premières fondations d'un registre historique des engagements militaires.

### Captures initiales

Lorsqu'une division rejoint une bataille, le moteur enregistre un `ParticipantBattleSnapshot` contenant une copie de ses statistiques à cet instant.

Les valeurs suivies incluent :
- manpower disponible ;
- KIA et WIA cumulés ;
- disparus ou prisonniers ;
- chars opérationnels, endommagés et détruits ;
- organisation ;
- carburant.

### Rapports individuels

À la fin d'un engagement, un `ParticipantBattleReport` est produit pour chaque division participante.

Il permet de connaître les pertes propres à cette bataille en comparant les compteurs cumulés au début et à la fin de la participation.

### Renforts

Les divisions rejoignant un engagement déjà commencé possèdent leur propre heure d'arrivée et leur propre état initial.

Les pertes antérieures à leur entrée ne sont pas attribuées à cette bataille.

### BattleReport

Chaque bataille terminée produit un rapport contenant :
- son identifiant ;
- son type ;
- son lieu et son terrain ;
- ses heures de début et de fin ;
- son issue ;
- la liste des participants et leurs pertes.

### BattleHistory

Les rapports sont archivés dans `BattleHistory`.

Ils restent consultables indépendamment de l'évolution ultérieure des divisions.

Accès depuis le moteur : `SimulationEngine.Engagements.History.Reports`.

L'heure courante est transmise explicitement à l'ajout de chaque participant et
au traitement des engagements. Un nouvel appel pour un participant déjà présent
ne remplace ni son snapshot initial ni son heure d'entrée.

Les snapshots finaux sont capturés après l'application des conséquences du
combat, avant la retraite, le ravitaillement et la récupération d'organisation.
Les rapports ne conservent aucune référence aux divisions ou à leurs pools :
les identités sont copiées sous forme de noms et d'identifiants, et les
statistiques sous forme de valeurs. La collection des participants est copiée
et exposée en lecture seule. Chaque engagement ne peut être archivé qu'une fois.

### Compteurs et variations

- `Killed` : différence de `KilledInAction` ;
- `Wounded` : différence de `TotalWoundedInAction`, indépendante du retour des blessés ;
- `MissingOrCaptured` : différence du cumul des disparus/prisonniers ;
- `TanksDestroyed` : différence du cumul des chars détruits ;
- `DamagedTanksChange` : variation nette du stock endommagé, qui peut être négative après réparation.

La variation du manpower, de l'organisation ou des stocks ne constitue pas un
compteur brut de pertes : les soins, renforts et réparations peuvent modifier
ces valeurs indépendamment des pertes subies.

### Tests du Battle Ledger

- copie des statistiques sans référence aux pools vivants ;
- exclusion des pertes antérieures et utilisation des WIA cumulés après soins ;
- snapshots et heures propres aux renforts en province et sur liaison, dans les deux sens ;
- interception d'un renfort avant son arrivée et sa capture territoriale ;
- troisième participant rejoignant une rencontre pendant son tick de création ;
- conservation du snapshot lors d'un ajout répété ;
- archivage avec le vainqueur, ou sans vainqueur, et les heures du moteur ;
- capture avant la récupération post-combat ;
- indépendance des engagements successifs et immuabilité des rapports ;
- copie défensive des collections et refus des doubles archivages ;
- distinction entre stock endommagé et dommages bruts.

### Limites

- historique conservé uniquement en mémoire ;
- aucune sauvegarde sur disque ;
- aucun écran de consultation dans Avalonia ;
- pas encore de journal détaillé de chaque heure ;
- distinction des dommages matériels bruts et des variations de stock à développer ;
- l'attribution précise des pertes infligées à une division ennemie n'est pas encore disponible.

# COMMIT e7a472ad2297a80040d204f4d045fd2462ed8af3 # 

## Itération A — Fondations des nouvelles fondations d'architecture des troupes 

### Objectif

Introduire une organisation militaire hiérarchique
Division → Battalion → Company, en préparation du
futur moteur de combat tactique.

### Fonctionnalités

- Création des classes Battalion et Company.
- Classification des formations par BattalionType et CompanyType.
- Rattachement de bataillons aux divisions.
- Rattachement de compagnies aux bataillons.
- Navigation dans la hiérarchie militaire.
- Protection contre les rattachements multiples.
- Vérification de l'unicité des identifiants au sein d'un parent.
- Collections accessibles en lecture seule.
- Tests de construction d'une hiérarchie de grande taille.

### Architecture

Division conserve les ordres stratégiques.

Battalion constituera l'unité tactique principale.

Company représentera les composantes du bataillon
et recevra ultérieurement ses ressources physiques.

### Compatibilité

Le système de combat actuel reste inchangé.

DivisionComposition demeure temporairement la source
de vérité des ressources, jusqu'à la migration
prévue dans l'itération B.

### Limites

- Aucun effectif attribué aux compagnies.
- Aucun équipement attribué aux compagnies.
- Pas encore de transfert de formations.
- Pas de rattachement opérationnel temporaire.
- Pas de déploiement tactique.
- Pas de combat au niveau du bataillon.
- Aucun benchmark de performance représentatif
  du futur moteur de combat.

# COMMIT 3e69e04e0daddca2ca2d3f12043165762585ed7a #
## Itération B1 — Hierarchical Resource Accounting

### Objectif
Introduire les ressources physiques des compagnies et
la comptabilité hiérarchique des formations militaires.

### Fonctionnalités
- Création de CompanyComposition.
- Réutilisation des PersonnelPool, StrengthPool et TankPool.
- Attribution de ressources propres aux compagnies.
- Introduction de FormationResourceTotals.
- Agrégation des ressources des compagnies vers les bataillons.
- Agrégation des ressources des bataillons vers les divisions.
- Captures de totaux immuables.
- Protection contre le partage d'une composition physique.
- Détection des compagnies sans composition renseignée.
- Tests des pertes et de leur répercussion dans les totaux.

### Limites
- Comptabilité hiérarchique expérimentale.
- DivisionComposition reste utilisée par le combat actuel.
- Pas encore de migration des pertes de combat au niveau compagnie.
- Aucun modèle de personnel par fonction militaire.
- Aucun inventaire détaillé des armes.
- Aucun benchmark de performance tactique.

### Prochaine étape
B2 : préparer la migration contrôlée des ressources
divisionnaires vers la hiérarchie sans duplication.

# COMMIT cc141c43834b9fc681abf56b31fd40e6fa98736c #
## Itération B2.1 — Unified Resource Reading

### Objectif

Découpler les calculs militaires de l'emplacement
physique des ressources.

### Modifications

- FormationResourceTotals accepte DivisionComposition
  et CompanyComposition.
- Mutualisation de la capture des ressources.
- Ajout de Division.GetCurrentResourceTotals().
- Adaptation du calcul de puissance militaire.
- Adaptation du calcul de demande en carburant.
- EngagementSystem utilise les ressources agrégées
  pour les calculs de puissance et de carburant.
- Conservation des coefficients existants.
- Tests de compatibilité et de non-régression.

### Limites

- DivisionComposition reste la source physique active.
- Les pertes de combat ne sont pas encore réparties
  entre les compagnies.
- Le Battle Ledger et l'UI utilisent encore les
  accès existants qui seront migrés ensuite.
- Pas encore d'activation du modèle hiérarchique.

### Prochaine étape

B2.2 — Application des pertes et des modifications
de ressources aux compagnies, sans duplication.

# COMMIT 13a3a416e13f4e17edebe535d06c61b1129ef036 #

## Itération B2.2 — Hierarchical Personnel Loss Distribution

### Objectif

Permettre la répartition des pertes humaines calculées
pour une division entre ses compagnies.

### Fonctionnalités

- Ajout de HierarchicalPersonnelLossApplier.
- Répartition proportionnelle des pertes humaines.
- Attribution séparée des KIA, WIA et disparus/capturés.
- Gestion déterministe des arrondis.
- Conservation exacte des pertes entières.
- Validation globale avant toute mutation physique.
- Rejet des pertes impossibles et des formations incomplètes.
- Retour des allocations par bataillon et compagnie.
- Tests de répartition, de cohérence et de non-régression.

### Architecture

Les pertes sont appliquées aux PersonnelPool des compagnies.

Les totaux des bataillons et divisions sont recalculés
par agrégation des ressources de leurs subordonnés.

### Limites

- Le service n'est pas encore connecté au combat actuel.
- DivisionComposition reste la source active dans Avalonia.
- La répartition proportionnelle est provisoire.
- L'exposition tactique des compagnies n'est pas encore simulée.
- Les pertes de chars et de matériel ne sont pas encore migrées.

### Suite prévue

B2.2b : répartition du matériel et des pertes de chars,
avec conservation des accumulations fractionnaires.

B2.3 : activation contrôlée de la source de ressources
hiérarchique dans le combat, l'interface et le Battle Ledger.


# COMMIT 7027cb69722585c358c712dfa26cb4fd413e7d52 # 

## Itération B2.2b — Hierarchical Tank Loss Accounting

### Objectif
Permettre la répartition des pertes de chars entre
les compagnies sans perdre la comptabilité fractionnaire.

### Fonctionnalités
- Ajout de TankPool.ApplyResolvedLosses().
- Ajout de HierarchicalTankLossApplier.
- Accumulation fractionnaire par division.
- Conversion en pertes matérielles entières.
- Répartition déterministe entre les compagnies.
- Distinction chars opérationnels, endommagés et détruits.
- Validation préalable des stocks et compositions.
- Conservation des anciens systèmes de combat.
- Tests d'accumulation et de conservation des ressources.

### Limites
- Service non connecté à EngagementSystem.
- Politique de répartition provisoire.
- Pas encore de sauvegarde de l'accumulateur fractionnaire.
- Pas encore de pertes localisées selon l'exposition tactique.
- Pas encore de répartition des autres équipements.

### Prochaine étape
B2.2c : pertes et renforts des équipements ordinaires.


# COMMIT ee215f3694d496449419b3d57b9b06723e8ccd8f # 

## Itération B2.2c — Hierarchical Equipment Loss Accounting

### Objectif
Introduire la comptabilité des pertes d'équipements
ordinaires dans la hiérarchie militaire.

### Fonctionnalités
- Ajout de EquipmentLossReport.
- Ajout de HierarchicalEquipmentLossApplier.
- Répartition des pertes d'armes d'infanterie.
- Répartition des pertes d'artillerie.
- Répartition des pertes de camions.
- Répartition proportionnelle et déterministe.
- Validation de toutes les demandes avant mutation.
- Conservation exacte des quantités entières.
- Retour des allocations par compagnie.
- Tests de cohérence et de non-régression.

### Limites
- Le service n'est pas connecté au combat actuel.
- La répartition reste provisoirement proportionnelle.
- Les renforts ne sont pas encore liés à une source physique.
- Les stocks divisionnaires historiques restent actifs.
- Pas encore de simulation tactique du matériel.

### Suite
B2.2d : gestion des renforts et transferts de ressources.

B2.3 : raccordement de la comptabilité hiérarchique
au moteur de combat, au Battle Ledger et à Avalonia.

# COMMIT b46c4e4319d51b523afccc2db76fbb960948b04b # 

## Itération B2.2d — Reinforcement Resource Transfers

### Objectif

Introduire des renforts militaires provenant d'une réserve
identifiée, sans création ni duplication de ressources.

### Architecture

Ajout du module Military/Reinforcements.

- ReinforcementCargo : quantités transférables.
- ReinforcementReserve : stock physique de renforts.
- ReinforcementTransferService : validation et transfert.
- ReinforcementTransferReceipt : bilan du transfert.

### Fonctionnalités

- Transfert de personnel vers une compagnie.
- Transfert d'armes d'infanterie.
- Transfert de pièces d'artillerie.
- Transfert de chars opérationnels.
- Transfert de camions.
- Débit du stock de la réserve.
- Contrôle de la capacité d'accueil de la compagnie.
- Rejet des ressources insuffisantes.
- Validation complète avant mutation des stocks.
- Conservation des quantités transférées.
- Tests des transferts et des demandes impossibles.

### Principes

Les ressources des compagnies restent la source de vérité
du modèle hiérarchique.

Un renfort reçu par une compagnie augmente automatiquement
les totaux calculés de son bataillon et de sa division.

Les compteurs historiques de pertes ne sont pas effacés
lors d'un renforcement.

### Limites

- Transferts comptables immédiats uniquement.
- Réserves non géolocalisées.
- Pas de convois ni de délais de transport.
- Pas encore de transferts directs entre compagnies.
- Pas de production ni de recrutement de nouveaux stocks.
- Aucun raccordement au système de combat actuel.
- Pas de sauvegarde ou persistance des réserves.
- Le moteur reste séquentiel pour les mutations de stocks.

### Prochaine étape

B2.3 — Activation contrôlée des ressources hiérarchiques
dans le moteur de combat, le Battle Ledger et l'interface.

Un seul modèle de stockage physique devra être actif
pour chaque division.

# COMMIT 2f7138aad35f171ee61f2dd3eb6c7a2a122ebde5 # 

## Itération B2.3 — Hierarchical Resources Integration

### Objectif
Activer la comptabilité hiérarchique dans le moteur
de combat tout en préservant la compatibilité Legacy.

### Fonctionnalités
- DivisionResourceMode : Legacy et Hierarchical.
- Activation explicite des ressources hiérarchiques.
- Vérification de l'égalité des stocks à l'activation.
- Lecture unifiée des ressources actives.
- Application des pertes humaines à la source active.
- Application des pertes de chars à la source active.
- Conservation de l'accumulateur fractionnaire des chars.
- Adaptation de EngagementSystem.
- Adaptation de ParticipantBattleSnapshot.
- Adaptation de l'affichage des ressources dans Avalonia.
- Tests de combat entre divisions Legacy et Hierarchical.
- Tests de non-modification des stocks inactifs.

### Architecture
Division centralise l'accès aux ressources actives.

En mode Legacy :
- DivisionComposition conserve les ressources physiques.

En mode Hierarchical :
- CompanyComposition détient les ressources physiques.
- Battalion agrège les ressources des compagnies.
- Division agrège les ressources des bataillons.

### Limites
- L'ancienne représentation demeure en mémoire.
- Activation réservée à la préparation des scénarios.
- La répartition des pertes reste proportionnelle.
- Les pertes d'équipage ne ciblent pas encore
  spécifiquement les compagnies blindées.
- Le système de combat reste divisionnaire.
- Les sauvegardes des accumulateurs ne sont pas prévues.
- La composition historique détaillée reste à développer.
- Les cas extrêmes de pertes nécessitent davantage de tests.

### Suite
Itération C : benchmarks à grande échelle.

Mesurer les performances des hiérarchies militaires
et identifier les coûts d'agrégation et de combat.

# COMMIT 86aa9cbdc263c1e31cb755ca0230680be57d752f # 

## Itération C1 — Large Scale Simulation Benchmark

### Objectif

Mesurer les performances du moteur WoF avec plusieurs
centaines ou milliers de divisions et bataillons.

### Architecture

Nouveau projet autonome : WoF.Benchmarks.

Il référence WoF.Simulation sans dépendance Avalonia.

### Scénarios

- Stationary : formations au repos.
- Combat : engagements simultanés par paires
  dans des provinces distinctes.

### Organisation générée

- 12 bataillons par division.
- 4 compagnies par bataillon.
- 10 000 hommes théoriques par division.
- Comptabilité hiérarchique activée.
- Ressources réparties exactement entre les compagnies.

### Métriques

- Temps de construction.
- Allocations de construction.
- Empreinte mémoire managée estimée.
- Temps d'agrégation des ressources.
- Temps moyen par tick.
- Allocations par tick.
- Collections du GC.
- Nombre d'engagements actifs.

### Limites

- Organisation militaire fictive et régulière.
- Pas encore de mouvement massif.
- Pas de simulation de logistique complexe.
- Pas de carte tactique hybride.
- Mesures dépendantes du matériel et du runtime.
- Aucune garantie de performances en simulation V2.

### Prochaine étape

C2 : benchmark des mouvements simultanés,
des rencontres sur liaisons et du ravitaillement.

Puis optimisation des goulots d'étranglement mesurés,
avant l'introduction de la géométrie tactique hybride.

# COMMIT 5c574f35cf61762c165cc2f28347d3d55b55b951 #  

## Itération C1.1 — Concentrated Combat Benchmarks

### Objectif
Étudier les effets de la concentration des forces
sur les performances du moteur opérationnel WoF.

### Fonctionnalités
- Taille des engagements configurable.
- Nombre total de divisions constant.
- Répartition équilibrée entre pays adverses.
- Échauffement avant les mesures.
- Mesure individuelle des ticks.
- Calcul de moyenne, médiane, p95 et p99.
- Mesure des allocations mémoire par tick.
- Suivi du nombre de combats actifs.
- Export des résultats au format CSV.

### Expériences
- 500 divisions, 250 batailles de 2 divisions.
- 500 divisions, 50 batailles de 10 divisions.
- 500 divisions, 10 batailles de 50 divisions.
- 500 divisions, 1 bataille de 500 divisions.

### Limites
- Combats divisionnaires uniquement.
- Pas de déplacement ni de logistique dans ces scénarios.
- Distribution synthétique des forces.
- Pas de simulation tactique indépendante des bataillons.
- Les états militaires évoluent pendant les mesures.
- Les performances dépendent du matériel et du runtime.
- Les percentiles courts doivent être interprétés prudemment.

### Suite
Identifier les coûts dominants du moteur à partir des
mesures et d'un profilage CPU/mémoire.

Ne procéder qu'à des optimisations ciblées et
vérifiées par des benchmarks avant/après.

# COMMIT b63ec2a449354437241b4f861a9573476c87e4cb # 

## Itération C1.2a — Benchmark Instrumentation and Profiling

### Objectif
Fiabiliser les benchmarks de combat et identifier
les véritables sources de surcoût CPU et mémoire.

### Fonctionnalités
- Nouveau BenchmarkMilitaryState.
- Photographies militaires avant/après échauffement
  et après simulation mesurée.
- Suivi des participants capables de combattre.
- Suivi des divisions rompues.
- Comptabilité des effectifs, pertes et carburant.
- Nombre d'engagements actifs et archivés.
- Collections GC par tick.
- Export CSV enrichi.
- Export JSON avec configuration et révision Git.
- Marqueurs EventSource pour les ticks mesurés.
- Profilage externe avec dotnet-trace.

### Méthodologie
- Mesures en Release.
- Répartition des forces inchangée.
- Pas de modification des règles de combat.
- Diagnostics militaires complets hors chronométrage.
- Exécutions sans profileur pour les références.
- Traces collectées séparément pour identifier
  les fonctions coûteuses.
- Comparaison des résultats militaires et techniques.

### Limites
- Le GC peut intervenir entre deux ticks.
- Les allocations restent mesurées sur le thread courant.
- Les profils d'échantillonnage sont approximatifs.
- Les scénarios sont synthétiques et évolutifs.
- Les mesures courtes ne caractérisent pas les
  performances d'une campagne longue.

### Suite
C1.2b : optimiser les agrégations de combat par pays
dans EngagementSystem, après identification des coûts.

Conserver les règles d'hostilité et l'application
simultanée des pertes.

# COMMIT 10ad5f5523f3a648cd88d41845abb89598c719bc #

- Remplace MeasuredTickEnd par MeasuredTickStop.
- Déclare explicitement les opcodes Start/Stop et les tâches associées.
- Ajoute MeasurementStart/MeasurementStop pour délimiter les 72 ticks mesurés.
- Place les marqueurs hors des intervalles de mesure du temps et des allocations.
- Conserve les diagnostics militaires entre les ticks, hors chronométrage.

Ces changements rendent les traces PerfView plus faciles à analyser
et évitent d’attribuer les allocations des marqueurs à la simulation.

Aucune modification des règles de combat ni optimisation du moteur.


# COMMIT 8ff92c9ba83eb5165bf40af0e0ff6e60329a690a # 

## Itération C1.2b — Country Combat Aggregation

### Objectif

Réduire les calculs redondants lors des engagements
concentrant de nombreuses divisions.

### Architecture

Optimisation localisée dans EngagementSystem.

Ajout de CountryCombatSummary et de
BuildCountryCombatSummaries().

### Fonctionnement

Pendant chaque tick d'engagement :

1. Calcul des puissances individuelles.
2. Regroupement des participants actifs par pays.
3. Calcul unique des puissances hostiles par pays.
4. Réutilisation des agrégats pour chaque division.
5. Application des pertes selon le mécanisme existant.

### Compatibilité

- Conservation des règles diplomatiques.
- Conservation du comptage des cibles amies.
- Exclusion des divisions rompues.
- Conservation des sommes et des arrondis.
- Maintien des phases de calcul et d'application.
- Recalcul des agrégats à chaque tick.
- Aucun changement des stocks physiques.

### Tests

- Engagement entre deux pays.
- Trois pays avec hostilités partielles.
- Division ennemie rompue.
- Renfort rejoignant une bataille active.
- Tests de non-régression existants.
- Comparaison des résultats militaires C1.2a/C1.2b.

### Performance

Comparer les scénarios C1.2a et C1.2b :

- 500 divisions dans 250 duels.
- 500 divisions dans un engagement unique.

Mesurer les latences, allocations et états militaires.

Les gains seront consignés après exécution réelle.

### Limites

- Le calcul conserve une liste temporaire par pays.
- Les répartiteurs de pertes ne sont pas optimisés.
- Les agrégations physiques restent répétées.
- La détection et l'indexation des batailles sont inchangées.
- Le comportement reste séquentiel.
- Les batailles tactiques hybrides ne sont pas encore simulées.

### Suite

C1.2c : optimisation des allocations des répartiteurs
de pertes humaines et de chars.

Puis C1.2d : indexation des engagements actifs,
si les benchmarks confirment son intérêt.

# COMMIT cb1a5b4e147f38a3323f929cdf8890bd2da43427 # 

## Itération C1.2c — Hierarchical Loss Allocation Optimization

### Objectif
Réduire les allocations temporaires des répartiteurs
de pertes humaines et de chars.

### Architecture
- Ajout de HierarchicalLossTargetIndex.
- Références des compagnies conservées après
  activation de la hiérarchie.
- Stocks physiques toujours relus dynamiquement.
- Aucun cache permanent des effectifs disponibles.

### Pertes humaines
- Conservation de la répartition proportionnelle.
- Conservation des règles de départage.
- Utilisation de Span<T> et stackalloc.
- Suppression des objets Target temporaires.
- Ajout de ApplyInPlace() pour le moteur.
- Conservation de Apply() pour les rapports détaillés.

### Pertes de chars
- Utilisation de l'index stable des compagnies.
- Chemin rapide sans char opérationnel.
- Chemin rapide sans perte entière.
- Conservation des fractions entre ticks.
- Conservation des priorités de destruction.
- Ajout de ApplyToPools() pour le moteur.
- Conservation de Apply() pour les rapports détaillés.

### Compatibilité
- Aucune modification des coefficients de combat.
- Aucune modification des règles de répartition.
- Aucune modification de la diplomatie.
- Conservation des états historiques des ressources.
- Aucun changement du Battle Ledger.

### Tests
- Comparaison entre API détaillée et API rapide.
- Validation des pertes humaines par compagnie.
- Validation des fractions de pertes blindées.
- Validation des divisions sans chars.
- Vérification du cache structurel.
- Suite complète de non-régression.

### Performances
Comparer C1.2b et C1.2c :
- Durées moyenne et médiane des ticks.
- p95 et maximum.
- Allocations par tick.
- Collections Gen0/Gen1/Gen2.
- États militaires aux bornes des simulations.

### Suite
C1.2d : étudier l'indexation des engagements actifs
par province et par liaison.

Puis C2 : benchmarks opérationnels avec
mouvements, ravitaillement et longues campagnes.

# COMMITS def525e90f5a38034c71b3e87f3706358ea95ea2 & 98c14f9247f6d596d18e3f3104d39ef78a99c6da # 

## C1.2d — Active Engagement Indexing

### Objectif
Améliorer la recherche des engagements actifs
sans modifier les règles de combat.

### Modifications
- Conservation de l'historique complet des engagements.
- Ajout d'une liste ordonnée des engagements actifs.
- Index des batailles actives par province.
- Index des rencontres actives par liaison et sens.
- Enregistrement centralisé des engagements.
- Nettoyage des index lorsqu'un engagement se termine.
- Recherche des renforts limitée aux liaisons concernées.

### Invariants
- Un engagement actif figure dans la liste active.
- Une bataille de province active est indexée par sa province.
- Une rencontre active est accessible depuis les deux sens.
- Les engagements terminés quittent les index actifs.
- Les engagements terminés restent dans l'historique.
- Les identifiants et l'ordre des combats restent inchangés.
- Les règles militaires et diplomatiques sont conservées.

### Tests
- Provinces distinctes partageant un identifiant numérique.
- Batailles successives dans une même province.
- Conservation des archives après la fin d'un engagement.
- Renforts sur une liaison précise.
- Suite complète de non-régression.

### Limites
- Les recherches de nouvelles rencontres entre divisions
  mobiles ne sont pas encore indexées.
- La suppression dans la liste active reste linéaire.
- Les performances des campagnes longues restent
  à mesurer avec un benchmark spécifique.

### Suite
C2 — Benchmarks de charge opérationnelle :
mouvements, logistique, renforts, fins de batailles
et accumulation d'historiques.


### Résultats C1.2d-History

Comparaison contrôlée des moteurs C1.2c et C1.2d.

- 50 engagements actifs.
- 500 divisions en combat.
- Historiques : 0, 1 000, 5 000, 10 000 batailles.
- 24 exécutions comparatives.
- Même code de benchmark entre les versions.

Résultat principal :
- À 10 000 batailles archivées, la recherche
  provinciale passe de 0,880 ms à 0,072 ms.
- Accélération : x12,27.
- Réduction du temps de recherche : 91,9 %.

Validité :
- Charges militaires agrégées conservées.
- Tests de non-régression validés.

Limites :
- Gain global sur le tick non démontré.
- Plateaux temporels encore inexpliqués.
- La campagne de benchmark ne couvre pas
  les mouvements, la logistique et les
  engagements dynamiques.

Conclusion :
Objectif d'indexation atteint.
C1.2d clôturée, passage à C2.


# COMMIT 9bac427097cca77b08598e0616ffe3ef05bf0d43 # 

## C2.1a — Fondations du combat tactique hybride

### Objectif
Introduire la représentation locale d'une bataille,
sans modifier la résolution stratégique existante.

### Architecture
- TacticalBattle référence un Engagement existant.
- TacticalBattlefield représente un graphe de secteurs.
- BattleSector décrit le terrain dominant, l'altitude
  et certaines caractéristiques secondaires.
- SectorConnection décrit les liaisons et distances.
- CompanyDeployment référence une véritable Company.
- Les bataillons sont retrouvés à partir des compagnies.

### Invariants
- Aucun stock de personnel ou de matériel dupliqué.
- Une compagnie n'a qu'un déploiement par bataille.
- Seules les divisions participantes peuvent
  fournir des compagnies à une bataille.
- Les secteurs appartiennent à un champ de bataille.
- Les identifiants de secteur sont uniques
  à l'intérieur d'un champ de bataille.
- Les compagnies conservent leurs parents physiques.
- Les déploiements sont initialement immuables.

### Tests
- Terrains hétérogènes et connexions.
- Rejet des connexions et secteurs invalides.
- Identité et appartenance des compagnies.
- Conservation des ressources physiques.
- Rejet des déploiements multiples et étrangers.

### Limites volontaires
- Aucun calcul de combat tactique.
- Aucun déplacement tactique.
- Aucun commandement automatique pour l'instant.
- Pas encore d'intégration à SimulationEngine.Tick().
- Aucun affichage tactique dans Avalonia.

### Prochaine étape
C2.1b :
- Ordres divisionnaires.
- Répartition automatique des bataillons.
- Affectation des compagnies aux secteurs.
- Gestion des réserves et des priorités tactiques.

# COMMIT d2695a28bb67909354d2c15a34a60e90dd3c53fb # 

## C2.1b — Commandement tactique automatisé

### Objectif
Transformer un ordre divisionnaire en déploiements
automatiques de bataillons et de compagnies.

### Architecture
- DivisionTacticalOrder : ordre donné à la division.
- TacticalPosture : attaque ou défense.
- TacticalCommandSystem : planification automatique.
- TacticalDeploymentPlan : plan inspectable et validable.
- TacticalCompanyAssignment : affectation prévue
  d'une compagnie à un secteur et à un rôle.

### Fonctionnement
- Bataillons traités dans l'ordre de leurs identifiants.
- Répartition sur les secteurs désignés.
- Renforcement du secteur prioritaire.
- Réservation possible de bataillons entiers.
- Répartition des compagnies en première ligne,
  soutien et réserve selon la posture.
- Planification sans mutation des ressources.
- Validation préalable à l'application du plan.

### Invariants
- Seules les divisions participantes sont admises.
- Aucun bataillon ni aucune compagnie n'est dupliqué.
- Les ressources physiques restent dans CompanyComposition.
- Les objectifs doivent appartenir au champ de bataille.
- Un plan périmé est rejeté avant son application.

### Tests
- Répartition selon les priorités.
- Réserves divisionnaires.
- Différence entre attaque et défense.
- Déterminisme de la planification.
- Ordres invalides et plans périmés.

### Limites
- Politique de déploiement provisoire.
- Pas encore de prise en compte détaillée des doctrines.
- Pas encore de sélection fondée sur le matériel.
- Pas de capacité maximale des secteurs.
- Pas de déplacement ou de redéploiement tactique.
- Pas de calcul d'affrontements locaux.
- Pas encore de déclenchement automatique depuis
  SimulationEngine.Tick().

### Prochaine étape
C2.1c : instantanés tactiques permettant à l'interface
de visualiser secteurs, bataillons, compagnies,
postures et réserves.

# COMMIT 233ec28aa655556a4f9b16a2e6dc2ed99d251f06 # 
### C2.1c — Observation des décisions tactiques

### Objectif

Conserver et restituer les décisions réellement appliquées
par le commandement tactique, sans inventer leur justification
dans la future interface.

### Architecture

TacticalAssignmentReason : raison d'affectation d'une compagnie.

TacticalDeploymentPlan conserve l'ordre divisionnaire source.

TacticalBattle conserve les plans effectivement appliqués.

TacticalBattleSnapshotBuilder capture un instantané détaché
des objets vivants du moteur.

TacticalBattleReportFormatter produit un rapport textuel
à partir de cet instantané.

### Fonctionnement

Distinction entre objectif prioritaire, objectif secondaire
et réserve divisionnaire.

Enregistrement du plan après son application complète.

Refus d'un second plan appliqué pour une même division.

Capture des secteurs, terrains, liaisons et ordres.

Observation des compagnies, de leurs bataillons, rôles,
effectifs disponibles et chars opérationnels ou endommagés.

Identification locale des divisions par ParticipantIndex,
sans supposer leurs noms ou les identifiants des compagnies
uniques dans toute la bataille.

Un déploiement manuel conserve une origine non documentée.

### Invariants

Un plan simplement calculé n'est pas présenté comme appliqué.

Les raisons exposées proviennent des affectations enregistrées.

Les instantanés produits ne conservent pas de références
vivantes vers les unités, secteurs ou stocks physiques.

Les valeurs déjà capturées restent indépendantes des
modifications ultérieures du moteur.

Les ressources physiques restent dans les compositions :
les instantanés en copient les valeurs sans créer
une seconde comptabilité.

### Tests ajoutés

Restitution des ordres et des affectations automatiques.

Absence de décision appliquée avant ApplyPlan.

Conservation des effectifs capturés après modification
des stocks physiques.

Absence de justification inventée pour un déploiement manuel.

Distinction de participants partageant des identifiants
de compagnie identiques.

Résultats d'exécution à renseigner après validation locale.

### Intégration

Script Python ponctuel pour adapter TacticalCommandSystem
et TacticalBattle ; aucune dépendance Python à l'exécution.

Correction du nom de fichier :
TacticalBatlle.cs devient TacticalBattle.cs.

### Limites

Aucun calcul d'affrontement tactique ni déplacement local.

Aucun raccordement automatique à SimulationEngine.Tick().

Aucun affichage tactique dans Avalonia à ce stade.

Les raisons décrivent la politique de répartition existante,
pas un raisonnement fondé sur les doctrines ou le matériel.

Les renseignements des deux camps sont exposés pour
le diagnostic, sans filtrage du brouillard de guerre.

# COMMIT aaef01e41fde4757278b829b32cdfdee42f3d0db # 
### C2.1d — Inspection tactique dans Avalonia

Objectif :
Permettre l'observation graphique des déploiements
automatiques produits par le commandement divisionnaire.

## Architecture

TacticalDemoScenario construit une bataille de démonstration
indépendante de la simulation stratégique principale.

Les déploiements sont produits par TacticalCommandSystem.

TacticalBattleSnapshotBuilder capture l'état tactique.

TacticalBattleWindow affiche uniquement cet instantané.

MainWindow propose un bouton « Démo Tactique »

pour ouvrir la fenêtre d'inspection.
Fonctionnalités :
- Fenêtre d'inspection tactique indépendante.
- Sélection des secteurs.
- Affichage des terrains et connexions.
- Regroupement des compagnies par bataillon.
- Identification des divisions et des camps.
- Affichage des rôles : première ligne,
  soutien et réserve.
- Explication des affectations automatiques.
- Lecture exclusive de TacticalBattleSnapshot.

Scénario de validation :
Deux divisions hiérarchiques participent à une
bataille de démonstration indépendante.

Limites :
- Pas encore de combat tactique calculé.
- Pas encore d'intégration aux batailles
  stratégiques réellement simulées.
- Pas de mouvement tactique.
- Pas de filtre de renseignement ennemi.
- Interface d'inspection, non interface finale.

Prochaine étape :
C2.2 — Identification des interactions locales
entre compagnies et premiers modèles d'exposition
au terrain.
 
# COMMIT e29c41d4353fdf649bea2e958818b3a2390da761 #  

## C2.2a — Détection des contacts tactiques potentiels

## Objectif

Introduire un premier système capable d'identifier les
compagnies adverses susceptibles d'interagir au sein
d'une bataille tactique.

Cette itération prépare les futurs calculs d'exposition,
de visibilité et de résolution des affrontements.

## Architecture

Nouveau composant :
TacticalContactDetector

Structures introduites :
- TacticalContactCandidate
- TacticalContactTopology

Deux topologies sont reconnues :
- SameSector : compagnies dans le même secteur.
- ConnectedSectors : compagnies présentes dans deux
  secteurs reliés par une connexion tactique.

Ces relations décrivent une proximité topologique,
et non une capacité de tir confirmée.

## Règles initiales

- Seules les compagnies en première ligne participent
  à la détection des contacts directs.
- Les compagnies sans personnel disponible sont exclues.
- Les deux formations doivent appartenir à des pays
  actuellement en guerre.
- Les réserves et soutiens n'interviennent pas encore
  comme participants directs.
- Les secteurs doivent être identiques ou directement
  connectés.
- Aucune relation n'est dupliquée.

## Choix de conception

Le détecteur reçoit explicitement le système diplomatique.

Les unités sont regroupées localement par secteur,
afin d'éviter une comparaison exhaustive entre toutes
les compagnies de la bataille.

Les objets de contact référencent les déploiements
existants et ne créent aucune nouvelle ressource.

La détection ne modifie pas l'état militaire.

## Limites

- Aucun calcul de tir.
- Aucune perte de personnel ou de matériel.
- Aucun effet de suppression ou d'organisation.
- Pas de ligne de vue effective.
- Pas de portée des armes.
- Pas de position individuelle des compagnies
  à l'intérieur des secteurs.
- Pas encore de mécanisme d'appui tactique.
- Pas de synchronisation avec les ticks stratégiques.
- Pas encore d'affichage des contacts dans Avalonia.

## Validation attendue des tests 

Huit tests couvrent :
- Contacts dans un même secteur.
- Contacts entre secteurs connectés.
- Absence de contact entre secteurs éloignés.
- Exclusion des soutiens et réserves.
- Absence de doublons.
- Vérification de l'état de guerre.
- Exclusion des compagnies sans personnel.
- Conservation de l'état militaire.

## Suite envisagée — C2.2b

Introduire une représentation de l'exposition,
des positions tactiques et de la visibilité.

Distinguer les contacts possibles des contacts
effectivement exploitables pour un engagement.

Étudier les conditions d'intervention des unités
de soutien et des armes à portée indirecte.

# COMMIT 89469af37589d04224826905e15504b8aa22cb86  # 

## C2.2b.1 — Fondations de la géométrie tactique locale

### Objectif

Ajouter une représentation spatiale simplifiée
aux batailles tactiques de WoF.

### Nouvelles structures

- TacticalPoint : coordonnées locales X/Y et altitude.
- SectorGeometry : centre et rayon approximatif
  d'un secteur.
- CompanyTacticalPosition : position, orientation
  et largeur de front d'une compagnie.
- TacticalGeometryMap : gestion des géométries
  et positions associées à une bataille.
- TacticalSpatialRelation : distances et angles
  relatifs entre deux formations.

### Fonctionnement

- Repère local en mètres.
- X vers l'est, Y vers le nord.
- Orientation : 0° nord, 90° est.
- Position unique par déploiement.
- Validation des limites approximatives du secteur.
- Distance horizontale entre compagnies.
- Différence d'altitude signée.
- Distance spatiale en ligne droite.
- Direction absolue et relative des formations.

### Invariants

- Aucune duplication de compagnie.
- Aucun nouveau stock de personnel ou de matériel.
- Une position référence un déploiement existant.
- Les coordonnées invalides sont rejetées.
- Les déploiements étrangers sont rejetés.
- Les opérations géométriques ne modifient pas
  les ressources militaires.

### Limites

- Secteurs approximés par des cercles.
- Aucun obstacle géométrique.
- Aucun calcul de ligne de vue.
- Pas de portée d'arme.
- Pas de mouvement tactique.
- Pas de contrôle des chevauchements de fronts.
- Pas encore de placement spatial automatisé.
- Pas encore de raccordement au détecteur C2.2a.
- Pas encore d'affichage des positions dans Avalonia.

### Tests prévus

- Validation des coordonnées et des secteurs.
- Vérification des appartenances géographiques.
- Unicité des positions.
- Exclusion des déploiements étrangers.
- Calcul des distances et orientations.
- Conservation de l'état militaire.

### Prochaine étape : C2.2b.2

Ajouter des obstacles géométriques simplifiés
et déterminer si un corridor d'observation est
bloqué par le relief ou par un obstacle connu.

# COMMIT 37cedb3a4d1c0f74f9ba39731f031d43f15d25e5 #  
## Obstacles géométriques et corridors d'observation

### Contexte

La phase C2 développe un moteur de combat tactique
hybride, fondé sur des secteurs et des compagnies.

C2.2a a introduit la détection de contacts potentiels.
C2.2b.1 a ajouté les positions géométriques locales
des compagnies, leurs orientations et les distances.

C2.2b.2 permet d'évaluer si un obstacle géométrique
connu masque un corridor entre deux positions.

## Objectifs

- Représenter les premiers obstacles spatiaux.
- Identifier leur intersection avec un corridor.
- Tenir compte des altitudes des observateurs.
- Déterminer si l'obstacle masque ce corridor.
- Identifier l'obstacle bloquant le plus proche.
- Conserver un système sans mutation militaire.

## Nouvelles structures

### TacticalLineObstacle

Obstacle modélisé par un segment horizontal
avec une altitude supérieure absolue.

Types initialement prévus :
- Ridge : crête ou obstacle topographique.
- Wall : mur ou structure opaque.

Les coordonnées sont exprimées en mètres,
dans le repère local de la bataille.

### TacticalSightEvaluator

Effectue l'évaluation géométrique entre deux
déploiements possédant des positions spatiales.

Résultats possibles :

- Unknown
- ClearOfKnownObstacles
- BlockedByObstacle

Le calcul distingue l'absence d'obstacle connu
de la visibilité réelle d'un adversaire.

### TacticalSightResult

Conserve :
- Le statut géométrique du corridor.
- La distance horizontale entre les formations.
- L'obstacle bloquant, lorsqu'il existe.
- Sa distance depuis l'observateur.

## Fonctionnement géométrique

La ligne d'observation relie deux points situés
au-dessus du sol, à une hauteur configurable.

La hauteur de la ligne est interpolée
entre l'observateur et la cible.

Les obstacles sont examinés pour déterminer
leur intersection avec cette trajectoire.

Lorsqu'un obstacle atteint ou dépasse
la hauteur du corridor, ce dernier est bloqué.

Les segments colinéaires sont également traités.

En cas de plusieurs obstructions, la plus proche
de l'observateur est retenue.

## Choix architecturaux

La géométrie reste indépendante des stocks
de personnel et de matériel.

Les obstacles sont associés à une
TacticalGeometryMap existante.

Le détecteur de contacts tactiques C2.2a
n'est pas encore modifié.

L'évaluation reste un calcul géométrique pur
et ne provoque aucun tir ni aucune perte.

## Limites du modèle

Les crêtes sont représentées par des segments
de hauteur constante, non par des profils
topographiques complets.

Les coordonnées des obstacles sont explicites :
elles ne sont pas encore générées automatiquement.

Les attributs de terrain d'un secteur ne créent
pas automatiquement des obstacles.

La végétation et les bâtiments complexes
ne possèdent pas encore de géométrie volumique.

Une compagnie est représentée par un point
d'observation, pas par chaque soldat.

Aucun modèle de météo, fumée, camouflage,
éclairage ou reconnaissance n'est appliqué.

L'orientation des compagnies ne limite pas
encore l'observation.

ClearOfKnownObstacles ne signifie pas que
l'adversaire est effectivement visible.

Le calcul n'est pas encore intégré aux contacts
candidats de C2.2a.

Aucun résultat n'est encore affiché dans Avalonia.

## Tests prévus

- Crête bloquant un corridor.
- Obstacle trop bas pour masquer la cible.
- Obstacle situé hors trajectoire.
- Identification de l'obstacle le plus proche.
- Interpolation sur terrain en pente.
- Obstacle colinéaire.
- Positions manquantes ou confondues.
- Validation des obstacles et hauteurs.
- Déterminisme et conservation des ressources.

## Prochaine itération — C2.2b.3

Raccorder TacticalSightEvaluator
à TacticalContactDetector.

Pour chaque contact candidat :
- Identifier les positions géométriques.
- Mesurer les distances.
- Évaluer les obstacles connus.
- Produire une relation tactique enrichie.
- Distinguer les corridors bloqués des corridors
  potentiellement exploitables.

Ce raccordement ne déclenchera pas encore
d'échanges de tirs ni de pertes.

# COMMIT 6048732741c6f01e0fe3822cdaa3fe3b67b5ecb0 # 

## C2.2b.3 — Évaluation géométrique des contacts tactiques

### Fonctionnalités
- Raccordement de la détection des contacts (C2.2a)
  aux positions et obstacles géométriques (C2.2b).
- Calcul des distances, altitudes et orientations
  relatives entre compagnies adverses.
- Évaluation des corridors d'observation dans les
  deux directions (A → B et B → A).
- Identification des obstacles bloquants.
- Conservation des contacts dont la géométrie
  est inconnue, sans supposer de visibilité.
- Aucune modification des ressources militaires.

### Architecture
- `TacticalContactEvaluator` : orchestre la détection
  et l'évaluation spatiale.
- `TacticalEvaluatedContact` : regroupe le contact
  initial, la relation spatiale et les deux résultats
  d'observation.
- `TacticalGeometryMap.Battle` : vérifie l'appartenance
  de la géométrie à la bataille évaluée.
- Réutilisation des composants existants sans modifier
  leurs responsabilités.

### Validation
- 10 nouveaux tests réussis.
- Suite de tests validée.
- Aucun calcul de tir ou de pertes introduit.

### Limites
- Corridor dégagé ≠ ennemi effectivement détecté.
- Portée des armes, camouflage et reconnaissance
  non encore pris en compte.
- Pas encore d'intégration aux ticks stratégiques.

### Prochaine étape
Introduire la perception tactique des formations :
distinguer les positions connues du moteur des
informations réellement accessibles aux unités.

# COMMIT fbcb68ff3aa9e8c90751d46084e5f5e99f6bced3 # 

## C2.2c.1 — Première mémoire de perception tactique

### Fonctionnalités
- Acquisition provisoire de contacts ennemis selon
  la distance, l'orientation et les obstacles connus.
- Observation indépendante dans chaque direction.
- Mémoire des dernières positions observées.
- Conservation des contacts perdus sous forme de
  pistes périmées, avec heure de dernière observation.
- Réacquisition d'une cible sans créer de nouvelle piste.
- Pas de partage automatique entre compagnies.

### Architecture
- `TacticalObservationProfile` : paramètres
  de portée et de champ de vision.
- `TacticalPerceptionSystem` : exploite les
  contacts géométriques et actualise la perception.
- `TacticalPerceptionState` : conserve les pistes
  séparément pour chaque compagnie observatrice.
- `TacticalEnemyContactReport` : expose uniquement
  un identifiant de piste, une dernière position
  connue, une heure et un état d'observation.
- Les références aux véritables cibles restent
  internes à la mémoire du moteur.
- Aucun changement au moteur de combat existant.

### Tests — intérêt
- Orientation et observation réciproque :
  empêchent de supposer qu'un contact est
  automatiquement connu des deux camps.
- Portée, obstacles et géométrie manquante :
  vérifient qu'aucune information n'est inventée.
- Perte et réacquisition de contact :
  vérifient la conservation temporelle des pistes.
- Isolation des observateurs et des batailles :
  empêchent les échanges involontaires de données.
- Déterminisme et conservation des ressources :
  garantissent une observation sans effets militaires.

### Limites
- Règles d'observation déterministes et provisoires.
- Camouflage, météo, reconnaissance et identification
  détaillée non implémentés.
- Détection limitée aux candidats de première ligne.
- Pas de partage de renseignements entre unités.
- Pas d'intégration automatique aux ticks.
- Pas encore de filtrage des informations dans Avalonia.

### Suite
Introduire des règles de détection plus approfondies,
puis les mécanismes contrôlés de transmission des
renseignements entre formations.

# COMMIT 2f0a56759a2bfa9c1b7bc1b0cec17a46c3d60c1e # 


## C2.2c.2 — Connaissance progressive des contacts ennemis

### Fonctionnalités
- Introduction de trois niveaux de renseignement : `Suspected`, `Located` et `Identified`.
- Une simple suspicion peut exister sans position précise.
- Une localisation possède une position estimée et une marge d'incertitude.
- Une identification peut contenir une catégorie militaire estimée, éventuellement erronée.
- Conservation du meilleur renseignement connu même après réception d'informations moins précises.
- Distinction entre dernière activité observée et dernière position localisée.
- Maintien des pistes périmées et possibilité de réacquisition.

### Architecture
- Nouveau `TacticalKnowledgeLevel` pour représenter la progression des renseignements.
- Extension de `TacticalObservationEvent` avec niveau de connaissance, incertitude et catégorie estimée.
- Extension de `TacticalPerceptionState` et `TacticalEnemyContactReport` sans exposer les références réelles aux unités ennemies.
- Conservation des responsabilités de `TacticalPerceptionSystem`, qui continue à fournir des contacts localisés.
- Aucun changement au système de combat ou aux ressources physiques.

### Tests — objectifs
- **Progression des renseignements :** vérifier les transitions et la stabilité des identifiants de piste.
- **Informations limitées :** empêcher qu'une suspicion révèle automatiquement la position ou la véritable catégorie ennemie.
- **Cohérence temporelle :** empêcher qu'un signal récent actualise artificiellement une ancienne localisation.
- **Isolation :** garantir l'indépendance des renseignements entre observateurs et batailles.
- **Intégrité :** rejeter les observations invalides sans modifier l'état militaire.
- **Compatibilité :** vérifier que l'ancien système de perception continue de fonctionner.

### Limites et suite
- Pas encore de calcul réel de camouflage ou de fiabilité probabiliste.
- Incertitude spatiale fournie explicitement, pas encore estimée par un capteur.
- Pas de dégradation automatique des renseignements avec le temps.
- Prochaine étape : capacités de détection, dissimulation et signatures d'activité des unités.


# COMMIT 4e7af8510e992a1055c70e11a6a447ae1cff1c7e # 
## C2.2c.3 — Signatures d'activité et détection tactique

### Fonctionnalités
- Détectabilité visuelle influencée par l'activité : immobilité, mouvement, tirs.
- Introduction de trois niveaux de dissimulation.
- Augmentation de la détectabilité lors des tirs.
- Détection visuelle soumise à la portée, à l'orientation et aux obstacles.
- Détection acoustique des tirs pouvant générer une suspicion malgré un obstacle visuel.
- Localisation visuelle approximative avec une marge d'incertitude.
- Conservation et péremption des contacts dans la mémoire tactique.

### Architecture
- `TacticalUnitSignature` : activité et dissimulation d'une compagnie.
- `TacticalSignatureFrame` : état des signatures pour une passe d'évaluation.
- `TacticalDetectionProfile` : paramètres des capacités d'observation.
- `TacticalDetectionSystem` : calcule les observations visuelles et acoustiques puis alimente `TacticalPerceptionState`.
- Réutilisation de `TacticalContactEvaluator` et des niveaux de connaissance existants.
- Aucun changement au modèle physique des unités ou à la résolution des combats.

### Tests — intérêt
- **Camouflage et activité :** vérifier que bouger ou tirer influence effectivement la détectabilité.
- **Vision et acoustique :** distinguer localisation visuelle et simple suspicion sonore.
- **Portée et orientation :** empêcher les détections hors des conditions prévues.
- **Qualité du renseignement :** éviter la divulgation automatique de coordonnées exactes.
- **Mémoire :** vérifier l'obsolescence des contacts après cessation des signaux.
- **Isolation et intégrité :** empêcher le partage involontaire et les modifications des ressources militaires.

### Limites
- Coefficients de détection provisoires, non calibrés historiquement.
- Activités fournies manuellement, pas encore produites par les mouvements et tirs réels.
- Acoustique simplifiée, sans propagation ni estimation directionnelle.
- Évaluation encore limitée aux contacts de première ligne.
- Pas de détection probabiliste, de météo ou d'identification automatique.

### Suite
Améliorer la production des signatures et préparer
la transmission contrôlée des renseignements
entre compagnies, bataillons et divisions.

# COMMIT e1a14f0ca7f7ce0f7178080a8c02a69d7d704b07 # 

## C2.2c.4 — Transmission hiérarchique des renseignements

### Fonctionnalités
- Transmission progressive compagnie → bataillon → division.
- Délais configurables pour chaque échelon.
- Aucune transmission instantanée à la hiérarchie.
- Conservation des renseignements d'origine et de leurs dates.
- Actualisation des rapports supérieurs uniquement
  après réception d'un nouveau message.
- Rapports de compagnies différentes conservés séparément.
- Aucun partage automatique entre bataillons voisins.
- Aucun transfert de renseignement vers l'adversaire.

### Architecture
- `TacticalCommunicationDelays` : configuration des délais.
- `TacticalIntelligenceRelay` : gestion des messages
  en transit à l'aide d'une PriorityQueue.
- `TacticalRelayedContactReport` : copie de renseignement
  indiquant sa provenance et son heure de réception.
- Mémoires de renseignement distinctes par bataillon
  et par division.
- Réutilisation de `TacticalPerceptionState` comme source.
- Aucun changement aux classes Company, Battalion, Division.

### Tests — intérêt
- Délais : vérifient la progression réelle des messages.
- Mise à jour : empêchent la connaissance instantanée
  d'un renseignement amélioré.
- Obsolescence : conservent les dates d'observation.
- Sources multiples : évitent les fusions incorrectes.
- Isolation : empêchent les partages non autorisés
  entre formations.
- Intégrité : préviennent doublons, erreurs temporelles
  et modifications des ressources physiques.

### Limites
- Délais horaires fixes, sans moyens radio/téléphone.
- Aucun risque de perte ou d'interception des messages.
- Pas encore de fusion des renseignements entre observateurs.
- Pas de transmission descendante ni latérale.
- Publication explicite après la mise à jour de perception.
- Pas encore d'intégration automatique à SimulationEngine.

### Suite
Introduire la qualité des communications et préparer
la fusion contrôlée des renseignements entre sources.

# COMMIT a802e04c68fa3afbc89114720018cdd436c9e35a # 

## C2.2c.5a — Réseau et routage des communications

### Fonctionnalités
- Réseau de communication orienté entre compagnies,
  bataillons et divisions.
- Liaisons radio, téléphoniques et par messager.
- Délais de transmission exprimés en minutes.
- Recherche de l'itinéraire le plus rapide.
- Transmissions événementielles, liaison par liaison.
- Interruption des messages si une liaison devient
  indisponible avant leur réception.
- Partage explicite entre bataillons voisins.

### Architecture
- `TacticalCommunicationNetwork` : graphe des liaisons.
- `TacticalMessageRouter` : Dijkstra avec cache versionné.
- `TacticalNetworkIntelligenceRelay` : file d'événements
  et mémoires distinctes par échelon.
- Conservation de l'ancien relais pendant la migration.
- Publication explicite des nouvelles observations,
  sans balayage global des compagnies à chaque tick.
- Compteurs de routage et de messages pour le profilage.

### Tests — intérêt
- Routage et cache : vérifier le meilleur chemin et
  éviter les recalculs inutiles.
- Délais : préserver l'ordre des réceptions, même
  lors de sauts temporels.
- Liaisons coupées : empêcher les messages fantômes.
- Partage : garantir une diffusion volontaire et
  séparée entre formations.
- Intégrité : éviter les fuites de renseignement et
  toute modification des ressources militaires.

### Limites
- Les équipements physiques ne conditionnent pas
  encore les liaisons.
- Messages interrompus non réessayés automatiquement.
- Pas encore de brouillage ou de congestion.
- Pas de fusion automatique des rapports.
- Connexion au moteur principal encore à réaliser.

### Suite
C2.2c.5b : relier les communications aux stocks
de radios, aux unités de transmissions et à leurs pertes.

# COMMIT 79028fc564d973ebb4b2ce9fb474babaf178ca1a #

## C2.2c.5b — Communications et ressources physiques

### Fonctionnalités
- Introduction des radios comme équipements physiques.
- Prise en compte des pertes et renforcements radio.
- Indisponibilité des communications lorsque les
  radios ou les opérateurs nécessaires sont absents.
- Dépendance possible de plusieurs QG à une compagnie
  spécialisée Signals.
- Recalcul des itinéraires en cas de rupture ou
  de rétablissement d'une capacité de communication.
- Maintien des alternatives par messager ou téléphone.

### Architecture
- Ajout de Radios dans CompanyComposition,
  DivisionComposition et FormationResourceTotals.
- Intégration des pertes radio dans
  HierarchicalEquipmentLossApplier.
- Événements Changed sur StrengthPool et PersonnelPool.
- TacticalRadioReadiness rattache les nœuds du réseau
  aux compagnies fournissant leurs moyens radio.
- Invalidation du cache uniquement lors d'un changement
  effectif de disponibilité.
- Abonnements libérés par Dispose().
- Conservation du routeur et du relais événementiel.

### Tests — intérêt
- Disponibilité : vérifier qu'une liaison radio nécessite
  du matériel et du personnel utilisables.
- Pertes : empêcher qu'une radio détruite reste active.
- Compagnies Signals : mesurer leurs conséquences
  sur plusieurs liaisons dépendantes.
- Cache : éviter les recherches répétées lorsque la
  capacité de communication ne change pas.
- Ressources : conserver le comptage physique unique.
- Transmission : empêcher la livraison par une liaison
  devenue indisponible.
- Intégrité : éviter les affectations invalides et
  les abonnements conservés inutilement.

### Limites
- Une radio disponible suffit à autoriser une liaison :
  pas encore de capacité simultanée ni de congestion.
- Moyens radio affectés explicitement aux nœuds.
- Téléphone et messager sans ressources physiques dédiées.
- Messages interrompus non réacheminés automatiquement.
- Pas encore de brouillage ni de restrictions de portée.
- Le moteur principal ne génère pas encore automatiquement
  toutes les signatures et transmissions.

### Suite
Pause d'intégration Avalonia : démonstration des
renseignements, réseaux de communication, ruptures
et mesures des performances en situation simulée.

# COMMIT 247904d9994e53ca59c6c7fb28dcc5f7c7d87815 # 

## C2.3a — Laboratoire d'intégration tactique Avalonia

### Objectifs
- Revenir au client après les itérations C2.2.
- Vérifier visuellement la cohérence des systèmes
  de perception et de transmission.
- Conserver la démonstration tactique existante.

### Fonctionnalités
- Scénario expérimental à événements chronologiques.
- Visualisation des positions physiques en mode développeur.
- Vues compagnie française, bataillon, division
  et compagnie allemande.
- Contacts suspectés et localisés représentés selon
  les renseignements effectivement disponibles.
- Simulation d'une coupure des transmissions radio.
- Acheminement alternatif de renseignements par messager.
- Réinitialisation du scénario.
- Premiers compteurs de performances.

### Architecture
- TacticalIntelligenceDemoScenario orchestre les
  systèmes existants sans modifier SimulationEngine.
- TacticalIntelligenceDemoWindow affiche les informations
  selon le point de vue sélectionné.
- Réutilisation de TacticalDetectionSystem,
  TacticalPerceptionState, TacticalCommunicationNetwork
  et TacticalNetworkIntelligenceRelay.
- Aucun nouveau moteur de combat ni double comptage
  des ressources.

### Vérifications
- Brouillard de guerre : empêcher l'affichage
  de positions ennemies inconnues.
- Communications : respecter les délais et les coupures.
- Mémoire : préserver les dates d'observation.
- Hiérarchie : distinguer les informations de chaque QG.
- Diagnostic : afficher les compteurs réseau et les
  durées de traitement des systèmes.

### Limites
- Activités de tir scénarisées, sans résolution balistique.
- Formations et positions fixes pendant la démonstration.
- Pas encore d'intégration automatique au moteur stratégique.
- Affichage destiné au diagnostic, non au jeu définitif.
- Profilage à compléter sur des scénarios plus importants.

### Suite
Corriger les anomalies observées dans Avalonia,
puis réaliser des benchmarks à différentes échelles
avant de reprendre le développement du combat tactique.

# COMMIT 71aeb44358abc258970beda4862e1f796e93b02f # 

## C2.3b — Profilage du moteur tactique

### Objectifs
- Mesurer les performances avant toute optimisation.
- Vérifier le passage à l'échelle des mécaniques tactiques.
- Séparer le coût du moteur et celui du client Avalonia.

### Instrumentation
- Nouveau mode `tactical` dans `WoF.Benchmarks`.
- Mesure de la détection, de la publication et des transmissions.
- Médiane, P95 et allocations mémoire par passe.
- Compteurs de recherches de routes et de réutilisation du cache.
- Comparaison de scénarios concentrés et répartis.
- Exports CSV et JSON reproductibles.

### Contrôles de validité
- Nombre de contacts potentiels documenté.
- Nombre de rapports publiés constant par passe.
- Réception attendue des rapports au QG divisionnaire.
- Vérification du repli vers les messagers après perte radio.
- Réchauffement avant les mesures.
- Scénarios de charge identiques entre les passes.

### Performance du client
- Instrumentation de la reconstruction de l'interface.
- Distinction explicite entre calcul, construction UI et rendu réel.
- Profilage graphique approfondi prévu après le benchmark moteur.

### Limites
- Charges synthétiques, sans résolution tactique des tirs.
- Pas encore de météo, de déplacements ou de congestion réseau.
- Résultats sensibles au matériel et aux paramètres .NET.
- Performances à interpréter uniquement après exécution réelle.

### Suite
Analyser les résultats, localiser les goulots d'étranglement
et n'optimiser que les parties dont le coût est démontré.
** Implémentation d'une pipeline githubactions CI pour la compilation et les tests ** 
(COMMITS 39c44634e8afd0ad2d0ac4ad39b27bb0efc18fbd & 19ca01670e7411ea8e98eda80584195b8f1e57cf)


# COMMIT e70bba554acdc6a7bdf91bad517f4d81dc2c7bb7 # 

## C2.3c.1 — Optimisation des validations d'appartenance

### Objectif
Réduire le coût CPU des validations répétées observé
lors du profilage C2.3c, sans modifier les règles
tactiques ni la mémoire des renseignements.

### Modifications
- Ajout de TacticalBattle.ContainsDeployment().
- Réutilisation de l'index existant Company → CompanyDeployment.
- Suppression des recherches linéaires ciblées dans
  TacticalPerceptionState et TacticalSignatureFrame.
- Uniformisation de la validation dans
  TacticalCommunicationNetwork.ForCompany().
- Aucune modification du détecteur de contacts,
  de la géométrie ou du routage.

### Garanties conservées
- Vérification par identité de référence.
- Rejet des déploiements étrangers à la bataille.
- Rejet des objets de déploiement non enregistrés.
- Validation complète avant mutation de la perception.
- Conservation des exceptions et des contrats publics.

### Tests
- Quatre nouveaux tests de non-régression.
- Exécution de la suite xUnit complète.
- Vérification CI sous Linux et Windows.

### Mesures
- Comparaison avec les références C2.3b.
- Scénarios à 192 compagnies concentrées et réparties.
- Médiane, P95, allocations et GC.
- Aucun gain annoncé avant les mesures.

### Suite
Après validation et mesure, reprendre le développement
des mécanismes de combat tactique. Les optimisations
des allocations et de l'indexation spatiale restent
reportées jusqu'à un nouveau besoin démontré.

# COMMIT 7fb0da68e834ce9837f276f35232711e8220a6be #

## C2.4a — Autorisation des tirs directs

## Objectif

Introduire les premières conditions d'ouverture du feu
tactique entre compagnies, en réutilisant les systèmes
existants de perception, géométrie, terrain et ressources.


## Fonctionnalités

- Profil de tir direct : portée et secteur angulaire.
- Vérification de l'appartenance à la bataille.
- Vérification de l'état de guerre entre les formations.
- Restrictions aux unités de première ligne.
- Vérification du personnel et de l'équipement d'infanterie.
- Acquisition obligatoire d'une localisation actuelle.
- Refus des contacts simplement suspectés ou périmés.
- Vérification de la portée et de l'orientation.
- Vérification des obstacles bloquant la ligne de vue.
- Résultat explicite indiquant la cause d'un refus.

## Architecture

- TacticalDirectFireEvaluator : décision pure de tir.
- TacticalDirectFireProfile : paramètres provisoires.
- TacticalPerceptionState.HasCurrentLocalization :
  consultation interne des pistes existantes.
- Aucune seconde base de données des unités ennemies.
- Aucun nouveau stock de ressources.
- Aucune mutation de la simulation pendant l'évaluation.

## Tests

- Détection réelle suivie d'une autorisation de tir.
- Contacts inconnus, suspectés et périmés.
- Portée et secteur angulaire.
- Obstacle entre le tireur et sa cible.
- Pertes de personnel et d'équipement.
- Tirs amis, réserve et auto-ciblage.
- Déploiements étrangers et positions inconnues.
- Validation des paramètres de tir.

## Limites

- Tir direct aux armes d'infanterie uniquement.
- Aucun projectile, aucune munition consommée.
- Aucun dégât ni perte appliquée.
- Pas encore de cadence de tir ni de rechargement.
- Pas de modélisation individuelle des armes.
- Pas de tirs indirects, suppression ou ciblage de zone.
- Pas de commandes de tir exposées à l'interface joueur.

## Suite

C2.4b : introduire les premiers événements de tir,
l'affectation d'armes et la consommation de munitions,
puis préparer une résolution reproductible des impacts.
```

Ajoute également au README principal :

<CodeBlock language="markdown" editable>
### Combat tactique — C2.4a

Le moteur dispose d'un premier évaluateur des conditions
d'ouverture du feu direct.

Une compagnie doit disposer d'hommes et d'équipement,
avoir une cible ennemie actuellement localisée, être
à portée et dans son secteur de tir, avec une ligne
de vue suffisamment dégagée.

L'évaluation est déterministe et ne modifie aucun stock.
La résolution des tirs, les munitions et les pertes seront
introduites dans les itérations suivantes.

Tests ciblés :

```bash
dotnet test -c Release \
  --filter FullyQualifiedName~TacticalDirectFireTests
```

# COMMIT 74c52d6c875e9efb3f4e97ae0ab4fc0a7b79e960 # 

## C2.4b.1 — Munitions hiérarchiques

### Objectif
Introduire des stocks physiques de munitions par compagnie,
avec agrégation aux niveaux bataillon et division.

### Fonctionnalités
- Quatre catégories provisoires de munitions.
- Inventaire individuel pour chaque compagnie.
- Consultation, consommation et réapprovisionnement.
- Refus des consommations supérieures aux stocks.
- Protection contre les quantités négatives et débordements.
- Agrégation hiérarchique sans second stock physique.
- Maintien de la compatibilité avec les ressources Legacy.

### Limites actuelles
- Aucune salve exécutée automatiquement.
- Aucun calcul d'impact ou de pertes tactiques.
- Aucun transfert logistique entre compagnies.
- Aucun modèle de calibre détaillé.
- Pas de sécurité pour les mutations concurrentes.

### Suite
C2.4b.2 : exécution de salves et consommation
effective de munitions pendant les combats.

# COMMIT 463d8c2832c741498f8a884d9c5cb3bda703fe16 # 

## C2.4b.2 — Exécution des salves tactiques

### Objectif
Passer de l'autorisation du tir direct à son exécution
physique, avec consommation réelle de munitions et
production d'événements inspectables.

### Fonctionnalités
- Ordres de tir directs entre compagnies.
- Vérification des armes et du personnel disponibles.
- Calcul du nombre de cartouches engagées.
- Consommation des stocks physiques des compagnies.
- Événements de salves sans exposition de la cible réelle.
- Validation des ordres avant toute mutation.
- Une seule phase de tir par bataille et par heure.
- Résultat inspectable de la dernière phase.

### Architecture
- TacticalFireOrder : demande interne de tir.
- TacticalFireEvent : événement de salve exécutée.
- TacticalFirePhaseResult : résultats d'une phase.
- TacticalDirectFireSystem : prépare et exécute les salves.
- TacticalDirectFireEvaluator : autorise ou refuse le tir.
- TacticalPerceptionState : fournit la piste actuelle.
- TacticalBattle : possède le système d'exécution.
- CompanyAmmunitionInventory : détient les munitions.

### Tests
- Salve réussie : vérifie la consommation exacte
  sans appliquer prématurément des dégâts.
- Perception : interdit les tirs sur cibles inconnues
  ou dont la localisation est périmée.
- Ressources : empêche les tirs sans suffisamment
  d'armes ou de munitions.
- Tirs adverses : vérifie l'indépendance des stocks
  pendant une phase commune.
- Répétition : empêche de débiter deux fois une phase.
- Validation : interdit les mutations partielles
  en présence d'ordres incohérents.

### Limites actuelles
- Armes légères uniquement.
- Une commande de salve par compagnie et par heure.
- Quantité de tirs déterminée explicitement par l'ordre.
- Aucune cadence, précision ou mécanique de rechargement.
- Aucune résolution des impacts ou des pertes.
- Pas de tir indirect ni de suppression.
- Exécution synchrone, monothread.
- Pas de raccordement automatique au tick opérationnel.
- Conservation de la dernière phase uniquement.

### Suite
C2.4c : définir et introduire la résolution des impacts
des tirs directs, puis préparer l'application des effets
physiques sur les compagnies.

# COMMIT 617226fb751deac0c7c21c33bbe6fcee93d15817 # 

## C2.4b.3 — Occupation et emprise tactique

### Objectif
Permettre à une compagnie de couvrir plusieurs secteurs
voisins tout en conservant un unique déploiement militaire.

### Fonctionnalités
- Emprise simplifiée à partir de la position,
  de l'orientation et de la largeur de front.
- Détection d'intersection entre l'emprise d'une
  compagnie et les secteurs voisins.
- Distinction entre affectation principale et couverture.
- Présence de plusieurs compagnies par secteur.
- Indexation spatiale pour des consultations rapides.
- Détection des changements invalidant l'index.
- Indicateur du nombre de compagnies couvrant un secteur.

### Architecture
- TacticalCompanyFootprint :
  représente le segment de front d'une compagnie
  et calcule ses intersections géométriques.

- TacticalSectorPresenceIndex :
  associe les secteurs à leurs compagnies affectées
  et aux compagnies dont le front les couvre.

- CompanyDeployment :
  conserve l'unique secteur principal d'affectation.

- TacticalGeometryMap :
  fournit les positions et orientations existantes.

- TacticalBattlefield :
  fournit les secteurs et leurs connexions.

### Tests
- Couverture multizone :
  vérifie qu'une compagnie peut couvrir plusieurs
  secteurs sans duplication.

- Appartenance hiérarchique :
  garantit que la cohabitation de compagnies
  ne modifie pas leur bataillon ou division.

- Géométrie :
  vérifie le calcul de l'emprise selon la largeur
  et l'orientation du front.

- Présence non positionnée :
  distingue affectation et occupation physique.

- Invalidation :
  empêche les consultations sur un index périmé.

- Isolation :
  interdit le mélange de secteurs et de batailles.

- Conservation des ressources :
  empêche le double comptage des hommes et munitions.

- Secteurs vides :
  garantit des consultations valides.

### Limites actuelles
- Emprise représentée par un segment de front.
- Géométrie des secteurs encore circulaire.
- Couverture limitée aux secteurs voisins directs.
- Index à reconstruire après changement spatial.
- Aucun déplacement tactique continu.
- Aucun effet de congestion ou de densité.
- Aucune extension automatique des capacités de tir.

### Suite
Introduire la résolution des impacts tactiques (C2.4c),
puis développer progressivement les mouvements et
la mise à jour incrémentale de l'index spatial.

# COMMIT bbd166ddc1331a8732eee0793d7e6e82a854331c #

## C2.4c.1 — Probabilités d'impact des tirs directs

### Objectif
Introduire un premier modèle probabiliste d'impact
pour les salves tactiques, sans appliquer de dégâts.

### Fonctionnalités
- Modèle de dispersion gaussienne bidimensionnelle.
- Dispersion dépendant de la distance de tir.
- Prise en compte de l'incertitude de localisation.
- Paramètres configurables pour les armes.
- Calcul de la probabilité d'impact par cartouche.
- Calcul du nombre statistique d'impacts attendus.
- Estimation des salves déjà exécutées.
- Résultats déterministes et sans mutation militaire.
- Consultation directe des pistes de renseignement.

### Architecture
- TacticalHitProfile :
  paramètres de dispersion et dimensions de la
  cible individuelle théorique.

- TacticalHitEstimate :
  résultat immuable d'une estimation statistique.

- TacticalHitProbabilityEvaluator :
  calcule la probabilité d'impact depuis la position
  du tireur et la localisation rapportée de la cible.

- TacticalPerceptionState :
  fournit les pistes actuelles par identifiant,
  sans exposer les unités ennemies réelles.

- TacticalDirectFireSystem :
  expose l'estimation des salves de sa dernière phase.

### Tests
- Modèle mathématique :
  vérifie l'exactitude de la formule gaussienne.

- Distance :
  vérifie la diminution de précision avec la portée.

- Incertitude :
  garantit qu'une localisation imprécise pénalise
  la probabilité d'impact.

- Renseignement :
  empêche l'utilisation de la position réelle
  de l'ennemi pour calculer la précision.

- Isolation des observateurs :
  interdit l'utilisation de pistes d'autres unités.

- Temporalité :
  rejette les localisations devenues périmées.

- Conservation des ressources :
  garantit que l'estimation ne consomme aucune
  munition et ne provoque aucune perte.

- Entrées invalides :
  protège les invariants mathématiques du modèle.

- Isolation des batailles :
  interdit le mélange de données de combats distincts.

### Limites actuelles
- Armes légères uniquement.
- Modèle statistique simplifié et non calibré
  historiquement.
- Cible individuelle théorique de forme circulaire.
- Incertitude de localisation assimilée à un écart-type.
- Pas encore d'exposition réelle des combattants.
- Pas de couvert, mouvement, stress ou suppression.
- Corrélation entre projectiles non modélisée.
- Aucune résolution aléatoire des impacts.
- Aucune perte humaine ou matérielle appliquée.
- Estimation à effectuer avant renouvellement
  des observations de la phase suivante.
- Aucun raccordement automatique au tick opérationnel.

### Suite
C2.4c.2 : introduire l'exposition des cibles,
les protections, le terrain et les positions défensives
avant de résoudre les impacts physiques.

# COMMIT 9d9cde5437383f4e2383c9ffbdacebb066f3c8eb # 

## C2.4c.2 — Exposition et protections tactiques

### Objectif
Prendre en compte l'exposition des combattants et
leurs protections dans l'estimation des impacts
des tirs directs.

### Fonctionnalités
- Trois postures : debout, accroupi, couché.
- Couvert local : végétation, bâtiment, retranchement.
- Coefficients d'exposition et d'interception configurables.
- Vérification des protections disponibles par secteur.
- Distinction entre terrain présent et couvert utilisé.
- Calcul des impacts théoriques non interceptés.
- Résolution interne de la cible réelle depuis une piste.
- Une seule disposition défensive par compagnie.
- Aucune nouvelle consommation ni perte militaire.

### Architecture
- TacticalDefensiveDisposition :
  représente la posture et le couvert d'une compagnie.

- TacticalDefenseProfile :
  définit les coefficients du modèle défensif.

- TacticalDefensiveState :
  conserve les dispositions réelles des compagnies
  appartenant à une bataille.

- TacticalBattle :
  possède l'état défensif de son engagement.

- TacticalPerceptionState :
  permet au moteur de retrouver la cible réelle
  depuis une piste actuelle, sans exposition publique.

- TacticalProtectedHitEvaluator :
  combine probabilité géométrique, exposition et couvert.

- TacticalDirectFireSystem :
  expose l'estimation protégée des salves exécutées.

### Tests
- Défense par défaut :
  évite d'attribuer automatiquement un couvert.

- Exposition :
  vérifie les effets des postures sur les probabilités.

- Protection :
  vérifie l'interception et la disponibilité du couvert.

- Isolation :
  empêche de mélanger les données de plusieurs batailles.

- Emprise multizone :
  évite de multiplier les protections d'une compagnie.

- Conservation :
  interdit toute mutation militaire pendant l'estimation.

- Renseignement :
  refuse les localisations périmées.

- Entrées invalides :
  protège les paramètres et les états défensifs.

### Limites actuelles
- Coefficients expérimentaux, non calibrés historiquement.
- Modèle multiplicatif simplifié.
- Une disposition défensive par compagnie entière.
- Les protections sont définies explicitement.
- Pas d'occupation détaillée des bâtiments et tranchées.
- Pas de résistance balistique par matériau.
- Pas de mouvement ou de changement automatique de posture.
- Pas encore de densité spatiale des combattants.
- Pas d'application des impacts ou des pertes.
- Estimations dépendant des états tactiques actuels.
- Pas d'intégration automatique au tick opérationnel.

### Suite
C2.4c.3 : introduire la résolution physique des impacts
et préparer la traduction en pertes humaines et
matérielles, sans double comptage opérationnel.

# COMMIT 8a83b8117e6cc19d2986f4ef5215ed46cacf1631 # 

## C2.4c.3 — Résolution des impacts tactiques

### Objectif
Transformer les probabilités d'impact en nombres entiers
d'impacts simulés, reproductibles et traçables.

### Fonctionnalités
- Capture de l'état tactique au moment du tir.
- Conservation du point visé et de la position réelle.
- Prise en compte du décalage entre ces positions.
- Résolution probabiliste des impacts par salve.
- Tirages reproductibles à partir d'une graine.
- Échantillonnage adapté aux grands volumes de tirs.
- Résolution unique de chaque phase.
- Conservation des résultats de la dernière phase.
- Aucune consommation supplémentaire de munitions.

### Architecture
- TacticalFireSnapshot :
  capture les données d'une salve au moment du tir.

- TacticalImpactResolver :
  calcule la probabilité réelle approximative
  et échantillonne le nombre entier d'impacts.

- TacticalImpactEvent :
  représente le résultat d'une salve résolue.

- TacticalImpactPhaseResult :
  regroupe les impacts d'une phase de combat.

- TacticalDirectFireSystem :
  conserve les instantanés et contrôle la résolution.

### Tests
- Bornes des impacts :
  empêche de dépasser les munitions dépensées.

- Cas extrêmes :
  protège les limites numériques du modèle.

- Décalage géographique :
  garantit qu'une erreur de visée réduit l'efficacité.

- Déterminisme :
  rend les résultats de combat reproductibles.

- Instantanés :
  préserve l'état historique de chaque salve.

- Résolution unique :
  empêche le double comptage des impacts.

- Ressources :
  interdit les pertes et consommations involontaires.

- Temporalité :
  permet des résolutions indépendantes à chaque heure.

### Limites actuelles
- Distribution spatiale des tirs encore simplifiée.
- Approximation pour les cibles décentrées.
- Modèle de dispersion non calibré historiquement.
- Corrélations entre projectiles non représentées.
- Cible individuelle théorique, pas encore
  une population de combattants exposés.
- Impacts non convertis en pertes humaines.
- Aucun dommage matériel ou effet de suppression.
- Aucun raccordement au combat opérationnel.
- Dernière phase seulement, sans historique complet.

### Suite
Modéliser les combattants exposés et convertir les
impacts en effets militaires, avec application des
pertes aux compagnies sans double comptage avec
le moteur opérationnel.


# COMMIT 26df117540de4574407fd9383281e48dd862a07b # 

## C2.4c.4 — Contacts des tirs avec les combattants

### Objectif
Calculer comment les salves de tir direct rencontrent
les combattants réellement exposés d'une compagnie.

### Fonctionnalités
- Répartition des hommes entre exposés, abrités
  et réserve.
- Conservation exacte des effectifs existants.
- Définition de la profondeur du front exposé.
- Utilisation de la largeur et de l'orientation
  réelles du déploiement tactique.
- Calcul de la probabilité qu'un projectile
  tombe dans la zone des combattants.
- Modèle agrégé de densité des silhouettes.
- Prise en compte des postures et protections.
- Tirage reproductible des contacts de projectiles.
- Regroupement des contacts par compagnie cible.
- Estimation des personnes distinctes atteintes.
- Instantanés des effectifs au moment du tir.
- Aucune perte ou consommation supplémentaire.

### Architecture
- TacticalPersonnelExposure :
  décrit la répartition agrégée des effectifs.

- TacticalPersonnelExposureState :
  conserve les répartitions par compagnie.

- TacticalFireSnapshot :
  enregistre la répartition et la géométrie
  des combattants au moment de la salve.

- TacticalPersonnelContactResolver :
  calcule la probabilité spatiale de contact
  et le nombre d'événements correspondants.

- TacticalDirectFireSystem :
  déclenche la résolution et regroupe les
  résultats par compagnie cible.

- TacticalImpactResolver :
  fournit le tirage binomial réutilisable.

### Tests
- Conservation des effectifs :
  interdit les répartitions incohérentes.

- Population exposée :
  vérifie que le nombre de combattants exposés
  modifie la probabilité de contact.

- Géométrie :
  vérifie les effets de la largeur du front
  et du point visé.

- Déterminisme :
  garantit la reproductibilité des tirages.

- Temporalité :
  préserve la répartition au moment du tir.

- Tirs multiples :
  produit un seul bilan par compagnie cible.

- Emprise multizone :
  évite de dupliquer les combattants entre secteurs.

- Conservation militaire :
  interdit toute perte non explicitement appliquée.

- Résolution unique :
  empêche de résoudre deux fois une phase.

### Limites actuelles
- Répartition des combattants encore manuelle.
- Distribution spatiale supposée uniforme.
- Surface de présence rectangulaire simplifiée.
- Pas encore de sous-groupes à positions distinctes.
- Silhouette humaine modélisée par une aire équivalente.
- Modèle statistique non calibré historiquement.
- Corrélation des rafales non représentée.
- Nombre de personnes distinctes seulement estimé.
- Contacts non convertis en blessures ou décès.
- Les contacts entre phases ne sont pas encore cumulés.
- Pas d'intégration au combat opérationnel.

### Suite
Introduire les conséquences des contacts sur les
combattants, distinguer les effets physiques et
appliquer les pertes aux véritables PersonnelPool,
sans double comptage avec le combat opérationnel.

# COMMIT 6bd7da475c3200c8684f50d3b5ef57b1b83a0b02 # 

## C2.4c.5 — Conséquences des tirs sur les combattants

### Objectif
Transformer les contacts de projectiles en nombres
entiers de combattants distincts atteints, puis
déterminer les conséquences physiques simulées.

### Fonctionnalités
- Résolution des combattants distincts atteints.
- Prise en compte des contacts répétés sur une personne.
- Echantillonnage sans objet individuel par soldat.
- Coût limité par les effectifs exposés.
- Conséquences : tués, blessés indisponibles,
  et atteintes sans incapacité durable.
- Probabilités de gravité configurables.
- Répartition exclusive des conséquences.
- Regroupement par compagnie cible.
- Résultats déterministes avec graine aléatoire.
- Résolution unique par phase.
- Aucune nouvelle consommation de munitions.
- Aucune mutation des effectifs réels.

### Architecture
- TacticalPersonnelEffectProfile :
  configure les probabilités de gravité.

- TacticalPersonnelEffectResult :
  représente les conséquences pour une compagnie.

- TacticalPersonnelEffectsPhaseResult :
  rassemble les conséquences d'une phase.

- TacticalPersonnelEffectResolver :
  échantillonne les personnes distinctes atteintes
  et répartit les conséquences.

- TacticalImpactResolver :
  fournit les tirages binomiaux et le générateur
  aléatoire déterministe existants.

- TacticalDirectFireSystem :
  conserve et contrôle la résolution des conséquences.

### Tests
- Contacts répétés :
  empêche de compter plusieurs fois un combattant.

- Conservation :
  garantit que les catégories de conséquence
  totalisent les personnes distinctes atteintes.

- Cohérence statistique :
  compare les tirages à l'espérance théorique.

- Probabilités extrêmes :
  vérifie les cas sans incapacité, blessure
  systématique et décès systématique.

- Plusieurs tireurs :
  garantit un unique bilan par compagnie cible.

- Reproductibilité :
  vérifie le déterminisme des résultats.

- Temporalité :
  protège les conséquences contre les changements
  survenus après les tirs.

- Ressources :
  garantit l'absence de pertes prématurées.

- Phases :
  interdit la double résolution et permet
  de traiter les phases successives.

### Limites actuelles
- Probabilités de gravité non calibrées historiquement.
- Contacts attribués uniformément aux hommes exposés.
- Aucune identité individuelle persistante.
- Les impacts répétés sur une personne ne modifient
  pas encore la gravité de ses blessures.
- Pas de distinction entre armes et calibres.
- Pas de blessures localisées ni de premiers secours.
- Pas de suppression ou de désorganisation.
- Les conséquences restent propres à chaque phase.
- Aucune application des pertes à PersonnelPool.
- Aucun raccordement au moteur opérationnel.

### Suite
C2.4c.6 : appliquer les pertes humaines aux
compagnies, protéger la résolution contre les
doublons et préparer la transition avec le moteur
de combat opérationnel.

# COMMIT 9f1e7f233e73765107435feed6f43e16f22d97e0 # 

## C2.4c.6 — Application des pertes tactiques

### Objectif
Appliquer les morts et blessés calculés par le combat
tactique aux véritables effectifs des compagnies,
puis faire remonter les résultats jusqu'aux divisions.

### Fonctionnalités
- Application directe des pertes aux PersonnelPool.
- Comptabilisation des tués et blessés indisponibles.
- Validation complète avant modification des effectifs.
- Vérification des effectifs présents au moment du tir.
- Application unique des conséquences d'une phase.
- Refus des bilans dupliqués ou incohérents.
- Compte rendu des pertes réellement appliquées.
- Mise à jour des totaux des bataillons et divisions.
- Compatibilité avec le retour des blessés au service.
- Invalidation des anciennes répartitions d'exposition.
- Aucune redistribution artificielle des pertes.

### Architecture
- TacticalPersonnelCasualtyApplier :
  valide les bilans et applique les pertes directement
  aux compositions physiques des compagnies.

- TacticalCompanyCasualtyApplication :
  décrit les pertes appliquées et les effectifs
  avant et après la phase.

- TacticalCasualtyPhaseResult :
  conserve le compte rendu d'application d'une phase.

- TacticalDirectFireSystem :
  vérifie l'origine des conséquences et empêche
  la double application de la dernière phase.

- PersonnelPool :
  reste la source unique des effectifs disponibles,
  morts et blessés au niveau de la compagnie.

- Battalion / Division :
  agrègent les ressources de leurs subordonnés
  sans recalculer ni redistribuer les pertes.

### Tests
- Remontée hiérarchique des pertes.
- Protection contre la double application.
- Validation des phases sans victime.
- Vérification de l'ordre des traitements.
- Rejet des résultats dont les effectifs sont périmés.
- Absence de mutation partielle sur bilan invalide.
- Refus des bilans dupliqués.
- Compatibilité avec le retour des blessés.
- Prise en compte des pertes dans la phase suivante.

### Limites actuelles
- Application tactique encore déclenchée explicitement.
- Combat opérationnel historique toujours actif.
- Pas encore de sélection exclusive du moteur de combat.
- Pas de transaction complète face aux exceptions externes.
- Conservation du dernier compte rendu seulement.
- Exposition des survivants à reconfigurer après pertes.
- Blessures encore fondées sur des paramètres provisoires.
- Aucun effet automatique sur le moral ou la retraite.
- Pas d'intégration complète au tick de simulation.

### Suite
C2.4c.7 : rendre le moteur tactique responsable
des pertes d'un engagement, supprimer le risque de
double calcul opérationnel et préparer la migration
définitive vers un moteur de combat tactique unique.

# COMMIT b7e6719416b8747901c4801944030fa632b75356 # 

## C2.4c.7 — Responsabilité unique du combat par engagement

### Objectif
Empêcher le calcul simultané des pertes par le moteur
opérationnel historique et le nouveau moteur tactique.

Préparer la migration vers un moteur de combat unique,
dans lequel les conséquences sont produites au niveau
des compagnies puis agrégées aux divisions.

### Fonctionnalités
- Mode de résolution défini par engagement.
- Enregistrement explicite des batailles tactiques.
- Attribution exclusive de la responsabilité du combat.
- Interdiction du changement de moteur en cours de bataille.
- Contournement des calculs opérationnels historiques
  pour les engagements pris en charge tactiquement.
- Conservation temporaire du moteur historique pour
  les engagements non encore migrés.
- Validation des phases tactiques avant chaque tick.
- Refus des heures tactiques incomplètes ou répétées.
- Prise en compte des divisions engagées non déployées.
- Blocage de l'avancement de l'horloge si une phase manque.
- Conservation de la résolution opérationnelle des
  engagements et de l'historique des batailles.
- Nettoyage des références tactiques à la fin des combats.

### Architecture
- EngagementCombatMode :
  distingue les engagements historiques et tactiques.

- EngagementSystem :
  enregistre les batailles tactiques, contrôle les modes,
  valide les heures et dirige le traitement des engagements.

- TacticalBattle :
  conserve le modèle tactique et ses compagnies déployées.

- TacticalDirectFireSystem :
  produit et applique les conséquences physiques
  des tirs aux compagnies.

- SimulationEngine :
  vérifie la disponibilité des phases tactiques
  avant de faire avancer l'horloge.

- CompanyComposition / PersonnelPool :
  restent les sources physiques des effectifs.

- Battalion / Division :
  agrègent les pertes des compagnies sans
  nouvelle répartition ni nouveau calcul aléatoire.

### Tests
- Mode de combat par défaut.
- Enregistrement tactique exclusif.
- Refus des engagements étrangers.
- Refus des phases tactiques manquantes.
- Absence de calcul opérationnel sur une phase vide.
- Absence de double application après des pertes tactiques.
- Protection contre le retraitement d'une même heure.
- Obligation de terminer les phases successives.
- Interdiction de migrer une bataille déjà traitée
  par le moteur opérationnel historique.
- Protection de l'horloge générale.

### Limites actuelles
- Deux modes coexistent temporairement.
- La responsabilité tactique doit être enregistrée
  explicitement avant le premier tick de combat historique.
- L'exécution tactique horaire reste orchestrée manuellement.
- Pas encore de génération automatique des ordres de tir.
- Les pertes d'organisation ne sont pas encore produites
  par le moteur tactique.
- Le combat tactique ne produit pas encore de dégâts
  sur les chars ou les autres matériels.
- La résolution de la victoire ne découle pas encore
  directement d'un modèle de cohésion tactique.
- Les engagements tactiques restent soumis aux règles
  opérationnelles existantes de fin de bataille.
- Les valeurs de létalité restent expérimentales.
- L'application des pertes conserve les limites
  transactionnelles du modèle monothread actuel.

### Suite
Créer l'orchestrateur horaire du combat tactique :
actualisation des observations, préparation des ordres,
exécution des salves, résolution des conséquences,
application des pertes et synchronisation opérationnelle.

Poursuivre ensuite la migration des effets militaires
vers le moteur tactique, afin de supprimer définitivement
les calculs de combat historiques.

# COMMIT 88981e4d8b13052e9f437ba4a75524f7af367d8e # 

## C2.4d.1 — Orchestration horaire du combat tactique

### Objectif
Automatiser le déroulement d'une heure de combat
tactique et synchroniser ses conséquences avec
le moteur général de simulation.

### Fonctionnalités
- Un seul orchestrateur par bataille tactique.
- Mise à jour automatique de la détection.
- Réutilisation des signatures et renseignements.
- Sélection provisoire des cibles localisées.
- Vérification des armes, effectifs et munitions.
- Exécution automatique des salves.
- Résolution des contacts avec les combattants.
- Calcul des blessés et tués.
- Application des pertes aux compagnies.
- Actualisation des combattants exposés survivants.
- Remontée hiérarchique des pertes aux divisions.
- Bilan horaire des ordres, salves et conséquences.
- Préparation avant avancement de l'horloge.
- Préservation du mode tactique manuel existant.
- Absence de double calcul des pertes opérationnelles.

### Architecture
- TacticalHourlyCombatSettings :
  centralise les profils et paramètres expérimentaux
  du cycle horaire.

- TacticalHourlyCombatOrchestrator :
  coordonne les étapes du combat et la sélection
  provisoire des ordres de tir.

- TacticalHourlyCombatResult :
  fournit un bilan compact de l'heure simulée.

- TacticalPersonnelExposureState :
  synchronise les répartitions des survivants
  après les pertes réellement appliquées.

- EngagementSystem :
  enregistre les orchestrateurs, vérifie la
  préparation des batailles et déclenche les cycles.

- SimulationEngine :
  exécute la préparation tactique avant d'avancer
  l'horloge et de traiter les engagements.

### Tests
- Exécution complète depuis un unique Tick().
- Conservation des pertes par remontée hiérarchique.
- Refus des tirs sans signature de détection.
- Vérification de la portée d'observation.
- Respect des combattants effectivement exposés.
- Prise en compte des survivants aux heures suivantes.
- Blocage du tick lorsqu'une position manque.
- Protection contre le retraitement de la même heure.
- Refus des orchestrateurs étrangers ou dupliqués.
- Compatibilité avec les engagements tactiques manuels.
- Conservation des effectifs en absence de létalité.

### Limites actuelles
- Politique automatique de tir volontairement simple.
- Première cible localisée et autorisée seulement.
- Pas encore de doctrine ou de priorisation des cibles.
- Pas encore de génération autonome des déploiements.
- Positions et signatures initiales à configurer.
- Signatures non actualisées automatiquement par l'activité.
- Renseignement partagé et chaîne de commandement
  non encore intégrés à la sélection des ordres.
- Pas de mouvement tactique automatique.
- Combat direct à armes légères uniquement.
- Paramètres de précision et de létalité non calibrés.
- Pas de suppression ni de cohésion tactique.
- Pas de résolution transactionnelle globale
  entre plusieurs batailles en cas d'exception.
- L'issue de la bataille dépend encore des règles
  opérationnelles existantes.
- Le moteur historique reste actif pour les engagements
  qui n'ont pas été migrés vers le mode tactique.

### Suite
Remplacer progressivement la sélection automatique
simplifiée par les véritables ordres tactiques.

Introduire les réactions au combat : suppression,
désorganisation, évolution des positions, repli et
rupture des formations.

Faire ensuite dépendre la fin des engagements
des résultats tactiques et non des anciens calculs
de puissance opérationnelle.

# COMMIT 450066582f469662d0511ef31ba31473fcd86786 # 

## C2.4d.2 — Suppression des compagnies sous le feu

### Objectif
Permettre aux tirs ennemis de réduire temporairement
l'efficacité d'une compagnie même lorsqu'ils
ne provoquent aucune perte humaine.

### Fonctionnalités
- Suppression tactique persistante par compagnie.
- Niveau de pression compris entre 0 et 100.
- Calcul des projectiles traversant la zone dangereuse
  autour des combattants exposés.
- Distinction entre contacts corporels et tirs menaçants.
- Accumulation des tirs de plusieurs compagnies.
- Récupération progressive en l'absence de feu.
- Réduction temporaire des armes engagées.
- Préservation du matériel et des effectifs physiques.
- Utilisation des instantanés au moment des salves.
- Résolution unique de la suppression par heure.
- Intégration optionnelle à l'orchestrateur horaire.
- Paramètres expérimentaux configurables.

### Architecture
- TacticalSuppressionProfile :
  paramètres de danger, pression, récupération
  et réduction de puissance de feu.

- TacticalSuppressionResolver :
  estime l'intensité des tirs menaçants à partir
  de la géométrie des salves exécutées.

- TacticalSuppressionState :
  conserve la pression des compagnies et
  sa récupération au fil des heures.

- TacticalBattle :
  possède l'état de suppression de ses compagnies.

- TacticalDirectFireSystem :
  résout la suppression de la dernière phase
  sans consommer de nouvelles munitions.

- TacticalHourlyCombatOrchestrator :
  applique la réduction de capacité de tir
  et actualise la suppression chaque heure.

### Tests
- Suppression sans morts ni blessés.
- Accumulation de plusieurs sources de tir.
- Récupération entre deux heures.
- Réduction de la puissance de feu.
- Protection contre la double application.
- Isolation des états entre batailles.
- Validation des paramètres.
- Intégration dans deux ticks successifs.
- Agrégation des pertes de plusieurs compagnies
  au niveau bataillon et division.

### Limites actuelles
- Paramètres non calibrés historiquement.
- Intensité de feu menaçant encore approximative.
- Pas de corrélation détaillée entre rafales.
- Influence du couvert sur la suppression à affiner.
- Réduction des tirs appliquée à l'heure suivante.
- Pas encore de posture automatiquement modifiée
  en réaction à la suppression.
- Pas de mouvement ni repli déclenché par la pression.
- Pas encore de cohésion propre au bataillon.
- Pas de transmission des effets psychologiques
  entre compagnies ou échelons de commandement.
- La variable Organization de la division
  n'est pas encore issue de la cohésion tactique.

### Suite
Développer la cohésion tactique des compagnies,
puis sa synthèse au niveau des bataillons.

Faire ensuite dépendre la tenue des positions,
les replis et les ruptures de formation des
pertes, de la suppression et du commandement.

Conserver les effectifs des compagnies comme
source unique des pertes humaines, agrégées
vers les bataillons et les divisions.

# COMMIT 35cc861b0b831252f6ab1db864e007101bb087c7 # 

## C2.4d.3 — Cohésion et désorganisation des compagnies

### Objectif
Introduire une cohésion tactique persistante au niveau
des compagnies, distincte des effectifs disponibles
et de la suppression momentanée.

### Fonctionnalités
- Cohésion initiale de 100 points par compagnie.
- État borné entre 0 et 100.
- Dégradation liée aux pertes humaines.
- Dégradation sous suppression prolongée.
- Distinction entre pression immédiate et
  désorganisation durable.
- Récupération progressive durant les périodes calmes.
- Blocage de la récupération sous forte suppression.
- Réduction de la capacité de tir des compagnies
  ayant perdu leur cohésion.
- Application des conséquences à l'heure suivante.
- Aucun retrait supplémentaire de personnel.
- Aucune destruction supplémentaire de matériel.
- Intégration optionnelle dans l'orchestrateur horaire.
- Résolution unique de la cohésion par phase.

### Architecture
- TacticalCohesionProfile :
  paramètres de dégradation, récupération et
  réduction de la capacité de tir.

- TacticalCohesionState :
  conserve la cohésion de chaque compagnie
  et applique ses variations horaires.

- TacticalCohesionCompanyReport :
  détaille les causes de variation d'une compagnie.

- TacticalCohesionPhaseResult :
  regroupe les bilans de cohésion d'une heure.

- TacticalBattle :
  possède l'état tactique de cohésion.

- TacticalHourlyCombatSettings :
  active et configure le modèle de cohésion.

- TacticalHourlyCombatOrchestrator :
  applique les effets sur les tirs puis met à jour
  la cohésion après les pertes et la suppression.

### Tests
- Cohésion initiale des compagnies.
- Influence des pertes humaines.
- Absence de double application des victimes.
- Première suppression sans désorganisation durable.
- Dégradation sous feu prolongé.
- Récupération durant les périodes calmes.
- Blocage de récupération sous forte suppression.
- Diminution des armes engagées.
- Préservation des équipements physiques.
- Protection contre les phases répétées.
- Rejet des heures incohérentes.
- Isolation entre batailles.
- Validation des paramètres.
- Intégration sur plusieurs ticks successifs.

### Limites actuelles
- Coefficients expérimentaux non calibrés.
- Cohésion uniforme au niveau de chaque compagnie.
- Pas encore de cohésion propre aux bataillons.
- Les différentes fonctions des soldats au sein
  d'une compagnie ne sont pas encore distinguées.
- Pas de modélisation spécifique des officiers,
  sous-officiers ou pertes du commandement.
- Fatigue, terrain et météo non intégrés.
- Effets des doctrines et de l'entraînement absents.
- Pas de panique ou de rupture automatique.
- Pas de repli tactique lié au niveau de cohésion.
- La variable Organization des divisions n'est
  pas encore dérivée des échelons tactiques.
- Les coefficients cumulés de suppression et
  de cohésion restent à équilibrer.

### Suite
C2.4d.4 — Introduire la capacité de combat et la
cohésion tactique des bataillons en tenant compte
de l'état de leurs compagnies.

Préparer ensuite les mécanismes de rupture,
de repli et de perte de contrôle des positions.

À terme, faire remonter les états tactiques
jusqu'à la division afin de remplacer
l'ancien calcul indépendant d'organisation.

# COMMIT e4c4866270ab03b3e3b180d09d8ec5a8b3ff5e58 # 

## C2.4d.4 — Cohésion et capacité opérationnelle des bataillons

### Objectif
Évaluer l'état tactique des bataillons à partir des
effectifs et de la cohésion de leurs compagnies.

Distinguer leur capacité globale à combattre
de leur capacité à tenir un secteur prioritaire.

### Fonctionnalités
- Évaluation de la cohésion globale du bataillon.
- Calcul de la capacité de combat disponible.
- Pondération des compagnies selon leur rôle tactique.
- Prise en compte des effectifs autorisés et disponibles.
- Pondération particulière du front prioritaire.
- Attribution explicite d'un secteur prioritaire.
- Évaluation de la capacité à tenir ce secteur.
- États de mission :
  - Unassigned
  - Capable
  - AtRisk
  - UnableToHold
- Calcul dynamique sans nouveau stock de ressources.
- Conservation de l'influence des compagnies détruites.
- Prise en compte des changements d'effectifs et de cohésion.
- Synthèse automatique après chaque tick tactique.
- Aucune création de pertes humaines supplémentaires.
- Aucun recalcul indépendant des pertes au niveau bataillon.

### Architecture
- TacticalBattalionAssessmentProfile :
  définit les pondérations et les seuils de mission.

- TacticalBattalionAssessmentSystem :
  agrège les états des compagnies et évalue
  la capacité opérationnelle des bataillons.

- TacticalBattalionAssessment :
  représente les indicateurs calculés d'un bataillon.

- TacticalBattalionMissionStatus :
  décrit la capacité évaluée à tenir sa mission.

- TacticalBattle :
  donne accès au système d'évaluation des bataillons.

- TacticalHourlyCombatSettings :
  active optionnellement les évaluations.

- TacticalHourlyCombatOrchestrator :
  produit les bilans après les conséquences tactiques
  de chaque heure.

### Intérêt des tests
- Vérifier les indicateurs d'un bataillon intact.
- Contrôler les effets des pertes du front prioritaire.
- Distinguer pertes secondaires et rupture prioritaire.
- Conserver l'influence des compagnies détruites.
- Vérifier l'absence de tenue sans première ligne.
- Ne pas inventer une mission lorsqu'elle est absente.
- Rejeter les évaluations de bataillons partiellement déployés.
- Actualiser les bilans après récupération des blessés.
- Empêcher toute modification des ressources pendant l'évaluation.
- Vérifier l'isolation entre batailles.
- Garantir une seule évaluation par bataillon représenté.
- Vérifier l'intégration dans plusieurs ticks successifs.

### Limites actuelles
- Pondérations et seuils expérimentaux.
- Cohésion du bataillon calculée, non stockée.
- Pas encore de cohésion autonome du commandement.
- Pas de représentation du PC de bataillon.
- Pas de prise en compte de la perte des officiers.
- Missions prioritaires encore configurées manuellement.
- Pas d'attribution automatique depuis DivisionTacticalOrder.
- Bataillons partiellement déployés non évaluables.
- Bataillons entièrement absents de la bataille non évalués.
- Pas encore de transfert automatique des réserves.
- Pas encore de modification des ordres selon l'état du bataillon.
- Pas de rupture ou de repli tactique automatique.
- Division.Organization reste indépendante de ces évaluations.

### Suite
C2.4d.5 — Introduire les premières réactions tactiques
aux situations de rupture : perte de tenue du secteur,
repli et demande de réorganisation.

Faire ensuite remonter la capacité opérationnelle
des bataillons vers la division et préparer le
remplacement définitif de l'ancien système
d'organisation opérationnelle.

# COMMIT 15ac54d9bd13d669861f5f22b321600a6160a4e0 # 
## C2.4d.5 — Rupture du front et réactions tactiques

### Objectif
Transformer les évaluations tactiques des bataillons
en états persistants et en demandes de réaction.

Distinguer les positions menacées, les ruptures
confirmées et les situations rétablies, sans déclencher
automatiquement une retraite opérationnelle.

### Fonctionnalités
- Suivi de l'état du front prioritaire par bataillon.
- États Unassigned, Holding, Threatened et
  RuptureConfirmed.
- Confirmation des situations critiques sur
  plusieurs heures consécutives.
- Hystérésis pour éviter les changements d'état
  artificiels autour des seuils.
- Confirmation du rétablissement sur plusieurs heures.
- Réinitialisation du suivi lors d'un changement
  de secteur prioritaire.
- Demande de réorganisation lorsqu'une position
  devient menacée.
- Demande de renfort lors d'une rupture confirmée,
  lorsque des réserves sont disponibles.
- Demande de repli lorsqu'une rupture est confirmée
  et qu'aucune réserve n'est disponible.
- Identification des compagnies de première ligne
  concernées par chaque demande.
- Identification des réserves candidates.
- Émission des demandes uniquement lors d'un
  changement d'état ou de réaction nécessaire.
- Bilans de réaction disponibles après chaque tick.
- Validation des rapports avant modification de l'état.
- Aucun nouveau calcul de pertes humaines ou matérielles.
- Aucune modification automatique des positions.
- Aucun déclenchement de Division.IsBroken.

### Architecture
- TacticalBattalionReactionProfile :
  configure les délais de confirmation et la marge
  de récupération.

- TacticalBattalionReactionState :
  conserve les états de rupture des bataillons,
  applique l'hystérésis et génère les demandes.

- TacticalBattalionReactionRequest :
  identifie la réaction demandée, le bataillon,
  son secteur et les compagnies concernées.

- TacticalBattalionReactionPhaseResult :
  rassemble les états et les nouvelles demandes
  produits pendant une heure.

- TacticalBattle :
  possède le système de suivi des réactions.

- TacticalHourlyCombatSettings :
  active optionnellement les réactions.

- TacticalHourlyCombatOrchestrator :
  traite les réactions après l'évaluation
  de cohésion et de capacité des bataillons.

### Intérêt des tests
- Vérifier qu'un bataillon intact tient son secteur.
- Vérifier la demande de réorganisation en cas de menace.
- Exiger deux heures critiques avant confirmation.
- Empêcher la répétition inutile des mêmes demandes.
- Distinguer les réactions avec et sans réserves.
- Adapter les demandes lorsque les réserves disparaissent.
- Exiger un rétablissement durable après rupture.
- Réinitialiser les compteurs lors d'un changement
  de mission ou d'une interruption horaire.
- Ne générer aucune demande sans mission attribuée.
- Refuser les rapports dupliqués et les phases répétées.
- Garantir qu'un traitement invalide ne modifie pas
  partiellement l'état des bataillons.
- Vérifier l'absence de pertes supplémentaires.
- Vérifier le fonctionnement sur deux vrais ticks.

### Limites actuelles
- Seuils et délais expérimentaux.
- Les demandes ne sont pas encore exécutées.
- Pas encore de déplacement tactique automatique.
- Pas de transfert effectif de réserves entre secteurs.
- Pas de sélection d'une destination de repli.
- Pas encore de vérification des itinéraires de retraite.
- Les états de rupture sont liés au secteur prioritaire,
  et non à une géométrie détaillée de toute la ligne.
- Pas encore de prise en compte de l'encerclement.
- Pas d'intervention autonome du commandement.
- Absence de simulation de transmission des demandes.
- Pas de modification directe de Division.Organization.
- Pas de transition automatique vers Division.IsBroken.
- Les évaluations doivent représenter tous les
  bataillons déployés dans la bataille.
- Les index des bataillons pourront être optimisés
  lorsque les effectifs simulés deviendront très grands.

### Suite
C2.4d.6 — Exécution contrôlée des réactions tactiques.

Permettre au commandement d'accepter ou refuser
une demande, de mobiliser des compagnies de réserve
et de préparer un repli vers une position valide.

Relier progressivement les mouvements tactiques
à l'évolution des secteurs, puis faire remonter
les résultats vers le commandement divisionnaire.


# COMMIT e6e4b80133897b04ac06f51404b5e93bf97985d0 # 
## C2.4d.6 — Exécution contrôlée des réactions tactiques

### Objectif
Permettre au commandement d'accepter ou de refuser
les demandes tactiques des bataillons, puis d'exécuter
des transferts de compagnies entre secteurs adjacents.

Maintenir une séparation entre les demandes,
les décisions et les mouvements effectivement réalisés.

### Fonctionnalités
- Acceptation ou refus explicite des demandes tactiques.
- Validation de l'origine des demandes.
- Protection contre les décisions répétées.
- Sélection d'une compagnie de réserve pour les renforts.
- Sélection d'une compagnie concernée pour les replis.
- Vérification de l'appartenance au bon bataillon.
- Contrôle des secteurs et des connexions.
- Refus des transferts vers un secteur non adjacent.
- Refus des replis vers un secteur occupé par l'ennemi.
- Calcul de durée selon la distance et la vitesse.
- Conservation des mouvements en cours entre les ticks.
- Arrivée uniquement après la durée calculée.
- Revalidation des conditions de repli à l'arrivée.
- Changement de secteur et de rôle après transfert.
- Mise à jour des positions géométriques.
- Invalidation des anciens index spatiaux.
- Réinitialisation du couvert lors d'un déplacement.
- Actualisation des combattants exposés à l'arrivée.
- Suspension des tirs automatiques pendant le transfert.
- Bilans de mouvements et d'arrivées disponibles.
- Aucun nouveau calcul de pertes humaines.
- Aucun changement artificiel de cohésion.
- Conservation du moteur tactique comme source
  unique des conséquences physiques du combat.

### Architecture
- TacticalReactionMovementProfile :
  configure les vitesses et la répartition initiale
  des hommes exposés à l'arrivée.

- TacticalReactionExecutionState :
  vérifie les décisions, crée les ordres de mouvement,
  conserve les transferts et traite les arrivées.

- TacticalSectorMovementOrder :
  représente un transfert entre secteurs adjacents
  avec son heure d'émission et d'arrivée.

- TacticalMovementPhaseResult :
  fournit les transferts achevés ou bloqués.

- CompanyDeployment :
  autorise un changement contrôlé de secteur et de rôle.

- TacticalGeometryMap :
  autorise une relocalisation et versionne ses changements.

- TacticalSectorPresenceIndex :
  détecte les changements de déploiement ou de géométrie.

- TacticalDefensiveState :
  abandonne le couvert devenu invalide après déplacement.

- TacticalHourlyCombatOrchestrator :
  traite les arrivées avant la détection et les tirs,
  puis continue le cycle tactique normal.

### Intérêt des tests
- Vérifier qu'un ordre accepté ne téléporte pas la compagnie.
- Vérifier la durée de déplacement.
- Vérifier le secteur et le rôle après arrivée.
- Vérifier l'absence de pertes supplémentaires.
- Vérifier la répartition des survivants après renfort.
- Vérifier la sortie de première ligne après repli.
- Rejeter les destinations ennemies ou non connectées.
- Refuser les demandes falsifiées ou déjà décidées.
- Vérifier que le refus n'entraîne aucun déplacement.
- Détecter les index spatiaux périmés.
- Vérifier le blocage si une destination devient ennemie.
- Préserver la compatibilité avec les réactions
  et les combats développés précédemment.

### Limites actuelles
- Déplacement limité à un secteur adjacent par ordre.
- Pas encore de pathfinding tactique multi-secteurs.
- Pas d'interpolation géométrique pendant le transit.
- Les déplacements restent représentés à l'échelle horaire.
- Pas de combat spécifiquement simulé sur les liaisons.
- La compagnie reste localisée au secteur de départ
  jusqu'à la validation de son arrivée.
- Vitesse et exposition à l'arrivée expérimentales.
- Fatigue, terrain et météo non intégrés à la vitesse.
- Les demandes de réorganisation sont seulement acquittées.
- Pas de réorganisation physique automatique.
- Pas de génération automatique d'un nouvel itinéraire
  si la destination devient inaccessible.
- Pas de file persistante de demandes de commandement.
- Les décisions restent à fournir explicitement.
- Les déplacements ne sont pas encore transactionnels
  avec l'ensemble des systèmes du tick.
- Pas de changement automatique de mission divisionnaire.
- Aucune traduction directe vers Division.IsBroken.

### Suite
C2.4d.7 — Déplacements continus et itinéraires tactiques.

Introduire le pathfinding sur plusieurs secteurs,
la progression géométrique sur les liaisons
et la gestion des contacts pendant le déplacement.

Faire ensuite dépendre les décisions du commandement
des positions, des missions et des réserves disponibles.

Poursuivre la remontée des conséquences tactiques
des compagnies vers les bataillons et les divisions.

# COMMIT b0b2869bc69f5e933b73f2f805b695923e16040a # 

## C2.4d.7 — Itinéraires multi-secteurs et progression tactique

### Objectif
Remplacer les transferts tactiques à arrivée différée
par une progression géométrique suivie à chaque tick.

Permettre aux compagnies de parcourir plusieurs
secteurs successifs sans téléportation.

### Fonctionnalités
- Recherche du plus court itinéraire par Dijkstra.
- Prise en compte des distances des connexions.
- Évitement des secteurs ennemis intermédiaires.
- Possibilité de renforcer un secteur final contesté.
- Refus des itinéraires inexistants.
- Validation de la géométrie de tous les secteurs.
- Enregistrement de l'itinéraire complet dans l'ordre.
- Distinction entre heure théorique et arrivée effective.
- Suivi de la distance cumulée parcourue.
- Progression horaire sur chaque liaison.
- Interpolation des coordonnées tactiques.
- Franchissement de plusieurs liaisons dans un tick.
- Actualisation des secteurs aux points de passage.
- Conservation du rôle tactique jusqu'à destination.
- État explicite IsInTransit sur les compagnies.
- Révision des index spatiaux pendant le transit.
- Indisponibilité tactique temporaire dans les
  évaluations de capacité des bataillons.
- Exclusion des compagnies en transit des contacts
  habituels de première ligne.
- Détection expérimentale des contacts sur les liaisons.
- Suspension de la progression en cas de proximité ennemie.
- Reprise possible lorsque le contact disparaît.
- Revalidation des secteurs avant franchissement.
- Annulation d'un trajet devenu inaccessible.
- Retour au dernier secteur atteint en cas d'annulation.
- Bilans horaires des positions, progressions,
  contacts et mouvements terminés.
- Préservation des hommes, munitions et équipements.
- Aucune perte ni désorganisation artificielle.

### Architecture
- TacticalRouteFinder :
  recherche d'itinéraire sur le graphe tactique.

- TacticalSectorRoute :
  liste des secteurs successifs et distance totale.

- CompanyDeployment :
  identifie les compagnies actuellement en transit.

- TacticalGeometryMap :
  actualise les positions intermédiaires sur les liaisons.

- TacticalReactionExecutionState :
  conserve les itinéraires, traite la progression horaire,
  les passages de secteur et les interruptions.

- TacticalMovementProgress :
  expose la position courante et la distance parcourue.

- TacticalTransitContact :
  signale un contact géométrique potentiel
  pendant le déplacement.

- TacticalSectorPresenceIndex :
  évite de considérer automatiquement une compagnie
  en transit comme occupant son ancien secteur.

- TacticalBattalionAssessmentSystem :
  n'attribue plus immédiatement la capacité de combat
  d'une compagnie en transfert à sa mission précédente.

### Intérêt des tests
- Vérifier le choix du plus court trajet.
- Vérifier l'évitement des secteurs interdits.
- Refuser les chemins impossibles.
- Tester la progression géométrique en cours de trajet.
- Contrôler les distances cumulées par tick.
- Vérifier les itinéraires traversant plusieurs secteurs.
- Préserver la cohérence des secteurs intermédiaires.
- Tester la suspension lors d'un contact ennemi.
- Vérifier la reprise après disparition du contact.
- Bloquer un mouvement si une destination devient ennemie.
- Conserver les pertes humaines sans double application.
- Préserver les anciens scénarios de C2.4d.6.

### Limites actuelles
- Pas de simulation sous-horaire.
- Géométrie interpolée entre les centres des secteurs.
- Distance de graphe pouvant différer de la distance
  géométrique directe entre les centres.
- Pas encore de polylignes routières détaillées.
- Aucune accélération ni décélération des unités.
- Vitesse de déplacement uniforme et expérimentale.
- Terrain, fatigue et météo non intégrés au mouvement.
- Pas encore de combat direct sur une liaison.
- Les contacts de transit sont internes au moteur,
  sans identification automatique par les unités.
- Pas de pertes humaines causées par les contacts
  de transit eux-mêmes.
- Pas de recalcul automatique de route en cas de blocage.
- Annulation ramenant la compagnie au dernier secteur
  atteint, sans simulation du retour partiel sur la liaison.
- Les autres unités mobiles sont traitées
  séquentiellement durant le tick.
- Pas encore de résolution simultanée des croisements.
- Les contacts de transit ne sont pas encore transmis
  à la chaîne de renseignement.
- Pas de pathfinding tenant compte du coût de combat.
- Pas encore de déplacement ordonné librement
  en dehors des demandes tactiques de C2.4d.5.
- Pas de sauvegarde dédiée de l'état des mouvements.

### Suite
C2.4d.8 — Contacts et engagements sur les liaisons.

Étendre la détection tactique aux compagnies en transit,
puis raccorder les rencontres aux tirs, à la suppression
et aux pertes humaines sans créer de moteur parallèle.

Introduire ensuite la résolution simultanée de plusieurs
mouvements et la gestion des croisements de compagnies.

Préparer enfin les ordres tactiques de manœuvre
indépendants des seules réactions de rupture.

# COMMIT e71d339604adbb4d767b44187d64b6e6c785e1b8 # 

## C2.4d.8a — Indexation spatiale des compagnies

### Objectif
Réduire le coût de recherche des contacts
pendant les déplacements tactiques.

Remplacer le parcours global des compagnies
par une recherche spatiale locale, sans modifier
les règles existantes de contact ou de combat.

### Fonctionnalités
- Création d'un index spatial par grille de hachage.
- Cellules géométriques de taille configurable.
- Une cellule de stockage par compagnie positionnée.
- Recherche des unités candidates le long d'un segment.
- Parcours des cellules traversées par la trajectoire.
- Consultation des cellules voisines selon le rayon.
- Prise en charge des coordonnées négatives.
- Suppression des doublons de candidats.
- Conservation de l'ordre des déploiements.
- Actualisation locale après chaque déplacement.
- Mise à jour lors des passages de secteur.
- Mise à jour lors des arrivées et annulations.
- Détection des index périmés via les révisions.
- Statistiques de recherche et d'occupation.
- Index construit une seule fois par tick concerné.
- Aucune modification des ressources militaires.
- Aucun nouveau calcul de tirs ou de pertes.
- Compatibilité avec les contacts de C2.4d.7.

### Architecture
- TacticalCompanySpatialIndex :
  index dynamique des positions des compagnies.

- TacticalSpatialIndexStatistics :
  expose les statistiques de fonctionnement.

- TacticalReactionMovementProfile :
  configure la taille des cellules spatiales.

- TacticalReactionExecutionState :
  construit l'index horaire, consulte les candidats
  locaux et actualise les positions indexées.

- TacticalGeometryMap :
  reste la source des positions géométriques réelles.

- TacticalBattle :
  conserve les déploiements et leurs identités.

### Intérêt des tests
- Vérifier la sélection des unités proches.
- Exclure les unités situées loin du mouvement.
- Tester les coordonnées négatives.
- Vérifier l'absence de candidats dupliqués.
- Préserver l'ordre des déploiements.
- Détecter les changements géométriques non indexés.
- Valider le rafraîchissement local de l'index.
- Rejeter les configurations invalides.
- Préserver la détection des contacts de transit.
- Vérifier l'absence de pertes humaines supplémentaires.
- Préserver tous les anciens tests tactiques.

### Limites actuelles
- Indexation des positions, pas encore des
  trajectoires simultanées complètes.
- La résolution des mouvements reste séquentielle.
- Les compagnies qui se croisent dans le même tick
  peuvent encore nécessiter une détection spécifique.
- Pas de calcul de distance temporelle minimale
  entre deux trajectoires mobiles.
- Les rayons de contact ne tiennent pas encore
  compte de toute l'emprise des compagnies.
- Les zones extrêmement denses restent coûteuses.
- Taille des cellules encore expérimentale.
- Certains autres traitements utilisent toujours
  des parcours globaux.
- Pas encore de benchmark de charge validé.
- Aucun nouveau mécanisme de combat ajouté.

### Suite
C2.4d.8b — Détection simultanée des croisements.

Préparer les trajectoires de toutes les compagnies
mobiles avant leur application.

Indexer les segments parcourus pendant chaque tick
et rechercher les paires de trajectoires proches.

Déterminer ensuite si deux compagnies se rapprochent
au même moment, sans dépendre de l'ordre de traitement.

Préparer le raccordement aux renseignements,
aux tirs, à la suppression et aux pertes humaines
dans C2.4d.8c.


# COMMIT  60b8688b218e92cdf92630b435ea82889ca03a65# 

## C2.4d.8b — Détection simultanée des croisements

### Objectif
Détecter les rencontres potentielles entre compagnies
sur une même heure indépendamment de l'ordre
de traitement des mouvements.

Prendre en compte le temps de passage aux positions
communes, sans introduire de nouveau moteur de combat.

### Fonctionnalités
- Préparation simultanée des trajectoires des compagnies.
- Segments de mouvement horodatés sur [0, 1].
- Représentation des compagnies stationnaires.
- Prise en compte des arrivées avant la fin du tick.
- Filtrage spatial des segments par sweep and prune.
- Calcul de la distance minimale sur la période commune.
- Distinction des croisements géométriques
  et des rencontres au même moment.
- Filtrage des compagnies alliées.
- Suppression des événements dupliqués par paire.
- Ordre déterministe des rencontres.
- Résolution conservatrice des conflits de mouvement.
- Suspension simultanée des compagnies concernées.
- Stabilisation des suspensions lorsque celles-ci
  créent de nouvelles rencontres potentielles.
- Maintien des mouvements indépendants.
- Séparation entre prédiction et application des mouvements.
- Conservation d'un mode séquentiel de compatibilité.
- Statistiques de filtrage et de résolution.
- Aucun nouveau calcul de pertes humaines.
- Aucun tir ou consommation de munitions supplémentaire.

### Architecture
- TacticalTimedTrajectorySegment :
  portion de trajectoire associée à un intervalle
  temporel normalisé.

- TacticalSimultaneousContactDetector :
  sélectionne les paires candidates et calcule
  leur proximité spatiale au même instant.

- TacticalPredictedEncounter :
  décrit une rencontre potentielle et son temps.

- TacticalSimultaneousMovementResolver :
  stabilise les décisions de suspension des compagnies.

- TacticalReactionMovementProfile :
  active optionnellement les rencontres simultanées.

- TacticalReactionExecutionState :
  sépare la préparation des mouvements,
  leur résolution et leur application.

### Intérêt des tests
- Vérifier les rencontres sur une même liaison.
- Refuser les faux contacts à des instants différents.
- Détecter les rencontres avec les unités stationnaires.
- Exclure les compagnies alliées.
- Empêcher les doublons lors d'itinéraires segmentés.
- Garantir des résultats indépendants de l'ordre d'entrée.
- Vérifier la suspension des deux compagnies opposées.
- Vérifier la stabilisation des suspensions.
- Préserver les effectifs et les ressources.
- Garantir la non-régression des mouvements précédents.

### Limites actuelles
- Les rencontres restent des prédictions géométriques.
- Les tirs et pertes en mouvement ne sont pas simulés.
- Les suspensions interviennent dès le début du tick.
- La progression exacte jusqu'au moment de contact
  n'est pas encore appliquée.
- Les calculs utilisent les centres des compagnies.
- Les largeurs de formation ne sont pas intégrées.
- Les différences d'altitude ne sont pas prises
  en compte dans la distance de contact.
- Les zones extrêmement denses restent coûteuses.
- Les contacts ne produisent aucun renseignement
  automatiquement connu du commandement.
- Les performances à très grande échelle
  doivent encore être mesurées.

### Suite
C2.4d.8c — Raccordement des engagements mobiles
au système de combat tactique existant.

Faire interagir les rencontres mobiles avec la détection,
les ordres de tir, les munitions, les pertes,
la suppression et la cohésion, sans second moteur de combat.

Affiner ensuite les interruptions pour arrêter les unités
au moment du contact plutôt qu'au début de l'heure.

# COMMIT 6ca7491309b9627930949da6a4a96f627780bd23 # 

## C2.4d.8c — Combats tactiques pendant les manœuvres

### Objectif
Permettre aux compagnies de combattre lorsqu'elles
rencontrent des adversaires pendant leurs déplacements.

Réutiliser intégralement les systèmes existants de
détection, de tir, de munitions, de pertes,
de suppression et de cohésion.

### Fonctionnalités
- Calcul du premier instant de contact physique.
- Distinction entre prédiction et rencontre atteinte.
- Positionnement des compagnies au point de contact.
- Interruption des mouvements lors d'une rencontre.
- Stabilisation des trajectoires et des contacts.
- Contacts physiques vérifiés avant engagement.
- Détection visuelle indépendante pour chaque camp.
- Prise en compte des signatures et des obstacles.
- Possibilité de combattre pour les unités en transit.
- Participation des réserves surprises en mouvement.
- Répartition des hommes exposés sans création d'effectifs.
- Limitation des tirs au temps restant après le contact.
- Intégration des tirs mobiles aux tirs stationnaires.
- Une seule phase de tir par heure.
- Une seule consommation des munitions.
- Une seule application des pertes humaines.
- Suppression et cohésion calculées par le moteur existant.
- Maintien de la remontée des pertes vers les bataillons.
- Bilans distincts des combats mobiles.
- Aucun moteur de combat secondaire.
- Aucun renseignement ennemi créé artificiellement.

### Architecture
- TacticalFirstMobileContactSolver :
  détermine le premier instant de contact.

- TacticalConfirmedMobileContact :
  représente une rencontre physiquement atteinte.

- TacticalMobileEngagementState :
  conserve les paires réellement engagées
  pour l'heure tactique courante.

- TacticalReactionExecutionState :
  prépare les mouvements, détecte les rencontres,
  arrête les compagnies puis valide leurs positions.

- TacticalContactDetector et TacticalContactEvaluator :
  ajoutent les contacts mobiles aux candidats
  de détection habituels.

- TacticalDetectionSystem :
  applique les règles de visibilité existantes.

- TacticalDirectFireEvaluator :
  autorise les tirs entre compagnies engagées
  sur les liaisons.

- TacticalHourlyCombatOrchestrator :
  regroupe tous les tirs et applique une seule fois
  leurs conséquences humaines et tactiques.

### Intérêt des tests
- Vérifier les vrais instants de contact.
- Éliminer les faux croisements temporels.
- Conserver les positions physiques cohérentes.
- Empêcher les tirs sans visibilité ni localisation.
- Garantir le respect des obstacles et des portées.
- Vérifier les combats des unités mobiles.
- Vérifier les effectifs des réserves engagées.
- Vérifier la consommation unique des munitions.
- Empêcher les doubles pertes humaines.
- Vérifier la suppression et la cohésion.
- Contrôler la remontée des pertes aux bataillons.
- Préserver les combats stationnaires.
- Garantir des résultats déterministes à graine fixée.
- Préserver les tests des itérations précédentes.

### Limites actuelles
- Le combat reste résolu à l'échelle horaire.
- Pas encore de salves individualisées à la seconde.
- La durée de tir est approximée.
- Les contacts utilisent les centres des compagnies.
- Pas encore de largeur réelle des formations mobiles.
- Les différences d'altitude ne définissent pas
  encore une distance de contact tridimensionnelle.
- Pas de doctrine spécifique aux embuscades.
- Pas de comportement autonome de contournement.
- Pas de repli automatique après un engagement mobile.
- Les compagnies peuvent rester immobilisées en contact
  jusqu'à l'évolution des ordres ou des conditions.
- Pas encore de système détaillé de fatigue du mouvement.
- Les performances de grandes batailles restent
  à mesurer et à optimiser.
- Le mode de combat mobile reste optionnel
  pendant la phase de validation.

### Suite
C2.4d.8d — Benchmarks et optimisation des combats mobiles.

Mesurer séparément :
- la préparation des trajectoires ;
- la recherche des rencontres ;
- la détection visuelle ;
- les autorisations et exécutions de tirs ;
- la résolution des pertes ;
- la suppression et la cohésion.

Comparer des batailles dispersées et concentrées
avec plusieurs centaines et milliers de compagnies.

Identifier les goulots d'étranglement réels
avant de poursuivre les mécanismes tactiques.



# COMMIT 27037e540ff4ee1890174e5a4ac02257322671c5 # 

### C2.4d.8d.3a — Enregistreur de performances

**Objectif**

Créer un outil facultatif pour mesurer les performances
des différentes phases de combat tactique.

**Fonctionnalités**

- Mesure haute résolution avec Stopwatch.
- Mesure des allocations mémoire du thread courant.
- Identification des différentes phases tactiques.
- Cumul des mesures répétées pour une même phase.
- Comptage des appels par phase.
- Capture indépendante des statistiques.
- Réinitialisation entre les échantillons.
- Tests unitaires de l'enregistreur.

**Architecture**

- TacticalBenchmarkPhase : identification des phases.
- TacticalPhaseMeasurement : résultat d'une mesure.
- TacticalPhaseTimingRecorder : collecte et agrégation.
- StartMark : capture du début d'une mesure.

**Limites actuelles**

- Enregistreur non encore raccordé au moteur.
- Mesures limitées au thread courant.
- Aucun profilage du moteur complet à ce stade.
- Le surcoût de l'instrumentation reste à mesurer.

**Suite**

C2.4d.8d.3b — Instrumentation des phases
de TacticalHourlyCombatOrchestrator.


# COMMIT 27effc6e356cf51c575a2cfa56e4c0382900d545 # 

### C2.4d.8d.3b — Instrumentation de l'orchestrateur

**Objectif**

Mesurer individuellement les phases du combat tactique
sans modifier les décisions militaires.

**Fonctionnalités**

- Enregistreur facultatif dans l'orchestrateur.
- Mesure de la validation initiale.
- Mesure de la préparation des participants mobiles.
- Mesure de la détection tactique.
- Mesure de la préparation des ordres de tir.
- Mesure de l'exécution des tirs.
- Mesure des contacts et effets sur le personnel.
- Mesure de l'application des pertes.
- Mesure de la réconciliation des effectifs exposés.
- Mesure de la suppression et de la cohésion.
- Mesure des évaluations et réactions des bataillons.
- Tests de non-régression avec et sans instrumentation.

**Architecture**

- TacticalHourlyCombatOrchestrator :
  accepte un TacticalPhaseTimingRecorder facultatif.
- TacticalBenchmarkPhase :
  identifie les opérations mesurées.
- TacticalPhaseTimingRecorder :
  collecte et cumule les statistiques.

**Limites actuelles**

- Détail interne des déplacements non encore instrumenté.
- Runner non encore raccordé aux nouvelles mesures.
- Les allocations des threads secondaires ne sont pas mesurées.
- Le surcoût de l'instrumentation reste à quantifier.
- Les benchmarks à grande échelle restent à effectuer.

**Suite**

C2.4d.8d.3c — Instrumentation de
TacticalReactionExecutionState :
préparation des trajectoires, détection,
stabilisation et application des mouvements.

# COMMIT 4f4ced20cf43edddfec747b5328eea738e2f9cad # 

### C2.4d.8d.3c — Instrumentation des mouvements mobiles

**Objectif**

Mesurer séparément les différentes opérations du
moteur de déplacement tactique, sans modifier
les résultats des mouvements et des combats.

**Fonctionnalités**

- Enregistreur facultatif transmis au moteur de mouvement.
- Mesure de la préparation des positions et trajectoires.
- Mesure des détections de contacts mobiles.
- Cumul des détections lors des passes de stabilisation.
- Mesure des décisions d'arrêt et des trajectoires tronquées.
- Mesure de la projection des positions finales.
- Mesure de l'application physique des déplacements.
- Mesure de la confirmation et publication des contacts.
- Comptage des appels pour chaque sous-phase.
- Mesure des allocations mémoire par sous-phase.
- Tests d'identité avec et sans instrumentation.

**Architecture**

- TacticalReactionExecutionState :
  instrumente AdvanceHourWithMobileCombat.

- TacticalHourlyCombatOrchestrator :
  transmet l'enregistreur facultatif au moteur.

- TacticalPhaseTimingRecorder :
  cumule les mesures exclusives par catégorie.

**Limites actuelles**

- Mesures détaillées concentrées sur le mode mobile.
- Modes séquentiel et simultané historique non instrumentés
  dans cette sous-étape.
- Aucun export détaillé via le runner pour le moment.
- Surcoût de l'instrumentation non encore quantifié.
- Allocations mesurées sur le thread courant.
- Campagne à grande échelle non encore effectuée.

**Suite**

C2.4d.8d.3d — Raccordement du runner de benchmarks
aux mesures détaillées.

Permettre les exports JSON et CSV des temps et
allocations par phase, comparer le même scénario
avec et sans instrumentation et quantifier son coût.

# COMMIT c3f75568be75c813b1f5212be62e600d9385078e # 

### C2.4d.8d.3d — Export des performances par phase

**Objectif**

Raccorder l'instrumentation du moteur tactique au
runner de benchmarks pour identifier les phases
les plus coûteuses de la simulation.

**Fonctionnalités**

- Option facultative --phases pour le mode full.
- Transmission du recorder à l'orchestrateur.
- Réinitialisation après préparation des batailles.
- Collecte des mesures après chaque tick chronométré.
- Durée et allocations par phase.
- Comptage des appels de chaque phase.
- Statistiques agrégées : moyenne, médiane et P95.
- Export JSON des mesures individuelles et agrégées.
- Export CSV avec colonnes dédiées à chaque phase.
- Préservation du format CSV existant sans --phases.
- Tests de reproductibilité et de non-régression.
- Comparaison du coût du benchmark instrumenté
  avec celui du benchmark classique.

**Architecture**

- TacticalMobileBenchmarkScenarioFactory :
  accepte un enregistreur facultatif.

- TacticalMobileCombatBenchmark :
  pilote la collecte, calcule les statistiques
  et exporte les résultats.

- TacticalPhaseTimingRecorder :
  conserve les mesures exclusives par phase.

- TacticalHourlyCombatOrchestrator :
  exécute le combat avec ou sans instrumentation.

- TacticalReactionExecutionState :
  fournit les temps détaillés des mouvements.

**Limites actuelles**

- La précision des mesures dépend du matériel.
- L'instrumentation introduit un léger surcoût.
- Certaines opérations de synthèse restent hors mesure.
- Les allocations concernent le thread courant.
- Les benchmarks à grande échelle restent à réaliser.
- Aucune optimisation du moteur dans cette sous-étape.

**Suite**

C2.4d.8d.4 — Campagne de benchmarks à grande échelle.

Comparer les performances sur 100, 500, 1000
et 3000 compagnies, en variantes dispersées
et concentrées.

Identifier les phases dominantes puis préparer
les optimisations ciblées de C2.4d.8d.5.

# COMMIT (Optimize) dfe0c73ca89feaa06a67c6afd953dbb07de69192 # 
### Itérations d'optimisations 

### C2.4d.8d.5a.1 — Evaluation paresseuse de la visibilité

**Objectif**

Réduire les calculs géométriques et les allocations
pendant la détection tactique, particulièrement
dans les batailles concentrées.

**Modifications**

- Conservation des candidats de contact existants.
- Suppression de l'évaluation géométrique complète
  systématique dans TacticalDetectionSystem.Update.
- Vérification anticipée des signatures.
- Filtrage préalable selon la portée visuelle.
- Calcul de l'orientation uniquement si nécessaire.
- Evaluation des obstacles uniquement lorsqu'une
  observation visuelle est potentiellement possible.
- Préservation indépendante des observations sonores.
- Aucun changement des règles militaires.

**Architecture**

TacticalDetectionSystem utilise directement
les candidats de TacticalContactDetector.

TacticalContactEvaluator reste inchangé et
disponible pour les autres systèmes.

**Validation**

- Tests des limites de portée.
- Tests de détection acoustique.
- Tests des observations bidirectionnelles.
- Régression sur la suite tactique existante.
- Benchmarks avant/après à 500 compagnies.

**Limites**

- Les paires candidates sont toujours matérialisées.
- Pas encore d'index spatial pour la détection visuelle.
- Le coût des pistes et des ordres de tir reste inchangé.
- Les gains doivent être confirmés par benchmark.

**Suite**

C2.4d.8d.5a.2 — Selon les résultats, réduire
les allocations et la construction des candidats
dans les batailles très denses.

**Résultats** 

Les résultats des benchmarks apres opti sont peu concluants bien qu'une petite optimisation a été notée, donc il faut explorer d'autres solutions. 


### C2.4d.8d.5a.2 — Parcours direct des contacts candidats

**Objectif**

Réduire les allocations et les coûts intermédiaires
de la détection tactique dans les batailles denses.

**Modifications**

- Ajout de TacticalContactDetector.VisitCandidates.
- Parcours direct des paires ennemies.
- Préservation de l'ordre et des règles de sélection.
- Conservation de l'API historique Detect.
- Suppression de la liste intermédiaire de candidats
  dans TacticalDetectionSystem.Update.
- Préservation de l'application atomique des observations.

**Validation prévue**

- Test d'identité des candidats et de leur ordre.
- Suite complète des tests militaires.
- Benchmarks full 500 sparse et full 500 dense.
- Comparaison des temps et allocations avant/après.

**Limites**

- Le nombre de paires examinées reste inchangé.
- Les observations sont toujours matérialisées.
- La complexité des secteurs très denses reste à traiter.
- Les gains doivent être confirmés par benchmark.

**Suite**

Selon les résultats : profilage plus fin de
TacticalPerceptionState et de la détection géométrique.


### C2.4d.8d.5a.3 — Instantané de détection tactique

**Objectif**

Réduire les calculs répétés dans la détection
tactique, particulièrement dans les batailles denses.

**Modifications**

- Instantané par passe des positions tactiques.
- Instantané des signatures visuelles et acoustiques.
- Calcul unique de la portée visuelle par compagnie.
- Calcul unique de distance par paire candidate.
- Calcul direct de l'orientation relative.
- Suppression des relations spatiales intermédiaires
  dans le chemin de détection.
- Préservation des candidats et observations existants.
- Aucune donnée conservée entre deux heures.

**Validation prévue**

- Tests de renouvellement des signatures.
- Tests de visibilité directionnelle.
- Suite complète des tests tactiques.
- Comparaison militaire avant/après.
- Benchmarks sparse et dense à 500 compagnies.

**Limites**

- Le nombre de paires candidates reste inchangé.
- Les observations et pistes restent matérialisées.
- Le coût de TacticalPerceptionState n'est pas optimisé.
- Aucun nouvel index spatial n'est introduit.

**Suite**

Analyser le coût résiduel de la détection et
déterminer si une indexation spatiale spécifique
ou une optimisation de la perception est justifiée.


### C2.4d.8d.5a.5 — Visibilité sans obstacles

**Objectif**

Réduire le coût de la détection visuelle
lorsqu'aucun obstacle géométrique n'est présent.

**Modifications**

- Chemin rapide pour les corridors sans obstacle.
- Suppression des TacticalSightResult temporaires
  sur ce chemin d'exécution.
- Préservation des contraintes numériques.
- Conservation de l'évaluateur historique
  pour tous les corridors avec obstacles.
- Aucune modification des règles de perception.

**Validation prévue**

- Test de visibilité sans obstacle.
- Test des corridors de longueur quasi nulle.
- Test de blocage par obstacle.
- Suite complète des tests tactiques.
- Comparaison des résultats militaires.
- Benchmarks sparse et dense à 500 compagnies.

**Limites**

- Aucun filtrage spatial supplémentaire.
- Les TacticalObservationEvent restent alloués.
- Le coût de TacticalPerceptionState.Apply
  reste inchangé.
- Les gains CPU restent à mesurer.

**Suite**

Optimisation ciblée de la validation
des secteurs dans TacticalPerceptionState.Apply,
particulièrement pour les scénarios dispersés.


### C2.4d.8d.5a.6 — Validation rapide des secteurs

**Objectif**

Supprimer la recherche linéaire répétée des
secteurs lors de la validation des observations.

**Modifications**

- Ajout de TacticalBattlefield.ContainsSectorId.
- Réutilisation du dictionnaire des secteurs existant.
- Suppression du parcours LINQ Any pour chaque
  observation.
- Préservation de la validation atomique des pistes.
- Aucun changement des règles de perception.

**Tests**

- Recherche par identifiant.
- Prise en compte des nouveaux secteurs.
- Rejet des identifiants inconnus.
- Absence de mutation sur observation invalide.
- Suite complète de non-régression.

**Limites**

- Le nombre d'observations reste inchangé.
- Le traitement des pistes conserve ses allocations.
- Le gain dépend du nombre de secteurs par bataille.

**Suite**

Analyser le coût résiduel des allocations dans
TacticalPerceptionState.Apply et déterminer
si le dimensionnement des collections temporaires
peut être amélioré.


### C2.4d.8d.5a.7 — Préallocation des paires d'observation

**Objectif**

Réduire les redimensionnements de la collection
temporaire utilisée pour détecter les observations
dupliquées dans TacticalPerceptionState.Apply.

**Modifications**

- Initialisation du HashSet avec observations.Count.
- Réduction des agrandissements de sa table interne.
- Conservation de la validation atomique.
- Aucun changement du traitement des pistes.

**Validation**

- Test de plusieurs observations distinctes.
- Rejet des doublons sans mutation partielle.
- Conservation des identifiants des pistes.
- Suite complète des tests tactiques.
- Benchmarks sparse et dense.

**Limites**

- Les événements d'observation restent alloués.
- Les dictionnaires de pistes restent inchangés.
- Le nombre de contacts à traiter reste identique.
- Les gains de performance restent à mesurer.

**Suite**

Examiner les allocations persistantes de pistes
et les coûts de génération des contacts en dense.


### C2.4d.8d.5a.8 — Détection omnidirectionnelle

**Objectif**

Supprimer les calculs d'orientation inutiles
lorsque le champ de vision couvre 360 degrés.

**Modifications**

- Chemin rapide pour FieldOfViewDegrees == 360.
- Suppression de Math.Atan2 sur ce chemin.
- Suppression des conversions d'angles inutiles.
- Préservation du calcul historique pour les
  champs de vision inférieurs à 360 degrés.
- Aucun changement des règles de détection.

**Validation prévue**

- Observation d'une cible située derrière l'unité.
- Conservation du comportement à champ limité.
- Respect de la portée visuelle.
- Respect des obstacles.
- Suite complète de non-régression.
- Benchmarks sparse et dense.

**Limites**

- Les paires candidates sont toujours parcourues.
- Les observations valides restent matérialisées.
- Aucun changement de complexité algorithmique.

**Suite**

Réexaminer le coût des paires candidates
dans les secteurs très denses et préparer
une optimisation structurelle du parcours.


### C2.4d.8d.5b.1 — Parcours fusionné des trajectoires

**Objectif**

Réduire les parcours redondants de la liste des
segments actifs lors de la détection des contacts
entre compagnies en mouvement.

**Modifications**

- Fusion du retrait des segments expirés et
  de l'examen des contacts candidats.
- Compactage en place de la liste active.
- Conservation de l'ordre des segments.
- Suppression des parcours RemoveAll séparés.
- Aucun changement des règles géométriques
  ou temporelles de détection.

**Validation prévue**

- Test de stabilité de l'ordre d'entrée.
- Comparaison des statistiques avant/après.
- Conservation des premiers contacts.
- Suite complète des tests militaires.
- Benchmarks sparse et dense à 500 compagnies.

**Limites**

- Les paires spatialement proches restent examinées.
- Le coût des calculs de premier contact est inchangé.
- La complexité du pire cas reste quadratique.
- Les gains doivent être confirmés par benchmark.

**Suite**

C2.4d.8d.5b.2 — Selon les mesures,
réduire le coût des comparaisons géométriques
et diplomatiques dans les mouvements denses.

### OPT-C2.4d.8d.5 — Optimisation des combats tactiques

**Statut :** Première série d'optimisations validée.

**Objectif**

Améliorer les performances des combats tactiques, notamment dans les situations de forte concentration de compagnies, sans modifier les résultats de la simulation.

**Optimisations réalisées**

- Évaluation conditionnelle des lignes de vue.
- Suppression des listes intermédiaires de contacts candidats.
- Préparation d'un instantané des signatures et positions.
- Chemin rapide de visibilité sans obstacles.
- Validation des secteurs par dictionnaire.
- Préallocation des collections temporaires de perception.
- Suppression des calculs angulaires pour une vision à 360°.
- Fusion des parcours de segments actifs dans la détection des contacts mobiles.

**Résultats mesurés**

Sur le scénario dense à 500 compagnies :

- Tick complet : 148,513 ms initialement, contre environ 122 ms après optimisations.
- Détection tactique : 72,141 ms initialement, contre 41,143 ms après 5a.8.
- Détection des contacts mobiles : réduction de 4,3 % lors de 5b.1.

Sur le scénario sparse :

- Détection tactique : 3,754 ms initialement, contre 0,958 ms après 5a.8.
- Détection des contacts mobiles : réduction de 32,8 % lors de 5b.1.

Les résultats proviennent de campagnes de benchmarks distinctes et restent sensibles à la variabilité des latences.

**Validation**

- 584 tests réussis.
- Build Release sans erreur ni avertissement.
- Résultats militaires identiques.
- Conservation des contacts, des trajectoires et des instants de première rencontre.
- Conservation du déterminisme des scénarios testés.

**Limites actuelles**

- Le pire cas de la détection spatiale reste quadratique.
- Les secteurs très denses produisent toujours un grand nombre de comparaisons.
- Les P95 présentent encore une variabilité significative.
- Une optimisation structurelle reste nécessaire pour les batailles massives.

**Suite prévue**

C2.4d.8d.5b.2 — Réduction des calculs répétés lors de la détection des contacts mobiles, puis validation par benchmarks et tests de non-régression.

# COMMIT (Optimize) e203b76b1e84f8aa751e7fc38d2ae75323a06e10 #

### OPT-C2.4d.8d.5b.2 — Précalcul cinématique

**Statut : expérimentation fonctionnellement validée,
non retenue dans l'état actuel.**

**Objectif**

Réduire les calculs répétés de vitesse et les
accès aux pays dans la détection mobile.

**Résultats**

- 586 tests réussis.
- Équivalence militaire octet pour octet.
- Amélioration de 8,4 % de la détection sparse.
- Régression mesurée de 2,0 % de la détection dense.
- Augmentation des allocations d'environ 27 ko/tick.
- Aucun gain global convaincant en forte densité.

**Décision**

Conserver les tests géométriques et revenir
au détecteur de référence, sous réserve des
prochaines mesures.

**Suite**

Profiler le coût de ClosestApproach et
TacticalFirstMobileContactSolver.Find avant
de concevoir une éventuelle mutualisation
des calculs cinématiques.

**Iterations optis annexes**

### OPT-C2.4d.8d.5b.4 — Tri direct des contacts

**Statut : expérimental, validation fonctionnelle acquise.**

- 588 tests réussis.
- Sorties militaires identiques octet pour octet.
- Réduction de 8,8 % des allocations de
  MovementContactDetection en dense.
- Régression CPU constatée sur une campagne dense.
- Décision de conservation reportée après
  une comparaison de montée en charge.

### C2.4d.8d.5b.5 — Validation de la scalabilité

**Objectif**

Comparer les performances des tris LINQ et
Array.Sort sur des batailles de 250, 500 et
1 000 compagnies.

**Méthode**

- Builds Release indépendants.
- Campagnes comparatives alternées.
- Mesures par phase et allocations.
- Validation des résultats militaires.
- Aucune modification des règles du moteur.

**Suite**

Décider de la conservation de 5b.4, puis
identifier les limites de passage à l'échelle
et les prochaines optimisations structurelles.

### C2.4d.8d.5b.9 — Séparation des segments mobiles

**Statut : expérimentation non retenue.**

**Objectif**

Éviter l'examen des couples de segments
immobiles pendant la détection mobile.

**Résultats**

- 597 tests réussis.
- Équivalence militaire confirmée.
- Réduction de 27 à 31 % des candidats.
- Nombre de comparaisons exactes inchangé.
- Aucun gain de latence dense reproductible
  démontré.
- Léger surcoût mémoire observé.

**Décision**

Revenir à l'algorithme de 5b.8.
Conserver les tests de non-régression.

**Enseignement**

Une diminution du nombre de candidats ne
garantit pas une diminution du temps CPU.

Le passage à l'échelle devra privilégier
une meilleure organisation des interactions
militaires plutôt que l'entretien de
collections supplémentaires.



# COMMIT c00c699c228760028f8f6ec7fa6e358cf86d6345 # 

### C2.4d.9a — Publication de la cohésion tactique

**Objectif**

Rendre observable l'évolution horaire de la
cohésion des compagnies à partir du système
tactique déjà implémenté.

**Modifications**

- Publication de LastCohesionPhase dans
  TacticalHourlyCombatOrchestrator.
- Conservation du rapport retourné par ApplyHour.
- Consultation de la cohésion avant et après
  chaque heure de combat.
- Distinction entre pertes dues aux victimes,
  au feu soutenu et récupération.
- Aucun changement des règles militaires.

**Validation prévue**

- Test de bout en bout du tir jusqu'à la cohésion.
- Vérification des pertes physiques appliquées.
- Vérification des agrégats de bataillon et division.
- Vérification de la compagnie non touchée.
- Vérification du comportement sans profil.
- Suite complète des tests Release.
- Contrôle du benchmark tactique.

**Limites**

- La cohésion demeure liée au déploiement tactique.
- Elle est réinitialisée dans une nouvelle bataille.
- L'organisation opérationnelle de la division
  reste indépendante.
- Aucune nouvelle mécanique de retraite ou de défaite.

**Suite**

C2.4d.9b — Étudier la continuité de l'état
de cohésion des compagnies et sa relation
avec l'organisation opérationnelle.

# COMMIT a4d52b1ad1c8d434026a61bbbb5e3377d269e1c3 # 

### C2.4d.9b.1 — Cohésion persistante des compagnies

**Objectif**

Faire de la compagnie militaire la source
de vérité de sa cohésion.

**Fonctionnalités**

- Cohésion initiale à 100.
- Stockage persistant dans Company.
- Conservation de l'état entre contextes tactiques.
- Suppression du stockage redondant par déploiement.
- Réutilisation des formules existantes.
- Conservation de LastCohesionPhase.
- Aucun changement de l'organisation divisionnaire.

**Validation prévue**

- Tests de cohésion et de double application.
- Vérification de la conservation de l'état.
- Vérification de l'indépendance des compagnies.
- Build Release et suite complète de tests.
- Benchmark de non-régression.

**Limites**

- Persistance en mémoire pendant la simulation ;
  la sauvegarde sur disque n'est pas traitée.
- Pas encore de récupération hors combat.
- Le cycle de deux engagements successifs
  reste à tester intégralement.
- Aucun lien nouveau avec Division.Organization.

**Tests**
Le nouveau test vérifie avec le vrai `SimulationEngine` que la même `Company` allemande conserve sa cohésion et ses effectifs après la clôture du premier engagement et son redéploiement dans un second engagement d’identifiant différent.

Il vérifie aussi la suppression initiale à zéro dans la nouvelle bataille, les rapports horaires indépendants, le rejet des déploiements étrangers, l’absence de double application des pertes et la conservation de l’ancien rapport. L’heure tactique suivante reprend exactement la cohésion héritée dans `CohesionBefore`.


# COMMIT dc98901022d5161e5aeff71f4e79d1a982ddcadc # 

### C2.4d.9b.3b — Récupération de cohésion hors combat

**Objectif**

Permettre aux compagnies de récupérer
progressivement leur cohésion entre les
engagements militaires.

**Fonctionnalités**

- Conditions de repos partagées entre les
  systèmes d'organisation et de cohésion.
- Récupération horaire configurable.
- Taux nul par défaut pour compatibilité.
- Récupération limitée à 100.
- Exclusion des divisions engagées,
  en retraite, en transit ou menacées.
- Exclusion des participants d'une bataille
  terminée pendant l'heure.
- Protection contre les doubles applications.
- Conservation de la cohésion dans Company.
- Aucun changement de l'organisation divisionnaire.

**Validation**

- Tests de récupération et d'éligibilité.
- Tests de clôture d'engagement.
- `CompanyRecoversBetweenDistinctTacticalEngagements` vérifie le gain de 3 points de cohésion après une heure de repos et sa reprise dans `CohesionBefore` au second engagement.
- Vérification de l'application unique.
- Comparaison des bilans militaires.
- Build Release et suite complète de tests.

**Limites**

- Pas encore de récupération en mouvement.
- Pas d'influence de la logistique.
- Taux hors combat à équilibrer.
- Pas de modification des ruptures tactiques.

**Suite**

C2.4d.9c — État et capacités des bataillons :
cohésion agrégée, effectifs disponibles,
répartition des compagnies et secteurs tenus.

# COMMIT 09d4f0146b41dac686313c9cb2856e0066ada5c4 # 

### C2.4d.9d — Continuité du front des bataillons

**Objectif**

Détecter les interruptions dans le dispositif
de première ligne d'un bataillon à partir des
secteurs qu'il est chargé de défendre.

**Fonctionnalités**

- Analyse d'un ensemble explicite de secteurs
  de responsabilité.
- Utilisation des connexions du champ tactique.
- Identification des composantes de positions
  physiquement occupées.
- Identification des régions non occupées.
- Distinction entre intervalles intérieurs,
  extrémités non couvertes et régions sans appui.
- Exclusion des réserves, soutiens et compagnies
  en transit du calcul d'occupation physique.
- Réutilisation des évaluations sectorielles
  existantes.
- Rapports en lecture seule, sans nouveau stock
  militaire ni modification des combats.

**Validation**

- Tests de continuité et de fragmentation.
- Tests de régions non occupées consécutives.
- Tests des affectations et des transits.
- Vérification de la non-mutation.
- Build Release et suite complète des tests.

**Limites**

- Les classifications sont topologiques.
- Aucune orientation géométrique du front.
- Pas encore de pression ennemie sectorisée.
- Pas de percée militaire automatique.
- Pas de mouvement ni de renfort déclenché.
- Pas encore de raccordement automatique au tick.

**Suite**

C2.4d.9e — Pression ennemie locale et
identification des positions exploitables.



# COMMIT 38ac3a07731aaf7f379d38670ce0bcfb3ea099f6 # 

### C2.4d.9e — Présence ennemie et exposition locale

**Objectif**

Identifier les forces ennemies physiquement
présentes dans les secteurs d'un bataillon
et autour des intervalles non couverts.

**Fonctionnalités**

- Réutilisation des rapports de continuité 9d.
- Distinction des présences ennemies dans
  le secteur et dans les secteurs adjacents.
- Comptage des compagnies et effectifs ennemis.
- Filtrage par les relations diplomatiques.
- Exclusion des réserves, transits et
  compagnies sans effectifs de l'occupation
  ennemie de première ligne.
- Absence de double comptage des positions
  adjacentes à plusieurs secteurs.
- Rapports calculés sans mutation militaire.

**Limites**

- Diagnostic fondé sur la situation réelle,
  non sur les renseignements du commandant.
- Aucune mesure de supériorité de feu.
- Aucune ligne de vue ni distance de tir évaluée.
- Aucune attaque ou percée déclenchée.
- Aucun effet sur Division.Organization.
- Aucun raccordement automatique au tick.

**Suite**

Étudier la pression ennemie réellement
exercée sur les positions, à partir des
contacts et du combat existants, puis
les possibilités physiques d'exploitation
des intervalles du front.

# COMMIT 142432e4d5da88729a827f9952a06822bb2bdc85 # 

### C2.4d.9f — Pression de feu effective par secteur

**Objectif**

Faire remonter vers les secteurs du bataillon
la pression de feu deja resolue sur les
compagnies de premiere ligne.

**Fonctionnalites**

- Exploitation des vrais rapports de suppression.
- Nombre de compagnies recevant des tirs menacants.
- Somme des projectiles menacants attendus.
- Somme descriptive de la suppression ajoutee.
- Suppression courante maximale du secteur.
- Conservation de la distinction entre tirs
  recents et pression residuelle.
- Verification de l'heure du rapport.
- Aucun nouveau tir ni recalcul des pertes.
- Aucun etat militaire persistant supplementaire.

**Limites**

- Diagnostic physique interne uniquement.
- Pas encore de connaissance automatique
  par le commandement.
- Pas de score de puissance ennemie.
- Pas de determination de percee.
- Pas d'effet sur les mouvements ou les retraites.
- Rapports bases sur les deploiements courants.
- Aucun raccordement automatique au tick.

**Suite**

Etudier l'effet local de cette pression sur
la capacite a maintenir les secteurs, puis
la possibilite de mouvements ennemis
exploitant les intervalles non couverts.

# COMMIT 1b5aee81cca393ab9855459693111a787986109b #
### COURT CORRECTIF ### 
### C2.4d.9f.1 — Cohérence temporelle des bilans de feu

**Objectif**

Empêcher qu'un déplacement de compagnie après
une phase de suppression réattribue les tirs
historiques à un autre secteur.

**Modifications**

- Suivi de la révision des déploiements tactiques.
- Notification lors des changements de secteur,
  de rôle ou d'état de transit.
- Enregistrement de la révision dans le rapport
  de suppression au moment de sa publication.
- Tests de non-régression et validation Release.

**Limite**

Un bilan est invalidé après changement de
déploiement ; il n'est pas encore conservé
comme photographie historique immuable.

**Résultat**

Build et tests validés. Aucun changement
des mécanismes de tir, pertes ou cohésion

# COMMIT bd9290c547bf835e94e6c0b8a094457e44652363 # 

### C2.4d.9g — Diagnostic de fragilisation du front

**Objectif**

Croiser les evaluations de la capacite
defensive, de la continuite du front, de
la presence ennemie et de la pression
de feu au niveau des secteurs du bataillon.

**Fonctionnalites**

- Reutilisation des diagnostics 9c a 9f.
- Identification des secteurs affaiblis.
- Distinction entre presence hostile,
  tirs menacants et suppression courante.
- Identification des positions affaiblies
  qui subissent egalement des tirs.
- Analyse des positions occupees bordant
  les intervalles non couverts.
- Comptage des appuis affaiblis, sous le feu
  ou soumis a une suppression courante.
- Preservation de la verification temporelle
  introduite en 9f.1.
- Aucun nouvel etat militaire persistant.

**Validation**

- Tests de diagnostic croise.
- Tests des intervalles et des appuis.
- Tests de coherence temporelle.
- Tests de non-mutation des ressources.
- Build Release et suite complete des tests.

**Limites**

- Diagnostic physique interne uniquement.
- Pas encore de transmission au commandement.
- Aucun coefficient artificiel de fragilite.
- Aucune nouvelle regle de retraite ou de percee.
- Pas de declenchement de mouvements.
- Analyses non integrees au tick.
- Les rapports restent dependants de l'etat
  militaire courant et des phases disponibles.

**Suite**

Relier les diagnostics aux informations
effectivement connues du commandement
et aux mecanismes de reaction existants.

# COMMIT 0f8381998334fdfdd35cc2ee4a2088fae9bbae21 # 

### C2.4d.9h — Commandement initial des renforts

**Objectif**

Permettre a un bataillon de selectionner et
d'approuver le mouvement d'une compagnie de
reserve pour renforcer son secteur prioritaire.

**Fonctionnalites**

- Reutilisation des demandes de reaction
  produites par TacticalBattalionReactionState.
- Selection de reserves disponibles.
- Verification des itineraires et geometries.
- Choix deterministe d'une reserve selon la
  distance de deplacement.
- Approbation via TacticalReactionExecutionState.
- Deplacement physique dans les heures suivantes.
- Protection contre la double approbation.
- Aucune consultation des diagnostics omniscients
  de presence ennemie.

**Limites**

- Approbation encore invoquee explicitement,
  sans automatisation dans le tick.
- Seuls les renforts sont pris en charge.
- Les demandes de retraite restent manuelles.
- Pas encore de renseignement partage au QG.
- Pas de changement des regles de combat.
- Les lectures de 9f/9g doivent preceder les
  modifications de deploiement de l'heure.
- Politique de selection des reserves simplifiee.

**Suite**

Integrer progressivement le commandement
aux heures tactiques en s'appuyant sur
les informations propres aux formations,
puis sur un renseignement partage et date.

### CORRECTIFS ET OPTIMISATIONS ###

### C2.4d.9h.1 — Fiabilisation du commandement des renforts

**Objectif**

Corriger deux limites identifiees dans
l'approbation des renforts avant
l'automatisation du commandement.

**Modifications**

- Liaison du commandant a l'orchestrateur
  et a son service de mouvement effectif.
- Suppression de l'injection de services
  de mouvement et de geometrie independants.
- Recherche du plus court itineraire dont
  les secteurs possedent une geometrie.
- Recherche de detours utilisables lorsqu'un
  raccourci comporte un secteur non geometre.
- Conservation du deplacement physique existant.

**Validation**

- Tests d'identite des services.
- Tests de detour geometriquement valide.
- Tests de route inutilisable.
- Non-regression des mouvements et combats.
- Build Release et suite complete.

**Limites**

- Approbation encore explicite.
- Pas encore d'integration au tick.
- Pas de connaissance ennemie partagee au QG.
- Pas d'automatisation des retraites.

**Suite**

C2.4d.9i — Raccordement controle du commandement
aux phases tactiques et definition du moment
de decision.

# COMMIT 2e9a2cb92bd00331184189d3632a951f9c423c5f # 
### C2.4d.9i — Automatisation optionnelle des renforts

**Objectif**

Permettre aux bataillons de faire approuver
automatiquement leurs demandes de renfort,
apres resolution complete d'une heure tactique.

**Fonctionnalites**

- Option d'automatisation desactivee par defaut.
- Utilisation du commandant introduit en 9h.
- Exploitation des demandes Reinforce existantes.
- Selection et approbation de reserves disponibles.
- Publication d'un rapport des decisions.
- Utilisation du service de mouvement de
  l'orchestrateur effectivement execute.
- Execution du mouvement a partir des heures
  suivantes, sans teleportation ni nouveau
  systeme physique.

**Limites**

- Seuls les renforts sont automatises.
- Les retraites restent manuelles.
- La politique de selection est simplifiee.
- Les diagnostics omniscients 9e/9g ne
  sont pas transmis au commandement.
- Pas encore de renseignement consolide au QG.
- Les diagnostics historiques doivent etre
  captures avant toute nouvelle approbation.

**Validation**

- Tests du cycle de renforcement H3-H5.
- Tests d'activation et de desactivation.
- Tests de demandes non prises en charge.
- Tests d'absence de regressions militaires.
- Build Release et suite complete.
# COMMIT ea5fb2c85d685aa45348227d98c7aa7f3310aebb -correctif- #

### C2.4d.9i.1 — Sécurisation du commandement en fin de bataille

**Objectif**

Éviter l'approbation automatique de renforts
lorsqu'un engagement n'a plus d'opposition
capable de combattre, et sécuriser les
échecs de décision après résolution des pertes.

**Modifications**

- Vérification de l'opposition encore capable.
- Réutilisation des critères de fin de bataille.
- Nouveau statut SkippedBattleEnding.
- Aucun ordre émis lorsque la bataille
  ne nécessite plus de renforcement.
- Conservation des bilans militaires publiés.
- Maintien des mouvements et réactions existants.

**Limites**

- La clôture de l'engagement intervient encore
  dans le traitement opérationnel du tick.
- Les cas de rupture provoquée pendant l'heure
  et d'échec réel après pertes nécessitent
  une validation spécifique.
- Les diagnostics 9f/9g doivent toujours être
  lus avant toute approbation modifiant
  les déploiements.

**Suite**

Consolider la transition entre bataille active,
ordres en cours et fin d'engagement, puis
développer un renseignement de bataillon
réellement accessible au commandement.

# COMMIT f058403e47d8ad60f8872e419d24bf51bcb51475 # 

### C2.4d.9j — Renseignement partagé au bataillon

**Objectif**

Permettre au QG d'un bataillon de consulter
les observations ennemies enregistrées par
ses propres compagnies.

**Fonctionnalités**

- Agrégation des rapports de perception existants.
- Conservation de l'identité de l'observateur ami.
- Distinction entre localisation actuelle,
  suspicion actuelle et contact périmé.
- Conservation de l'ancienneté des pistes.
- Durée de rétention configurable.
- Photographies immuables par heure.
- Absence de fusion omnisciente des pistes.
- Aucun nouvel effet sur les combats ou mouvements.

**Limites**

- Partage des observations supposé immédiat.
- Aucun délai ni perte de communication.
- Les pistes d'observateurs différents ne sont
  pas encore corrélées.
- Absence de contact ne signifie pas absence
  d'ennemi.
- Le renseignement reste descriptif.
- Aucune décision automatique ne l'utilise encore.
- Aucun raccordement au tick.

**Suite**

Exploiter les renseignements effectivement
disponibles au QG pour comparer plusieurs
secteurs et préparer des décisions tactiques
informées, sans révéler les positions réelles
des forces ennemies.

**Correctifs Post build et tests**

**Raisons**

- Le snapshot exposait une référence vivante à Battalion.
- Cette référence permettait de remonter indirectement
  aux participants réels de l'engagement.

**Objectif**

Supprimer les références vers les objets
militaires vivants dans les snapshots de
renseignement transmis au QG.

**Modifications**

- Remplacement de la référence Battalion par
  des métadonnées figées.
- Conservation des identifiants et noms amis.
- Maintien des rapports de contacts existants.
- Prévention de la navigation indirecte vers
  Engagement.Participants.
- Ajout de tests vérifiant le contrat des DTO.


**Tests ajoutés**

- BattalionIntelligenceExposesOnlyFriendlyMetadata :
  vérifie que le snapshot expose uniquement les métadonnées amies.
- IntelligenceDtoGraphContainsOnlyValueTypes :
  détecte les références interdites dans les DTO de renseignement.


# COMMIT 2c4afdcaf3964bb5a176eb565ed815cf26c0f328 # 

### C2.4d.9k — Renseignement ennemi par secteur

**Objectif**

Organiser les observations partagees au
niveau du bataillon afin de comparer les
renseignements connus dans plusieurs secteurs.

**Fonctionnalites**

- Repartition des contacts connus par secteur.
- Distinction entre localisations actuelles,
  suspicions actuelles et contacts perimes.
- Conservation des identifiants des observateurs
  et des pistes individuelles.
- Prise en compte du secteur de l'observation
  actuelle plutot que d'une ancienne localisation.
- Conservation des observations situees hors
  du perimetre selectionne.
- Production d'un bilan sectoriel fige.
- Aucune fusion des pistes par identite
  ennemie reelle.
- Aucun calcul de puissance ennemie invente.

**Validation prevue**

- Tests de repartition entre secteurs.
- Tests de fraicheur et d'anciennes localisations.
- Tests des pistes provenant de plusieurs observateurs.
- Tests des contacts hors perimetre.
- Tests de non-mutation du moteur.
- Build Release et suite complete.

**Limites**

- Les compteurs representent des rapports,
  pas des formations ennemies distinctes.
- Absence de contact ne signifie pas
  absence d'ennemi.
- Aucune correlation entre pistes.
- Aucun calcul de menace militaire ponderee.
- Pas encore d'arbitrage automatique des reserves.
- Les secteurs sont fournis par l'appelant.
- Les observations perimees utilisent leur
  dernier secteur memorise.
- Le probleme de deserialisation JSON de
  TacticalPoint reste a traiter.
- Diagnostic toujours hors du tick.

**Suite**

Croiser la connaissance ennemie par secteur
avec la capacite defensive propre du bataillon,
sans utiliser la presence ennemie omnisciente,
pour preparer l'arbitrage entre secteurs.


**Correctifs Post build et tests**

**C2.4d.9k.1 — Cohérence des renseignements sectoriels**

**Raisons**

L'audit a révélé trois rapports incohérents acceptés :
- Localisation actuelle sans niveau d'observation.
- Date de localisation postérieure à l'observation.
- Contact périmé conservant des champs d'observation actuelle.

**Objectifs**

- Empêcher l'utilisation de renseignements malformés.
- Garantir la cohérence temporelle des pistes.
- Préserver la distinction entre observations actuelles
  et renseignements historiques.

**Modifications**

- Validation explicite des niveaux Located et Identified.
- Vérification chronologique de LastLocatedHour.
- Interdiction des champs d'observation actuelle
  dans les contacts Stale.
- Conservation des règles existantes de regroupement.

**Tests ajoutés**

- SectorKnowledgeRejectsLocalizedContactWithNullLevel :
  rejette une localisation sans niveau valide.
- SectorKnowledgeRejectsFutureLocalizationDate :
  rejette une localisation chronologiquement impossible.
- SectorKnowledgeRejectsStaleContactWithCurrentFields :
  vérifie séparément les deux champs interdits
  dans une piste périmée.

# COMMIT a9ccc137e6677dd79230832e9e06308f02f99fc0 # 
  
### C2.4d.9l — Situation tactique connue du bataillon

**Objectif**

Produire une photographie de la situation
tactique d'un bataillon en combinant les
capacites defensives de ses propres secteurs
avec les renseignements ennemis effectivement
recus par ses compagnies.

**Fonctionnalites**

- Reutilisation des evaluations 9c/9d.
- Integration du renseignement sectoriel 9j/9k.
- Association par identifiant de secteur.
- Restitution des effectifs de premiere ligne.
- Conservation de la capacite defensive
  et du statut de tenue des secteurs.
- Distinction des localisations, suspicions
  et renseignements perimes.
- Conservation du nombre de rapports
  provenant de secteurs hors responsabilite.
- Photographie de fin d'heure en lecture seule.
- Verification de la coherence des phases.
- Protection contre une lecture apres
  modification des deploiements.
- Aucun objet militaire vivant dans le rapport.

**Limites**

- Les observations ne representent pas
  necessairement des ennemis distincts.
- Aucun score de menace supplementaire.
- Aucun arbitrage automatique entre secteurs.
- Aucun changement de politique des renforts.
- Le snapshot n'est pas encore capture
  automatiquement avant les approbations.
- La revision des deploiements ne surveille
  pas directement les mutations de cohesion
  ou d'effectifs.
- Les identifiants restent locaux a la bataille.
- Les validations supplementaires des snapshots
  externes et leur serialisation restent a traiter.

**Validation prevue**

- Tests de combinaison des deux sources.
- Tests des secteurs decouverts.
- Tests des renseignements hors perimetre.
- Tests d'isolation des donnees militaires.
- Tests de coherence temporelle.
- Tests de non-mutation.
- Build Release et suite complete.
 
**Correctifs Post build et tests**

**C2.4d.9l.1 — Correction des scénarios de détection**

**Raisons**

Deux tests attendaient des contacts ennemis localisés
sans fournir de signature observable à la cible.

Le moteur de détection fonctionnait correctement :
l'absence de signature empêchait la localisation.

**Objectifs**

- Rendre les scénarios cohérents avec les règles
  existantes de détection tactique.
- Vérifier la jointure entre défense et renseignement
  à partir de véritables observations.

**Modifications**

- Ajout d'une signature Stationary / None à la
  compagnie ennemie dans les deux scénarios.
- Aucun changement des mécanismes de perception,
  de combat ou de commandement.

**Tests corrigés**

- CommandPictureJoinsOwnDefenseWithObservedContacts :
  vérifie le croisement entre défense et contact localisé.
- ContactsOutsideResponsibilityArePreserved :
  vérifie la conservation des contacts signalés
  hors du périmètre de responsabilité.

# COMMIT # 

### C2.4d.9m — Publication horaire de la situation du commandement

**Objectif**

Publier une photographie unique et datee
de la situation tactique du QG apres la
resolution de chaque heure de combat,
avant l'emission des nouveaux ordres.

**Fonctionnalites**

- Enregistrement facultatif des bataillons
  et de leurs secteurs de responsabilite.
- Reutilisation du diagnostic 9l.
- Capture en fin d'heure, apres les pertes,
  la cohesion et les reactions.
- Publication avant l'approbation automatique
  des renforts.
- Conservation des valeurs du rapport publie
  meme apres changement de deploiement.
- Distinction entre captures reussies
  et captures indisponibles.
- Enregistrements identifies par bataillon reel
  en interne, sans exposer ces references.
- Aucun nouvel effet physique sur le combat.
- Aucun calcul supplementaire sans enregistrement.

**Validation prevue**

- Test de publication facultative.
- Test de correspondance avec 9l.
- Test de publication avant approbation.
- Test de conservation des anciens rapports.
- Test de bataillons avec identifiants locaux egaux.
- Tests de validation des enregistrements.
- Test de copie de la configuration.
- Test de non-regression du combat.

**Limites**

- Seule la derniere phase est conservee
  par l'orchestrateur.
- Pas encore d'historique persistant sur disque.
- Le partage de renseignement reste immediat.
- Aucun arbitrage entre secteurs.
- Le commandant automatique n'utilise pas
  encore le snapshot publie.
- La capture reste dependante des donnees
  courantes au moment de la publication.
- Le cout des captures n'est pas encore mesure.
- Les identifiants de bataillon ne sont pas
  globalement uniques.
- La serialisation JSON reste a fiabiliser.

**Suite**

Utiliser la situation horaire publiee pour
preparer une politique explicable d'arbitrage
entre plusieurs secteurs menaces.


**Correctifs Post build et tests**

**C2.4d.9m.1 — Robustesse de la publication après pertes**

**Raisons**

L'audit a reproduit une exception inattendue
pendant la capture du renseignement.

Les pertes et le bilan militaire avaient déjà
été appliqués en H3, mais l'exception interrompait
le tick alors que l'horloge restait en H2.

**Objectifs**

- Empêcher qu'un diagnostic facultatif bloque
  une heure de combat déjà résolue.
- Préserver les pertes et bilans militaires.
- Conserver une trace explicite des erreurs.
- Permettre la poursuite vers l'heure suivante.
- Isoler les échecs entre plusieurs bataillons.

**Modifications**

- Centralisation de l'appel de capture.
- Gestion des exceptions ordinaires inattendues
  dans la publication de chaque bataillon.
- Conservation du type et du message d'erreur
  dans TacticalCommandSituationCaptureFailure.
- Maintien de la publication des autres bataillons.
- Ajout d'un point d'injection interne pour
  reproduire les erreurs de capture en test.
- Aucun changement de la simulation physique.

**Tests ajoutés**

- UnexpectedCommandCaptureFailureDoesNotBlockTick :
  vérifie les pertes, le bilan et la progression
  H3-H4 malgré une NotSupportedException.
- OneUnexpectedFailureDoesNotBlockOtherBattalionPictures :
  vérifie qu'un échec n'empêche pas les autres
  bataillons de publier leurs rapports.

**Limites**

- Le correctif ne rend pas le tick transactionnel.
- Les défaillances fatales restent exclues.
- Une autre phase du moteur peut encore
  interrompre un tick après des mutations.
- La sélection sécurisée du rapport de chaque
  bataillon reste nécessaire avant 9n.

**C2.4d.9m.2 — Accès cloisonné aux situations du commandement**

**Raisons**

La publication horaire regroupe potentiellement
des renseignements de bataillons appartenant
à plusieurs camps.

BattalionId et FriendlyDivisionName ne suffisent
pas à garantir l'identité d'un bataillon.

Une future politique de commandement ne doit
pas recevoir directement tous les snapshots
de la bataille.

**Objectifs**

- Identifier chaque enregistrement par une
  clé unique propre à son orchestrateur.
- Restreindre la lecture au bataillon concerné.
- Refuser les publications anciennes.
- Interdire l'utilisation de rapports après
  la clôture de l'engagement.
- Différer les décisions si la capture a échoué.

**Modifications**

- Introduction d'une clé opaque d'enregistrement.
- Association privée des snapshots et des échecs
  à leurs clés respectives.
- Ajout de ReadCommandSituation().
- Vérification de l'appartenance de la clé,
  de l'heure et de l'activité de la bataille.
- Maintien de LastCommandSituationPhase pour
  le diagnostic interne.
- Conservation du comportement de 9m.1
  face aux exceptions de capture.
- Aucun changement du combat ou des mouvements.

**Tests ajoutés**

- ScopedCommandReadSeparatesEqualLocalBattalionIds :
  distingue deux bataillons aux identifiants égaux.
- ScopedCommandReadRejectsForeignRegistration :
  refuse une clé étrangère ou inconnue.
- ScopedCommandReadRequiresCurrentHourAndActiveBattle :
  refuse les heures périmées et batailles terminées.
- ScopedCommandReadDefersOnCaptureFailure :
  distingue un échec de capture d'un rapport valide.
- ScopedCommandReadSurvivesAutomaticApproval :
  conserve l'accès au rapport après mise en transit.

**Limites**

- Les clés sont valables seulement en mémoire.
- La phase globale reste accessible au code
  interne privilégié du moteur.
- Le commandement automatique n'utilise pas
  encore les rapports.
- Les autres risques de transaction du tick
  restent à traiter séparément.

# COMMIT # 

### C2.4d.9n — Premier arbitrage tactique entre secteurs

**Objectif**

Introduire une première politique de commandement
capable de recommander un secteur à renforcer à
partir d'une situation tactique publiée et connue
du bataillon, sans produire d'ordre militaire.

**Fonctionnalités**

- Lecteur de renseignement lié à une clé
  d'enregistrement propre au bataillon.
- Lecture de la situation à une heure précise.
- Comparaison des secteurs affaiblis.
- Prise en compte de la gravité défensive,
  du niveau de renseignement et de la mission.
- Sélection fondée sur une domination partielle,
  sans score arbitraire.
- Recommandation uniquement si un secteur se
  distingue et possède un contact actuel.
- Décision différée si les informations sont
  absentes, insuffisantes ou contradictoires.
- Conservation des compteurs comme nombres de
  rapports, sans estimation des effectifs ennemis.
- Résultats explicables et déterministes.
- Aucun ordre de mouvement ou de renforcement.

**Validation prévue**

- Test d'un secteur clairement dominant.
- Test de priorité de mission.
- Test de non-assimilation des rapports aux ennemis.
- Test d'informations contradictoires.
- Test de renseignement uniquement historique.
- Test de secteurs défensivement capables.
- Test de publication absente ou échouée.
- Test de données sectorielles malformées.
- Test de non-mutation du combat.

**Limites**

- Doctrine d'arbitrage expérimentale.
- Aucun calcul de puissance ennemie réelle.
- Aucun coût ou délai de déplacement évalué.
- Aucun partage retardé des renseignements.
- Le commandement peut différer fréquemment.
- Aucune comparaison des itinéraires de renfort.
- Aucun ordre n'est encore exécuté.
- La clé reste un mécanisme interne en mémoire.
- L'origine des snapshots injectés n'est pas
  prouvée par les seules métadonnées.
- La sérialisation JSON n'est pas encore fiabilisée.

**Suite**

Comparer les recommandations à des situations
tactiques réelles, puis préparer leur traduction
en demandes de renforcement sans modifier
immédiatement les mouvements existants.


**Correctifs Post build et tests**

**C2.4d.9n.1 — Validation et figement des situations publiées**

**Raisons**

L'audit a montré qu'une capture injectée pouvait
produire une recommandation avec un secteur hors
responsabilité ou un état défensif incohérent.

Une collection mutable permettait également de
modifier la décision après publication, pour
une même heure tactique.

**Objectifs**

- Garantir la cohérence structurelle des rapports.
- Interdire les secteurs hors responsabilité.
- Vérifier la compatibilité entre statut défensif
  et présence réelle des forces amies déclarées.
- Figer les données avant leur transmission au QG.
- Différer les décisions fondées sur un rapport invalide.

**Modifications**

- Validation des secteurs à la publication.
- Contrôle du périmètre et de son ordre.
- Contrôle des effectifs, statuts et compteurs.
- Vérification de l'heure et de la révision.
- Copie des lignes sectorielles et de la collection.
- Transformation des captures invalides en échecs
  explicites, sans produire de recommandation.
- Conservation de la politique consultative 9n.

**Tests ajoutés**

- PublicationRejectsSectorOutsideRegisteredFront :
  refuse un secteur étranger au périmètre.
- PublicationRejectsAtRiskWithoutFrontLine :
  refuse un statut défensif incohérent.
- PublicationRejectsMissingAndDuplicatedSectors :
  contrôle l'exhaustivité et l'unicité des secteurs.
- PublishedSituationIsIndependentOfInjectedMutableArray :
  garantit la stabilité d'une publication.

**Limites**

- Les métadonnées ne prouvent pas l'origine
  d'une capture artificiellement injectée.
- Le chemin normal de perception reste la
  source attendue pour les futures décisions réelles.
- Aucun ordre n'est encore généré.
- La faisabilité d'un renfort n'est pas vérifiée
  par la politique consultative.


**Complément après première validation**

**Raisons**

Le premier build de 9n.1 réussissait, mais les quatre
tests de validation échouaient : le validateur était
défini sans être appelé par le chemin de publication.

L'audit a également relevé deux incompatibilités
avec le calcul des statuts défensifs de 9c.

**Objectifs**

- Rendre la validation effective avant publication.
- Publier uniquement le snapshot figé.
- Respecter les seuils du profil défensif.
- Éviter les rejets de situations militaires valides.

**Modifications**

- Raccordement de ValidateAndFreezeCommandSituation()
  dans PublishCommandSituations().
- Publication de la copie retournée par le validateur.
- Alignement des statuts sur RiskThreshold et
  HoldThreshold.
- Acceptation de AtRisk avec readiness nulle
  lorsque RiskThreshold vaut zéro.
- Rejet d'une readiness positive sans personnel
  disponible.
- Actualisation du test 9n des comptes négatifs
  vers DeferredCaptureFailure.

**Tests ajoutés**

- PublicationRejectsPositiveReadinessWithNoPersonnel :
  rejette une capacité positive sans effectif disponible.
- PublicationAcceptsAtRiskWithZeroReadinessAtZeroThreshold :
  conserve un cas limite autorisé par le profil défensif.

# COMMIT # 

### Lot qualité 1 — Retrait du code remplacé

**Objectif**

Retirer les mécanismes tactiques remplacés qui
n'avaient plus aucun appelant hors de leurs propres
tests, sans changer aucune règle ni aucun résultat
du combat horaire.

**Code retiré**

- Estimation d'impacts « disque gaussien » :
  `TacticalHitProbabilityEvaluator`, `TacticalHitEstimate`,
  `TacticalProtectedHitEvaluator`, ainsi que
  `EstimateLastPhase` et `EstimateProtectedLastPhase`.
  Remplacée par `TacticalPersonnelContactResolver`.
- Résolution d'impacts par salve :
  `TacticalImpactResolver.Resolve`, `TacticalImpactEvent`,
  `TacticalImpactPhaseResult`, `ResolveLastPhase`,
  `LastImpactPhase` et sa garde. Remplacée par
  `ResolvePersonnelLastPhase`.
- Première perception visuelle :
  `TacticalPerceptionSystem` et `TacticalObservationProfile`.
  Remplacée par `TacticalDetectionSystem`.
- Relais de renseignement à délais horaires fixes :
  `TacticalIntelligenceRelay`, `TacticalRelayedContactReport`
  et `TacticalCommunicationDelays`. Remplacé par
  `TacticalNetworkIntelligenceRelay`, avec un délai
  propre à chaque liaison.

**Architecture**

- `TacticalImpactResolver` ne contient plus que les
  tirages partagés `SampleBinomial` et `NextUniform`,
  avant leur déplacement prévu au lot 2.
- `TacticalDirectFireSystem` n'enchaîne plus que les
  phases réellement utilisées par l'orchestrateur :
  tir, contacts, effets, pertes, suppression.
- Les composants sans appelant mais à intégrer
  (emprise, pertes d'équipement, remplacements,
  formatage des rapports) sont conservés.

**Tests — intérêt**

Tests supprimés : ils ne vérifiaient que les
formules retirées, ou un invariant déjà couvert
par les suites de détection, de tir, de contacts
et de communication.

Tests migrés :
- `TacticalDefensiveStateTests` : couverture
  exigeant l'élément de terrain, refus d'une autre
  bataille et des entrées invalides.
- `MultipleSectorCoverage_DoesNotMultiplyProtection` :
  la protection ne s'applique qu'une fois lorsque
  l'emprise couvre plusieurs secteurs.
- `ReportedPositionError_ReducesContactProbability` :
  le tir vise le point connu du tireur, pas la
  position réelle.
- Six tests de `TacticalPerceptionTests` et un de
  `TacticalKnowledgeTests`, désormais alimentés par
  `TacticalDetectionSystem` : portée et cible sans
  position, perte et reprise de contact, paix, absence
  de partage, refus du temps rétrograde et d'une autre
  bataille, observation répétée.
- `RepublishingRequiresNewerObservation` et
  `TwoCompaniesReportingSameEnemy_KeepSeparateTracks` :
  pas de renvoi sans observation plus récente,
  pas de fusion de pistes d'observateurs distincts.

Tests ajoutés (`TacticalBinomialSamplingTests`) :
- bornes, probabilités nulle et certaine, même graine ;
- moyenne statistique dans chacune des trois branches
  du tirage (normale, écarts géométriques, Poisson),
  et dans l'inversion pour p > 0,5, avec contrôle que
  les paramètres atteignent bien la branche annoncée.

**Limites**

- Le test de connaissance migré attend désormais une
  incertitude de 50 m : la détection arrondit la
  position à sa cellule de localisation.
- Les tirages restent dans `TacticalImpactResolver`
  jusqu'au lot 2.

### Champ de bataille, étape 1 — Grille provinciale et constructeur tactique

**Objectif**

Générer de façon déterministe la grille hexagonale
d'une province et en tirer un `TacticalBattlefield`
avec sa géométrie, utilisable par le moteur actuel,
sans modifier le combat ni le raccorder aux
engagements (étape 1 de
`CONCEPTION_CHAMP_DE_BATAILLE.md`).

**Fonctionnalités**

- Grille de 125 × 144 cases hexagonales de 200 m,
  pointe en haut (environ 18 000 cases, 25 km de
  côté), régénérée à l'identique depuis la graine du
  monde et l'identifiant de la province.
- Relief : somme d'octaves de bruit, ramenée à
  l'amplitude du type de province (30 m en plaine,
  150 m en collines, 800 m en montagne, 10 m en
  marais).
- Collines, montagne et marais : seuils sur le relief
  lui-même ; les marais n'occupent que les cases les
  plus basses. Bois : seuil sur un second champ de
  bruit, hors marais.
- Frontières : chaque voisine reçoit un arc du bord
  du cadre selon son relèvement. Routes et rivières
  y passent en des points tirés de la graine de la
  frontière, identiques des deux côtés.
- Rivières : bords de cases infranchissables, sauf
  aux ponts posés là où une route les franchit.
- Localités : villages, bourgs et villes en nombre et
  en taille fixés par le type de province, reliés par
  un réseau de routes.
- Grands secteurs : pavage exact en hexagones de
  37 cases (environ 1,4 km), partiels au bord.
- Champ de bataille : les grands secteurs demandés et
  leurs voisins. Une case devient un `BattleSector`,
  deux cases voisines une liaison de 200 m, sauf à
  travers une rivière sans pont.

**Architecture**

- `World/Terrain/` : descripteur, grille en tableaux
  parallèles (environ 8 octets par case), générateur
  pur, tracés (`ProvinceBorderLayout`, `RiverTracer`,
  `LocalityPlacer`, `RoadNetworkBuilder`) et
  `GrandSectorPartition`. Aucune dépendance vers le
  code tactique : `TerrainCellFeature` est traduit en
  `SectorFeature` par le constructeur.
- `Core/DeterministicRandom` : SplitMix64 et hachage
  enchaîné (graine, puis chaque coordonnée).
  `TacticalImpactResolver.NextUniform` y délègue,
  avec une suite identique.
- Rivières tracées par un A* sur le graphe des coins
  des cases, routes par un A* sur les cases. Les
  égalités sont départagées par indice.
- `TacticalBattlefieldBuilder` construit le champ de
  bataille. `ProvinceBattlefieldLayout.DefineGeometry`
  pose la géométrie une fois la bataille créée, car
  `TacticalGeometryMap` exige une bataille active.
- `TacticalBattlefield` n'est pas modifié : la
  construction de 2 000 cases reste sous le seuil
  qui aurait justifié un index de liaisons.
- Benchmark `terrain` dans `WoF.Benchmarks`.

**Tests — intérêt**

- `DeterministicRandomTests` : suite SplitMix64 de
  référence, même suite pour le combat, hachage sans
  état sensible à l'ordre des arguments.
- `HexCoordTests` : voisinage, directions et 200 m
  entre deux centres.
- `ProvinceTerrainGeneratorTests` : déterminisme et
  rôle de la graine ; géométrie et symétrie de la
  grille, des rivières et des ponts ; proportions et
  amplitude par type de province ; marais dans les
  seules zones basses ; collines et montagne par
  seuil de relief ; localités conformes au profil ;
  coïncidence des points de passage entre deux
  provinces voisines.
- `GrandSectorPartitionTests` : chaque case dans un
  seul grand secteur, hexagones de 37 cases,
  voisinage symétrique, résumé fidèle aux cases,
  secteurs de bord.
- `TacticalBattlefieldBuilderTests` : périmètre,
  traduction du terrain, aucune liaison à travers une
  rivière sans pont, compagnies placées et mesurées
  dans deux cases voisines.

**Limites**

- Relief discontinu d'une province à l'autre :
  chaque province a son propre bruit.
- Deux arcs de frontière qui se font face peuvent
  avoir des longueurs différentes : les points de
  passage coïncident en position relative, pas en
  mètres.
- Une localité sans site disponible n'est pas placée,
  sans signalement.
- `Connect` reste quadratique : la province entière
  attend l'étape 2.

**Correctifs Post build et tests**

**Raisons**

La relecture avant livraison a relevé trois défauts :
- un profil incohérent était appliqué faux sans
  erreur, par exemple 40 % de marais pour 60 %
  demandés, ou des altitudes NaN qui n'échouaient
  que plus tard, dans `TacticalPoint` ;
- `GetCellCenter` donnait l'altitude flottante de la
  grille, alors que le moteur utilise l'altitude
  entière du secteur : une compagnie replacée au
  centre de son secteur changeait d'altitude sans
  bouger ;
- `DefineGeometry` pouvait laisser la carte à moitié
  remplie après un refus.

**Objectifs**

- Refuser un profil invalide avant toute génération.
- Une seule altitude pour le centre d'un secteur.
- Aucune écriture dans la carte si un contrôle
  échoue.

**Modifications**

- `TerrainGenerationProfile.Validate`, appelée par
  `ProvinceTerrainGenerator.Generate` : terrain de
  base Plains ou Desert, altitude de base finie,
  amplitude positive, fractions dans [0, 1] et
  cumuls d'au plus 1, localités d'au moins une case.
- `GetCellCenter` utilise `BattleSector.ElevationMeters`.
- `DefineGeometry` vérifie la bataille et toutes les
  cases avant la première écriture.

**Tests ajoutés**

- Generate_RejectsInvalidProfiles (10 cas) : chaque
  incohérence de profil est refusée.
- DefaultProfiles_AreValid : la validation n'écarte
  aucun profil par défaut.
- CellCenter_UsesTheSectorElevationLikeTheEngine :
  même altitude avant et après un replacement par
  le moteur.
- DefineGeometry_ChecksEveryCellBeforeWriting : refus
  sans aucune écriture dans la carte.

### Champ de bataille, étape 2a — Voisinage indexé, relief dans la vue, positions au sol

**Objectif**

Parties A, B et D de l'étape 2 de
`CONCEPTION_CHAMP_DE_BATAILLE.md` : un voisinage
indexé qui permet une province entière, une ligne
de vue qui lit la grille, et des positions continues
au sol. L'emprise dans la détection et le tir
(partie C) et le contrôle des secteurs (partie E)
forment l'étape 2b. Rien n'est raccordé aux
engagements ni à `SimulationEngine.Tick()`.

**Fonctionnalités**

- Province entière : 18 000 secteurs et 53 375
  liaisons se construisent en quelques dizaines de
  millisecondes ; un itinéraire la traverse d'un bord
  à l'autre.
- Altitude du sol en tout point : interpolation
  linéaire dans le triangle de trois centres voisins.
  Exacte aux centres, continue, exacte sur un plan
  incliné.
- Sur une grille, toute position est au sol :
  placement, pas d'un mouvement, centre d'un secteur,
  arrivée, annulation. Une altitude qui s'écarte du
  sol de plus de 1e-6 m est refusée. Sans grille, un
  secteur garde son altitude déclarée.
- Ligne de vue : en plus des obstacles tracés, le sol
  et le couvert des cases traversées (bois 15 m,
  bâtiments 8 m), échantillonnés tous les 25 m au
  plus. Le couvert des cases de l'observateur et de la
  cible est ignoré : il relève de leur dissimulation.
  Le masque le plus proche de l'observateur l'emporte ;
  à égalité, l'obstacle tracé. Nouveau statut
  `BlockedByTerrain`.
- Mouvements : point d'arrivée facultatif dans l'ordre
  (centre de la destination par défaut) ; la compagnie
  change de secteur aux points de passage. Un
  mouvement annulé ne ramène plus la compagnie au
  centre : elle reste où elle est si elle se trouve
  dans le dernier secteur atteint, sinon elle recule
  jusqu'à son bord.

**Architecture**

- `TacticalBattlefield` tient la liste des liaisons de
  chaque secteur, dans leur ordre de création.
  `GetNeighbors`, `AreConnected`, `GetConnections` et
  `TryGetConnection` la lisent ; la liste plate
  `Connections` reste pour les parcours globaux. Le
  refus d'un doublon ne parcourt plus toutes les
  liaisons.
- Lecteurs passés à l'index, dans le même ordre de
  visite qu'avant : itinéraires (voisins triés par
  identifiant pour départager les égalités),
  candidats au contact (secteurs occupés seulement,
  triés par identifiant), index de présence (creux),
  exposition et continuité des fronts de bataillon.
- `HexCoord.FromMeters`, `ProvinceHexGrid.TryGetCellAt`
  et `TryGetGroundElevation` : du point à la case et à
  l'altitude.
- `TacticalTerrainSurface` (interne) : la grille et les
  hauteurs de couvert. `ProvinceBattlefieldLayout.
  DefineGeometry` la rattache à `TacticalGeometryMap`,
  une seule fois, avant tout placement.
- `TacticalGeometryMap` : `GetGroundPoint`,
  `GetSectorCenterPoint`, `GetRetreatPoint`, et
  `RelocateCompany` avec un point explicite.
  `TacticalSectorMovementOrder` porte son
  `DestinationPoint`.
- Le centre d'une case suit désormais l'altitude de la
  grille, et non plus l'altitude entière du secteur
  retenue par le correctif de l'étape 1 : le moteur et
  la disposition lisent la même altitude du sol.
- Benchmark `terrain` : province entière, itinéraire,
  lecture de l'altitude, ligne de vue sur le relief.

**Tests — intérêt**

- `ProvinceHexGridGroundTests` : case qui contient un
  point, de part et d'autre de chaque bord ; altitude
  exacte aux centres, exacte sur un plan, sans marche
  le long d'un segment, et au bord du cadre.
- `TacticalTerrainSightTests` : une montagne masque la
  vue dans les deux sens ; plaine et pente régulière
  restent dégagées ; bois masquants sauf dans les
  cases extrêmes ; bâtiments plus bas que les bois ;
  masque le plus proche ; la détection lit le relief.
- `TacticalTerrainGeometryTests` : positions au sol,
  refus d'une altitude fausse sans écriture, contrôle
  de la destination, point de recul, champ de bataille
  construit à la main inchangé, rattachement unique
  du terrain.
- `TacticalBattlefieldIndexTests` : voisins et
  liaisons identiques au parcours de la liste plate ;
  candidats au contact dans l'ordre de l'ancien
  algorithme, reproduit dans le test ; province
  entière construite et traversée par le plus court
  chemin, comparé à un parcours en largeur de la
  grille.
- `TacticalGridMovementTests` : renfort sur un relief
  irrégulier, au sol à chaque pas, jusqu'à son point
  d'arrivée ; départ décalé qui suit le sol, pas la
  ligne droite.
- `TacticalReactionExecutionTests` : annulation au
  bord du dernier secteur atteint ; point d'arrivée
  atteint, point hors destination refusé.
- `TacticalBattlefieldBuilderTests` : le test de
  l'étape 1 sur l'altitude du centre devient
  `CellCenter_UsesTheGroundElevationLikeTheEngine`
  (altitude de la grille, même point pour la
  disposition et le moteur) ; le placement décalé
  d'une compagnie se fait au sol.
- Chaque fonction a été retirée une fois dans la copie
  de travail (relief, cases extrêmes, interpolation,
  recul, ordre des liaisons, projection au sol) : au
  moins un test échoue à chaque fois.

**Limites**

- Les points de contact prédits du combat mobile
  gardent une altitude interpolée en ligne droite ;
  seule leur distance horizontale est utilisée. Les
  positions appliquées sont au sol.
- Une case boisée masque sur tout son hexagone jusqu'à
  15 m. Un sommet étroit peut être manqué de quelques
  mètres entre deux échantillons de 25 m.
- L'emprise n'entre pas encore dans la détection ni
  dans le tir ; le contrôle des secteurs reste à
  l'échelle de la province : étape 2b.

### Champ de bataille, étape 2b — Paires à portée, mesure vers le front

**Objectif**

Parties 1 à 3 de la préparation de 2b, selon les
choix du 22 novembre consignés dans
`CONCEPTION_CHAMP_DE_BATAILLE.md` : choisir les
paires au contact selon la portée de détection, et
mesurer la détection et le tir vers le front de la
cible (option b). La couverture exacte des cases et
le contrôle des grands secteurs forment l'étape 2c.
Rien n'est raccordé aux engagements ni à
`SimulationEngine.Tick()`.

**Fonctionnalités**

- Paires à portée : deux compagnies ennemies de
  secteurs distincts et non reliés sont candidates si
  leurs centres sont à moins de max(2,5 × portée
  visuelle, portée acoustique) plus la moitié de
  chaque front. Le facteur 2,5 est celui d'une
  compagnie qui tire. Sur la grille, la détection
  n'est plus limitée aux cases voisines.
- Ces paires viennent après celles d'un même secteur
  et des secteurs reliés, avant les contacts mobiles :
  les pistes existantes gardent leur numéro, donc la
  cible retenue au tir.
- Détection : centre, puis extrémité gauche, puis
  extrémité droite. Le premier point vu donne la
  position signalée (arrondie) et le secteur : la
  case vue sur la grille, le secteur principal pour
  le centre. Une extrémité hors du cadre est ignorée.
- Audition : distance au point le plus proche, y
  compris un centre confondu avec l'observateur.
- Tir : autorisé si l'un des trois points passe la
  portée, l'arc et la vue ; sinon, refus du centre.
  Le tir vise le point signalé : visé à une
  extrémité, il touche environ deux fois moins.

**Architecture**

- `TacticalContactDetector` : passage 3
  `WithinDetectionRange`, actif quand une géométrie
  et une portée sont fournies. Filtres du moins cher
  au plus cher, puis tri par secteur et par ordre de
  déploiement. L'ancienne signature reste
  topologique.
- `TacticalCompanySpatialIndex.VisitNearbyPairs` :
  chaque paire proche une seule fois, par
  demi-voisinage, sur un instantané trié des
  cellules ; ordre de visite déterministe.
- `TacticalDetectionProfile.MaxDetectionRangeMeters`
  et `TacticalDetectionSystem.FiringVisualRangeFactor`.
- `TacticalGeometryMap` : `GetFrontPoints` (centre et
  extrémités au sol, par `TacticalCompanyFootprint`),
  `FindSectorAt` (secteur d'un point vu),
  `RelativeBearingDegrees`. `TacticalTerrainSurface`
  connaît le secteur de chaque case.
- `TacticalSightEvaluator.EvaluatePoints` : vue d'un
  point à un autre ; `Evaluate` s'y ramène.
- `TacticalDetectionSystem` : entrée de détection en
  classe (les trois points ne sont plus copiés à
  chaque paire), sortie anticipée quand même
  l'extrémité la plus proche est hors de portée.
- Benchmark `terrain` : front dense de 960
  compagnies, paires topologiques, à portée et à
  portée visuelle simple, passe de détection.

**Tests — intérêt**

- `TacticalRangeContactTests` : paires de cases non
  voisines après les passages existants, dans le même
  ordre d'une construction à l'autre et quand les
  déploiements sont inversés ; front qui entre dans la
  portée ; compagnie qui tire vue à 2,5 fois la
  portée ; réserve écartée ; champ construit à la
  main ; refus d'une géométrie étrangère ; index
  comparé à une recherche exhaustive pour quatre
  tailles de cellule.
- `TacticalFrontMeasurementTests` : front de trois
  cases vu par trois observateurs à travers trois
  ouvertures, chacun dans la case vue ; extrémité vue
  quand le centre est hors de portée ; audition au
  point le plus proche ; extrémités au sol, hors du
  cadre ignorées ; secteur d'un point sans grille ;
  tir vers une extrémité visible ou à portée, refus
  du centre, compagnies au même point ; probabilité
  de contact réduite de moitié et protection comptée
  une fois.
- `TacticalDetectionTests` : le cas des centres
  confondus localise désormais la cible par ses
  extrémités ; le raccourci sans obstacle reste
  comparé à l'évaluateur complet.
- Chaque règle nouvelle a été cassée une fois dans la
  copie de travail : au moins un test échoue, sauf
  deux mutations équivalentes (point à 0 m déjà
  refusé par la vue, marge d'arrondi).

**Limites**

- Rayon de sélection unique : sur le front dense
  immobile, 14 % seulement des paires retenues sont à
  portée visuelle simple. Un rayon propre à chaque
  paire (option c) reste à décider.
- Une compagnie vue par une extrémité est signalée
  dans la case de cette extrémité.
- L'index des paires est reconstruit à chaque passe.
- `TacticalContactEvaluator` reste topologique.

# COMMIT 50ff39398a0a724d3faf69e47b0c9c2c8272f7f4 # 
### Champ de bataille, étape 2c.1 — Mesurer la longueur du front dans chaque case

**Objectif**

Une compagnie peut étendre son front sur plusieurs hexagones. Pour savoir
quelles cases elle couvre, il faut mesurer la longueur du front à l’intérieur
de chacune. La règle retenue est un minimum de 20 m par case, seuil inclus.
Ainsi, un front qui traverse trois cases sur 19 m, 200 m et 20 m couvre les
deux dernières. La première est seulement effleurée.

Cette itération fournit le calcul géométrique. L’étape 2c.2 utilisera son
résultat pour associer les compagnies aux cases dans `TacticalSectorPresenceIndex`.

**Modifications et rôle de chaque élément**

Fichier moteur ajouté : `src/WoF.Simulation/World/Terrain/HexFrontCoverage.cs`.

- `CoveredCell` représente un résultat individuel. `CellIndex` indique la
  case de la grille provinciale et `LengthMeters` la longueur de front
  mesurée dans cette case. Conserver la longueur permet de vérifier pourquoi
  une case figure dans le résultat.
- `HexFrontCoverage.Measure` reçoit la grille et les deux extrémités du
  front, en mètres. Il ordonne d’abord les extrémités pour que le même
  segment, saisi dans l’autre sens, suive exactement les mêmes calculs.
  Il recherche ensuite les rangées que le front peut atteindre puis, pour
  chacune, les colonnes à examiner. Un front local ne demande donc pas de
  parcourir toutes les cases de la province.
- `LowerBound` et `UpperBound` arrondissent cette zone de recherche vers
  l’extérieur et la limitent aux indices de la grille. Ce premier passage
  peut retenir une case voisine en trop. C’est volontaire : il faut pouvoir
  examiner une case même si seule une petite portion du front y pénètre.
- `LengthInCell` calcule la longueur effective dans une case candidate.
  Chacun des six côtés de l’hexagone peut avancer le point d’entrée ou
  reculer le point de sortie du segment. La distance entre les deux donne
  la longueur intérieure. Un contact limité à un sommet donne 0 m.
  Si le front longe une arête commune, la portion revient à la case de plus
  petit indice. Sur le bord extérieur de la province, elle revient à la
  seule case existante. Cette règle évite de compter deux fois les mêmes
  mètres de front.
- `MinimumFrontCoverageMeters` porte le seuil de 20 m. `Measure` l’applique
  à la longueur de chaque case et renvoie les cases retenues par indice
  provincial croissant.

**Tests ajoutés et raison d’être**

Fichier ajouté : `tests/WoF.Simulation.Tests/World/Terrain/HexFrontCoverageTests.cs`.
Six méthodes produisent neuf cas xUnit.

| Test | Ce qu’il vérifie | Pourquoi il existe |
| --- | --- | --- |
| `HorizontalFront_FiltersEachCellSeparately` | Sur une même rangée, 19 m sont exclus, 200 m et 20 m sont retenus. En raccourcissant le front de 1 cm, la dernière case sort du résultat. | Détecter un seuil appliqué à la longueur totale du front ou une comparaison stricte qui exclurait exactement 20 m. |
| `ObliqueFront_IncludesIntermediateCellsInEitherDirection` | Un front en diagonale traverse trois cases sur 100, 200 et 100 m. Inverser les extrémités redonne les mêmes indices, dans le même ordre, avec les mêmes longueurs. | Détecter l’oubli d’une case intermédiaire, une erreur liée au décalage des rangées ou un résultat dépendant du sens du parcours. |
| `SharedEdge_IsCountedOnce_AndAnOffsetChangesSide` — 3 cas | Pour chacune des trois orientations d’arête, 60 m exactement sur le bord reviennent au plus petit indice. Un décalage d’un micromètre de chaque côté attribue ensuite les 60 m à la case correspondante. | Détecter un double comptage sur l’arête ou une tolérance trop large qui donnerait encore la priorité au petit indice après que le front a quitté le bord. |
| `ObliqueEntry_AppliesTheThreshold` — 2 cas | Après une entrée oblique dans la case voisine, une pénétration de 20 m la rend couverte et une pénétration de 19,99 m l’exclut. | Reproduire l’erreur d’arrondi découverte au premier passage et vérifier que son correctif préserve la distinction entre les deux longueurs. |
| `OuterEdge_AndFrontWithBothEndsOutside` | Une arête extérieure de 60 m appartient à sa seule case. Un segment dont les deux extrémités sont hors de la province peut la traverser et couvrir toutes les cases de la rangée. | Détecter la perte des fronts situés en bord de carte ou un rejet prématuré fondé uniquement sur la position des extrémités. |
| `Vertex_Graze_DegenerateAndOutsideFronts` | Un sommet touché, une pointe effleurée, un segment réduit à un point et un segment entièrement extérieur donnent un résultat vide. Un segment oblique de 20 m entièrement dans une case la couvre. | Vérifier dans les deux sens la décision géométrique : une simple intersection peut être insuffisante, et un front entièrement contenu peut suffire sans franchir aucune arête. |

**Correctifs Post build et tests**

Au premier passage ciblé, `ObliqueEntry_AppliesTheThreshold` échouait pour
la pénétration de 20 m. Le calcul de l’intersection oblique donnait une
longueur très légèrement inférieure au seuil en arithmétique `double`.
La case voisine disparaissait alors du résultat.

Le correctif se trouve à la fin de `LengthInCell`. Lorsqu’une longueur
diffère de 20 m de quelques unités d’arrondi à l’échelle des coordonnées
de la case, la méthode la ramène à 20 m avant le filtrage. Les deux cas du
test oblique protègent ensemble ce correctif : le premier exige que la
case soit retenue à 20 m, le second exige qu’elle soit exclue à 19,99 m.

# COMMIT 767deb70d745b60e10f5f588c46056542bc012bc # 
### Champ de bataille, étape 2c.2 — Retrouver les compagnies qui couvrent chaque case

**Objectif**

L’étape 2c.1 mesure la longueur d’un front dans les hexagones. L’étape 2c.2
utilise cette mesure pour répondre, secteur par secteur, à la question
« Quelles compagnies couvrent cette case ? ». Une compagnie peut figurer
dans plusieurs secteurs avec un seul déploiement et une seule affectation
principale.

**Modifications et rôle de chaque élément**

- Dans `TacticalTerrainSurface`, `HasSectorMap` indique si la surface dispose
  de la correspondance entre les cases provinciales et les secteurs de la
  bataille. `TryGetSectorByCell` retrouve le secteur à partir de l’indice
  fourni par 2c.1. Cela permet de traiter un champ de bataille qui ne couvre
  qu’une partie de la province.
- Dans `TacticalSectorPresenceIndex`, le constructeur transmet les deux
  extrémités du front à `HexFrontCoverage.Measure`. Pour chaque case
  retenue et présente dans la bataille, il inscrit dans `GetCovering`
  une référence au déploiement existant. Le seuil de 20 m s’applique
  également à la case principale. Une compagnie peut donc y être
  affectée et y couvrir moins de 20 m.
- `GetAssigned` conserve l’affectation décidée au déploiement. Les champs
  construits à la main utilisent toujours les enveloppes circulaires et
  les liaisons entre secteurs. À ce stade, l’index décrit une présence
  géométrique. La prise de contrôle d’une case relève de 2c.3.

**Tests ajoutés et raison d’être**

| Test | Ce qu’il vérifie | Pourquoi il existe |
| --- | --- | --- |
| `WideFront_ReferencesOneDeploymentInThreeCells` | Un front de 300 m couvre trois cases. Chacune renvoie exactement le même déploiement et seule la case centrale le renvoie comme affecté. | Détecter une double inscription dans la case principale, une affectation supplémentaire ou la création d’une copie de la compagnie. |
| `MoveOneMeter_ChangesNeighborCoverageAfterRebuild` | Un déplacement d’un mètre rend l’ancien index périmé. Après reconstruction, la voisine est entre à 20 m et la voisine ouest reste exclue à 18 m. | Vérifier que la mesure de 2c.1 décide réellement de la présence et que la position précédente ne continue pas d’alimenter l’index. |
| `ShortFront_KeepsAssignmentWithoutCoveringItsCell` | Avec un front de 15 m, la compagnie reste affectée à son secteur principal. La liste de couverture est vide et son compteur vaut zéro. | Détecter l’ancien ajout automatique du secteur principal, qui contournerait le seuil de 20 m. |
| `LongFront_StopsAtTheLimitOfAPartialBattlefield` | Sur un champ partiel, le front atteint une case située deux colonnes plus loin. La rangée se poursuit dans la province au-delà des secteurs construits. | Détecter un parcours limité aux voisins directs ou un accès invalide à une case provinciale absente de la bataille. |

# COMMIT d2db71ff6f88ae0908992df5f49d9b1c5ff18b85 # 
### Champ de bataille, étape 2c.3 — Contrôle des petits secteurs par occupation

**Objectif**

À chaque appel explicite, attribuer une case de la grille provinciale au pays
qui peut la prendre et garder la trace du dernier détenteur. Les compagnies
agissent par leur front réel. La province conserve son propre contrôleur.

**Modifications et rôle de chaque élément**

- Dans `CompanyDeployment.cs`, `IsRouted` et `SetRouted` portent la déroute
  et le ralliement du déploiement dans cette bataille. La déroute sur place
  conserve la présence physique de la compagnie. Le transit retire cette
  présence pour le calcul d’occupation. Le scénario pilote la déroute.
- Dans `TacticalSectorPresenceIndex.cs`, `GetCoveredSectors` énumère par
  identifiant les secteurs effectivement couverts. La passe reprend ainsi
  la mesure du front de 2c.2 et visite seulement les secteurs couverts.
- Dans `TacticalSectorOccupationControl.cs`, le constructeur mémorise le
  contrôleur initial de la province représentée par la grille. `GetController`
  vérifie l’identité du secteur. Le dictionnaire des détenteurs stocke les
  écarts au contrôleur initial. Quitter une case ne la restitue pas.
- `ReadPresence` réunit les compagnies d’un même pays qui couvrent la case,
  disposent de personnel et sont hors trajet. Tous les rôles comptent.
  Une seule compagnie de ce pays en état de prendre suffit. Une compagnie
  en déroute peut encore y contester la présence d’un ennemi.
- `FindClaimant` conserve le détenteur si deux pays présents sont en guerre.
  Un occupant apte peut prendre une case vacante de détenteur ou appartenant
  à un ennemi. Un allié conserve donc sa case même en son absence. Quand
  plusieurs pays peuvent effectivement prendre la case, le plus petit
  identifiant départage les prétendants.
- `ApplyOccupation` actualise les détenteurs et renvoie le nombre de prises.
  Pour une case où la prise était bloquée, la passe mémorise les pays présents,
  leur aptitude à prendre et les relations diplomatiques utilisées. Elle
  réexamine la décision quand une de ces données change. Le départ de tous
  les occupants efface cette mémoire de calcul et conserve le détenteur.

**Tests ajoutés et raison d’être**

Dans `TacticalSectorOccupationControlTests.cs`, sept méthodes couvrent dix cas.

| Test | Raison d’être |
| --- | --- |
| `EachRole_TakesOnlyCoveredCells_AndKeepsThemOnDeparture` (3 rôles) | Faire prendre les trois cases d’un même front par une compagnie de ligne, de soutien ou de réserve. La case affectée à un front trop court reste au détenteur initial. Le départ préserve les prises et la province garde son contrôleur. |
| `RoutedCompany_ContestsOnSite_AndCanRallyOnSite` | Distinguer la compagnie en déroute seule, celle qui conteste sur place et celle qui quitte la case. Un ralliement rend la prise possible au même endroit et à cohésion identique. |
| `OneFitCompanyIsEnoughForItsCountry_InEitherOrder` (2 ordres) | Empêcher qu’une compagnie en déroute masque une compagnie apte du même pays selon leur ordre d’inscription. |
| `ThreeCountries_KeepAlliedHolder_AndResolveJointEnemyCapture` | Conserver la case du tiers allié absent, puis départager les deux occupants après leur entrée en guerre avec ce tiers. Le plus grand identifiant se déploie en premier pour déceler un résultat dépendant de cet ordre. |
| `DiplomacyAndManpower_AreReadAgainWithoutMovement` | La perte de tout l’effectif disponible lève la contestation. Le retour d’un homme et une déclaration de guerre permettent ensuite une prise sur place. Une décision mémorisée doit tenir compte des deux changements. |
| `SparsePass_MatchesFullRecalculationAfterEveryChange` | Comparer les détenteurs de toute la grille et le nombre de prises à une référence indépendante qui relit toutes les cases après chaque mouvement, déroute, ralliement ou changement diplomatique. |
| `ForeignSectorWithSameId_IsRejected_AndDefaultIsCapturedOnce` | Refuser le secteur homonyme d’une autre bataille et conserver le contrôleur initial, même nul, si le contrôleur provincial évolue après l’initialisation. |

# COMMIT f9317ae9686e964af5225b23d654e7708bddcbce # 
### Champ de bataille, étape 2c.4 — Encerclement des poches vides

**Règle retenue**

Une poche réunit toutes les cases vides voisines de même détenteur. Une case vide
de même pays prolonge la poche. Si une case du pourtour est tenue par ce pays
ou par un de ses alliés, toute la poche reste à son détenteur. Elle reste
également en place si elle touche le bord du champ ou une case sans détenteur.
Une case sans détenteur initial peut toujours être prise par occupation.

Quand tout le pourtour est ennemi, le pays qui en tient le plus de cases
reçoit la poche. Une case du pourtour compte une fois, même si elle touche
plusieurs membres. À égalité, le plus petit identifiant de pays l’emporte.

**Modifications et rôle de chaque élément**

- Dans `TacticalSectorOccupationControl.cs`, `ApplyHourlyControl` vérifie
  l’heure et l’appartenance du champ avant l’occupation. Il partage un
  instantané de couverture entre les deux phases. Une fois l’occupation
  appliquée, il relève le détenteur et la présence physique sur chaque case
  incluse. Il applique toutes les bascules à la fin et renvoie séparément
  les nombres de cases prises par occupation et par encerclement.
- Dans ce même fichier, `IsOnSite` donne le critère physique commun aux deux
  phases. Une compagnie dont le front couvre la case y compte dès qu’elle a
  du personnel et se trouve hors trajet, y compris si elle est en déroute.
  `SetController` écrit les prises dans le registre de 2c.3 et retire
  l’écart mémorisé lorsqu’une case revient au contrôleur initial.
- Dans `TacticalSectorEncirclement.cs`, `FindTransfers` examine le champ
  complet. Un parcours en largeur regroupe les membres de chaque poche.
  Les six voisines viennent de la grille géométrique, y compris à travers une
  rivière. Le parcours se poursuit après la découverte d’un bord pour marquer
  toute la composante. L’ensemble du pourtour déduplique les cases communes.
- `GetWinner` vérifie la guerre entre le détenteur et chacun des pays du
  pourtour. Il compte leurs cases et départage les égalités par identifiant.
  Toutes les décisions utilisent la carte figée après l’occupation de l’heure.

**Tests ajoutés et raison d’être**

Dans `TacticalSectorEncirclementTests.cs`, sept méthodes couvrent neuf cas.

| Test | Raison d’être |
| --- | --- |
| `TwoEmptyCellsFallTogether_UnlessTheyTouchAFriendlyCompany` (2 cas) | Les deux cases vides basculent ensemble dès que l’occupation de l’heure ferme leur dernier côté. Si le garde ami en déroute reste sur ce côté, il protège aussi la case la plus éloignée. Les rivières à l’intérieur de la poche et sur le pourtour vérifient le voisinage géométrique. |
| `RoutedCenterRemainsOccupied_UntilItsManpowerIsGone` | Un déploiement en déroute maintient la présence. Quand son dernier homme disponible disparaît, la case devient vide et peut basculer sur place. |
| `OpenEdgeProtectsTheWholePocket` (2 cas) | Un membre qui touche le bord protège aussi le membre intérieur. Les variantes distinguent la limite de la province et une voisine située dans la province, hors du champ construit. |
| `ThreeCountries_CountDistinctBorderCells_ThenBreakTiesById` | Quatre cases contre quatre reviennent au plus petit identifiant. Deux cases communes feraient gagner l’autre pays si chaque côté votait. Cinq contre trois doivent ensuite donner la majorité, et une paix avec un seul des pays doit protéger la poche. |
| `UnheldInteriorOrUnheldBorderPreventsCapture` | Préserver une case sans détenteur entourée de cases contrôlées. Une case sans détenteur dans le pourtour interrompt aussi l’encerclement. |
| `RingAndCenterChangeSimultaneously` | Avec un centre B, un anneau A et un extérieur B, le centre doit devenir A et les six cases de l’anneau doivent devenir B. Une écriture pendant le parcours ferait disparaître l’une des deux décisions. |
| `InvalidLayoutOrRepeatedHourFailsBeforeOccupation` | Refuser un champ étranger et les heures antérieures, répétées ou précédant l’engagement avant toute prise. L’heure valide suivante peut toujours être exécutée. |

# COMMIT 6d47cdb85c8a7a258e14f6ebf0b6b3f1c9d621cb # 

### Champ de bataille, étape 2c.5 — Contrôle des grands secteurs

**Règle**

Au début de la bataille, chaque grand secteur hérite du contrôleur initial de la province, éventuellement nul. À la fin de chaque passe horaire, un pays prend le grand secteur s’il détient toutes ses petites cases. Une case encore indépendante ou détenue par un autre pays suffit à conserver le dernier détenteur du grand secteur. La règle s’applique aussi aux grands secteurs voisins inclus dans le champ et aux secteurs partiels du bord, avec leurs seules cases réelles.

**Modifications et rôle de chaque élément**

- Dans `TacticalGrandSectorControl.cs`, `Update` lit les détenteurs des petites cases après l’occupation et l’encerclement. La première case donne le seul pays susceptible de tenir tout le secteur. La lecture peut s’arrêter dès qu’une case manque à ce pays. Le registre conserve les prises d’une heure à l’autre et retire l’écart mémorisé en cas de retour au détenteur initial.
- Dans le même fichier, `GetController` vérifie que le grand secteur appartient au découpage et au champ demandés. Deux provinces peuvent réutiliser le même identifiant numérique.
- Dans `TacticalSectorOccupationControl.cs`, le constructeur initialise le registre avec le même contrôleur provincial que les petites cases. `ApplyHourlyControl` met à jour les grands secteurs après l’écriture de toutes les prises par encerclement. Les deux compteurs horaires continuent à compter les petites cases. `GetGrandSectorController` permet de lire le détenteur dès l’initialisation et entre les passes. Il partage avec la passe horaire le contrôle d’appartenance du champ.

**Tests ajoutés et raison d’être**

Fichier ajouté : `TacticalGrandSectorControlTests.cs`.

| Test | Raison d’être |
| --- | --- |
| `FullSector_RequiresTheLastCell_AndRemembersTheWinner` | Avec 36 cases sur 37, la dernière case ennemie ou sans détenteur suffit à bloquer la prise. Le test exerce ensuite la prise complète, une reprise partielle et la reconquête complète par le détenteur initial pour vérifier la mémoire entre les passes. |
| `UnheldSectorWaitsForTheHourlyPassAndFullControl` | Une province sans contrôleur donne un grand secteur initialement sans détenteur. L’occupation de la dernière petite case et la lecture du grand secteur peuvent avoir lieu avant la passe horaire. Le grand secteur bascule à cette passe et la province reste sans contrôleur. |
| `PartialNeighborUsesItsActualCells_AndLookupRejectsForeignSectors` | Un secteur du bord inclus comme voisin peut basculer avec moins de 37 cases. Un secteur de la province hors du champ, un secteur homonyme d’une autre partition et un champ étranger sont refusés à la lecture. |
| `LastCellEncircledChangesTheGrandSectorThatHour` | Une compagnie tient la dernière case au centre. Lorsqu’elle part, l’encerclement ferme la poche et le grand secteur bascule dans la même passe. Le compteur renvoie une seule petite case prise par encerclement et la province conserve son contrôleur.

# COMMIT 4d3f1c3e67d4b00088dead48959e49d4820eaa08 # 
### Champ de bataille, étape 2c.6 — Jauge pondérée de contrôle de la zone disputée

**Règle et modifications**

- Dans `TacticalBattlefieldControlGauge.cs`, chaque grand secteur inclus donne à son détenteur autant de poids qu’il contient de cases réelles. Un secteur complet apporte 37, un secteur de bord de 4 cases apporte 4. Les secteurs sans détenteur restent dans le poids total du champ. `GetWeight` donne le poids d’un pays et `TotalWeight` le dénominateur. Les poids sont disponibles après la première passe.
- La jauge commence avec le contrôleur initial de la province. Un pays prend la zone dès 60 %. En l’absence de prise à 60 %, le détenteur garde la zone à partir de 40 %. Sous 40 %, elle va au pays le mieux placé, puis au plus petit identifiant à égalité. Sans détenteur, une première prise exige 60 %. Si tous les poids nationaux sont nuls, la zone devient sans détenteur. Les comparaisons entières gardent les seuils exacts.
- Dans `TacticalSectorOccupationControl.cs`, la propriété `BattlefieldGauge` rend la jauge consultable. Le constructeur initialise son détenteur. La passe horaire la met à jour après les grands secteurs, pour compter les prises de l’heure. La province garde son contrôleur pendant l’engagement.

**Tests ajoutés et raison d’être**

Fichier ajouté : `TacticalBattlefieldControlGaugeTests.cs`.

| Test | Pourquoi il existe |
| --- | --- |
| `TruncatedSectorCannotSwingTheZoneByHeadcount` | Sur 49 cases, le troisième secteur tronqué donne trois secteurs sur cinq au prétendant. Cette prise laisse la zone au détenteur du secteur complet. Le secteur de 37 cases suffit ensuite à faire basculer la zone quand il change de main. |
| `FirstAwardNeedsSixtyPercentIncludingUnheldGround` | Sur 100 cases initialement sans détenteur, 59 restent insuffisantes et 60 donnent la zone. Le retrait de tous les poids nationaux libère la zone tout en conservant le dénominateur de 100. |
| `FortyRetainsTheZone_BelowFortySelectsTheLeader` | Un détenteur à 40 conserve la zone face à 52. À 39, il la perd. Un prétendant à 60 l’emporte même si le détenteur est encore à 40. |
| `EqualLeadersAreSeparatedByCountryId` | Quand le détenteur tombe à zéro et que deux autres pays sont à 50, le plus petit identifiant doit gagner quel que soit l’ordre de rencontre des pays. |
| `OnlyIncludedSectorsContributeEvenOnAPartialBattlefield` | Vérifier que les voisins inclus ajoutent leur poids et que les grands secteurs provinciaux hors du champ n’entrent pas dans le calcul. |
| `HourlyCaptureAndRecaptureLeaveTheProvinceWithItsInitialController` | Faire basculer la jauge dans les deux sens par l’appel horaire réel. Vérifier son initialisation, la lecture des prises de la même heure et la conservation du contrôleur provincial. |

**Correctifs Post build et tests**

L’analyseur xUnit signalait un filtrage superflu avant `Assert.Single`. Dans le test du secteur tronqué, le prédicat qui sélectionne le secteur complet est passé directement à l’assertion. Cette modification retire l’avertissement tout en conservant la vérification d’unicité. Aucun test supplémentaire.

# COMMIT 959cd1e8ea8aa1541b11a10db887237f54e44b8d # 
### Champ de bataille, étape 3a — Fixer la province du champ à la création de l’engagement

**Règle et modifications**

- Dans `BattleTerrainResolver.cs`, `ResolveMeetingProvince` choisit A avant le milieu de la liaison et B dès le milieu. `ResolveMeetingTerrain` lit le terrain de cette province pour les appelants existants. Une progression non finie ou hors de [0, 1] est refusée.
- Dans `Engagement.cs`, les deux constructeurs affectent `BattlefieldProvince`, propriété en lecture seule. Pour une rencontre, le choix utilise la progression reçue avant son arrondi à six décimales. `MeetingBorderNeighbor` mémorise l’autre extrémité de la liaison. Pour un engagement provincial, ce voisin reste nul. `BattleTerrain` lit le terrain de la province mémorisée. Ces lectures restent possibles après la fin du combat et le départ des participants.

**Tests ajoutés et raison d’être**

Dans `BattlefieldProvinceTests.cs`, cinq méthodes couvrent onze cas.

| Test | Raison d’être |
| --- | --- |
| `ProvincialEngagementKeepsItsProvinceAndHasNoMeetingBorder` | Vérifier la référence à la province, son terrain et l’absence de bord de rencontre. |
| `MeetingUsesTheExactProvinceEvenWithIdenticalTerrain` (5 cas) | Distinguer A et B par référence quand leurs terrains sont identiques. Couvrir les extrémités, les deux côtés et le milieu exact, avec le bon voisin dans chaque sens. |
| `DisplayRoundingDoesNotMoveTheBattleAcrossTheMidpoint` | À 0,4999999, la progression mémorisée vaut 0,5, mais le champ et le terrain restent ceux de A. Déceler un choix fait sur la valeur arrondie. |
| `BattlefieldHasNoSetterAndStaysFixedAfterBothDivisionsMove` | Détecter une rencontre en B, terminer l’engagement et faire arriver les deux participants en A. Vérifier que B, son terrain et son bord restent ceux du combat, et que la propriété ne possède aucun setter, même privé. |
| `InvalidProgressCannotDesignateAProvince` (3 cas) | Empêcher qu’une valeur négative, supérieure à un ou indéfinie attribue un champ de bataille. |

# COMMIT (Benchmarks) 9db13693bd5f53c38265375e66d60b943ce3aef9 # 

### Mesure avant 3b — Heure tactique selon la densité sur une ou huit provinces

**Modifications et rôle**

- Program.cs expose la commande tactical-density.
- TacticalDensityScenarioFactory.cs construit les champs, formations et positions de référence.
- TacticalDensityBenchmark.cs chronomètre les heures, extrait les sous-phases après la mesure et conserve chaque répétition. La vérification des effectifs, salves et rapports ainsi que la comparaison des compteurs entre répétitions empêchent de mesurer des heures vides ou des états divergents. Aucun nouveau test xUnit pour cette itération de mesure.

**Protocole et résultats**

Base moteur 959cd1e sur Combat_Refonte_Universel. Copie du commit avec trois fichiers de benchmark. Au relevé du dépôt réel, Journaux_Dev.md comportait une modification locale. Debian 13 sous WSL2, Ryzen 5 3600, 12 processeurs logiques, SDK 10.0.401, runtime 10.0.12. Mode GC serveur consigné dans la dernière ligne de chaque JSONL.
Une province entière de plaine (125 × 144 = 18 000 cases) pour les cinq premiers scénarios. Le sixième crée une chaîne de huit provinces adjacentes avec des frontières réciproques, 1 250 compagnies par province, 625 par camp, une bataille par province. Même graine de monde 20261125 ; chaque identifiant de province dérive son propre terrain. Les cartes sont générées avant les mesures. Les batailles, compagnies, inventaires, mémoires, contrôles et cartes géométriques sont recréés avant chaque répétition. L’heure 1 est traitée une fois par bataille. Le chronomètre multi-provinces englobe les huit batailles successives dans un même processus.
Placement manuel déterministe, fronts de 300 m. Par camp, les compagnies de ligne précèdent les soutiens et les réserves. Les compagnies sont placées par rangs, à deux rangées hexagonales (346,4 m) d’intervalle le long du front et à 200 m entre échelons en profondeur ; les deux premières lignes sont distantes de 200 m. Au plus 70 positions latérales par rang. La largeur affichée inclut les deux demi-fronts terminaux. Les divisions comportent jusqu’à 12 bataillons de 4 compagnies ; 100 hommes, 100 équipements et 1 000 cartouches par compagnie au départ. Profil de scénario immobile, portée visuelle et de tir 500 m, arc 160°, audition désactivée, 10 armes au maximum et 3 coups par arme. Suppression, cohésion, évaluation et réactions de bataillon activées. Aucun ordre de mouvement, aucune heure opérationnelle du SimulationEngine.
Un processus Release par taille, en série. Trois échauffements puis onze répétitions depuis le même état. Aucune génération, écriture de fichier ou extraction de compteurs dans le total mesuré. Le collecteur de phases du moteur est actif sans profileur externe. Les étapes et pourcentages sont ceux de la répétition au temps total médian. Le tir comprend planification, exécution, contacts, effets, application des pertes et réconciliation des effectifs exposés. Le contrôle est l’appel complet ApplyHourlyControl. Le reste comprend les autres phases de l’orchestrateur et le temps non attribué. Les rapports sont des rapports d’observateur, plusieurs pouvant porter sur une même cible. Les compteurs fonctionnels sont vérifiés identiques par bataille entre toutes les répétitions. Les grandes concentrations et les rôles sont des hypothèses de charge du jeu ; la mesure porte sur une première heure stationnaire.

| Compagnies | Provinces | Total médian ms | Min–max ms | Détection ms (%) | Tir et conséquences ms (%) | Contrôle ms (%) | Reste ms (%) |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 500 | 1 | 25,65 | 19,88–56,36 | 11,32 (44,15 %) | 1,29 (5,05 %) | 9,38 (36,57 %) | 3,65 (14,23 %) |
| 1000 | 1 | 55,80 | 48,53–138,51 | 18,88 (33,84 %) | 2,39 (4,28 %) | 26,69 (47,83 %) | 7,84 (14,05 %) |
| 2000 | 1 | 75,10 | 66,29–146,57 | 10,10 (13,45 %) | 2,40 (3,19 %) | 38,83 (51,70 %) | 23,78 (31,66 %) |
| 3000 | 1 | 92,03 | 55,15–186,90 | 40,02 (43,48 %) | 1,77 (1,93 %) | 14,73 (16,00 %) | 35,52 (38,59 %) |
| 5000 | 1 | 136,87 | 115,34–237,28 | 19,99 (14,60 %) | 1,79 (1,31 %) | 40,75 (29,77 %) | 74,35 (54,32 %) |
| 10000 | 8 | 189,03 | 163,64–293,22 | 59,84 (31,66 %) | 9,29 (4,91 %) | 72,46 (38,33 %) | 47,44 (25,10 %) |

| Compagnies | Front par province (km) | Ligne / soutien / réserve (total) | Rapports | Salves | Munitions | Morts / blessés | Cases prises occupation / encerclement |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 500 | 8,61 | 250 / 124 / 126 | 361 | 89 | 2670 | 1 / 0 | 510 / 0 |
| 1000 | 17,27 | 500 / 250 / 250 | 753 | 182 | 5460 | 1 / 0 | 1010 / 0 |
| 2000 | 24,20 | 1000 / 500 / 500 | 1078 | 258 | 7740 | 1 / 0 | 2015 / 0 |
| 3000 | 24,20 | 1500 / 750 / 750 | 1078 | 258 | 7740 | 1 / 0 | 3022 / 0 |
| 5000 | 24,20 | 2500 / 1250 / 1250 | 1078 | 258 | 7740 | 1 / 0 | 5036 / 0 |
| 10000 | 21,78 | 4992 / 2496 / 2512 | 7939 | 1881 | 56430 | 2 / 2 | 10080 / 0 |

# COMMIT a1d6a18de0720a2b31e3859e7f79708a74dbc03b # 

### Champ de bataille, étape 3b — Obtenir la grille de la province d’un engagement

Cette itération fournit à chaque engagement la grille de la province retenue par 3a, avec son découpage en grands secteurs. La grille est générée à la première demande, puis reprise par les engagements suivants de la même province, et régénérée à l'identique après libération. Les frontières des provinces, fournies par le scénario, doivent être cohérentes des deux côtés. Le choix des grands secteurs, la construction du champ de bataille et le déploiement relèvent des itérations suivantes.

**Règle et modifications**

- `ProvinceTerrainCatalog.cs` conserve la graine du monde et les frontières de chaque province, fournies par le scénario, une seule fois par province. `GetDescriptor` vérifie que chaque frontière désigne une seule voisine réelle, que chaque voisine a sa frontière, et que l’autre côté décrit la même frontière : même nombre de routes et orientations opposées à 1° près, tolérance incluse, avec passage par 0°/360°. Il produit ensuite le descripteur de l’étape 1. Les provinces sont identifiées par référence. La redéfinition des frontières est refusée, pour qu’une grille déjà générée reste identique à sa régénération.
- `ProvinceBattlefieldGridCache.cs` renvoie, pour un engagement, la grille de `BattlefieldProvince` et son découpage en grands secteurs. La première demande les génère, les suivantes reprennent la même instance. `Release` libère explicitement la grille d’une province ; une nouvelle demande la régénère. Rien n’est raccordé à `EngagementSystem` ni à `SimulationEngine.Tick()`.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `DescriptorCarriesSeedTerrainAndReciprocalBorders` | Vérifier que le descripteur reprend la province, la graine, le terrain et la frontière déclarée. |
| `MissingBordersAreRefused` | Refuser une province non enregistrée, une voisine réelle sans frontière, et une frontière que l’autre côté ne décrit pas. |
| `BorderWithAProvinceThatIsNotANeighborIsRefused` | Refuser une frontière vers une province qui n’est pas une voisine. |
| `DifferentRoadLevelsOnEachSideAreRefused` | Refuser deux nombres de routes différents de part et d’autre, vu de chaque côté. |
| `BearingsMustBeOppositeOnEachSide` (7 cas) | Accepter des orientations opposées, à la tolérance incluse et autour de 0°/360° ; refuser au-delà de 1°, des orientations identiques ou perpendiculaires. |
| `BordersCannotBeRedefined` | Empêcher qu’une province change de frontières après coup. |
| `EngagementsInTheSameProvinceShareOneGrid` | Deux engagements dans la même province reçoivent la même grille, sans seconde génération. |
| `MeetingAtSixtyPercentUsesTheGridOfB` | Une rencontre à 60 % de A vers B reçoit la grille de B, celle de A n’est pas générée. |
| `ReleasedGridIsRegeneratedIdentically` | Après libération, la grille régénérée est une nouvelle instance identique : tableaux, points de passage et grands secteurs. |
| `ProvincesWithTheSameIdStayDistinct` | Deux provinces de même identifiant gardent chacune leur grille ; libérer l’une ne touche pas l’autre. |
| `InvalidBordersPreventGenerationAndLeaveNothingInTheCache` | Des orientations non opposées empêchent la génération et ne laissent aucune entrée. |

# COMMIT 023a3d4838f41af936c0e251e3e2c27a4d3a5f14 # 
### Champ de bataille, étape 3c — Zones de déploiement d’un engagement

Cette itération dit, pour un engagement et la grille de sa province, quels grands secteurs reviennent à chaque camp : l’arrière et le front du camp qui entre, le front et l’arrière du camp qui lui fait face. Elle conserve aussi la province d’où vient chaque division, figée dans l’engagement quand la division le rejoint. Le calcul est pur : la répartition entre bataillons, le placement des compagnies, la construction du champ de bataille et le rattachement relèvent des itérations suivantes.

**Règle et modifications**

- `Division.cs` : `EnteredFrom` note, à l’arrivée, la province d’où venait le trajet. Elle est nulle pour une division placée au départ. Après un demi-tour, c’est la province vers laquelle la division était partie, puisque `TransitState.Reverse` échange origine et destination.
- `Engagement.cs` : `GetEntryProvince` donne la provenance de chaque participant, gelée quand il rejoint l’engagement. Dans une province, c’est `EnteredFrom` ; sur une liaison, l’origine du trajet en cours. La valeur ne change plus ensuite.
- `EngagementDeploymentZones.cs` : `TryCompute` renvoie les zones, ou faux avec une raison (`MissingSide`, `NoEntryBorder`, `BattlefieldTooShallow`), sans exception. Dans une province, les attaquants entrent et les défenseurs font face ; sur une liaison, les divisions venues de `MeetingBorderNeighbor` entrent. Le bord d’entrée se limite aux cases situées à 30° au plus du relèvement de la voisine, vu du centre. Les grands secteurs sont rangés en bandes depuis tous les bords d’entrée à la fois : arrière entrant en bande 0, front entrant en bande 1, une bande vide (`InitialEmptyBands`), front d’en face en bande 3. L’arrière d’en face est le bord du cadre opposé à chaque entrée, au-delà de ce front ; à défaut, la bande la plus éloignée. Le champ couvre la province entière, sauf étendue donnée en paramètre.

**Tests ajoutés et raison d’être**

Dans `EngagementDeploymentZonesTests.cs`, onze méthodes couvrent quatorze cas. Chaque calcul réussi vérifie aussi que les zones sont aux bonnes bandes et deux à deux disjointes.

| Test | Raison d’être |
| --- | --- |
| `EntryIsFrozenWhenJoiningAndKeptAfterAHalfTurn` | Après un demi-tour, `EnteredFrom` désigne la province de l’autre côté, mais la provenance gelée dans l’engagement ne change pas. |
| `ArrivalFromTheEastPutsTheEnteringSideEastAndTheFacingRearWest` | Avec deux voisines, une arrivée par l’est place l’arrière entrant à moins de 35° de l’est et l’arrière d’en face à moins de 35° de l’ouest, hors des coins. |
| `MeetingAtSixtyPercentIsFoughtNearTheBorderOfBFacingA` | Une rencontre à 60 % se joue dans B, l’entrant étant la division venue de A, sur le bord de B face à A, même quand A est sa seule voisine. |
| `TwoEntryBordersFixTheFacingFrontAtBandThreeFromBoth` | Avec deux bords, chaque bande est la plus petite des deux distances, et le front d’en face est exactement l’ensemble des secteurs à trois bandes du bord le plus proche. |
| `TruncatedGrandSectorsBelongToTheWholeProvinceBattlefield` | Le champ couvre toute la province, grands secteurs tronqués du bord compris. |
| `SmallProvinceOf15KmStillGetsAllZones` | Sur une province d’environ 15 km, les quatre zones existent et l’arrière d’en face est du côté opposé. |
| `EntryBorderWithoutGrandSectorOnTheGridIsIgnoredThenRefused` | Une provenance sans bord sur la grille est ignorée ; si c’est la seule, le calcul est refusé (`NoEntryBorder`). |
| `EngagementWithoutSidesIsRefusedWithoutException` | Un engagement sans attaquant ni défenseur est refusé (`MissingSide`) sans exception. Une grille d’une autre province est une erreur d’appel. |
| `ExtentLimitsTheBattlefieldToTheFirstBands` | Une étendue de 2 bandes est refusée (`BattlefieldTooShallow`) ; une étendue de 5 limite le champ, et l’arrière d’en face se replie sur la bande 5. |
| `FrontOfOneSideIsNeverInTheRearOfTheOther` (4 cas) | Pour trois orientations d’entrée et un défenseur pris entre deux entrées opposées, le front d’un camp n’est jamais dans l’arrière de l’autre. |
| `SameInputsGiveTheSameZones` | Deux calculs sur deux grilles régénérées donnent les mêmes zones et les mêmes bandes. |


# COMMIT d0ba582790da85b760740aed0cd79b86563bfc08 #
### Champ de bataille, étape 3d.1 — Rôles et grands secteurs de chaque bataillon

Cette itération décide, à partir des zones de 3c, l’échelon et les grands secteurs de chaque bataillon engagé, et le rôle de chacune de ses compagnies. Les bataillons de première ligne tiennent chacun un grand secteur du front, en un bloc centré ; les autres attendent en seconde ligne, dans la zone arrière. Le calcul est pur : le placement des compagnies sur les cases et leur orientation relèvent de 3d.2, le déploiement et le rattachement de 3e.

**Règle et modifications**

- `EngagementDeploymentPlan.cs` (nouveau) :
  - `DeploymentPlanOptions` porte les réglages nommés : parts des rôles (0,5 / 0,25 / 0,25), qui doivent faire 1, et largeur du front d’un bataillon (`BattalionFrontSectors`, 1 grand secteur).
  - `SplitRoles` fixe l’arrondi : la première ligne est arrondie au-dessus, la réserve au-dessous, le soutien reçoit le reste (1 → 1/0/0, 2 → 1/1/0, 3 → 2/1/0, 4 → 2/1/1). Seules les compagnies de combat (`IsCombatCompany`) sont réparties ; les autres restent en réserve avec leur bataillon.
  - `Compute` découpe chaque zone en une ligne par bord d’entrée : un grand secteur va à l’entrée dont le relèvement est le plus proche du sien, et la ligne est triée le long de l’axe perpendiculaire à cette entrée. Avec deux entrées opposées, chaque côté a ainsi sa propre ligne, ordonnée de bout en bout.
  - Les divisions entrantes vont sur la ligne de leur provenance ; les bataillons d’en face sont distribués tour à tour entre les lignes. Sur chaque ligne, les bataillons qui ont des compagnies de combat forment un bloc centré sur le front ; les bataillons en trop et ceux sans compagnie de combat passent en seconde ligne, toutes compagnies en réserve.
  - Profondeur : le camp entrant n’a que deux bandes ; sa première ligne et son soutien partagent le secteur du front, sa réserve est en bande 0. Le camp d’en face a son soutien en bande 4 et sa réserve dans sa zone arrière. Soutien et réserve sont pris juste derrière le bataillon, et toute réserve est dans la zone arrière de son camp.

**Tests ajoutés et raison d’être**

Dans `EngagementDeploymentPlanTests.cs`, douze méthodes couvrent dix-neuf cas. Chaque plan calculé vérifie aussi que chaque bataillon et chaque compagnie apparaissent une seule fois, que la première ligne est sur le front de son camp et que toute réserve est dans la zone arrière de son camp.

| Test | Raison d’être |
| --- | --- |
| `FrontLineIsRoundedUpReserveDownAndSupportTakesTheRest` (8 cas) | Fixe la règle d’arrondi des rôles, de 0 à 8 compagnies. |
| `RoleSharesAreNamedParametersThatAddUpToOne` | Les parts par défaut sont 0,5 / 0,25 / 0,25 ; d’autres parts sont respectées, sans erreur d’arrondi en virgule flottante ; des parts invalides sont refusées. |
| `BattalionsOfOneTwoAndThreeCompaniesPlaceEachCompanyOnce` | Des bataillons de 1, 2 et 3 compagnies reçoivent les rôles de la règle, chaque compagnie une seule fois ; un QG reste en réserve. |
| `FirstLineBattalionsHoldOneGrandSectorEachInABlockCenteredOnTheFront` | Chaque bataillon de première ligne tient un grand secteur, en un bloc centré sur le front, pour les deux camps. |
| `WiderBattalionFrontTakesConsecutiveSectorsOfTheLine` | Avec un front de deux grands secteurs, chaque bataillon en prend deux consécutifs, toujours en bloc centré. |
| `ExcessBattalionsAndBattalionsWithoutCombatCompaniesGoToTheSecondLine` | Les bataillons au-delà de la longueur du front et un bataillon d’artillerie, même arrivé le premier, passent en seconde ligne. |
| `SupportAndReserveAreNeverInTheSameBand` | Attaquant : soutien en bande 1, réserve en bande 0. Défenseur : soutien en bande 4, réserve au-delà. |
| `TwoOppositeEntriesGiveOneOrderedLinePerEntry` | Avec deux entrées opposées, chaque front a une ligne par côté, ordonnée le long de son axe ; chaque division entrante est sur sa ligne et le défenseur est distribué entre les deux. |
| `ReserveStaysInTheRearZoneWhenAnEntryHasNoRearOfItsOwn` | Défenseur attaqué sur trois côtés : sa zone arrière n’est plus que le bord ouest, et la réserve de chaque ligne y reste. |
| `MeetingEngagementGetsAPlanForBothSides` | Une rencontre sur une liaison donne aussi un plan aux deux camps. |
| `ZonesOfAnotherEngagementAreRefused` | Des zones calculées pour un autre engagement sont une erreur d’appel. |
| `SameInputsGiveTheSamePlan` | Deux calculs sur deux mondes reconstruits donnent le même plan. |

# COMMIT 8fab2aaa5b08603d4b3813a18628731554ec0250 # 
### Champ de bataille, étape 3d.2 — Placement et orientation des compagnies

Cette itération place chaque compagnie du plan de 3d.1 sur une case de la grille de la province : un point au centre de la case, à l’altitude du sol, une orientation et une largeur de front. Les compagnies sont réparties sur la largeur de leur grand secteur, et chacune regarde le point du front adverse le plus proche. Le calcul est pur et ne tient pas compte du terrain : la construction du champ, l’appel à `DeployCompany` et `PlaceCompany`, et le rattachement relèvent de 3e.

**Règle et modifications**

- `EngagementCompanyPlacement.cs` (nouveau) :
  - `CompanyPlacementOptions` porte les réglages nommés : front d’une compagnie de 300 m (`CompanyFrontageMeters`) et plancher de 180 m (`MinCompanyFrontageMeters`).
  - Les compagnies qui partagent les mêmes grands secteurs et la même rangée forment un groupe, même si elles viennent de plusieurs bataillons. Le groupe garde l’ordre du plan (division, bataillon, compagnie), si bien qu’un bataillon y reste contigu.
  - Rangées, mesurées vers l’ennemi : la première ligne au bord avant de ses grands secteurs, le soutien du camp entrant au bord arrière du même secteur, le soutien du camp d’en face et les réserves au milieu de leur secteur.
  - La largeur du groupe est découpée en parts égales, une par compagnie. Chaque compagnie vise l’axe de sa part et y prend la case libre la mieux placée sur sa rangée ; à défaut, la case libre la plus proche de l’axe. Une case n’est reprise que lorsque toutes celles du groupe sont prises. Viser d’abord l’axe évite que la pointe avant d’un grand secteur hexagonal attire toutes les compagnies au milieu.
  - Le front d’une compagnie est la largeur de sa part, bornée entre 180 et 300 m.
  - Chaque compagnie regarde le centre de la case la plus proche du front adverse calculé en 3c. Sans front adverse, elle regarde perpendiculairement à son bord d’entrée.

**Tests ajoutés et raison d’être**

Dans `EngagementCompanyPlacementTests.cs`, dix tests. Chaque placement calculé vérifie aussi que chaque compagnie est placée une seule fois, dans l’ordre du plan, sur une case d’un grand secteur qui correspond à son rôle, au centre de la case et à l’altitude du sol, qu’elle regarde la case la plus proche du front adverse et que son front reste entre 180 et 300 m.

| Test | Raison d’être |
| --- | --- |
| `FrontLineCompaniesSpreadAcrossTheWidthOfTheirGrandSector` | Deux compagnies de première ligne sont à au moins 400 m l’une de l’autre ; une compagnie seule sur sa rangée est au milieu de la largeur. |
| `AttackerSupportStandsBehindItsFrontLineInTheSameGrandSector` | Le soutien de l’attaquant est dans le secteur de sa première ligne, au moins 400 m derrière elle. |
| `CompanyAtTheEndOfAWideFrontFacesTheEnemyAheadNotTheCenterOfItsFront` | Au bout d’un front de neuf bataillons, une compagnie regarde l’ennemi droit devant, à plus de 45° de la direction du centre du front adverse. |
| `EmptyOpposingFrontFallsBackToTheEntryDirection` | Sans front adverse, ou avec une cible confondue avec la compagnie, l’orientation de repli s’applique ; sinon la cible la plus proche l’emporte, la première à égalité. |
| `TwoOppositeEntriesTurnEachAttackerTowardTheCenter` | Avec deux entrées opposées, les attaquants de l’est regardent vers l’ouest et ceux de l’ouest vers l’est. |
| `FrontageIs300MetersAndNeverBelowTheFloorOf180` | 300 m pour deux compagnies, plancher de 180 m pour huit, largeur exacte d’une part pour cinq ; des réglages invalides sont refusés. |
| `CompaniesOfSeveralBattalionsInOneGroupStayContiguousInPlanOrder` | Quand plusieurs bataillons partagent un secteur de réserve, l’ordre sur le terrain est celui du plan et chaque bataillon reste contigu. |
| `GroupLargerThanItsFreeCellsReusesCellsOnlyOnceAllAreTaken` | Quarante compagnies sur un grand secteur plus petit : toutes sont placées, et toutes ses cases sont occupées avant qu’une soit reprise. |
| `TruncatedGrandSectorAtTheBorderHoldsItsCompaniesOnItsOwnCells` | Un bataillon de seconde ligne dans un grand secteur tronqué du bord reste sur les cases réelles de ce secteur, sur des cases distinctes et réparti en largeur. |
| `SameInputsGiveTheSamePlacement` | Deux calculs sur deux mondes reconstruits donnent les mêmes cases, orientations et largeurs de front. |


# COMMIT ab2cc98b31adf7ce583882daf1dbdf356a904034 #
### Champ de bataille, étape 3d.3 — Camps de déploiement d’un engagement sans rôles

Cette itération décide qui fait face et qui entre quand la détection n’a pas donné les deux camps : arrivées simultanées, ou guerre déclarée entre divisions déjà présentes. C’est une convention de déploiement provisoire, pas une règle de mission : les rôles de l’engagement, la détection et le combat opérationnel ne changent pas, et aucune mission n’est enregistrée.

**Règle et modifications**

- `EngagementDeploymentZones.cs` :
  - Les camps sont résolus avant le calcul des bandes. Rencontre et engagement avec attaquants et défenseurs : inchangés. Sans rôles, le camp du pays qui contrôle la province fait face s’il participe ; sinon, un tirage tiré de la graine de la province et de l’heure de début désigne ce pays, sans dépendre de l’ordre de création des engagements ni de celui des participants. Les divisions en guerre avec ce pays entrent.
  - Un participant encore sans camp rejoint le camp avec lequel il n’est pas en guerre ; sinon, nouveau refus `ParticipantWithoutSide`, à revoir si des alliances apparaissent.
  - Une division sans provenance utilisable entre par le bord de la première voisine contrôlée par son pays. `GetEntryProvince` donne le bord retenu pour chaque division entrante.
  - `TryCompute` reçoit la diplomatie en dernier paramètre facultatif. Sans elle, deux pays différents sont tenus pour ennemis, ce qui est toujours vrai à deux pays.
- `EngagementDeploymentPlan.cs` : chaque division entrante va sur la ligne du bord retenu par les zones, et non plus sur sa provenance brute, pour qu’une division entrée par une voisine de repli soit sur la bonne ligne.
- `CONCEPTION_CHAMP_DE_BATAILLE.md` : la convention provisoire est ajoutée à la règle 1, avec ce qui reste à revoir ; un point ouvert note que la grille partagée reste en lecture seule.

**Tests ajoutés et raison d’être**

Dans `EngagementDeploymentZonesTests.cs`, le test qui fixait l’ancien refus d’un engagement sans rôles est remplacé, et six tests sont ajoutés.

| Test | Raison d’être |
| --- | --- |
| `MeetingWithoutDivisionFromTheMeetingBorderIsRefusedWithoutException` | Remplace l’ancien test : une rencontre où personne ne vient du bord de rencontre est refusée (`MissingSide`), sans exception ; une grille d’une autre province reste une erreur d’appel. |
| `SimultaneousArrivalLetsTheControllerHoldAndTheOtherSideEnterByItsProvenance` | Deux arrivées à la même heure, sans rôles : le contrôleur fait face, l’autre entre par sa provenance. |
| `DivisionPlacedAtScenarioStartEntersByTheFirstNeighbourItsCountryControls` | Début de scénario, sans provenance : la division entre par la première voisine contrôlée par son pays ; sans telle voisine, refus `NoEntryBorder`. |
| `WithoutAControllerAmongParticipantsADrawFromProvinceAndHourChoosesWhoHolds` | Sans contrôleur parmi les participants, le tirage ne dépend ni de l’identifiant de l’engagement ni de l’ordre des participants, et ne désigne pas toujours le même pays. |
| `ParticipantWithoutRoleJoinsTheSideItIsNotAtWarWithOrIsRefused` | Un troisième pays rejoint le camp avec lequel il n’est pas en guerre, avec ou sans rôles ; en guerre avec les deux, avec aucun, ou sans diplomatie, refus `ParticipantWithoutSide`. |
| `PlanPutsADivisionOnTheLineOfItsFallbackBorder` | Le plan place une division entrée par une voisine de repli sur la ligne de ce bord. |


# COMMIT fda1513a11ffe3ec1ae3a3b6ede7475f23026ed1 # 
### Champ de bataille, étape 3e.1a — Préparation du déploiement d’un engagement

À partir de la grille de sa province, un engagement actif peut désormais recevoir une liste ordonnée de placements prêts à construire. Cette préparation donne à 3e.1b les compagnies physiques à déployer, leur case, leur rôle, leur point, leur orientation et leur front.

**Règle et modifications**

- `EngagementBattleBuilder.TryBuild` reçoit la grille déjà obtenue. Il transmet la diplomatie au calcul des zones et conserve ses quatre motifs de refus. Un engagement terminé, une grille d’une autre province ou un participant détaché sont des erreurs d’appel.
- Chaque division participante doit utiliser les ressources hiérarchiques et compter au moins une compagnie avec une composition et un effectif courant positif. Un seul refus annule toute la préparation. Une compagnie réduite à zéro homme dans une division encore déployable laisse sa place libre. Les autres gardent les rôles et les positions calculés en 3d.
- `EngagementBattlePreparation` rassemble l’engagement, la grille, les grands secteurs du champ et les placements dans leur ordre de construction. Les collections sont en lecture seule. Les références désignent les formations existantes ; la préparation se consomme dans la même opération de simulation.
- `EngagementBattleTestScenario` fournit aux nouveaux tests deux divisions avec des identifiants locaux identiques, une grille en cache et un engagement détecté par le système. La même aide pourra servir aux tests de construction en 3e.1b.

**Tests ajoutés et raison d’être**

| Cas | Raison d’être |
|---|---|
| Préparation en province | Comparer les sept placements retenus au résultat de 3d, jusque dans leur ordre, malgré les numéros de compagnie répétés. Vérifier les réserves des deux camps, la lecture seule et le mode Legacy. |
| Préparation sur une liaison | Exercer le même contrat pour deux divisions réellement en transit qui se rencontrent. |
| `LegacyResources` | Refuser la seconde division en ressources Legacy même si la première est prête. |
| `NoCompanies` | Refuser tout l’engagement quand toutes les compagnies d’une division ont perdu leur dernier homme. |
| `MissingSide` | Conserver le refus d’une rencontre sans participant venu du bord de rencontre. |
| `NoEntryBorder` | Conserver le refus quand le camp entrant n’a ni provenance utilisable ni voisine qu’il contrôle. |
| `BattlefieldTooShallow` | Distinguer un vrai bord d’entrée sur une grille trop courte d’une absence de bord. |
| `ParticipantWithoutSide` | Faire respecter la diplomatie fournie lorsqu’un troisième pays neutre ne peut rejoindre aucun camp. |
| Déterminisme | Comparer les décisions ordonnées de deux mondes créés séparément à partir des mêmes données. |
| Appels invalides | Détecter une grille étrangère de même identifiant, un participant détaché et un engagement déjà terminé avant la construction. |

Les cas de succès et de refus comparent avant et après l’appel les participants, leurs parents et ressources, les rôles et provenances, l’état de l’engagement et les entrées du cache. Chaque refus exige une préparation nulle.


# COMMIT c2da69ae64e3a6cf63e19bf4622bb00173e680ed # 
### Champ de bataille, étape 3e.1b — Construire la bataille à partir du déploiement préparé

La préparation de 3e.1a donne les compagnies et leurs placements. 3e.1b crée la bataille, sa carte et ses signatures à partir de ces décisions. Le rattachement au moteur viendra dans une itération ultérieure.

**Règle et modifications**

- `EngagementBattlePreparation.cs` mémorise les divisions participantes et l’effectif courant de chacune de leurs compagnies, y compris celles écartées à zéro homme. Avant la construction, il vérifie que l’engagement est actif, que les mêmes divisions lui appartiennent encore et que les effectifs individuels concordent. Une préparation périmée lève une exception qui en indique la cause.
- `EngagementBattleBuilder.cs` construit un champ propre à la bataille sur la grille partagée de la province. Pour chaque placement, il déploie la vraie compagnie sur sa case, puis applique son rôle, son point au sol, son orientation et son front. Le résultat regroupe bataille, correspondance cases-secteurs, carte et signatures.
- Chaque déploiement reçoit une signature immobile sans dissimulation. L’exposition initiale prend le quart inférieur de l’effectif courant, avec un minimum d’un exposé pour toute compagnie déployée. Zéro homme est à l’abri, le reste est en retrait. La profondeur est égale au front individuel. Les réserves suivent la même règle. Les constantes sont provisoires, reprises du benchmark de densité et complétées par le minimum validé pour les petits effectifs.
- `EngagementBattleTestScenario.cs` permet de choisir l’effectif initial des compagnies et la taille d’un bataillon. Les scénarios existants de 3e.1a gardent leurs valeurs par défaut.
- `EngagementBattleConstructionTests.cs` couvre la construction, la conservation de l’état physique, l’indépendance des batailles et le refus des préparations périmées.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `InitialExposureUsesCurrentManpowerIncludingReserves` | Partir de 104 hommes puis appliquer des pertes. À 100, retrouver 25 exposés et 75 en retrait. À 8, obtenir 2/6. À 7 et 5, vérifier le quart inférieur (1/6 et 1/4). À 3, 2 et 1, exercer le minimum (1/2, 1/1 et 1/0), y compris sur la réserve. Chaque cas vérifie zéro homme à l’abri. |
| `ZeroManCompanyIsNotDeployed` | Vérifier l’absence de la compagnie vide parmi les déploiements de la bataille construite. |
| `ExposureDepthEqualsPreparedFrontage` | Utiliser un bataillon dont certaines compagnies ont un front inférieur à 300 m. Une profondeur fixe de 300 m doit échouer. |
| `EveryDeploymentHasStationaryUnconcealedSignature` | Exiger une signature présente, immobile et sans dissimulation pour chaque déploiement. |
| `ConstructionLeavesEngagementInLegacyAndPreservesPhysicalState` | Comparer participants, organisation, carburant, munitions, ressources des formations, appartenance et cache avant et après. L’engagement reste actif en mode Legacy et le résultat utilise la grille et la partition d’origine. |
| `SameCompanyIdInTwoDivisionsCreatesTwoDistinctDeployments` | Déployer une fois chacune des deux compagnies de même identifiant dans leurs parents physiques respectifs. |
| `ProvinceAndMeetingUsePreparedPlacements` | Pour une bataille en province puis pour une rencontre, comparer les déploiements au plan dans son ordre et vérifier les réserves dans la zone arrière de leur camp. |
| `SecondBuildProducesIdenticalPlacementsInAnIndependentBattle` | Construire deux batailles avec la même préparation. Les décisions sont identiques. Modifier la signature dans la première et la relire dans la seconde prouve leur indépendance. |
| `EndedEngagementIsRejected` | Refuser explicitement une préparation dont l’engagement s’est terminé. |
| `ChangedParticipantsAreRejected` | Détecter l’arrivée d’un renfort et le détachement d’une division encore présente dans la liste des participants. |
| `ChangedCompanyStrengthIsRejected` | Invalider la préparation dès qu’une compagnie passe de 7 à 6 ou qu’une compagnie auparavant vide passe de 0 à 1. |

**Limite à reprendre avant 3e.5**

Une compagnie de toute taille dont tous les exposés ont été tués ou rendus indisponibles ne peut plus subir de perte de personnel par tir direct tant qu’aucun survivant ne redevient exposé. La réconciliation soustrait les pertes aux exposés et laisse en place les hommes en retrait. Un contact mobile confirmé peut augmenter l’exposition et l’arrivée d’un mouvement de réaction la recalcule selon le rôle d’arrivée. Le minimum d’un homme s’applique à la construction. La relève des exposés reste une décision de conception.

**Correctifs Post build et tests**

Une mutation jetable retirait un point d’organisation à la première division pendant la construction. Le premier test de conservation comparait les ressources des formations, qui ne contiennent pas l’organisation. Le test compare désormais aussi l’organisation, le carburant et les munitions de chaque division avant et après la construction. La même mutation doit faire échouer cette comparaison.

Le diagnostic préalable à 3e.4 a montré qu’une compagnie vide avant la construction est écartée du déploiement comme prévu, puis que l’évaluation refuse son bataillon au premier tick. `TacticalBattalionAssessmentSystem.cs` accepte cette absence lorsqu’il n’y a aucun personnel disponible. La compagnie contribue à l’évaluation globale avec sa cohésion propre, une capacité de combat nulle et son effectif autorisé pondéré au poids de réserve. L’évaluation vérifie toujours la présence d’un déploiement pour chaque compagnie ayant du personnel.

- `DeployedDivisionAtZeroPersonnelStillCompletesNextTick` vérifie la phase de pertes suivante, la conservation des mêmes déploiements et la capacité de combat nulle après le passage à zéro de toutes les compagnies d’une division.
- `UndeployedEmptyCompanyCountsAtReserveWeightOnFirstTick` vérifie le premier tick, le bilan physique de 16 autorisés et 8 disponibles, ainsi que les valeurs exactes de capacité de combat (75) et de cohésion (85).

# COMMIT 7a0c7b54965aeb6d1412d5bc8b140a9cd8963a8c #
### Champ de bataille, étape 3e.2a — Réglages de combat horaire et graine d'engagement

Les valeurs du benchmark de densité sont maintenant réunies dans la fabrique du moteur. Le scénario de densité conserve sa graine historique. Pour le jeu, la graine de combat se calcule indépendamment à partir de la province du champ et de l'heure simulée de début.

**Règle et modifications**

- `TacticalHourlyCombatSettings.CreateDefault(ulong baseSeed)` construit les profils provisoires validés et conserve la graine fournie par l'appelant. Les choix de mouvement, de combat mobile et de renforts automatiques correspondent au scénario immobile de référence.
- `CombatSeed(ulong provinceSeed, long startHour)` utilise le hachage déterministe du projet avec le domaine fixe « CMBT ». La graine est reproductible pour la même province et la même heure. L'identifiant attribué à l'engagement et l'ordre de création n'entrent pas dans le calcul.
- `TacticalDensityScenarioFactory.Create` remplace sa liste locale de paramètres par un appel à la fabrique et lui transmet `Seed + (ulong)field.Province.Id`.
- La section 7 de la conception du champ de bataille consigne les réglages et distingue les règles du jeu des valeurs mécaniques.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `DefaultsMatchApprovedDensitySettings` | Figer chaque valeur du tableau et vérifier les profils présents, le mouvement absent et les deux options désactivées. |
| `DefaultsKeepCallerSeed` (2 cas) | Vérifier aux deux extrêmes de `ulong` que la graine fournie est conservée intégralement. |
| `CombatSeedChangesWithProvinceOnly` | Détecter l'oubli ou la troncature de la graine provinciale, à heure constante. |
| `CombatSeedChangesWithStartHourOnly` | Détecter l'oubli ou la troncature de l'heure de début, à province constante. |
| `CombatSeedMatchesKnownVector` | Figer le domaine et l'ordre des entrées par un résultat 64 bits connu. |


# COMMIT 6b71547d7f39133841e7f12df74a3c14f029f1dd #
### Champ de bataille, étape 3e.2b — Rattachement explicite au combat tactique

Un appel explicite à `EngagementSystem.AttachPreparedTacticalBattle` construit la bataille d'un engagement préparé et enregistre son orchestrateur horaire. Le tick suivant exécute le combat tactique par le chemin déjà en place dans le moteur.

**Règle et modifications**

- `EngagementSystem.cs` consomme la préparation avec `BuildPrepared`. Il crée une perception propre à la bataille, compose les réglages par défaut à partir de la graine de la province du champ et de l'heure de début, puis construit l'orchestrateur avec la diplomatie courante de l'EngagementSystem.
- Il rattache la bataille par `AttachTacticalBattle` et enregistre son orchestrateur par `RegisterTacticalOrchestrator`. Le résultat construit permet à l'appelant d'inspecter la bataille, sa carte et ses signatures.
- `EngagementBattleTestScenario.cs` accepte un moteur optionnel pour exercer le chemin normal du tick avec ses divisions et sa diplomatie.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AttachedBattleCompletesCasualtyPhaseOnNextTick` (province et rencontre) | Vérifier le passage en mode tactique et l'exécution jusqu'à la phase de pertes de l'heure 2. |
| `StalePreparationDoesNotSwitchCombatMode` | Détecter un changement d'effectif entre préparation et rattachement, puis vérifier qu'une préparation fraîche peut réussir. |
| `PreparationFromAnotherSystemIsRejectedEvenWithSameEngagementId` | Vérifier l'appartenance de l'objet engagement malgré l'égalité des identifiants. |
| `EngagementAlreadyProcessedByLegacyDoesNotSwitch` | Protéger un engagement déjà traité par le combat Legacy. |
| `SecondAttachmentKeepsFirstBattleAndRunsFirstOrchestrator` | Vérifier que la première instance de l'orchestrateur reste enregistrée et produit le résultat de l'heure suivante sur sa bataille. |
| `OrchestratorUsesSystemDiplomacyAndBattleSeed` | Vérifier la diplomatie du système, la graine province–heure et la présence des profils de 3e.2a. |


# COMMIT 2ce8604f7279f348f9d352cd6bcbd358426b5b3c #
### Champ de bataille, étape 3e.2c — Contrôle horaire des secteurs

Après le cycle de combat d’une bataille rattachée depuis une préparation, l’EngagementSystem applique le contrôle de ses secteurs pour cette heure. Les prises déjà effectuées restent mémorisées entre les ticks.

**Règle et modifications**

- `EngagementSystem.cs` enregistre l’orchestrateur, le layout et l’instance de contrôle dans une entrée par engagement. Le contrôle utilise la diplomatie du système. La clôture retire l’entrée.
- `PrepareTacticalHours` valide les passes de contrôle avant le premier combat automatique du tick, puis applique la passe de chaque bataille après son cycle de combat réussi. La préparation manuelle, l’orchestrateur enregistré seul et la bataille sans opposition active passent l’heure sans contrôle.
- `TacticalSectorOccupationControl.cs` partage la validation de l’état actif, du layout et de l’heure entre la préparation du tick et l’appel direct à la passe.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AttachedBattleCompletesCasualtyPhaseOnNextTick` (étendu, province et rencontre) | Vérifier que le tick termine la phase de pertes et initialise la jauge. |
| `OrchestratorUsesSystemDiplomacyAndBattleSeed` (étendu) | Vérifier que l’orchestrateur et le contrôle reçoivent la même instance de diplomatie que l’EngagementSystem, avec une autre instance pour préparer les placements. |
| `InvalidLayoutRejectsTickBeforeEitherBattleRuns` (deux cas) | Invalider chacun des deux layouts à tour de rôle et vérifier le refus avant toute phase de combat, mutation du contrôle ou avance de l’horloge. |
| `MovedCompanyCapturesNewSectorAndRetainsOldOne` | Vérifier la libération physique de l’ancienne case, la conservation de sa prise et l’acquisition de la nouvelle à l’heure suivante. |
| `FailedCombatLeavesControlUnapplied` | Provoquer un refus après la phase de pertes et vérifier que le contrôle de la bataille n’a pas été appliqué. |
| `ControlValidationIsReadOnlyAndRejectsInvalidHours` | Vérifier que la validation ne consomme pas l’heure et qu’elle refuse une heure antérieure au début, déjà appliquée ou dépassée. |
| `EndedEngagementTakesPriorityOverInvalidLayoutAndHour` | Vérifier le refus pour engagement terminé lorsque plusieurs préconditions échouent. |
| `BattleWithoutControlStillCompletesTick` (deux cas) | Exercer la préparation manuelle et l’orchestrateur enregistré seul. |
| `ClosingBattleSkipsControlAndRemovesRegistration` | Vérifier que la perte de l’opposition active permet la clôture sans nouvelle passe et retire l’entrée horaire. |

# COMMIT 0fff8bdd1f8310a3e09a4030b095e3718ad51223 #
### Champ de bataille, étape 3e.4a — Préparer le placement des renforts

Le constructeur prépare le lot de placements d’une division qui rejoint une bataille existante. Il réutilise le champ et les zones fixés au départ et vérifie que toutes les compagnies qui ont du personnel peuvent recevoir une position.

**Règle et modifications**

- `EngagementBattlePreparation.cs` conserve les zones initiales, que `EngagementBattleBuilder.cs` transmet au résultat construit.
- En province, un pays déjà présent dans un seul camp y reste. Un pays tiers rejoint le camp opposé à son unique camp ennemi. Sur liaison, le côté de l’origine du trajet doit correspondre au camp donné par la diplomatie.
- Le plan affecte des centres libres de l’arrière, dans l’ordre des indices et de la hiérarchie. Les compagnies sont en réserve, avec le front standard et une orientation vers le front adverse défini au départ. Un arrière absent ou trop petit entraîne le refus du lot.
- La construction initiale appelle le même initialiseur individuel qui pourra poser ensuite les placements des renforts dans la bataille existante. L’admission opérationnelle relève de 3e.4b.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `ReinforcementUsesFrozenRearAndFreeCentersInOrder` (4 cas) | Vérifier les deux camps et les deux types d’engagement, les centres, le rôle, l’orientation et la répétition du plan après épuisement d’un participant déjà déployé. |
| `SameCountryKeepsItsProvinceCampWithEmptyDiplomacy` | Garder le camp d’un pays déjà présent avec une diplomatie vide. |
| `ThirdCountryRequiresExactlyOneHostileCamp` (4 cas) | Vérifier l’usage de la diplomatie fournie et l’attribution d’un camp unique. |
| `MeetingReinforcementIsRefusedWhenOriginAndDiplomacyConflict` | Refuser un renfort qui vient du côté de son adversaire. |
| `MeetingReinforcementRejectsTransitOnAnotherConnection` | Rejeter une liaison étrangère dont une province porte le même identifiant que l’extrémité attendue. |
| `LegacyOrEmptyReinforcementIsRefusedWithoutPlacements` (2 cas) | Refuser les ressources Legacy et l’absence de compagnie déployable. |
| `ReinforcementRefusesEntireLotWhenRearCannotFit` | Préserver le refus en bloc même si quelques places restent libres. |
| `ReinforcementRejectsMapFromOtherBattleEvenOnSameGrid` | Garder l’identité de chaque bataille sur une grille partagée. |


# COMMIT 87fdc85f7742d442341429296b432d2d92474717 #
### Champ de bataille, étape 3e.4b — Admission et attente des renforts

Un renfort qui arrive en province ou au contact sur liaison peut rejoindre une bataille tactique déjà construite. Le moteur prépare puis pose le lot dans l’heure d’arrivée. La division et ses compagnies physiques sont représentées pour l’heure tactique suivante.

**Règle et modifications**

- `EngagementSystem.cs` conserve le résultat construit dans l’entrée horaire. Il prépare le lot avec sa diplomatie, vérifie les compagnies et leurs placements, enregistre l’admission et la provenance puis pose les compagnies sur la carte déjà en service.
- Un refus de placement, ou une bataille tactique rattachée sans résultat construit, met la division en attente hors des participants. Le registre conserve le contact par référence et le contexte d’arrivée. La relance vise cet engagement à partir de l’heure suivante et au plus une fois par heure.
- `SimulationEngine.cs` bloque la capture et le départ en file pour le renfort de province qui attend. Il bloque aussi le départ en file d’une division admise pendant l’engagement préparé. Un ordre de retrait volontaire de province remplace la file après le départ effectif du premier segment.
- Sur liaison, le renfort attend au point de contact. Pendant l’attente, la progression, la finalisation et les nouvelles rencontres sont suspendues pour cette division. L’admission ou la disparition du contact lève l’attente. Un trajet déjà achevé peut se finaliser sans débit supplémentaire.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `ReinforcementIsPlacedBeforeItsFirstTacticalHour` (province et liaison) | Vérifier le départ réel, la provenance, la pose complète, la prise en compte à H+1 et le segment suivant maintenu en file en province. |
| `WaitingProvinceReinforcementRetriesNextHourWithArrivalRole` | Rendre un homme au renfort, vérifier qu’il attend jusqu’à l’heure suivante et qu’il est admis avec le contexte d’arrivée conservé. |
| `WaitingProvinceReinforcementDoesNotCaptureRetroactivelyAtClosure` | Lever l’attente à la clôture en province sans rejouer la capture du tick d’arrivée. |
| `WaitingReinforcementIsReleasedWhenHostilityEnds` | Lever l’attente devenue caduque alors que l’engagement continue entre les autres pays. |
| `TransitWaitKeepsItsContactAndExcludesNewMeetings` | Vérifier le contact, le carburant, la pause, les ordres en liaison, l’exclusion des nouvelles rencontres et la relance auprès de l’engagement retenu. |
| `CompletedTransitWaitFinalizesWithoutExtraFuelAtClosure` | Vérifier l’attente à 100 % et la finalisation après clôture sans nouveau débit. |
| `ProvinceWaitWithdrawalCommitsOnlyOnAnEffectiveDeparture` (deux API) | Vérifier le maintien de la file et de l’attente après échec, puis le départ et les étapes restantes après un ordre valide. |
| `TacticalAttachmentWithoutPlacementContextKeepsReinforcementWaiting` (deux modes) | Vérifier l’attente avec un rattachement manuel ou un orchestrateur enregistré seul. |
| `PerceptionAcceptsDeploymentAddedByAdmission` (deux rôles) | Vérifier la perception de H+1 et, dans le témoin en première ligne, une localisation qui désigne exactement le nouveau déploiement. |

# COMMIT 51d746061823125ab4efe9394f3475d8ce6717a5 #
### Champ de bataille — Complément horaire d’exposition

Les compagnies qui tiennent la première ligne peuvent remplacer des exposés avant le tir suivant en puisant dans leur réserve interne. En un seul lot de huit fichiers, documents et journal compris, par exception à la limite habituelle de six.

**Règle et modifications**

- `TacticalPersonnelExposure.cs` porte la cible commune au déploiement initial et au complément. Elle vaut le quart inférieur de l’effectif courant, avec un minimum d’un pour une compagnie non vide. `EngagementBattleBuilder.cs` appelle ce calcul lors du placement.
- `TacticalHourlyCombatOrchestrator.cs` applique le complément chaque heure après les mouvements et la préparation des contacts mobiles, avant les ordres de tir. Seules les compagnies en première ligne, hors transit, sans déroute et dont la répartition est enregistrée y sont éligibles.
- Au-dessous de la cible, le moteur transfère les hommes manquants de la réserve interne dans la limite de celle-ci. Une compagnie à la cible ou au-dessus conserve sa répartition. Le transfert préserve les hommes à l’abri, la profondeur et l’effectif physique de la compagnie.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `TargetExposureUsesTheFloorQuarterWithABoundedMinimum` (6 cas) | Vérifier le quart inférieur, le minimum et le plafonnement pour une compagnie vide. |
| `OnlyRecordedExposureIsCompletedBeforeFirstFireOrders` (2 cas) | Distinguer une répartition implicite d’un enregistrement de mêmes valeurs et vérifier le tir dès le premier cycle. |
| `ExposureAfterPartialOrTotalLossIsCompletedBeforeTheNextFire` (2 cas) | Après 24 ou 25 tués, vérifier les effectifs réels et l’exposition prise en compte par le tir suivant. |
| `ExposureCompletionUsesOnlyReserveAndDoesNotLowerExposure` (4 cas) | Vérifier la réserve insuffisante ou vide, les cas à la cible et au-dessus, ainsi que l’abri, la profondeur et l’effectif physique. |
| `ExposureCompletionRequiresAnEligibleFrontLineCompany` (4 cas) | Écarter séparément le soutien, la réserve, le transit et la déroute. |
| `ExposureComplementAppliesAfterMovementArrival` | Vérifier qu’une arrivée réelle réglée à dix exposés débouche sur vingt-cinq exposés dans le même cycle. |

# COMMIT 3937ddd0d6e9ba8b87f8e205e2417edc9e724b54 #
### Champ de bataille — Ligne de feu, abri et profondeur sous protection partielle

Une compagnie peut puiser dans sa réserve pour reconstituer sa ligne de feu au quart de son effectif courant. Le tir direct distingue désormais les hommes en ligne, à l’abri et en réserve. Le créateur a approuvé ce changement en un seul lot de quatorze fichiers, par exception explicite à la limite habituelle de six.

**Règle et modifications**

- Seule la ligne de feu sert les armes. Elle garde sa probabilité et sa graine de tirage historiques. Se protéger ne réduit pas le nombre d’armes que le tireur engage.
- L’abri partage l’emprise de la ligne. Le moteur calcule son occupation, puis lui applique l’interception. La réserve occupe une bande arrière sur le même front. Sa probabilité dépend de la part de coups qui reste dans le front, de la probabilité d’avoir échappé aux contacts des deux premiers groupes, de son occupation et du défilement.
- Les trois tirages binomiaux successifs utilisent des graines distinctes et au plus un contact par coup. L’interception et le défilement admettent zéro et excluent un. Les facteurs de posture sont strictement positifs. Les valeurs d’abri et de profondeur sont provisoires.
- Le moteur calcule les pertes par groupe, valide le lot à partir des répartitions au tir, débite l’effectif physique une seule fois et réconcilie chaque groupe avec ses propres pertes. Le complément suivant puise dans la réserve restante.

**Tests ajoutés et raison d’être**

| Témoin | Raison d’être |
| --- | --- |
| Bornes de défense et circonstances de tir identiques | Vérifier qu’un couvert à 90 % divise la probabilité en ligne par dix et qu’un tireur protégé engage autant d’armes. |
| Abri et réserve sans ligne de feu | Vérifier séparément que ces deux groupes restent touchables. |
| Profondeur à 300 m et cible décentrée | Vérifier que la réserve reste accessible dans les conditions ordinaires du jeu et que le modèle applique la proportion latérale. |
| 33 hommes par groupe, réglages par défaut | Vérifier les probabilités d’abri et de réserve et le risque supérieur en ligne. |
| Défilement renforcé et tir à la graine 42 | Vérifier l’effet du défilement, l’ordre des tirages, l’invariance de la ligne et la limite d’un contact par coup. |
| Bilan des trois groupes et graine fixe | Vérifier le déterminisme des effets, le débit physique unique et l’imputation à chaque groupe. |
| Répartition modifiée après le tir ou bilan invalide | Vérifier que le moteur rejette le lot de pertes avant tout débit. |
| Complément horaire après des pertes en réserve | Vérifier que le complément utilise les seuls réservistes survivants. Les témoins d’usure partielle et totale isolent les pertes en ligne. |

# COMMIT 1aa5be72c166e32c0cc80f49cf079310f468e3cd #
### Champ de bataille — Engagement d’une compagnie de réserve du bataillon

Une bataille tactique préparée peut activer l’engagement d’une compagnie de réserve en fournissant un profil de mouvement lors de son rattachement. Le scénario indique le secteur à tenir. Le bataillon peut alors faire partir une compagnie de sa propre réserve et le moteur la suit jusqu’à son arrivée.

**Règle et modifications**

- Le profil facultatif passe de `AttachPreparedTacticalBattle` aux réglages de l’orchestrateur enregistré. Sa présence active le mouvement de réaction et l’approbation automatique des renforts. Les appels sans profil conservent les réglages habituels.
- Le cycle horaire utilise la demande, l’approbation et le mouvement existants. La compagnie approuvée conserve son déploiement et son bataillon. Elle passe en première ligne à l’arrivée dans le secteur demandé.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled` (sans profil) | Observer la demande réelle et vérifier que le déploiement reste en réserve, dans son secteur d’origine. |
| `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled` (avec profil) | Vérifier que le tick approuve la demande pour la réserve du même bataillon, puis fait arriver le même déploiement en première ligne au tick suivant. |

# COMMIT #
### Organisation des troupes — Rattachement des régiments

Une division peut recevoir un régiment assemblé avec ses bataillons. Le cas de référence reprend les trois bataillons du régiment d’infanterie américain de 1944. Le scénario définit la composition du régiment.

**Règle et modifications**

- `Regiment` relie ses bataillons. Son rattachement à une division fixe sa liste de bataillons.
- La division valide le régiment et tous les identifiants avant de le rattacher. Elle expose une vue en lecture seule de l’ensemble de ses bataillons, directs ou régimentaires, dans l’ordre des rattachements.
- Chaque bataillon remonte vers son régiment et vers sa division selon son rattachement. Les compagnies et leurs inventaires restent les objets utilisés par les totaux et l’index des pertes.

**Tests ajoutés et raison d’être**

| Témoin | Raison d’être |
| --- | --- |
| Construction et trois bataillons de référence | Vérifier les métadonnées, les parents par référence et l’ordre de la vue divisionnaire. |
| Parents exclusifs et identifiants | Refuser le double rattachement et les doublons à l’échelle prévue. |
| Rattachement d’un lot contenant une collision | Vérifier le refus atomique face à un bataillon direct ou régimentaire et la possibilité de rattacher ensuite le régiment ailleurs. |
| Assemblage et activation | Refuser un régiment vide, figer le régiment une fois rattaché et préserver le gel après activation des ressources hiérarchiques. |
| Ressources et pertes | Vérifier le parcours des mêmes compagnies, avec et sans régiment, dans les deux modes de ressources. |

# COMMIT feb55be94aa5ea8f2d5ea46dd7e92cd1135fdbc2 #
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

# COMMIT ee7d2d57d642fbd38a4bd3dfd5c67eb819724d60 #
### Renseignement — Affectation d’un opérateur radio au régiment

Un scénario peut affecter au nœud du régiment une compagnie de transmissions ou de quartier général issue de ce régiment. Quand le contrôle physique est actif, la radio du régiment dépend des ressources de cette compagnie.

**Règle et modifications**

- Dans `TacticalCommunicationNetwork.ValidateAssignment`, le cas `Regiment` compare par référence le `ParentRegiment` du bataillon de l’opérateur au régiment du nœud. Les types admis sont `Signals` et `Headquarters`. Le contrôle précède le remplacement d’une affectation déjà enregistrée.
- `BindRadioOperator` enregistre la compagnie physique dans le dictionnaire `_radioOperators`. `Attach` réutilise la surveillance de ses pools de personnel et de radios dans `_radioWatches`. Ainsi, plusieurs nœuds liés à une même compagnie observent les mêmes ressources.
- Avec le contrôle physique actif, `IsPhysicallyAvailable` demande deux extrémités prêtes pour une liaison radio. `HasUsableRadio` lit les effectifs et les radios disponibles. Quand l’un de ces stocks passe à zéro ou redevient positif et change la disponibilité, `OnOperatorResourcesChanged` incrémente `Version`.
- `TacticalMessageRouter` utilise cette version pour actualiser son cache de trajets. Dans le scénario de test, le routeur retient la liaison par messager vers le même nœud régimentaire après la perte du service radio. Le rapport suivant garde donc son destinataire et arrive selon le délai de cette liaison.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `RegimentalRadioUsesAnOperatorFromAnotherBattalionOfItsRegiment` (deux cas) | Vérifier les deux types admis, l’activation explicite du service et l’intégrité des stocks lors de l’affectation. |
| `InvalidRegimentalOperatorsDoNotReplaceAnExistingBinding` | Vérifier le refus de l’infanterie du régiment, d’une compagnie d’un autre régiment de la même division et d’un régiment étranger au même identifiant. |
| `LosingRegimentalRadioOrOperatorsShiftsLaterReportsToTheCourier` (deux cas) | Vérifier le premier trajet par radio, les effets des pertes sur les stocks et le cache, l’arrivée du rapport suivant par messager et le retour de la radio après rétablissement du service. |

# COMMIT 06cd32c9bada54f077e8810bfac8240fccc7ca1c #
### Combat — Visibilité en lisière boisée (Retravail de la mécanique de terrain)

Une même compagnie peut être localisée depuis la lisière et rester hors de vue depuis l’autre côté du bois. Sur une pente, la vue dépend aussi de la hauteur du regard au-dessus du feuillage. Le contact localisé se rapporte à la partie du front que l’observateur a effectivement vue.

**Règle et modifications**

- `TacticalDetectionSystem.TryDetect` examine le centre et les extrémités du front. Pour chaque point à portée et dans le champ visuel, `HasClearSight` interroge d’abord `TacticalSightEvaluator.EvaluatePoints`. Le relief, les obstacles du scénario et le couvert intermédiaire peuvent arrêter le regard à ce stade.
- Sur une carte de province, `TacticalTerrainSurface.FindCell` retrouve les deux cases occupées par les extrémités du rayon. Pour chaque extrémité boisée, `WoodedEndFraction` projette le rayon sur les trois axes perpendiculaires aux côtés de l’hexagone. La première sortie délimite la portion boisée. Les intervalles contigus ou superposés sont réunis.
- `DepthBelowCanopy` lit le sol interpolé aux bornes de tranches de 25 m au plus. Il compare le rayon au sommet du feuillage. Quand le regard franchit ce sommet pendant une tranche, une interpolation donne la fraction de longueur parcourue sous les bois. La somme est une distance horizontale.
- `TacticalDetectionProfile.MaxVisibleWoodDepthMeters` fixe la profondeur visible, avec un seuil inclusif de 30 m par défaut, à calibrer. Le constructeur historique délègue à la surcharge qui accepte le réglage de scénario.
- La détection reprend les positions à chaque passe. Elle peut donc retrouver une cible sortie du bois et rapporter le secteur d’une extrémité visible. Un contact uniquement acoustique conserve le niveau suspecté et une position inconnue.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `SameTarget_IsLocatedOnlyFromTheNearWoodlandEdge` | Distinguer les deux regards vers la même compagnie à distance égale. |
| `VisibleFrontEnd_ReportsTheClearingSector` | Localiser le secteur de l’extrémité dégagée quand le centre est masqué. |
| `SameWoodedCell_CountsOnlyTheDistanceBetweenTheUnits` | Compter une case commune une fois et vérifier la borne de 30 m. |
| `DistinctEndCells_AddTheirWoodedLengths` | Additionner deux portions courtes, contiguës ou séparées par une clairière. |
| `MovingOutOfTheWood_ChangesTheNextObservation` | Relire la position après l’arrivée du déplacement, à l’heure suivante. |
| `FiringInsideTheWood_IsHeardWithoutAVisualLocation` | Conserver le contact suspecté d’une cible audible masquée par les bois. |
| `WoodedSlope_AccountsForBothCanopyAndTerrain` | Distinguer le passage partiel dans le feuillage de l’obstruction d’une crête, avec un témoin en terrain ouvert. |
| `InvalidWoodDepthIsRejected` et `ScenarioCanSetTheVisibleWoodDepth` | Valider le réglage du scénario et vérifier son effet sur la détection. |
| `ObliqueEdge_UsesTheActualSideOfTheHexagon` | Vérifier les quatre orientations obliques de la lisière. |

**Correctifs Post build et tests**

- Le premier montage de sortie du bois déplaçait le point sur la carte alors que le déploiement conservait son ancien secteur. `MovingOutOfTheWood_ChangesTheNextObservation` appelle désormais `ApplyMovementArrival` après `RelocateCompany`, comme l’exécution d’un déplacement. Le rapport de l’heure suivante désigne alors la clairière.
- Les deux bois contigus du premier test formaient un seul intervalle. Une mutation qui gardait uniquement la plus longue de deux portions disjointes passait donc ce test. Un cas supplémentaire de `DistinctEndCells_AddTheirWoodedLengths` sépare deux portions boisées de 20 m par une case ouverte. Leur somme doit masquer la cible au seuil de 30 m.
- Deux témoins complètent `WoodedSlope_AccountsForBothCanopyAndTerrain`. Le plateau de 172 m distingue le franchissement interpolé du feuillage d’un simple contrôle au milieu de la tranche. La crête en terrain ouvert isole l’obstruction du sol.


# COMMIT 93eac942f520885748c97780be688f30e36dadbe #
### Combat — Entrée des renforts par leur bord d’origine

Une division qui arrive dans une province où une bataille tactique de province est déjà ouverte rejoint la carte de cette bataille du côté d’où elle vient. Quand les places accessibles par ce bord ne suffisent pas, la division attend avec toutes ses compagnies.

**Règle et modifications**

- `EngagementSystem.TryAdmitReinforcement` transmet `Division.EnteredFrom` à `EngagementBattleBuilder.TryPrepareReinforcement` quand il traite une arrivée dans un engagement de province. La relance reprend le contexte de la première tentative.
- `TryPrepareReinforcement` vérifie la référence de la province voisine, puis lit ses cases avec `ProvinceHexGrid.GetBorderCells`. Il parcourt les cases de la carte de bataille dans leur ordre et réserve localement les centres du bord d’origine. Pour une division déjà présente, il reprend les places dans l’arrière de son camp.
- Si le bord est absent ou qu’il manque un centre libre, la préparation est refusée en bloc. L’`EngagementSystem` maintient l’attente et déploie les compagnies de réserve dans la bataille existante dès qu’un plan complet est possible.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `ProvinceReinforcementUsesTheBorderItActuallyCrossed` (deux cas) | Vérifier qu’une vraie arrivée par chacun des deux bords rejoint la même bataille et utilise les cases du bon bord dans l’ordre prévu. |
| `ProvinceReinforcementWithNoMappedBorderWaitsWithoutPartialAdmission` | Vérifier qu’un bord absent déclenche l’attente et laisse la division entière hors de la bataille. |
| `ProvinceReinforcementWaitsForItsWholeLotThenRetriesTheSameBorder` | Vérifier qu’une case libre sur deux ne suffit pas et que la relance pose les deux compagnies sur le bord d’origine. |

# COMMIT 4c5fed99310c501fb947def6e02c9d922f6589c4 #
### Combat — Une carte de bataille à cheval sur deux provinces

Un scénario peut maintenant créer une carte commune avec deux bandes de provinces. Le même itinéraire peut partir d’une province et se terminer dans l’autre.

**Règle et modifications**

Le scénario choisit une profondeur sur le bord est d’une grille et sur le bord ouest de l’autre. `CrossProvinceBattlefieldLayout.Build` exige deux provinces distinctes et des grilles de même hauteur. Il recopie les bandes dans un seul repère hexagonal en gardant le terrain, l’altitude, le couvert et les bords intérieurs de rivière avec ou sans pont. Les liaisons à la jonction sont ouvertes.

`TacticalBattlefieldBuilder.Build` transforme la grille locale en secteurs et en liaisons. `DefineGeometry` reprend la géométrie existante, qui interpole le sol entre les centres des cases des deux provinces. `GetSector` et `GetSource` convertissent la paire province et indice source en secteur de la carte et inversement. Deux cases de même indice peuvent ainsi garder des terrains et des altitudes différents. `TacticalRouteFinder` utilise le même graphe pour les trajets locaux et traversants. La province du premier contact reste celle fixée par l’engagement du scénario.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `SameLocalCellIndexKeepsItsOwnSourceAndTerrain` | Distinguer deux indices identiques en conservant la provenance, le terrain, les éléments et l’altitude. |
| `CrossingRouteUsesTheCorrectNeighborInBothDirections` | Vérifier les traversées horizontales et diagonales et la distance d’une liaison. |
| `EvenWestRowHasNoDiagonalToOddEastRowAndRouteIsStable` | Vérifier l’absence de faux voisin et le choix reproductible à distance égale. |
| `RiversAndBridgesStayOnInternalEdgesAndTheJoinIsOpen` | Vérifier les rivières et les ponts internes, ainsi que l’ouverture de la frontière. |
| `GroundInterpolatesAcrossTheJoinWithoutChangingTheContactProvince` | Vérifier l’altitude entre les centres et l’identité de la province du contact. |
| `RejectsInvalidWidthsMismatchedHeightsAndDuplicateProvinceIdentities` | Refuser les bandes ou les grilles incompatibles. |
| `RejectsUnknownOrExcludedCellsAndForeignSectorWithSameIdentifier` | Contrôler les indices d’origine et l’appartenance des secteurs par référence. |

# COMMIT 33f8dbe170f93e96d3c794bda7eeb99dace058ba #
### Client — Une bataille de province pas à pas

La fenêtre de démonstration tactique peut maintenant ouvrir un scénario autonome. On peut avancer d’une heure et inspecter les formations déployées et le travail du contrôle de terrain.

**Règle et modifications**

`TacticalDemoScenario.CreateProvincePlaytest` crée les deux divisions hiérarchiques du scénario et demande au `ProvinceBattlefieldGridCache` la grille de la province. Le générateur utilise la graine du scénario et remplit les 18 000 hexagones du cadre standard. `EngagementBattleBuilder.TryBuild` calcule le déploiement avec la diplomatie de la session. La surcharge publique d’`EngagementSystem.AttachPreparedTacticalBattle` réutilise le rattachement explicite et rend accessible la jauge de contrôle de cette bataille.

`ProvincePlaytest.Advance` appelle `SimulationEngine.Tick`. `TacticalBattleWindow` recapture ensuite les secteurs et les compagnies et affiche l’état de la jauge actualisée par le moteur. L’inspecteur de débogage liste les secteurs qui contiennent des déploiements. Le bouton **Recommencer** appelle de nouveau la fabrique de scénario, ce qui régénère le même terrain et les mêmes déploiements avec une horloge et une jauge neuves.

**Tests ajoutés et raison d’être**

| Recette | Raison d’être |
| --- | --- |
| Ouverture et taille du scénario | Vérifier que la fenêtre ouvre la bataille et que le moteur reçoit la grille complète de 125 × 144 cases. |
| Pas horaire et lecture de la jauge | Vérifier qu’un clic exécute une heure de simulation et que l’inspecteur lit le résultat du contrôle. |
| Instantané et sélection | Vérifier que les détails se fondent sur un nouvel état après le tick et conservent le secteur inspecté. |
| Redémarrage | Vérifier que le scénario retrouve le terrain, les déploiements et l’heure de départ. |

**Correctifs Post build et tests**

La compilation du client a signalé `CS1061` sur l’appel à `AttachPreparedTacticalBattle`. La surcharge avec `out TacticalBattlefieldControlGauge` doit être publique pour que l’appel depuis `WoF.Client` soit accessible. Le correctif rétablit le mot-clé `public` prévu dans le bloc moteur.

# COMMIT 7ee74d93c9d40a29eac59edfaac7143f46bb6ae1 #
### Combat — Un premier ordre d’avance

Un scénario peut maintenant confier à un bataillon un déplacement de compagnie vers un secteur désigné. La compagnie progresse au pas horaire et conserve son rattachement.

**Règle et modifications**

`TacticalHourlyCombatOrchestrator.TryOrderAdvance` transmet la demande à `TacticalReactionExecutionState` quand un profil de mouvement est présent. L’heure de l’ordre correspond à l’ouverture ou à la dernière heure achevée. L’état vérifie par référence que la compagnie déployée appartient bien au bataillon et que la destination appartient au champ de bataille.

`FindGeometricRoute` réutilise `TacticalRouteFinder` et les secteurs avec une géométrie. `EnqueueMovement` prépare toutes les données d’arrivée avant de marquer la compagnie en transit. La première progression a lieu au tick suivant. L’acceptation ferme la possibilité d’un autre ordre d’avance dans cette bataille. Un refus sans trajet laisse cette possibilité ouverte. L’avance et les réactions partagent l’enregistrement et l’exécution du déplacement.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvanceOrderMakesTheSameCompanyProgressUntilArrival` | Vérifier le départ, les positions intermédiaires, l’arrivée et l’identité de la compagnie, puis le refus d’une deuxième avance. |
| `AdvanceWithoutRouteLeavesTheCompanyAndOrderSlotUnchanged` | Vérifier qu’un secteur isolé ne provoque aucune mutation et qu’un trajet valable peut ensuite être accepté. |
| `AdvanceRequiresAnEnabledMovementProfile` | Vérifier le refus quand le scénario laisse le mouvement désactivé. |
| `AdvanceRejectsARequestFromAnotherBattalion` | Contrôler le rattachement au bataillon émetteur. |
| `AdvanceRequiresTheActualDeploymentAndDestination` | Vérifier l’appartenance de la compagnie déployée et de la destination. |
| `AdvanceLeavesTheOrderSlotAvailableWhileTheCompanyIsRouted` | Vérifier le refus en déroute et la possibilité d’un ordre après ralliement. |
| `AdvanceRequiresTheCurrentBattleHour` | Vérifier le refus d’un ordre daté du passé ou du futur et l’acceptation à l’heure courante. |

# COMMIT 195e78c04faefda4b23a14279d4da9d63c4a4533 #
### Combat — De la division au bataillon, via le régiment

Un scénario peut maintenant faire descendre un ordre d’avance de la division vers un bataillon par son régiment. Les deux destinataires ont chacun leur minute de réception.

**Règle et modifications**

`TacticalRegimentalOrderRelay.Issue` vérifie les rattachements et l’appartenance du secteur au champ de bataille par référence. Le relais utilise `TacticalMessageRouter` pour faire parvenir le paquet au régiment. `Step` traite les liaisons arrivées à échéance et vérifie leur disponibilité. À la remise au régiment, le relais enregistre la minute, désigne le bataillon comme destinataire et calcule le trajet suivant à partir de cette minute, même lors d’un rattrapage.

Le relais trie les échéances égales par l’ordre de mise en file. Il ajoute la réception à la file du bataillon destinataire, qui retire son ordre avec `TakeReceived`. Une rupture de transmission arrête l’envoi et conserve la trace d’une remise déjà faite au régiment. Le raccordement au moteur de déplacement viendra dans un autre lot.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `OrderReachesEachRecipientAtItsScheduledMinute` | Vérifier les deux dates, au pas exact et en rattrapage, ainsi que la remise au seul bataillon destinataire. |
| `TransitThroughTheBattalionDoesNotDeliverTheOrder` | Distinguer le passage physique par le bataillon de sa réception après le régiment. |
| `InterruptedLinkDropsTheOrderDespiteTheDirectShortcut` | Vérifier qu’une coupure de l’un des deux trajets interrompt l’envoi, même avec un lien direct. |
| `MissingFirstRoutePreventsIssue` et `MissingSecondRoutePreservesOnlyTheRegimentReceipt` | Vérifier le refus à l’émission et la conservation de la remise au régiment si le second trajet manque. |
| `ReceiptCanBeTakenOnceAndTheSameOrderCannotBeIssuedAgain` | Vérifier le retrait unique et le refus d’une deuxième émission du même ordre. |
| `DistinctOrdersDueAtTheSameMinuteKeepTheirIssueOrder` | Vérifier le départage stable d’ordres distincts de même contenu. |
| `OrderRequiresTheActualDivisionRegimentAndBattalionChain` et `OrderRequiresTheActualSectorOfThisBattlefield` | Vérifier les rattachements et le secteur malgré des numéros identiques. |
| `CommunicationUsesMinutesAtOrAfterTheBattleAndLastStep` | Vérifier l’ouverture de la bataille et la progression du temps des transmissions. |

**Correctifs Post build et tests**

La mutation inversant les échéances égales survivait avec deux inversions successives, une à chaque étape de remise. Le test `OrdersWithDifferentRegimentReceiptsKeepTheirOrderAtACommonBattalionDeadline` utilise deux minutes de réception au régiment et une seule échéance commune au bataillon. Il vérifie ainsi le départage de la file à la remise finale.

# COMMIT cfbacca413fc97192982061d2fe3aa6fe5ec99a8 #
### Combat — De l’ordre reçu à la première avance

Le scénario suit désormais le même ordre de la division jusqu’au premier déplacement de la compagnie du bataillon désignée par le scénario. Il conserve les deux dates de remise et permet de distinguer la mise en transit du premier changement de position.

**Règle et modifications**

Le scénario appelle `TacticalRegimentalOrderRelay.ProcessNextAdvance` à l’ouverture ou après le retour du tick. Il fournit l’orchestrateur, le bataillon destinataire et le déploiement choisi. Le relais vérifie l’identité de la bataille active, puis `TacticalBattle.ContainsDeployment` et le rattachement physique de la compagnie par référence. Une erreur de configuration laisse la réception en file.

Le relais lit l’heure de `TacticalHourlyCombatOrchestrator.LastResult` ou l’heure d’ouverture. Il appelle `Step` jusqu’à la minute correspondante, frontière incluse. Une remise à la minute 78 ou 120 permet ainsi un enregistrement à H2, avec un premier mouvement à H3. Une remise à la minute 121 attend H3 et le premier mouvement passe à H4.

`TakeReceived` retire au plus une réception du bataillon. Le relais transmet son secteur, la compagnie désignée et l’heure de traitement à `TryOrderAdvance`. Le résultat `TacticalReceivedAdvanceResult` associe la réception originale au déploiement et à la décision. Une absence de réception donne un résultat nul. Un mouvement refusé laisse une décision consultable par l’appelant et consomme la réception. Une nouvelle tentative exige un nouvel ordre.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `ReceivedAdvanceMovesOnlyTheDesignatedCompanyOnTheNextTick` | Suivre l’ordre et la deuxième compagnie aux minutes 78, 119, 120 et 121, jusqu’au premier rapprochement du secteur. |
| `ReceivedAdvanceConsumesOnlyTheRefusedOrderBeforeANewDestination` | Traiter à H3 deux ordres déjà livrés, refuser le secteur isolé puis accepter le nouvel ordre sans antidater son traitement. |
| `ReceivedAdvanceIsConsumedWhenMovementIsDisabled` | Distinguer une tentative refusée d’une file vide, sans nouvelle tentative. |
| `ReceivedAdvanceWaitsForTheCorrectBattleAndCompany` | Corriger une erreur de bataille, de bataillon homonyme ou de déploiement et retrouver l’ordre intact. |
| `ReceivedAdvanceIsNotTakenAfterTheEngagementEnds` | Garder une réception déjà livrée quand l’engagement se termine avant la décision. |
| `ReceivedAdvanceRequiresDeliveryBeyondTheRegiment` | Vérifier qu’une coupure du dernier trajet empêche la mise en transit malgré la remise au régiment. |

**Correctifs Post build et tests**

Le premier essai du témoin attendait 80 m à vol d’oiseau. La deuxième compagnie part à 20 m de l’axe et le moteur applique le budget de 80 m à la liaison de 200 m avant d’interpoler sa position. Le témoin vérifie donc qu’elle reste immobile à l’enregistrement puis se rapproche du secteur au tick suivant, tandis que l’autre compagnie reste en place. La règle de déplacement est inchangée.

# COMMIT af4cbd0b159932110b367754446edb1015fc65b7 #
### Combat — Exécution d’un ordre d’avance sur une bataille de province préparée

Une compagnie déployée sur la grille d’une province peut recevoir un ordre de déplacement alors que son bataillon demande un renfort ailleurs. Le scénario peut réserver cette compagnie à l’ordre transmis par le régiment.

**Règle et modifications**

La surcharge interne de `EngagementSystem.AttachPreparedTacticalBattle` reçoit le choix `allowAutomaticReinforcements`. La surcharge privée le transmet avec le profil de mouvement à `TacticalHourlyCombatSettings.CreateDefault`. Sans profil, le mouvement et les renforts automatiques restent désactivés. Avec un profil, l’approbation automatique reste autorisée par défaut. Le scénario peut la désactiver tout en conservant la capacité de mouvement.

`TacticalHourlyCombatOrchestrator` peut ainsi créer l’état d’exécution des mouvements sans créer la commande automatique des renforts. Les réactions du bataillon continuent à produire leurs demandes. Une demande ne suffit alors plus à mettre la réserve en transit. Le scénario appelle `TacticalRegimentalOrderRelay.ProcessNextAdvance` après le tick et désigne le déploiement qui doit rejoindre le secteur reçu.

`EngagementBattleTestScenario` peut rattacher le bataillon de la première division à un régiment avant l’activation des ressources hiérarchiques. Dans les tests de rattachement, `SetCriticalSector` reproduit le même besoin de renfort dans les trois configurations. Le nouveau témoin suit la compagnie sur la grille générée, à raison d’une liaison par tick, et vérifie chaque secteur traversé jusqu’à l’arrivée. La compagnie conserve son rôle de réserve et son bataillon physique.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `PreparedBattleMovesReserveOnlyOnReceivedOrder` | Vérifier qu’une demande de renfort laisse la réserve disponible, puis que cette compagnie suit l’ordre reçu vers un autre secteur, case par case. |
| `PreparedBattleEngagesItsBattalionReserveOnlyWhenEnabled` (deux cas existants conservés) | Vérifier sur la même situation que la configuration standard laisse la réserve sur place et que le profil seul permet toujours son engagement automatique. |

# COMMIT 5ec885e15af3f581e3a875ef30dd7ddb2f5dfdce #
### Client — Suivre une avance dans la démo tactique Avalonia

Dans la bataille de province, la vue Débogage suit une compagnie d’Azur depuis l’émission d’un ordre par la division jusqu’à son arrivée. Le choix d’un autre secteur dans la liste reste indépendant de la compagnie suivie.

**Règle et modifications**

`TacticalDemoScenario.CreateProvincePlaytest` rattache les bataillons d’Azur à un régiment et confie la préparation à `TacticalAdvancePlaytest`. Cette classe du moteur reprend les responsabilités de l’ancien `ProvincePlaytest` imbriqué dans le client. Elle conserve l’accès à l’heure, à la jauge et à l’instantané de la bataille. Elle désigne une compagnie de réserve du premier bataillon et un secteur voisin de son front. Le profil de la démo permet de suivre une liaison par heure, sans approbation automatique des renforts.

`Advance` exécute un tick du moteur. À H2, le relais émet un ordre vers le régiment, puis le bataillon. Après le tick H3, `ProcessNextAdvance` fournit les deux minutes de remise et la décision. Le scénario retrouve l’ordre de mouvement par référence au déploiement. `ReadMovement` observe la position dans la carte, le secteur atteint et la fin effective de ce mouvement. Une interruption conserve la dernière position observée et laisse l’heure d’arrivée vide.

`TacticalAdvanceSnapshot` contient des valeurs et un trajet en lecture seule. `TacticalBattleWindow.ShowAdvance` présente la formation et la chronologie. `RouteView` projette les points en mètres avec une échelle commune aux deux axes et le nord en haut. Le parcours effectué apparaît en trait plein et la suite en pointillés. Le marqueur utilise la position fournie par le moteur. Le redémarrage libère le réseau précédent et recrée la bataille à H0. La fermeture libère aussi le réseau.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestTracksTheActualCompanyUntilArrival` | Distinguer les dates de transmission, l’enregistrement et le premier pas, puis comparer chaque position à celle du déploiement physique et conserver l’arrivée au tick suivant. |
| `AdvancePlaytestDoesNotDrawARouteForARefusedOrder` | Vérifier qu’une compagnie en déroute donne un refus après réception sans trajet ni déplacement. |
| `AdvancePlaytestDistinguishesAStoppedCompanyFromArrival` | Vérifier qu’une compagnie devenue indisponible en transit ne donne aucune fausse arrivée. |
| Recette Avalonia en copie | Contrôler les clics, les dates, le rendu du trajet, la sélection indépendante, le redémarrage et le rejeu. |

**Correctifs Post build et tests**

Le témoin d’interruption rendait la compagnie indisponible en vidant son effectif physique tout en conservant la répartition tactique antérieure. Le contrôle de cohérence bloquait alors le tick avant la lecture du mouvement. Le test relève la profondeur initiale puis met aussi à zéro les trois groupes avec `PersonnelExposure.Set`. Le moteur peut ainsi signaler l’interruption réelle. Les règles de mouvement restent inchangées.

La recette de rendu a aussi conduit à raccourcir la légende du trajet et à n’afficher qu’une fois le secteur atteint à l’arrivée.

# COMMIT e7925536d0cd7cef4806b49cf4bb53b50601f1b8 #
### Client — Afficher le terrain local autour de l’avance

La démo de province permet de situer la compagnie sur le relief dès l’ouverture. On peut suivre son déplacement par rapport aux bois et à la limite du champ pendant toute l’avance.

**Règle et modifications**

`TacticalAdvancePlaytest` crée un `TacticalLocalTerrain` sur la grille de la préparation. Sa méthode `Sample` vérifie d’abord l’appartenance du point à la province avec `TryGetCellAt`. Ce contrôle est nécessaire car `TryGetGroundElevation` peut encore interpoler le sol au-delà de la dernière case. Chaque point valide fournit un `TacticalGroundSample` avec l’altitude interpolée et la présence de bois lue dans `TerrainCellFeature.Woods`. La grille reste privée.

`TacticalBattleWindow.ShowAdvance` transmet cette lecture du terrain et l’instantané de la compagnie à `RouteView`. Dans `DrawTerrain`, la transformation inverse de celle du trajet donne la position en mètres de chaque pixel visible. Le relief est teinté selon les altitudes locales, les bois apparaissent en vert et les points hors province restent transparents. Le tracé, les marqueurs et les repères sont dessinés par-dessus. Le redémarrage reprend le terrain de la nouvelle préparation.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestTerrainFollowsTheSlopeBetweenRoutePoints` | Vérifier le relief entre deux centres sur les liaisons du trajet enregistré. |
| `AdvancePlaytestTerrainDistinguishesWoodsFromOpenGround` | Comparer les deux côtés d’une lisière de la province générée. |
| `AdvancePlaytestTerrainStopsAtTheProvinceEdge` | Laisser vide un point extérieur dont l’altitude reste interpolable. |
| Recette Avalonia en copie | Contrôler le sens du nord, la position du bord, les teintes et la stabilité du terrain pendant le trajet et au redémarrage. |

**Correctifs Post build et tests**

Le premier rendu laissait apparaître un contour hexagonal dans la clairière. `DrawTerrain` adoucit la lisière en tenant compte des échantillons voisins pour calculer la teinte. Des courbes tous les 2 m rendent la pente plus lisible. La recette contrôle la distinction entre la clairière et le bois ainsi que la présence de ces courbes. Le calcul du sol et le couvert de la simulation restent inchangés.

# COMMIT 06111b2ad8901312187823ebee69dbd38d7dd883 #
### Client — Vue d’ensemble de la bataille provinciale

Dans la démo de province, on peut passer du suivi local de la compagnie à une carte de toute la province. La vue Débogage distingue les deux divisions et permet de retrouver la compagnie suivie à la même heure dans les deux vues.

**Règle et modifications**

`TacticalAdvancePlaytest.CaptureOverview` parcourt les déploiements de la bataille dans leur ordre et lit chaque position avec `TacticalGeometryMap.GetPosition`. Un `TacticalCompanyMarker` conserve le point, l’appartenance à la division qui a donné l’ordre et l’indication de suivi. Les deux comparaisons par référence évitent toute confusion entre les compagnies de même numéro. Chaque `TacticalProvinceSnapshot` possède son propre tableau en lecture seule et les dimensions de la province, bords des cases compris.

Dans `TacticalBattleWindow`, la bascule masque ou réaffiche les contrôles locaux sans recréer le scénario ni avancer l’horloge. `ShowProvince` prépare la carte et sa légende. `RefreshBattle` renouvelle la capture en vue provinciale après un tick ou un redémarrage. La sélection du secteur reste indépendante du suivi.

`RouteView` utilise le même repère pour les points et le terrain. Le cadrage provincial prend les limites de la grille, garde le nord en haut et utilise un repère de 5 km. `DrawTerrain` réduit le voisinage utilisé pour adoucir les bois et espace les courbes de niveau de 10 m dans cette vue. La vue locale conserve son repère de 200 m, ses courbes de 2 m et son trajet détaillé.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestOverviewKeepsBothDivisionsWithRepeatedCompanyIds` | Retrouver chaque déploiement des deux divisions et une seule compagnie suivie malgré les numéros répétés. |
| `AdvancePlaytestOverviewReadsThePointBetweenSectors` | Vérifier qu’une compagnie placée à mi-liaison reste affichée à son point physique. |
| `AdvancePlaytestOverviewMovesOnlyTheTrackedCompanyAndKeepsThePreviousView` | Suivre le premier déplacement à H4, vérifier les autres points et conserver intacte l’image de H3. |
| Recette Avalonia en copie | Contrôler le cadrage, les couleurs, la mise à jour des positions, la bascule et le redémarrage. |

**Correctifs Post build et tests**

Sur le premier rendu, un rayon commun calculé pour deux compagnies distantes de 200 m rendait tous les marqueurs trop petits. `RouteView` réduit désormais le rayon en fonction du voisin le plus proche de chaque compagnie. Le point suivi conserve un bord blanc et un cercle de repérage. La recette vérifie les deux centres et la surface colorée de la paire à H8 dans les deux tailles de fenêtre.

# COMMIT b7c3aca3cabca863c124bd5eef9315cced94fdef #
### Client — Premier affrontement observable Azur–Ambre

Dans Démo Tactique, la rencontre Azur–Ambre ouvre la carte provinciale sur une seconde situation de départ. On peut suivre les échanges heure par heure tout en retrouvant l’avance de la réserve. Le bouton Bataille de province conserve le scénario d’origine.

**Règle et modifications**

La fabrique `TacticalPlaytestFactory` reprend la création de la province et des divisions de `TacticalDemoScenario`. Le client et les tests lancent ainsi le même scénario. Pour la rencontre, la fabrique fournit à `TacticalAdvancePlaytest` la référence de la division Ambre. Après vérification de la préparation, le scénario modifie un seul placement avant le rattachement. La compagnie conserve ses parents et ses ressources. L’objectif de la réserve d’Azur reste identique.

Après chaque tick, `TacticalEncounterHour.Capture` vérifie que le résultat de l’orchestrateur, les événements exécutés et les pertes appliquées portent la même heure. Les compagnies actives sont comptées par référence au sein de leur division. Les tués et les blessés sont rattachés à la compagnie qui subit les pertes. `Division.GetCurrentResourceTotals()` fournit les disponibles après application. La lecture ne modifie aucun effectif.

`TacticalAdvancePlaytest.CaptureOverview` reporte sur chaque marqueur la participation de cette heure. `TacticalBattleWindow.ShowProvince` affiche le bilan par division et `RouteView` repère les compagnies qui ont exécuté une salve ou subi une perte. À H0, les tirets distinguent l’absence de bilan d’une heure calme. La bascule conserve l’heure et Recommencer reprend le scénario choisi.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
| --- | --- |
| `AdvancePlaytestEncounterKeepsTheOriginalAdvanceAsAControl` | Comparer les deux départs et retrouver les deux compagnies de l’échange de H1 sans déplacer la réserve. |
| `AdvancePlaytestEncounterReplaysEachHourAlongsideTheAdvance` | Rejouer la rencontre jusqu’à l’arrivée et comparer les bilans et positions à chaque heure. |
| `AdvancePlaytestEncounterReadsAppliedLossesOnceAndClearsTheNextHour` | Distinguer une compagnie de ses deux événements, lire les pertes du bon côté une seule fois et vérifier l’heure calme qui suit un refus. |
| `AdvancePlaytestEncounterRejectsMixedHours` | Écarter un résultat ou une phase de l’heure précédente. |
| Recette Avalonia en copie | Contrôler les boutons, les deux colonnes, les repères, la bascule et la répétition de la rencontre. |

**Correctifs Post build et tests**

Sur le premier rendu, le losange d’Ambre se confondait avec un point voisin. `RouteView` décale les deux losanges dans des directions différentes et relie chacun à sa compagnie. La recette contrôle leur couleur et leur emplacement dans les deux tailles de fenêtre. Le test du placement utilise directement le prédicat de `Assert.Single` pour lever l’avertissement xUnit2031.

# COMMIT Correctif edb823ad7dfb656af91ae4da17b9d367981687eb # 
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

# COMMIT Correctif (Second) d6469b0dfec70a8b7f5d15e4bc4d5d5c4331a21b #
**Audit Azur–Ambre · A1, A2, A5, A6 et A7 — Réaction et décrochage des bataillons**

La rencontre se poursuivait sans réaction collective visible. Les bataillons n’avaient aucun secteur prioritaire et la démo désactivait l’approbation des renforts. Le correctif distingue l’appel de la réserve, le repli du bataillon dans la province et la retraite de la division qui termine la rencontre.

**Règle et modifications**

`TacticalAdvancePlaytest.PrepareMissions` parcourt les bataillons par référence après le placement d’Ambre. `TacticalBattalionAssessmentSystem.SetPrioritySector` désigne la première case de front de chacun. Le scénario réserve à H0 des places distinctes dans l’arrière initial du camp. La variante « Azur éprouvé » modifie uniquement deux cohésions initiales pour rendre un décrochage reproductible.

La rencontre autorise `TacticalHourlyCombatOrchestrator` à soumettre chaque demande de renfort à `TacticalBattalionReinforcementCommandSystem`. `UpdateMission` suit la décision puis le même ordre de mouvement jusqu’à sa conclusion. L’avance de H2 garde sa propre chronologie. Une rupture sans réserve disponible permet le repli une fois les mouvements terminés. Si le renfort arrive, il faut encore deux heures consécutives sous le seuil de risque après cette arrivée. Une amélioration interrompt la série, même si le rapport indique toujours une rupture.

`TacticalReactionExecutionState.TryWithdrawBattalion` vérifie les places, l’appartenance et les trajets. `PrepareMovement` construit les mouvements sans modifier les compagnies. Une fois tout le lot prêt, `StartMovement` enregistre les départs et `ClearPrioritySector` lève la mission. Les compagnies gardent leur parent et leurs ressources. L’arrivée des compagnies encore présentes dans l’arrière termine le décrochage. Une interruption reste visible.

`TryRetreatAzure` transmet au système d’engagement la destination et le plan de déplacement. `EngagementSystem.TryRequestDeparture` vérifie la sortie vers la voisine amie. La résolution horaire contrôle de nouveau le départ avant le transit. Seule la liste servant au choix du vainqueur exclut la division partie. `ResolveEngagementIfPossible` garde ainsi tous les participants pour le rapport et la libération. La retraite volontaire préserve l’organisation. Le calme seul ne clôture rien.

`TacticalBattleWindow` lit les instantanés de `PublishBattalions`, les pertes horaires et cumulées et les 24 derniers changements. Les lectures du panneau et les bascules de vue laissent la simulation inchangée. Ces informations restent réservées au débogage.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `EncounterMissionsUseEightActualFronts` | Rattacher les huit missions aux bons fronts malgré les numéros répétés entre divisions. |
| `EncounterControlKeepsOneAdvanceAndNoMission` | Préserver la démo témoin et son unique avance acceptée. |
| `EncounterOneExhaustedCompanyDoesNotBreakTheBattalion` | Distinguer une compagnie à zéro de l’état collectif et vérifier le départ du cas éprouvé. |
| `EncounterEffectiveReservePreventsWithdrawal` | Suivre la même réserve de l’avance au renfort, puis constater le maintien du bataillon. |
| `EncounterWaitsForReinforcementAndTwoFurtherHours` | Vérifier l’attente, les deux heures après arrivée, les déplacements, les parents et la levée de mission. |
| `EncounterRecoveryInterruptsTheTwoCriticalHours` | Remettre le compteur à zéro quand deux heures critiques sont séparées par une amélioration. |
| `EncounterWithoutReserveWithdrawsOnConfirmedRupture` | Autoriser le décrochage dès confirmation en l’absence de réserve. |
| `EncounterDoesNotDoubleBookTheAdvancingReserve` | Préserver l’ordre en cours quand la réserve sollicitée est déjà en déplacement. |
| `EncounterInvalidLastDestinationStartsNobody` | Refuser sans départ partiel une destination répétée, étrangère, hors de l’arrière ou occupée. |
| `EncounterQuietHourLeavesBothDivisionsEngaged` | Conserver les deux divisions engagées même quand les deux compteurs horaires retombent à zéro. |
| `EncounterExplicitDepartureClosesOnceAndReachesSafety` | Vérifier le départ réel, le dernier bilan, la libération, le rapport unique et l’arrivée sans nouvelle bataille. |
| `EncounterUnsafeExitLeavesTheBattleUntouched` | Conserver l’heure, les participants et l’historique quand la voisine devient hostile. |
| `EncounterLossesAccumulateAcrossQuietHours` | Additionner séparément les tués et les blessés au fil des heures, y compris les heures calmes. |
| `EncounterHistoryIsDatedAndReadOnlyAcrossReplays` | Comparer les transitions datées et les états des compagnies malgré des nombres de lectures différents. |

# COMMIT c155cff36a2f611e66dd977c6b5b29150cbf64a6 #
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

# COMMIT 4765bacecaf5da9806f5ac2a03c1cb315c3b6c9e #
**Étape 1a — Missions de bataillon par grand secteur**

Le moteur n’évaluait jusqu’ici la mission d’un bataillon que sur une seule case hexagonale de 200 m (`BattleSector`), ce qui écartait ses autres compagnies de première ligne placées dans le même grand secteur. Cette itération introduit les missions de bataillon à l’échelle du grand secteur (~1,4 km) tout en gardant la gestion des compagnies à l’échelle de la tranche de 200 m.

**Règle et modifications**

`TacticalBattalionAssessmentSystem` remplace son dictionnaire de cases prioritaires par un enregistrement interne `PriorityMission` réunissant une case d’ancre stable (`Anchor`), la liste triée des identifiants de grands secteurs (`GrandSectorIds`) et un `HashSet<BattleSector>` de toutes les cases du champ appartenant à la mission (`null` pour le cas historique à une case unique via `SetPrioritySector`). `SetPriorityGrandSectors` valide l’état actif de la bataille, l’identité par référence de `layout.Battlefield`, la présence du bataillon, l’appartenance de chaque grand secteur au champ et celle d’une éventuelle ancre avant toute mutation. `Evaluate` inclut dans `holdsPriority` et `PrioritySectorReadiness` toutes les compagnies `FrontLine` non en transit du bataillon présentes dans sa zone de mission, et publie `PriorityGrandSectorIds` sur `TacticalBattalionAssessment`. `EvaluateSectors` marque `IsPrioritySector` sur chaque case de la zone tout en préservant la capacité individuelle de chaque tranche de 200 m sur les missions multi-cases.

`TacticalBattalionReactionState` stocke `GrandSectorIds` dans `Tracking` afin que `sameMission` reste stable tant que le bataillon garde la même mission et se réinitialise lors d’un changement de grand secteur, même à ancre identique. `AffectedFrontline` rassemble toutes les compagnies `FrontLine` du bataillon dans sa zone via `IsInPriorityMission`. Lors d’une demande `Reinforce` sur une mission de grand secteur, `SelectWeakestFrontSector` choisit de manière déterministe la tranche de 200 m stationnaire de plus faible capacité (départagée par plus petit `Sector.Id`, repli sur l’ancre) pour `request.Sector`, déjà consommé comme destination par `TacticalBattalionReinforcementCommandSystem` et `TacticalReactionExecutionState`.

`EngagementBattleBuilder.AssignInitialBattalionMissions` fournit l’attribution générique hors scénario : elle parcourt les bataillons déployés par référence, collecte les grands secteurs réels de leurs compagnies `FrontLine` dans `built.Layout`, laisse les bataillons sans première ligne à `Unassigned`, puis n’applique `SetPriorityGrandSectors` qu’après validation complète de toute la bataille.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `GrandSectorMissionAggregatesAllFrontLineCompaniesInSector` | Vérifier l’agrégation de toutes les compagnies de front d’un même grand secteur et l’exclusion d’une compagnie déplacée hors du grand secteur. |
| `GrandSectorEvaluateSectorsKeepsPerCellReadiness` | Vérifier que `EvaluateSectors` marque toutes les cases de la mission tout en conservant la capacité propre à chaque tranche de 200 m. |
| `GrandSectorReinforcementTargetsWeakestFrontCellAndJoinsReadiness` | Vérifier l’envoi du renfort vers la tranche de 200 m la plus affaiblie, le départage déterministe à égalité, le contenu de `AffectedFrontline` et la remontée de capacité à l’arrivée. |
| `GrandSectorReactionTrackingStaysStableWithinMissionAndResetsOnSectorChange` | Vérifier la continuité des compteurs lorsque la tranche faible change dans le même grand secteur et leur réinitialisation lors d’un changement de grand secteur à ancre égale. |
| `AssignInitialBattalionMissionsCoversFrontBattalionsAndLeavesReserveUnassigned` | Vérifier l’attribution générique par référence sur deux divisions de même identifiant de bataillon et le maintien des bataillons de réserve à `Unassigned`. |
| `GrandSectorMissionRejectsInvalidInputsWithoutMutation` | Vérifier le rejet sans mutation partielle d’un layout étranger, d’un grand secteur absent, d’une liste vide, d’une ancre hors zone et d’une case hors layout dans `AssignInitialBattalionMissions`. |

# COMMIT bd2570cb9ae05b187af0b1b3f04a1f6c063be865 #
**Étape 1b — Missions génériques et décrochage collectif dans le moteur**

Jusqu’ici, l’attribution initiale des missions de bataillon et le déclenchement du décrochage collectif après échec d’un renfort vivaient encore dans le scénario de débogage `TacticalAdvancePlaytest`. Cette itération rapatrie dans le moteur générique les trois seules briques absentes — sans dupliquer les mécanismes existants — et retire le code remplacé du scénario.

**Règle et modifications**

`TacticalBattalionWithdrawalCommandSystem` est introduit dans le moteur tactique (symétrique à `TacticalBattalionReinforcementCommandSystem`). Il suit par bataillon (par référence) les renforts approuvés, observe deux nouvelles heures consécutives sous `RiskThreshold` après l’arrivée effective d’un renfort (remise à zéro sur amélioration, déclenchement immédiat en rupture confirmée sans réserve disponible hors transit), sélectionne dynamiquement des cases arrière libres dans la zone arrière du camp, puis délègue toute validation et exécution atomique à `TacticalReactionExecutionState.TryWithdrawBattalion`. Pour tenir la montée en charge sur des milliers de compagnies, `EvaluateHour` traite chaque bataillon calme en temps constant $O(1)$ (aucun parcours d’unités ni de grille), construit paresseusement les index de déploiements et d’occupation au plus une fois par heure en cas de crise, et parcourt les grands secteurs arrière (~37 cases chacun) par distance croissante plutôt que toute la province.

`TacticalHourlyCombatOrchestrator` expose `EnableAutomaticBattalionWithdrawals(EngagementBattleBuildResult)`, appelle `EvaluateHour` en fin de `Run(long hour)` juste après l’approbation des renforts, et publie `LastBattalionWithdrawalPhase` ainsi que `GetBattalionWithdrawalStatus(Battalion)`. `EngagementSystem.AttachPreparedTacticalBattle` appelle automatiquement `EngagementBattleBuilder.AssignInitialBattalionMissions(built)` et `EnableAutomaticBattalionWithdrawals(built)` lorsque `settings.EnableAutomaticReinforcements` est actif, tout en préservant les appels sans mouvement ou sans renfort automatique.

`TacticalAdvancePlaytest` supprime `PrepareMissions` (missions sur case unique et pré-calcul figé des places arrière) et toute logique décisionnelle dans `UpdateMission`, pour ne conserver qu’un adaptateur de vue (`BattalionViewRow` + `SyncBattalionEvents`) lisant les phases publiées par l’orchestrateur. Pour correspondre à l’évaluation par grand secteur (1a), la rencontre Azur–Ambre place les deux compagnies de front d’Ambre 1 sur des cases voisines non boisées face aux deux compagnies de front d’Azur 1 (avec `FacingDegrees` orienté vers le vis-à-vis) et affaiblit les deux compagnies de front d’Azur 1 dans la variante « Azur éprouvé ». `TacticalBattleWindow` reste inchangé.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `PreparedBattleAutomaticallyAssignsGrandSectorMissionsAndWithdrawsAfterFailedReinforcement` | Prouver hors `TacticalAdvancePlaytest` l’attribution automatique des missions de grand secteur, l’attente du renfort en transit, les deux heures post-arrivée, le décrochage collectif et son achèvement en zone arrière. |
| `PreparedBattleWithdrawalResetsAfterRecoveryAndTriggersImmediatelyWithoutReserve` | Vérifier la remise à zéro du compteur sur amélioration, le décrochage immédiat sans réserve et l’attente sans blocage lorsqu’une compagnie est encore en transit. |
| `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` | Vérifier le contournement dynamique d’une case arrière nouvellement occupée, le respect de la zone arrière du camp et la publication unique de l’état `Blocked`. |

# COMMIT 9bfc3b1973ba6cf1da1edf9850ed49b5fdace1b8 #
**Étape 2a — Chaîne de remontée événementielle d’état ami vers le QG divisionnaire**

Pour permettre au futur commandement divisionnaire (Étape 2b) de décider d’une retraite uniquement à partir de ce qu’il sait, cette itération installe la chaîne montante événementielle et datée des rapports d’état des forces amies (`Compagnie → Bataillon → Régiment → Division`), avec délais de transmission, saut direct exceptionnel en l’absence d’un échelon intermédiaire, et préservation intégrale de l’initiative locale des échelons subordonnés.

**Règle et modifications**

`TacticalCommandStatusRelay` est introduit dans le moteur tactique et s’appuie directement sur `TacticalCommunicationNetwork` et `TacticalMessageRouter` (sans créer un second graphe ni un second algorithme de routage). Il expose deux flux de rapports immuables et datés, sans aucune référence vers un objet militaire vivant : `TacticalCompanyStatusReport` (suivant `Compagnie → Bataillon → Régiment → Division`) et `TacticalBattalionStatusReport` (suivant `Bataillon → Régiment → Division`). Lorsque l’échelon intermédiaire manque (`Battalion.ParentRegiment is null`, ou nœud intermédiaire absent du réseau via `TacticalCommunicationNetwork.HasNode`), le relais effectue un saut direct d’exception vers l’échelon supérieur existant et incrémente `DirectFallbackHopCount`. En revanche, si l’échelon existe dans le réseau mais que sa liaison est coupée, aucun court-circuit n’est tenté (`RoutingFailureCount` ou `DroppedHopCount`). À chaque échelon récepteur, tout paquet plus ancien ou redondant (`ReportedHour <= existant`) est ignoré sans être relayé ; une compagnie ou un bataillon sans personnel disponible (`AvailablePersonnel <= 0`) ne peut plus émettre, ce qui préserve la « présence fantôme » du dernier rapport connu.

Pour tenir la montée en charge sur des milliers de compagnies, `TacticalCommandStatusRelay.ProcessHour` est strictement événementiel ($O(\text{changements})$) : il exécute d’abord `Step(hour * 60)` pour livrer les paquets échus des heures précédentes (empêchant toute livraison instantanée dans l’heure courante), puis ne publie une compagnie qu’en cas de perte humaine appliquée (`Casualties.Total > 0`), de mouvement démarré (`IssuedHour == hour`) ou achevé (`LastMovementPhase.Completed`), ou de franchissement d’un palier de cohésion (`TacticalCohesionBand`), et ne publie un bataillon qu’en cas de changement d’état de front (hors prise de mission calme initiale `Unassigned → Holding` sans demande à H1), de nouvelle demande ou de transition dans `LastBattalionWithdrawalPhase.Transitions`. En parallèle, `TacticalCommunicationNetwork` remplace les parcours linéaires `_battle.Deployments.Any(...)` de `ForBattalion` et `ForRegiment` par un index incrémental `EnsureDeploymentIndexCurrent()` synchronisé sur `_battle.Deployments.Count` ($O(1)$ amorti) et ajoute `HasNode(object)`.

`TacticalHourlyCombatOrchestrator` expose `EnableCommandStatusReporting`, `EnableDefaultCommandStatusReporting`, `CommandStatus` et `LastCommandStatusPhase`, et appelle `ProcessHour` à la fin de `Run(long hour)` après l’évaluation du décrochage. `EngagementSystem.AttachPreparedTacticalBattle` active la remontée par défaut (`TacticalCommandCommunicationProfile.CreateDefault()` en `Courier` : 20 min compagnie → bataillon, 25 min bataillon → régiment, 30 min régiment → division, 55 min pour le saut direct bataillon → division), et `TryAdmitReinforcement` raccorde en $O(\text{compagnies du renfort})$ les liens hiérarchiques de toute division de renfort admise via `RegisterDivisionLinks`. Aucune règle de tir, de mouvement ni d’initiative locale n’est bloquée ou modifiée.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `CompanyAndBattalionReportsFollowHierarchyWithExactMinutes` | Vérifier les minutes exactes de réception sur `Compagnie → Bataillon → Régiment → Division` et `Bataillon → Régiment → Division`, y compris face à un lien direct plus rapide et lors d’un saut de minutes. |
| `MissingIntermediateEchelonsFallBackDirectlyAsException` | Vérifier le saut direct d’exception sans régiment affecté (`Bataillon → Division`) ainsi que sans nœud bataillon ou régiment dans le réseau (`DirectFallbackHopCount`). |
| `BrokenLinkToExistingEchelonBlocksWithoutBypassAndAllowsRetryAfterRepair` | Vérifier qu’une liaison coupée vers un échelon existant bloque le message sans court-circuit, qu’une coupure en vol fait tomber le segment (`DroppedHopCount`) et qu’un réessai réussit après réparation. |
| `OlderPacketIsIgnoredAndZeroPersonnelCompanyRemainsGhost` | Vérifier la non-régression d’un paquet ancien arrivé tardivement et la présence fantôme lorsqu’une compagnie ou un bataillon tombe à effectif nul. |
| `CalmUnitsEmitNothingAndDivisionViewsStayIsolated` | Vérifier le coût nul sur les unités calmes (y compris à H1 et lors d’une variation de cohésion dans la même bande), l’isolation stricte entre divisions et l’absence de références militaires vivantes dans les rapports. |
| `PreparedBattleRelaysWithdrawalAndReinforcementWithDelaysWhilePreservingInitiative` | Prouver de bout en bout sur une bataille préparée le décrochage autonome (initiative locale), les délais horaires exacts jusqu’aux QG (avec régiment et en saut direct), les déclencheurs de départ/arrivée de mouvement et le raccordement automatique d’un renfort admis en cours de bataille. |
| `CasualtyWithoutCohesionBandChangeTriggersCompanyStatusReport` | Vérifier qu’une perte humaine déclenche la publication d’un rapport de compagnie même lorsque la cohésion reste dans la bande `Healthy`. |

# COMMIT 60fb5702ae3edc433d9273619e99ff210ecc2d06 #
**Étape 2b — Retraite divisionnaire autonome progressive et encerclement**

Jusqu’ici, une division engagée dans une bataille tactique ne pouvait quitter la province que sur appel manuel (`TryRequestDeparture`), limité à deux participants et sans évacuation tactique progressive vers le bord de sortie. Cette itération introduit la décision autonome et non omnisciente du QG divisionnaire à partir des rapports reçus en Étape 2a, la retraite progressive en deux temps, le maintien sur place en cas d’encerclement et la généralisation des départs multi-divisions.

**Règle et modifications**

`TacticalDivisionCommandSystem` est introduit dans le moteur tactique et évalue les divisions engagées dans une bataille de province (`EngagementType.ProvinceBattle`) exclusivement à partir de la connaissance reçue par leur QG dans `TacticalCommandStatusRelay` (`TryGetDivisionBattalionReport`). Il n’ordonne la retraite que lorsque tous les bataillons déployés de la division ont transmis un rapport `HasWithdrawn == true` (`WithdrawalStatus == Completed`). Pour préserver la montée en charge, un chemin rapide $O(1)$ court-circuite l’évaluation dès qu’aucune division n’est en retraite/encerclement et qu’aucun saut de rapport n’a été livré depuis l’heure précédente (`_lastEvaluatedDeliveredHops == _commandStatus.DeliveredHopCount`), tandis que l’index des bataillons et compagnies par division se met à jour incrémentalement sur `_battle.Deployments.Count`.

Lorsque le QG décide la retraite, il interroge la source unique `EngagementSystem.SelectSafeExitProvince` (priorité à `Engagement.GetEntryProvince(division)`, puis première province voisine contrôlée par le pays et libre de toute division hostile par identifiant croissant). Si une sortie amie sûre existe, `TacticalDivisionCommandSystem` sélectionne des cases libres sur le bord réel de sortie (`layout.Grid.GetBorderCells(exitProvince.Id)`) et déclenche le mouvement progressif des compagnies survivantes (`RetreatingToBorder`) via `TacticalReactionExecutionState.TryOrderDivisionRetreat` — qui factorise avec `TryWithdrawBattalion` le cœur atomique `TryOrderCollectiveWithdrawal` (zéro duplication). La division reste physiquement engagée dans la province pendant sa marche jusqu’au bord, puis passe en `ReadyToExit` une fois toutes ses compagnies survivantes arrivées. En l’absence de sortie amie sûre — ou si la route vers le bord est coupée en chemin (`RetreatInterrupted`) — la division passe en `EncircledFallback`, reste engagée sur place et replie ses compagnies survivantes dans un grand secteur libre de sa zone arrière en réutilisant les utilitaires partagés de `TacticalBattalionWithdrawalCommandSystem` (`TrySelectFreeRearSectors`, `IndexRearGrandSectors` et `TryResolveCampSide`, étendu par pays aux divisions de renfort). Si une province voisine redevient amie et sûre par la suite, le QG bascule vers `RetreatingToBorder`.

`TacticalHourlyCombatOrchestrator` active le service via `EnableAutonomousDivisionRetreats`, l’exécute à la fin de `Run(hour, allDivisions)` après `CommandStatus.ProcessHour` et expose `GetDivisionRetreatStatus`, `GetDivisionExitDestination` et `LastDivisionCommandPhase`. `EngagementSystem.AttachPreparedTacticalBattle` l’active automatiquement lorsque `EnableAutomaticReinforcements` est actif. Dans `EngagementSystem.ProcessEngagements`, `ApplyValidatedTacticalDepartures` supprime la limite fixe `Participants.Count == 2` et lance le transit stratégique progressif (`BeginRetreat` + `TryStartRetreatMovement` avec `MovementSystem.CreateMovementPlan`) dès que l’ensemble des divisions prêtes au bord (ou un ordre explicite validé) laisse au plus un camp capable de combattre ; si un allié du même camp combat encore, la division prête reste en `ReadyToExit` au bord de sortie. `SimulationEngine.Tick()` transmet `_divisions` à `PrepareTacticalHours` et `_divisions` + `SupplyNetwork.Links` à `ProcessEngagements` via des surcharges internes rétrocompatibles.

**Tests ajoutés et raison d’être**

| Test | Raison d’être |
|---|---|
| `DivisionHqWaitsForDelayedReportsAndDoesNotRetreatWhileLinkBrokenOrBattalionHolds` | Vérifier la non-omniscience du QG (délai de transmission et coupure de liaison) et l’absence de retraite tant qu’un seul bataillon de la division tient encore. |
| `AutonomousRetreatMovesProgressivelyToExitBorderThenTransitsToFriendlyProvince` | Prouver la retraite progressive en deux temps : marche tactique sur plusieurs heures jusqu’aux cases `GetBorderCells` tout en restant engagée, puis transit inter-provincial progressif jusqu’à la province voisine amie sûre et clôture de l’engagement. |
| `EncircledDivisionStaysEngagedInSectorAndExitsIfCorridorReopens` | Vérifier le maintien en engagement et le repli d’une compagnie dans un secteur arrière face à une voisine occupée ou contrôlée par l’ennemi, puis l’évacuation progressive dès réouverture du corridor ami sûr. |
| `MultiDivisionBattleAllowsExitOfOutnumberedSideAndHoldsSingleAllyAtBorderUntilAllReady` | Vérifier la généralisation au-delà de 2 participants : sortie autonome en 1 vs 2 après renfort ennemi, et attente en `ReadyToExit` au bord d’une division alliée en 2 vs 1 jusqu’à sortie conjointe. |
| `BlockedBorderRouteFallsBackToEncircledWithoutPartialMovement` | Vérifier le chemin rapide calme, le rejet atomique d’une destination occupée par l’ennemi dans `TryOrderDivisionRetreat` et la bascule en `EncircledFallback` après interruption de route en chemin (`BlockedByEnemy`). |

# COMMIT a9ab4678c9eeff85cf284066bacf974beb008c80 #

L’étape 2c ferme les deux derniers écarts entre la simulation tactique et la couche stratégique : en mode hiérarchique, l’organisation d’une division reflète désormais directement la cohésion réelle de ses compagnies, et la jauge de contrôle du champ de bataille transfère le contrôle de la province en cours de combat.

### Règle et modifications

- **Dérivation de `Division.Organization` ([Division.cs](src/WoF.Simulation/Military/Division.cs)).** Le compteur hérité est isolé dans `_legacyOrganization`. En mode `DivisionResourceMode.Legacy`, `Division.Organization` renvoie ce champ inchangé. En mode `DivisionResourceMode.Hierarchical`, la propriété délègue à `ComputeHierarchicalOrganization()`, qui parcourt les bataillons et compagnies sans allocation pour calculer la moyenne des `Company.Cohesion` pondérée par `Manpower.Authorized` (avec repli en moyenne simple si tous les poids sont nuls), ramenée à `MaxOrganization` et bornée dans `[0, MaxOrganization]`. Une compagnie décimée reste ainsi présente au dénominateur au lieu de faire remonter artificiellement la moyenne, et la chute à zéro n’active jamais `IsBroken` automatiquement afin de préserver la retraite progressive non omnisciente de 2b. `Division.RecoverOrganization` retourne `0` en mode hiérarchique pour éviter tout double comptage entre `OrganizationRecoverySystem` et `CompanyCohesionRecoverySystem`. `Division.LoseOrganization` préserve la compatibilité des batailles Legacy et des tests en rompant la division si `_legacyOrganization <= 0` ou `amount >= Organization`, sans altérer `Company.Cohesion`.
- **Transfert de `Province.Controller` par la jauge ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** Dans `ProcessEngagements`, `ApplyTacticalBattlefieldControl` s’exécute avant `ApplyValidatedTacticalDepartures` et `ResolveEngagementIfPossible` pour chaque `ProvinceBattle` dotée d’un `TacticalSectorOccupationControl` enregistré. Dès que `BattlefieldGauge.Controller` est non nul et diffère du contrôleur courant, `engagement.Province.ChangeController(controller)` est appliqué immédiatement en cours de bataille (prise à 60 %, maintien à 40 %). Si la jauge est nulle ou qu’il s’agit d’un `MeetingEngagement`, le contrôle provincial reste inchangé. À la clôture, `SimulationEngine.ProcessEndedEngagements` continue d’attribuer la province à `WinnerCountry` s’il reste un seul camp capable (même sous 60 % de la jauge), tout en conservant le contrôleur déjà posé par la jauge lors d’une clôture sans vainqueur.
- **Migration des tests historiques.** Les anciennes assertions qui vérifiaient la déconnexion provisoire entre `Company.Cohesion` et `Division.Organization` ont été migrées dans `CompanyCohesionRecoveryTests.cs`, `TacticalHourlyCombatOrchestratorTests.cs` et `EngagementBattleAttachmentTests.cs`.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `HierarchicalDivisionOrganizationWeightsCompaniesByAuthorizedManpowerAndScalesToMaxOrganization` | Vérifier la pondération par effectif théorique (`Authorized`), la mise à l’échelle `MaxOrganization`, l’absence d’auto-`IsBroken` à cohésion nulle et la préservation exacte du mode `Legacy`. |
| `HierarchicalOrganizationRecoversOnlyThroughCompanyCohesionRecovery` | Prouver que `Division.RecoverOrganization` et `OrganizationRecoverySystem` ne modifient pas une division hiérarchique et que seule `CompanyCohesionRecoverySystem` fait remonter son organisation, sans double comptage. |
| `HierarchicalLoseOrganizationBreaksAtDerivedThresholdWithoutMutatingCompanyCohesion` | Vérifier la compatibilité de `LoseOrganization` en mode hiérarchique (rupture à `amount >= Organization`, absence de rupture sous le seuil, aucune altération de `Company.Cohesion`). |
| `TacticalProvinceBattleTransfersProvinceControllerMidBattleFromGaugeAndPreservesOnNull` | Vérifier le transfert et la reconquête de `Province.Controller` en cours de bataille dès franchissement du seuil de la jauge, le maintien du contrôleur lorsque la jauge est `null`, et l’absence de transfert sur un `MeetingEngagement`. |
| `TacticalProvinceBattleClosureGrantsProvinceToWinnerEvenBelowGaugeThresholdAndKeepsGaugeOnDraw` | Vérifier qu’un camp vainqueur prend la province à la clôture même sous 60 % de la jauge, et qu’une clôture sans vainqueur le tick même d’une bascule de jauge conserve le contrôleur de la jauge. |

# COMMIT d3c2d7f9fae2d5f70ec396b2ba67ee4d56c52dad #
**Piste 1 (1a + 1b) — Retraite autonome sur rencontre en transit et extraction individuelle en bataille multi-divisions**

Jusqu’ici, la retraite divisionnaire autonome de l’Étape 2b était limitée aux batailles de province (`ProvinceBattle`), et une division alliée prête au bord dans un combat multi-divisions devait attendre en `ReadyToExit` que tous ses alliés évacuent simultanément. Cette itération étend la retraite autonome progressive aux rencontres sur liaison (`MeetingEngagement`) et introduit l’extraction individuelle propre d’une division pendant que la bataille tactique se poursuit.

### Règle et modifications

- **Retraite divisionnaire autonome sur `MeetingEngagement` (1a).** `TacticalDivisionCommandSystem.EvaluateHour` accepte désormais `EngagementType.MeetingEngagement` aux côtés de `ProvinceBattle`, en conservant son chemin rapide $O(1)$ lorsqu’aucun rapport n’a été livré et qu’aucune division n’est suivie. Les aides `IsDivisionEligible`, `SelectExitProvince` et `IsExitDestinationStillSafe` généralisent la sélection et le suivi de la sortie : en rencontre sur liaison, la province de sortie est `division.Transit.Origin`, vérifiée par la méthode factorisée `EngagementSystem.IsSafeProvinceForCountry` (contrôle politique et absence de division hostile stationnée). Le camp entrant replie progressivement vers ses cases réelles `GetBorderCells(origin.Id)` et le camp faisant face vers ses grands secteurs arrière (`FacingRearSectorIds`), puis passe en `EncircledFallback` si la province d’origine est ennemie ou occupée (avec évacuation dès réouverture). À l’atteinte de `ReadyToExit`, `EngagementSystem.ApplyValidatedTacticalDepartures` appelle `Division.BeginTacticalReturnToOriginRetreat()`, qui vide `PlannedRoute`, inverse `Transit` et place `RetreatPhase` à `MovingToSafety` sans exiger `IsBroken`, permettant un retour progressif sur la liaison jusqu’à `CompleteRetreat()` ; dans `SimulationEngine.ProcessEndedEngagements`, `ResumeTransitAfterEngagement()` n’est appelé que si `!division.IsRetreating`.
- **Extraction individuelle pendant la poursuite du combat (1b).** `EngagementSystem.CanDepart` et `ApplyValidatedTacticalDepartures` suppriment le verrou de clôture obligatoire (`CountCapableCountries(remaining) <= 1`). Lorsque `battleContinues` reste vrai après un départ validé (autonome ou explicite), la division lance immédiatement sa retraite stratégique, quitte l’engagement (`LeaveEngagement`), est enregistrée dans `Engagement._extractedParticipants` (`MarkExtracted` / `WasExtractedBeforeEnd`, tout en restant dans `Participants` pour le `BattleReport` final) et est purgée du champ de bataille tactique par `TacticalHourlyCombatOrchestrator.ExtractDivision(Division)`. `ExtractDivision` retire les fronts enregistrés, annule les mouvements en cours via `TacticalReactionExecutionState.RemoveCompanies` (avant le retrait de `TacticalBattle`, pour respecter `ContainsDeployment` dans `SetInTransit`), supprime les déploiements via `TacticalBattle.RemoveDivisionDeployments` (qui nettoie `DefensiveState` avant `_byCompany.Remove`, puis incrémente `DeploymentRevision` et `RemovalRevision`), et purge `TacticalPerceptionState.RemoveCompanies` (pistes bilatérales observateur et cible), `TacticalSignatureFrame.RemoveCompanies` et `TacticalGeometryMap.RemoveCompanies` (`Revision++`).
- **Invariants de cohérence après extraction.** `TacticalCommunicationNetwork` et `TacticalDivisionCommandSystem` suivent `_battle.RemovalRevision` afin de reconstruire leurs index incrémentaux après un retrait même si un renfort de même taille arrive le même tick (`Deployments.Count` constant), tout en gardant un coût $O(1)$ amorti hors retrait. `TacticalCommandStatusRelay.Step` écarte proprement (`DroppedHopCount++`) tout paquet encore en vol issu d’une division ayant quitté l’engagement ou d’une compagnie retirée du champ de bataille. Enfin, `EngagementSystem` empêche toute ré-entrée ou réengagement immédiat d’une division en retraite ou déjà extraite (`!division.IsRetreating` dans `DetectProvinceEngagements`, `AddReinforcementsToProvinceEngagement` et `DetectTransitEngagements`, et `WasExtractedBeforeEnd` dans les deux chemins de renforts), tandis que `ResolveEngagementIfPossible` et `SimulationEngine.ProcessEndedEngagements` ignorent les divisions déjà extraites afin de préserver leurs nouveaux ordres ultérieurs.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `MultiDivisionBattleExtractsSingleAllyWhileBattleContinuesAndClosesOnLastExit` *(migré)* | Vérifier en 2 vs 1 l’extraction individuelle d’une division alliée (autonome et via `TryRequestDeparture` avec mouvement tactique actif), le nettoyage complet de la bataille, de la géométrie, de la perception bilatérale, des signatures, du réseau et des paquets en vol (240 min), la réindexation via `RemovalRevision` avec renfort de même taille sur le même tick, la préservation d’un nouvel ordre de marche en 2 étapes à la clôture finale et la conservation des 4 participants dans le `BattleReport`. |
| `MeetingEngagementAutonomousRetreatReturnsToOriginForEnteringAndFacingSides` | Prouver la retraite divisionnaire autonome progressive sur `MeetingEngagement` pour le camp entrant (marche tactique multi-heures vers `GetBorderCells`, puis retour inversé sans `IsBroken`) et pour le camp faisant face (repli arrière puis retour vers `BattlefieldProvince`), tandis que le vainqueur poursuit son transit. |
| `MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens` | Vérifier le basculement en `EncircledFallback` sur `MeetingEngagement` lorsque la province d’origine est contrôlée par l’ennemi ou politiquement amie mais occupée par une division hostile, puis l’évacuation et le retour dès libération physique. |
| `MeetingEngagementMultiDivisionExtractsSingleAllyWithoutImmediateReengagement` | Prouver l’extraction individuelle d’une division alliée en `MeetingEngagement` multi-divisions, l’absence de réengagement par une division ennemie croisée en sens inverse pendant le retour (`!IsRetreating`), le refus de ré-entrée à 0,5 (`WasExtractedBeforeEnd`) et l’absence de reprise involontaire (`StopMovement`) à la clôture finale. |

# COMMIT 2d871c718ec89e4e584a2613ddae3e7d63779a50 #
**Question n° 3 — Cohérence « une bataille = une province » (fusion et promotion sur `BattlefieldProvince`)**

Jusqu’ici, `EngagementSystem` n’indexait par province que les `ProvinceBattle`, laissant plusieurs `MeetingEngagement` (ou un `MeetingEngagement` et un `ProvinceBattle`) coexister sur la même `BattlefieldProvince` dans des champs tactiques aveugles l’un à l’autre. Cette itération impose au plus un engagement actif par province de champ de bataille en fusionnant les nouveaux contacts dans la bataille existante (avec promotion atomique en `ProvinceBattle`), tout en gardant l’index ouvert à un futur débordement inter-provinces.

### Règle et modifications

- **Index unique par province de champ de bataille ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** `_activeProvinceEngagements` est remplacé par `_activeBattlefieldEngagements` (`Dictionary<Province, Engagement>` par référence), géré via `RegisterBattlefieldProvince`, `UnregisterBattlefieldProvinces` et `TryGetActiveBattlefieldEngagement` : chaque engagement (`ProvinceBattle` ou `MeetingEngagement`) y réserve sa `BattlefieldProvince`, tout en laissant la porte ouverte à ce qu’un futur engagement multi-provinces enregistre plusieurs provinces sur une même instance. `AttachTacticalBattle` vérifie en outre que l’engagement détient bien sa `BattlefieldProvince` dans cet index, et `HasActiveMeetingOnRoute` permet de contrôler l’absence de fuite dans `_activeMeetingEngagements`.
- **Bascule physique et promotion atomique ([Division.cs](src/WoF.Simulation/Military/Division.cs), [Engagement.cs](src/WoF.Simulation/Military/Combat/Engagement.cs)).** `Division.EnterProvinceFromTransit(Province)` transfère une division en transit sur une liaison incidente dans la province du champ (`CurrentProvince = province`, `EnteredFrom = ReferenceEquals(Transit.Origin, province) ? null : Transit.Origin`, `Transit = null`) sans perdre son engagement ni son état de retraite. `Engagement.PromoteToProvinceBattle()` bascule un `MeetingEngagement` actif en `ProvinceBattle` sur son `BattlefieldProvince` inchangé (`Type`, `Province`, et remise à `null` de `ConnectionA`, `ConnectionB`, `ConnectionProgress`, `MeetingBorderNeighbor`). `EngagementSystem.PromoteMeetingToProvinceBattle` retire l’ancienne rencontre des deux sens de `_activeMeetingEngagements`, appelle `PromoteToProvinceBattle`, bascule les participants actifs dans `BattlefieldProvince` et nettoie les `_reinforcementWaits` en transit associés pour éviter tout gel ; si une `TacticalBattle` est attachée, sa grille, ses déploiements, sa perception, ses communications et sa jauge continuent sans perte d’état (et `ApplyTacticalBattlefieldControl` s’active désormais sur `Province`).
- **Fusion dans `DetectNewTransitEngagements` et `DetectProvinceEngagements`.** Lorsqu’un croisement en transit tombe sur une `BattlefieldProvince` déjà occupée dans `_activeBattlefieldEngagements`, `TryMergeTransitPairIntoBattlefieldEngagement` ne crée pas de second engagement : si au moins une division éligible (non `WasExtractedBeforeEnd`) est hostile à un participant actif de la bataille existante, celle-ci est promue si c’était un `MeetingEngagement`, puis chaque division hostile éligible bascule dans la province et passe par `TryAdmitReinforcement` (`arrived: division.EnteredFrom is not null`, entrant donc par `GetBorderCells(Origin.Id)` ou en zone arrière). Dans `DetectProvinceEngagements`, si `_activeBattlefieldEngagements` contient déjà un `MeetingEngagement` sur `province`, la rencontre est promue en `ProvinceBattle` dès qu’au moins une division éligible dans `province` est hostile à un participant actif (puis admise via `AddReinforcementsToProvinceEngagement`), et reste intacte face à une division neutre.
- **Adaptation de test (`TacticalDivisionCommandTests.cs`).** `MeetingEngagementEncircledOriginFallsBackAndExitsWhenOriginReopens` place désormais le bloqueur dans `MeetingBorderNeighbor` (province arrière extérieure à `BattlefieldProvince`), car une division ennemie placée dans `BattlefieldProvince` rejoint et promeut désormais légitimement la bataille.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `TransitContactOnProvinceSideJoinsActiveProvinceBattleWithoutCreatingSecondEngagement` | Prouver qu’un croisement en transit côté `Province` rejoint le `ProvinceBattle` tactique existant (entrée par `GetBorderCells(BorderB.Id)` pour l’arrivante, zone arrière pour la sortante) sans créer de 2e engagement, qu’un croisement côté `BorderB` libre ouvre normalement un `MeetingEngagement` indépendant, et que `WasExtractedBeforeEnd` reste respecté lors d’une absorption. |
| `SecondMeetingOnSameBattlefieldProvincePromotesAndMergesIntoSingleTacticalBattle` | Vérifier qu’une 2e rencontre tombant sur la même `BattlefieldProvince` promeut la 1re en `ProvinceBattle`, transfère les anciens participants dans `Province`, déploie les arrivants dans la même `TacticalBattle`, nettoie `_activeMeetingEngagements` (`HasActiveMeetingOnRoute`) ainsi que les `ReinforcementWait` en transit, et libère `_activeBattlefieldEngagements` à la clôture. |
| `ProvinceArrivalOrGarrisonPromotesActiveMeetingOnSameBattlefieldProvince` | Prouver qu’une division neutre dans `BattlefieldProvince` ne promeut pas un `MeetingEngagement`, tandis qu’une arrivée hostile depuis un autre bord ou une garnison hostile le promeut en `ProvinceBattle`, admet l’arrivante par son bord sans capture hors combat, et active le transfert de `Province.Controller` via la jauge. |
| `MeetingPromotionUpdatesFacingDivisionRetreatExitAndThirdPartyPairDoesNotDuplicateBattle` | Vérifier qu’une division faisant face déjà en `RetreatingToBorder` vers `BattlefieldProvince` redirige automatiquement sa retraite vers une voisine amie sûre après promotion, et qu’une paire de camps tiers indépendants ne crée pas de 2e engagement sur la même `BattlefieldProvince`. |

# COMMIT f210913078254434a632c4fe728b004836597b71 #
**Question n° 1 (sous-lot Q1a : 2A + 3A) — Repli d’entrée sans `NoEntryBorder` et ouverture bilatérale en guerre triangulaire**

Avant le raccordement automatique des batailles tactiques dans `SimulationEngine.Tick()` (3e.5a) et le retrait de Legacy, deux refus de préparation pouvaient encore survenir dans un scénario hiérarchique valide : `NoEntryBorder` (poche encerclée sans voisine amie ou province insulaire sans voisinage) et `ParticipantWithoutSide` à l’ouverture d’une guerre triangulaire (`A` vs `B` vs `C` sur une même province). Ce sous-lot supprime `NoEntryBorder` par un repli déterministe à deux niveaux et garantit des engagements provinciaux bilatéraux tout en protégeant le contrôle de la province pendant les combats.

### Règle et modifications

- **Repli d’entrée déterministe à deux niveaux et suppression de `NoEntryBorder` ([EngagementDeploymentZones.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementDeploymentZones.cs), [EngagementDeploymentPlan.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementDeploymentPlan.cs), [EngagementCompanyPlacement.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementCompanyPlacement.cs), [EngagementBattlePreparation.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementBattlePreparation.cs), [EngagementBattleBuilder.cs](src/WoF.Simulation/Military/Combat/Tactical/Deployment/EngagementBattleBuilder.cs)).** Dans `EngagementDeploymentZones.TryCompute`, lorsqu’une division entrante n’a ni provenance utilisable ni voisine contrôlée par son pays, le repli niveau 1 retient la première voisine réelle connue de la grille par `Province.Id` croissant (même ennemie ou neutre). Si la province est insulaire sans aucune voisine déclarée sur la grille, le repli niveau 2 tire de façon déterministe un relèvement `fallbackBearing = DeterministicRandom.Hash(ProvinceSeed, EntryDrawDomain, StartHour) % 360UL`, retient l’arc de cases du bord du cadre dans `±EntryHalfAngleDegrees` (avec repli sur tout le bord du cadre), puis associe `BattlefieldProvince` dans `EntryProvinces` et `entryByDivision` et `fallbackBearing` dans `EntryBearings`. `EngagementDeploymentPlan.Builder` consomme désormais `zones.EntryBearings` et `EngagementCompanyPlacement.Compute` passe par `zones.GetEntryBearing(first.Entry)`, ce qui permet à la chaîne complète (`TryCompute` → `EngagementDeploymentPlan` → `EngagementCompanyPlacement` → `EngagementBattleBuilder.TryBuild` / `BuildPrepared`) de réussir sur une île sans voisinage. `DeploymentZoneRefusal.NoEntryBorder`, `EngagementBattleRefusal.NoEntryBorder` et la branche correspondante dans `EngagementBattleBuilder.TryBuild` sont supprimés.
- **Ouverture bilatérale et protection des renforts triangulaires ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** Dans `DetectProvinceEngagements`, `SelectBilateralParticipants` sélectionne de manière déterministe deux graines hostiles (affrontement arrivée vs stationnaire dans l’ordre contrôleur puis `Country.Id`, sinon contrôleur ou plus petit `Country.Id` avec son premier ennemi par `Country.Id` croissant) puis agrège deux coalitions bipartites sans hostilité interne (un pays rejoint un camp seulement s’il est en paix avec tous ses membres et en guerre contre tous ceux du camp adverse). Un tiers en guerre contre les deux camps ou contre aucun reste libre au lieu de provoquer `ParticipantWithoutSide`, tandis que les alliés compatibles rejoignent leur camp. En mode Legacy (`TryAdmitReinforcement` hors `_activeTacticalBattles`), `IsHostileToBothActiveSides` exclut de même tout renfort hostile à deux participants actifs mutuellement ennemis ; une fois la bataille terminée, le tiers ouvre automatiquement l’engagement suivant contre le survivant.
- **Protection du contrôle provincial en cours de bataille ([SimulationEngine.cs](src/WoF.Simulation/Core/SimulationEngine.cs)).** `ResolveProvinceControl` vérifie désormais `Engagements.TryGetActiveBattlefieldEngagement(province, out _)` et refuse toute capture hors combat tant qu’une bataille occupe la province, empêchant une division tierce non engagée de s’approprier `Province.Controller` pendant un combat actif.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `EntryBorderWithoutGrandSectorOnTheGridFallsBackToKnownNeighbor` (migré) | Vérifier qu’une provenance absente de la grille bascule sur la voisine connue par le repli niveau 1 au lieu de renvoyer `NoEntryBorder`. |
| `DivisionPlacedAtScenarioStartEntersByTheFirstNeighbourItsCountryControls` (migré) | Conserver la priorité aux voisines amies et prouver qu’en poche encerclée sans voisine amie le repli niveau 1 choisit la plus petite `Province.Id` indépendamment de l’ordre d’ajout. |
| `IsolatedIslandWithoutNeighborsUsesDeterministicFrameBoundaryEntry` | Prouver que le repli niveau 2 sur province insulaire sans voisinage est déterministe, varie selon `StartHour`, renseigne `EntryProvinces`/`GetEntryProvince`/`EntryBearings` et traverse `EngagementDeploymentPlan` et `EngagementCompanyPlacement`. |
| `EncircledProvinceAndIsolatedIslandPrepareAndBuildTactically` | Vérifier de bout en bout que `EngagementBattleBuilder.TryBuild` et `BuildPrepared` déploient les compagnies sans refus en poche encerclée et sur province insulaire. |
| `TriangularWarOpensBilateralBattleAndProtectsProvinceControl` | Prouver l’ouverture bilatérale déterministe (sur place avec priorité au contrôleur et en arrivées simultanées indépendamment de l’ordre des divisions), l’intégration d’un allié compatible, l’absence de `ParticipantWithoutSide` et la protection de `Province.Controller` face à un tiers arrivé libre. |
| `LegacyTriangularReinforcementIsExcludedWithoutStealingProvinceAndOpensNextBattle` | Vérifier qu’un tiers triangulaire arrivant pendant une bataille Legacy est exclu sans voler `Province.Controller`, puis ouvre automatiquement la bataille suivante contre le survivant après clôture. |

# COMMIT #
**Question n° 1 (sous-lot Q1b : 1B) — Dissolution définitive des divisions hiérarchiques à effectif nul**

Dernier refus opérationnel de la Question n° 1 avant 3e.5a : une division hiérarchique tombée à zéro homme ne pouvait plus être déployée (`NoCompanies`) mais subsistait comme instance fantôme dans le moteur ou dans un combat actif. Ce sous-lot dissout définitivement toute division hiérarchique sans homme déployable, hors combat comme en cours de bataille, en conservant `NoCompanies` uniquement comme garde défensive pure dans `EngagementBattleBuilder`.

### Règle et modifications

- **État de dissolution sur `Division` ([Division.cs](src/WoF.Simulation/Military/Division.cs)).** `Division.HasNoDeployableManpower` contrôle en court-circuit $O(1)$ dès la première compagnie à effectif positif si une division `Hierarchical` est entièrement vide (renvoie toujours `false` en mode `Legacy`). `Division.Dissolve()` est idempotente, refuse par `InvalidOperationException` toute division encore engagée (`IsEngaged`), passe `IsDissolved = true` et efface `IsBroken`, `RetreatPhase`, `PlannedRoute`, `Transit`, `CurrentProvince` et `EnteredFrom`. `TryStartMovementInternal` et `JoinEngagement` rejettent toute division dissoute.
- **Dissolution en cours de combat et exclusion directe ([EngagementSystem.cs](src/WoF.Simulation/Military/Combat/EngagementSystem.cs)).** `IsExcludedFromEngagement` (`IsBroken || IsDissolved || HasNoDeployableManpower`) et `IsCombatCapable` unifient les contrôles des détections (`DetectProvinceEngagements`, `DetectTransitEngagements`), des renforts (`AddReinforcementsToProvinceEngagement`, `AddReinforcementsToTransitEngagements`, `AdmitTransitDivisionIntoProvinceBattle`, `TryGetValidReinforcementWait`), des décomptes de camps capables (`CountCapableCountries`, `ResolveEngagementIfPossible`, `ValidateTacticalHour`, `PrepareTacticalHours`) et des filtres d’hostilité. Dans `ProcessEngagements` (tactique) et `ProcessEngagementTick` (Legacy), `DissolveOrDeferDepletedParticipants` retire les participants hiérarchiques épuisés : si la bataille se poursuit (`CountCapableCountries > 1`), chaque division vidée quitte l’engagement (`LeaveEngagement`), est marquée extraite (`MarkExtracted`), est purgée de la `TacticalBattle` par `Orchestrator.ExtractDivision` en mode tactique et est dissoute tout en restant tracée dans `Engagement.Participants` pour le `BattleReport` final ; sinon `ResolveEngagementIfPossible` clôt immédiatement la bataille puis `FinalizeDissolvedParticipants` dissout les participants vidés. `OnDivisionDissolved` supprime une éventuelle `ReinforcementWait`.
- **Purge et exposition par tick ([SimulationEngine.cs](src/WoF.Simulation/Core/SimulationEngine.cs)).** `SimulationEngine.DissolvedThisTick` expose dans l’ordre de `_divisions` les divisions dissoutes durant le tick courant, `AddDivision` ignore les divisions déjà dissoutes, `ProcessEndedEngagements` ignore les divisions dissoutes (pas de retraite fantôme ni reprise de transit), et `PurgeDissolvedAndDepletedUnengagedDivisions()` s’exécute avant `PrepareTacticalHours` (pour purger les divisions vidées hors combat avant les contrôles de sortie/retraite) et juste après `ProcessEngagements` (pour retirer de `_divisions` les divisions dissoutes en combat).
- **Migrations de tests ([EngagementBattleAttachmentTests.cs](tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/EngagementBattleAttachmentTests.cs), [SingleProvinceBattleCoherenceTests.cs](tests/WoF.Simulation.Tests/Combat/Tactical/Deployment/SingleProvinceBattleCoherenceTests.cs)).** Les 7 tests d’attente en renfort qui utilisaient une division hiérarchique vidée (`EmptyReinforcement`) placent désormais un renfort vivant en `ReinforcementWait` via `ParticipantWithoutSide`, `DeployedDivisionAtZeroPersonnelStillCompletesNextTick` devient `DeployedDivisionAtZeroPersonnelDissolvesAndClosesBattleWithWinner`, et `PreparedBattleWithdrawalSelectsFreeRearCellsDynamicallyAndReportsBlocked` conserve un second bataillon vivant afin de tester `WithdrawalBlocked` sur un bataillon vide sans dissoudre la division.

### Tests ajoutés et raison d’être

| Test | Raison d’être |
|---|---|
| `EmptyHierarchicalDivisionOutsideCombatIsDissolvedAndRemovedFromEngine` | Vérifier la dissolution hors combat (stationnée, en transit, en `ReinforcementWait`), le retrait de `SimulationEngine.Divisions`, l’exposition dans `DissolvedThisTick`, le refus de réajout/mouvement/engagement, l’exception si engagée, et la purge avant `ProcessEngagements` sur une province de sortie. |
| `EmptyHierarchicalDivisionCannotOpenOrReinforceEngagementsDirectly` | Prouver que les appels directs à `DetectProvinceEngagements` et `DetectTransitEngagements` ignorent une division hiérarchique vide à l’ouverture comme en renfort. |
| `DeployedDivisionAtZeroPersonnelDissolvesAndClosesBattleWithWinner` (migré) | Vérifier qu’une division déployée tombée à zéro homme dans une bataille tactique 1 vs 1 est dissoute sans retraite fantôme, ferme la bataille avec vainqueur, figure encore dans `BattleReport` et disparaît de `DissolvedThisTick` au tick suivant. |
| `DepletedAllyInMultiDivisionTacticalBattleIsExtractedAndDissolvedWhileBattleContinues` | Prouver qu’en bataille tactique 2 vs 1, un allié tombé à zéro homme est extrait de `TacticalBattle`, dissous et retiré de `SimulationEngine.Divisions` tandis que la bataille poursuit ses heures suivantes puis inclut encore la division dissoute au `BattleReport`. |
| `HierarchicalDivisionDepletedInLegacyBattleIsDissolvedAndClosesOrContinuesBattle` | Vérifier la dissolution en bataille Legacy (1 vs 1, 2 vs 1, annihilation mutuelle sans vainqueur, et appel direct à `EngagementSystem.ProcessEngagements` hors `SimulationEngine`). |
| `PartiallyDepletedHierarchicalAndLegacyDivisionsAreNotDissolved` | Garantir qu’une division hiérarchique gardant au moins un homme dans une autre compagnie et une division en mode `Legacy` à zéro homme ne sont jamais dissoutes. |