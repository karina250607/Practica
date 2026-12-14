; Установщик AUTOCAR (Inno Setup 6). Сборка: Build.ps1 -Installer
#define MyAppName "AUTOCAR — АИС автосалона"
#define MyAppVersion "1.0.1"
#define MyAppExe "Practica.exe"

[Setup]
AppId={{5E1F4C2A-8B7D-4A3E-9C1F-2D6B8A7E4F10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=AUTOCAR
DefaultDirName={autopf}\AUTOCAR
DefaultGroupName=AUTOCAR
DisableProgramGroupPage=yes
OutputDir=Output
OutputBaseFilename=AUTOCAR_Setup_{#MyAppVersion}
SetupIconFile=autocar.ico
UninstallDisplayIcon={app}\autocar.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
MinVersion=6.1sp1

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать значок на рабочем столе"; GroupDescription: "Дополнительно:"; Flags: unchecked

[Files]
Source: "..\Practica\bin\Release\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "autocar.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\AUTOCAR"; Filename: "{app}\{#MyAppExe}"; WorkingDir: "{app}"; IconFilename: "{app}\autocar.ico"; Comment: "АИС автосалона"
Name: "{group}\Удалить AUTOCAR"; Filename: "{uninstallexe}"
Name: "{autodesktop}\AUTOCAR"; Filename: "{app}\{#MyAppExe}"; WorkingDir: "{app}"; IconFilename: "{app}\autocar.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "Запустить AUTOCAR"; Flags: nowait postinstall skipifsilent

[Code]
function DotNetReady(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and (Release >= 461808);
  if not Result then
    MsgBox('Для AUTOCAR нужен .NET Framework 4.7.2 или новее. Установите его и запустите установку снова.', mbError, MB_OK);
end;

function InitializeSetup(): Boolean;
begin
  Result := DotNetReady();
end;
