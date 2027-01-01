"""A ranked 1v1 with two people watching, from the seats to the end of the match.

    python -I tools/testbed/scenario_watch.py [--keep]

c still has the game open when the match is reported and d closed it before: until 2026-12-31 the first was
left waiting for a result that was not theirs, and the second in a dead room that offered to reopen the game.
About five minutes, most of it the simulated match. The captures stay in out/watch/.
"""
import concurrent.futures as cf
import os
import re
import shutil
import sys
import time

sys.path.insert(0, os.path.dirname(__file__))
import scenario_switch as w  # noqa: E402
import scenario_two_accounts as s  # noqa: E402

w.SHOTS = s.OUT / "watch"


def main():
    w.SHOTS.mkdir(parents=True, exist_ok=True)
    s.testbed("server", "stop", check_ok=False)  # one that is running is not emptied
    s.testbed("server", "start", "--fresh")
    for account, name in zip("abcd", ("Ana", "Beto", "Caro", "Dani")):
        s.testbed("token", "--name", name, account=account)
    for account in "abcd":
        saves = s.OUT / f"documents-{account}" / "My Games" / "Wars of Liberty" / "Savegame"
        saves.mkdir(parents=True, exist_ok=True)
        (saves / "sp_testbed_homecity.xml").write_text("<savedhomecity/>", encoding="utf-8")
        # Only a and b are given the player's profile; the fake game needs one to name.
        users = saves.parent / "Users3"
        users.mkdir(exist_ok=True)
        if not list(users.glob("*.xml")):
            shutil.copy2(next((s.OUT / "documents-a" / "My Games" / "Wars of Liberty" / "Users3").glob("*.xml")), users)

    def start(slot):
        account, where = slot
        s.testbed("launch", "--mp", "--half", where, "--software", "--lang", "es", account=account)
        s.uia(account, "invoke", "-Id", "TopTabMultiplayer")

    with cf.ThreadPoolExecutor(4) as pool:
        list(pool.map(start, (("a", "first"), ("b", "second"), ("c", "third"), ("d", "third"))))
    time.sleep(3)

    recording = s.as_duel(s.FIRST)
    for account, slot, seconds in (("a", 1, 190), ("b", 2, 190), ("c", 2, 420), ("d", 2, 40)):
        s.testbed("fakegame", recording, "--slot", str(slot), "--seconds", str(seconds), account=account)
    lobby = w.create("a", "Con publico", "Segment:OneVOne", "Segment:2")
    if not s.check("a opens a ranked 1v1 with two seats to watch", lobby and w.room(lobby).get("spectator_slots") == 2, lobby):
        return
    w.press("b", lobby)
    s.check("b takes the other seat to play", s.wait_for("b", lambda: "b" in w.people(lobby), 10))
    time.sleep(2)
    for account in "cd":
        w.press(account, lobby)
        s.check(f"{account} takes a seat to watch", s.wait_for("in", lambda: account in w.people(lobby), 10))
    time.sleep(1)
    w.shot("1-seats", "c", "Con publico")

    before = {x: len(s.log(x)) for x in "abcd"}
    for account in "abcd":
        s.uia(account, "invoke", "-Id", "ReadyButton")
    s.check("the match starts for the four", s.wait_for("start", lambda: all("HARNESS fake game: 'wol' runs" in s.log(x)[before[x]:] for x in "abcd"), 40))
    s.check("c and d know it is not theirs", all("observing this match" in s.log(x)[before[x]:] for x in "cd"))
    time.sleep(55)
    w.shot("2-d-closed-the-game", "d", "Con publico")

    stored = w.said("a", before["a"], r"match_reported: match=(\S+) rated=(\w+)", 260)
    s.check("the match is stored and counts", stored and stored[2] == "True", stored[0] if stored else "")
    for account in "cd":
        ended = w.said(account, before[account], r"dropping room .* the match we were watching is over", 15)
        s.check(f"{account}: the room ends with the match", ended)
        s.check(f"{account}: and it is said", w.alert(account, "MpAlertPrimary") and w.reads(account, "Terminó la partida que observabas"))
        w.shot(f"3-over-{account}", account)
        s.check(f"{account}: no room window is left", "Con publico" not in w.windows(account), w.windows(account).strip())
        s.check(f"{account}: no result is waited for", not re.search(r"Result card:", s.log(account)[before[account]:]))
    s.check("c's game was left open", not re.search(r"we left the room", s.log("c")[before["c"]:]))
    s.uia("c", "invoke", "-Id", "MpAlertPrimary")
    other = w.create("c", "Otra sala")
    s.check("c can open another room at once", other and w.people(other) == ["c"])
    for account in "abcd":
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
