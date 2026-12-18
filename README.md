# CharacterCreator

A modular Extended Position-Based Dynamics (XPBD) soft-body physics solver and analytic bone substrate built in Unity/C# for real-time anatomical tissue simulation, inspired by Houdini's muscle and tissue simulation workflows. Rather than interpolating pre-authored blend shapes, the system couples soft tissue meshes to rigid, smooth-unioned bone proxies through tiered distance, tetrahedral volume, and sliding surface-contact constraints in a Burst-ready structure-of-arrays layout.

## Demo

| Knee Contact (`KneeContact.unity`) | Multi-Scale Blob Drop (`XpbdBlobTest.unity`) |
|---|---|
| ![Soft-tissue pad sliding over analytic knee bones](docs/media/knee-contact.gif) | ![Multi-scale XPBD soft-body drop comparison](docs/media/xpbd-blob-test.gif) |

<details>
<summary>Analytic Knee Substrate (<code>KneeBonesAnalytic.unity</code>)</summary>

![Analytic knee bone substrate (femur, tibia, patella)](docs/media/knee-bones.png)

</details>

## Architecture Map

The core simulation lives in the `CharacterCreator.Physics` assembly (`Assets/Physics/`), structured as plain structs and static functions with zero per-step allocations:

- **`Assets/Physics/Core/`** — Solver loop, materials, and constraint projections:
  - `XpbdWorld.cs` — Structure-of-arrays particle state (`x`, `prev`, `v`, `w`), constraint buffers, and substep loop (`Step()`).
  - `Constraints.cs` — XPBD projections (`ProjectDistance`, `ProjectTet`, `ProjectContact`), joint multi-tier solving (`SolveTiers`), position-level Coulomb contact friction (`ContactFriction`), and post-solve Rayleigh velocity damping.
  - `TierCurve.cs`, `TissueMaterial.cs`, `ContactMaterial.cs` — Strain-authored multi-tier compliance curves (`α = R² / (M · V)`) and tissue/interface parameter definitions.
- **`Assets/Physics/Substrate/`** — Analytic rigid bone geometry and closest-surface queries:
  - `AnalyticBones.cs` — Smooth-union signed distance fields over rounded-convex primitives (`Sphere`, `Capsule`, `RoundedCylinder`, `RoundedPrism`) with surface-walk refinement, piece IDs, and piece masks.
  - `KneeBones.cs` — Parametric analytic knee rig (femur, tibia, patella) and joint kinematics.
  - `BonePieces.cs`, `Planes.cs`, `SurfaceSample.cs` — Closed-form piece evaluators, plane substrates, and the shared `SurfaceSample` / `Substrates` query contract.
- **`Assets/Physics/Build/`** — Procedural asset & solver builders:
  - `XpbdWorldBuilder.cs`, `AnalyticBoneSetBuilder.cs`, `BoxTetMesher.cs`, `TetMesh.cs`, `SurfaceNets.cs` — Tetrahedral mesh generation, mass lumping, bone set construction, and Surface Nets surface extraction for visualization.
- **`Assets/Physics/Tests/`** — EditMode NUnit verification and benchmark suite (`CharacterCreator.Physics.Tests`), plus `TestLauncher.cs` and `TestOutput.cs` for headless file-logged test runs.

## Verification & Benchmarks

The solver and substrate are backed by an automated Unity EditMode test suite (`Assets/Physics/Tests/`) with deterministic, locale-invariant measurement logs recorded under `outputs/`:

- **`outputs/4b-1/`** — Core XPBD invariants: single-spring analytical match, zero tet inversion under squash, tier continuity, post-solve velocity damping rest-shape preservation, and substep/resolution convergence.
- **`outputs/4b-2/`** — Analytic bone substrate verification: brute-force reference comparisons across every primitive and whole knee, smooth-union valley normal continuity, piece-mask isolation, flexion invariance, joint clearances, and per-piece/per-bone query timings.
- **`outputs/4b-2b/`** — Surface-contact verification: one-sided vs. two-sided contact curves, Coulomb friction angle hold/slide behavior, stacked multi-tier equilibrium, pad stability on the femur valley/shaft/underside, and contact query/update cost measurements (`34 passed, 0 failed, 0 skipped` in `outputs/4b-2b/test_summary.txt`).

## Development Workflow

This project was developed using a spec-driven, AI-assisted engineering workflow combining **Claude Code**—connected to the live Unity Editor via **Unity-MCP** (`com.ivanmurzak.unity.mcp`, omitted from this repository to keep dependencies minimal)—with living design documentation (`docs/GDD.md`, `docs/TDD_MODEL_AND_PHYSICS.md`, `docs/WORK_PLAN.md`) and automated verification tests. Architectural decisions and mathematical derivations are specified in the TDD before implementation, then validated against analytical baselines and brute-force reference checks logged to `outputs/`.

## How to Run

1. **Unity Version:** Open `CharacterCreator/` in **Unity `6000.6.0f1`** (see `ProjectSettings/ProjectVersion.txt`).
2. **Demo Scenes:** Open any scene under `Assets/Physics/Demo/` and press **Play**:
   - `Assets/Physics/Demo/KneeContact.unity` — Soft-tissue pad on analytic knee bones.
   - `Assets/Physics/Demo/XpbdBlobTest.unity` — Soft-body drop and scale-comparison scene.
   - `Assets/Physics/Demo/KneeBonesAnalytic.unity` — Interactive analytic knee rig and Surface Nets mesh viewer.
3. **Test Runner:** Open **Window → General → Test Runner**, select the **EditMode** tab, and run the `CharacterCreator.Physics.Tests` suite (note: full resolution/substep convergence benchmarks take ~20+ minutes; individual unit suites complete in seconds).

## License

MIT License — see [LICENSE](LICENSE).
