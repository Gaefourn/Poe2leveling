# Poe2leveling

Overlay Windows de guide de campagne Path of Exile 2 (Acts 1 à 4), en français avec les termes du jeu en anglais.

## Installation

1. Télécharge `PoE2Guide.exe`, `guide.json` et `gems.tsv` depuis la dernière [Release](https://github.com/Gaefourn/Poe2leveling/releases/latest).
2. Mets-les dans un même dossier et lance `PoE2Guide.exe`.
3. Pour les mises à jour : menu ☰ → « Mettre à jour l'app ».

## Respect des Terms of Service

- Lit `Client.txt` en lecture seule (pour suivre les zones), rien d'autre.
- N'envoie aucune entrée au jeu, ne lit pas sa mémoire, ne modifie aucun fichier du jeu.
- Seule connexion réseau : GitHub, et uniquement quand tu cliques sur « Mettre à jour l'app ».

## Développement

- `build.ps1` : compile `dist\PoE2Guide.exe` avec le csc.exe de .NET Framework 4 (fourni par Windows).
- `release.ps1 1.0.1 "notes"` : met à jour la version, compile, commit, tag, push et crée la Release GitHub.
