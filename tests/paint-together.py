"""Two players see the same paint: looks, whole-press undo, deleting a picture, sponge, and a player who joins later.

Needs two running Debug builds in one co-op session (session.ps1 -Coop -Build <Drip worktree>).

    python tests/paint-together.py --host mptest5 --client mptest6 [--shots]
"""
import argparse
import os
import re
import sys
import time

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "..", "Workspace", "tools", "bridge"))
from s1 import Game  # noqa: E402

WALL = {"x": 192.0, "y": 1.8, "z": -20.7, "yaw": 0}
PHONE = {"x": -24.76, "y": 1.1, "z": 96.98, "yaw": 90}
STEPS = [  # who sprays, check, place
    ("host", "looks", WALL),
    ("client", "piece", WALL),
    ("client", "undo", WALL),
    ("client", "wipe", WALL),
    ("client", "cover", PHONE),
    ("host", "wipe", PHONE),
    ("client", "rejoin", PHONE),
]


def run(game, check):
    out = str(game.run("dripcheck " + check, until=r"\[Check\] done " + check, max_wait_ms=60000))
    return re.findall(r"\[Check\] ([^\n'\"\\]+)", out)


def finish_character(game):
    """A client's first visit starts in the character creator, where no tool can be held."""
    opened = False
    for _ in range(45):
        answer = game.call("ui_click", {"query": "Topbar/Next", "index": 0})
        if answer.get("ok"):
            opened = True
        elif opened:
            # The intro fades out before the player can hold anything.
            if game.call("ui_click", {"query": "Finalize/Done", "index": 0}).get("ok"):
                time.sleep(8)
            return
        time.sleep(1)


def digest(game):
    found = [line for line in run(game, "digest") if line.startswith("digest")]
    return found[0] if found else None


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--host", required=True)
    parser.add_argument("--client", required=True)
    parser.add_argument("--shots", action="store_true")
    parser.add_argument("--only", help="comma separated checks, for example cover,rejoin")
    args = parser.parse_args()
    games = {"host": Game(args.host), "client": Game(args.client)}
    failed = passed = 0
    last = None
    finish_character(games["client"])
    for game in games.values():
        game.world("phone", {"open": False})
        # Clearing is a console command that only empties the machine it runs on.
        run(game, "clear")
    for who, check, place in STEPS:
        if args.only and check not in args.only.split(","):
            continue
        if place != last:
            for offset, game in enumerate(games.values()):
                # Side by side, so neither blocks the other.
                side = "z" if place["yaw"] else "x"
                spot = dict(place, **{side: place[side] + offset * 0.7})
                game.world("teleport", spot)
            time.sleep(2)
            last = place
        print("== %s: %s" % (who, check))
        lines = run(games[who], check)
        for line in lines:
            print("   " + line)
        failed += sum(line.startswith("FAIL") for line in lines)
        if not any(line.startswith("done") for line in lines):
            print("   FAIL no end of the check in the log")
            failed += 1
        if check == "cover":
            other = games["host" if who == "client" else "client"]
            time.sleep(1)
            for line in run(other, "wet"):
                print("   other side: " + line)
                passed += line.startswith("PASS")
                failed += line.startswith("FAIL")
        # The network sends a few packets per frame, so both sides get time to agree.
        end = time.time() + 20
        while True:
            host, client = digest(games["host"]), digest(games["client"])
            if host and host == client or time.time() > end:
                break
            time.sleep(1)
        same = bool(host) and host == client
        passed, failed = passed + same, failed + (not same)
        print("   %s both sides %s%s" % ("PASS" if same else "FAIL", host, "" if same else " / " + str(client)))
        if args.shots and check in ("looks", "cover"):
            for name, game in games.items():
                print("   shot", name, game.shot())
    print("%d passed, %d failed" % (passed, failed))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
