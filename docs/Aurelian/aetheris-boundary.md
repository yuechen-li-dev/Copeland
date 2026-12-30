# Aetheris boundary

Aetheris (the CAD/geometry kernel in the sibling `../Aetheris` repository) is a dependency of a few Aurelian features,
never of the engine core. Aetheris code enters Aurelian only through **bridge projects**:

| Bridge | Aetheris project | What it brings |
| --- | --- | --- |
| `src/Integrations/Aurelian.Humanoid` | `Aetheris.Humanoid` | Humanoid rigs, animation and locomotion |
| `src/Integrations/Aurelian.Lighting.Aetheris` | `Aetheris.Fields` | Analytic field lighting |
| `tools/Aurelian.AetherisBake` | `Aetheris.Kernel.Firmament` | Offline scene baking |

Projects built on a bridge are fine: `Aurelian.Games.Humanoid` (the FPS/third
person starter template with humanoid characters, `GameStarter` and `StarterGame`), the Starter, Beacon and
CharacterLab games, and the graphics proofs.

Cloth has no bridge at present. The earlier cloth solver and its Vulkan twin were removed together with their Aetheris half;
garments are fitted offline with `aetheris garment fit` and reach a game as meshes. Cloth that moves in a running game
needs a new bridge to `ClothFabricSolver3D`.

Everything else is Aetheris-free, including `Aurelian.Spatial3D`, `Aurelian.World`, `Aurelian.Graphics`,
`Aurelian.NativeComposition`, the game shell `Aurelian.Games`, and 2D games such as TinyFarm.
`AetherisBoundaryTests` (in `Aurelian.Games.Tests`) enforces both rules by walking the project graph.

Small mesh primitives and procedural surface maps remain Aetheris-free:
`PrimitiveModels3D` in `Aurelian.World` produces ordinary `ModelSlot` geometry, and
`SurfaceMapBaker` in `Aurelian.Assets` produces existing material channels. Complex
assets can use Aetheris USDA/GLB, Blender finishing and the static GLB importer.
See [procedural surfaces and primitives](procedural-surfaces-and-primitives.md).

To use Aetheris in a new feature, add a bridge project that references the Aetheris project and keep the engine-facing
types it exposes small. Do not add an Aetheris reference to an existing core project. Small, general algorithms are
better written in Aurelian; `TriangleSurface3D.ClosestPoint` replaced Spatial3D's only use of `Aetheris.Kernel.Core`.

Building needs the sibling checkout at `../Aetheris` (for example `C:\Users\<you>\source\repos\Aetheris` next to
`Copeland`). Projects that do not reach a bridge build without it.

## Licensing

Aetheris's [LICENSING.md](https://github.com/yuechen-li-dev/Aetheris/blob/master/LICENSING.md) is the authority.

- `Aetheris.Kernel.Core`, `Modules`, `Fields`, `Humanoid` and `Cloth3D` are offered under GPLv3 or AGPLv3. Aurelian uses
  them under GPLv3, so the runtime bridges add no network clause, and code may be ported from them into GPLv3 projects.
- Every other Aetheris project is AGPL-only. Firmament is one, so it stays behind `tools/Aurelian.AetherisBake`, an offline
  tool, and must not be referenced by anything a game ships.
- What Aetheris exports, including meshes, baked scenes and generated field shaders, may be used under any terms.
- Three Telos is MIT. The temporal policy in `Aurelian.Shaders.Builtins` was adapted from it, so that bundle is GPLv3 like the
  rest of Aurelian.

When porting Aetheris code, record the source files, revision and adaptations, and keep third-party notices. The bridge rules
above still apply: they keep the engine core small, whatever the licence.

R2's cluster partitioning, bounds and GPU frustum/cone culling are independently implemented in Copeland.
They copy no Aetheris source and introduce no Aetheris dependency or new relicensing grant.
