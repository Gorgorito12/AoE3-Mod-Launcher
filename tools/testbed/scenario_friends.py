"""Friends between three accounts: invite several, a match looked at from outside, how it ended, a
rematch, and being told when somebody comes.

    python -I tools/testbed/scenario_friends.py

Starts a fresh local server with the three as friends. About six minutes, because a match shorter than
three is never reported. The captures stay in out/friends/.
"""
import re
import sys
import time

sys.path.insert(0, __import__("os").path.dirname(__file__))
import scenario_two_accounts as s  # noqa: E402
from scenario_switch import fresh  # noqa: E402

FRIENDS = "Amigos"


def shot(name, account, title=FRIENDS):
    s.testbed("shot", str(s.OUT / "friends" / f"{name}.png"), "--title", title, account=account, check_ok=False)


def press(account, control, window=FRIENDS):
    done = s.uia(account, "invoke", "-Id", control, "-Window", window)
    return bool(done.get("ok"))


def reads(account, words):
    return words in s.testbed("uia", "tree", account=account, check_ok=False)


def main():
    (s.OUT / "friends").mkdir(parents=True, exist_ok=True)
    fresh("El Taita", "skibidi", "Miron", friends=("ab", "ac", "bc"))
    for account, where in (("a", "first"), ("b", "second"), ("c", "third")):
        s.testbed("launch", "--mp", "--half", where, "--software", "--lang", "es", account=account)
        s.uia(account, "invoke", "-Id", "TopTabMultiplayer")
    time.sleep(5)
    for account in "ac":
        s.uia(account, "invoke", "-Id", "SocialButton")
    time.sleep(2)

    # Several at once. Cancelled first: whoever was marked stays so.
    s.check("a marks two friends", press("a", "Pick:dev-b") and press("a", "Pick:dev-c"))
    press("a", "OpenRoom")
    time.sleep(1.5)
    s.uia("a", "invoke", "-Id", "CancelButton")
    time.sleep(1)
    shot("1-marked", "a")
    s.check("the marks outlive a cancelled room", reads("a", "Abrir e invitar a 2"))
    before = {x: len(s.log(x)) for x in "abc"}
    press("a", "OpenRoom")
    time.sleep(1.5)
    s.uia("a", "invoke", "-Id", "CreateButton")
    for account in "bc":
        s.check(f"{account} is invited", s.wait_for("invite", lambda: re.search(r"AppToast .*", s.log(account)[before[account]:]), 20))
    time.sleep(2)
    shot("2-own-room", "a")
    s.check("a leaves the room", press("a", "LeaveRoom"))
    time.sleep(3)

    # One, and the match is played.
    recording = s.as_duel(s.SECOND)
    s.testbed("fakegame", recording, "--slot", "1", account="a")
    s.testbed("fakegame", recording, "--slot", "2", account="b")
    before = {x: len(s.log(x)) for x in "abc"}
    press("a", "Pick:dev-b")
    press("a", "OpenRoom")
    time.sleep(1.5)
    s.uia("a", "invoke", "-Id", "Segment:OneVOne")
    s.uia("a", "invoke", "-Id", "CreateButton")
    lobby = s.wait_for("room", lambda: (re.search(r"CreateRoom: lobby id (\w+) created", s.log("a")[before["a"]:]) or [None, None])[1], 20)
    if not s.check("a opens a room for b", lobby):
        return
    (s.OUT / "friends" / "lobby.txt").write_text(lobby)
    s.uia("b", "invoke", "-Id", f"RoomAction:{lobby}")
    time.sleep(3)
    s.uia("a", "invoke", "-Id", "ReadyButton")
    s.uia("b", "invoke", "-Id", "ReadyButton")
    s.check("the match starts", s.wait_for("start", lambda: "HARNESS fake game" in s.log("a")[before["a"]:], 40))
    time.sleep(8)
    shot("3-now-under-way", "c")
    s.check("c looks at a's match", press("c", "Person:dev-a"))
    time.sleep(3)
    shot("4-talk-under-way", "c")
    stored = s.wait_for("stored", lambda: "TryReportMatchAsync: reported match" in s.log("a")[before["a"]:], 260)
    s.check("the match is stored", stored)
    # b won in that recording, so b is who can be congratulated.
    press("c", "Person:dev-b")
    s.check("c is told how it ended, and congratulates b", s.wait_for("ended", lambda: press("c", "Cheer:dev-b"), 30))
    time.sleep(.5)
    shot("5-ended", "c")

    # The match between the messages, and the rematch from there.
    s.uia("b", "invoke", "-Id", "SocialButton")
    time.sleep(1)
    s.uia("a", "invoke", "-Id", "LeaveRoomButton")
    time.sleep(4)
    s.check("a opens the conversation with b", press("a", "Person:dev-b"))
    time.sleep(4)
    shot("7-match-line", "a")
    before = {x: len(s.log(x)) for x in "abc"}
    s.check("a asks for the rematch", press("a", "Rematch"))
    s.check("b is invited to it", s.wait_for("invite", lambda: re.search(r"AppToast .*", s.log("b")[before["b"]:]), 20))
    time.sleep(2)
    shot("8-rematch", "a")

    # Told once when somebody comes. Not b, whose victory is still the news; and only with the notice of
    # every friend switched off, which says it already.
    press("c", "AccountButton")
    time.sleep(.6)
    press("c", "NotifyFriendOnline")
    press("c", "AccountButton")
    s.testbed("close", account="a")
    press("c", "Person:dev-a")
    s.check("c asks to be told", s.wait_for("gone", lambda: press("c", "TellMe:dev-a"), 60))
    time.sleep(.5)
    shot("6-tell-me", "c")
    before = len(s.log("c"))
    s.testbed("launch", "--mp", "--half", "first", "--software", "--lang", "es", account="a")
    s.check("c is told that a came", s.wait_for("came", lambda: re.search(r"AppToast .*", s.log("c")[before:]), 40))
    for account in "abc":
        bad = re.findall(r"UNHANDLED.*|NON-CONVERGING.*", s.log(account))
        s.check(f"{account}: nothing broke", not bad, "; ".join(bad[:2]))
    print(f"\n{len(s.failures)} failure(s)" + (": " + ", ".join(s.failures) if s.failures else ""))


if __name__ == "__main__":
    main()
