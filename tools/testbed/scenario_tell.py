"""The bell of a match under way: a and b play a ranked 1v1, c asks to be told when it ends.

    python -I tools/testbed/scenario_tell.py

Starts a fresh local server.
Leaves the three launchers open and the captures in out/: tell-asked.png (during the match) and
tell-told.png (the notice, which names who won).
"""
import re
import sys
import time

sys.path.insert(0, __import__("os").path.dirname(__file__))
import scenario_two_accounts as s  # noqa: E402
from scenario_switch import fresh  # noqa: E402


def main():
    fresh("El Taita", "skibidi", "Miron")
    for account, where in (("a", "first"), ("b", "second"), ("c", "third")):
        s.testbed("launch", "--mp", "--half", where, "--software", "--lang", "es", account=account)
        s.uia(account, "invoke", "-Id", "TopTabMultiplayer")
    time.sleep(6)
    recording = s.as_duel(s.SECOND)
    s.testbed("fakegame", recording, "--slot", "1", account="a")
    s.testbed("fakegame", recording, "--slot", "2", account="b")
    before_a = len(s.log("a"))
    s.uia("a", "invoke", "-Id", "CreateRoomButton")
    time.sleep(2)
    s.uia("a", "invoke", "-Id", "Segment:OneVOne")
    s.uia("a", "invoke", "-Id", "CreateButton")
    lobby = s.wait_for("room", lambda: (re.search(r"CreateRoom: lobby id (\w+) created", s.log("a")[before_a:]) or [None, None])[1], 20)
    print("lobby", lobby)
    s.uia("b", "invoke", "-Id", f"RoomAction:{lobby}")
    time.sleep(3)
    s.uia("a", "invoke", "-Id", "ReadyButton")
    s.uia("b", "invoke", "-Id", "ReadyButton")
    started = s.wait_for("start", lambda: "HARNESS fake game" in s.log("a")[before_a:], 40)
    print("started", bool(started))
    # c's Rooms row now says "Tell me"; the list polls every few seconds.
    time.sleep(12)
    before_c = len(s.log("c"))
    s.uia("c", "invoke", "-Id", f"RoomAction:{lobby}")
    print("asked", bool(s.wait_for("bell", lambda: f"notice about {lobby} (MatchEnds) asked for" in s.log("c")[before_c:], 10)))
    print(s.testbed("shot", str(s.OUT / "tell-asked.png"), "--title", "Wars of Liberty", account="c"))
    # The simulated game lasts 190 s; the report closes the room, and that rings the bell.
    s.wait_for("stored", lambda: "TryReportMatchAsync: reported match" in s.log("a")[before_a:], 260)
    told = s.wait_for("told", lambda: re.search(rf"told about {lobby} .*", s.log("c")[before_c:]), 60)
    print(told.group(0) if told else "c was never told")
    time.sleep(1)
    print(s.testbed("windows", account="c"))
    print(re.findall(r"AppToast.*", s.log("c")[before_c:]))
    print(s.testbed("shot", str(s.OUT / "tell-told.png"), "--title", "AoE3 Mod Launcher", account="c", check_ok=False))


if __name__ == "__main__":
    main()
