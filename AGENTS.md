# Working on Siltline

Several agent sessions work on this game at once. These rules keep their work consistent and get all of it into `main`.

## One integrator

- `main` is the integration branch. Only the lead thread moves it ("Modern RTS Warfare Game Stack", T3 thread `532ac837-995c-48ea-880d-1167ec8c30e2`). Every other session hands its work over.
- The shared checkout at `/Users/iza/.t3/scratch/2026-12-12-i-wanna-create-a-rts-ec8c30e2/Siltline` belongs to the lead. It is what T3's Play and Build buttons use. Don't edit, commit, stash or reset there.
- Start each task in your own T3 worktree, branched from the current `main`.

## Handing work over

1. Commit finished work on your branch with a message that says what changed for the player. Never leave it uncommitted.
2. Rebase onto the latest `main` and keep both sides' intent when resolving conflicts.
3. Run the full checks. Success prints a line containing "passed":
   `python3 Tools/stage.py && "/Applications/Unity Hub.app/Contents/Resources/unity" run "$PWD/Library/AlderBuild" -- -nographics -executeMethod Siltline.Editor.FieldChecks.Run -logFile "$PWD/Logs/check.log"`
   Also run the headless player scenarios that cover your area, on a player built with `Siltline.Editor.FieldChecks.Build -buildOutput <app>`:
   `-batchmode -siltline-smoke -check-camera`, `-check-zoom` or `-check-load`.
4. Send the lead thread your branch and commit hash with `t3_thread_send`. The lead merges, reruns the checks and announces the new `main`.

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
- Never touch `~/Library/Logs/Siltline`, the game's window prefs (`game.siltline.vale`), or a Siltline process you did not start.
