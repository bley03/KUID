; Instalador de KUID (Inno Setup 6, gratuito: https://jrsoftware.org/isinfo.php)
; Se compila con tools\publicar.ps1, que le pasa la versión: ISCC /DAppVersion=1.1.0 installer\KUID.iss
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppExe "KUID.exe"

[Setup]
; NO cambies este AppId: es lo que permite que una versión nueva actualice a la anterior en vez de instalarse al lado.
AppId={{C10A27CB-5A56-4148-9DA9-B3C24017C3F4}
AppName=KUID
AppVersion={#AppVersion}
AppPublisher=KUID
; Instalación por usuario: no pide permisos de administrador, así la actualización silenciosa nunca se queda esperando un aviso de UAC.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\KUID
DisableProgramGroupPage=yes
DefaultGroupName=KUID
OutputDir=..\dist
OutputBaseFilename=KUID_Setup_{#AppVersion}
SetupIconFile=..\KUID.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Mismo nombre que el mutex de instancia única de App.xaml.cs: el instalador espera a que KUID se cierre antes de copiar archivos.
AppMutex=KUID_SingleInstance_Mutex
CloseApplications=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\KUID"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\KUID"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Instalación normal: casilla "Abrir KUID" al terminar.
Filename: "{app}\{#AppExe}"; Description: "Abrir KUID"; Flags: nowait postinstall skipifsilent
; Actualización automática (silenciosa): vuelve a abrir KUID sola.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent
