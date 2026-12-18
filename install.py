"""Set up automatic college Wi-Fi login on Windows, Linux or macOS.

Usage: python install.py
"""

import base64
import getpass
import os
import shutil
import subprocess
import sys
from xml.sax.saxutils import escape

import accounts

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT = os.path.join(HERE, "login.py")
ENV_FILE = os.path.join(HERE, ".env")
TASK_NAME = "CollegeWifiLogin"
LABEL = "com.college.wifi-login"
CRON_MARK = "# college-wifi-login"


def step(text):
    print(f"\\n==> {text}")


def run(cmd):
    print("   $", cmd if isinstance(cmd, str) else " ".join(cmd))
    return subprocess.run(cmd)


def env_value(value):
    """Quote a .env value so spaces, #, quotes and $ stay part of it."""
    if "'" not in value:
        return f"'{value}'"
    escaped = value.replace("\\\\", "\\\\\\\\").replace('"', '\\\\"')
    return f'"{escaped}"'


def setup_env():
    step("Check accounts")
    if accounts.load(HERE):
        print("   Accounts already saved, keeping them.")
        return
    user = input("   College username: ").strip()
    password = getpass.getpass("   College password (not shown): ")
    if not user or not password:
        sys.exit("Username and password are needed.")
    saved = [(user, password)]
    while input("   Add a backup account? [y/N]: ").strip().lower() in ("y", "yes"):
        backup_user = input("   Backup username: ").strip()
        backup_pass = getpass.getpass("   Backup password (not shown): ")
        if backup_user and backup_pass:
            saved.append((backup_user, backup_pass))
    accounts.save(saved, HERE)
    with open(ENV_FILE, "w", encoding="utf-8") as f:
        f.write(f"COLLEGE_USER={env_value(user)}\\nCOLLEGE_PASS={env_value(password)}\\n")
    print(f"   Saved {len(saved)} account(s) to accounts.csv.")


def install_deps():
    step("Check Python packages")
    try:
        import dotenv  # noqa: F401
        import requests  # noqa: F401
        print("   Packages already installed.")
        return
    except ImportError:
        pass
    r = run([sys.executable, "-m", "pip", "install", "-q", "-r", os.path.join(HERE, "requirements.txt")])
    if r.returncode != 0:
        sys.exit("pip install failed. Install requests and python-dotenv by hand, then run this again.")


# ---------- Windows ----------

WINDOWS_PS1 = r"""
try {
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
$action = New-ScheduledTaskAction -Execute '__EXE__' -Argument '__ARGS__' -WorkingDirectory '__HERE__'

$subNet = '<QueryList><Query Id="0" Path="Microsoft-Windows-NetworkProfile/Operational"><Select Path="Microsoft-Windows-NetworkProfile/Operational">*[System[EventID=10000]]</Select></Query></QueryList>'
$subWake = '<QueryList><Query Id="0" Path="System"><Select Path="System">*[System[Provider[@Name="Microsoft-Windows-Power-Troubleshooter"] and EventID=1]]</Select></Query></QueryList>'
$cls = Get-CimClass -ClassName MSFT_TaskEventTrigger -Namespace Root/Microsoft/Windows/TaskScheduler
$tNet = New-CimInstance -CimClass $cls -ClientOnly -Property @{Subscription=$subNet; Enabled=$true}
$tWake = New-CimInstance -CimClass $cls -ClientOnly -Property @{Subscription=$subWake; Enabled=$true}
$tTime = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 5) -RepetitionDuration (New-TimeSpan -Days 3650)

$principal = New-ScheduledTaskPrincipal -UserId '__USER__' -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 5) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable
Register-ScheduledTask -TaskName '__TASK__' -Action $action -Trigger $tNet,$tWake,$tTime -Principal $principal -Settings $settings -Force | Out-Null
exit 0
} catch {
  [Console]::Error.WriteLine($_.Exception.Message)
  exit 1
}
"""


def ps_quote(value):
    """Make text safe inside a single-quoted PowerShell string."""
    return value.replace("'", "''")


def run_ps_encoded(ps1, elevate):
    encoded = base64.b64encode(ps1.encode("utf-16le")).decode("ascii")
    if elevate:
        cmd = (
            "$p = Start-Process powershell -Verb RunAs -PassThru -Wait -ArgumentList "
            f"@('-NoProfile','-EncodedCommand','{encoded}'); exit $p.ExitCode"
        )
        return subprocess.run(["powershell.exe", "-NoProfile", "-Command", cmd])
    return subprocess.run(["powershell.exe", "-NoProfile", "-EncodedCommand", encoded])


def register_windows_task(exe, arguments, workdir):
    """Register the scheduled task. Returns 0 on success, no print."""
    user = f"{os.environ.get('USERDOMAIN', '')}\\\\{os.environ.get('USERNAME', getpass.getuser())}"
    # Unlock (Security log) is not used: reading that log needs administrator rights.
    # Wake, Wi-Fi connect and the 5 minute timer cover it without admin rights.
    ps1 = (
        WINDOWS_PS1.replace("__EXE__", ps_quote(exe))
        .replace("__ARGS__", ps_quote(arguments))
        .replace("__HERE__", ps_quote(workdir))
        .replace("__USER__", ps_quote(user))
        .replace("__TASK__", ps_quote(TASK_NAME))
    )
    r = run_ps_encoded(ps1, elevate=False)
    if r.returncode != 0:
        r = run_ps_encoded(ps1, elevate=True)
    return r.returncode


TRAY_AUTOSTART_NAME = "CollegeWifiLoginTray"


def register_tray_autostart(exe, arguments):
    """Start the tray icon at Windows logon. No admin rights needed."""
    import winreg
    command = f'"{exe}" {arguments}'
    with winreg.CreateKey(
        winreg.HKEY_CURRENT_USER, r"Software\\Microsoft\\Windows\\CurrentVersion\\Run"
    ) as key:
        winreg.SetValueEx(key, TRAY_AUTOSTART_NAME, 0, winreg.REG_SZ, command)


def install_windows():
    step("Register the scheduled task")
    pyw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
    exe = pyw if os.path.exists(pyw) else sys.executable
    code = register_windows_task(exe, f'"{SCRIPT}" --quiet', HERE)
    if code != 0:
        sys.exit("Could not register the task. Say Yes to the Windows administrator prompt, then run this again.")
    step("Set up the tray icon")
    tray_script = os.path.join(HERE, "tray.py")
    register_tray_autostart(exe, f'"{tray_script}" --tray')
    print("   Tray icon starts at logon.")
    try:
        subprocess.Popen([exe, tray_script, "--tray"])
    except OSError as e:
        print(f"   Could not start the tray icon now: {e}")


# ---------- Linux ----------

def install_linux():
    step("Set up a timer")
    if shutil.which("systemctl"):
        unit_dir = os.path.expanduser("~/.config/systemd/user")
        os.makedirs(unit_dir, exist_ok=True)
        service = f"""[Unit]
Description=College Wi-Fi auto login

[Service]
Type=oneshot
WorkingDirectory={HERE}
ExecStart="{sys.executable}" "{SCRIPT}" --quiet
"""
        timer = """[Unit]
Description=College Wi-Fi auto login timer

[Timer]
OnBootSec=20s
OnActiveSec=20s
OnUnitActiveSec=2min
Persistent=true

[Install]
WantedBy=timers.target
"""
        with open(os.path.join(unit_dir, "college-wifi-login.service"), "w", encoding="utf-8") as f:
            f.write(service)
        with open(os.path.join(unit_dir, "college-wifi-login.timer"), "w", encoding="utf-8") as f:
            f.write(timer)
        run(["systemctl", "--user", "daemon-reload"])
        r = run(["systemctl", "--user", "enable", "--now", "college-wifi-login.timer"])
        if r.returncode == 0:
            print("   Timer runs every 2 minutes.")
            return
        print("   systemd user timer failed, will try cron instead.")
    install_cron()


def install_cron():
    step("Set up cron jobs")
    if not shutil.which("crontab"):
        print("   No systemd and no crontab found. Run this command every 5 minutes by hand:")
        print(f'   "{sys.executable}" "{SCRIPT}" --quiet')
        return
    cur = subprocess.run(["crontab", "-l"], capture_output=True, text=True)
    text = cur.stdout if cur.returncode == 0 else ""
    if CRON_MARK in text:
        print("   Cron jobs already exist.")
        return
    lines = [
        CRON_MARK,
        f'@reboot "{sys.executable}" "{SCRIPT}" --quiet',
        f'*/5 * * * * "{sys.executable}" "{SCRIPT}" --quiet',
    ]
    new = text.rstrip("\\n") + "\\n" + "\\n".join(lines) + "\\n" if text.strip() else "\\n".join(lines) + "\\n"
    r = subprocess.run(["crontab", "-"], input=new, text=True)
    if r.returncode != 0:
        sys.exit("Could not write crontab.")
    print("   Cron runs the login at boot and every 5 minutes.")


# ---------- macOS ----------

def install_macos():
    step("Set up a LaunchAgent")
    agents = os.path.expanduser("~/Library/LaunchAgents")
    os.makedirs(agents, exist_ok=True)
    plist = os.path.join(agents, LABEL + ".plist")
    content = f"""<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>Label</key><string>{LABEL}</string>
    <key>ProgramArguments</key>
    <array>
        <string>{escape(sys.executable)}</string>
        <string>{escape(SCRIPT)}</string>
        <string>--quiet</string>
    </array>
    <key>WorkingDirectory</key><string>{escape(HERE)}</string>
    <key>RunAtLoad</key><true/>
    <key>StartInterval</key><integer>120</integer>
    <key>WatchPaths</key>
    <array>
        <string>/Library/Preferences/SystemConfiguration</string>
    </array>
    <key>StandardOutPath</key><string>/dev/null</string>
    <key>StandardErrorPath</key><string>/dev/null</string>
</dict>
</plist>
"""
    with open(plist, "w", encoding="utf-8") as f:
        f.write(content)
    uid = os.getuid()
    subprocess.run(["launchctl", "bootout", f"gui/{uid}/{LABEL}"], capture_output=True)
    r = subprocess.run(["launchctl", "bootstrap", f"gui/{uid}", plist], capture_output=True, text=True)
    if r.returncode != 0:
        r = subprocess.run(["launchctl", "load", "-w", plist], capture_output=True, text=True)
    if r.returncode != 0:
        sys.exit(f"Could not load the LaunchAgent: {r.stderr.strip()}")
    # launchd runs missed StartInterval timers after sleep, and WatchPaths fires on
    # network changes. login.py waits up to 60 s for Wi-Fi to come back after wake.
    print("   LaunchAgent runs at login, on network changes, and every 2 minutes.")


def main():
    if any(a in ("-h", "--help") for a in sys.argv[1:]):
        print(__doc__.strip())
        return
    setup_env()
    install_deps()
    if sys.platform == "win32":
        install_windows()
    elif sys.platform == "darwin":
        install_macos()
    elif sys.platform.startswith("linux"):
        install_linux()
    else:
        sys.exit(f"Unsupported system: {sys.platform}")

    step("Done")
    print("   Test now with:  python login.py")
    print("   Each run is logged in login.log. You can also set up Android and iPhone by hand (see README.md).")


if __name__ == "__main__":
    main()