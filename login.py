import os
import time

import requests
from dotenv import load_dotenv

load_dotenv()

URL = "http://172.16.16.16:8090/login.xml"

payload = {
    "mode": "191",
    "username": os.environ["COLLEGE_USER"],
    "password": os.environ["COLLEGE_PASS"],
    "a": str(int(time.time() * 1000)),
    "producttype": "0",
}

r = requests.post(URL, data=payload, timeout=10)
print("Status:", r.status_code)
print(r.text[:500])
