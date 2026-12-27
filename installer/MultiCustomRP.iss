; Inno Setup script for Multi-CustomRP installer.
; Build: ISCC.exe installer\MultiCustomRP.iss (after dotnet publish to artifacts\publish\win-x64)

#define AppName "Multi-CustomRP"
#define AppVersion "2.0.0"
#define AppPublisher "ar5594"
#define AppExeName "MultiCustomRP.exe"
#define AppId "{{B7E5D2C4-6F1A-4C39-9D7E-2A4B8C6D1E20}"

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://github.com/ar5594/Discord-CustomRP
AppSupportURL=https://github.com/ar5594/Discord-CustomRP/issues
AppUpdatesURL=https://github.com/ar5594/Discord-CustomRP/releases
DefaultDirName={localappdata}\Programs\MultiCustomRP
DefaultGroupName=Multi-CustomRP
DisableProgramGroupPage=yes
ShowLanguageDialog=no
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
OutputDir=..\artifacts
OutputBaseFilename=MultiCustomRP-Setup-{#AppVersion}-win-x64
SetupIconFile=..\src\MultiCustomRP.App\Assets\logo.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName} {#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dynamic
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=LICENSE.txt
WizardImageFile=wizard-image.bmp
WizardSmallImageFile=wizard-small.bmp
WizardImageStretch=yes
CloseApplications=yes
RestartApplications=no
AllowNoIcons=yes
VersionInfoVersion=2.0.0.0
VersionInfoProductName=Multi-CustomRP
VersionInfoProductVersion=2.0.0.0
VersionInfoDescription=Multi-CustomRP Setup

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce

[Files]
Source: "..\artifacts\publish\win-x64\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Multi-CustomRP"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\Multi-CustomRP"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,Multi-CustomRP}"; Flags: nowait postinstall skipifsilent
