; The single-file download: dist\DualcastSetup.exe. A standard Inno Setup package that unpacks the setup program and
; its files to a temporary folder, runs it, and returns its exit code. Build with build-setup.cmd.
;
; Unattended:  DualcastSetup.exe /VERYSILENT /ARGS="--install --mic --handover"   (options: see README)

#define Version "0.1.0"

[Setup]
AppId=Dualcast-setup
AppName=Dualcast
AppVersion={#Version}
AppPublisher=Jacob
AppPublisherURL=https://github.com/jacob-zino/Dualcast
VersionInfoVersion={#Version}
VersionInfoDescription=Dualcast setup
VersionInfoProductName=Dualcast
VersionInfoCopyright=MIT License
; The setup program does the installing, asks for permission itself if you tick something that needs it, and
; writes the uninstall entry.
PrivilegesRequired=lowest
CreateAppDir=no
Uninstallable=no
DisableWelcomePage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
MinVersion=10.0.22000
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=DualcastSetup
SetupIconFile=dualcast.ico
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Files]
Source: "..\DualcastSetup.exe"; DestDir: "{tmp}"
Source: "..\Dualcast.exe"; DestDir: "{tmp}"
Source: "..\DualcastProxy.exe"; DestDir: "{tmp}"
Source: "..\hfp.exe"; DestDir: "{tmp}"
Source: "..\README.md"; DestDir: "{tmp}"
Source: "..\LICENSE"; DestDir: "{tmp}"
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{tmp}"

[Code]
var
  Code: Integer;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    WizardForm.Hide;
    if not Exec(ExpandConstant('{tmp}\DualcastSetup.exe'), ExpandConstant('{param:ARGS|}'), ExpandConstant('{tmp}'), SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then
      Code := 1;
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := Code;
end;
