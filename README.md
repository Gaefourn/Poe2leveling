# Poe2leveling

Overlay Windows de guide de campagne Path of Exile 2 (Acts 1 à 4), en français avec les termes du jeu en anglais.

## Installation

1. Télécharge **`PoE2Guide-Setup.exe`** depuis la dernière [Release](https://github.com/Gaefourn/Poe2leveling/releases/latest) et lance-le (pas besoin d'être admin).
   Windows SmartScreen peut afficher « Windows a protégé votre ordinateur » (l'installeur n'est pas signé) : clique sur « Informations complémentaires » → « Exécuter quand même ».
2. L'app s'installe dans `%LOCALAPPDATA%\Programs\PoE2Guide`, avec un raccourci dans le menu Démarrer (et sur le Bureau si tu coches la case).
3. Pour les mises à jour : menu ☰ → « Mettre à jour l'app ». Désinstallation : Paramètres Windows → Applications.

## Respect des Terms of Service

- Lit `Client.txt` en lecture seule (pour suivre les zones), rien d'autre.
- N'envoie aucune entrée au jeu, ne lit pas sa mémoire, ne modifie aucun fichier du jeu.
- Seule connexion réseau : GitHub, et uniquement quand tu cliques sur « Mettre à jour l'app ».

## Développement

- `build.ps1` : compile `dist\PoE2Guide.exe` avec le csc.exe de .NET Framework 4 (fourni par Windows).
- `release.ps1 1.0.1 "notes"` : met à jour la version, compile l'exe et l'installeur (Inno Setup 6, `installer\PoE2Guide.iss`), commit, tag, push et crée la Release GitHub.
