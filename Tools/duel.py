"""Summarise Unity -check Duel logs. Compare only like-for-like openings."""
import argparse
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
import re
from statistics import mean

if __package__:
    from .siltline import STAMP
else:
    from siltline import STAMP


SIDES = {"west": 1, "east": -1}
COUNTS = {"latencyTicks", "idleTicks", "contactTick", "taken", "held30s", "checkpoints"}
PAIRS = {"starts", "exchange", "pressure"}
SETTINGS = {"runner", "map", "mode", "difficulty", "faction"}
NUMBERS = {"rivalSeed", "target", "deadline", "hz", "limit", "supplies", "staff", "rivalSupplies", "rivalStaff"}


@dataclass
class Game:
    opening: dict[str, str | int]
    revision: str
    ticks: int
    winner: int | None
    ending: str
    state_hash: str
    sides: dict[str, dict[str, int]]


def read_game(rows) -> Game:
    opening = rows.pop("game", None)
    if rows.keys() != SIDES.keys():
        raise ValueError("expected west and east")
    # Archives kept duration and hash on east alone. Neither a full clock
    # nor an early stop tells us who won.
    info = rows["east"] if opening is None else opening
    ticks = int(info.pop("ticks"))
    digest = info.pop("hash")
    if ticks <= 0 or not re.fullmatch("[0-9a-fA-F]{16}", digest):
        raise ValueError("invalid duration or state hash")
    if opening is None:
        winner, ending, revision = None, "n/a", "unknown"
    else:
        winner = int(opening.pop("winner"))
        ending = opening.pop("ending")
        revision = opening.pop("revision")
        if winner not in (-1, 0, 1) or (winner == 0) != (ending == "None"):
            raise ValueError("inconsistent winner and ending")
        if opening.keys() != SETTINGS | NUMBERS or opening["runner"] != "Duel":
            raise ValueError("invalid opening")
        for key in NUMBERS:
            opening[key] = int(opening[key])
        if opening["hz"] <= 0 or ticks > opening["limit"] or (not winner and ticks != opening["limit"]):
            raise ValueError("incomplete game")
    for side, row in rows.items():
        if row.keys() != COUNTS | PAIRS:
            raise ValueError(f"incomplete or unexpected {side} metrics")
        for name in COUNTS:
            row[name] = int(row[name])
        for name in PAIRS:
            row[name], row[name + "Total"] = map(int, row[name].split("/"))
        if not -1 <= row["contactTick"] <= ticks or any(n < 0 for k, n in row.items() if k != "contactTick"):
            raise ValueError(f"invalid {side} metrics")
    return Game(opening or {}, revision, ticks, winner, ending, digest.upper(), rows)


def ledger(path):
    records = {}
    for line in path.read_text(errors="replace").splitlines():
        line = STAMP.sub("", line)
        if not line.startswith("DUEL "):
            continue
        _, seed, part, *values = line.split()
        rows = records.setdefault(int(seed), {})
        if part in rows:
            raise ValueError(f"{path}: duplicate duel {seed} {part}")
        row = rows[part] = {}
        for item in values:
            name, value = item.split("=")
            if not value or name in row:
                raise ValueError(f"{path}: empty or duplicate {name} for {seed} {part}")
            row[name] = value
    if len(records) != 6:
        raise ValueError(f"{path}: expected six complete two-sided games")
    games = {}
    for seed, rows in records.items():
        try:
            games[seed] = read_game(rows)
        except (KeyError, ValueError) as error:
            raise ValueError(f"{path}: invalid duel {seed}: {error}") from error
    if len({(g.revision, g.opening.get("hz")) for g in games.values()}) != 1:
        raise ValueError(f"{path}: mixed runs")
    return games


def ratio(a, b):
    return f"{a / b:.3f}" if b else "n/a"


def summary(games, side):
    rows = [g.sides[side] for g in games.values()]
    totals = Counter()
    for row in rows:
        totals.update(row)
    contacts = [row["contactTick"] for row in rows if row["contactTick"] >= 0]
    ticks = sum(g.ticks for g in games.values())
    opening = next(iter(games.values())).opening
    hz = int(opening.get("hz", 20))
    winners = [g.winner for g in games.values()]
    # Pool event counts and exposure. An idle tick counts one unassigned group.
    return dict(side=side, wins=winners.count(SIDES[side]) if opening else "n/a",
                losses=winners.count(-SIDES[side]) if opening else "n/a",
                unresolved=winners.count(0) if opening else "n/a",
                early_ends=sum(g.ticks < int(g.opening["limit"]) for g in games.values()) if opening else "n/a",
                minutes=round(ticks / (60 * hz), 3), starts=f"{totals['starts']}/{totals['startsTotal']}",
                latency_s=ratio(totals["latencyTicks"], hz * totals["starts"]),
                idle_s_per_game=totals["idleTicks"] / (hz * len(rows)),
                idle_s_per_min=ratio(60 * totals["idleTicks"], ticks),
                contact_s=round(mean(contacts) / hz, 2) if contacts else "n/a",
                games_with_contact=len(contacts),
                exchange=ratio(totals["exchange"], totals["exchangeTotal"]),
                enemy_casualties=totals["exchange"], own_casualties=totals["exchangeTotal"],
                captures=totals["taken"], held30s=totals["held30s"], checkpoints=totals["checkpoints"],
                withdrawals_under_pressure=f"{totals['pressure']}/{totals['pressureTotal']}")


def compare(logs):
    baseline = None
    for path in logs:
        games = ledger(path)
        if baseline is None:
            baseline = games
        elif games.keys() != baseline.keys():
            raise ValueError(f"{path}: different seeds, refusing unpaired comparison")
        for seed, g in games.items():
            if g.opening != baseline[seed].opening:
                raise ValueError(f"{path}: different opening for seed {seed}, refusing unpaired comparison")
        for seed, g in games.items():
            setup = " ".join(f"{k}={v}" for k, v in g.opening.items()) or "opening=unknown"
            print(path.name, f"resourceSeed={seed} {setup} revision={g.revision} ticks={g.ticks}",
                  f"winner={g.winner if g.opening else 'n/a'} ending={g.ending} hash={g.state_hash}")
        if games is not baseline:
            same = sum(g.state_hash == baseline[seed].state_hash for seed, g in games.items())
            print(path.name, f"matching_hashes={same}/{len(games)}")
        for side in SIDES:
            print(path.name, " ".join(f"{k}={v}" for k, v in summary(games, side).items()))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", nargs="+", type=Path)
    try:
        compare(parser.parse_args().logs)
    except (ValueError, OSError) as error:
        parser.error(str(error))
