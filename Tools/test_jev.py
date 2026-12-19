"""Offline checks for Jev and the Duel comparison. No credentials or API calls."""
from contextlib import redirect_stderr, redirect_stdout
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

if __package__:
    from . import duel, jev
else:
    import duel
    import jev


class JevTests(unittest.TestCase):
    def test_starting_supplies_for_matches_and_replays(self):
        args = ["stock", "trial"]
        self.assertEqual(jev.parse_args(args).supplies, 100)
        with redirect_stderr(StringIO()), self.assertRaises(SystemExit) as error:
            jev.parse_args([*args, "--supplies", "750"])
        self.assertEqual(error.exception.code, 2)
        for mode in ("stock", "live", "replay"):
            for amount in (500, 1000):
                with self.subTest(mode=mode, amount=amount):
                    selected = jev.parse_args([mode, "trial", "--supplies", str(amount)])
                    self.assertEqual(selected.supplies, amount)

    def test_map_selection_for_singles_and_suites(self):
        for mode, flags in (("stock", []), ("live", ["--sweep"]), ("replay", ["--maps"]), ("stock", ["--batch"])):
            args = [mode, "trial", *flags]
            with self.subTest(mode=mode, flags=flags):
                self.assertEqual(jev.parse_args(args).map, "RedSalt")
                for name in ("RedSalt", "Foundry"):
                    self.assertEqual(jev.parse_args([*args, "--map", name]).map, name)
        for invalid in ("Unknown", "Alder"):
            with self.subTest(invalid=invalid), redirect_stderr(StringIO()), self.assertRaises(SystemExit) as error:
                jev.parse_args(["stock", "trial", "--map", invalid])
            self.assertEqual(error.exception.code, 2)

    def test_lull_alternatives_respect_ownership_and_previous_choice(self):
        flags = " | 1 West Wells ours scoring | 2 Quarry neutral idle | 3 Salt Market theirs scoring | 4 Kilns neutral idle"
        previous = {"board": "t=180 us=10 them=0 goal=2400" + flags,
                    "sameFlagsAtReviewsForSeconds": 60, "applied": "flag2"}
        def choices(t):
            _, q = jev.town_prompt(f"t={t} us=70 them=60 goal=2400 usRate=1 themRate=1 "
                                   "forecast=us forecastSeconds=2330" + flags, 10, previous)
            return set(q["priority"]["criteria"])
        self.assertEqual(choices(240), {"flag3", "flag4"})
        self.assertIn("default", choices(360))
        previous["sameFlagsAtReviewsForSeconds"] = 0
        self.assertIn("default", choices(240))

    def test_matching_flag_snapshots_do_not_imply_continuous_quiet(self):
        previous = {"board": "t=180 us=10 them=0 goal=2400 | 1 West Wells ours scoring",
                    "sameFlagsAtReviewsForSeconds": 60, "applied": "default"}
        def observe(time, status):
            pace = "usRate=1 forecast=us forecastSeconds=2370" if status == "scoring" else (
                "usRate=0 forecast=none forecastSeconds=0")
            return jev.town_prompt(f"t={time} us=30 them=0 goal=2400 themRate=0 {pace} | 1 West Wells ours {status}",
                                   9, previous)[0]
        early = observe(240, "scoring")
        self.assertEqual(early["sameFlagsAtReviewsForSeconds"], 120)
        self.assertEqual(early["quietSecondsAtLeast"], 60)
        self.assertEqual(observe(360, "scoring")["quietSecondsAtLeast"], 0)
        self.assertEqual(observe(240, "idle")["sameFlagsAtReviewsForSeconds"], 0)

    def test_event_review_tracks_public_changes_even_after_abstaining(self):
        previous = {"board": "t=0 us=0 them=0 goal=100 | 1 West Wells neutral idle | 2 Quarry ours scoring",
                    "applied": "default"}
        board = ("t=73 us=73 them=0 goal=100 usRate=1 themRate=0 forecast=us forecastSeconds=27"
                 " | 1 West Wells theirs idle | 2 Quarry ours scoring")
        state, _ = jev.town_prompt(board, 7, previous)
        self.assertEqual(state["changedFlags"], ["1 West Wells theirs idle"])
        self.assertEqual(state["scoreTrend"]["elapsedSeconds"], 73)
        record = dict(previous, board=board, version=7, priority={"choice": "flag1"})
        self.assertTrue(jev.pick(record).startswith("reactive 0 "))
        record["applied"] = "flag1"
        self.assertTrue(jev.pick(record).startswith("reactive until-change 1 "))
        record["version"] = 8
        self.assertTrue(jev.pick(record).startswith("lull until-change 1 "))

    def test_only_applied_flag_preferences_can_expire(self):
        record = {"board": "t=0 us=0 them=0 goal=2400 | 1 West Wells neutral idle",
                  "priority": {"choice": "flag1"}, "applied": "flag1", "version": 5}
        fixed = jev.pick(record)
        record["version"] = 6
        self.assertEqual(jev.pick(record), "until-change " + fixed)
        record["applied"] = "default"
        self.assertEqual(jev.pick(record).split()[0], "0")

    def test_score_changes_use_the_public_forecast_after_a_flag_expires(self):
        previous = {"board": "t=0 us=0 them=0 goal=100 | 1 West Wells neutral idle", "applied": "default"}
        # Two pay next second but one then expires. Extrapolating both gives 43s.
        board = ("t=90 us=15 them=9 goal=100 usRate=2 themRate=0 forecast=us forecastSeconds=84"
                 " | 1 West Wells ours idle | 2 Quarry theirs contested"
                 " | 3 Salt Market ours scoring | 4 Kilns ours scoring | 5 East Gate neutral idle")
        state, questions = jev.town_prompt(board, 5, previous)
        trend = state["scoreTrend"]
        self.assertEqual(trend["us"]["pointsPerSecond"], 2)
        self.assertEqual((trend["forecast"], trend["forecastSeconds"]), ("us", 84))
        self.assertEqual((trend["elapsedSeconds"], trend["leadChange"]), (90, 6))
        original, old = jev.town_prompt(board, 3, previous)
        self.assertNotIn("scoreTrend", original)
        self.assertEqual(old["priority"]["criteria"], questions["priority"]["criteria"])

    def test_change_in_lead_is_relative_to_last_observation(self):
        previous = {"board": "t=180 us=90 them=40 goal=200 | 1 West Wells ours scoring", "applied": "flag1"}
        trend = jev.score_trend("t=360 us=100 them=130 goal=200 usRate=0 themRate=1 "
                                "forecast=them forecastSeconds=70", previous)
        self.assertEqual(trend["lead"], -30)
        self.assertEqual(trend["leadChange"], -80)

    def test_overtime_needs_a_lead_even_after_both_pass_the_target(self):
        score = "t=1300 us=2402 them=2402 goal=2400 usRate=1 themRate=1"
        tied = jev.score_trend(score + " forecast=tie forecastSeconds=1", None)
        self.assertEqual((tied["us"]["pointsNeeded"], tied["them"]["pointsNeeded"]), (0, 0))
        self.assertEqual(tied["forecast"], "tie")
        # Identical scores and income, but an expiring flag breaks this tie.
        expiry = jev.score_trend(score + " forecast=them forecastSeconds=2", None)
        self.assertEqual((expiry["forecast"], expiry["forecastSeconds"]), ("them", 2))

    def test_majority_and_invalid_scores(self):
        # The selected option alone cannot establish a majority.
        board = "t=0 us=0 them=0 goal=2400 | 1 West Wells neutral idle"
        answer = {"choice": "flag1", "probabilities": {"default": .5, "flag1": .5}}
        reply = {"model": "jev-1.14.0", "answers": {"priority": answer},
                 "usage": {"input_tokens": 10, "output_tokens": 20}}
        with patch.object(jev, "evaluate", return_value=(reply, 130, 0)):
            self.assertEqual(jev.choose(board, None, 3, None, None)["applied"], "default")
            answer["probabilities"] = {"default": .49, "flag1": .51}
            self.assertEqual(jev.choose(board, None, 3, None, None)["applied"], "flag1")
            for invalid in ({"flag1": 1}, {"flag1": 1, "default": 1},
                            {"default": float("nan"), "flag1": .51}):
                answer["probabilities"] = invalid
                with self.assertRaises(ValueError):
                    jev.choose(board, None, 3, None, None)

    def test_retry_then_recover_and_refuse_redirect(self):
        class Response:
            def __init__(self, status):
                self.status = status

            def read(self):
                return json.dumps({"model": "jev-1.14.0"}).encode()

        with patch("http.client.HTTPSConnection") as client, patch("time.sleep"):
            connection = client.return_value
            connection.getresponse.side_effect = [Response(503), Response(200), Response(302)]
            result, _, retries = jev.evaluate(connection, "", {}, {})
            self.assertEqual((result["model"], retries), ("jev-1.14.0", 1))
            with self.assertRaisesRegex(RuntimeError, "HTTP 302"):
                jev.evaluate(connection, "", {}, {})
            self.assertEqual(connection.request.call_count, 3)


class DuelTests(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.log = Path(folder.name) / "duel.log"
        self.other = self.log.with_name("other.log")
        lines = []
        # One early loss, two wins at the limit, three unresolved games.
        for seed, ticks, winner, ending in (
                (17, 1200, -1, "BasesLost"), (43, 24000, 1, "BasesTaken"), (89, 24000, 1, "BasesTaken"),
                (137, 24000, 0, "None"), (317, 24000, 0, "None"), (911, 24000, 0, "None")):
            lines.append(f"DUEL {seed} game runner=Duel revision=first rivalSeed=0 map=RedSalt mode=Conquest "
                         "difficulty=Veteran faction=Union target=4500 deadline=0 hz=20 limit=24000 "
                         f"supplies=101 staff=3 rivalSupplies=101 rivalStaff=3 ticks={ticks} "
                         f"winner={winner} ending={ending} hash={seed:016X}")
            for side, idle in (("west", ticks if seed == 17 else 0), ("east", ticks // 10)):
                lines.append(f"DUEL {seed} {side} starts=1/2 latencyTicks=60 idleTicks={idle} "
                             f"contactTick={-1 if seed == 17 else 400} exchange=1/1 taken=0 held30s=0 "
                             "checkpoints=1 pressure=0/0")
        self.text = "\n".join(lines)
        self.log.write_text(self.text)

    def test_timestamped_games_keep_both_outcomes_and_pool_time_played(self):
        stamp = "2026-12-16T00:00:00.000Z|0x1ef041e80|"
        self.other.write_text("\n".join(stamp + line for line in self.text.splitlines()))
        games = duel.ledger(self.other)
        self.assertEqual(games, duel.ledger(self.log))
        west, east = (duel.summary(games, side) for side in ("west", "east"))
        self.assertEqual((west["wins"], east["wins"], east["unresolved"]), (2, 1, 3))
        self.assertEqual((west["minutes"], west["early_ends"], east["idle_s_per_min"]), (101, 1, "6.000"))
        self.assertEqual(west["idle_s_per_min"], "0.594")  # 60 group-seconds over 101 minutes
        self.assertEqual((west["contact_s"], east["games_with_contact"]), (20, 5))
        self.assertEqual((games[17].ending, games[17].state_hash), ("BasesLost", "0000000000000011"))

    def test_archive_has_duration_but_no_inferred_outcome(self):
        lines = []
        for line in self.text.splitlines():
            if " game " in line:
                info = dict(part.split("=") for part in line.split()[3:])
            else:
                if " east " in line:
                    line += f" ticks={info['ticks']} hash={info['hash']}"
                lines.append(line)
        self.other.write_text("\n".join(lines))
        games = duel.ledger(self.other)
        self.assertEqual(duel.summary(games, "west")["wins"], "n/a")
        self.assertEqual(duel.summary(games, "east")["minutes"], 101)
        with redirect_stdout(StringIO()), self.assertRaisesRegex(ValueError, "opening"):
            duel.compare([self.log, self.other])

    def test_missing_duplicate_or_corrupt_measurements_never_become_zero(self):
        for old, new in (("idleTicks=120 ", ""), ("held30s=0", "held30s=0 held30s=2"),
                         ("starts=1/2", "starts=1"), ("winner=-1", "winner=0"), ("ticks=1200", "ticks=0"),
                         ("hash=0000000000000011", "hash=11"), ("DUEL 17 east", "DUEL 17 north"),
                         ("DUEL 17 east", "DUEL 17 west"), ("rivalSeed=0 ", ""), ("staff=3", "staff=?")):
            with self.subTest(old=old, new=new), self.assertRaises(ValueError):
                self.other.write_text(self.text.replace(old, new, 1))
                duel.ledger(self.other)
        self.other.write_text(self.text + "\nDUEL 17 north idleTicks=1")
        with self.assertRaises(ValueError):
            duel.ledger(self.other)

    def test_pairing_checks_inputs_and_allows_a_different_result(self):
        for old, new in (("DUEL 17 ", "DUEL 19 "), ("map=RedSalt", "map=Unknown"),
                         ("staff=3", "staff=4"), ("rivalSeed=0", "rivalSeed=1"),
                         ("limit=24000", "limit=25000")):
            self.other.write_text(self.text.replace(old, new, 3 if old.startswith("DUEL") else 1))
            with self.subTest(old=old), redirect_stdout(StringIO()), self.assertRaisesRegex(ValueError, "unpaired"):
                duel.compare([self.log, self.other])
        self.other.write_text(self.text.replace("revision=first", "revision=second")
                              .replace("hash=0000000000000011", "hash=0000000000000012"))
        with redirect_stdout(StringIO()) as output:
            duel.compare([self.log, self.other])
        self.assertIn("matching_hashes=5/6", output.getvalue())


if __name__ == "__main__":
    unittest.main()
