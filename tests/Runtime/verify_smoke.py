"""Compare the two Unity output logs from a -ten-rounds smoke run."""

import argparse
import re
from pathlib import Path


def require(ok, message):
    if not ok:
        raise SystemExit("FAIL " + message)


def rounds(path):
    log = path.read_text(encoding="utf-8-sig", errors="replace")
    require(re.search(r"Loading \[SwarmQueen Multiplayer 0\.3\.[01]\]", log), f"{path}: plugin version")
    error = re.search(r"^.*(?:\w+Exception:|\[Error\s*:|SQMP Smoke\] FAIL ).*$", log, re.M)
    if error:
        raise SystemExit(f"FAIL {path}: {error[0]}")
    ids = re.findall(r"SQMP Smoke\] PLAY (\d+)", log)
    require(len(ids) == len(set(ids)) == 10 and "0" not in ids, f"{path}: match IDs")
    require(re.findall(r"Both scenes ready, match=(\d+)", log) == ids, f"{path}: readiness")
    require(log.count("Returned to offline mode; session state cleared.") == 10, f"{path}: teardown")
    parts = re.split(r"SQMP Smoke\] PLAY \d+", log)[1:]
    for index, part in enumerate(parts, 1):
        require(re.findall(r"SQMP Smoke\] PASS round (\d+)", part) == [str(index)],
                f"{path}: round {index} incomplete")
    return ids, parts


def verify(host_path, client_path):
    ids, host = rounds(host_path)
    remote, client = rounds(client_path)
    require(ids == remote, "host and client joined different matches")
    for index, (left, right) in enumerate(zip(host, client), 1):
        events = {1: ["PAUSED", "RESUMED"], 2: ["TOXIN BALANCE 85", "SPEED 2"],
                  3: ["VOTE Rejected"], 4: ["VOTE Expired"], 7: ["WINNER 2"], 8: ["WINNER 1"]}
        for event in events.get(index, []):
            for part in (left, right):
                require(re.search(r"SQMP Smoke\] " + re.escape(event) + "$", part, re.M),
                        f"round {index}: missing {event}")
        units = {1: ("Harvester", 4, 25), 5: ("BladeMaggot", 1, 25), 6: ("Spitter", 1, 20)}
        if index in units:
            kind, count, cost = units[index]
            accepted = re.findall(r"production accepted: owner=(\d+) request=(\d+) type=(\w+) nectar=(\d+) ", left)
            expected = [(str(p), str(n), kind, str(100 - cost * n))
                        for p in (1, 2) for n in range(1, count + 1)]
            require(sorted(accepted) == expected, f"round {index}: charges")
            spawned = re.findall(r"host unit spawned: entityId=(\d+) request=(\d+) type=(\w+) friendly=(True|False)", left)
            puppets = re.findall(r"client spawned puppet entityId=(\d+) request=(\d+) type=(\w+) team=([01])", right)
            require(len(set(row[0] for row in spawned)) == len(spawned) == len(expected),
                    f"round {index}: missing or duplicate entities")
            require(sorted(("1" if f == "True" else "2", n, t) for _, n, t, f in spawned)
                    == [row[:3] for row in expected], f"round {index}: request ownership")
            require(sorted((e, n, t, "1" if f == "True" else "0") for e, n, t, f in spawned)
                    == sorted(puppets), f"round {index}: puppet mismatch")
        print(f"PASS round {index}, match {ids[index - 1]}")
    require("spawn rejected: request #5 Harvester reason=InsufficientNectar" in client[0],
            "missing low-balance rejection")
    for side, owner in (("host", 1), ("client", 2)):
        require(f"nectar income routed: side={side} owner={owner} " in host[0],
                f"missing {side} harvest")
    print("PASS scene readiness, charges, 12 spawn pairs, rejection, votes, results and teardown")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("host", type=Path)
    parser.add_argument("client", type=Path)
    args = parser.parse_args()
    verify(args.host, args.client)
