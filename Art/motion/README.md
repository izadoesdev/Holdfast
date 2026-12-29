# Soldier motion

`Assets/Resources/Field/Takes.bytes` holds every move of the soldiers' bodies:
627 takes, 48 minutes, 30 frames a second. `Takes.cs` reads it,
`SoldierMotion.cs` picks and joins the takes and sets the boots down,
`SoldierHands.cs` does trunk, eyes, weapon and hands.

## Where the motion comes from

The takes are generated, not captured: a text prompt and a path on the ground
go into NVIDIA's Kimodo, a model trained on motion capture. Its card says it is
ready for commercial use and names games among the uses; its licence says NVIDIA
claims no ownership of what comes out. It ran on the CPU. The stances to aim,
kneel and turn on the spot in, and the ways between standing, kneeling and
lying, begin and end with poses set by hand, where boots, knees, hips and rifle
belong; the model only finds the way from one to the next.
The ways over a wall, into a truck or a carrier, on its bench and out again, up and down stairs, down a fast rope, round on his stomach,
dragging a wounded man, and all work with spade, mallet, wrench, steel bar, sandbag, launcher round and bare hands, are set by
hand from start to end.

| Part | Exact version | Licence |
| --- | --- | --- |
| Weights | `nvidia/Kimodo-SOMA-RP-v1.2@0e3c89024d896064b6851201373f7834784a386b` | [NVIDIA Open Model License](licences/NVIDIA-Open-Model-License.txt), [Trustworthy AI terms](licences/NVIDIA-Trustworthy-AI-Terms.txt) |
| Data behind the weights | the proprietary Bones Rigplay dataset, not published and not in this repository | the model card states its licence terms were kept |
| Code | `nv-tlabs/kimodo@e1c219c99b4b94ba48be1fb6a1cbc64ecee4c954` | [Apache 2.0](licences/Kimodo-code-Apache-2.0.txt) |
| Sentence encoder | `LocalAI-io/Llama-3-Kimodo-GGML@f583f3ee2b093f6d9ec524463b4152622abf11a6`, Q8_0, made from `meta-llama/Meta-Llama-3-8B-Instruct@8afb486c1db24fe5011ec46dfbe5b5dccdb575c2` and McGill's LLM2Vec adapters (MIT) | [Meta Llama 3 Community License](licences/Meta-Llama-3-Community-License.txt). Built with Meta Llama 3 |
| What comes out | the takes in `Takes.bytes` | ours |

Steps, lean and joint speeds were compared with real people from the
[ACCAD](https://accad.osu.edu/research/motion-lab/mocap-system-and-data) (CC BY 3.0),
[100STYLE](https://www.ianxmason.com/100style/) (CC BY 4.0) and
[CMU](http://mocap.cs.cmu.edu) (free for any use, NSF EIA-0196217) collections.
None of their motion is in the game.

No free capture of a rifle reload, a launcher or a loaded man running faster
than 3.8 m/s was found, so those moves are generated too, or made in code
(reload, recoil, weapon carriage, the low stance behind a wall).

## Rebuilding

`generate.py` makes raw takes from `prompts.json`, `convert.py` puts them on
the game's skeleton with boots that stand still, and `bake.py` mends what
generated men do wrong, decides what each take may be used for and writes the
file. Later lists in `prompts.json` replace earlier takes of the same kind. The
two `drag` prompts and three of the last list (`rest_kneeldown`, `rest_kneelup`,
`rest_kneelsit`) are not used; they stay, because a take's seed comes from the batch
it was made in.
`author.py` sets the poses the stances begin and end with. `crossing.py` sets
the ways over a wall and keeps his legs their length, out of the wall and out of
each other. `work.py` starts from the tool: it sets the way of the blade, the
mallet's face or the jaw, puts both hands on the shaft and finds the body that
keeps them there, with boots that stand still and its weight over them. A man
who drags another is set there too: his fists close on the straps, his legs lift,
and he hangs back against the pull (430 N back and 230 N down on his fists, set
by eye: no published figure was found). A take of any of these kinds is checked
there, before it is baked.
First aid lying down (`mending_low`) is set there too, not generated and not
recorded from anyone: both elbows on the ground, the hands together on the wound.
The man he looks after is rolled over on to his side, towards him (`aside`, one still
pose): legs and lower arm loose on the ground, the pack behind him instead of under
him. The game blends the roll and brings him up from there with the second half of
`over`.
Down a rope he does what US Army TC 21-24, paragraphs 5-16 and 5-28, asks for: hands
at head height, the rope between the arches of his boots, round it by half a turn
as he leaves the door, brakes near the ground, boots apart and knees bent to land.
The game says how fast he goes down (`Laws.RopeProgress`). How deep he goes into
his knees as he lands, 0.33 m from 2.1 m/s, is set by eye.
Round on his stomach he comes in sweeps of 20 degrees: his trunk swings on both
elbows, then he sets one elbow and one leg after the other. The game says how many
and how fast (`Posture.Pivot`); the take only has to fit one sweep, and the last one
is made shorter. Beyond that he takes the ways over a knee.
A man who lies still on his front lies on the inner edges of his boots, toes out and more than
half a metre apart (`resting` in `bake.py`). Only such frames may hold him down there, and no boot
counts as standing in them.
A man hit while kneeling or standing falls back, to his left or to his right, whichever way the blow
sends him. These falls run from a kneel or a stance to the way a man lies at the end of an earlier
fall (`topple` in `author.py`). How long they take is not the model's choice: `toppled` in `bake.py`
gives them 0.715 s from losing balance to the ground, less by the root of the height for a man who is
already low. That figure (Hsiao and Robinovitch 1998, Choi et al. 2015) comes from a review of
protective arm reactions; the papers themselves were not read.
At rest nobody is in a hurry. `bake.py` stretches the drops to a knee and the rises of the
fight until hips and chest stay slow, and bows him over a hand on his front knee (1.4 to 2.5
seconds instead of half a second; bow and hand are set by eye). Sitting down from a knee
is getting up, played backwards.
Stairs are set on the flight every house has (`StepRun`: eleven treads, 25.5 cm deep and
25.4 cm high): one tread a step, going up the whole boot on it, going down the toes over
its edge. The game says how far up he is and the take is shown at that place, so his
boots meet the boards at any speed. Lean and the bend of his knees are set by eye.

```sh
export WORK=/data/motion   # holds kimodo/, weights/, text/ and encode_many
python generate.py raw1 --list 0 --encode && python generate.py raw1 --list 0
for k in 1 2 3 4 5; do python generate.py raw2 --list $k --encode; python generate.py raw2 --list $k; done
for k in 1 2; do python convert.py clips$k "raw$k/*.npz"; done
new="knee_prone prone_knee stand_prone prone_stand aim_about kneel_about"
python author.py stances keys3 aim kneel_aim kneel_watch kneel_down kneel_up aim_turn kneel_turn run_kneel kneel_run
python author.py stances keys5 $new   # the lying ones start from clips2
for k in 3 5; do python generate.py raw$k --jobs keys$k/jobs.json --encode; python generate.py raw$k --jobs keys$k/jobs.json; python convert.py clips$k "raw$k/*.npz"; done
python crossing.py clips clips4
python work.py clips clips6
python generate.py raw7 --list 6 --encode; python generate.py raw7 --list 6; python convert.py clips7 "raw7/rest_standup*.npz"
python author.py stances keys8 shot_sink shot_tipr shot_tipl shot_right shot_left   # they end as men lie in clips2
python generate.py raw8 --jobs keys8/jobs.json --encode; python generate.py raw8 --jobs keys8/jobs.json; python convert.py clips8 "raw8/*.npz"
python bake.py ../../Assets/Resources/Field/Takes.bytes clips8 clips6 clips5 clips4 clips1 clips2 clips3 clips7
```

Generating takes hours on 16 cores; converting and baking take seconds and
give the shipped file byte for byte from the same raw takes. Mend a fault in a
move in `bake.py`, where every use of the take gets it, not in the game code.
