"""Summarise one or more Unity -check Duel logs, keeping the sides separate."""
import argparse
from collections import Counter
from pathlib import Path
from statistics import mean


def ledger(path):
    games = {}
    for line in path.read_text(errors="replace").splitlines():
        if not line.startswith("DUEL "):
            continue
        _, seed, side, *values = line.split()
        key = int(seed), side
        if key in games:
            raise ValueError(f"{path}: duplicate duel {key}")
        row = {}
        for item in values:
            name, value = item.split("=")
            if "/" in value:
                row[name], row[name + "Total"] = map(int, value.split("/"))
            elif name != "hash":
                row[name] = int(value)
        games[key] = row
    seeds = {seed for seed, _ in games}
    if len(seeds) != 6 or any((seed, side) not in games for seed in seeds for side in ("west", "east")):
        raise ValueError(f"{path}: expected six complete two-sided games")
    return games


def ratio(a, b):
    return f"{a / b:.3f}" if b else "n/a"


def summary(games, side):
    rows = [row for (_, team), row in games.items() if team == side]
    totals = Counter()
    for row in rows:
        totals.update(row)
    contacts = [row["contactTick"] for row in rows if row["contactTick"] >= 0]
    # Pool event counts, not per-game ratios. Preserve censored observations.
    return dict(side=side, starts=f"{totals['starts']}/{totals['startsTotal']}",
                latency_s=ratio(totals["latencyTicks"], 20 * totals["starts"]),
                idle_s_per_game=totals["idleTicks"] / (20 * len(rows)),
                contact_s=round(mean(contacts) / 20, 2) if contacts else "n/a",
                games_with_contact=len(contacts),
                exchange=ratio(totals["exchange"], totals["exchangeTotal"]),
                enemy_casualties=totals["exchange"], own_casualties=totals["exchangeTotal"],
                captures=totals["taken"], held30s=totals["held30s"], checkpoints=totals["checkpoints"],
                withdrawals_under_pressure=f"{totals['pressure']}/{totals['pressureTotal']}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("logs", nargs="+", type=Path)
    expected = None
    for log in parser.parse_args().logs:
        games = ledger(log)
        if expected is not None and games.keys() != expected:
            parser.error(f"{log}: different seeds; refusing unpaired comparison")
        expected = games.keys()
        for side in ("west", "east"):
            print(log.name, " ".join(f"{k}={v}" for k, v in summary(games, side).items()))
