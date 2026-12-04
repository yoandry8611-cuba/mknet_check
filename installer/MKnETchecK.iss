; ===========================================================================
;  MKnETchecK - Instalador (Inno Setup 6)
;  Compilar:  ISCC.exe /DMyAppVersion=1.0.0 /DSourceDir=..\publish\win-x64 MKnETchecK.iss
;  (el script build.ps1 de la raíz lo hace automáticamente)
; ===========================================================================
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif
#define MyAppName "MKnETchecK"
#define MyAppExe  "MKnETchecK.exe"
#define RunKey    "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
AppId={{B7E1F0A4-5C3D-4E8B-9A21-6D4F0C7E1A55}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=MKnETchecK
VersionInfoVersion={#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=MKnETchecK_Setup
SetupIconFile=MKnETchecK.ico
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
WizardStyle=modern
WizardImageFile=wizard.bmp
WizardSmallImageFile=wizard_small.bmp
Compression=lzma2/max
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; Instala solo para el usuario actual sin pedir administrador; el asistente permite elegir "para todos los usuarios".
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
; Si MKnETchecK está en ejecución (bandeja), el instalador la cierra y la vuelve a abrir al terminar una actualización.
AppMutex=MKnETchecK_SingleInstance_Mutex
CloseApplications=yes
RestartApplications=no
CloseApplicationsFilter=*.exe
ChangesAssociations=no
DisableWelcomePage=no

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
spanish.StartupTask=Iniciar MKnETchecK automáticamente al iniciar Windows (en la bandeja del sistema)
english.StartupTask=Start MKnETchecK automatically when Windows starts (in the system tray)
spanish.LaunchApp=Iniciar MKnETchecK ahora
english.LaunchApp=Launch MKnETchecK now
spanish.AskDeleteData=¿Quieres eliminar también tus chequeadores, historial y configuración?%n%nSi pulsas «No», se conservarán por si vuelves a instalar MKnETchecK.
english.AskDeleteData=Do you also want to delete your checkers, history and settings?%n%nIf you choose "No" they are kept in case you reinstall MKnETchecK.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startupicon"; Description: "{cm:StartupTask}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; IconFilename: "{app}\{#MyAppExe}"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Registry]
; Inicio con Windows (HKCU, no requiere administrador). La propia aplicación puede activarlo/desactivarlo en Configuración.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExe}"" --minimized"; Flags: uninsdeletevalue; Tasks: startupicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Por si el usuario activó el inicio automático desde la propia aplicación.
    RegDeleteValue(HKCU, '{#RunKey}', '{#MyAppName}');
    if not UninstallSilent then
      if MsgBox(CustomMessage('AskDeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(ExpandConstant('{localappdata}\{#MyAppName}'), True, True, True);
  end;
end;
