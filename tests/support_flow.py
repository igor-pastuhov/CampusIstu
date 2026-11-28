import concurrent.futures
import html
import http.cookiejar
import os
from pathlib import Path
import re
import socket
import subprocess
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request


class Session:
    def __init__(self, base):
        self.base = base
        self.client = urllib.request.build_opener(
            urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar())
        )

    def request(self, path, fields=None):
        data = urllib.parse.urlencode(fields).encode() if fields is not None else None
        try:
            response = self.client.open(self.base + path, data=data, timeout=10)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            return response.status, html.unescape(response.read().decode()), response.url

    def token(self, path):
        status, body, _ = self.request(path)
        assert status == 200, (path, status)
        return re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', body)[1]

    def login(self, name):
        token = self.token("/account")
        status, body, url = self.request("/account", {
            "Login": name, "Password": "CampusDemo!2026", "__RequestVerificationToken": token,
        })
        assert status == 200 and url.endswith("/requests"), (status, url, body[:200])


def verify(base):
    anonymous = Session(base)
    assert "/account?" in anonymous.request("/requests")[2]
    student, other, staff, colleague = (Session(base) for _ in range(4))
    for client, name in zip((student, other, staff, colleague),
                            ("student", "student2", "support", "support2")):
        client.login(name)

    create = "/requests/new?handler=Create"
    data = {"Input.Category": "Компьютеры", "Input.Room": "2-305",
            "Input.Description": "Не включается монитор"}
    assert student.request(create, data)[0] == 400
    data["__RequestVerificationToken"] = student.token("/requests/new")
    status, body, url = student.request(create, data)
    path = urllib.parse.urlsplit(url).path
    assert status == 200 and re.fullmatch(r"/requests/\d+", path), (status, path)
    assert "Заявка создана" in body
    assert other.request(path)[0] == 404
    assert f'href="{path}"' not in other.request("/requests")[1]
    assert f'href="{path}"' in staff.request("/requests?query=2-305&status=New")[1]
    assert f'href="{path}"' not in staff.request("/requests?query=nowhere")[1]

    update = path + "?handler=Update"
    assert student.request(update, {
        "__RequestVerificationToken": data["__RequestVerificationToken"], "operation": "assign",
    })[0] == 403

    def assign(client, token):
        return client.request(update, {"__RequestVerificationToken": token,
            "operation": "assign", "version": "0", "priority": "Высокий"})[0]

    tokens = [client.token(path) for client in (staff, colleague)]
    with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
        statuses = list(pool.map(assign, (staff, colleague), tokens))
    assert sorted(statuses) == [200, 409], statuses
    winner, loser = (staff, colleague) if statuses[0] == 200 else (colleague, staff)
    assert f'href="{path}"' in winner.request("/requests?status=Active&priority=" +
        urllib.parse.quote("Высокий"))[1]
    fields = {"operation": "close", "version": "1", "comment": "Заменили кабель"}
    assert loser.request(update, dict(fields, __RequestVerificationToken=tokens[1 if loser is colleague else 0]))[0] == 409
    fields["__RequestVerificationToken"] = winner.token(path)
    assert winner.request(update, dict(fields, comment=" "))[0] == 400
    assert winner.request(update, fields)[0] == 200
    assert "Заменили кабель" in student.request(path)[1]
    assert f'href="{path}"' not in student.request("/requests?status=Active")[1]
    assert Session(base).request("/site.css")[0] == 200
    print("Passed: login, CSRF, student isolation, filtering, concurrent assignment, closure, history, CSS")


def verify_booking(base):
    from datetime import datetime, timedelta, timezone

    day = (datetime.now(timezone(timedelta(hours=4))).date() + timedelta(days=2)).isoformat()
    first, second, staff = (Session(base) for _ in range(3))
    for client, user in zip((first, second, staff), ("student", "student2", "support")):
        client.login(user)

    reserve = "/booking?handler=Reserve"
    tokens = [client.token("/booking") for client in (first, second, staff)]

    def book(client, token, start, end, **extra):
        return client.request(reserve, {
            "__RequestVerificationToken": token, "resource": "1", "day": day,
            "start": start, "end": end, **extra,
        })

    assert book(first, tokens[0], "09:15", "10:00")[0] == 400
    assert book(first, tokens[0], "08:00", "13:00")[0] == 400
    assert book(first, tokens[0], "12:00", "13:00", maintenance="true", reason="Проверка")[0] == 403

    with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
        first_future = pool.submit(book, first, tokens[0], "10:00", "11:00")
        second_future = pool.submit(book, second, tokens[1], "10:30", "11:30")
        results = [first_future.result(), second_future.result()]
    assert sorted(result[0] for result in results) == [200, 409], [result[0] for result in results]
    assert "Этот интервал уже занят" in next(result[1] for result in results if result[0] == 409)
    winner_index = next(index for index, result in enumerate(results) if result[0] == 200)
    winner, loser = (first, second) if winner_index == 0 else (second, first)
    body = results[winner_index][1]
    match = re.search(r'action="([^"]*handler=Cancel[^"]*)"', body)
    assert match, body[-3000:]
    cancel = match[1]
    denied = loser.request(cancel, {"__RequestVerificationToken": tokens[1 - winner_index]})
    assert denied[0] == 404
    cancelled = winner.request(cancel, {"__RequestVerificationToken": tokens[winner_index]})
    assert cancelled[0] == 200 and "Отменено" in cancelled[1]
    assert book(loser, tokens[1 - winner_index], "10:00", "11:30")[0] == 200
    assert book(loser, tokens[1 - winner_index], "11:30", "12:00")[0] == 200
    assert book(staff, tokens[2], "13:00", "14:00", maintenance="true", reason="Замена лампы")[0] == 200
    assert book(loser, tokens[1 - winner_index], "13:30", "14:30")[0] == 409
    calendar = first.request(f"/booking?resource=1&week={day}")[1]
    assert "Закрыто" in calendar and "Замена лампы" not in calendar
    print("Passed: booking permissions, duration, overlap race, cancellation, adjacent slots, maintenance")


def verify_linked_maintenance(base):
    from datetime import datetime, timedelta, timezone

    date = (datetime.now(timezone(timedelta(hours=4))).date() + timedelta(days=3)).isoformat()
    student, other, staff = (Session(base) for _ in range(3))
    for client, name in zip((student, other, staff), ("student", "student2", "support")):
        client.login(name)

    status, _, url = student.request("/requests/new?handler=Create", {
        "__RequestVerificationToken": student.token("/requests/new"), "Input.Category": "Компьютеры",
        "Input.Room": "2-305", "Input.Description": "Проектор не включается", "Input.ResourceId": "4",
    })
    ticket = urllib.parse.urlsplit(url).path
    assert status == 200 and re.fullmatch(r"/requests/\d+", ticket), (status, ticket)
    assert "Портативный проектор" in student.request(ticket)[1]

    def reserve(start, end):
        return other.request("/booking?handler=Reserve", {
            "__RequestVerificationToken": other.token("/booking"), "resource": "4",
            "day": date, "start": start, "end": end,
        })

    assert reserve("10:00", "11:00")[0] == 200
    maintenance = ticket + "?handler=Maintenance"
    fields = {"version": "0", "day": date, "start": "10:30", "end": "11:30"}
    assert student.request(maintenance, dict(fields, __RequestVerificationToken=student.token("/requests/new")))[0] == 403
    token = staff.token(ticket)
    status, body, _ = staff.request(maintenance, dict(fields, __RequestVerificationToken=token))
    assert status == 409 and "Этот интервал уже занят" in body, (status, body[-2000:])
    assert "Обслуживание назначено" not in student.request(ticket)[1]
    assert "Обслуживание назначено" not in student.request("/notifications")[1]

    fields.update(start="11:00", end="12:00", __RequestVerificationToken=token)
    status, body, _ = staff.request(maintenance, fields)
    assert status == 200 and "Обслуживание назначено" in body, (status, body[-2000:])
    assert f'/booking?resource=4&week={date}' in body
    assert reserve("11:30", "12:30")[0] == 409
    assert "Закрыто" in other.request(f"/booking?resource=4&week={date}")[1]

    _, notices, _ = student.request("/notifications")
    read = re.search(r'action="([^"]*handler=Read[^"]*)"', notices)[1]
    assert "Обслуживание назначено" in notices
    assert "Обслуживание назначено" not in other.request("/notifications")[1]
    assert other.request(read, {"__RequestVerificationToken": other.token("/booking")})[0] == 404
    status, _, target = student.request(read, {"__RequestVerificationToken": student.token("/notifications")})
    assert status == 200 and target.endswith(ticket)
    assert "Прочитано" in student.request("/notifications")[1]

    _, calendar, _ = staff.request(f"/booking?resource=4&week={date}")
    cancel = re.search(r'action="([^"]*handler=Cancel[^"]*)"', calendar)[1]
    assert staff.request(cancel, {"__RequestVerificationToken": staff.token("/booking")})[0] == 200
    assert "Обслуживание отменено" in student.request(ticket)[1]
    assert "Обслуживание отменено" in student.request("/notifications")[1]
    assert reserve("11:30", "12:30")[0] == 200
    print("Passed: linked maintenance, rollback on overlap, private notifications, read and cancellation")


def main():
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
    base = f"http://127.0.0.1:{port}"
    with tempfile.TemporaryDirectory() as temp:
        log_path = Path(temp) / "server.log"
        env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development",
                   ConnectionStrings__Campus=f"Data Source={Path(temp) / 'campus.db'}",
                   Logging__LogLevel__Default="Warning")
        if postgres := os.environ.get("CAMPUS_TEST_POSTGRES"):
            env["Campus__Provider"] = "PostgreSQL"
            env["ConnectionStrings__CampusPostgres"] = postgres
        with log_path.open("wb") as log, subprocess.Popen(
            ["dotnet", "bin/Debug/net10.0/CampusIstu.dll", "--urls", base], env=env,
            stdout=log, stderr=subprocess.STDOUT,
        ) as process:
            try:
                for _ in range(100):
                    try:
                        if Session(base).request("/")[0] == 200:
                            break
                    except urllib.error.URLError:
                        pass
                    if process.poll() is not None:
                        raise RuntimeError("Server exited")
                    time.sleep(0.1)
                else:
                    raise RuntimeError("Server did not start")
                verify(base)
                verify_booking(base)
                verify_linked_maintenance(base)
            except Exception:
                print(log_path.read_text(encoding="utf-8", errors="replace"))
                raise
            finally:
                process.terminate()


if __name__ == "__main__":
    main()
