"""System tray icon with login states: connected, online, inactive, trying, failed."""

import os
import subprocess
import sys
import threading
import time

import accounts

LABELS = {
    accounts.STATE_CONNECTED: "Connected to college Wi-Fi",
    accounts.STATE_ONLINE: "Online on another network",
    accounts.STATE_INACTIVE: "Inactive",
    accounts.STATE_TRYING: "Trying to log in",
    accounts.STATE_FAILED: "Login failed",
}

COLORS = {
    accounts.STATE_CONNECTED: (26, 145, 60),
    accounts.STATE_ONLINE: (40, 110, 220),
    accounts.STATE_INACTIVE: (120, 120, 120),
    accounts.STATE_TRYING: (225, 135, 0),
    accounts.STATE_FAILED: (200, 30, 30),
}

SIZE = 64
_MUTEX = None


def make_icon(state):
    from PIL import Image, ImageDraw

    color = COLORS.get(state, COLORS[accounts.STATE_INACTIVE])
    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    draw.ellipse((2, 2, SIZE - 3, SIZE - 3), fill=color)
    white = (255, 255, 255, 255)
    if state == accounts.STATE_CONNECTED:
        draw.line([(15, 34), (27, 46), (49, 20)], fill=white, width=7, joint="curve")
    elif state == accounts.STATE_ONLINE:
        draw.ellipse((24, 24, 40, 40), fill=white)
    elif state == accounts.STATE_FAILED:
        draw.line([(20, 20), (44, 44)], fill=white, width=7)
        draw.line([(44, 20), (20, 44)], fill=white, width=7)
    elif state == accounts.STATE_TRYING:
        for x in (19, 32, 45):
            draw.ellipse((x - 5, 27, x + 5, 37), fill=white)
    else:
        draw.rectangle((20, 18, 28, 46), fill=white)
        draw.rectangle((36, 18, 44, 46), fill=white)
    return image


def already_running():
    global _MUTEX
    if sys.platform != "win32":
        return False
    import ctypes
    _MUTEX = ctypes.windll.kernel32.CreateMutexW(None, False, "CollegeWifiLoginTray")
    return ctypes.windll.kernel32.GetLastError() == 183


def open_setup():
    if getattr(sys, "frozen", False):
        args = [sys.executable]
    else:
        pyw = os.path.join(os.path.dirname(sys.executable), "pythonw.exe")
        exe = pyw if sys.platform == "win32" and os.path.exists(pyw) else sys.executable
        args = [exe, os.path.join(accounts.base_dir(), "app.py")]
    subprocess.Popen(args)


def run():
    if already_running():
        return
    import pystray
    import login

    icons = {state: make_icon(state) for state in LABELS}
    shown = {"text": LABELS[accounts.STATE_INACTIVE]}

    def try_now(icon, item):
        threading.Thread(target=login.main, kwargs={"quiet": False}, daemon=True).start()

    def setup_item(icon, item):
        threading.Thread(target=open_setup, daemon=True).start()

    def quit_app(icon, item):
        icon.stop()

    menu = pystray.Menu(
        pystray.MenuItem(lambda item: shown["text"], None, enabled=False),
        pystray.MenuItem("Try login now", try_now),
        pystray.MenuItem("Setup...", setup_item),
        pystray.Menu.SEPARATOR,
        pystray.MenuItem("Exit", quit_app),
    )
    icon = pystray.Icon(
        "CollegeWifiLogin", icons[accounts.STATE_INACTIVE], "College Wi-Fi: inactive", menu
    )

    def refresh():
        last = None
        while True:
            info = accounts.read_state()
            state = info.get("state", accounts.STATE_INACTIVE)
            if state not in icons:
                state = accounts.STATE_INACTIVE
            message = info.get("message") or ""
            title = "College Wi-Fi: " + LABELS[state]
            if message:
                title += "\n" + message
            shown["text"] = LABELS[state] + (" - " + message if message else "")
            if (state, title) != last:
                last = (state, title)
                icon.icon = icons[state]
                icon.title = title[:127]
                icon.update_menu()
            time.sleep(1)

    def setup(icon):
        icon.visible = True
        try:
            icon.notify("College Wi-Fi login is running. Right-click this icon for Setup.", "College Wi-Fi Login")
        except Exception:
            pass
        threading.Thread(target=refresh, daemon=True).start()

    icon.run(setup=setup)


if __name__ == "__main__":
    run()
