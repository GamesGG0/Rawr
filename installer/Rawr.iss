#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
AppId={{7C2B4E1A-5F3D-4B8E-9A61-2D0C8E4F7B35}
AppName=Rawr
AppVersion={#AppVersion}
AppVerName=Rawr {#AppVersion}
AppPublisher=Kiisum!
AppPublisherURL=https://github.com/PanConKisu/Rawr
AppSupportURL=https://github.com/PanConKisu/Rawr/issues
DefaultDirName={autopf}\Kiisum!\Rawr
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=admin
OutputDir=..\artifacts
OutputBaseFilename=Rawr-Setup-{#AppVersion}
SetupIconFile=..\src\Rawr\Assets\rawr.ico
UninstallDisplayIcon={app}\Rawr.exe
UninstallDisplayName=Rawr
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
LZMANumBlockThreads=4
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
AppMutex=Kiisum.Rawr
CloseApplications=yes
RestartApplications=no
LanguageDetectionMethod=none

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Rawr"; Filename: "{app}\Rawr.exe"
Name: "{autodesktop}\Rawr"; Filename: "{app}\Rawr.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Rawr.exe"; Description: "{cm:LaunchProgram,Rawr}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Rawr.exe"; Parameters: "--updated"; Flags: nowait runasoriginaluser skipifnotsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{7C2B4E1A-5F3D-4B8E-9A61-2D0C8E4F7B35}_is1';
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

procedure InitializeWizard;
begin
  if CompareText(RemoveBackslashUnlessRoot(WizardForm.DirEdit.Text), ExpandConstant('{localappdata}\Programs\Rawr')) = 0 then
    WizardForm.DirEdit.Text := ExpandConstant('{autopf}\Kiisum!\Rawr');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Uninstaller: String;
  Code: Integer;
begin
  Result := '';
  if RegQueryStringValue(HKCU, UninstallKey, 'UninstallString', Uninstaller) then
    Exec(RemoveQuotes(Uninstaller), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep <> usUninstall then exit;
  if RegQueryStringValue(HKCU, RunKey, 'Rawr', Command) and
     (Pos(Lowercase(ExpandConstant('{app}')), Lowercase(Command)) > 0) then
    RegDeleteValue(HKCU, RunKey, 'Rawr');
end;
