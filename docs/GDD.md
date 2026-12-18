# CharacterCreator — Game Design Document

*Living design doc. Companion to [CLAUDE.md](../CLAUDE.md) (terse technical quick-reference) and [conversation_history/](../conversation_history/) (task tracking, decision log, session archive).*

---

## 1. Concept

CharacterCreator is a procedural, anime-style fantasy character creator. Blend shapes — the industry-standard approach — only interpolate between pre-authored extremes, so any given character is ultimately a blend of what an artist already sculpted. This project instead adjusts sliders across three independent physical layers — skeleton (bone lengths), muscle (per-group volume), and fat (total amount + regional distribution) — and computes the character's visible shape live from those parameters via a layered Position-Based Dynamics (PBD) simulation. That makes every parameter combination a valid, physically-consistent result, continuous rather than limited to pre-authored extremes. A skin mesh smooths over the simulated tissue.

This is explicitly a prototype / technical R&D project, not a shipping product. Real-time full-body PBD character deformation isn't yet standard practice in shipped games — the goal here is to find out whether it's viable, not to ship it. If it works well, the intent is to use the resulting system as a component in another game, rather than release CharacterCreator itself.

## 2. Goals & Success Criteria

**Primary goal:** a working layered PBD body system where all three layers (skeleton, muscle, fat) respond live to slider input, for at least one fully-parameterized character.

**Success criteria — this project is "done" when:**

1. **The skin layer never deforms unnaturally, including while animated/posed.** Concretely: no clipping, tearing, or collapse at any slider setting within the target range — checked in a static neutral pose *and* under animation, not just at rest. Some pinching near joints is expected and correct — deformation has to pinch somewhere to articulate — the bar is that it doesn't pinch *excessively* or *implausibly*.
2. **The full fantasy-humanoid body range works.** From large ogres to tiny fairies, and anything conventionally humanoid in between, without needing manual per-body-type correction. Where exactly that boundary falls is intentionally left loose for now — it depends on the visual style, which isn't locked down yet.
3. **Performance is a secondary concern for this demo.** A comfortable framerate is a nice-to-have, not a requirement — the bar is simply that it's *usable* (interactive, not a slideshow).

**"Done" means the success criteria above are met.** At that point, the project reassesses whether to keep pushing scope (see [Out of Scope / Future](#8-out-of-scope--future)) or stop.

## 3. Scope

| | |
|---|---|
| Engine | Unity 6000.6.0f1 |
| Language | C# |
| Platform | PC |
| Scale | 2–3 characters, single room |
| Art style | Anime-style fantasy |
| Body type range | Full fantasy-humanoid spectrum — from large ogres to tiny fairies, and anything conventionally humanoid in between (see [Success Criteria](#2-goals--success-criteria)) |

Explicitly out of scope for now: cloth, non-humanoid anatomy, multiplayer/networking, any platform other than PC. See [Out of Scope / Future](#8-out-of-scope--future).

## 4. Architecture

```
Skeleton (bone lengths/proportions)
  └─ Muscle groups (soft bodies, per-group, fiber direction constraints)
       └─ Fat layer (soft body, regional distribution)
            └─ Skin (membrane constraints on fat's outer surface; shares its particles)
                 └─ Cloth (future — sits on skin shell)
                 └─ Detail attachments (horns: rigid, bone-attached · tails/wings/kemonomimi ears: need their own physics)
```

**Solver:** Extended Position-Based Dynamics (XPBD) with substeps, adopted 2026-09-26 (see [TDD](TDD_MODEL_AND_PHYSICS.md) §3.1). The PBD family was originally chosen over mass-spring (unstable, poor volume preservation), XPBD (more accurate but more complex), FEM (most accurate but too expensive), shape matching (too limited), and projective dynamics (harder to implement than PBD) for being unconditionally stable and extensible. Full rationale in [decisions_log.md](../conversation_history/decisions_log.md).

**Key architectural decisions:**

| Decision | Choice | Rationale |
|---|---|---|
| Soft body structure | Independent soft body per muscle group | Fiber direction maps naturally onto per-muscle objects rather than a unified grid |
| Skin mesh approach | **Membrane constraints on fat's outer-surface particles** *(2026-10-02; was a geometric shell)* | Skin barely slides on fat, so they share particles; a membrane on existing points adds no particles, which removes the original cost reason for a shell, and gives real stretch resistance |
| Tissue boundaries | **Sliding surface constraints, with tethering as a per-region property** (revised 2026-09-11; was shared boundary particles) | Shared vertices cannot slide relative to each other, which contradicts anatomy — fascia exists so muscle, fat and skin slide over one another. The original decision was a shared-particles-vs-collision binary that rejected collision on cost; sliding constraints are a third option it never considered, and skip broad-phase entirely since a permanent interface's surface pairing is known in advance. |
| Layer coupling | Single point-triangle constraint spanning both layers, corrections distributed barycentrically | Two-way by construction, and the same 4-particle cost class as the existing tetrahedral volume constraints. Inner-layer dominance falls out of the mass ratio rather than being hard-coded. |
| Bone representation | Rigid proxy geometry, no particles. *How* it is represented was **reopened 2026-09-18**: analytic rounded-convex unions vs rigid triangle meshes, compared in step 4b (TDD §4.1). The 2026-09-12 refinement below is the history of that question | Bone is the only rigid thing in the system, so exact analytic or baked queries are available. Removes the bone-particle interpenetration failure at joints entirely rather than patching it. The binary broke on the first real bone: a femur is a long capsule shaft **and** an irregular articular end, not one or the other. `SoftbodyLimbV2` already composes several primitives per bone and picks the nearest by surface distance. Unions stay exact and analytic — no SDF resolution question, no thin-feature loss — and still scale correctly, which was the original reason for splitting long from irregular. |
| Anatomy simplification | Ligament → rig joint limits · cartilage → articular contact property · tendon → per-region tether flag | Cut by silhouette contribution: simulate what drives the visible surface, express the rest as a rig constraint or attachment property. None of the three is visible or contributes shape. |
| Parameter changes | Update rest state, re-solve | Solver drives to new equilibrium rather than resetting the simulation |
| Base mesh | Topology fixed while simulating; changes only at explicit rebuild events with state transfer *(refined 2026-10-02)* | Settled: no per-frame remeshing. Resolution tiers for fat layers and muscle rings, picked by a macro control, rebuild the affected bodies with interpolated state (TDD §2.5). Open: how the base mesh itself is produced — generated in Unity from pre-defined topology parameters, vs. authored externally and imported/modified. Leaning toward Unity-generated, with loop/subdivision density possibly scaling by character size for detail. See [Design Questions](#7-design-questions). |

**Deeper technical planning** — muscle group definitions (including what bones need to be represented), fiber direction methodology, and similar implementation-level design — is deliberately kept out of this document to avoid bloating it. That work now lives in [TDD_MODEL_AND_PHYSICS.md](TDD_MODEL_AND_PHYSICS.md) (draft v0.1, 2026-09-18). Its *Proposed* items await the developer's decision; once accepted they are recorded in the decisions log and summarised here.

## 5. Current Status

*Last verified: 2026-09-12, via live Unity MCP play-mode testing.*

- Active prototype: **`KneeBonesV1`** — the step 4a knee bone scaffold, live in `Assets/Scenes/SampleScene.unity`. Bones only: femur (shaft capsule + condyle cylinder on the flexion axis), tibia (shaft capsule + plateau capsule), patella (kinematic helper), joint limits, and a `ClosestSurface` union query for step 4b's contact framework to build on. Measured across the full ROM: shafts never interpenetrate (worst 0.0355 at 140°), articular gap constant at the cartilage parameter, limits clamp at both ends.
- `SoftbodyLayersV1` — the step 2 validation prototype (straight segment, independent muscle and fat bodies, point-triangle coupling, no joint). Disabled now that the knee scaffold is the front line, not deleted.
- **Steps 1 and 2 both validated.** Bone anchors are kinematic, driven by bone Transforms. Inter-layer attachment is sliding surface constraints with tethering, two-way barycentric coupling, and rigid bone proxies carrying no particles at all. Measured on straight geometry through a 43% muscle bulge: gap error 0.005 against a 0.03 rest gap, zero penetration, zero inversions, and slide that scales with the driver rather than reading as noise.
- **Parameter changes confirmed working as specified.** Muscle bulge is driven by rescaling the rest state and letting the solver reach a new equilibrium — no particle is moved directly. Measured belly radius tracks the parameter exactly, which is the first live confirmation of the path every slider in the finished system will use.
- Parked prototypes: `SoftbodyLimbV2` (two-bone limb, sliding attachment, joint cylinder), `SoftbodyLimbV1` (kinematic anchors), `SoftbodyCylinderV1`, and the earlier spheres and grids — all disabled rather than deleted; see [ARCHIVE.md](../conversation_history/ARCHIVE.md) and [decisions_log.md](../conversation_history/decisions_log.md).
- **In progress:** **step 4b** — the contact framework on the knee bones, in XPBD, including the bone-representation comparison ([TDD](TDD_MODEL_AND_PHYSICS.md) §12). Built so far, in `Assets/Physics/` (*added 2026-10-10*): 4b-1 the XPBD solver core, 4b-2 the substrate contract and the analytic knee bones, 4b-2b the surface-contact constraint. Next is 4b-3, mesh surfaces and walking ([WORK_PLAN](WORK_PLAN.md) §3). Knee muscles follow at 4c; step 3 (synthetic collision) runs after 4b.
- Engine: Unity 6000.6.0f1.

## 6. Roadmap

Not date-based — a known sequence of milestones toward the [success criteria](#2-goals--success-criteria), each unblocking the next. Deliberately kept to one or two lines per step: *what* and *why it's next*, not how it went. Outcomes and measurements live in [ARCHIVE.md](../conversation_history/ARCHIVE.md), design reasoning in [decisions_log.md](../conversation_history/decisions_log.md), and current task state in [TODO.md](../conversation_history/TODO.md).

**Restructured 2026-09-12 around a vertical slice.** The previous roadmap split joint modelling, muscle groups, fiber direction and fat distribution into four sequential steps, but they are not separable: joints can't be modelled without discrete muscles, muscles can't be validated without a joint to flex, fiber directions want real muscles to sit on, and fat wants something underneath it. Step 4 below does all four *at one joint* and proves the vertical slice end-to-end; step 5 then repeats the now-known pattern across the body. Numbering changed — old steps 3–8 are now 3–6.

1. ✅ **Decide bone anchor approach** *(2026-09-10)* — kinematic anchors driven by bone Transforms, not stiffness-only internal constraints.
2. ✅ **Decide the inter-layer attachment mechanism** *(decided 2026-09-11, validated 2026-09-12)* — sliding surface constraints with per-region tethering, two-way point-triangle coupling, over rigid bone proxies carrying no particles. Covers the whole bone→muscle→fat→skin stack, since it is one question. Validated on straight geometry only; fat↔skin remains untested because no skin layer exists.
**Revised 2026-09-26** after the first review of [TDD_MODEL_AND_PHYSICS.md](TDD_MODEL_AND_PHYSICS.md) (§12 there): a contact-framework step inserted as 4b, a skin step added as 4h, and step 3 split. Old 4b–4f are now 4c–4g.

3. **De-risk collision on synthetic geometry** — the half that needs no joint. Two cases: two free blobs, and a kinematically-driven blob against a free one. **Runs after 4b** and reuses its contact constraint, since a collision is the same constraint with its pairing found by a broad phase. The third case, kinematic blob against a rigid body, needs bones that physics can push back and **moved to step 7**. *(Joint-region tissue contact is step 4g — it needs a joint to exist.)*
4. **Vertical slice — one joint, modelled properly.** The core proof of concept: a single joint with real discrete muscles, fiber directions, fat and contact, working end-to-end. Sub-steps, roughly in order but expected to iterate against each other:
   - ✅ **4a. Pick the slice joint and its bones** *(decided and BUILT 2026-09-12 — `KneeBonesV1`, live in SampleScene)* — **the knee**, with the hip as the intended second slice: they share the femur, so the hip inherits the femur proxy and every attachment placed on it. Bones: femur (capsule shaft + condyle cylinder on the flexion axis), tibia (capsule shaft + wider proximal segment for the plateau), patella (kinematic helper driven by flexion angle), fibula skipped. Slice extends from a proximal femur stub to the upper tibia — no pelvis. Measured across the full ROM: shafts never interpenetrate (worst 0.0355 at 140°), articular gap exactly constant, joint limits clamp at both ends.
   - **4b. Contact framework on the knee bones, in XPBD** *(added 2026-09-26)* — the general sliding problem the sleeve prototypes never solved, built once before any muscle: the substrate contract, range bounds on every constraint, surface walking, junction hand-off. Includes the **bone-representation comparison** (analytic rounded-convex unions vs rigid triangle meshes behind the same query) and the proposed joint-line overlap. Validated with a passive test blob sliding over the knee through its range. Solver data kept Burst-ready.
   - **4c. Define the muscle groups crossing that joint** — as *discrete bodies pinned at origin and insertion*, not a continuous sleeve. This is the structural fix the 2026-09-12 joint post-mortem identified: a real muscle cannot migrate circumferentially because its attachments prevent it. Each group needs a depth index and tether relationships alongside its shape. Proposed merged set in TDD §6.5. Profile the plain C# solve afterwards.
   - **4d. Fiber directions on those muscles** — decided 2026-10-02: generated from origin to insertion first, hand overrides where that fails. Tried on real muscles rather than in the abstract.
   - **4e. Joint representation** — largely absorbed by 4a (joint limits, patella) and 4b (joint-line treatment). What remains is verifying muscles cross the joint cleanly and joint-region flesh held by range constraints.
   - **4f. Fat over the slice** — enough of the fat layer to cover the joint and respond to a fat slider. Note **fat rolls are not sculpted**: a thick fat layer under gravity sags smoothly and never creases on its own, so folds emerge from volume plus authored anchor lines, which makes the tether map part of this step's design surface.
   - **4g. Joint-region tissue contact** — where a closing joint brings two segments' surfaces together, tissue between them must press and bulge outward rather than invert. Same contact constraint as step 3, but needs the joint.
   - **4h. Skin over the slice** *(added 2026-09-26)* — success criterion 1 is judged on the skin, so the slice must include it. Decided form: membrane constraints on fat's outer surface (TDD §8).
   - **Exit criterion:** the slice flexes through its full anatomical range with no inversion or penetration, *and* responds correctly to muscle-volume and fat sliders, *with skin present*. Proposed operational form in TDD §10.2. That is the proof of concept the whole project rests on.
5. **Generalize outward** — with the pattern proven, repeat it across the body: model the remaining joints, define the remaining muscle groups, settle the full bone set that needs representing, and work out the whole-body fat distribution model (linear blend between regional presets vs. a more principled anatomical model). Breadth rather than novelty; the hard design questions were answered at step 4.
6. **Build the first test character** — one articulated multi-limb body assembled in sequence: skeleton → muscle groups → fat → skin. First time all layers exist together on a connected rig, and the first point real armature bones replace placeholder Transforms. The anchor mechanism is already rig-agnostic, but **geometry generation has to invert**: bone positions must define segment length and axis, rather than parameters defining geometry with bones placed to match.
7. **Test self-collision and overall stability** on the assembled character, under animation as well as at rest. Mostly validation — collision was integrated at steps 3 and 4g. One implementation item moved here from step 3: bones that physics can push back from their animation targets, and the kinematic-blob-vs-rigid-body case that needs them.
8. **Validate across body-type extremes** (ogre to fairy), static and animated — the direct test of success criteria #1 and #2.
9. **Extreme anatomy attachments** — horns are rigid and bone-attached; tails, wings and kemonomimi ears need their own physics. Layered in once the core body holds at extremes.
10. **Success criteria met → reassess.** Continue into [Out of Scope / Future](#8-out-of-scope--future) work, or stop.

**Known risk in this structure:** a vertical slice at a *hinge* proves the discrete-muscle, fiber, fat and contact machinery, but ball joints (shoulder, hip) differ in kind rather than degree — three rotational DOF, muscles whose moment arm direction changes through the range, and no single rotation axis to build an invariant articular surface on, which is what `SoftbodyLimbV2`'s joint cylinder relied on. Step 5 is therefore not uniform effort, and a second slice at a ball joint may be needed before going wide.

## 7. Design Questions

Rationale for every entry lives in [decisions_log.md](../conversation_history/decisions_log.md); these are one-line summaries.

### Resolved

- ✅ **Bone anchor approach** *(2026-09-10)* — kinematic anchors driven by bone Transforms, not stiffness-only constraints. Soft anchors (finite mass, stiff pull to target) beat hard `invMass=0` at extremes.
- ✅ **Inter-layer attachment** *(2026-09-12)* — sliding surface constraints with tethering as a per-region property, coupled two-way by point-triangle constraints. Supersedes the 2026-04-12 shared-boundary-particle choice, which rigidly coupled layers and contradicted anatomy.
- ✅ **Anatomical simplification** *(2026-09-11)* — three simulated tissues plus a skin surface. Ligament dissolves into rig joint limits, cartilage into an articular contact property, tendon into a tether flag on the muscle↔bone interface.
- ✅ **Bone as rigid proxy** *(2026-09-11)* — rigid geometry with no particles. *How* the geometry is represented was reopened 2026-09-18; see Open below.
- ✅ **Muscle↔muscle interaction** *(2026-09-11)* — a depth index where muscles stack and tethers where they sit side-by-side in a compartment. No runtime collision needed.
- ✅ **Solver formulation: XPBD with substeps** *(2026-09-26)* — adopted at step 4b. The reason to defer was re-tuning cost, which was zero because all tuning so far was on abandoned prototypes. Compliance keeps material feel independent of substep count.
- ✅ **One contact constraint on one substrate contract** *(2026-09-26)* — every sliding interface and every collision is the same point-to-surface constraint; tissue code never assumes a bone axis or a single underlying body. Detail in [TDD](TDD_MODEL_AND_PHYSICS.md) §5.
- ✅ **Range bounds on every constraint** *(2026-09-26)* — the deadzone idea as a field on every constraint type rather than a separate type. A tiered response curve on top of it is proposed (TDD §1.2).
- ✅ **Skin: membrane constraints on fat's outer surface** *(2026-10-02)* — skin barely slides on fat anatomically, so the two share particles; skin adds stretch, area and bending constraints with a J-shaped response. Replaces the 2026-04 geometric shell, whose reason was cost against volumetric skin. Built at step 4h.
- ✅ **Fiber direction authoring** *(2026-10-02)* — generated from origin to insertion first, hand overrides where that fails.
- ✅ **Joint line** *(2026-10-02)* — the socket side is enlarged to overlap the round side, so there is no crevice; the intersection line is where sliding tissue is handed across. The round side must be rotationally symmetric about the joint axis. Joint limits stay mandatory. TDD §4.3.

### Open

- **Condyle cylinder fidelity** — the knee’s instant centre of rotation genuinely migrates (condyle radius decreases posteriorly), so a fixed-axis cylinder is an approximation. Expected fine at game grade; recorded so that popping late in flexion at step 4e is checked here first rather than rediscovered.

- **Tether/slide map authoring** — at what granularity, through what tool? The knee slice is authored in code and the Inspector; whether a dedicated editor window is worth building is deferred to step 5 (TDD §9.2). Load-bearing beyond physics: the same map decides where tendons attach, where skin anchors down, and therefore where fat rolls form.
- **Fat's mixed substrate** — muscle is discrete bodies, so fat's inner surface meets bare bone at shins, elbows, clavicles and knuckles. Most visible on thin characters.
- **Bone geometry representation** — analytic rounded-convex unions vs rigid triangle meshes on the same walking code as tissue. To be settled by a side-by-side comparison inside step 4b. TDD §4.1.
- **Joint envelope** — whether the enlarged socket is enough to stand in for the joint capsule and menisci. Order agreed 2026-10-02: enlarged socket, then helper cuff, then soft capsule; a combined mesh with painted weights is a recorded extra. Settled by the visual read in the 4b test (TDD §4.3).
- **Muscle groups** — what set reads as anatomically correct across the fantasy-humanoid range, and which bones are needed to support them. Split: the groups crossing the slice joint are step 4c (proposed merged set in TDD §6.5), the rest are step 5.
- **Fat distribution model** — linear blend between regional presets, or a more principled anatomical model. Split: enough fat to cover the slice is step 4f, the whole-body model is step 5. Proposed direction: independent regions bounded by their neighbours, scaled by an overall slider (TDD §7.4).
- **Base mesh authoring** — Unity-generated from topology parameters, or authored externally. Leaning Unity-generated. Decided 2026-10-02: resolution follows tissue thickness through tiers picked by a macro control, with rebuild and state transfer between tiers (TDD §2.5).
- **Self-collision strategy** — detection and resolution approach (e.g. spatial hashing), including whether a kinematic anchor can be resisted at all. Uses the step 4b contact constraint with a broad-phase pairing; exercised at step 3 (synthetic cases) and 4g (joint-region contact), after which it is framework rather than a later integration.
- **Non-rigid attachment physics** — tails, wings and kemonomimi ears need their own physics, unlike rigid bone-attached horns. Lighter secondary-motion system vs. full PBD undecided.

## 8. Out of Scope / Future

Explicitly deferred until *after* success criteria are met — i.e., part of "keep pushing" rather than "done":

- **Cloth simulation** — would sit on the skin shell using the same PBD framework; open question whether it needs awareness of the tissue layers beneath. **Note the dependency running the other way:** if skin is built as a simulated membrane rather than a geometric shell, most of a cloth solver comes with it — thin surface, in-plane stretch constraints, bending via dihedral angles, the same stretch-stiff/compression-free asymmetry, sliding over a body beneath, area rather than volume conservation. That materially changes cloth's cost, so the skin decision in [Design Questions](#7-design-questions) should be made knowing it.
- **GPU compute shader acceleration** — only relevant if the CPU implementation can't hit interactive performance; low priority given performance is explicitly a secondary concern (see [Success Criteria](#2-goals--success-criteria)).
- Anything not required to hit the ogre-to-fairy, non-deforming-skin bar.

## 9. TBD

The following are standard GDD sections not yet relevant at this project's stage. Filled in if/when they become applicable.

- UX / Controls
- Narrative / Setting
- Audio

*Art Direction (anime-style fantasy) and Platform (PC) are already decided — see [Scope](#3-scope) — but are one-line answers for now rather than full sections. Art Direction in particular could expand later with concrete references/palette if this doc ever needs to guide an artist; "anime-style fantasy" alone isn't enough direction for that, just enough to scope the project.*
