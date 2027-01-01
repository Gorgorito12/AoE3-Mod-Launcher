"""Going from one room to another without leaving the first by hand (JoinPrecheck), with three
launchers and three accounts that only speak to the server.

    python -I tools/testbed/scenario_switch.py [--keep]

Starts a fresh local server. About two minutes. The captures stay in out/switch/; --keep leaves the
launchers and the server open.
"""
import concurrent.futures as cf
import json
import os
import re
import sqlite3
import subprocess
import sys
import time
import urllib.error
import urllib.request

sys.path.insert(0, os.path.dirname(__file__))
import scenario_two_accounts as s  # noqa: E402

SERVER = "http://127.0.0.1:8799"
SHOTS = s.OUT / "switch"
MAIN = "Wars of Liberty"


def api(account, method, path, body=None):
    token = json.loads((s.OUT / "server" / f"token-{account}.json").read_text(encoding="utf-8"))["token"]
    request = urllib.request.Request(SERVER + path, method=method, data=None if body is None else json.dumps(body).encode(),
                                     headers={"Authorization": f"Bearer {token}", "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=10) as answer:
            return json.loads(answer.read() or b"{}")
    except urllib.error.HTTPError as refused:
        return json.loads(refused.read() or b"{}")


def fresh(*names, friends=()):
    """An empty local server with an account a, b, c… for each name; friends=("ab", "ac") are friends."""
    s.testbed("server", "stop", check_ok=False)  # one that is running is not emptied
    s.testbed("server", "start", "--fresh")
    for account, name in zip("abcdefgh", names):
        s.testbed("token", "--name", name, account=account)
    for one, other in friends:
        api(one, "POST", f"/friends/dev-{other}", {})
        api(other, "POST", f"/friends/dev-{one}", {})


def room(lobby):
    return api("d", "GET", f"/lobbies/{lobby}")


def people(lobby):
    return sorted(m["id"][-1] for m in room(lobby).get("members", []))


def said(account, since, pattern, seconds=12):
    return s.wait_for(pattern, lambda: re.search(pattern, s.log(account)[since:]), seconds)


def shot(name, account, title=MAIN):
    s.testbed("shot", str(SHOTS / f"{name}.png"), "--title", title, account=account, check_ok=False)


def reads(account, sentence):
    """The whole sentence of a notice: `tree` lists what can be pressed, not what is written."""
    return s.uia(account, "read", "-ByName", "-Id", sentence, "-Timeout", "4000").get("name") == sentence


def windows(account):
    return s.testbed("windows", account=account, check_ok=False)


def place(account, title):
    """Where the room's window is, "(left, top, right, bottom)"."""
    found = re.search(r"\(([^)]*)\)[^\n]*" + re.escape(title), windows(account))
    return found and found[1]


def resize(account, size, title):
    code = ("import sys; sys.path.insert(0, 'tools/testbed'); import testbed as t; t.use_account(sys.argv[1]); "
            "t.fit(t.run_pid(), *map(int, sys.argv[2].split('x')), title=sys.argv[3])")
    subprocess.run([sys.executable, "-I", "tools/testbed/desk.py", sys.executable, "-c", code, account, size, title],
                   cwd=s.OUT.parents[2], capture_output=True, timeout=30)


def create(account, title, *segments):
    since = len(s.log(account))
    s.uia(account, "invoke", "-Id", "CreateRoomButton")
    s.uia(account, "wait", "-Id", "RoomTitleBox", "-Timeout", "8000")
    for segment in segments:
        s.uia(account, "invoke", "-Id", segment)
    s.uia(account, "type", "-Id", "RoomTitleBox", "-Value", title)
    time.sleep(.6)
    s.uia(account, "invoke", "-Id", "CreateButton")
    made = said(account, since, r"CreateRoom: EnterHostedLobbyAsync completed for (\w+)", 20)
    time.sleep(1)
    return made[1] if made else None


def press(account, lobby):
    """The row's button, in the list behind the room's window."""
    since = len(s.log(account))
    s.uia(account, "invoke", "-Id", f"RoomAction:{lobby}")
    return since


def alert(account, button="MpAlertPrimary"):
    return s.uia(account, "wait", "-Id", button, "-Timeout", "6000").get("id") == button


def main():
    SHOTS.mkdir(parents=True, exist_ok=True)
    s.testbed("server", "start", "--fresh")
    for account, name in zip("abcdef", ("Ana", "Beto", "Caro", "Dani", "Eli", "Fabi")):
        s.testbed("token", "--name", name, account=account)

    def start(slot):
        account, where, extra = slot
        s.testbed("launch", "--mp", "--half", where, "--software", *extra, account=account)
        s.uia(account, "invoke", "-Id", "TopTabMultiplayer")

    with cf.ThreadPoolExecutor(3) as pool:
        list(pool.map(start, (("a", "first", ("--lang", "es")), ("b", "second", ("--lang", "en", "--text", "125")), ("c", "third", ("--lang", "es")))))
    time.sleep(3)

    # The version hash the launchers send, read from a first room; then two rooms nobody watches over.
    first = create("b", "Primera")
    if not s.check("b opens a room", first):
        return
    mod = {k: room(first)[k] for k in ("mod_id", "mod_combined_hash")}
    s.uia("b", "invoke", "-Id", "LeaveRoomButton")
    time.sleep(1.5)
    full = api("d", "POST", "/lobbies", {"title": "Dos plazas", "max_players": 2, **mod})["id"]
    locked = api("f", "POST", "/lobbies", {"title": "Con clave", "max_players": 4, "password": "secreta", **mod})["id"]
    beto = create("b", "Sala de Beto")
    time.sleep(2)
    own = create("a", "Sala de Ana")
    if not s.check("a and b are each in a room of their own", own and beto and people(own) == ["a"] and people(beto) == ["b"]):
        return

    # Refused by the new room: he stays, and is told so.
    api("e", "POST", f"/lobbies/{full}/join", {"mod_combined_hash": mod["mod_combined_hash"]})
    since = press("a", full)
    s.check("full: a stays in his room", said("a", since, rf"'{full}' refused \(lobby_full\) — still in {own}"))
    alert("a")
    shot("1-full", "a")
    s.check("full: and it is said", reads("a", "La sala se llenó antes de que pudieras entrar. Sigues en «Sala de Ana»."))
    s.uia("a", "invoke", "-Id", "MpAlertPrimary")

    api("e", "POST", f"/lobbies/{full}/leave", {})
    db = sqlite3.connect(s.OUT / "server" / "lobby.db", timeout=5)
    with db:
        db.execute("UPDATE lobbies SET status = 'in_game' WHERE id = ?", (full,))
    since = press("a", full)
    s.check("started: a stays in his room", said("a", since, rf"'{full}' refused \(conflict\) — still in {own}"))
    alert("a")
    s.uia("a", "invoke", "-Id", "MpAlertPrimary")
    with db:
        db.execute("UPDATE lobbies SET status = 'open' WHERE id = ?", (full,))
    db.close()

    press("a", locked)
    s.uia("a", "wait", "-Id", "RoomPassword", "-Timeout", "5000")
    s.uia("a", "type", "-Id", "RoomPassword", "-Value", "otra")
    since = press("a", locked)
    time.sleep(2)
    s.check("wrong password: a stays in his room, and the field says it",
            people(own) == ["a"] and "Leaving room" not in s.log("a")[since:] and reads("a", "Esa no es la contraseña."))

    # Alone in his own: changed at once, and the empty room closes.
    before = place("a", "Sala de Ana")
    resize("a", "1000x700", "Sala de Ana")
    stood = place("a", "Sala de Ana")
    since = press("a", beto)
    s.check("alone: a goes to b's room", said("a", since, rf"Leaving room {own} \(moving to room {beto}\)"))
    time.sleep(2)
    s.check("alone: nothing was asked", "asked before leaving" not in s.log("a")[since:])
    s.check("alone: a is in the new room and the old one is closed", people(beto) == ["a", "b"] and room(own).get("status") in (None, "closed"))
    shot("2-arrived", "a", "Beto")
    s.check("alone: the new room says where he came from", "Saliste de «Sala de Ana» para entrar aquí." in s.testbed("uia", "tree", "-Window", "Sala de Beto", account="a", check_ok=False))
    s.check("alone: one room window, the new one", windows("a").count("Sala de") == 1 and "Sala de Beto" in windows("a"))
    s.check("alone: it opens where the old one stood", stood != before and place("a", "Sala de Beto") == stood,
            f"{before} -> {stood} -> {place('a', 'Sala de Beto')}")

    # A guest goes with a password, and is not asked.
    press("c", beto)
    s.wait_for("c in", lambda: people(beto) == ["a", "b", "c"], 10)
    press("c", locked)
    s.uia("c", "wait", "-Id", "RoomPassword", "-Timeout", "5000")
    s.uia("c", "type", "-Id", "RoomPassword", "-Value", "secreta")
    since = press("c", locked)
    s.check("guest: c goes from b's room to the one with a password",
            s.wait_for("c moved", lambda: people(locked) == ["c", "f"] and people(beto) == ["a", "b"], 10)
            and "asked before leaving" not in s.log("c")[since:])

    # A host with somebody inside: asked, and the room is handed over.
    since = press("b", full)
    alert("b", "MpAlertCancel")
    shot("3-asked-en-125", "b")
    s.check("host: b is asked", reads("b", "Someone else is in “Sala de Beto”. If you switch, the room stays open and they become its host."))
    s.uia("b", "invoke", "-Id", "MpAlertCancel")
    s.check("host: 'Stay here' stays", said("b", since, r"asked before leaving \w+ \(RoomPassedOn\) — no") and people(beto) == ["a", "b"])
    press("b", full)
    alert("b")
    s.uia("b", "invoke", "-Id", "MpAlertPrimary")
    s.check("host: b goes, and a is the host now",
            s.wait_for("b moved", lambda: people(full) == ["b", "d"] and people(beto) == ["a"]
                       and room(beto).get("host_user_id", "")[-1:] == "a", 10), json.dumps(room(beto))[:160])
    time.sleep(1)
    shot("4-arrived-en-125", "b", "Dos plazas")

    # Creating another with somebody inside: the same question, and the room goes on.
    press("c", beto)
    s.wait_for("c back", lambda: people(beto) == ["a", "c"], 10)
    time.sleep(1)
    since = len(s.log("a"))
    s.uia("a", "invoke", "-Id", "CreateRoomButton")
    alert("a")
    shot("5-create-asked", "a")
    s.check("create: a is asked first", reads("a", "En «Sala de Beto» hay otra persona. Si te cambias, la sala sigue abierta y esa persona pasa a ser el anfitrión."))
    s.uia("a", "invoke", "-Id", "MpAlertPrimary")
    s.uia("a", "wait", "-Id", "RoomTitleBox", "-Timeout", "8000")
    s.check("create: nothing is left yet", people(beto) == ["a", "c"])
    s.uia("a", "type", "-Id", "RoomTitleBox", "-Value", "Otra de Ana")
    time.sleep(.6)
    s.uia("a", "invoke", "-Id", "CreateButton")
    made = said("a", since, r"CreateRoom: EnterHostedLobbyAsync completed for (\w+)", 20)
    s.check("create: a is in the new room, and c keeps the old one as its host",
            made and s.wait_for("c host", lambda: people(made[1]) == ["a"] and people(beto) == ["c"]
                                and room(beto).get("host_user_id", "")[-1:] == "c", 10))

    # The countdown has begun: refused. Last, because the room may go on into its match.
    press("a", beto)
    s.check("a goes back to the room he left", s.wait_for("a back", lambda: people(beto) == ["a", "c"], 10))
    time.sleep(1)
    s.uia("a", "invoke", "-Id", "ReadyButton")
    s.uia("c", "invoke", "-Id", "ReadyButton")
    time.sleep(1)
    since = len(s.log("a"))
    s.uia("c", "invoke", "-Id", "StartButton")   # five seconds from here
    press("a", locked)   # the other one is full by now, and has no button
    s.check("countdown: a is not let go", said("a", since, r"JoinRoom: refused, room \w+ is in phase Starting", 3))
    shot("6-countdown", "a")
    s.uia("a", "invoke", "-Id", "MpAlertPrimary")
    s.check("countdown: both are still in the room", people(beto) == ["a", "c"], str(people(beto)))

    for account in "abc":
        wrong = re.findall(r"UNHANDLED.*|Unhandled exception.*|CRASH.*", s.log(account))
        s.check(f"{account}: no errors in the log", not wrong, "; ".join(wrong)[:200])
    print(f"\n{len(s.failures)} failure(s)" + (": " + ", ".join(s.failures) if s.failures else ""))


if __name__ == "__main__":
    try:
        main()
    finally:
        if "--keep" not in sys.argv:
            s.testbed("close", "--all", check_ok=False)
            s.testbed("server", "stop", check_ok=False)
