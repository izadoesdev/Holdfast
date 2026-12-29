# Working on Holdfast

Several agent sessions work on this game at once. For a release, gather all implemented work from the active sessions, integrate it, and build and verify that combined revision before publishing unless the user explicitly limits the scope.

## Direction

Holdfast is a hyperrealistic warfare RTS. Keep scale, weight, motion, sight, sound and environmental reactions consistent across the game. Prefer effects that follow the visible action and its surroundings over canned spectacle. Preserve legibility at gameplay zoom.

**Fun comes first.** The owner, 27 December 2026: "focus on the game being hella fun, engaging, interactive, cinematic", and to hell with the win rates. Judge a change by what a player sees, hears and feels in a film or in play. Don't run win-rate tables, price fits or paired strength runs, and don't hold a piece back for them, unless the owner asks. Fix balance only where it spoils a battle for the player.

**Realistic, never weird.** Every effect, sound and movement is judged beside real footage: could this be the same battle? No beams, ribbons, glow or colours that no camera would record. A fight reads from far away by what really shows it (flash, dust, hits, smoke, sound), at true strength.

**Fewer rules, more freedom.** The owner, 27 December 2026: "let's do less rules, less restrictions, less arbitrary limits, more freedom".
- The player may do whatever the real thing could do. Ground, physics, money, people, time and the enemy are the brakes. A cap, a ring, a slot count, a fixed distance or a "not here" is not. Show what it costs or risks instead of refusing it.
- What a unit can solve itself it solves: out of range means go there, no truck means call one, not enough supplies yet means wait for them and start. Refuse only what can't be done at all, and say why.
- Units act like a trained crew with eyes, ears and a radio. Nobody stands idle while their side pays for it. They weigh what is to gain against the way and the danger, act, and come back. An order wins over their own idea, and Hold means stay exactly here; only the player gives it. An interrupted order goes on by itself, and whoever waits shows why.
- The same freedom for the player's and the computer's units.
- Fix by taking a condition away before adding one. A limit stays only when a law, the network, memory or a file format needs it, with that reason beside it in the code. Delete the others with their messages, exceptions and checks.

Keep the field in view. Prefer icons, portraits and visual indicators to always-visible explanations and separate buttons. Put names and shortcuts in hover help. Keep common actions on the selection. Show squad members directly, reuse visible information as controls and remove duplicate tabs or intermediate clicks. Keep inspection separate from issuing an order.

Numbers come from formulas, never from adjusting them by eye. Put real quantities with real units in (tonnes, metres, seconds, watts, lux) and let a law from published research give the result: ballistics, marching under load, sight, sound, soil, bleeding, reaction, prices, contrast and size on screen. One function per law, asked by everyone who needs the answer: the rules, the computer's judgement, the preview, the picture and the sound. Keep no second size, strength or loudness for the same thing. [docs/FORMULAS.md](docs/FORMULAS.md) lists every law with its source, its function, its scale and what it was checked against, and what is still set by eye with its owner. Play and legibility may set one scale for a whole family, never a single result. Explosions are the exception: they keep the game's own sizes, one per round, and need no research into explosives.

When you add a player ability, play it from both sides and see that the other side has an answer to it.

For size cleanup, prioritize content that ships in the player. Preserve useful source art and authoring files unless they are obsolete or unused. Report player savings separately from changes in checkout size.

## Models, ground and light

- Build every vehicle, weapon, soldier, building and ground surface to hold up close. Triangle counts, texture sizes and detail distances have no fixed caps. The gate is frame time, loading time and memory, measured in the real game during a full battle. If one model is too slow there, fix that model or its distance version. Never answer with a cap on everything. Never switch a feature, effect or detail off, or hold it out of a build, to save frame time. Keep it on and make it cheaper with the same picture.
- Give each rebuilt vehicle its own texture set.
- No team markings on models: no coloured bands, tape, panels or patches whose job is to show a side. Each country fields its own real equipment, with as little overlap between armies as possible, and that tells the sides apart. Insignia a country really wears is fine. Ownership shows on unit icons and the map.
- Take units from the [national roster](docs/ROSTER.md), which cites each real vehicle, its weapons and its size. A weapon drawn on a vehicle works in play: main gun, coaxial and roof machine guns, missiles and smoke launchers.
- Each of these has one owner thread, and nobody else edits its files while the owner is working ([docs/OWNERS.md](docs/OWNERS.md) names the files and today's jobs):
  - national rosters and weapon behaviour
  - vehicle and weapon models
  - the world with its ground, buildings and lighting, and everything the player builds: walls, wire, traps, nests, bunkers, their placement and previews
  - soldier models and the weapons they carry
  - soldier animation: skeleton, `InfantryMotion.cs`, `CasualtyMotion.cs` and figure posing
  - radio and battlefield sound
  - movement and pathfinding: `Routes.cs`, `Movement.cs`, `WheelSteer.cs`, `LocalTraffic.cs`, formations, travel, and how a vehicle's body moves in `FleetView.cs` and `TrackRun`
  - helicopters and the helipad: flight, ropes, what they carry, their models, what the computer does with them and what answers them from the ground
  - the computer commander, the network version number and integration, which stay with the lead

## One integrator

- Verify Union, Frontier and Free Towns (Rebels) together before packaging.
- The lead integrates on the branch that `python3 Tools/handin.py` names first. Keep Holdfast local until the user explicitly authorizes a public release. Every other session hands its work to the lead on that board.
- The shared checkout at the project folder belongs to the lead. It is what T3's Play and Build buttons use. Don't edit, commit, stash or reset there.
- Start each task in your own T3 worktree. Branch from the board's next version for dependent work.

Give each independent item its own top-level Holdfast thread and T3 worktree as soon as it is clear. Reuse its dedicated owner for follow-ups. Give independent experiments, including new art tools, their own thread through visual review. Keep account setup and API keys with the lead. Only the verification team runs Unity, combined builds, player scenarios, captures and performance checks in its dedicated worktree at `~/.t3/worktrees/Siltline/t3-play-player-qa-0ee3ac8712c0dd53`.

Use OpenAI Codex exclusively for Astra, including council seats. In T3 use `providerInstanceId: "codex"`, `model: "gpt-6.3-astra"`, `options: { reasoningEffort: "high" }` or `"medium"` by the effort rule below. Never route Astra via Grok Build or Cursor. If OpenAI is unavailable, report the blocker without switching providers. GPT-6.3 Astra owns design and implementation. Gemini 4 Neon orchestrates the ongoing gameplay and presentation threads through its Cursor route. It directs follow-ups, checks evidence and resolves ownership conflicts. Questions of priority and ownership go to it, merges go to the lead over the board. It doesn't write code, merge or run Unity. Codex handles integration, verification and standards reviews. Use Opus or Fable only on the user's explicit request.

Effort, for every model and every helper: `high` for hard rules, simulation, network and movement work, and for models, animation and shaders; `medium` for verification, reviews, measuring and any small task with a clear brief. Never `max`, `xhigh` or `ultra` unless the user asks for it by name. On four real bugs Opus on `max` took four times as long and cost four times as much as on `high`, and did no better.

Find the root cause before patching a symptom. Trace consumers back to the owning rule, asset generator or shared state. Keep one implementation of the rule, simplify its callers and check both the failure and the recovery.

Keep one top-level thread each for projectile obstruction, performance, blast effects, town defence, squad positions in buildings and stable window layouts, beside the three model and world threads above. Review a thread when it hands work over or asks, not on a timer. When the user asks to wrap up for release, finish only confirmed release blockers in parallel and send one combined revision to verification. Leave idle owners available for failed checks. Gemini may use as many subagents as needed, with one writer per surface and no duplicate tasks. Keep each category lead and its Astra subagents in persistent T3 threads. Have independent subagents implement a fix and challenge it with a competing approach. The lead traces the whole player action, compares both approaches against the same failure and recovery cases, resolves concrete objections and checks adjacent consumers. Keep changes small and send reviewed increments as they land. Record deferred work in the handoff.

Start iteration with source and diff review. Run a narrow functional check only when needed to unblock implementation. Skip routine suites, repeated compiles, individual player builds and test-only assignments. Implement performance fixes alongside the other changes. Defer performance checks, profiling, load tests, shader timing and benchmarks to combined verification. A piece is ready when it compiles and one small test shows its fault gone. The full rule list, balance, modes, strength and the Unity round run once, for the whole batch, and the lead starts them all at the same time.

Before signing off on a visual change, the owner must inspect the verification team's captures of the combined player at gameplay zoom and up close. Review motion in the recording, including transitions. Link the evidence in the handoff and repeat the visual review after fixes. Keep visual work open until that review happens.

Consolidate the evidence, rejected alternatives and outstanding risks in one final handoff per category. Flag blockers and ownership conflicts as soon as they appear.

The integrator checks both the Holdfast project and its parent workspace for stopped or waiting assignments, including child threads. Compare each handoff with current source. Resume useful unfinished work with one owner, or record the specific dependency and owner. Archive only completed assignments the user asked to close. Keep active, blocked and partially verified work open. Preserve worktrees, branches and evidence. Never count a stopped attempt as verification.

## Handing work over

The hand-in board lives in the shared git repository, so every worktree sees the same one. Read it instead of asking, and never relay by message what it shows.

1. Commit finished work on your branch with a message that says what changed for the player. Never leave it uncommitted. Fix your own unmerged commits with `--fixup`.
2. Run `python3 Tools/handin.py news`. It says whether the next version changed files you changed, and whether a hand-in of yours came back. Merge the next version when it did or when you hand in, not each time it moves.
3. Run `python3 Tools/handin.py ready <name> -m "<what was and wasn't tested, link to the evidence>"`. Keep one name per piece of work; handing in again under it replaces the old one. The tool refuses work that is uncommitted or conflicts with the next version.
4. The lead takes everything that is ready in one round: `python3 Tools/handin.py` shows whether it merges together, one check covers the round, and `return <name> -m "<reason>"` sends work back. Verification gets the combined revision. Share one player across scenarios. Rerun only failures and affected checks after fixes. A set closes when Verification is free for its next build, not at a clock time: what is ready goes in, the rest takes the build after it. The commit named to Verification doesn't move until it is built. No private player builds for single pieces.
5. Hand in small pieces as soon as they are clean. Don't schedule a later start or pause a branch for the clock; only work on the same file waits its turn. A cure for a real fault goes in when it is right and no worse. Small choices are yours: decide, say so in one line, go on.

## Messages between sessions

A message interrupts whoever receives it and stays in their context. Send one only when a particular session has to change something or decide something, and it can't be read from the board, the source or the evidence file.

- Say the file and line, what you need and what it blocks. Collect what you have for one session into one message.
- Send no message for a new head, a commit, a merge, progress, thanks or agreement. Don't reply unless you were asked something.
- If two sessions need more than one exchange about the same file, its owner decides and writes the answer into the source or its document.
- The user's words always go through at once, and so does anything that breaks the next version.

## Finishing

Every assignment names the result that ends it, and how that is checked. When it is reached, hand in and stop. New ideas go into the hand-in note for the lead to schedule, not into the running assignment. When two sessions build the same thing for comparison, the brief names the moment they are compared. After it one of them continues and takes over what was better in the other; the other stops.

## Final verification

Use `Tools/siltline.py`. It prints one summary line per command, exits non-zero on failure and logs to `Logs/siltline/`.
   - `python3 Tools/siltline.py compile`: compile only, in seconds.
   - `python3 Tools/siltline.py check [Load,Seed20967,...]`: the editor checks. With no names it runs all of them, including load measurements.
   - `python3 Tools/siltline.py build [--release] [--out <app>]`: a Mono check player by default; `--release` builds IL2CPP.
   - `python3 Tools/siltline.py scenario --app <app> camera zoom load`: headless player scenarios. `--help` lists them; run the ones that cover your area.

Before anything is joined, run `python3 Tools/user_gates.py <new> [t3/fun-first] --box <farm>`. It takes about a minute and fails when the user's complaints get worse: fidgeting, slow answers under fire, vehicles that sit in somebody's sights, units idle without a word.

## Performance measurements

Report tick and frame times, heap growth and stalls as advisory measurements. Compare like-for-like runs at full priority and investigate regressions. Check `~/Library/Caches/game.siltline.playguard/guard.log` for runs moved to background priority.

Keep correctness checks independent of machine speed. Fail on invalid state, lost orders, incomplete scenarios or missing measurements. A check asks the law what is possible, or compares paired runs from the same starts. It never keeps a number that once came out of a single battle. Keep recording slow frames and long waits even when the scenario succeeds.

## Shaders

New shaders, materials or keyword combinations compile on first use and can stall the frame. At final verification the QA owner re-traces the warmup in a windowed development build.
`-siltline-hitch -hitch-trace <file> -hitch-merge Assets/StreamingAssets/Field.graphicsstate`

## The player uses this Mac

- When the user says they are playing and asks to pause, stop active and queued verification, including builds, tests and packaging. Leave the game alone. Do not resume automatically when window focus changes. Wait for the user to lift the pause.
- Otherwise, never run Unity, a build or a player while a Holdfast or Siltline window is the frontmost app. `Tools/siltline.py stage` waits for that. It also starts a guard that moves Unity work to background priority whenever the game is in front.
- Keep all checks silent, including windowed benchmarks, editor tests, radio and film captures. Use the test player’s own output mute and leave system volume, normal play and saved preferences alone. Only recorded files may contain sound.
- Headless runs use `-batchmode` and their own `-logFile`, under `nice -n 12`.
- When the user asks to start Holdfast here, use `python3 Tools/siltline.py play` to open the native Mac app. Bring an existing game forward if it is already running. Open the Web build only when explicitly requested.
- Unrequested game windows take focus. Run checks with `-batchmode` while the user is at the Mac. Windowed scenarios (`bench`, `hitch`) wait in `siltline.py` until there has been no input for 5 minutes.
- Never touch `~/Library/Logs/Holdfast`, `~/Library/Logs/Siltline`, the game's window prefs (`game.siltline.vale`), or a Holdfast or Siltline process you did not start.
