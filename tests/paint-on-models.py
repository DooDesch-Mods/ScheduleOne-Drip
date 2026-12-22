"""Paint sticks to the visible models, looks lit or glowing, runs after four passes, and undo works per mouse press.

Needs a running Debug build in a slot with a loaded save (session.ps1 -Build <Drip worktree>). Every check sprays through
the mod's own aiming and mouse code (dripcheck); this script moves the player and collects PASS and FAIL.

    python tests/paint-on-models.py [--slot mptest3] [--only aim,passes] [--shots]
"""
import argparse
import os
import re
import sys
import time

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "..", "Workspace", "tools", "bridge"))
from s1 import Game  # noqa: E402

PLACES = {  # name: player position, yaw
    "payphone": ((-24.76, 1.1, 96.98), 90),
    "barn wall": ((192.0, 1.8, -20.7), 0),
    "motel door": ((-68.6, 1.1, 85.0), -90),
    "storage lockers": ((-5.7, 1.1, 110.0), 90),
    "skip": ((1.4, 1.1, 86.8), 0),
    "fir trees": ((-35.6, -2.3, 120.3), 90),
    "forest tree": ((174.9, 2.2, 4.95), 90),
    "wooden stairs": ((-22.4, 0.2, 143.8), 90),
}
CHECKS = [  # check, place
    ("speed", "payphone"),
    ("juice", "barn wall"),
    ("aim", "payphone"),
    ("aim", "motel door"),
    ("aim", "storage lockers"),
    ("aim", "barn wall"),
    ("aim", "forest tree"),
    ("passes", "barn wall"),
    ("undo", "barn wall"),
    ("piece", "barn wall"),
    ("wipe", "payphone"),
    ("wipe", "barn wall"),
    ("old", "storage lockers"),
    ("recent", "barn wall"),
    ("clear", "barn wall"),
    ("looks", "barn wall"),
    ("cover", "payphone"),
    ("cover", "skip"),
    ("cover", "fir trees"),
    ("cover", "forest tree"),
    ("cover", "wooden stairs"),
    ("reload", "barn wall"),
]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--slot")
    parser.add_argument("--only")
    parser.add_argument("--shots", action="store_true")
    args = parser.parse_args()
    game = Game(args.slot)
    # A phone that is out blocks every tool.
    game.world("phone", {"open": False})
    wanted = args.only.split(",") if args.only else None
    failed = passed = 0
    last = None
    for check, place in CHECKS:
        if wanted and check not in wanted:
            continue
        (x, y, z), yaw = PLACES[place]
        if place != last:
            game.world("teleport", {"x": x, "y": y, "z": z, "yaw": yaw})
            time.sleep(1.5)
            last = place
        out = str(game.run("dripcheck " + check, until=r"\[Check\] done " + check, max_wait_ms=60000))
        lines = re.findall(r"\[Check\] ([^\n'\"\\]+)", out)
        print("== %s at the %s" % (check, place))
        for line in lines:
            print("   " + line)
        good, bad = (sum(l.startswith(w) for l in lines) for w in ("PASS", "FAIL"))
        if not any(l.startswith("done") for l in lines):
            print("   FAIL no end of the check in the log")
            bad += 1
        passed += good
        failed += bad
        if args.shots and check in ("looks", "passes", "cover"):
            print("   shot", game.shot())
    print("%d passed, %d failed" % (passed, failed))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
