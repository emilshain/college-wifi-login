"""Set up automatic college Wi-Fi login on Windows, Linux or macOS.

Usage: python install.py
"""

import base64
import getpass
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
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


# ---------- accounts ----------

def accounts_path(folder=None):
    return os.path.join(folder or HERE, "accounts.csv")


def quote(value):
    if any(c in value for c in ',\n\r"'):
        return '"' + value.replace('"', '""') + '"'
    return value


def encode(items):
    lines = ["username,password"]
    for user, password in items:
        lines.append(f"{quote(user)},{quote(password)}")
    return "\n".join(lines) + "\n"


def _parse_rows(text):
    rows = []
    row = []
    field = []
    in_quotes = False
    i = 0
    n = len(text)

    def end_row():
        row.append("".join(field))
        field.clear()
        if any(part.strip() for part in row):
            rows.append(list(row))
        row.clear()

    while i < n:
        c = text[i]
        if in_quotes:
            if c == '"':
                if i + 1 < n and text[i + 1] == '"':
                    field.append('"')
                    i += 1
                else:
                    in_quotes = False
            else:
                field.append(c)
        elif c == '"':
            in_quotes = True
        elif c == ",":
            row.append("".join(field))
            field.clear()
        elif c == "\r":
            pass
        elif c == "\n":
            end_row()
        else:
            field.append(c)
        i += 1
    if field or row:
        end_row()
    return rows


def parse(text):
    if text.startswith("\ufeff"):
        text = text[1:]
    items = []
    for row in _parse_rows(text):
        if len(row) < 2:
            continue
        user = row[0].strip()
        password = row[1]
        if not user or not password.strip():
            continue
        if user.lower() == "username" and password.strip().lower() == "password":
            continue
        items.append((user, password))
    return items


def load_accounts(folder=None):
    path = accounts_path(folder)
    if os.path.exists(path):
        try:
            with open(path, encoding="utf-8-sig") as f:
                items = parse(f.read())
            if items:
                return items
        except OSError:
            pass
    try:
        from dotenv import dotenv_values
        values = dotenv_values(os.path.join(folder or HERE, ".env"))
    except Exception:  # noqa: BLE001
        values = {}
    user = (values.get("COLLEGE_USER") or os.environ.get("COLLEGE_USER") or "").strip()
    password = values.get("COLLEGE_PASS") or os.environ.get("COLLEGE_PASS") or ""
    if user and password:
        return [(user, password)]
    return []


def save_accounts(items, folder=None):
    with open(accounts_path(folder), "w", encoding="utf-8", newline="") as f:
        f.write(encode(items))


def setup_env():
    step("Check accounts")
    if load_accounts(HERE):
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
    save_accounts(saved, HERE)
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
    exe = find_winui_exe()
    if not exe:
        print("   CollegeWifiLogin.exe not found.")
        print("   Build it first: dotnet publish -c Release -r win-x64 -p:Platform=x64 --self-contained -o publish")
        print("   Or install via installer\\setup.exe, then run this script again.")
        return
    code = register_windows_task(exe, "--run-login", os.path.dirname(exe))
    if code != 0:
        sys.exit("Could not register the task. Say Yes to the Windows administrator prompt, then run this again.")
    step("Set up the tray icon")
    register_tray_autostart(exe, "--tray")
    print("   Tray icon starts at logon.")
    try:
        subprocess.Popen([exe, "--tray"])
    except OSError as e:
        print(f"   Could not start the tray icon now: {e}")


# ---------- Linux ----------

def find_winui_exe():
    candidates = [
        os.path.join(HERE, "publish", "CollegeWifiLogin.exe"),
        os.path.join(os.environ.get("LOCALAPPDATA", ""), "Programs", "CollegeWifiLogin", "CollegeWifiLogin.exe"),
    ]
    for c in candidates:
        if c and os.path.exists(c):
            return c
    return None


def install_linux():
    step("Linux auto-login")
    print("   Automatic login now runs through the Windows WinUI 3 app.")
    print("   Linux is no longer supported by this script.")
    return


def install_macos():
    step("macOS auto-login")
    print("   Automatic login now runs through the Windows WinUI 3 app.")
    print("   macOS is no longer supported by this script.")
    return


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
    print("   Run the WinUI app (CollegeWifiLogin.exe) to test. Accounts are saved in accounts.csv.")


if __name__ == "__main__":
    main()