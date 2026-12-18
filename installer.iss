[Setup]
AppName=College Wi-Fi Login
AppVersion=1.0
AppPublisher=College Wi-Fi Login
DefaultDirName={localappdata}\Programs\CollegeWifiLogin
DefaultGroupName=College Wi-Fi Login
OutputDir=installer
OutputBaseFilename=setup
Compression=lzma
SolidCompression=yes
PrivilegesRequired=lowest
CloseApplications=yes
UninstallDisplayIcon={app}\CollegeWifiLogin.exe
WizardStyle=modern
DisableProgramGroupPage=yes

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\College Wi-Fi Login"; Filename: "{app}\CollegeWifiLogin.exe"
Name: "{group}\Uninstall College Wi-Fi Login"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\CollegeWifiLogin.exe"; Description: "Launch College Wi-Fi Login"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -WindowStyle Hidden -Command ""Stop-Process -Name CollegeWifiLogin -Force -ErrorAction SilentlyContinue; Start-Sleep -Seconds 1; Start-Process -FilePath '{app}\CollegeWifiLogin.exe' -ArgumentList '--uninstall' -Wait; Start-Sleep -Seconds 4"""; Flags: runhidden waituntilterminated; RunOnceId: "UninstallCollegeWifiLogin"

[UninstallDelete]
Type: files; Name: "{app}\accounts.csv"
Type: files; Name: "{app}\state.json"
Type: files; Name: "{app}\.env"
Type: files; Name: "{app}\login.log"
Type: dirifempty; Name: "{app}"