# WoF — Protocole des mesures de performance

À lire avant toute mesure, tout benchmark ou toute optimisation CPU/mémoire.

- Mesurer en Release, séquentiellement et selon le protocole demandé. Séparer les mesures sans profileur des captures de diagnostic.
- Conserver la configuration, l'échauffement, les répétitions, la version réelle du moteur, l'état Git et les références des résultats. Un nom de fichier ou le champ `Version` du benchmark peut ne pas identifier la version du moteur.
- Comparer aussi les états militaires et les compteurs fonctionnels. Distinguer le temps des phases, le tick complet, les allocations cumulées et la mémoire conservée. Ne pas masquer les passes lentes, ni présenter des générations GC comme des catégories indépendantes à additionner.
- `benchmark-results/` et `tests/WoF.Simulation.Tests/benchmark-archives/` sont ignorés par Git. Ne pas déplacer, supprimer, archiver ou ajouter des captures volumineuses à Git sans demande.
- Pour une modification documentaire seule, ne pas relancer de benchmark.
- Ne pas modifier les règles militaires dans une optimisation sans demande explicite. Pas d'optimisation ni de mise à jour ciblée sans mesure qui la justifie.
