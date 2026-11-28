from contextlib import closing
from datetime import datetime, timedelta, timezone
import os
from pathlib import Path
import sqlite3
import subprocess
import tempfile
import time
import urllib.error
from urllib.parse import urlsplit

from support_flow import Session


def wait_for(check, timeout=25):
    until = time.monotonic() + timeout
    while time.monotonic() < until:
        try:
            if check():
                return
        except (urllib.error.URLError, sqlite3.OperationalError):
            pass
        time.sleep(0.25)
    raise AssertionError("The expected demo state was not reached")


def verify(base, db):
    public = Session(base)
    wait_for(lambda: public.request("/healthz")[0] == 200)
    assert "Демо с общими аккаунтами" in public.request("/account")[1]
    student = Session(base)
    student.login("student")
    token = student.token("/requests/new")
    status, _, url = student.request("/requests/new?handler=Create", {
        "Input.Category": "Компьютеры", "Input.Room": "Демо",
        "Input.Description": "Проверка периодической очистки",
        "__RequestVerificationToken": token,
    })
    assert status == 200 and urlsplit(url).path.startswith("/requests/"), (status, url)
    ticket = urlsplit(url).path
    assert student.request(ticket)[0] == 200

    day = (datetime.now(timezone(timedelta(hours=4))).date() + timedelta(days=1)).isoformat()
    booking_token = student.token("/booking")
    status, _, _ = student.request("/booking?handler=Reserve", {
        "__RequestVerificationToken": booking_token, "resource": "1",
        "day": day, "start": "10:00", "end": "11:00",
    })
    assert status == 200
    with closing(sqlite3.connect(db)) as connection:
        assert connection.execute('SELECT COUNT(*) FROM "BookingSlot"').fetchone()[0] == 2

    def cleared():
        with closing(sqlite3.connect(db)) as connection:
            tables = ("Tickets", "TicketEvent", "Bookings", "BookingSlot", "Notifications")
            return all(connection.execute(f'SELECT COUNT(*) FROM "{table}"').fetchone()[0] == 0
                       for table in tables)

    wait_for(lambda: student.request(ticket)[0] == 404 and cleared())
    assert "Мои заявки" in student.request("/requests")[1]
    print("Passed: demo runs in Production, health endpoint, scheduled reset, demo login survives")


if __name__ == "__main__":
    import socket

    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        address = f"http://127.0.0.1:{listener.getsockname()[1]}"
    with tempfile.TemporaryDirectory() as folder:
        data = Path(folder)
        env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Production", Campus__Demo="true",
                   Campus__DataDirectory=str(data), Campus__ResetIntervalSeconds="12")
        with (data / "server.log").open("wb") as log, subprocess.Popen(
            ["dotnet", "bin/Debug/net10.0/CampusIstu.dll", "--urls", address],
            env=env, stdout=log, stderr=subprocess.STDOUT,
        ) as server:
            try:
                verify(address, data / "campus-public-demo.db")
            except Exception:
                print((data / "server.log").read_text(encoding="utf-8", errors="replace"))
                raise
            finally:
                server.terminate()
