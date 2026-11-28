# Living microscope: technique and provenance

Research date: 28 November 2026. Scope: Darwin's Blobs only.

## Research

The requested ShaderToy exploration identified these relevant visual directions:

- Paul Malin's **Red Cells**, [ShaderToy MsXXWH](https://www.shadertoy.com/view/MsXXWH): cellular subjects, layered optical depth and a microscopic point of view. Morgan McGuire's [author-hosted procedural-generation lecture](https://casual-effects.com/research/McGuire2019ProcGen/McGuire2019ProcGen.pdf) includes this reference in its ShaderToy examples.
- **Domain Warping**, [ShaderToy 4s23zz](https://www.shadertoy.com/view/4s23zz): displacing sampling coordinates over time can change shapes continuously, instead of sliding a static bitmap. The same general technique is discussed in McGuire's lecture, pages 81–83, where time-varying coordinate perturbations create developing cloud structures.
- **Organic Glass Grid**, [ShaderToy Mld3Rn](https://www.shadertoy.com/view/Mld3Rn): an optical, organic membrane direction rather than a graphic tiled backdrop.

Direct ShaderToy page/terms requests were blocked on this machine (web reader: 402/unavailable; direct HTTP: 403). These are identified references, not claims that the interactive shaders were run here or that their individual licenses were verified. No ShaderToy source, texture, screenshot, or render was downloaded or incorporated.

The official [Three.js ShaderToy guide](https://threejs.org/manual/pages/shadertoy.html) explains the cost difference between large per-pixel procedural scenes and ordinary geometry/textures. Its included examples also demonstrate why publicly readable shader source cannot be assumed to carry a commercially permissive license. This game uses an original implementation, avoiding uncertain or noncommercial source licenses.

## Original implementation

`DarwinMicrocosm.cs` and `DarwinMicrocosm.shader` are newly authored project code. They use ordinary graphics techniques rather than a translation of any referenced shader:

1. Generate a repeatable 256 × 256 RGBA shape atlas once: irregular ellipsoidal membranes, nuclei and granules, spindle-shaped microorganisms, suspended motes. These are original analytic shapes; no external images.
2. Generate a 64 × 64 two-axis periodic flow field once using a few summed sine waves.
3. Sample the atlas through independently moving, noise-distorted coordinates. Deep membranes use a mip level to imitate defocus; focused membranes, swimmers and motes use different scales, drift, parallax and deformation.
4. Modulate local illumination and pulse phase with the flow field, so neighboring shapes breathe at different phases.
5. Crossfade seeded habitat colors, spatial offsets and activity between generations/encounters. Geometry and textures are reused, preventing evolution-time texture-generation hitches.
6. During a current encounter, reconstruct the exact gameplay lanes in world space. Subtle lane illumination and stretched drifting motes communicate their direction. An analytic integral of the sinusoidal tide drives the motes without a simulation or additional texture reads.

## Rendering budget and limits

- One opaque quad, one draw/pass, no alpha blending or background transparent overdraw.
- Six texture reads per fragment: two small flow-field reads, two membrane reads, one swimmer read, one mote read. No cellular-neighbor loops, ray marching, iterative fluid simulation, dynamic render textures or post-process blur.
- Approximately 363 KiB of generated RGBA texture storage including mip chains; no imported bitmap dependency.
- `Tick` uses value types and cached shader property IDs, with no managed allocation per update. Shape generation and its temporary arrays happen only on attachment.
- Explicit teardown destroys both generated textures, the mesh and material.
- The background stays lower in luminance than edible/dangerous blob silhouettes. Bright drifting particles are sparse and smaller/dimmer than food.

These are implementation costs, not measured frame-time results. Desktop rendering and shader compilation must be verified in the final player. Sustained Redmi Note 10 performance cannot be established without that hardware.

## Integration

Create with `DarwinMicrocosm.Attach(camera, playerTransform)`. Call `SetHabitat(worldSeed, generation, encounterKind)` when habitat conditions change; supply `SetCurrent(direction, generationAge, active)` and `Tick(deltaTime)` once per frame after positioning the camera. Set the optional fourth habitat argument to `true` in seeded visual previews to bypass the normal crossfade. The component exposes clock, seed, generation, shader support, finite-state, draw-count and texture-budget diagnostics for runtime verification.
