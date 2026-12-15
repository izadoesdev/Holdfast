"""Offline checks for the direct Jev duel runner. No credentials or API calls."""
import json
import unittest
from unittest.mock import patch

import jev


class JevTests(unittest.TestCase):
    def test_lull_alternatives_respect_ownership_and_previous_choice(self):
        flags = " | 1 Ferry ours scoring | 2 Mill neutral idle | 3 Ridge theirs scoring | 4 Lake neutral idle"
        previous = {"board": "t=180 us=10 them=0 goal=2400" + flags,
                    "sameFlagsAtReviewsForSeconds": 60, "applied": "flag2"}
        def choices(t):
            _, q = jev.town_prompt(f"t={t} us=70 them=60 goal=2400" + flags, 10, previous)
            return set(q["priority"]["criteria"])
        self.assertEqual(choices(240), {"flag3", "flag4"})
        self.assertIn("default", choices(360))
        previous["sameFlagsAtReviewsForSeconds"] = 0
        self.assertIn("default", choices(240))

    def test_matching_flag_snapshots_do_not_imply_continuous_quiet(self):
        previous = {"board": "t=180 us=10 them=0 goal=2400 | 1 Ferry ours scoring",
                    "sameFlagsAtReviewsForSeconds": 60, "applied": "default"}
        def observe(time, status):
            return jev.town_prompt(f"t={time} us=30 them=0 goal=2400 | 1 Ferry ours {status}",
                                   9, previous)[0]
        early = observe(240, "scoring")
        self.assertEqual(early["sameFlagsAtReviewsForSeconds"], 120)
        self.assertEqual(early["quietSecondsAtLeast"], 60)
        self.assertEqual(observe(360, "scoring")["quietSecondsAtLeast"], 0)
        self.assertEqual(observe(240, "idle")["sameFlagsAtReviewsForSeconds"], 0)

    def test_event_review_tracks_public_changes_even_after_abstaining(self):
        previous = {"board": "t=0 us=0 them=0 goal=100 | 1 Ferry neutral idle | 2 Mill ours scoring",
                    "applied": "default"}
        board = "t=73 us=73 them=0 goal=100 | 1 Ferry theirs idle | 2 Mill ours scoring"
        state, _ = jev.town_prompt(board, 7, previous)
        self.assertEqual(state["changedFlags"], ["1 Ferry theirs idle"])
        self.assertEqual(state["scoreTrend"]["elapsedSeconds"], 73)
        record = dict(previous, board=board, version=7, priority={"choice": "flag1"})
        self.assertTrue(jev.pick(record).startswith("reactive 0 "))
        record["applied"] = "flag1"
        self.assertTrue(jev.pick(record).startswith("reactive until-change 1 "))
        record["version"] = 8
        self.assertTrue(jev.pick(record).startswith("lull until-change 1 "))
        record.update(board="t=0 deadline=900 | 1 Scheduling: queue", applied="study1",
                      priority={"choice": "study1"})
        self.assertEqual(jev.pick(record).split()[0], "1")

    def test_only_applied_flag_preferences_can_expire(self):
        record = {"board": "t=0 us=0 them=0 goal=2400 | 1 Ferry neutral idle",
                  "priority": {"choice": "flag1"}, "applied": "flag1", "version": 5}
        fixed = jev.pick(record)
        record["version"] = 6
        self.assertEqual(jev.pick(record), "until-change " + fixed)
        record["applied"] = "default"
        self.assertEqual(jev.pick(record).split()[0], "0")
        record.update(board="t=0 deadline=900 | 1 Scheduling: queue", applied="study1",
                      priority={"choice": "study1"})
        self.assertEqual(jev.pick(record).split()[0], "1")

    def test_score_changes_use_public_scores_and_only_scoring_flags(self):
        previous = {"board": "t=0 us=0 them=0 goal=100 | 1 Ferry neutral idle", "applied": "default"}
        board = ("t=30 us=15 them=9 goal=100 | 1 Ferry ours idle | 2 Mill theirs contested"
                 " | 3 Station ours scoring | 4 Ridge ours scoring | 5 Lake neutral idle")
        state, questions = jev.town_prompt(board, 5, previous)
        trend = state["scoreTrend"]
        self.assertEqual(trend["us"]["pointsPerSecond"], 2)
        self.assertEqual(trend["us"]["secondsToGoalAtCurrentRate"], 43)
        self.assertIsNone(trend["them"]["secondsToGoalAtCurrentRate"])
        self.assertEqual((trend["elapsedSeconds"], trend["leadChange"]), (30, 6))
        original, old = jev.town_prompt(board, 3, previous)
        self.assertNotIn("scoreTrend", original)
        self.assertEqual(old["priority"]["criteria"], questions["priority"]["criteria"])

    def test_change_in_lead_is_relative_to_last_observation(self):
        previous = {"board": "t=180 us=90 them=40 goal=200 | 1 Mill ours scoring", "applied": "flag1"}
        trend = jev.score_trend("t=360 us=100 them=130 goal=200", ["1 Mill theirs scoring"], previous)
        self.assertEqual(trend["lead"], -30)
        self.assertEqual(trend["leadChange"], -80)

    def test_deadline_keeps_original_study_numbers_and_unlimited_games(self):
        labels = (" | 1 Scheduling: queue complete | 2 Dispatch: faster cost=3 time=180s"
                  " | 3 Bulk freight: supplies cost=4 time=179s | 4 Reserves: slots cost=7 time=360s")

        def choices(deadline, version):
            _, questions = jev.economy_prompt(f"t=720 deadline={deadline}" + labels, None, version)
            return set(questions["priority"]["criteria"])

        self.assertEqual(choices(900, 4), {"default", "study3"})
        self.assertEqual(choices(0, 4), {"default", "study2", "study3", "study4"})
        self.assertEqual(choices(900, 3), choices(0, 4))

    def test_exhausted_options_skip_the_network_and_release_the_preference(self):
        board = "t=720 deadline=900 | 1 Dispatch: faster complete | 2 Reserves: slots cost=4 time=200s"
        record = jev.choose(board, None, 4, None, None)
        self.assertEqual(jev.pick(record).split()[0], "0")
        self.assertIn("skipped", record)
        self.assertNotIn("latencyMs", record)

    def test_majority_and_invalid_scores(self):
        # The selected option alone cannot establish a majority.
        board = "t=0 us=0 them=0 goal=2400 | 1 Ferry neutral idle"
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
