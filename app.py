"""College Wi-Fi login setup window, tray mode, and the bundled login worker."""

import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import accounts
import install
import login

WORKER_NAME = "CollegeWifiLogin.exe"
RUN_FLAG = "--run-login"
TRAY_FLAG = "--tray"


def run_worker(quiet):
    login.main(quiet=quiet)


def _files_match(a, b):
    try:
        if os.path.getsize(a) != os.path.getsize(b):
            return False
    except OSError:
        return False
    import hashlib
    def digest(path):
        h = hashlib.sha256()
        with open(path, "rb") as f:
            for chunk in iter(lambda: f.read(1024 * 1024), b""):
                h.update(chunk)
        return h.hexdigest()
    try:
        return digest(a) == digest(b)
    except OSError:
        return False


def _stop_installed_worker(worker):
    escaped = worker.replace("'", "''")
    script = (
        "Get-CimInstance Win32_Process -Filter \"Name='" + WORKER_NAME + "'\" | "
        "Where-Object { $_.ExecutablePath -eq '" + escaped + "' } | "
        "ForEach-Object { Stop-Process -Id $_.ProcessId -Force }"
    )
    try:
        subprocess.run(
            ["powershell.exe", "-NoProfile", "-Command", script],
            capture_output=True, timeout=15,
        )
    except Exception:
        pass


def install_target():
    if getattr(sys, "frozen", False):
        target = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "CollegeWifiLogin")
        os.makedirs(target, exist_ok=True)
        worker = os.path.join(target, WORKER_NAME)
        if os.path.normcase(os.path.abspath(sys.executable)) != os.path.normcase(os.path.abspath(worker)):
            if not _files_match(sys.executable, worker):
                _stop_installed_worker(worker)
                import time
                time.sleep(0.5)
                for _ in range(10):
                    try:
                        shutil.copyfile(sys.executable, worker)
                        break
                    except PermissionError:
                        time.sleep(0.5)
                else:
                    shutil.copyfile(sys.executable, worker)
        return worker, f"{RUN_FLAG} --quiet", target
    return sys.executable, '"' + os.path.join(HERE, "login.py") + '" --quiet', HERE


def tray_target():
    if getattr(sys, "frozen", False):
        worker, _, _ = install_target()
        return worker, TRAY_FLAG, [worker, TRAY_FLAG]
    pyw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
    exe = pyw if sys.platform == "win32" and os.path.exists(pyw) else sys.executable
    script = os.path.join(HERE, "tray.py")
    return exe, '"' + script + '" ' + TRAY_FLAG, [exe, script, TRAY_FLAG]


def _task_exists():
    try:
        r = subprocess.run(
            ["powershell.exe", "-NoProfile", "-Command",
             "if (Get-ScheduledTask -TaskName 'CollegeWifiLogin' -ErrorAction SilentlyContinue) { exit 0 } else { exit 1 }"],
            capture_output=True, timeout=10,
        )
        return r.returncode == 0
    except Exception:
        return False


def _tray_autostart_exists():
    try:
        import winreg
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run") as key:
            value, _ = winreg.QueryValueEx(key, "CollegeWifiLoginTray")
            return bool(value)
    except Exception:
        return False


def _tray_running():
    if sys.platform != "win32":
        return False
    try:
        import ctypes
        mutex = ctypes.windll.kernel32.CreateMutexW(None, False, "CollegeWifiLoginTray")
        running = ctypes.windll.kernel32.GetLastError() == 183
        ctypes.windll.kernel32.CloseHandle(mutex)
        return running
    except Exception:
        return False


def run_gui():
    import threading
    import tkinter as tk
    from tkinter import filedialog

    if getattr(sys, "frozen", False):
        _, _, workdir = install_target()
    else:
        workdir = HERE
    account_list = accounts.load(workdir)

    def bootstrap():
        try:
            exe, args, target = install_target()
            if not _task_exists():
                install.register_windows_task(exe, args, target)
            tray_exe, tray_args, tray_argv = tray_target()
            if not _tray_autostart_exists():
                install.register_tray_autostart(tray_exe, tray_args)
            if not _tray_running():
                subprocess.Popen(tray_argv)
        except Exception:
            pass

    threading.Thread(target=bootstrap, daemon=True).start()

    root = tk.Tk()
    root.title("College Wi-Fi Login Setup")
    root.resizable(False, False)

    frm = tk.Frame(root, padx=16, pady=16)
    frm.grid()

    tk.Label(frm, text="Accounts (tried in this order)").grid(row=0, column=0, columnspan=3, sticky="w")
    listbox = tk.Listbox(frm, height=6, width=46, exportselection=False)
    listbox.grid(row=1, column=0, columnspan=3, sticky="we", pady=(2, 8))

    def draw_list():
        listbox.delete(0, "end")
        for user, password in account_list:
            listbox.insert("end", f"{user}   {'*' * min(len(password), 8)}")

    draw_list()

    tk.Label(frm, text="Username").grid(row=2, column=0, sticky="w")
    user_var = tk.StringVar()
    tk.Entry(frm, textvariable=user_var, width=34).grid(row=2, column=1, columnspan=2, sticky="we", pady=(0, 4))

    tk.Label(frm, text="Password").grid(row=3, column=0, sticky="w")
    pass_var = tk.StringVar()
    pass_entry = tk.Entry(frm, textvariable=pass_var, width=34, show="*")
    pass_entry.grid(row=3, column=1, columnspan=2, sticky="we")

    show_var = tk.BooleanVar(value=False)
    tk.Checkbutton(
        frm, text="Show password", variable=show_var,
        command=lambda: pass_entry.config(show="" if show_var.get() else "*"),
    ).grid(row=4, column=1, columnspan=2, sticky="w", pady=(0, 4))

    status_var = tk.StringVar(value="")
    status = tk.Label(frm, textvariable=status_var, fg="#555555", wraplength=300, justify="left")
    status.grid(row=9, column=0, columnspan=3, sticky="w", pady=(8, 0))

    def say(message, color="#555555"):
        status_var.set(message)
        status.config(fg=color)

    def add_account():
        user = user_var.get().strip()
        password = pass_var.get()
        if not user or not password:
            say("Enter a username and a password first.", "#b00020")
            return
        if (user, password) in account_list:
            say("That account is already in the list.", "#b00020")
            return
        account_list.append((user, password))
        draw_list()
        user_var.set("")
        pass_var.set("")
        say(f"Added {user} to the list. Click Save to save.")

    def remove_account():
        pick = listbox.curselection()
        if not pick:
            say("Select an account in the list to remove it.", "#b00020")
            return
        user = account_list.pop(pick[0])[0]
        draw_list()
        say(f"Removed {user}.")

    def import_accounts():
        path = filedialog.askopenfilename(
            title="Import accounts CSV",
            filetypes=[("CSV files", "*.csv"), ("All files", "*.*")],
        )
        if not path:
            return
        try:
            with open(path, encoding="utf-8-sig") as f:
                found = accounts.parse(f.read())
        except OSError as e:
            say(f"Could not read the file: {e}", "#b00020")
            return
        if not found:
            say("No accounts found in that CSV file.", "#b00020")
            return
        account_list[:] = found
        draw_list()
        say(f"Imported {len(found)} account(s). Click Save to save.")

    def export_accounts():
        if not account_list:
            say("There are no accounts to export.", "#b00020")
            return
        path = filedialog.asksaveasfilename(
            title="Export accounts CSV",
            defaultextension=".csv",
            initialfile="accounts.csv",
            filetypes=[("CSV files", "*.csv"), ("All files", "*.*")],
        )
        if not path:
            return
        try:
            with open(path, "w", encoding="utf-8", newline="") as f:
                f.write(accounts.encode(account_list))
        except OSError as e:
            say(f"Could not write the file: {e}", "#b00020")
            return
        say(f"Exported {len(account_list)} account(s). The file holds plain text passwords.")

    btns = tk.Frame(frm)
    btns.grid(row=5, column=0, columnspan=3, sticky="w", pady=(0, 8))
    tk.Button(btns, text="Add account", command=add_account).pack(side="left")
    tk.Button(btns, text="Remove", command=remove_account).pack(side="left", padx=(6, 0))
    tk.Button(btns, text="Import CSV", command=import_accounts).pack(side="left", padx=(6, 0))
    tk.Button(btns, text="Export CSV", command=export_accounts).pack(side="left", padx=(6, 0))

    def save_accounts():
        items = list(account_list)
        user = user_var.get().strip()
        password = pass_var.get()
        if user and password and (user, password) not in items:
            items = items + [(user, password)]
        status_var.set("Saving, please wait...")
        status.config(fg="#555555")
        root.update()

        def work():
            try:
                exe, args, target = install_target()
                if items:
                    accounts.save(items, target)
                    main_user, main_pass = items[0]
                    env_path = os.path.join(target, ".env")
                    with open(env_path, "w", encoding="utf-8") as f:
                        f.write(f"COLLEGE_USER={install.env_value(main_user)}\n")
                        f.write(f"COLLEGE_PASS={install.env_value(main_pass)}\n")
                if not _task_exists():
                    code = install.register_windows_task(exe, args, target)
                    if code != 0:
                        root.after(0, lambda: (status_var.set("Windows refused to set up automatic login. Try again."), status.config(fg="#b00020")))
                        return
                tray_exe, tray_args, tray_argv = tray_target()
                if not _tray_autostart_exists():
                    install.register_tray_autostart(tray_exe, tray_args)
                if not _tray_running():
                    try:
                        subprocess.Popen(tray_argv)
                    except OSError:
                        pass
                if items:
                    msg = f"Saved {len(items)} account(s). Automatic login is on."
                else:
                    msg = "Saved. No accounts yet. Add some, then save again."
                root.after(0, lambda: (status_var.set(msg), status.config(fg="#0a6b1a")))
            except Exception as e:
                root.after(0, lambda: (status_var.set(f"Save failed: {e}"), status.config(fg="#b00020")))

        threading.Thread(target=work, daemon=True).start()

    tk.Button(frm, text="Save", width=14, command=save_accounts).grid(row=6, column=0, columnspan=3, pady=(0, 4))
    tk.Button(frm, text="Close", width=14, command=root.destroy).grid(row=7, column=0, columnspan=3, pady=(0, 4))

    root.mainloop()


def main():
    if RUN_FLAG in sys.argv:
        run_worker("--quiet" in sys.argv)
        return
    if TRAY_FLAG in sys.argv:
        import tray
        tray.run()
        return
    if "--uninstall" in sys.argv:
        import winreg
        try:
            subprocess.run(
                ["taskkill", "/IM", WORKER_NAME, "/F", "/T", "/FI", "PID ne " + str(os.getpid())],
                capture_output=True, timeout=10,
            )
        except Exception:
            pass
        import time
        time.sleep(3)
        try:
            subprocess.run(
                ["powershell.exe", "-NoProfile", "-Command",
                 "Unregister-ScheduledTask -TaskName 'CollegeWifiLogin' -Confirm:$false -ErrorAction SilentlyContinue"],
                capture_output=True, timeout=15,
            )
        except Exception:
            pass
        try:
            with winreg.OpenKey(
                winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run",
                0, winreg.KEY_SET_VALUE,
            ) as key:
                winreg.DeleteValue(key, "CollegeWifiLoginTray")
        except Exception:
            pass
        return
    if sys.platform != "win32":
        sys.exit("This installer is for Windows. Use python install.py on Linux or macOS.")
    run_gui()


if __name__ == "__main__":
    main()
