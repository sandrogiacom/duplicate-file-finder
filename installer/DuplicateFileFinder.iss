; Inno Setup script for Duplicate File Finder.
; Build with tools\build-installer.ps1 (passes MyAppVersion, SourceExe and OutputDir).

#ifndef MyAppVersion
  #error MyAppVersion is not defined. Pass /DMyAppVersion=x.y.z to ISCC.
#endif
#ifndef SourceExe
  #define SourceExe "..\dist\publish\DuplicateFileFinder.exe"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define MyAppName "Duplicate File Finder"
#define MyAppPublisher "Duplicate File Finder"
#define MyAppExeName "DuplicateFileFinder.exe"
#define MyAppURL "https://github.com/sandrogiacom/duplicate-file-finder"
#define MyAppId "{{196A75F7-0D37-41A3-82AB-18136C58D363}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyAppVersion}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup
DefaultDirName={autopf}\Duplicate File Finder
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
CloseApplications=yes
RestartApplications=no
OutputDir={#OutputDir}
OutputBaseFilename=DuplicateFileFinder-Setup-v{#MyAppVersion}-win-x64
SetupIconFile=..\src\DuplicateFileFinder\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
english.RemoveUserDataPrompt=Do you also want to remove your saved settings and logs?%n%nChoose No to keep them for a future installation.
brazilianportuguese.RemoveUserDataPrompt=Deseja também remover as configurações e os logs salvos?%n%nEscolha Não para mantê-los para uma instalação futura.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "{#MyAppExeName}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
function InitializeUninstall(): Boolean;
var
  DataDirectory: String;
begin
  Result := True;
  DataDirectory := ExpandConstant('{localappdata}\DuplicateFileFinder');
  if DirExists(DataDirectory) then
  begin
    if SuppressibleMsgBox(CustomMessage('RemoveUserDataPrompt'), mbConfirmation,
      MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
    begin
      DelTree(DataDirectory, True, True, True);
    end;
  end;
end;
