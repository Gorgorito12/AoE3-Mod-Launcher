"""The server stops and comes back with two people in a room, as when it is updated: both must still be in it.

    python -I tools/testbed/scenario_server_down.py [--match]

Starts a fresh local server. About a minute. With --match it stops in the middle of a ranked 1v1, whose
result must still count (four minutes). Run it also with AOE3ML_TESTBED_EXE on the last published
launcher: on the day of an update that is the one the players have. The captures stay in out/down/.
"""
import concurrent.futures as cf
import os
import re
import sys
import time

sys.path.insert(0, os.path.dirname(__file__))
import scenario_two_accounts as s  # noqa: E402
from scenario_switch import create, fresh, people, reads  # noqa: E402

SHOTS = s.OUT / "down"


def start(slot):
    account, where = slot
    s.testbed("launch", "--mp", "--half", where, "--software", "--lang", "es", account=account)
    s.uia(account, "invoke", "-Id", "TopTabMultiplayer")


def during_a_match():
    stopped = []

    def stop_and_start():
        s.wait_for("begun", lambda: "HARNESS fake game: 'wol' runs" in s.log("b"), 90)
        time.sleep(60)
        s.testbed("server", "stop")
        time.sleep(8)
        s.testbed("server", "start")
        stopped.append(True)

    for account in "ab":  # as scenario_two_accounts: with no home city the rules are not passed
        saves = s.OUT / f"documents-{account}" / "My Games" / "Wars of Liberty" / "Savegame"
        saves.mkdir(parents=True, exist_ok=True)
        (saves / "sp_testbed_homecity.xml").write_text("<savedhomecity/>", encoding="utf-8")
    with cf.ThreadPoolExecutor(1) as pool:
        pool.submit(stop_and_start)
        s.play_match(s.as_duel(s.SECOND), "server down in the match")
    s.check("the server did stop in the middle", bool(stopped))
    for x in "ab":
        s.testbed("shot", str(SHOTS / f"match-{x}.png"), account=x, check_ok=False)


def finish():
    s.testbed("close", "--all")
    print(f"\n{len(s.failures)} failure(s)")
    sys.exit(1 if s.failures else 0)


def main():
    SHOTS.mkdir(parents=True, exist_ok=True)
    fresh("Ana", "Beto", "Caro", "Dani")
    with cf.ThreadPoolExecutor(2) as pool:
        list(pool.map(start, (("a", "first"), ("b", "second"))))
    time.sleep(3)
    if "--match" in sys.argv:
        during_a_match()
        finish()
    room = create("a", "Sala de Ana")
    s.uia("b", "invoke", "-Id", f"RoomAction:{room}")
    s.check("b is in a's room", s.wait_for("in", lambda: people(room) == ["a", "b"], 10))

    since = {x: len(s.log(x)) for x in "ab"}
    s.testbed("server", "stop")
    time.sleep(6)
    s.testbed("shot", str(SHOTS / "down-b.png"), "--title", "Sala", account="b", check_ok=False)
    s.testbed("server", "start")
    for x in "ab":
        s.check(f"{x} is back in the room by itself",
                s.wait_for("back", lambda: "Reconnected to multiplayer server" in s.log(x)[since[x]:], 40))
        s.check(f"{x} was not put out", not re.search("dropping room|closed for good", s.log(x)[since[x]:]))
    # Ready reaches the other one only through both sockets.
    s.uia("b", "invoke", "-Id", "ReadyButton")
    time.sleep(1.5)
    s.check("a sees b ready", reads("a", "1 de 2 listos"))
    for x in "ab":
        s.testbed("shot", str(SHOTS / f"up-{x}.png"), "--title", "Sala", account=x, check_ok=False)
    finish()


if __name__ == "__main__":
    main()
