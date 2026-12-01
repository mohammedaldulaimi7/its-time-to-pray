; Its Time to Pray - Windows setup
;
; Builds: "dist\ItsTimeToPray-Setup-<version>.exe"
;   "C:\Users\Moham\AppData\Local\Programs\Inno Setup 6\ISCC.exe" tools\setup\ItsTimeToPray.iss
;
; The setup installs the signed MSIX package (the app needs package
; identity - the adhan toast plays from ms-appx:/// only) and places the
; desktop shortcut. Removal happens through Windows Settings, where the
; package appears like any other app (no uninstaller here on purpose:
; Inno cannot remove app data, Windows does).
;
; NOTE: this file is UTF-8 with BOM on purpose - Inno Setup reads plain
; ANSI otherwise, which would mangle the Arabic shortcut name.

; Relative paths below resolve against the working directory, so compile
; from tools\setup:  ISCC.exe ItsTimeToPray.iss
#define SrcRoot "..\.."
#define PkgVersion "1.0.0.30"
#define PkgName "com.itstimetopray.app"
// The package folder and file names are derived from PkgVersion so a
// version bump can never ship an older MSIX inside a newer-named setup.
#define PkgDir SrcRoot + "\src\ItsTimeToPray.App\AppPackages\ItsTimeToPray.App_" + PkgVersion + "_Test"
#define MsixFile "ItsTimeToPray.App_" + PkgVersion + "_x64.msix"
#define CertFile "ItsTimeToPray.App_" + PkgVersion + "_x64.cer"
#define DepFile PkgDir + "\Dependencies\x64\Microsoft.WindowsAppRuntime.1.8.msix"
#define AppInstallDir "C:\Program Files\WindowsApps\com.itstimetopray.app_" + PkgVersion + "_x64__x7pa98qz33akr"
#define AppExe AppInstallDir + "\ItsTimeToPray.App.exe"
#define ShortcutName "حان الآن وقت الصلاة"

[Setup]
AppId={{6F1B4C7A-93E2-4D58-B0A7-2C9E51F8D3B6}
AppName=Its Time to Pray
AppVersion={#PkgVersion}
AppPublisher=ItsTimeToPray Dev
DefaultDirName={localappdata}\ItsTimeToPray
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#SrcRoot}\dist
OutputBaseFilename=ItsTimeToPray-Setup-{#PkgVersion}
Compression=lzma2/fast
SolidCompression=no
MinVersion=10.0.17763
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
Uninstallable=no
WizardStyle=modern
ShowLanguageDialog=no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"

[Files]
Source: "{#PkgDir}\{#MsixFile}"; DestDir: "{tmp}"; Flags: dontcopy
Source: "{#PkgDir}\{#CertFile}"; DestDir: "{tmp}"; Flags: dontcopy
Source: "{#DepFile}"; DestDir: "{tmp}"; Flags: dontcopy
Source: "Install-App.ps1"; DestDir: "{tmp}"; Flags: dontcopy

[Icons]
Name: "{userdesktop}\{#ShortcutName}"; Filename: "{#AppExe}"; WorkingDir: "{#AppInstallDir}"; Comment: "Prayer times, adhan alarms and athkar"; Tasks: desktopicon

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
  Cmd: String;
begin
  Result := '';

  ExtractTemporaryFile('{#MsixFile}');
  ExtractTemporaryFile('{#CertFile}');
  ExtractTemporaryFile('Microsoft.WindowsAppRuntime.1.8.msix');
  ExtractTemporaryFile('Install-App.ps1');

  Cmd :=
    '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' +
    ExpandConstant('{tmp}') + '\Install-App.ps1"' +
    ' -Msix "' + ExpandConstant('{tmp}') + '\{#MsixFile}"' +
    ' -Dependency "' + ExpandConstant('{tmp}') + '\Microsoft.WindowsAppRuntime.1.8.msix"' +
    ' -Cert "' + ExpandConstant('{tmp}') + '\{#CertFile}"' +
    ' -Version {#PkgVersion}' +
    ' -PackageName {#PkgName}';

  if not Exec('powershell.exe', Cmd, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := 'Could not start Windows PowerShell to install the application package.'
  else if ResultCode <> 0 then
    Result := Format('Installing the application package failed (PowerShell exit code %d).', [ResultCode]);
end;
