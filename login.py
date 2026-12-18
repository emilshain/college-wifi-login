import argparse
import os
import sys
import time

import requests

import accounts

# When bundled as CollegeWifiLogin.exe, accounts.csv, state.json and login.log sit next to the exe.
if getattr(sys, "frozen", False):
    SCRIPT_DIR = os.path.dirname(os.path.abspath(sys.executable))
else:
    SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))

LOG_FILE = os.path.join(SCRIPT_DIR, "login.log")
PORTAL = "http://172.16.16.16:8090"
LOGIN_URL = f"{PORTAL}/login.xml"
INTERNET_CHECK = "http://connectivitycheck.gstatic.com/generate_204"


def log(message):
    stamp = time.strftime("%Y-%m-%d %H:%M:%S")
    with open(LOG_FILE, "a", encoding="utf-8") as f:
        f.write(f"{stamp} {message}\\n")
    if sys.stdout:
        print(message)


def has_internet():
    try:
        return requests.get(INTERNET_CHECK, timeout=3).status_code == 204
    except requests.RequestException:
        return False


def portal_reachable():
    try:
        requests.get(PORTAL, timeout=3)
        return True
    except requests.RequestException:
        return False


def main(quiet=False):
    if has_internet():
        if not quiet:
            log("Already online, nothing to do.")
        if portal_reachable():
            accounts.write_state(accounts.STATE_CONNECTED, "Online on college Wi-Fi")
        else:
            accounts.write_state(accounts.STATE_ONLINE, "Online on another network")
        return
    accounts.write_state(accounts.STATE_TRYING, "Waiting for the college portal")
    # After wake from sleep, Wi-Fi can take a while to come back.
    for _ in range(20):
        if portal_reachable():
            break
        time.sleep(3)
    else:
        if not quiet:
            log("Login portal not reachable, not on a college network.")
        accounts.write_state(accounts.STATE_INACTIVE, "Not on a college network")
        return

    saved = accounts.load()
    if not saved:
        log("No accounts saved. Run the setup and add an account.")
        accounts.write_state(accounts.STATE_FAILED, "No accounts saved")
        return

    success = False
    for index, (user, password) in enumerate(saved):
        accounts.write_state(
            accounts.STATE_TRYING, f"Trying {user} ({index + 1} of {len(saved)})"
        )
        payload = {
            "mode": "191",
            "username": user,
            "password": password,
            "a": str(int(time.time() * 1000)),
            "producttype": "0",
        }
        try:
            r = requests.post(LOGIN_URL, data=payload, timeout=10)
        except requests.RequestException as e:
            log(f"Login {user}: {e}")
            continue
        log(f"Login {user}: {r.status_code} {r.text[:200]!r}")
        if "LIVE" in r.text or has_internet():
            success = True
            log("Online now.")
            break
    if success:
        accounts.write_state(accounts.STATE_CONNECTED, "Connected to college Wi-Fi")
    else:
        log("Still offline after all accounts.")
        accounts.write_state(accounts.STATE_FAILED, "All accounts failed")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Log in to the college Wi-Fi portal.")
    parser.add_argument(
        "--quiet",
        action="store_true",
        help="Do not log anything when you are already online or off campus.",
    )
    args = parser.parse_args()
    main(quiet=args.quiet)