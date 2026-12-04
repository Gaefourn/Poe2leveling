; Installeur PoE2 Guide (Inno Setup 6). Compilé par release.ps1 :
;   ISCC.exe /DMyVersion=1.2.3 installer\PoE2Guide.iss
; Installation par utilisateur (pas besoin d'admin) dans %LOCALAPPDATA%\Programs\PoE2Guide,
; pour que le bouton « Mettre à jour l'app » puisse remplacer les fichiers sans droits admin.

#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif

[Setup]
AppId={{6F1B2C7E-4D3A-4E8B-9C21-5A7D0E3F9B42}
AppName=PoE2 Guide
AppVersion={#MyVersion}
AppPublisher=Gaefourn
AppPublisherURL=https://github.com/Gaefourn/Poe2leveling
DefaultDirName={localappdata}\Programs\PoE2Guide
DefaultGroupName=PoE2 Guide
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=PoE2Guide-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\PoE2Guide.exe
SetupIconFile=..\src\app.ico
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; GroupDescription: "Raccourcis :"

[Files]
Source: "..\dist\PoE2Guide.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\guide.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\guide.en.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\gems.tsv"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\PoE2 Guide"; Filename: "{app}\PoE2Guide.exe"
Name: "{group}\Désinstaller PoE2 Guide"; Filename: "{uninstallexe}"
Name: "{userdesktop}\PoE2 Guide"; Filename: "{app}\PoE2Guide.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PoE2Guide.exe"; Description: "Lancer PoE2 Guide"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: "{app}\*.old"
Type: files; Name: "{app}\*.new"
