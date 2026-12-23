; Inno Setup 6 script for VM Vault. Built by build.ps1 (pass /DAppVersion=x.y.z /DPublishDir=...).
; Per-user install (no administrator rights). The vault lives in %LOCALAPPDATA%\VMVault and is never
; removed by updates or uninstall.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif

#define AppName "VM Vault"
#define AppExe "VMVault.exe"
; Internal taskbar identity, never shown. Changing it would break icons already pinned by users.
#define AppId "Ares.VMVault"

[Setup]
AppId={{8C2E1F4B-5A7D-4E39-9B1C-6F0D2A3E7B51}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Abyss
AppPublisherURL=https://github.com/abyssnx
AppCopyright=© 2026 Abyss
InfoBeforeFile=aviso-sin-firma.txt
DefaultDirName={autopf}\VM Vault
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts
OutputBaseFilename=VMVault-Setup-{#AppVersion}
SetupIconFile=..\src\VMVault.App\Assets\vmvault.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
AppMutex=VMVault.SingleInstance
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; GroupDescription: "Accesos directos:"
Name: "autostart"; Description: "Iniciar VM Vault con Windows (minimizado en el área de notificación)"; GroupDescription: "Opciones:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; AppUserModelID: "{#AppId}"; Comment: "Gestión de máquinas virtuales y credenciales"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; AppUserModelID: "{#AppId}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "VMVault"; ValueData: """{app}\{#AppExe}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "Abrir VM Vault"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "KillApp"

[UninstallDelete]
; Only program files. The user's vault in %LOCALAPPDATA%\VMVault is intentionally kept.
Type: filesandordirs; Name: "{app}"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    SuppressibleMsgBox('VM Vault se ha desinstalado.' #13#10#13#10 +
      'Tu bóveda y tus copias de seguridad se conservan en:' #13#10 +
      ExpandConstant('{localappdata}\VMVault') + #13#10#13#10 +
      'Elimínala manualmente solo si estás seguro de que ya no la necesitas.', mbInformation, MB_OK, IDOK);
end;
