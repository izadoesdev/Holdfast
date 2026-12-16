"""Run a local duel against stock AI or direct TypeSafe Jev. Add --batch for all 48 starts.

python3 Tools/jev.py stock Logs/jev/control --map Alder
python3 Tools/jev.py live Logs/jev/trial --map Alder    # TYPESAFE_API_KEY
python3 Tools/jev.py replay Logs/jev/trial --map Alder  # offline
python3 Tools/jev.py live Logs/direct/jev --batch
python3 Tools/jev.py live Logs/direct/timed --timed --version 4
python3 Tools/jev.py live Logs/next/towns --sweep --version 5 --supplies 200
python3 Tools/jev.py stock Logs/next/new-starts --sweep --seed-offset 1000
python3 Tools/jev.py replay Logs/direct/jev --maps --battle Conquest
"""
import argparse
import http.client
import json
import math
import os
from pathlib import Path
import subprocess
import sys
import time

MODEL = "jev-latest"
HOST = "api.typesafe.ai"
CHECKS = {"stock": "JevStock", "live": "Jev", "replay": "JevReplay"}
RULES = ("Siltline Town Control is a five-flag points game. A lead at or above the goal wins. "
         "Ties play on. The forecast accounts for empty flags expiring. "
         "Each scoring flag earns its owner one point per second. Contested and idle flags "
         "earn zero. We play as 'us'. Pick one flag to favour for the next 180 game seconds "
         "or leave the normal game AI in control. A preference does not guarantee ownership.")
MOTIVES = {"gain": "Increase our points per second.",
           "keep": "Preserve our current points per second.",
           "slow": "Reduce the other player's points per second.",
           "wait": "Keep the default priorities until more is known."}


def effect(flag):
    if flag.endswith("contested"):
        return "Resume scoring a contested flag." if " ours " in flag else "Gain a contested flag."
    if flag.endswith("ours scoring"):
        return "Keep an existing point per second."
    if flag.endswith("theirs scoring"):
        return "Challenge an opposing point per second."
    return "Add a currently idle flag to our score."


def score_trend(score, previous):
    # The public HUD forecast includes the next payment, expiry and tiebreak.
    def read(board):
        return {k: v if k == "forecast" else int(v)
                for k, v in (item.split("=") for item in board.split(" | ", 1)[0].split())}

    now = read(score)
    trend = {"lead": now["us"] - now["them"],
             "forecast": now["forecast"], "forecastSeconds": now["forecastSeconds"]}
    for side in ("us", "them"):
        trend[side] = {"pointsPerSecond": now[side + "Rate"],
                       "pointsNeeded": max(0, now["goal"] - now[side])}
    if previous:
        before = read(previous["board"])
        trend["elapsedSeconds"] = now["t"] - before["t"]
        trend["leadChange"] = trend["lead"] - (before["us"] - before["them"])
    return trend


def town_prompt(board, version, previous):
    score, *flags = board.split(" | ")
    options = {"default": "Use the normal game AI with no preference."}
    for flag in flags:
        index, label = flag.split(" ", 1)
        options["flag" + index] = "Prefer " + label
    questions = {
        "priority": {"type": "choice", "instructions": "Which option best helps us win this game?",
                     "criteria": options},
        "goal": {"type": "choice", "instructions": "Which scoring goal is most important right now?",
                 "criteria": MOTIVES},
    }
    state = {"rules": RULES, "score": score, "flags": flags}
    if version >= 2:
        # One joint choice keeps the flag and its scoring objective consistent.
        del questions["goal"]
        for flag in flags:
            index, label = flag.split(" ", 1)
            options["flag" + index] = label + ". " + effect(flag)
        if previous:
            state["previousBoard"] = previous["board"]
            state["previousPick"] = previous["applied"]
    if version >= 5:
        state["scoreTrend"] = score_trend(score, previous)
        questions["priority"]["instructions"] = (
            "Choose the option most likely to improve our final score margin. Compare current scoring "
            "rates with the recent change in lead. An owned idle flag earns zero. If the standard "
            "plan is working and there is no clear benefit to a change, choose default.")
    if version >= 7:
        state["rules"] = RULES.replace("for the next 180 game seconds", "until its status changes")
        if previous:
            old = previous["board"].split(" | ")[1:]
            state["changedFlags"] = [f for f in flags if f not in old]
        questions["priority"]["instructions"] = (
            "Play a responsive, consistent rival. Reassess when ownership shifts. Notice flags that "
            "just stopped scoring or became contested. If the last preference made no progress over "
            "a full 180 seconds, try another plausible option. Preserve a working plan and avoid "
            "switching just for variety. Choose default when no flag needs attention.")
        if version >= 8:
            questions["priority"]["instructions"] = (
                "Play a believable rival. Early reviews signal at least a minute without ownership "
                "changes or contests. Look for a neglected or idle flag to bring back into play. "
                "If the previous pick is still stuck after a minute, try another plausible flag. "
                "Don't interrupt a contest already in progress. Keep default when the board is busy.")
        if version >= 9 and previous:
            elapsed = state["scoreTrend"]["elapsedSeconds"]
            # An early review guarantees 60 quiet seconds. Equal snapshots
            # alone cannot prove the board was quiet between observations.
            state["quietSecondsAtLeast"] = 60 if elapsed < 180 else 0
            state["sameFlagsAtReviewsForSeconds"] = (
                0 if state["changedFlags"] else previous.get("sameFlagsAtReviewsForSeconds", 0) + elapsed)
            if state["sameFlagsAtReviewsForSeconds"] >= 60 and elapsed < 180:
                questions["priority"]["instructions"] = (
                    "The flags have looked the same across reviews and the last minute was quiet. "
                    "Reconsider the previous choice, even with a comfortable lead. Choose a different "
                    "idle or opposing flag to bring into play if plausible. Avoid repeating a stalled "
                    "preference. Keep default if switching would disrupt an active contest.")
            if version == 10 and elapsed < 180 and state["sameFlagsAtReviewsForSeconds"] >= 120:
                # Limit a prolonged lull to a choice of public alternatives.
                # Split votes still leave the existing AI in control.
                alternatives = {f"flag{i}": options[f"flag{i}"] for i, f in enumerate(flags, 1)
                                if " ours " not in f and f"flag{i}" != previous["applied"]}
                if len(alternatives) >= 2:
                    questions["priority"]["criteria"] = alternatives
                    questions["priority"]["instructions"] = (
                        "The flags have stayed settled across multiple reviews. Which of these "
                        "other flags offers the most natural next change of focus?")
    return state, questions


def economy_prompt(board, previous, version):
    economy, *studies = board.split(" | ")
    options = {"default": "Keep the standard research plan."}
    clock = dict(part.split("=", 1) for part in economy.split())
    deadline = int(clock["deadline"])
    remaining = deadline - int(clock["t"])
    for study in studies:
        index, label = study.split(" ", 1)
        if label.endswith(" complete"):
            continue
        if version >= 4 and deadline and int(label.rsplit("time=", 1)[1].removesuffix("s")) >= remaining:
            continue
        options["study" + index] = label
    rules = ("Choose a research priority in Siltline for the next 180 game seconds. "
             "Use only the displayed budget, capacity, queue and time left. Deadline zero means "
             "unlimited time. Research unlocks prerequisites in order when affordable. "
             "Choose default if no available change is worth the opportunity cost.")
    state = {"rules": rules, "economy": economy, "studies": studies}
    if previous:
        state.update(previousBoard=previous["board"], previousPick=previous["applied"])
    return state, {"priority": {"type": "choice", "instructions": "Which study best helps our game economy?",
                                "criteria": options}}


def evaluate(connection, key, state, questions):
    body = json.dumps({"model": MODEL, "state": state, "questions": questions})
    start = time.monotonic()
    for attempt in range(2):
        try:
            connection.request("POST", "/v1/systemone", body,
                               {"Authorization": "Bearer " + key, "Content-Type": "application/json"})
            response = connection.getresponse()
            data = response.read()
            if response.status == 200:
                return json.loads(data), round((time.monotonic() - start) * 1000), attempt
            if attempt or response.status not in (429, 502, 503, 504):
                raise RuntimeError(f"TypeSafe HTTP {response.status}")
        except (OSError, http.client.HTTPException):
            if attempt:
                raise RuntimeError("TypeSafe unavailable") from None
        connection.close()
        time.sleep(1)


def choose(board, key, version, previous, connection):
    town = " goal=" in board
    state, questions = town_prompt(board, version, previous) if town else economy_prompt(board, previous, version)
    if len(questions["priority"]["criteria"]) == 1:
        return {"board": board, "applied": "default", "skipped": "No eligible studies"}
    result, elapsed, retries = evaluate(connection, key, state, questions)
    if not result["model"].startswith("jev-"):
        raise ValueError("Unexpected TypeSafe model")
    record = {"provider": HOST, "model": result["model"], "version": version, "latencyMs": elapsed,
              "board": board, "retries": retries}
    if "sameFlagsAtReviewsForSeconds" in state:
        record["sameFlagsAtReviewsForSeconds"] = state["sameFlagsAtReviewsForSeconds"]
    for name, question in questions.items():
        answer = result["answers"][name]
        if answer["choice"] not in question["criteria"]:
            raise ValueError("Unknown option from Jev")
        probabilities = answer["probabilities"]
        if probabilities.keys() != question["criteria"].keys() or abs(sum(probabilities.values()) - 1) > .05:
            raise ValueError("Incomplete option scores from Jev")
        if not all(k in question["criteria"] and math.isfinite(v) and 0 <= v <= 1
                   for k, v in probabilities.items()):
            raise ValueError("Invalid option scores from Jev")
        record[name] = {"choice": answer["choice"], "probabilities": probabilities}
    record["usage"] = {k: int(result["usage"][k]) for k in ("input_tokens", "output_tokens")}
    choice = record["priority"]["choice"]
    # An option score isn't a win probability. Test abstaining when the model
    # assigns at least half its weight to other choices collectively.
    if version >= 3 and record["priority"]["probabilities"].get(choice, 0) <= .5:
        record["applied"] = "default"
    else:
        record["applied"] = choice
    return record


def pick(record):
    choice = record["applied"]
    if "skipped" in record:
        return "0 " + record["skipped"]
    index = 0 if choice == "default" else int(choice.removeprefix("flag").removeprefix("study"))
    if "goal" in record:
        goal = MOTIVES[record["goal"]["choice"]]
    elif choice != record["priority"]["choice"]:
        goal = "No majority. Keep standard priorities."
    elif choice.startswith("study"):
        goal = record["board"].split(" | ")[index].split(":")[0][2:]
    else:
        goal = effect(record["board"].split(" | ")[index]) if index else "Keep standard priorities."
    review = ""
    if " goal=" in record["board"]:
        if record["version"] >= 8:
            review = "lull "
        elif record["version"] == 7:
            review = "reactive "
    lifetime = "until-change " if record["version"] >= 6 and choice.startswith("flag") else ""
    return f"{review}{lifetime}{index} {goal}"


def listen(game, root, key, version, batch):
    connection = http.client.HTTPSConnection(HOST, timeout=25)
    finished = set()
    try:
        while game.poll() is None:
            folders = root.glob("*") if batch else [root]
            current = next((p for p in folders if p not in finished and (p / "0.state").exists()), None)
            if not current:
                time.sleep(.05)
                continue
            previous = None
            second = -1
            while game.poll() is None and not (current / "result.txt").exists():
                # Unity publishes exactly one observation and waits for its pick.
                state = next((p for p in current.glob("*.state") if int(p.stem) > second), None)
                if state is None:
                    time.sleep(.05)
                    continue
                second = int(state.stem)
                decision = "invalid"
                try:
                    previous = choose(state.read_text(), key, version, previous, connection)
                    (current / f"{second}.json").write_text(json.dumps(previous, indent=2))
                    decision = pick(previous)
                finally:
                    # An invalid choice aborts the trial. Never score an outage as a default.
                    temp = current / f"{second}.tmp"
                    temp.write_text(decision)
                    temp.replace(current / f"{second}.pick")
            finished.add(current)
    finally:
        connection.close()


def play(args):
    key = os.environ.pop("TYPESAFE_API_KEY", "").strip()
    os.environ.pop("AI_GATEWAY_API_KEY", None)
    if args.mode == "live" and not key:
        raise ValueError("Live matches require TYPESAFE_API_KEY")
    folder = args.folder.resolve()
    if args.mode != "replay" and folder.exists() and any(folder.iterdir()):
        raise ValueError("Use a new folder for each match")
    env = dict(os.environ, SILTLINE_JEV_VERSION=str(args.version),
               SILTLINE_JEV_DIR=str(folder), SILTLINE_JEV_MAP=args.map,
               SILTLINE_JEV_TARGET=str(args.target),
               SILTLINE_JEV_SUPPLIES=str(args.supplies), SILTLINE_JEV_SEED_OFFSET=str(args.seed_offset),
               SILTLINE_JEV_MODE=args.battle, SILTLINE_JEV_LEVEL=args.level, SILTLINE_JEV_BATCH=args.suite)
    command = [sys.executable, str(Path(__file__).with_name("siltline.py")), "check", CHECKS[args.mode]]
    with subprocess.Popen(command, env=env) as game:
        if args.mode == "live":
            listen(game, folder, key, args.version, args.suite != "0")
        return game.wait()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=CHECKS)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--map", choices=["Alder", "Frostmill", "DryHollow", "WhiteBasin"], default="Alder")
    parser.add_argument("--battle", choices=["TownControl", "Holdout", "Breakthrough", "Conquest"], default="TownControl")
    parser.add_argument("--level", choices=["Easy", "Regular", "Veteran"], default="Veteran")
    parser.add_argument("--supplies", type=int, choices=[100, 200, 300], default=100)
    parser.add_argument("--seed-offset", type=int, default=0, help="add to each map's rival commander seed for paired trials")
    parser.add_argument("--target", type=int, choices=[2400, 3600, 4500, 5400], default=2400,
                        help="Town Control score target (4500 for standard length)")
    batch = parser.add_mutually_exclusive_group()
    parser.set_defaults(suite="0")
    batch.add_argument("--maps", dest="suite", action="store_const", const="maps", help="selected mode and level on all maps")
    batch.add_argument("--sweep", dest="suite", action="store_const", const="sweep", help="selected mode on all maps and levels")
    batch.add_argument("--timed", dest="suite", action="store_const", const="timed", help="Holdout and Breakthrough on every map and difficulty")
    batch.add_argument("--batch", dest="suite", action="store_const", const="1", help="all maps, modes and difficulty levels")
    parser.add_argument("--version", type=int, choices=range(1, 11), default=3,
                        help="1 separate goal, 2 previous board, 3 majority, 4 deadline filter, "
                             "5 scoring trends, 6 expire picks, 7 review after events, 8 review during lulls, "
                             "9 reconsider repeated boards, 10 offer alternatives during prolonged lulls")
    sys.exit(play(parser.parse_args()))
