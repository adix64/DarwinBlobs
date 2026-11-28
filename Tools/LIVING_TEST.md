# Living ecosystem integration fixture

Run the current canonical Windows player with both `-bgautotest` and
`-darwinlivingtest`. The first argument selects the SDK's isolated `BGAutoTest`
save directory. The Darwin fixture sets `BGAutoTest.Started` before scene load,
so the ordinary SDK suite does not run concurrently. The fixture refuses to
wipe a save unless the isolation argument is present. It also hashes the
normal save and backup before and after its checks.

Example (PowerShell, from `D:\BatGizmoGames\DarwinBlobs`):

```powershell
& 'D:\BatGizmoGames\BatGizmoBuilds\_win\darwinblobs\darwinblobs.exe' `
  -bgautotest -darwinlivingtest `
  -bgshots 'D:\BatGizmoGames\BatGizmoBuilds\darwinblobs\review\living' `
  -screen-width 540 -screen-height 960 -screen-fullscreen 0 `
  -logFile 'D:\BatGizmoGames\BatGizmoBuilds\_logs\darwin_living.log'
```

Allow six minutes at the default limit. `-darwinlivingseconds 60` caps each
ordinary seeded run at 60 seconds. A run ends earlier on extinction or upon
reaching generation four. The report records the actual survival outcome;
it does not grant growth, food, mutations or invulnerability in these runs.
At least one of three seeds must evolve naturally, and every run must stay
finite. Perfect survival is not expected in a game with meaningful danger.
Use `-darwinlivinggeneration 8` (maximum 12) for an extended natural late-game
observation; the per-run time limit still applies.

`-darwinlivingtargetsonly` skips ordinary runs and profiler sampling, and runs
all targeted integration checks. Its report explicitly marks ordinary play as
not run and performance as not profiled. Use it to supplement a full report
when only test instrumentation has changed.

Targeted integration checks are reported separately from ordinary play. They
stage all six habitats; trigger and observe hunter tells and committed lunges;
collect a real golden cyst through collision; check generation magnification;
pause and resume mutation selection; and exercise pause, continue and restart.
The continue check grants eligibility only in the isolated save and calls the
same transition used after an ad. It does not request an ad or make a purchase.

Animation checks disable the game simulation temporarily and feed actual world
movement and attention into the creature visual. They check gaze response,
blink occurrence, finite and bounded flagella, and retention of the previous
direction after a sharp turn. The camera follows the player; NPCs and UI are
hidden. Sixteen images cover acceleration, a sharp turn, deceleration and idle
settling in `animation_motion/`. The environment check fixes the camera, hides
gameplay/UI, advances the microcosm independently, and compares two rendered
frames. Those frames are retained for visual inspection.

Live frame samples exclude the opening four seconds of each run and mutation
selection. Optional Unity counters report draw calls, triangle counts and
managed allocations when available. Occasional ordinary-play screenshot work
can contribute isolated frame spikes. Targeted setup and animation/environment
readbacks occur after profiling ends. Collection counts span all three natural
runs, including their screenshots; recorded allocation bytes cover sampled live
frames. The results describe the available Windows hardware only. They cannot establish
sustained Redmi Note 10 frame rate, thermal behavior or touch quality.

A late observer samples flagella after the visual component on every rendered
frame, including frames while the screenshot coroutine yields. Finite/spatial
bounds apply to every sample. The unchanged two-unit motion bound applies to
consecutive frames with raw duration at most 50 ms; slow readback/packaging
frames are reported separately, including their maximum displacement. This
avoids mistaking several rendered frames between coroutine resumes for a
single-frame discontinuity. At least 180 steady observations and no missed
rendered frames are required.

The fixture writes `living.json` and selected PNGs. After the player exits:

```powershell
python Tools/living_report.py 'D:\BatGizmoGames\BatGizmoBuilds\darwinblobs\review\living'
```

This prints the actual outcomes and creates `living_sheet.jpg` plus
`animation_motion_sheet.jpg`. Inspect the
sheet and motion evidence before claiming visual acceptance. Keep these build
products in `BatGizmoBuilds`; do not commit them to the game repository.
