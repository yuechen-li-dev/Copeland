# Aurelian documentation

Aurelian owns engine lifecycle, world and game-object models, actuation, frame coordination, renderer-neutral contracts, renderer backends, assets, shader-domain behavior, and engine-runtime Dominatus integration.

## Start here: authoring and runtime contracts

- [Compose a C# game with the starter](game-starter.md): project reference, `GameStarter` entry point, concepts, options, and headless construction.
- [Aetheris boundary](aetheris-boundary.md): which bridge projects may use Aetheris, and why the core, the shell and 2D games never do.
- [Art slots](art-slots.md): SVG placeholders with briefs that painted art replaces without code changes, and the exporter for the art pass.
- [Build a game on the shared shell](game-shell.md): `IGame`, `GameApp.Run`, input, menus, saves, audio, settings, and playtesting.
- [Write a C# score with Musica](musica.md), inspect its musical IR, export MIDI and render native audio.
- [Compose adaptive music with First Ferry](first-ferry.md) combines a C# score and a recorded performance on one Music voice in TinyFarm.
- [Dominatus fleet tactics](../../Games/Dominatus/README.md) covers staged combat, independent ship captains and native RTS playtests.
- [Reusable platformer controller](platforming.md) and [gameplay extraction](gameplay-extraction.md): Cloudstep movement, synchronized music layers and accepted spawn placement.
- [Choose the runtime execution mode](runtime-execution-modes.md): native host, context-free frame loop, finite harness, and caller-owned diagnostic sinks.
- [Compose document scenes and reusable fragments](scene-composition.md).
- [Author Blender/GLB assets and typed materials](static-assets.md).
- [Sculpt and paint a forest clearing with scanned ground layers, foliage LODs and wind](forest-clearing.md).
- [Drive a rally car around a graded gravel loop with four-wheel suspension](forest-clearing.md#m3-forest-drive).
- [Run the 3.5 km forest rally stage with switchbacks, kilometre splits and a timed finish](forest-clearing.md#m4-forest-rally).
- [Drive the mixed rally on asphalt, gravel, grass and rutted dirt](forest-clearing.md#m5-mixed-surface-rally).
- [Launch Mountain Pass and build a second outdoor environment from a route recipe](../../Games/MountainPass/README.md).
- [Author game agents and body bindings](games/agent-authoring.md) and [humanoid animation](humanoid-animation.md).
- [Browse the game projects and their launchers](../../Games/README.md).

The docs above describe current code paths and contracts. For exact signatures and behavior, the implementation is authoritative: `src/Integrations/Aurelian.Games` owns the game shell and starter; `src/Aurelian/Aurelian.GameHost` owns the native frame host; `src/Aurelian/Aurelian.Core/Engine/Frames` owns the context-free frame loop.

## Graphics

- [Rendering foundation design](../design/aurelian-rendering-foundation-design.md): the plan to close the gap with production engines (pipelined frames, compiled frame plan, GPU-driven visibility, ray-traced lighting, reference-gated research) and the effects Aurelian will not implement.
- [Renderer composition and shipping tiers](rendering-composition.md) records the current game defaults, admission rules and native combination proof.
- [3D graphics starter](graphics-starter.md): `Graphics3DSettings`, authored lighting, shadows, HDR, and gallery/proof entry points.
- [R0 rendering foundation](rendering-r0.md): retained indexed meshes, instancing, native frame pipelining, capture compatibility and qualification.
- [R1 compiled frame plans](rendering-r1.md): declarative C# authoring, verified flat tapes, transient reuse, queue experiments and native qualification.
- [R2 GPU-driven clustered path](rendering-r2.md): resident instance admission, GPU culling/compaction, Forest measurements and the remaining visibility/material ABI boundary.
- [R2 resident material tables](rendering-r2-bindless.md): shared material evaluation, nonuniform texture/sampler indexing, many-material Forest controls and native qualification.
- [R2 visibility buffers](rendering-r2-visibility.md): typed IDs, primitive remapping, shared material resolve, precision controls and measured rendering tradeoffs.
- [R2 two-phase HZB](rendering-r2-hzb.md): temporal depth selection, conservative current-frame rescue, stable draw ordering and native occlusion measurements.
- [R2 offline asset LOD](rendering-r2-lod.md): deterministic import-time simplification, prepared delivery indices, GPU selection with hysteresis and native image/performance qualification.
- [Rendering policy and native asset boundary](rendering-policy.md): tooling-only native simplification, managed delivery loading, and measured Dominatus HZB/LOD decisions with hysteresis and minimum commitment.
- [R2 hybrid visibility](rendering-r2-hybrid.md): canonical analytic primitives and triangles sharing depth, typed hit identity, materials, HZB and native qualification.
- [R3a progressive reference captures](rendering-r3a-reference.md): GPU path tracing with shared BRDFs, seeded HDR convergence, NEE/MIS controls, furnaces and the compiled floor comparison.
- [R3a shared affine intersections](rendering-r3a-affine.md): shared sphere/box/capsule math in raster and ray queries, reflected instances, and oracle/depth/secondary-visibility controls.
- [R3a lighting and temporal qualification](rendering-r3a-lighting-temporal.md): sun/HDR environment transport, the compiled sun basis, native-output FLIP and scripted TAA/reference comparisons.
- [R3 retained ray shadows](rendering-r3-ray-shadows.md): shared retained instance identity, GPU point/spot occlusion, the exact 256-light baseline, reference/FLIP controls and measured frame costs.
- [R3 fixed-budget light sampling](rendering-r3-light-sampling.md): uniform and eligible-uniform controls, shared-CDF importance sampling, exact-few tails, fresh/temporal RIS, HDR convergence and full-path cost comparisons.
- [R3 spatial ReSTIR and motion reprojection](rendering-r3-restir.md): immutable neighbor reuse, pairwise target MIS, moving instance snapshots, current visibility and native HDR/TAA qualification.
- [R3 retained TLAS updates](rendering-r3-tlas-updates.md): frame-ordered rigid-motion refits, retained scratch and input slots, rebuild controls, queued-frame correctness and moving-frame cost comparisons.
- [R3 raster motion admission](rendering-r3-raster-motion.md): retained material/visibility resources, frame-slot transform and bounds streams, and moving-frame cost comparisons.
- [R3 area lights and tail reconstruction](rendering-r3-area-tail.md): spherical solid-angle sampling, preserved exact punctual heads, tail-only temporal/spatial reconstruction and native reference/FLIP controls.
- [R3 sampled-light denoising](rendering-r3-light-denoising.md) compares the dedicated spatial filter with TAA alone and measures R6 ghost energy on changing lighting and geometry.
- [R3 visibility transport](rendering-r3-visibility-transport.md) records the direct-buffer allocation reduction and matched Vulkan controls.
- [R3 compact ReSTIR history](rendering-r3-restir-history.md) records Vulkan allocation, frame cost and motion parity for the packed reservoir layout.
- [R4 whole-Beacon GI](rendering-r4-beacon.md): resident game-scene projection, authored emissive transport, three-view reference/FLIP controls, native resize/restart and 720p/1080p cost.
- [R4 regional GI policy](rendering-r4-regional-policy.md): Dominatus hysteresis/minCommit, delayed change feedback, fair directional budgets and real-path recovery qualification.
- [R4 sun and environment bounce](rendering-r4-sun-environment.md): shared sky sampling, signed occlusion updates, coverage fallback, energy checks and HDR/FLIP qualification.
- [R4 textured and smooth-normal secondary hits](rendering-r4-secondary-materials.md): shared GPU materials, typed compute sampling, imported GLB and moving-instance material-oracle qualification.
- [R4 retained dynamic diffuse lighting](rendering-r4-dynamic-diffuse.md): world-space directional caches, compiled warm starts, signed occlusion/relighting updates, current probe connectivity and native reference/FLIP qualification.
- [R5 hardware and assisted reflections](rendering-r5-reflections.md) covers sharp tracing, glossy reconstruction, probe guidance and screen bounds.
- [R6 temporal reconstruction and dynamic resolution](rendering-r6-reconstruction.md) covers reference and ghost-energy comparisons, plus the Beacon budget trials.
- [R7 eye presentation](rendering-r7-eye-presentation.md) covers adaptation, ocular glare energy and the Wet Night and Beacon low-light controls.
- [R8 materials and decals](rendering-r8-materials.md) covers OpenPBR reference layers, the retained decal proof and the neural texture comparison.
- [Shader authoring refactor](shader-authoring-refactor.md): enforced compile-time `const`, immutable runtime `let`, explicit mutable `var`, typed GI phase matching and native capture equivalence.
- [Diffuse comparison](diffuse-comparison.md): controlled Lambert, Burley, Frostbite, EON and Aurelian PathDiffuse experiments, live `IGame` lab, paper references and native numerical qualification.
- [Image guided look pilot](image-guided-look-pilot.md): generated appearance targets, a frozen Cloudstep policy sweep, native VTS selection, transfer results and methodology limits.
- [Image guided look refinement](image-guided-look-refinement.md): material-balanced CPU search, palette/lighting calibration, soft gamut compression, richer native captures and a rejected AI reference registration.
- [Semantic look calibration](semantic-look-calibration.md): fixed PathDiffuse, independently labelled AI material swatches, passing palette/lighting transfer criteria and the shaded-default transition.
- [Surface graphics pack](surface-graphics-pack.md): environment lighting, ambient occlusion, tiled local lights, and temporal AA.
- [Presentation graphics pack](presentation-graphics-pack.md) and [temporal graphics pack](temporal-graphics-pack.md).
- [Water graphics pack](water-graphics-pack.md) and [transmission graphics pack](transmission-graphics-pack.md): bounded water/refraction and glass/volumetric contracts.
- [Rain after dark](rain-night-research.md): native GPU rain/night/puddle demo, shader authoring, qualification and a paper survey.
- [Connected weather](connected-weather.md): shared wet-ground queries and meshes, shelter exposure, surface footsteps, and environmental ambience.
- [Beacon first-person presentation](beacon-first-person.md): accepted-state spring motion, aim/sprint FOV, surface audio and water impacts in the playable FPS.
- [Separate weapon depth and adaptive quality](beacon-viewmodel-and-quality.md): foreground depth, wall clearance and a persisted switch for measured Dominatus visibility decisions.
- [Rain art direction](rain-night-art-direction.md): generated 2D atmosphere target and the native scene's response.
- [Procedural surfaces and primitives](procedural-surfaces-and-primitives.md): height-derived normal/PBR maps, textured local primitives and the Aetheris/Blender handoff.
- [Shader library and VFX roadmap](shader-library-and-vfx-roadmap.md) and [GPU VFX foundation](gpu-vfx-foundation.md).
- [GPU compute math pack](compute-math-pack.md).
- [Lighting compilation](lighting-compilation.md), [compiled diffuse lighting](compiled-diffuse-lighting.md), and [lighting expert workflows](scene-lighting-experts.md).
- [Physics 3D pack](physics3d-pack.md), [composition guide](physics3d-composition.md), and [qualification lab](physics3d-qualification-lab.md).
- [Cloth research review](cloth3d-research-2025-2026.md), from before the first cloth solver was removed.

Graphics pack pages define supported behavior and link to their qualification commands. Their recorded timings, device details, image hashes, and test totals are evidence from a particular machine and checkout, not portable performance guarantees. Preserve the documented unsupported cases when reusing a pack.

## Inference

- [Inference foundation](inference-runtime.md): current reusable C# graph, tensor, checkpoint, scheduling, and resource-lifetime APIs. The foundation is built by `Aurelian.Inference.slnx`.
- [Kernel comparison protocol](../../tools/kernel-comparison/README.md): frozen FP32 workloads, PyTorch/Inductor/Triton controls, and measured shader/runtime improvements.
- [Kernel comparison results](kernel-comparison-experiment.md): qualified local results, remaining gaps, and the matched single-operation replay control.
- [Vulkan profiling](vulkan-profiling-experiment.md): CPU phase measurements, compiler controls, device-local parameters and explicit CUDA power-state controls.
- [Scheduling and subgroup experiment](scheduling-and-subgroup-experiment.md): queue admission, independent barriers, warp decomposition and the Vulkan-only operating-state counterfactual.
- [Gemma 4 text inference](gemma4-text-inference.md): a pinned model adapter and a measured local execution path; model files and generated quantized weights are local assets and are not included in the repository.
- [TRELLIS.2 Vulkan experiment](trellis2-vulkan-experiment.md), [throughput experiment](trellis2-throughput-experiment.md), and the linked shape, occupancy, image-encoder, and attention experiments.

The inference foundation is reusable library documentation. Gemma and TRELLIS pages are model-specific qualification reports: their measurements and available artifacts are machine-specific, and a passing model path does not establish general model compatibility or answer quality.

## Architecture and project history

- [Agentic multiplayer and control handover (N0)](architecture/agentic-multiplayer.md) and [transport experiments (N1)](network-lab.md).
- [Valve tuning, packed sockets and Dominatus orchestration (N1.1)](network-orchestration.md).
- [100,000 entities, 10,000 clients and event-driven replication (N2)](network-replication.md).
- [GPU lookup and socket batching under replication deadlines (N2.1)](network-routing.md).
- [Local and remote agent sessions with Aurelian.Networking (N3)](network-sessions.md).
- [Race a remote Piper on a shared Mountain Pass stage (N4)](network-racing.md).
- [Drive with client prediction and test correction under latency and loss (N5)](network-prediction.md).
- [10,000 active commanders in a 100,000-ship battle (N6)](network-fleets.md).

- [Current architecture documents](architecture/), including the [Aurelian engine architecture](aurelian-engine-architecture-v1.md).
- [SDSL-V cross-repository audit](sdsl-v-cross-repo-audit.md) and [Copeland GPU profile](../Copeland/sdsl-v-gpu-profile.md).
- [TinyFarm M1-M21 consolidation report](games/tiny-farm-m1-m21-consolidation-report.md) and [game architecture ground report](games/aurelian-game-architecture-ground-report.md).
- [Historical migration and audit records](history/).
- [TRELLIS.2 shape experiment](trellis2-shape-experiment.md), [occupancy experiment](trellis2-occupancy-experiment.md), [image-encoder experiment](trellis2-image-encoder-experiment.md), and [attention-throughput experiment](trellis2-attention-throughput-experiment.md).

Milestone, audit, and experiment reports record bounded work at the time it ran; treat them as historical evidence rather than a promise that their commands, outputs, or measurements remain current. Recheck the linked source and local artifacts before relying on a report operationally.

## Reference records

- [Aurelian solution](../../Aurelian.slnx)
- [Beacon Run project and proof notes](../../Games/Beacon3D/Aurelian.Beacon3D/README.md)
- [Bistro after dark](bistro.md) imports the authored Amazon Lumberyard interior for a guided Vulkan graphics demo.
- [Reusable game menu template](games/game-menu-template.md)
- [Aetheris/agent binding architecture](../architecture/AURELIAN_AGENT_BODY_BINDING.md)
- [Legacy Skyrim agent import](../architecture/AURELIAN_LEGACY_AGENT_IMPORT.md)
- [Dominatus candidate selection](../architecture/AURELIAN_AGENT_CANDIDATE_SELECTION.md)
- [Marionette/Aurelian M1 milestone](../milestones/MARIONETTE_AURELIAN_M1.md) and [M2 milestone](../milestones/MARIONETTE_AURELIAN_M2.md)
- [Dominatus 1.0 provenance](../audits/MARIONETTE_AURELIAN_M1_PROVENANCE.md)
- [Current JTF-M0 topology and ownership](../architecture/jtf-m0-topology-and-ownership.md)

The physical move in JTF-M0 does not perform the deferred semantic migrations listed in the current doctrine.
