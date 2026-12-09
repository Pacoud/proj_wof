@AGENTS.md

## Spécifique à Claude Code

- `docs/CONCEPTION_WOF.md` n'est pas importé ici, pour ne pas charger 45 Ko à chaque session : le lire au début d'une tâche de conception ou d'implémentation, puis seulement les sections utiles.
- Vérifier chaque itération dans une copie du dépôt (`git archive HEAD`, plus les fichiers saisis), en Release sous Debian WSL, avant les mutations jetables.
- Compiler et tester via WSL : wsl -d Debian -- bash -lc "cd '/mnt/c/Users/carlo/Documents/Travaux_M2/Projets_perso/proj_wof' && dotnet build PrototypeWoF.slnx -c Release && dotnet test PrototypeWoF.slnx -c Release --no-build"
