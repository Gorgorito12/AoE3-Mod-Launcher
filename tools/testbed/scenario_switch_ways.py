"""The other ways from one room to another (see scenario_switch.py for the list): a link, an invitation
and the two questions that need a rival waiting: a quick match and a tournament.

    python -I tools/testbed/scenario_switch_ways.py [--keep]

Starts a fresh local server. About two minutes. The captures stay in out/switch/.
"""
import concurrent.futures as cf
import hashlib
import os
import re
import sys
import time

sys.path.insert(0, os.path.dirname(__file__))
import scenario_switch as w  # noqa: E402
import scenario_two_accounts as s  # noqa: E402
from scenario_switch import api, create, people, reads, said, shot  # noqa: E402


def link(account, lobby):
    """What the running launcher gets when somebody presses a wol-launcher:// link (App's pipe)."""
    folder = str((s.OUT / f"run-{account}").resolve()).upper()
    suffix = hashlib.sha256(folder.encode()).hexdigest()[:12]
    since = len(s.log(account))
    with open(rf"\\.\pipe\WarsOfLibertyLauncher.DeepLink.v1.harness-{suffix}", "w", encoding="utf-8") as pipe:
        pipe.write(lobby + "\n")
    return since


def moved(account, since, old, new):
    return said(account, since, rf"Leaving room {old} \(moving to room {new}\)") and s.wait_for(
        "in", lambda: account in people(new) and account not in people(old), 8)


def main():
    w.SHOTS.mkdir(parents=True, exist_ok=True)
    s.testbed("server", "stop", check_ok=False)  # one that is running is not emptied
    s.testbed("server", "start", "--fresh")
    for account, name in zip("abcde", ("Ana", "Beto", "Caro", "Dani", "Eli")):
        s.testbed("token", "--name", name, account=account)
    for one, other in (("a", "d"), ("a", "c")):
        api(one, "POST", f"/friends/dev-{other}", {})
        api(other, "POST", f"/friends/dev-{one}", {})

    def start(slot):
        account, where = slot
        s.testbed("launch", "--mp", "--half", where, "--software", "--lang", "es", account=account)
        s.uia(account, "invoke", "-Id", "TopTabMultiplayer")

    with cf.ThreadPoolExecutor(3) as pool:
        list(pool.map(start, (("a", "first"), ("b", "second"), ("c", "third"))))
    time.sleep(3)

    own = create("a", "Sala de Ana")
    if not s.check("a is in a room of her own", own and people(own) == ["a"]):
        return
    detail = w.room(own)
    mod = {k: detail[k] for k in ("mod_id", "mod_combined_hash")}
    dani = api("d", "POST", "/lobbies", {"title": "Sala de Dani", "max_players": 4, **mod})["id"]
    eli = api("e", "POST", "/lobbies", {"title": "Sala de Eli", "max_players": 4, **mod})["id"]

    # A link.
    since = link("a", eli)
    s.check("link: a goes to e's room, unasked", moved("a", since, own, eli) and "asked before" not in s.log("a")[since:])

    # Friends has one button a person, and in a room of one's own or another's it is "Invite" (design 164).
    caro = create("c", "Sala de Caro")
    s.uia("a", "invoke", "-Id", "SocialButton")
    s.check("friends: in a room it offers to invite", s.uia("a", "wait", "-Id", "Invite:dev-c", "-Timeout", "15000").get("id"))

    # An invitation, taken from its card.
    since = link("a", dani)
    s.check("link: a goes to d's room", moved("a", since, eli, dani))
    since = len(s.log("a"))
    s.uia("c", "invoke", "-Id", "InvitePlayersButton")
    time.sleep(1.5)
    shot("7-invite", "c", "Invitar")
    pressed = s.uia("c", "invoke", "-Id", "Invite:dev-a").get("ok")
    s.check("invitation: c invites a", pressed)
    s.uia("a", "wait", "-Id", "ToastAction:Unirse", "-Timeout", "8000")
    s.uia("a", "invoke", "-Id", "ToastAction:Unirse")
    s.check("invitation: a goes to c's room, unasked", moved("a", since, dani, caro) and "asked before" not in s.log("a")[since:])

    # Quick match: both found, and one is offered another room.
    s.uia("a", "invoke", "-Id", "LeaveRoomButton")
    time.sleep(1)
    for account in "ab":
        s.uia(account, "invoke", "-Id", "QuickCard:Search")
    for account in "ab":
        s.uia(account, "wait", "-Id", "MatchFoundAccept", "-Timeout", "15000")
        s.uia(account, "invoke", "-Id", "MatchFoundAccept")
    matched = s.wait_for("matched", lambda: next((r["id"] for r in api("d", "GET", "/lobbies")["lobbies"] if r.get("matchmaking")), None), 15)
    s.check("quick match: a and b are in the matched room", matched and s.wait_for("both", lambda: people(matched) == ["a", "b"], 10))
    since = link("a", eli)
    asked = w.alert("a", "MpAlertCancel")
    shot("8-quick-asked", "a")
    s.uia("a", "invoke", "-Id", "MpAlertCancel")
    s.check("quick match: a is asked, and stays", asked and said("a", since, r"asked before leaving \w+ \(MatchedRival\) — no")
            and people(matched) == ["a", "b"])

    # A tournament's room.
    cup = api("d", "POST", "/tournaments", {"name": "Copa", "mod_id": mod["mod_id"], "capacity": 4})["id"]
    api("d", "POST", f"/tournaments/{cup}/open", {})
    for account in "ce":
        api(account, "POST", f"/tournaments/{cup}/entrants", {})
    api("d", "POST", f"/tournaments/{cup}/close", {})
    api("d", "POST", f"/tournaments/{cup}/seed", {})
    began = api("d", "POST", f"/tournaments/{cup}/start", {})
    view = api("d", "GET", f"/tournaments/{cup}")
    match = next((m["id"] for m in view.get("matches", [])), None)
    api("e", "POST", f"/lobbies/{eli}/leave", {})
    slot = api("e", "POST", f"/tournaments/{cup}/matches/{match}/lobby", {**mod}) if match else began
    s.check("tournament: e opens the match's room", slot.get("id"), str(slot)[:160])
    if slot.get("id"):
        since = link("c", slot["id"])
        s.check("tournament: c goes to it", moved("c", since, caro, slot["id"]))
        time.sleep(1)
        since = link("c", dani)
        asked = w.alert("c", "MpAlertPrimary")
        shot("9-tournament-asked", "c")
        s.uia("c", "invoke", "-Id", "MpAlertPrimary")
        s.check("tournament: c is asked, and goes", asked and said("c", since, r"\(TournamentMatch\) — yes") and moved("c", since, slot["id"], dani))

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
