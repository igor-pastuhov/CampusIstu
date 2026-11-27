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
            except Exception:
                print(log_path.read_text(encoding="utf-8", errors="replace"))
                raise
            finally:
                process.terminate()


if __name__ == "__main__":
    main()
