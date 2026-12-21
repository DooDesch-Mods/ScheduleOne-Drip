"""E must keep working while the can or the sponge is in hand.

Needs a running Debug build in the slot this session holds, with a loaded save (session.ps1 -Build <Drip worktree>).
The bridge's interact command goes through the game's own "is anything blocking interaction" check, which reads the
held item. The door comes first because the storage shelf opens a menu that blocks everything after it.

    python tests/interact-while-holding.py [--slot mptest3]
"""
import argparse
import os
import sys
import time

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, "..", "..", "Workspace", "tools", "bridge"))
from s1 import Game  # noqa: E402

CASES = [  # check, item that must be in hand, object to use, player position, yaw
    ("sponge on a door", "dripsponge", "Door", (-68.6, 1.1, 85.0), -90),
    ("can on a storage locker", "dripcan", "Locker", (-5.7, 1.1, 110.0), 90),
]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--slot")
    game = Game(parser.parse_args().slot)
    failed = 0
    for name, tool, target, (x, y, z), yaw in CASES:
        moved = game.world("teleport", {"x": x, "y": y, "z": z, "yaw": yaw})
        if not moved.get("ok"):
            print("FAIL %s - teleport: %s" % (name, moved.get("error")))
            failed += 1
            continue
        given = str(game.run("dripgive sponge" if tool == "dripsponge" else "dripgive", until="dripgive"))
        if "holding " + tool not in given:
            print("FAIL %s - not in hand: %s" % (name, given))
            failed += 1
            continue
        time.sleep(1)
        answer = game.call("interact", {"query": target})
        ok = bool(answer.get("ok"))
        print("%s %s - %s" % ("PASS" if ok else "FAIL", name, answer.get("result") if ok else answer.get("error")))
        failed += not ok
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
