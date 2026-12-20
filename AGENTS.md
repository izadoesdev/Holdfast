# Working on Holdfast

Several agent sessions work on this game at once. For a release, gather all implemented work from the active sessions, integrate it, and build and verify that combined revision before publishing unless the user explicitly limits the scope.

## Direction

Holdfast is a hyperrealistic warfare RTS. Keep scale, weight, motion, sight, sound and environmental reactions consistent across the game. Prefer effects that follow the visible action and its surroundings over canned spectacle. Preserve legibility at gameplay zoom.

Keep the field in view. Prefer icons, portraits and visual indicators to always-visible explanations and separate buttons. Put names and shortcuts in hover help. Keep common actions on the selection. Show squad members directly, reuse visible information as controls and remove duplicate tabs or intermediate clicks. Keep inspection separate from issuing an order.

Before adding a player ability, place it in the existing progression and economy. Compare its cost with other choices, play through the opening from both sides, and check how it interacts with faction rosters, counterplay, visibility, destroyed units and the field controls.

For size cleanup, prioritize content that ships in the player. Preserve useful source art and authoring files unless they are obsolete or unused. Report player savings separately from changes in checkout size.

## One integrator

- Verify Union, Frontier and Free Towns (Rebels) together before packaging.
- The lead integrates on `integrate/playability-101`. Keep Holdfast local until the user explicitly authorizes a public release. Every other session hands its work to the lead.
- The shared checkout at `/Users/iza/.t3/scratch/2026-12-12-i-wanna-create-a-rts-ec8c30e2/Siltline` belongs to the lead. It is what T3's Play and Build buttons use. Don't edit, commit, stash or reset there.
- Start each task in your own T3 worktree. Use the lead's integration commit for dependent work.

Give each independent item its own top-level Holdfast thread and T3 worktree as soon as it is clear. Reuse its dedicated owner for follow-ups. Give independent experiments, including new art tools, their own thread through visual review. Keep account setup and API keys with the lead. Only the verification team runs Unity, combined builds, player scenarios, captures and performance checks in its dedicated worktree at `/Users/iza/.t3/worktrees/Siltline/t3-play-player-qa-0ee3ac8712c0dd53`.

Use OpenAI Codex exclusively for Astra, including council seats. In T3 use `providerInstanceId: "codex"`, `model: "gpt-6.3-astra"`, `options: { reasoningEffort: "ultra" }`. Never route Astra via Grok Build or Cursor. If OpenAI is unavailable, report the blocker without switching providers. GPT-6.3 Astra owns design and implementation. Gemini 4 Neon orchestrates the seven ongoing gameplay and presentation threads through its Cursor route. It directs follow-ups, checks evidence and resolves ownership conflicts. Codex handles integration, verification and standards reviews. Use Opus or Fable only on the user's explicit request.

Find the root cause before patching a symptom. Trace consumers back to the owning rule, asset generator or shared state. Keep one implementation of the rule, simplify its callers and check both the failure and the recovery.

Keep one top-level thread each for projectile obstruction, performance, blast effects, town defence, squad positions in buildings, model quality and stable window layouts. During development, review all seven every five minutes. When the user asks to wrap up for release, pause those rounds, finish only confirmed release blockers in parallel and send one combined revision to verification. Leave idle owners available for failed checks. Gemini may use as many subagents as needed, with one writer per surface and no duplicate tasks. Keep each category lead and its Astra subagents in persistent T3 threads. Have independent subagents implement a fix and challenge it with a competing approach. The lead traces the whole player action, compares both approaches against the same failure and recovery cases, resolves concrete objections and checks adjacent consumers. Keep changes small and send reviewed increments as they land. Record deferred work in the handoff.

Start iteration with source and diff review. Run a narrow functional check only when needed to unblock implementation. Skip routine suites, repeated compiles, individual player builds and test-only assignments. Implement performance fixes alongside the other changes. Defer performance checks, profiling, load tests, shader timing and benchmarks to combined verification.

Before signing off on a visual change, the owner must inspect the verification team's captures of the combined player at gameplay zoom and up close. Review motion in the recording, including transitions. Link the evidence in the handoff and repeat the visual review after fixes. Keep visual work open until that review happens.

Consolidate the evidence, rejected alternatives and outstanding risks in one final handoff per category. Flag blockers and ownership conflicts as soon as they appear.

The integrator checks both the Holdfast project and its parent workspace for stopped or waiting assignments, including child threads. Compare each handoff with current source. Resume useful unfinished work with one owner, or record the specific dependency and owner. Archive only completed assignments the user asked to close. Keep active, blocked and partially verified work open. Preserve worktrees, branches and evidence. Never count a stopped attempt as verification.

## Handing work over

1. Commit finished work on your branch with a message that says what changed for the player. Never leave it uncommitted.
2. Base fixes on the exact local integration commit assigned by the lead. Make `--fixup` commits on the dedicated branch.
3. State what was and wasn't tested. Use the delegated result when it reaches the lead automatically, otherwise use `t3_thread_send`.
4. The lead integrates the changes as they arrive and sends the combined revision to the sole verification team at the end. Share one player across scenarios. Rerun only failures and affected checks after fixes.

## Final verification

Use `Tools/siltline.py`. It prints one summary line per command, exits non-zero on failure and logs to `Logs/siltline/`.
   - `python3 Tools/siltline.py compile`: compile only, in seconds.
   - `python3 Tools/siltline.py check [Load,Seed20967,...]`: the editor checks. With no names it runs all of them, including load measurements.
   - `python3 Tools/siltline.py build [--release] [--out <app>]`: a Mono check player by default; `--release` builds IL2CPP.
   - `python3 Tools/siltline.py scenario --app <app> camera zoom load`: headless player scenarios. `--help` lists them; run the ones that cover your area.

## Performance measurements

Report tick and frame times, heap growth and stalls as advisory measurements. Compare like-for-like runs at full priority and investigate regressions. Check `~/Library/Caches/game.siltline.playguard/guard.log` for runs moved to background priority.

Keep correctness checks independent of machine speed. Fail on invalid state, lost orders, incomplete scenarios or missing measurements. Keep recording slow frames and long waits even when the scenario succeeds.

## Shaders

New shaders, materials or keyword combinations compile on first use and can stall the frame. At final verification the QA owner re-traces the warmup in a windowed development build.
`-siltline-hitch -hitch-trace <file> -hitch-merge Assets/StreamingAssets/Field.graphicsstate`

## The player uses this Mac

- When the user says they are playing and asks to pause, stop active and queued verification, including builds, tests and packaging. Leave the game alone. Do not resume automatically when window focus changes. Wait for the user to lift the pause.
- Otherwise, never run Unity, a build or a player while a Holdfast or Siltline window is the frontmost app. `Tools/stage.py` waits for that. It also starts a guard that moves Unity work to background priority whenever the game is in front.
- Keep all checks silent, including windowed benchmarks, editor tests, radio and film captures. Use the test player’s own output mute and leave system volume, normal play and saved preferences alone. Only recorded files may contain sound.
- Headless runs use `-batchmode` and their own `-logFile`, under `nice -n 12`.
- When the user asks to start Holdfast here, use `python3 Tools/siltline.py play` to open the native Mac app. Bring an existing game forward if it is already running. Open the Web build only when explicitly requested.
- Unrequested game windows take focus. Run checks with `-batchmode` while the user is at the Mac. Windowed scenarios (`bench`, `hitch`) wait in `siltline.py` until there has been no input for 5 minutes.
- Never touch `~/Library/Logs/Holdfast`, `~/Library/Logs/Siltline`, the game's window prefs (`game.siltline.vale`), or a Holdfast or Siltline process you did not start.
