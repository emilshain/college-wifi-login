# College Wi-Fi auto-login

Logs in automatically to the college captive portal at `http://172.16.16.16:8090`.

## Windows: click installer

Double-click `installer\\setup.exe`. A setup wizard installs the app. There is no account setup during installation. When the wizard finishes, you can tick the box to open the app. No Python is needed on that PC.

To remove it later, use Windows Settings -> Apps -> Installed apps -> College Wi-Fi Login -> Uninstall. The uninstaller removes the scheduled task and the tray icon too.

The window keeps a list of accounts. The login tries the first account. If it fails, it tries the next account, and so on. Use **Add account** for a backup account. Use **Import CSV** and **Export CSV** to move the list as a CSV file. The CSV format is the same as the college-wifi-login-app repo: a header row `username,password` and one `username,password` row per account. The file holds plain text passwords, so keep it safe.

The installer copies the login program to `%LOCALAPPDATA%\\CollegeWifiLogin` and adds the scheduled task `CollegeWifiLogin`. It also starts a tray icon at Windows logon. Check `%LOCALAPPDATA%\\CollegeWifiLogin\\login.log` to see what happened.

### Tray icon states

The tray icon (in the system tray or in the hidden icons overflow) shows one of five states:

| Icon | State |
|---|---|
| Green circle with a check | Connected to college Wi-Fi |
| Blue circle with a white dot | Online on another network; nothing to do |
| Gray circle with pause bars | Inactive: no college portal reachable |
| Orange circle with dots | Trying or retrying a login |
| Red circle with a cross | Login failed on all accounts |

Right-click the icon for **Try login now**, **Setup...** and **Exit**.

To build the app: `pip install pyinstaller` then `python -m PyInstaller --noconfirm --onefile --windowed --name CollegeWifiLogin app.py`. The app is `dist\\CollegeWifiLogin.exe`.

To build the installer: install Inno Setup, then run `ISCC.exe installer.iss`. The installer is `installer\\setup.exe`.

## Quick start (Windows with Python, Linux, macOS)

1. Install Python 3.
2. In this folder, run:

```
python install.py
```

The script asks for your college username and password, then asks if you want to add backup accounts. It saves them to `accounts.csv` (same CSV format as above) and the main account to `.env`, installs the Python packages, and sets up automatic login:

- **Windows**: a scheduled task `CollegeWifiLogin`. It runs on Wi-Fi connect, on wake from sleep, and every 5 minutes. If Windows asks for administrator rights, say Yes. A tray icon starts at logon and shows the login state.
- **Linux**: a systemd user timer that runs at boot and every 2 minutes (cron if systemd is not available).
- **macOS**: a LaunchAgent that runs at login, on network changes, and every 2 minutes.

Check `login.log` to see what happened. Each run that logs in, or that fails, is written there. The last state is also written to `state.json` for the tray icon.

Accounts are read from `accounts.csv` (header `username,password`). If that file is missing, the single account in `.env` (`COLLEGE_USER`, `COLLEGE_PASS`) is used instead. Both files are gitignored.

To remove the automatic login:

- Windows (PowerShell as administrator): `Unregister-ScheduledTask -TaskName CollegeWifiLogin -Confirm:$false`
- Windows tray icon: exit it from the tray menu, then remove the value `CollegeWifiLoginTray` from `HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run`
- Linux: `systemctl --user disable --now college-wifi-login.timer`
- macOS: `launchctl bootout gui/$(id -u)/com.college.wifi-login`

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

Run `python login.py` for one manual attempt. Add `--quiet` to skip the "already online" log lines.

Keep your password out of any file you commit or share.