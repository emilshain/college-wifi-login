# College Wi-Fi auto-login

Logs in automatically to the college captive portal at `http://172.16.16.16:8090`.

## How the portal works

- Portal page: `http://172.16.16.16:8090/httpclient.html`
- Login request: `POST http://172.16.16.16:8090/login.xml`
- Form fields:

| field | value |
|---|---|
| mode | `191` |
| username | your college username |
| password | your password |
| a | current time in milliseconds (optional cache-buster) |
| producttype | `0` |

The portal identifies itself by being reachable at `172.16.16.16:8090`. The script only logs in when that address responds and normal internet access is unavailable.

Keep your password out of any file you commit or share.

## Windows

Runs on network connect, no console window. Files: `login.py`, `.env`.

1. Install Python 3.
2. `pip install -r requirements.txt`
3. Create `.env` from `.env.example` and put your username and password in it.
4. Register the scheduled task (PowerShell):

```powershell
$pyw = Join-Path (Split-Path (Get-Command python).Source) "pythonw.exe"
$dir  = "C:\Users\EmilShain\Code\college-wifi-login"
$action = New-ScheduledTaskAction -Execute $pyw -Argument "login.py" -WorkingDirectory $dir
$sub = '<QueryList><Query Id="0" Path="Microsoft-Windows-NetworkProfile/Operational"><Select Path="Microsoft-Windows-NetworkProfile/Operational">*[System[EventID=10000]]</Select></Query></QueryList>'
$cls = Get-CimClass -ClassName MSFT_TaskEventTrigger -Namespace Root/Microsoft/Windows/TaskScheduler
$trigger = New-CimInstance -CimClass $cls -ClientOnly -Property @{Subscription=$sub; Enabled=$true}
$principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 5) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable
Register-ScheduledTask -TaskName "CollegeWifiLogin" -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force
```

Every run is logged to `login.log`. Test by disconnecting and reconnecting to Wi-Fi.

## Android (MacroDroid)

Android can't run Python. Use MacroDroid (free) or Tasker.

1. Trigger: **Wi-Fi Connected** (leave network name empty to match any network).
2. Optional condition: HTTP GET `http://172.16.16.16:8090` must succeed, so it only fires on college Wi-Fi.
3. Action: **HTTP Request**
   - Method: POST
   - URL: `http://172.16.16.16:8090/login.xml`
   - Body type: Form data / x-www-form-urlencoded
   - Fields: `mode=191`, `username=...`, `password=...`, `producttype=0`, and `a=` a millisecond timestamp if your version supports a timestamp variable.

The phone's "Sign in to network" notification is normal. Tapping it opens the portal manually, but the macro should log in without it.

## iPhone / iPad (Shortcuts)

1. Shortcuts app -> Automation -> **+** -> **Wi-Fi** -> choose the campus network -> **Join Immediately**.
2. Add a **Get Contents of URL** action:
   - URL: `http://172.16.16.16:8090/login.xml`
   - Method: POST
   - Request Body: Form
   - Add the five fields above.
3. Allow the automation to run without asking. iOS Shortcuts may ask to confirm for some networks. Background automations can be less reliable than Android, so keep the portal page handy as a fallback.

## Linux (NetworkManager)

Save this as `/etc/NetworkManager/dispatcher.d/90-college-login` (chmod +x, owned by root) and keep the password in a root-only file or environment variable:

```sh
#!/bin/sh
[ "$2" = "up" ] || exit 0
echo "College portal login"
```

Then call your login script from there. A minimal curl version:

```sh
curl -s -X POST "http://172.16.16.16:8090/login.xml" \
  --data-urlencode "mode=191" \
  --data-urlencode "username=$COLLEGE_USER" \
  --data-urlencode "password=$COLLEGE_PASS" \
  --data-urlencode "a=$(date +%s%3N)" \
  --data-urlencode "producttype=0"
```

## Security

The portal's address is not unique to your college. A rogue network could also answer on `172.16.16.16` and capture the password. Keep the portal-reachable + offline checks in place, and only store credentials on devices you control.
