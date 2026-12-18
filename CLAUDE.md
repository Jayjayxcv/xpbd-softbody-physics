# CharacterCreator

## Project Overview
A procedural character creator for a video game in which the player adjusts sliders to define their character's body, and the character's visible shape is computed from those parameters in real time. The system is physically grounded — the character has a skeleton with adjustable bone lengths, muscle groups with adjustable volume attached to those bones, and a fat layer with adjustable total amount and regional distribution sitting over the muscles. These three layers are simulated using Position-Based Dynamics (PBD).

**Project Type:** Game Project  
**Created:** 2026-04-12  
**Developer:** ultherinor  
**Status:** Early Development — roadmap steps 1 (bone anchors) and 2 (inter-layer attachment) validated 2026-09-12 (step 2 on straight geometry only; its generality is narrower than first written — see the design brief §5.6). Active prototype: `KneeBonesV1` (knee bone scaffold for the step 4 vertical slice; slice joint is the KNEE, hip second). **A rework of the model and physics design is in review** — `docs/TDD_MODEL_AND_PHYSICS.md` (v0.9). Items tagged *Accepted* are decided; *Proposed* items await a re-read (list in its §14). **Step 4b-1, the XPBD solver core, was built 2026-10-03** in `Assets/Physics/`. **Step 4b-2, the substrate contract and the analytic knee bones, was built 2026-10-09** in `Assets/Physics/Substrate/` (scene `Assets/Physics/Demo/KneeBonesAnalytic.unity`; `KneeBonesV1` now only drives the pose). **Scene units are metres** (1 unit = 1 m) from 4b-2 on. **Step 4b-2b, the surface-contact constraint, was built 2026-10-10** (`Xpbd.ProjectContact` in `Assets/Physics/Core/`; scene `Assets/Physics/Demo/KneeContact.unity`; the temporary `FloorPlane` is gone, a floor is a plane substrate). Next build step: 4b-3, mesh surfaces and walking, a pair step (`docs/WORK_PLAN.md`). The brief it was built from is archived at `archive/DESIGN_BRIEF_2026-09-18.md`.

> Full plan — concept, success criteria, roadmap, open design questions → `docs/GDD.md`
> Step-by-step work plan — what, how, done-when, who (you / Claude / pair), session, model → `docs/WORK_PLAN.md`

---

## Game Specifications

### Core Info
- **Genre:** Character creator / simulation tool
- **Engine:** Unity 6000.6.0f1
- **Language:** C#
- **Target Platform:** PC
- **Scope:** Small-scale interactive simulation (2–3 characters in a single room)
- **Style:** Anime-style fantasy

### What the Player Does
Adjusts sliders across three independent layers:
- **Skeleton layer** — per-bone length sliders (proportions)
- **Muscle layer** — per-muscle-group volume sliders (body composition)
- **Fat layer** — total fat amount + regional distribution (belly, hips, chest, limbs, face)

A live PBD solve gives real-time feedback as sliders are dragged, with secondary motion in soft tissue.

### Character Anatomy Layers
```
Skeleton (bone lengths/proportions)
  └─ Muscle groups (soft bodies, per-group, fiber direction constraints)
       └─ Fat layer (soft body, regional distribution)
            └─ Skin (membrane constraints on fat's outer surface; shares its particles)
                 └─ Cloth (future — sits on skin shell)
                 └─ Detail attachments (horns: rigid, bone-attached · tails/wings/kemonomimi ears: need their own physics)
```

---
## Architecture Decisions (Summary)

*Terse snapshot. Full table with rationale → `docs/GDD.md` §4; full history → `conversation_history/decisions_log.md`.*

| Decision | Choice | Rationale |
|----------|--------|-----------|
| Physics solver | **XPBD with substeps** *(accepted 2026-09-26, from step 4b)* | Compliance keeps material feel independent of substep count and body scale; switching cost was zero since all prior tuning was on abandoned prototypes |
| Soft body structure | Independent soft body per muscle group | Fiber direction maps naturally onto per-muscle objects |
| Skin mesh approach | **Membrane constraints on fat's outer-surface particles** *(accepted 2026-10-02; was a geometric shell)* | Skin barely slides on fat, so they share particles; adds no particles, gives real stretch resistance |
| Tissue boundaries | **Sliding surface constraints, tethering as a per-region property** *(revised 2026-09-11; replaced shared boundary particles)* | Shared vertices can't slide relative to each other, which contradicts anatomy — fascia exists so layers slide |
| Layer coupling | Single point-triangle constraint spanning both layers, barycentric correction | Two-way by construction; inner-layer dominance falls out of the mass ratio |
| Bone representation | Rigid proxy geometry, **no particles**. *How* is **open**: analytic rounded-convex unions (built 4b-2) vs rigid triangle meshes (4b-3/4), compared in step 4b — TDD §4.1 | Bone is the only rigid thing; removes bone-particle interpenetration at joints entirely |
| Anatomy simplification | Ligament → rig joint limits · cartilage → articular contact property · tendon → per-region tether flag | Cut by silhouette contribution: simulate what drives the visible surface |
| Parameter change method | Update rest state, re-solve | **Confirmed live 2026-09-12.** Solver drives to new equilibrium; no particle moved directly |
| Base mesh | Topology **fixed while simulating**; changes only at explicit rebuild events with state transfer *(refined 2026-10-02)* | Resolution tiers for fat layers and muscle rings, picked by a macro control (TDD §2.5). Unity-generated vs. externally authored still open |

---

## Technical Notes

### Constraint Types Needed (XPBD)
- Distance constraints (structural connections)
- Volume constraints (prevent collapse of muscle/fat layer)
- **Range bounds on every constraint** *(accepted 2026-09-26)* — `C = 0` while `d_min ≤ d ≤ d_max`; equality is the case `d_min = d_max`. A tiered response curve (stacked ranges, hard outer limit) is proposed. Covers joint-region flesh (no single rest state is correct both straight and bent), "never invert" as a positive volume floor, and skin's tension/compression asymmetry
- Collision = the same surface-contact constraint with a broad-phase pairing and no upper bound *(accepted 2026-09-26)*. Constraint built at step 4b-2b; pairing (discovery) at step 3 and 4g
- **Surface contact (built 2026-10-10, 4b-2b)** — `Xpbd.ProjectContact`: the distance update with its direction supplied by the substrate query. A particle is told which body it slides on. **An interface has a thickness t and a modulus M** (`ContactMaterial`; default 1 mm, 100 kPa, hard limits at ±50%, rest exactly on the surface), so compliance is the usual rule with R = t, V = area·t. **Two-sided vs one-sided is only the curve's upper bound.** **Friction is a position correction applied with each contact** (`Xpbd.ContactFriction`, Coulomb, one μ), never in the velocity pass: there it cannot hold a particle on a slope. Proved on rigid substrates only; the correction shared with a soft surface's particles is written and untested until 4b-3
- **A constraint's tiers are solved together** *(accepted 2026-10-10)* — `Xpbd.SolveTiers`, for distance and contact. Taken one after another, two stacked soft tiers settled 12% off the authored curve at 4 substeps; together, 0.002%. Volume still takes its tiers in turn
- **Surface query (substrate contract)** *(built 2026-10-09)* — `Substrate.Sample` / `AnalyticBones.Sample`: nearest point, outward normal, signed distance, piece id, with a piece mask. Plain structs and static functions, no interface, so it stays Burst-ready. Accurate to 0.00004 mm within 2 mm of the surface; a smooth-union value alone is NOT a true distance
- Sliding surface constraints + per-region tethers (inter-layer attachment). **Tethers are mandatory on every layer** — a sliding constraint restrains only the normal, so an untethered layer is dragged off by gravity. **Tether a row of particles at a body's ends, never one particle** (measured 2026-10-09: one string on one node of soft tissue crushed the next tet and pushed the node 1.2 mm into the bone). The tether system itself is still to build (4b-5, 4c); `ContactScenario.AddTemporaryTether` is test scaffolding
- **Compliance per element: α = R²/(M·V)** (rest value, modulus, represented volume); tier bounds authored as strain; mass lumped from tets *(validated 2026-10-03)*
- **Damping: stiffness-proportional, one relaxation time τ per tissue, in a velocity pass after the position solve** — in the position update it shifted rest shape by up to 55% *(accepted 2026-10-03)*
- **Hard volume floors are re-projected after contacts** — inversion is zero-tolerance, clipping small-tolerance *(accepted 2026-10-03)*
- Solver code: `Assets/Physics/` (assembly `CharacterCreator.Physics`, tests in `Assets/Physics/Tests/`, results in `outputs/<step>/`). Run slow tests with `TestLauncher.RunAsync(step, testClass)`; after a visual read, stop play mode and save the open scene first. Visual-read overlay: `XpbdDebugLines` (particles, strain-coloured edges, inverted tets, a stub per contact coloured by its gap). For judging motion by eye, draw after every substep as `XpbdContactDemo` does

### Performance Targets
- 3,000–15,000 simulated vertices total (1,000–5,000 per character)
- N XPBD substeps per 30 Hz step, one iteration each. N is a cost knob that does not change material feel **only once h·√(modulus/ρ)/element size ≲ 1** for the stiffest tissue (measured 2026-10-03: default jelly 12% softer at 4 substeps, 3% at 8, 1% at 16). Stiff volume and small elements raise the N needed — TDD §3.5
- Plain C# solve measured at ~290 ns per constraint update in the editor (no Burst yet). Analytic bone query: 200–370 ns per simple piece, 1,530 ns for the shin crest prism, 4.3 µs to ask all three knee bones. One contact: about 170 ns for the update and 150 ns for friction, plus the query, which is 76% of the total on the femur and 94% on the tibia. Solving tiers together added about 85 ns per distance or contact update; tighten at 4c-4
- **At knee scale small cells bite:** with 6 mm cells the 4b-1 jelly (K = 1.2 MPa) would need about 190 substeps; the 4b-2b test pad used 3 kPa, K/E 10 at 32. Input to the 4c-4 budget
- Physics at 30 Hz, rendering at 60 fps
- Start CPU; add GPU compute shaders if needed
- Note: iteration count was measured **irrelevant** to the joint-inversion failure (12 vs 40 identical) — don't reach for it as a fix

### Open Questions

> **Live list → `docs/GDD.md` §7.** Do not treat the summary below as complete.

Nearest-term: bone representation (4b comparison) · joint envelope (4b visual read) · attachment map authoring · muscle group definitions · fiber direction authoring · fat distribution model · self-collision strategy. Full list with options: `archive/DESIGN_BRIEF_2026-09-18.md` §7 (historical); the rework's proposed answers and remaining opens: `docs/TDD_MODEL_AND_PHYSICS.md` §13.

---

## File Structure

- **inputs/**: Reference art, anatomy references, design docs, imported assets
- **outputs/**: Builds, screenshots, exported packages
- **scripts/**: Build automation, asset pipeline tools, dev utilities
- **docs/**: GDD, mechanic specs, implementation notes, meeting notes
- **conversation_history/**: Claude Code session logs, decisions log, task tracking
- **archive/**: Old builds, deprecated systems, cut approaches

---

## Active Agents
- @ProjectManager — task tracking and priorities
- @claude-code-expert — Claude Code and Unity integration help
- @presentation-architect — devlog slides, pitch decks

## Project Management and Task Tracking

This project uses **ProjectManager tracking files** located in `conversation_history/`:

### conversation_history/TODO.md
- **When to use:** Read at session start to see active tasks and priorities
- Update task status as you work ([ ] → [/] → [x])
- Add new tasks discovered during work

### conversation_history/PROJECT.md
- **When to use:** Check project status, phase, and goals
- Update when milestones are reached

### conversation_history/ARCHIVE.md
- **When to use:** Archive completed tasks with details
- Review project history and velocity

**Best Practice:** Always read `conversation_history/TODO.md` at session start.

## Session Start Checklist

Run through this at the start of every session, before starting work:

1. **Read `conversation_history/TODO.md`** for active tasks and priorities.
2. **If picking up after a gap,** skim `conversation_history/PROJECT.md` for phase/status, and `docs/GDD.md` if the session touches any design decision (roadmap, success criteria, open questions).
3. **If the session needs live Unity/MCP access:** make sure the Unity Editor is already open *before* starting the session — the MCP connection is dialed once at session start from `.mcp.json` and does not hot-reconnect if Unity wasn't running yet. After starting, confirm the `ai-game-developer` MCP connector actually shows connected rather than assuming it did.
4. **Run `git status`.** Unity dirties several `ProjectSettings`/`Packages` files just from opening the project — review before assuming nothing changed, and commit periodically rather than letting it accumulate indefinitely.
