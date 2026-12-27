; AgGrade Designer installer (Inno Setup 6)
;
; Do not compile this directly the first time. Run Build-Installer.ps1, which
; publishes the application, then calls this script with the right values.

#ifndef AppVersion
  #error AppVersion is not defined. Run Build-Installer.ps1 instead of compiling this script directly.
#endif
#ifndef PublishDir
  #error PublishDir is not defined. Run Build-Installer.ps1 instead of compiling this script directly.
#endif

#define AppName "AgGrade Designer"
#define AppPublisher "aggrade.org"
#define AppURL "https://aggrade.org"
#define AppExeName "AgGradeDesigner.exe"

[Setup]
; Never change AppId. Windows uses it to recognise an upgrade of the same product.
AppId={{8E0B6C52-3F47-4D19-A6C1-5B92E7D40F3A}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
AppUpdatesURL={#AppURL}
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup

DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
AllowNoIcons=yes
LicenseFile=..\LICENSE
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=no
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExeName}

; Installs for all users. /CURRENTUSER on the command line installs without admin rights.
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=commandline

; 64-bit Windows 10 or later.
MinVersion=10.0
#if Ver >= 0x06030000
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#else
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
#endif

SetupIconFile=..\Application\AgGradeDesigner\Icon\AgGradeDesigner.ico
WizardStyle=modern
WizardImageFile=InstallerBanner.bmp
WizardSmallImageFile=InstallerSmallLogo.bmp
Compression=lzma2/max
SolidCompression=yes
OutputDir=.
OutputBaseFilename=AgGradeDesigner-Setup-{#AppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Debug symbols and API documentation are left out. They add over 100 MB and the application does not use them.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,HaulBuilder.xml"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "ReleaseNotes.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{group}\Release Notes"; Filename: "{app}\ReleaseNotes.txt"
Name: "{group}\AgGrade on the Web"; Filename: "{#AppURL}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent unchecked
Filename: "{app}\ReleaseNotes.txt"; Description: "View the Release Notes"; Flags: nowait postinstall shellexec skipifsilent unchecked

[Messages]
BeveledLabel=(C) andy@britishideas.com

; User settings in %APPDATA%\AgGrade Designer are deliberately kept on uninstall.
