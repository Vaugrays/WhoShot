; Inno Setup 6 Script for WhoShot
; Modern Visual Intelligence & Screen Capture Suite (C# .NET 9)

#define MyAppName "WhoShot"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "REA Reverse-Engineering Suite"
#define MyAppURL "https://github.com/morluto/rea"
#define MyAppExeName "WhoShot.exe"

[Setup]
AppId={{9A817F20-6B8E-454C-B97D-4286D229193E}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=
OutputDir=..\dist
OutputBaseFilename=WhoShot_Setup_v{#MyAppVersion}
SetupIconFile=..\assets\icons\whoshot.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "Windows açılışında arka planda otomatik başlat"; GroupDescription: "Sistem:"

[Files]
Source: "..\src\WhoShot.UI\bin\Release\net9.0-windows10.0.19041.0\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\assets\icons\whoshot.ico"; DestDir: "{app}\assets\icons"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\assets\icons\whoshot.ico"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\assets\icons\whoshot.ico"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: startup
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\image\shell\WhoShotConvert"; ValueType: string; ValueName: ""; ValueData: "⚡ WhoShot ile Dönüştür & Optimize Et..."; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\image\shell\WhoShotConvert"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\image\shell\WhoShotConvert\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" --convert ""%1"""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\video\shell\WhoShotConvert"; ValueType: string; ValueName: ""; ValueData: "⚡ WhoShot ile Dönüştür & Optimize Et..."; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\video\shell\WhoShotConvert"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\video\shell\WhoShotConvert\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" --convert ""%1"""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell\WhoShotConvert"; ValueType: string; ValueName: ""; ValueData: "⚡ WhoShot ile Dönüştür & Optimize Et..."; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell\WhoShotConvert"; ValueType: string; ValueName: "Icon"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.webp\shell\WhoShotConvert\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" --convert ""%1"""; Flags: uninsdeletekey

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
