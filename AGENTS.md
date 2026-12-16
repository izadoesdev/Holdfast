# Working on Siltline

Several agent sessions work on this game at once. These rules keep their work consistent and get all of it into `main`.

## Direction

Siltline is a hyperrealistic warfare RTS. Keep scale, weight, motion, sight, sound and environmental reactions consistent across the game. Prefer effects that follow the visible action and its surroundings over canned spectacle. Preserve legibility at gameplay zoom.

## One integrator

- `main` is the integration branch. Only the lead thread moves it ("Modern RTS Warfare Game Stack", T3 thread `532ac837-995c-48ea-880d-1167ec8c30e2`). Every other session hands its work over.
- The shared checkout at `/Users/iza/.t3/scratch/2026-12-12-i-wanna-create-a-rts-ec8c30e2/Siltline` belongs to the lead. It is what T3's Play and Build buttons use. Don't edit, commit, stash or reset there.
- Start each task in your own T3 worktree. Use the lead's integration commit for dependent work.

Split feature, polish and optimization passes across Claude Opus 5.5 leads in the Siltline project from the start. Route newly discovered regressions back to the owning team. Each Opus lead directs GPT-6.3 Astra subagents at ultra effort for implementation and verification, reviews their results and owns the handoff. Do not launch standalone Astra work threads. Give independent experiments, including new art tools, their own Siltline thread. The thread owns the trial through visual review. Keep account setup and API keys with its lead. Give one Opus team the combined build, player scenarios, captures and performance checks in its own worktree. The integrator combines changes, reviews the evidence and settles completed threads. Keep active work open.

Use OpenAI Codex exclusively for Astra, including council seats. In T3 use `providerInstanceId: "codex"`, `model: "gpt-6.3-astra"`, `options: { reasoningEffort: "ultra" }`. Never route Astra via Grok Build or Cursor. The Opus 5.5 lead coordinates the team and checks evidence. GPT-6.3 Astra leads the design and decides the visual, interaction and technical direction after independent review.

Find the root cause before patching a symptom. Trace consumers back to the owning rule, asset generator or shared state. Keep one implementation of the rule, simplify its callers and check both the failure and the recovery.

Dispatch independent work in parallel as soon as it is clear. When reports pile up, send each issue to its existing owner with the action, checks and evidence to return. Use additional threads or subagents for uncovered work, with one writer per surface. Keep the lead free for decisions, integration and verification. Only shared builds and expensive checks need the serial slot. Send one final handoff per assignment and interrupt the lead sooner only for a blocker or a decision that changes the work.

## Handing work over

1. Commit finished work on your branch with a message that says what changed for the player. Never leave it uncommitted.
2. Rebase onto the latest `main` and keep both sides' intent when resolving conflicts.
3. Ship small changes promptly. Workers do a quick diff review and only the cheapest focused check needed for their change. Send the handoff now; don't independently run full checks, player builds, captures or benchmarks unless assigned. State what was and wasn't tested.
4. Return your branch, commit and evidence once. Use the delegated result when it reaches the lead automatically, otherwise use `t3_thread_send`. The lead hands the combined commit to the verification team, which shares one player across scenarios. Rerun only failures and affected checks after fixes. The lead reports the verified build and its scope.

## Batch verification

Use `Tools/siltline.py`. It prints one summary line per command, exits non-zero on failure and logs to `Logs/siltline/`.
   - `python3 Tools/siltline.py compile`: compile only, in seconds.
   - `python3 Tools/siltline.py check [Load,Seed20967,...]`: the editor checks. With no names it runs all of them, budgets included.
   - `python3 Tools/siltline.py build [--release] [--out <app>]`: a Mono check player by default; `--release` builds IL2CPP.
   - `python3 Tools/siltline.py scenario --app <app> camera zoom load`: headless player scenarios. `--help` lists them; run the ones that cover your area.
   Budget results only count from a run at full priority. The guard log, `~/Library/Caches/game.siltline.playguard/guard.log`, shows when a run was moved to background priority.

## Budgets are checks, not targets

`FieldChecks.Verify` and `-check-load` fail when any of these limits is exceeded:

- worst simulation tick 2 ms
- tick p99 1 ms
- 6 ms of ticks in one 4x frame
- 4 ms of view work in a frame
- 8 MB heap growth
- any vehicle without progress for 30 s

When your change goes over one, fix the cause. Never raise the budget.

## Shaders

New shaders, materials or keyword combinations compile on first use and stall the frame. Re-trace the warmup in a windowed development build:
`-siltline-hitch -hitch-trace <file> -hitch-merge Assets/StreamingAssets/Field.graphicsstate`

## The player uses this Mac

- Never run Unity, a build or a player while a Siltline window is the frontmost app. `Tools/stage.py` waits for that. It also starts a guard that moves Unity work to background priority whenever the game is in front.
- Headless runs use `-batchmode` and their own `-logFile`, under `nice -n 12`.
- Never open a game window while the user is at the Mac: a window takes focus from whatever they're doing. Windowed scenarios (`bench`, `hitch`) wait in `siltline.py` until there has been no input for 5 minutes. Don't launch players without `-batchmode` any other way.
- Never touch `~/Library/Logs/Siltline`, the game's window prefs (`game.siltline.vale`), or a Siltline process you did not start.
