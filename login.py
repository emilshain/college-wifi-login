import os
import time

import requests
from dotenv import load_dotenv

load_dotenv()

PORTAL = "http://172.16.16.16:8090"
LOGIN_URL = f"{PORTAL}/login.xml"
INTERNET_CHECK = "http://connectivitycheck.gstatic.com/generate_204"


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


def main():
    if has_internet():
        print("Already online, nothing to do.")
        return
    for _ in range(10):
        if portal_reachable():
            break
        time.sleep(3)
    else:
        print("Login portal not reachable, not on a college network.")
        return

    payload = {
        "mode": "191",
        "username": os.environ["COLLEGE_USER"],
        "password": os.environ["COLLEGE_PASS"],
        "a": str(int(time.time() * 1000)),
        "producttype": "0",
    }
    r = requests.post(LOGIN_URL, data=payload, timeout=10)
    print("Login status:", r.status_code)
    print("Online now." if has_internet() else "Still offline, check the response above.")


if __name__ == "__main__":
    main()
