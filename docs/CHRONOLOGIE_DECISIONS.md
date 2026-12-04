# WoF — Chronologie des choix de conception

**Utilité :** retrouver *pourquoi* le modèle actuel existe et distinguer une décision approuvée d'une hypothèse ou d'un correctif purement technique. Les références `[A:Mxxxx]` et `[B:Mxxxx]` renvoient aux transcriptions du dossier local `passation/`. `[C:22-11]` désigne les décisions prises avec Claude les 21 et 22 novembre 2026, détaillées en tête de `CONCEPTION_WOF.md`.

| Date | Décision / question | Statut | Source |
|---|---|---|---|
| 26 sept. 2026 | Imaginer un grand-strategy proche de HOI4/BlackICE, plus réaliste mais toujours amusant | Vision exprimée | [A:M0013](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0013) |
| 26–27 sept. | Démarrer par un prototype réduit, C#/.NET, puis l'étendre par itérations testables | Retenu | [A:M0015–M0024](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0015) |
| 28 sept. | Déplacements entre provinces adjacentes ; terrains, routes, carburant et coûts intégrés au tick | Retenu pour le prototype | [A:M0070–M0078](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0070) |
| 29 sept. | Contrôle des provinces, état de guerre, blocage des déplacements ennemis, engagements liés aux mouvements | Retenu | [A:M0086–M0096](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0086) |
| 29–30 sept. | Retraite vers province alliée sûre ; demi-tour physiquement cohérent sur un axe | Retenu | [A:M0104–M0115](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0104) |
| 30 sept. | `Broken` réservé à la défaite/rupture plutôt qu'à un seuil général arbitraire | Retenu comme principe | [A:M0120](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0120) |
| 30 sept. | Rencontres entre divisions mobiles : pas d'avantage automatique « attaquant/défenseur », mais les contraintes de terrain restent actives | Retenu | [A:M0126–M0132](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0126) |
| 30 sept.–1 oct. | Ne pas se contenter d'une confrontation statistique ; poser les bases d'une simulation du combat granulaire | Retenu | [A:M0153–M0165](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0153) |
| 1–2 oct. | Représenter pertes humaines et pertes de véhicules/équipages distinctement | Souhait à approfondir | [A:M0165–M0173](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0165) |
| 2–13 oct. | Interface Avalonia minimale, visualisation des engagements, tableau de renseignements et ledger des pertes | Retenu pour prototype/observabilité | [A:M0179–M0211](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0179) |
| **13 oct.** | **Bataille = ensemble évolutif d'affrontements locaux et non duel entre divisions** | **Retenu** | [A:M0214–M0219](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0214) |
| 13 oct. | Seconde Guerre mondiale comme référence initiale | Retenu explicitement | [A:M0216](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0216) |
| **13 oct.** | **Graphe tactique + géométrie locale ; bataillon commande, compagnie agit** | **Retenu** | [A:M0218–M0221](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0218) |
| 13 oct. | Ultra-fine simulation réservée potentiellement aux lieux physiquement complexes, **après** le socle hybride | Perspective future, priorité au hybride | [A:M0222–M0226](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0222) |
| 13 oct. | Tester conceptuellement la possibilité de batailles type Seelow impliquant de très nombreuses unités | Exigence de scalabilité, pas plafond fixé | [A:M0228–M0231](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0228) |
| 13–16 oct. | Transition A/B/C/D : hiérarchie, stocks uniques, benchmarks, terrain tactique | Feuille de route, partiellement réalisée | [A:M0436](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0436) |
| **17 oct.** | **Le joueur ordonne aux divisions ; bataillons et compagnies commandés automatiquement ; vue granulaire inspectable** | **Retenu explicitement** | [A:M0326–M0328](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0326) |
| 18–19 oct. | Détection graduée et transmission des observations ; radios, messagers, délais et pertes de moyens radio | Retenu comme direction, sous-systèmes ajoutés | [A:M0369–M0387](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0369) |
| 20–21 oct. | Revenir aux mécanismes de combat après les profils de performance ; dissocier A/B/C/D du découpage C2.4 | Retenu | [A:M0424–M0436](passation/TRANSCRIPTION_A_Prototype_strategique.md#a-m0424) |
| 17 nov. | Cohésion de compagnie versus organisation divisionnaire et suppression ; remonter les dommages sans double comptage | Direction retenue et implémentations ultérieures rapportées | [B:M0233–M0244](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0233) |
| **17 nov.** | **Une percée locale rend les bataillons voisins vulnérables sans malus artificiel automatique ; flanc et pression par secteur** | **Direction retenue, mécanique future** | [B:M0238–M0240](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0238) |
| 18 nov. | Persistance des états des compagnies au-delà des batailles et récupération cohérente | Implémentation rapportée/testée | [B:M0248–M0271](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0248) |
| 20 nov. | Les rapports tactiques ne doivent contenir que des données de renseignement autorisées à un bataillon | Retenu, vérifié partiellement | [B:M0321–M0348](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0321) |
| **20 nov.** | **9n : arbitrage consultatif entre secteurs ; pas d'ordre physique, pas de connaissance ennemie cachée** | **Validé, 750 tests à ce stade** | [B:M0348](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0348) |
| 20 nov. | 9n.1 : valider et figer les situations avant publication ; rejeter les rapports incohérents | Correctifs suivis ; validation finale communiquée ultérieurement | [B:M0350–M0357](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0350) |
| **20 nov.** | **Commit `14a7140`, 756 tests Release réussis, 0 erreur / 0 avertissement, branche `feature/c2-1-tactical-battle-core`** | **Dernier état explicitement communiqué par le créateur** | [B:M0357](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0357) |
| 20 nov. | 9o envisagée : convertir une recommandation en intention de renforcement sans mouvement ; validation d'exécution ultérieure | Proposition, requiert accord sur le contrat | [B:M0358](passation/TRANSCRIPTION_B_Reprise_WoF.md#b-m0358) |
| 21–22 nov. | Jeu solo ; déterminisme sur une machine ; multijoueur lointain | Retenu | [C:22-11] |
| 21–22 nov. | Temps réel avec pause ; tick d'une heure, 30 minutes à explorer | Retenu | [C:22-11] |
| **21–22 nov.** | **Une bataille = une province ; province ≈ 25 km ⊃ grands secteurs ≈ 1–1,5 km ⊃ petits secteurs ≈ 200 m ; zone arrière par camp** | **Retenu, remplace le champ de bataille local de B:M0022** | [C:22-11] |
| **21–22 nov.** | **Petits secteurs en grille hexagonale régulière, invisible pour le joueur** | **Retenu** | [C:22-11] |
| 21–22 nov. | Emprise des compagnies (C2.4b.3) confirmée : à brancher, pas à supprimer | Retenu | [C:22-11] |
| 21–22 nov. | Terrain défini au niveau fin, régénéré depuis une graine ; seules les modifications sont stockées ; génération seulement là où il y a des troupes | Retenu | [C:22-11] |
| **21–22 nov.** | **Échelon régiment : Division → Régiment → Bataillon → Compagnie** | **Retenu, modifie §3 de la conception** | [C:22-11] |
| 21–22 nov. | Le joueur ne donne que des déplacements ; mission d'attaque pour la division entrante, de défense pour celle présente, rencontre si arrivée simultanée | Retenu | [C:22-11] |
| 21–22 nov. | Posture de tir selon la mission, discipline de feu, secteurs calmes | Retenu, non implémenté | [C:22-11] |
| 21–22 nov. | Contrôle : petit secteur au dernier occupant seul, bascule par encerclement ; grand secteur à qui tient tous ses petits secteurs ; province à un seuil | Retenu ; seuil et hystérésis à fixer | [C:22-11] |
| 21–22 nov. | Fin d'engagement sur ordre de retraite ou décision du QG ; bataillon qui décroche reste dans la province ; encerclement et reddition | Retenu | [C:22-11] |
| 21–22 nov. | Le joueur voit ce qui a remonté jusqu'à ses QG divisionnaires ; forces amies connues par rapports avec délais (présences fantômes) | Retenu, non implémenté | [C:22-11] |
| 21–22 nov. | Combat Legacy = reliquat à retirer ; organisation divisionnaire dérivée de la cohésion | Retenu | [C:22-11] |
| 21–22 nov. | Priorités : combat universel, puis artillerie ; types de compagnies MG → mortiers → antichar → antiaérien → blindés ; nuit, météo, aérien et naval plus tard | Retenu | [C:22-11] |
| 21–22 nov. | Chaque échelon engage sa propre réserve (réponse possible pour 9o) | Proposition de Claude, non validée | [C:22-11] |

## Les cinq choix à ne pas « redécider » sans raison

1. **WoF est un grand-strategy jouable**, pas un wargame où le joueur doit déplacer chaque compagnie.
2. **Un bataillon commande et coordonne tactiquement, tandis que les compagnies portent les ressources, l'action et les pertes physiques.**
3. **Graphe de secteurs + géométrie locale** : topologie, ligne de vue et accessibilité ne sont pas interchangeables.
4. **Les rapports et décisions respectent le brouillard de guerre et la propagation du renseignement.**
5. **Les résultats locaux et les stocks sont uniques, traçables et agrégés aux niveaux supérieurs.**

## Ce qui a seulement été envisagé

- Résolution ultra-fine des zones très complexes ; géométrie urbaine riche, bâtiments, altitude détaillée.
- IA de généraux avec traits de personnalité, rôle des sous-officiers, doctrines nationales complètement opérationnelles.
- Modèles tactiques élaborés d'enveloppement, réactions aux flancs, multi-engagements à l'échelle d'un front massif.
- Contrôle manuel facultatif des bataillons dans une future interface.
- Valeurs numériques précises des formations, sous-ticks et seuils de combat. *(Les tailles de référence des provinces et des secteurs ont été retenues le 22 nov. ; voir la conception.)*

**Pour chacune de ces pistes, Claude doit demander une décision de conception avant d'en faire une obligation structurante.**
