"""Playing and observing without leaving the room, and asking the host for a seat (design 172).

    python -I tools/testbed/scenario_roles.py [--match] [--old EXE] [--keep]

Three launchers against a fresh local server: the permission (withdrawn, refused, asked again too soon,
granted), the seat (pressed by two people at once) and the way back to playing. About two minutes.
--old puts a fourth person in the room with another build, which has to follow it without errors.
--match then plays a ranked 1v1 in which the one who came in to play ends up observing, to its result:
three minutes more. The captures stay in out/roles/.
"""
import concurrent.futures as cf
import os
import re
import shutil
import sqlite3
import sys
import time

sys.path.insert(0, os.path.dirname(__file__))
import scenario_switch as w  # noqa: E402
import scenario_two_accounts as s  # noqa: E402

w.SHOTS = s.OUT / "roles"
OLD = sys.argv[sys.argv.index("--old") + 1] if "--old" in sys.argv else None


def rows(sql, *args):
    """What the server wrote down, read from its own database."""
    db = sqlite3.connect(s.OUT / "server" / "lobby.db", timeout=5)
    try:
        return db.execute(sql, args).fetchall()
    finally:
        db.close()


def roles(lobby):
    """{"a": ("player", ready, team)}"""
    return {u[-1]: (r, bool(ready), team) for u, r, ready, team in
            rows("SELECT user_id, role, is_ready, team FROM lobby_members WHERE lobby_id = ?", lobby)}


def seats(lobby):
    return rows("SELECT max_players, spectator_slots FROM lobbies WHERE id = ?", lobby)[0]


def until(test, seconds=8):
    """Like s.wait_for, looking more often: a question lasts 30 seconds."""
    end = time.time() + seconds
    while time.time() < end:
        if value := test():
            return value
        time.sleep(.25)
    return None


def gone(account, button):
    return until(lambda: not s.uia(account, "wait", "-Id", button, "-Timeout", "300").get("id"), 6)


def permission(lobby):
    s.uia("c", "invoke", "-Id", "ReadyButton")
    until(lambda: roles(lobby)["c"][1])

    s.uia("b", "invoke", "-Id", "RoomWatchAsk")
    s.check("the host is asked", w.alert("a", "RoomWatchYes") and w.reads("a", "b pide observar"))
    s.check("and whoever asked is waiting", w.alert("b", "RoomWatchWithdraw") and w.reads("b", "Le pediste permiso a a"))
    w.shot("1-host", "a", "Con plazas")
    w.shot("1-asks", "b", "Con plazas")
    s.uia("b", "invoke", "-Id", "RoomWatchWithdraw")
    s.check("withdrawn: the host has nothing to answer", gone("a", "RoomWatchYes"))

    s.uia("b", "invoke", "-Id", "RoomWatchAsk")
    w.alert("a", "RoomWatchNo")
    s.uia("a", "invoke", "-Id", "RoomWatchNo")
    s.check("no: it is said in the row", w.reads("b", "a prefiere que juegues"))
    s.check("no: nothing changed in the room", roles(lobby)["b"][0] == "player" and seats(lobby)[1] == 0, seats(lobby))
    w.shot("2-no", "b", "Con plazas")

    before = seats(lobby)
    s.uia("c", "invoke", "-Id", "RoomWatchAsk")
    w.alert("a", "RoomWatchYes")
    s.uia("a", "invoke", "-Id", "RoomWatchYes")
    s.check("yes: c observes", until(lambda: roles(lobby)["c"][0] == "spectator"), roles(lobby))
    s.check("yes: one seat more, and as many to play as before", seats(lobby) == (before[0] + 1, 1), f"{before} -> {seats(lobby)}")
    w.shot("3-yes-host", "a", "Con plazas")
    w.shot("3-yes", "c", "Con plazas")


def seat(lobby):
    s.uia("c", "invoke", "-Id", "RoomSeat:play")
    s.check("c goes back to playing", until(lambda: roles(lobby)["c"][0] == "player"), roles(lobby))
    for account in "ab":
        s.uia(account, "invoke", "-Id", "ReadyButton")
    until(lambda: roles(lobby)["a"][1] and roles(lobby)["b"][1])
    w.alert("b", "RoomSeat:watch")
    w.alert("c", "RoomSeat:watch")
    with cf.ThreadPoolExecutor(2) as pool:
        list(pool.map(lambda account: s.uia(account, "invoke", "-Id", "RoomSeat:watch"), "bc"))
    until(lambda: "spectator" in [r[0] for r in roles(lobby).values()])
    time.sleep(2)
    now = roles(lobby)
    watching = [x for x in "bc" if now[x][0] == "spectator"]
    s.check("two press the last seat at once: one observes", len(watching) == 1, now)
    s.check("nobody else's \"ready\" was taken", now["a"][1] and not now[watching[0]][1], now)
    w.shot("4-seat-taken", "bc".replace(watching[0], ""), "Con plazas")
    w.shot("4-seat-got", watching[0], "Con plazas")
    return watching[0]


def match():
    """b came in to play, asks to observe, and c takes the place that was left."""
    recording = s.as_duel(s.FIRST)
    for account, slot, seconds in (("a", 1, 190), ("c", 2, 190), ("b", 2, 190)):
        s.testbed("fakegame", recording, "--slot", str(slot), "--seconds", str(seconds), account=account)
    lobby = w.create("a", "Duelo", "Segment:OneVOne")
    if not s.check("a opens a ranked 1v1 without seats to observe", lobby and seats(lobby) == (2, 0), lobby and seats(lobby)):
        return
    w.press("b", lobby)
    until(lambda: "b" in roles(lobby), 12)
    w.alert("b", "RoomWatchAsk")
    s.uia("b", "invoke", "-Id", "RoomWatchAsk")
    w.alert("a", "RoomWatchYes")
    s.uia("a", "invoke", "-Id", "RoomWatchYes")
    s.check("b observes the 1v1 they came in to play", until(lambda: roles(lobby)["b"][0] == "spectator"), roles(lobby))
    w.press("c", lobby)
    s.check("c takes the place that was left", until(lambda: roles(lobby).get("c", ("",))[0] == "player", 12), roles(lobby))
    time.sleep(1)
    w.shot("5-duel", "b", "Duelo")
    before = {x: len(s.log(x)) for x in "abc"}
    for account in "ac":
        s.uia(account, "invoke", "-Id", "ReadyButton")
    s.check("the match starts by itself for the three", s.wait_for("start", lambda: all("HARNESS fake game: 'wol' runs" in s.log(x)[before[x]:] for x in "abc"), 40))
    s.check("b knows it is not theirs", "observing this match" in s.log("b")[before["b"]:])
    for x in "abc":
        said = re.search(r"HARNESS BLOCKED launch game wol (.*)", s.log(x)[before[x]:])
        print(f"      {x}'s game: {said and said[1]}")
    stored = w.said("a", before["a"], r"match_reported: match=(\S+) rated=(\w+)", 260)
    s.check("the match is stored and counts", stored and stored[2] == "True", stored[0] if stored else "")
    if stored:
        who = {u[-1] for u, in rows("SELECT user_id FROM match_participants WHERE match_id = ?", stored[1])}
        s.check("for the two who played", who == {"a", "c"}, who)
    s.check("b: the room ends with the match", w.said("b", before["b"], r"dropping room .* the match we were watching is over", 15))


def main():
    w.SHOTS.mkdir(parents=True, exist_ok=True)
    if OLD:
        s.ENV["d"] = {"AOE3ML_TESTBED_EXE": OLD}
    names = {"a": "Ana", "b": "Beto", "c": "Caro", **({"d": "Dani"} if OLD else {})}
    w.fresh("Ana", "Beto", "Caro", "Dani")
    for account in names:
        saves = s.OUT / f"documents-{account}" / "My Games" / "Wars of Liberty" / "Savegame"
        saves.mkdir(parents=True, exist_ok=True)
        (saves / "sp_testbed_homecity.xml").write_text("<savedhomecity/>", encoding="utf-8")
        users = saves.parent / "Users3"
        users.mkdir(exist_ok=True)
        if not list(users.glob("*.xml")):
            shutil.copy2(next((s.OUT / "documents-a" / "My Games" / "Wars of Liberty" / "Users3").glob("*.xml")), users)

    def start(slot):
        account, where = slot
        s.testbed("launch", "--mp", "--half", where, "--software", "--lang", "es", account=account)
        s.uia(account, "invoke", "-Id", "TopTabMultiplayer")

    with cf.ThreadPoolExecutor(4) as pool:
        list(pool.map(start, zip(names, ("first", "second", "third", "third"))))
    time.sleep(3)

    lobby = w.create("a", "Con plazas", "Segment:4")
    if not s.check("a opens a casual room of four without seats to observe", lobby and seats(lobby) == (4, 0), lobby and seats(lobby)):
        return
    for account in list(names)[1:]:
        w.press(account, lobby)
    if not s.check("everybody is in", until(lambda: sorted(roles(lobby)) == sorted(names), 15), roles(lobby)):
        return
    w.alert("b", "RoomWatchAsk")
    permission(lobby)
    watcher = seat(lobby)
    if OLD:
        time.sleep(1)
        w.shot("4-older-launcher", "d", "Con plazas")
        s.check("the older launcher is still in the room", "d" in roles(lobby) and "Con plazas" in w.windows("d"))
    for account in list(names)[1:]:
        s.uia(account, "invoke", "-Id", "LeaveRoomButton")
    s.check("they leave, the observer too", until(lambda: list(roles(lobby)) == ["a"], 10), (watcher, roles(lobby)))
    s.uia("a", "invoke", "-Id", "LeaveRoomButton")
    time.sleep(1.5)
    if "--match" in sys.argv:
        match()
    for account in names:
        wrong = re.findall(r"UNHANDLED.*|Unhandled exception.*|CRASH.*", s.log(account))
        s.check(f"{account}: no errors in the log", not wrong, "; ".join(wrong)[:200])
    print(f"\n{len(s.failures)} failure(s)" + (": " + ", ".join(s.failures) if s.failures else ""))


if __name__ == "__main__":
    try:
        main()
    finally:
        if "--keep" not in sys.argv:
            s.testbed("close", "--all", check_ok=False)
            if OLD:
                s.testbed("close", account="d", check_ok=False)
            s.testbed("server", "stop", check_ok=False)
