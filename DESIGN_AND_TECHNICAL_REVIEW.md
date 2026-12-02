# Darwin's Blobs — living ecosystem pass

28 November 2026. DarwinBlobs only. Version 1.1.0 / Android code 4.

This is the earlier ecosystem-pass record. Its stamped-cell background, three appendage tails and ungated evolution timing are superseded by [the later playtest corrections](CORRECTIONS_20261128.md), which restore connected animated Voronoi structure and a single continuous flagellum, and introduce a recovery after three meaningful evolutions. Historical measurements below retain their original scope.

## Design audit and resulting rules

The previous game repeated the same growth race in every generation. Prey wandered or fled, predators pursued the player's current position, and uniform nutrients offered little reason to choose a route. Evolution mostly changed numerical advantages. Exponential body growth also reduced speed relative to body length, making later generations progressively slower to traverse.

The new progression retains eating, evading, the generation timer and all seven mutation identities, but adds six ecological encounters:

| Generation in cycle | Encounter | Decision and adaptation |
| --- | --- | --- |
| 1 | Glass Nursery | Learn the preserved green/red food-chain rule and grow. The opening shoal remains protected. |
| 2 | Lantern Bloom | Feed in contested nutrient patches. Gather seven nutrients or a golden cyst as well as growing. |
| 3 | Slipstream | Ride a visible current for four seconds. Cross the flow to escape; Flagella helps resist drift and turn. |
| 4 | Ambush Garden | Outsmart an ambush hunter by dodging a committed strike or growing enough to eat the former threat. |
| 5 | Great Migration | Split a schooling group and catch three stragglers. |
| 6 | Twilight Refuge | Find and consume a golden ancient cyst while hunters guard feeding grounds. |

Subsequent cycles vary seeded directions, population composition and palette; later migrations also include currents. Growth alone cannot skip an outstanding habitat adaptation. The HUD shows that goal, and mutation selection forecasts the next habitat. The timer continues to create pressure while a goal is outstanding.

Creature behavior now includes grazing, schooling with alignment/cohesion/separation, darting escapes with fatigue, leading/flanking pursuit, and ambush attacks. Ambush hunters pause and turn amber for 0.85 seconds, commit to a fixed direction for 0.65 seconds, then recover for 1.7 seconds. The strike cannot home after commitment. Permanent guard roles and credit for defeating a former hunter prevent rapid growth from making the adaptation impossible.

Feeding blooms periodically open routes and attract nearby creatures. Grazers actually consume nutrients; the food chain becomes contested after the protected opening. Golden cysts offer growth, seven seconds of generation time and a brief safety interval. Their 12-second opportunity creates a detour rather than an always-on bonus.

At evolution, simulation magnification changes so the player returns to a manageable local body size. A separate lineage multiplier preserves cumulative size in results. This keeps later movement responsive without erasing the run's growth.

Mutation choices retain their existing IDs, levels and limits. Flagella additionally improves steering and current resistance; Camouflage gains a stationary concealment advantage; Spikes provides a short recovery interval after repelling a bite. Jet Dash has a visible labeled button and cooldown availability. Existing achievement, discovery, cosmetic, wallet, save and tutorial identities remain intact.

## Living presentation

The old three scrolling Voronoi layers have been removed from the runtime path. The new environment combines defocused membranes, focused tissue, swimming microorganisms and suspended motes in one opaque pass. Two tiny precomputed flow fields distort independent sampling domains, with local pulses, seeded crossfades and parallax. Visible current lanes and advected motes use the same world-space lane function as movement.

See [MICROCOSM_RESEARCH.md](MICROCOSM_RESEARCH.md) for ShaderToy research, access limitations and provenance. No third-party shader code, images or textures were incorporated.

Blobs select nearby threats, prey and nutrients as attention targets independently of steering. Smooth fixation transitions, individual idle scans, subtle eye differences and irregular personal blinking replace speed-only pupils and synchronized fixed blink periods.

Three tapered flagella use a reusable 24-sample rear-anchor/heading history at 30 Hz. Cubic controls sample different history ages, retain world-space inertia through turns, and stretch with swimming speed. Vertex waves add undulation and idle motion. Respawn and teleport reset the history; bounded controls prevent long-screen streaks or shrink explosions. Eating and the existing visible swallow/gulp remain integrated.

## Performance decisions

- One opaque environment draw; six small texture samples per fragment and approximately 363 KiB of cached textures including mipmaps. No ray marching, fluid simulation, full-screen alpha stack or runtime cellular searches.
- Shared 539-vertex face mesh replaces seven separate facial renderer draws. Shared 210-vertex flagella mesh; original body geometry remains intact.
- All 90 nutrients use a low-resolution shared mesh and an instanced submission, with a fallback for hardware without instancing. Serialized material references retain actual instancing shader variants in players.
- Creature sensing is staggered around 6 Hz; NPC contact feeding runs at 10 Hz. Motion remains smooth each frame. Pair rejection uses squared distances.
- Reused history buffers, property blocks, gradients and draw arrays; no per-frame mesh reconstruction or background texture generation. HUD text refresh is limited to 10 Hz and score/coin assignment occurs on change.
- Resource teardown covers generated meshes, textures and materials. Opaque creature/environment rendering minimizes transparent overdraw; wakes are short and sparse.

## Verification and remaining limits

The project includes a dedicated integration fixture and reporting utility. See [Tools/LIVING_TEST.md](Tools/LIVING_TEST.md). It uses the SDK's separate test-save directory and hashes normal save files before/after. Targeted setups are reported separately from ordinary, unassisted bot runs.

Acceptance evidence is written to `../BatGizmoBuilds/darwinblobs/review/living_verified/`, the standard shell/tutorial suite to `../BatGizmoBuilds/darwinblobs/screenshots/`, and build logs to `../BatGizmoBuilds/_logs/`.

### Final measured results

- Dedicated living-ecosystem fixture: **47/47 passed**, zero runtime errors. Standard shell/tutorial/discovery suite: **44/44 passed**. Normal save and backup hashes remained unchanged; the isolated save retained its wallet, equipped cosmetic and lineage sentinel.
- Ordinary play granted no food, size, mutations or invulnerability. Seeds 731/732/733 reached generations **8/1/8**, eating **50/1/46** prey over **75.0/7.2/112.8 seconds**. Every player remained visible and every simulation stayed finite. These establish both late progression reachability and survival variation; an early extinction also leaves opening human pacing as a playtest focus.
- Actual fixed-camera images, with palette transitions settled, changed **46.9%** of pixels over the sampled interval. A separate framebuffer test proved a real instanced nutrient renders; shader-support flags alone would have missed the earlier stripped-variant defect.
- The tail observer sampled **461 frames at up to 50 ms/frame**, with zero missed frames and maximum step **0.648 units**. Sixteen slower screenshot/readback frames are reported separately (maximum step 1.665; largest raw frame 111 ms). All-frame tail length stayed finite and bounded at 4.33 units. A 16-frame centered sequence visibly covers acceleration, the turn, deceleration and idle.
- On the available **Ryzen 5 7600X / RTX 3060, Direct3D 11, 1080 × 2400**, 9,539 live samples averaged **58.9 FPS**: median **16.67 ms**, p95 **17.05 ms**, p99 **25.33 ms**. Peak counters were **94 draws / 66,397 triangles**. The integrated run includes captures and shared-workstation activity; it is not an isolated GPU throughput benchmark or proof of sustained 60 FPS.
- Whole-player sampled managed allocation was 36,725,033 bytes, with a 119,523-byte maximum frame. This includes SDK/UI/test capture activity; the project does not claim an allocation-free whole game. The new environment/history/geometry paths reuse their storage.
- The original coroutine tail-step measurement incorrectly compared positions across screenshot yields. It was replaced with an actual post-animation `LateUpdate` observer while retaining the continuity bound. Earlier rejected background stamps, invisible nutrient variants and stale death/mutation callbacks were fixed before acceptance. Final reports supersede those probes.

Both the general contact sheet/tutorial/cosmetics and the final habitat/animation sheets were opened and reviewed. Six seeded environment palettes and fixed-camera microscope motion were independently reviewed as well.

The Android verifier is [Tools/verify_living_apk.py](Tools/verify_living_apk.py). It checks the real package, staged hash, source-GUID material-to-shader references, compiled GLES programs/instancing and update signing prerequisites against the prior APK. Its final machine-readable result is `../BatGizmoBuilds/darwinblobs/review/living_apk.json`. The APK is debug signed; no release publishing or AAB refresh is part of this pass.

Final APK verification passes **13/13** aggregate checks, including all five compiled shaders, four instanced material references and matching signing certificates against version 1.0.2. The canonical APK and `../PhoneAPKs/Darwins-Blobs.apk` are byte-identical: **64,399,614 bytes**, SHA-256 `1fbf5d66740df818f47369d221dd4ee0865baea5a33f96746be97ea654dc73b3`. Package ID remains `com.BatGizmoGames.DarwinsBlobs`; version is **1.1.0 / 4**, ARM64 + x86_64, target SDK 36, verified 16 KB alignment. These establish static update prerequisites, not a tested Android save migration.

No physical Android device or emulator is available. Desktop results and static APK checks cannot establish sustained Redmi Note 10 performance, thermals, physical touch feel, or long-session human difficulty. The 60 FPS mobile figure remains a design target.

## Mandatory Android APK distribution (permanent studio rule)

Every successful Android APK build automatically reserves increasing Android/project versions, captures source provenance, verifies package/signature/integrity and publishes `<apkName>_v<versionName>_b<versionCode>.apk` to the studio `PhoneAPKs/` folder. Only its latest verified APK stays there; superseded phone APKs are archived outside that folder before permanent cleanup. The shared distribution write is authorized even for game-only sessions. Preserve application ID, pinned signer and player data; never bypass the build hooks or copy unverified APKs manually. See [the studio convention](../docs/ANDROID_APKS.md) and this game's `AGENTS.md`. Version-specific delivery notes below/above are historical evidence; the distribution receipt identifies the current phone build.
