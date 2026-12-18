"""Account list (CSV like the college-wifi-login-app repo) and tray state file."""

import json
import os
import sys
import time

STATE_CONNECTED = "connected"
STATE_ONLINE = "online"
STATE_INACTIVE = "inactive"
STATE_TRYING = "trying"
STATE_FAILED = "failed"


def base_dir():
    """Folder of the program: next to the exe when bundled, else this script."""
    if getattr(sys, "frozen", False):
        return os.path.dirname(os.path.abspath(sys.executable))
    return os.path.dirname(os.path.abspath(__file__))


def accounts_path(folder=None):
    return os.path.join(folder or base_dir(), "accounts.csv")


def state_path():
    return os.path.join(base_dir(), "state.json")


def quote(value):
    if any(c in value for c in ',\n\r"'):
        return '"' + value.replace('"', '""') + '"'
    return value


def encode(items):
    """Write the same CSV format as college-wifi-login-app: username,password rows."""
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
    """Read CSV text: skip the header, blank rows and rows with a missing field."""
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


def load(folder=None):
    """Read accounts.csv, or fall back to COLLEGE_USER and COLLEGE_PASS in .env."""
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
        values = dotenv_values(os.path.join(folder or base_dir(), ".env"))
    except Exception:  # noqa: BLE001
        values = {}
    user = (values.get("COLLEGE_USER") or os.environ.get("COLLEGE_USER") or "").strip()
    password = values.get("COLLEGE_PASS") or os.environ.get("COLLEGE_PASS") or ""
    if user and password:
        return [(user, password)]
    return []


def save(items, folder=None):
    with open(accounts_path(folder), "w", encoding="utf-8", newline="") as f:
        f.write(encode(items))


def write_state(state, message=""):
    data = {"state": state, "message": message, "time": time.strftime("%Y-%m-%d %H:%M:%S")}
    path = state_path()
    tmp = path + ".tmp"
    try:
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(data, f)
        os.replace(tmp, path)
    except OSError:
        pass


def read_state():
    try:
        with open(state_path(), encoding="utf-8") as f:
            data = json.load(f)
        if isinstance(data, dict) and data.get("state") in (
            STATE_CONNECTED, STATE_ONLINE, STATE_INACTIVE, STATE_TRYING, STATE_FAILED
        ):
            return data
    except (OSError, ValueError):
        pass
    return {"state": STATE_INACTIVE, "message": "Not started"}
