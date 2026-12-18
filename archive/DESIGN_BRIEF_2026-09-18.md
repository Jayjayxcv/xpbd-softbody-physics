# CharacterCreator — Design Brief

**Snapshot date:** 2026-09-18
**Purpose:** a single, self-contained starting point for a fresh-eyes rework of the model and physics design.
**Archived 2026-10-02.** Absorbed into `docs/TDD_MODEL_AND_PHYSICS.md` (v0.4) and the GDD; the developer confirmed the §9 recovered items. Kept for history only; do not update.
**Lifespan:** this is a dated snapshot, not a living document. Once the rework produces a technical design doc, the contents here get absorbed into that doc and the GDD, and this file moves to `archive/`. Do not maintain it in parallel with the other docs.

---

## 0. How to read this

### Who this is for
A new Claude Code session with no memory of prior work, and the developer reviewing it. It assumes no prior context.

### What this brief deliberately does and doesn't do
Everything below is sorted into three kinds of statement, and the difference matters:

| Kind | Meaning | How to treat it |
|---|---|---|
| **Measured** | Something was built, run, and a number came out. | Evidence. Can be re-measured or reinterpreted, but not simply re-debated. |
| **Decided** | A choice was made, with reasoning. | Open to challenge — but state the reason for reopening it. Several decisions in this project have already been reopened for good reasons (§6 notes which). |
| **Open** | Not decided. | Options are listed with trade-offs and what evidence would settle them. **No recommendation is given.** Where the developer has expressed a leaning, it is attributed to them as a leaning, not a conclusion. |

The author of this brief (a Claude session) has opinions on many open questions. They have been left out on purpose so they don't anchor the rework. The framing of options will still carry some of the author's perspective — challenge it.

### Instructions to the rework session
- **Challenge anything**, including decisions. The point of a fresh read is to catch what a long-running session stopped seeing.
- **Ask the developer** before settling anything that is theirs to decide. They make the calls; they want reasoning explained, not handed over (see §1.5).
- The expected output is a **technical design document** for the model and physics — the "separate technical design doc" the GDD has always said would exist once deep planning started. It does not exist yet.
- §9 lists items this brief recovered from session transcripts that were never in the docs. The developer intends to check those against their own memory of prior sessions.

---

## 1. The project

### 1.1 What it is
A procedural character creator for an **anime-style fantasy** game. The player adjusts sliders; the character's visible body shape is computed from those parameters in real time rather than chosen from pre-made options.

The body is physically grounded in three independently adjustable layers:
- **Skeleton** — per-bone length sliders (proportions)
- **Muscle** — per-muscle-group volume sliders (body composition)
- **Fat** — total fat amount plus regional distribution (belly, hips, chest, limbs, face)

A skin surface covers the tissue. The layers are simulated with **Position-Based Dynamics (PBD)**. A live solve gives real-time feedback while sliders are dragged, with secondary motion in soft tissue.

The three layers are intentionally independent: a short, stocky, muscular character and a short, stocky, fat character can share skeleton and fat settings and differ only in muscle.

### 1.2 Why this approach instead of blend shapes
Blend shapes — the industry default — only interpolate between pre-authored extremes, so every character is ultimately a blend of what an artist already sculpted. This project wants every parameter combination to be a valid, physically consistent result: a continuous space rather than a bounded one.

Other approaches considered at the outset (2026-04 design chats):
| Approach | Assessment |
|---|---|
| Blend shapes | High art quality, low engineering cost, limited to combinations of pre-authored extremes |
| Modular swappable parts | Simplest, but can't represent continuous body-composition variation |
| Bone scaling alone | Can't separate proportions from composition |
| Simulation baked into blend shapes | Most practical for a shipped game: run physics offline over a parameter grid, bake results as blend-shape targets, interpolate at runtime. Recorded as a viable future path |
| Full real-time PBD | This project's goal. Not standard in shipped games |

A precedent cited in a prior session: Unity owns Ziva Dynamics, whose product is layered muscle/fat/skin simulation driven by an animated skeleton, including real-time variants. Offered as an existence proof that animation-driven layered soft tissue is achievable, not as a design to copy.

### 1.3 Intent
**A prototype / R&D project, not a shipping product.** If it works well, the system becomes a component in another game; CharacterCreator itself will not be released.

### 1.4 Success criteria (from the GDD — the definition of "done")
1. **The skin layer never deforms unnaturally, including while animated or posed.** Concretely: no clipping, tearing, or collapse at any slider setting within range, checked in a static neutral pose *and* under animation. Some pinching near joints is expected and correct — deformation must pinch somewhere to articulate — the bar is that it doesn't pinch *excessively* or *implausibly*.
2. **The full fantasy-humanoid range works** — large ogres to tiny fairies and anything conventionally humanoid between — without manual per-body-type correction. The exact boundary is intentionally loose because it depends on a visual style not yet locked down.
3. **Performance is secondary.** Comfortable framerate is nice-to-have; the bar is *usable* (interactive, not a slideshow).

When these are met, the project reassesses: push into future scope (cloth, etc.) or stop.

### 1.5 The developer and how they work
- Solo developer; a student near graduation in game design and development.
- **Non-negotiable:** doesn't want to use AI for things they don't understand themselves. Explain reasoning; don't hand over unexplained output.
- **Current "working as intended" bar:** visual check (no rendering breakage) plus behavioural check (particles settle correctly). Aesthetic "feel" is deliberately deferred — "close but off" is acceptable, not a blocker. Don't gold-plate.
- Tends to catch the real problem by **watching the simulation run**. Twice in prior sessions the developer's visual read diagnosed a failure faster than instrumentation did. Standing instruction: *if you can't get a good read when testing, ask the developer to watch and describe what you need.*
- Many of the project's strongest design ideas were the developer's: range/deadzone constraints, two-way barycentric coupling, convex decomposition for bones, the vertical slice, contact patches (§7.4). Treat their proposals as serious design input.

### 1.6 Scope and constraints
| | |
|---|---|
| Engine | Unity 6000.6.0f1 (originally chosen as Unity 6.3 LTS; Godot 4 was the initial pick in the April design chats, switched for compute-shader maturity and community size) |
| Language | C# |
| Platform | PC |
| Scale | 2–3 characters, one room |
| Art style | Anime-style fantasy (not further specified yet) |
| Out of scope for now | Cloth, non-humanoid anatomy, networking, non-PC platforms |

### 1.7 Performance targets (as recorded — never yet tested at scale)
- 3,000–15,000 simulated vertices total; 1,000–5,000 per character
- 5–20 solver iterations per frame
- Physics at 30 Hz, rendering at 60 fps
- CPU first. Recorded tiers (2026-04-25):

| Approach | Comfortable particle count |
|---|---|
| Plain C# (current) | ~1,000–2,000 |
| Unity Burst + Job System | ~5,000–8,000 |
| GPU compute shaders | ~15,000–50,000 |

  Plan: add Burst + Jobs when profiling shows plain C# hitting limits (requires constraint graph colouring so non-adjacent constraints can run in parallel). GPU compute is a later optimisation.

---

## 2. History, in brief

| When | What happened |
|---|---|
| 2026-04-12 | Architecture designed across two browser chat sessions (raw text in `inputs/chat_01_architecture.txt`, `inputs/chat_02_planning.txt`). Claude Code project initialised |
| 2026-04 | Early prototypes V1–V4b (spring-mass, not PBD); V5 (first true PBD; mesh binding tried three ways and abandoned); V6 (surface particles ARE mesh vertices, no binding layer; tetrahedral volume constraints on all cells). History in `conversation_history/current_state.md` (stale snapshot) and ARCHIVE |
| 2026-04-25 | A session recorded decisions on muscle thickness, body authoring, rig integration and performance tiers. **These exist only in a memory file, never in the decisions log** — see §6 and §9 |
| 2026-07-02 | `SoftbodyCylinderV1` — first layered bone-core + tissue body (bone as high-stiffness particles, not yet kinematic) |
| 2026-08-14 | Moved to a new Windows machine; two repos merged into one |
| 2026-09-04 → 09-10 | GDD written with the developer; feasibility review; roadmap restructured; MCP link to Unity verified |
| 2026-09-10 | Step 1 (bone anchors): `SoftbodyLimbV1` validates kinematic anchors on a two-bone limb |
| 2026-09-11 | Joint failure diagnosed. Two paper design sessions: anatomy simplification, sliding attachment, bone as rigid proxy |
| 2026-09-11/12 | `SoftbodyLimbV2` (sliding on capsule bones) → joint-popping investigation (sphere head, compartment split, septum, joint cylinder) → stopped as an artefact of the sleeve model |
| 2026-09-12 | `SoftbodyLayersV1`: muscle↔fat two-way coupling validated on a straight segment. Roadmap restructured around a one-joint **vertical slice**; slice joint chosen: **the knee**, hip second |
| 2026-09-12 | `KneeBonesV1` — knee bone scaffold built and measured |
| 2026-09-18 | Discussion exposed architecture-level gaps (§7). Decision to produce this brief and rework the plan fresh |

Full commit list: `git log --reverse`.

---

## 3. Architecture as it currently stands

```
Skeleton — kinematic, driven by an Animator rig; bone = rigid proxy geometry, no particles
  └─ Muscle — one independent PBD soft body per muscle group
       └─ Fat — PBD soft body, regional distribution
            └─ Skin — surface (geometric shell vs simulated membrane: OPEN)
                 └─ Cloth (future)
                 └─ Detail attachments (horns: rigid, bone-attached; tails/wings/kemonomimi ears: need their own physics)
```

**Pipeline per frame (decided 2026-04-25, refined since):** Animator poses bone Transforms *before* the physics step → bone proxies (and any tethered tissue targets) follow → PBD solve → surface particles drive the rendered mesh. **The Animator never touches the mesh directly.**

**Parameter changes:** a slider changes the *rest state* of the relevant body; the solver drives to the new equilibrium. The simulation is never reset, and no particle is moved directly. *(Validated — §5.6.)*

**Mesh:** surface particles are the mesh vertices directly (no separate binding layer — binding was tried in V5 and abandoned). Topology is fixed; no per-frame remeshing.

---

## 4. Current state of the code

All prototypes live in `Assets/Scripts/` and `Assets/Scenes/SampleScene.unity`. Superseded ones are disabled in the scene, not deleted.

| Prototype | Status | What it proved | What it did **not** prove |
|---|---|---|---|
| V1–V4b, SpringGridV1, MeshDeformerXai | Disabled | Early learning; not PBD | — |
| `SoftbodyVolumeGridV5` / `V6` | Disabled | True PBD; distance + tetrahedral volume constraints; surface particles as mesh vertices | — |
| `SoftbodyCylinderV1` | Disabled | First layered bone-core body | Bones fall under gravity; not posable. Has inward-facing end-cap normals (known bug, never fixed) |
| `SoftbodyLimbV1` | Disabled | Kinematic anchors rotate rigidly with bones; soft anchors beat hard at extremes | Joint behaviour — it fails past ~90–110° (§5.3) |
| `SoftbodyLimbV2` | Disabled | Sliding on rigid capsule bones works; bone particles removed; tethers mandatory | The joint — popping never resolved (§5.4). Deliberately abandoned as structurally unlike real limbs |
| `SoftbodyLayersV1` | Disabled | Two-way point-triangle coupling holds the muscle↔fat interface and permits slide; rest-state parameter changes work | Correspondence, sign, separation in general — see §5.6 caveat. No joint by design |
| **`KneeBonesV1`** | **Active** | Knee bone scaffold: shafts never interpenetrate through full range; articulation invariant; joint limits work | Anything involving tissue — bones only |

`KneeBonesV1` exposes a `ClosestSurface(p) → surfacePoint, normal, signedDist, owner` union query plus landmarks (`TibialTuberosity`, `KneePivot`, `FlexionAxis`) intended for the next step to consume.

### Roadmap as currently written (GDD §6, restructured 2026-09-12)
1. ✅ Bone anchor approach
2. ✅ Inter-layer attachment mechanism (validated on straight geometry only — and see §5.6 caveat)
3. De-risk collision on synthetic geometry (free/kinematic/rigid blob cases) — parallel to step 4
4. **Vertical slice — one joint (the knee), end to end:** 4a ✅ joint and bones · 4b muscles crossing it · 4c fiber directions · 4d joint representation · 4e fat over the slice · 4f joint-region tissue contact. Exit criterion: full flexion range with no inversion or penetration, correct response to muscle and fat sliders
5. Generalise outward — remaining joints, muscles, bones, whole-body fat model
6. Build the first test character (skeleton → muscle → fat → skin)
7. Test self-collision and stability on it, under animation
8. Validate across body-type extremes
9. Detail attachments
10. Success criteria met → reassess

The rework may well restructure this again.

---

## 5. Measured findings

Numbers are from live Unity play-mode runs driven through the Unity MCP connection.

### 5.1 Bone anchors (`SoftbodyLimbV1`, 2026-09-10)
Anchors store a rest offset in the owning bone's local space and are recomputed each step via `TransformPoint`, so they follow bone rotation as well as translation.

Inverted tetrahedra out of 960, default stiffness (distance 0.8 / volume 0.3):
| Config | Inverted | Max vol err | Max dist err | Anchor lag |
|---|---|---|---|---|
| Hard, ~41° | 0 | 0.47 | 0.28 | 0 |
| Hard, 90° | 11 | 1.59 | 1.21 | 0 |
| Hard, 135° | 41 | 4.74 | 4.23 | 0 |
| Soft k=0.95, 135° | 37 | 2.35 | 0.80 | 2.5 mm |
| Soft k=0.30, 135° | 23 | 1.90 | 1.04 | 4.6 cm |

- **Soft anchors (finite mass, stiff pull to target) beat hard `invMass=0` at extremes** — an argument for resistible anchors independent of collision reasoning.
- Removing the old angular-damping hack did not bring back the spin drift it had been masking; anchors fixed it as predicted.

### 5.2 Stiffness and the solver
- The developer's values arrived at by eye (~distance 0.3 / volume 0.8; exactly 0.307 / 0.778) eliminated all inversions at 90° where the defaults gave 11.
- **Solver iterations are irrelevant** to the joint inversion failure: 12 vs 40 iterations gave identical results to three decimal places (42 inversions, vol error 19.491 vs 19.490). The solver converges *to* an inverted state.
- Raising volume stiffness 0.778 → 0.95 made inversions slightly *worse* (42 → 46) — but only in the already-broken overlapping-geometry regime. The developer observed volume stiffness up to 0.99 is fine when surfaces and bones don't overlap.
- **Framing the developer set:** stiffness values are an aesthetic choice. The bar is a solver robust across whatever looks right, *not* values mandated because others break.

### 5.3 The joint failure on the particle-bone limb (`SoftbodyLimbV1`, 2026-09-11)
At the developer's stiffness values:
| Config | Inverted | Max vol err | Inversions by ring (joint between 4 and 5) |
|---|---|---|---|
| Hard, 12 iters, 135° | 42 | 19.49 | `[0,0,0,2,22,18,0,0,0]` |
| Hard, 40 iters, 135° | 42 | 19.49 | identical |
| Soft k=0.95, 135° | 10 | 1.58 | `[0,0,0,0,3,7,0,0,0]` |

- Inversions localise **entirely** to the rings straddling the joint, **compression side only**.
- Anchor softness is the only large lever (42 → 10).
- Bone-core taper at the joint: ~13% (46 → 40). Kept in code, off in the scene. *Note: the component's code default is `jointTaper = 0.45` (taper ON); only the scene instance is set to 1.*
- **Inversion onset coincides with the two segments' outer surfaces meeting** (min surface distance 0.484 at 90° with no inversions; 0.085 at 135° with 40+).
- **The developer observed that past ~110° the bone anchor particles themselves overlap** — a failure no tissue self-collision can fix, since kinematic anchors go wherever the rig puts them.
- **Root framing that came out of this:** the model conflated two roles in one particle set — rigid bone (must never interpenetrate) and innermost tissue (must deform smoothly across a joint). Anatomy separates them: muscle never attaches to articular surfaces.

### 5.4 Sliding on capsule bones, and the joint popping (`SoftbodyLimbV2`, 2026-09-11/12)
Bone as two capsules hinged at a shared pivot, no bone particles; innermost tissue layer slides (bilateral), outer layers unilateral; tethered rings at muscle origin/insertion.

| Bend | V1 inversions | V2 inversions |
|---|---|---|
| 90° | 0 | 3 |
| 135° | 42 | 11 |
| 160° | 62 | 21 |

- Sliding is real: attached tissue travels up to 0.33 units along bone at 160°. Tissue penetration into bone exactly zero through 135°.
- **V2 is slightly worse at 90°**: V1's rigidly pinned inner layer acted as a floor cells couldn't collapse through; sliding gave that up.
- **Tethers are mandatory**: without origin/insertion tethers the whole sleeve slides off the bone under gravity.
- **Capsules did not remove bone interpenetration**, only moved it: capsule *bodies* (shared pivot excluded) are 0.287 apart at 110°, overlap by 0.009 at 135° and 0.113 at 160°. Two rigid shafts hinged at a shared point always overlap once the angle closes far enough.

**Popping** — the developer observed that rings of sliding particles on either side of the joint pop to the wrong side of the bone as it bends. Instrumented diagnosis:
| Mechanism | Evidence | Verdict |
|---|---|---|
| Nearest-bone reassignment switching sides | `switches = 0` throughout | Ruled out |
| Fighting in the zone inside both capsules | `overlap = 0` throughout | Ruled out |
| Sliding **around the shared pivot sphere** | 7–27 particles on the pivot cap at any instant | Active |
| No angular restoring force | Constraint only enforces distance-to-axis; near and far side equally valid | Active |

Attempts, in order:
| Config | Flips (/90) | Inverted | Notes |
|---|---|---|---|
| Pivot sphere = shaft radius | 5 | 8 | Max angular drift 161.8° |
| Articular sphere 2× shaft | 2 | 4 | Reduced, not eliminated (reappears over more cycles) |
| Sphere + compartment split, no restraint | 9–12 | 4–5 | **Worse**: the closed ring was providing angular restraint as well as transmitting strain |
| Sphere + split + septum anchoring of seam edge | 0–4, oscillating | 1–13 | Mixed. The developer: anchoring the seam edge "isn't what we're going for" |
| Joint cylinder on the rotation axis | 14–16 (measured, distrusted) | — | Developer's visual read: popping worse and **no longer self-resolves** when the joint straightens; goes around the side rather than over the tip; **rings further up the limb visibly drift toward the side the middle rings pop to**; sliding particles never reach the cylinder (`onJointCyl = 2` agreed) |

- **The driver, identified by the developer:** a continuous tissue ring spanning a bending joint is stretched on the outer arc and compressed on the inner; circumferential constraints transmit that as tangential flow around the bone. The whole sleeve shears as one body.
- **Why work stopped:** that structure exists in no real limb. A real muscle is a discrete body pinned at origin and insertion and cannot migrate circumferentially. Fixes aimed at restraining the sleeve (angular bounds, tracks) would likely be redundant on discrete muscles.
- **There was never a concrete mechanism for sliding tissue to transition from one bone's surface to another's** without passing between them. `NearestBone` re-picked the nearest primitive every step with no memory or continuity. In practice transitions never happened at all.
- Narrowed claim (developer's correction): "a joint needs its own primitive distinct from the shafts" was too strong. What was observed is that *in this simplified model* two straight shafts meeting at a point left a gap tissue migrated through. Properly shaped bone ends may remove the need.

### 5.5 Two-way muscle↔fat coupling (`SoftbodyLayersV1`, 2026-09-12)
Straight segment, no joint. Muscle and fat are independent soft bodies. Each fat inner-surface particle is coupled to the nearest muscle outer-surface triangle by **one point-triangle constraint spanning four particles**:

```
C = (p − (u·a + v·b + w·c)) · n − gap
∇p = n,  ∇a = −u·n,  ∇b = −v·n,  ∇c = −w·n
λ = k·C / (w_p + w_a·u² + w_b·v² + w_c·w²)
```

Inner-layer dominance comes from the **mass ratio** (muscle 4, fat 1), not a master/slave rule. Same cost class as a tetrahedral volume constraint.

Results — sway + 30° twist: gap error 0.0000–0.0001 against a 0.03 rest gap, zero penetration, zero inversions, `muscleReaction` nonzero (coupling genuinely two-way).

Muscle bulge driven by rescaling the **rest state** with a fusiform profile (max at belly, zero at the tendon ends):
| Bulge | Belly radius | Axial slide | Circ. slide | Gap err | Penetration | Inversions |
|---|---|---|---|---|---|---|
| 1.011 | 0.283 | 0.003 | 0.001 | 0.0001 | 0 | 0 |
| **1.447** | **0.400** | **0.011** | **0.033** | 0.005 | 0 | 0 |
| 1.189 | 0.331 | 0.005 | 0.005 | 0.002 | 0 | 0 |

(Slide in world units.)

- Belly radius tracks the parameter exactly → **"update rest state, re-solve" confirmed as the slider path.**
- **Fusiform profile was load-bearing**: a uniform radial bulge is pure normal motion and produces no slide at all.
- At peak, fat was squeezed to near-zero thickness and the interface still held.
- **Tethers are mandatory on every layer** — fat had none at first; coupling constrains only the normal, so gravity dragged the whole fat sleeve around the muscle until it inverted. Second occurrence of this finding.
- A real bug found and fixed: flipping the triangle normal to face the particle makes `C` unsigned, so a penetrating fat particle reads as correctly placed on the far side and gets driven deeper. Fixed by orienting the normal outward from the bone axis.

### 5.6 ⚠️ Caveat on step 2's validation (identified 2026-09-18)
The step 2 write-up reads broader than what was actually proven. The **constraint math** above is validated and carries over. But three things the coupling needs in general were supplied *for free* by the test geometry:

1. **Correspondence** — which part of the muscle a fat particle sits over. `FindNearestMuscleTriangle` searches only the four quads around the muscle vertex sharing the fat particle's own `(ring, side)` grid index; the grids are aligned by construction. This prevents jumping to a distant fold, but **caps slide at about one quad** (≈0.31 axial, ≈0.15 circumferential at the muscle surface). Measured slide never approached the cap, so it was never tested.
2. **Sign** — the normal is "outward from the bone axis." That relies on the muscle being **star-shaped about a single axis**, which a sleeve is and discrete muscles often aren't (popliteal fossa behind the knee; a bent joint has no single axis; the torso has none).
3. **Separation** — the coupling is bilateral with a fixed gap, so fat is held at exactly that gap everywhere. Over discrete muscles this would pull fat down into every groove between muscle bellies, the opposite of real fat, which bridges them.

Also: both constraints get their normal from the bone *axis* via `ClosestOnSegment`, not from a general surface query — an assumption that only holds for capsule bones.

### 5.7 Knee bone scaffold (`KneeBonesV1`, 2026-09-12)
Bones only. Femur = shaft capsule + condyle cylinder on the flexion axis; tibia = shaft capsule + short wide plateau capsule; patella = kinematic helper positioned as a function of flexion; fibula omitted; joint limits −5° to 140°.

| Flexion | Shaft-to-shaft gap | Articular gap |
|---|---|---|
| −5° (−20° requested, clamped) | 0.128 | 0.0080 |
| 45° | 0.137 | 0.0080 |
| 90° | 0.114 | 0.0080 |
| 140° | **0.0355** | 0.0080 |
| 140° (160° requested, clamped) | 0.0355 | 0.0080 |

- Shafts never interpenetrate through the permitted range. Articular gap equals the cartilage parameter at every angle. Limits clamp correctly.
- **An articular primitive must be centred on the axis it rotates about.** The first build offset the condyle cylinder posteriorly (the anatomical observation that condyles bulge behind the shaft is correct). That destroyed the cylinder's invariance: the plateau orbits the pivot at constant radius but the offset condyle surface does not. Signature — zero error at both ends, worst mid-range:

  | Flexion | Articular gap, condyle offset | Articular gap, condyle centred |
  |---|---|---|
  | 0° | +0.011 | +0.008 |
  | 30° | −0.007 | +0.008 |
  | 90° | **−0.027** | +0.008 |
  | 140° | −0.013 | +0.008 |

  Expressing the anatomy by offsetting the *shaft* anteriorly keeps the silhouette and the invariance, and improved full-flexion shaft clearance from 0.0005 to 0.0355.
- Two rig-layout errors that read as collisions: tibia geometry must start *below* the pivot (the pivot is the condyle centre); the femur shaft must stop *short of* the pivot (its end cap otherwise sits inside the plateau).
- Patella tracking is linear in flexion (`sweep = −20° + 0.8 × flexion`), tuned by eye — not a measured constant.
- Known approximations: fixed flexion axis (a real knee's instant centre migrates as condyle radius decreases posteriorly); one cylinder for two condyles (the groove between them is what the patella actually tracks in).

### 5.8 Measurement lessons (how numbers went wrong)
- **The frozen-play-mode trap:** Unity's Run In Background is off in this project, so play mode stalls at frame 2 when the Editor loses focus, and every diagnostic reads back plausible-but-frozen numbers. Set `Application.runInBackground = true` and confirm `Time.frameCount` advances before trusting anything. **A constant reading across different configurations is the tell.**
- **Five diagnostic errors, all the same shape — measuring something adjacent to the intended quantity:** unsigned normals; quad-granularity slide counting (an order of magnitude too coarse); phase-dependent sampling (couldn't distinguish "septum restores tissue" from "joint straightening releases it"); degenerate contact-point angle; and a min-over-all-pairs bone gap that read a flat −0.16 at every angle because the articulation (supposed to be in contact) dominated. **Articulating and non-articulating bone pairs have opposite success conditions and cannot share a metric.**
- Unequal comparisons twice produced false "decisive" results (3 bend cycles vs 5; confounded variable changes). Compare like with like; change one thing at a time.
- The Unity console is unusable for results (MCP connection spam); write results to a file. Details in the memory file `project_unity_playmode_validation.md`.

---

## 6. Decided

Each entry: the decision, the reason, and its evidence status. "Paper" = decided in discussion, never built.

### Foundations
| Decision | Reason | Status |
|---|---|---|
| Unity (6000.6.0f1) | Compute-shader maturity, community; Godot 4 was the original pick | Settled |
| PBD solver | Unconditionally stable, real-time, extensible. XPBD, FEM, mass-spring, shape matching, projective dynamics considered. **PBD vs XPBD reopened** — see §7.12 | Settled, with a scheduled reconsideration |
| Layered body: skeleton → muscle → fat → skin | Proportion and composition must be independent parameters | Settled |
| Independent soft body per muscle group | Fiber direction maps onto per-muscle objects; a unified grid has anisotropic bias misrepresenting isotropic tissue | Paper; now load-bearing (§5.4) |
| Parameter change = update rest state, re-solve | Never reset or distort the sim | **Validated** (§5.5) |
| Fixed topology, no per-frame remeshing | Deformation only | Settled. The original "pre-made meshes" half is **reopened** — prototypes all generate meshes in Unity; §7.16 |
| Surface particles are the mesh vertices | Binding a separate mesh failed three ways in V5 | Settled since 2026-04 |

### Rig and bones
| Decision | Reason | Status |
|---|---|---|
| Rig drives physics; Animator never touches mesh; rig updates before physics step | Clean separation | Paper (2026-04-25), consistent with all prototypes |
| Anchors follow bones rigidly in rotation (bone-local offsets via `TransformPoint`) | Required for posing | **Validated** (§5.1) |
| Anchors should be **resistible** (finite mass + stiff pull), not hard `invMass=0` | A hard kinematic target can't be corrected by any constraint — bone-vs-bone and bone-vs-environment interpenetration become unresolvable. Also measured better at extremes | Direction, partly validated (§5.1). The developer also floated a **two-tier idea**: rigid volumes larger than the bone, limits on armature movement, and detection of tissue over-compression that resists the rig |
| **Joint limits are mandatory** | Even perfect articular geometry interpenetrates if a kinematic rig drives it past range; the rig is the only place it can be enforced | Settled; implemented in `KneeBonesV1` |
| Bone = rigid proxy geometry, **no particles** | Bone is the only rigid thing; removes bone-particle interpenetration | Validated in V2 and the knee scaffold. **How** bones are represented is open — §7.1 |
| Anatomy cut by silhouette contribution: ligament → rig joint limits; cartilage → articular contact property; tendon → per-region tether flag | Simulate what drives the visible surface | Paper. Consequence: muscle bodies must carry their own end taper, since tendon isn't geometry |
| Articular primitives centred on their rotation axis | Invariance under rotation | **Measured** (§5.7) |

### Tissue interfaces
| Decision | Reason | Status |
|---|---|---|
| Sliding surface constraints with per-region tethering between layers — **replaced** 2026-04-12 shared boundary particles | Shared vertices can't slide relative to each other, contradicting anatomy (fascia exists so layers slide). The original choice was a shared-vs-collision binary that never considered sliding constraints | Validated on straight geometry; generality caveat §5.6 |
| Two-way coupling via single point-triangle constraint, barycentric distribution | One consistent constraint rather than two conflicting projections. An earlier one-way master/slave proposal was wrong, and so was the reasoning behind it | Math **validated** (§5.5); generality caveat §5.6 |
| **Tethers are mandatory on every layer** | Sliding restrains only the normal; untethered layers are dragged off by gravity | **Measured twice** |
| Muscle↔muscle: depth index where muscles stack, tethers where they sit side-by-side in a compartment; no runtime collision | Anatomically correct (intermuscular septa bind compartment neighbours) and cheap | Paper, unbuilt |
| Fat rolls are **not sculpted**: they emerge from volume + gravity + authored anchor lines | A thick fat layer under gravity sags smoothly and never creases on its own; real folds form where tissue is anchored down (inframammary, inguinal, gluteal folds). More fat deepens existing folds | Paper. Makes the tether map an art-direction-relevant authoring surface |
| Stiffness is an aesthetic choice; the solver must tolerate it | Don't let solver fragility dictate art direction | Settled by the developer |

### Recorded 2026-04-25 but never in the decisions log
| Decision | Status / note |
|---|---|
| **Muscle thickness is its own slider, independent of bone length.** Bone length changes a muscle's reach/position only | Never revisited |
| **Body authoring:** the rest-pose body as a ScriptableObject data asset (particle positions, per-particle group tags: bone, muscle group ID, fat region, skin; constraint definitions), authored in a custom Unity Editor window that generates particles procedurally from placed anatomical landmarks and lets the user paint group assignments | **Predates** the rigid-bone-proxy, discrete-muscle and tether-map decisions; compatibility never examined |
| Self-collision "low priority… mostly static/slow poses" | **Superseded** 2026-09-10: success criteria now require holding up under animation, and collision was moved up to be de-risked early |

### Process
| Decision | Status |
|---|---|
| **Vertical slice**: model one joint end to end before going wide | Developer's decision, 2026-09-12. Reason: joint modelling, muscle groups, fiber direction and fat distribution were one interdependent problem listed as four sequential steps — the old roadmap had joints blocked on muscles while muscles had no joint to validate against |
| Slice joint = **knee**; hip second | Knee and hip share the femur, so the hip inherits the femur proxy and attachments; the main knee muscles are bi-articular, so the knee slice sets up half the hip slice; the knee exercises fat properly, the elbow barely. Risk recorded: a hinge slice does not de-risk ball joints |
| Knee slice bone set: femur (shaft + condyle cylinder), tibia (shaft + plateau), patella (kinematic helper — joint option 6 below), fibula omitted, no pelvis | Built |
| Patella included despite the silhouette cut | Mechanical, not cosmetic: quadriceps insert on the patella, which holds that attachment line off the condyles. Without it the extensor tether crosses the space the condyles occupy as the knee flexes |
| Knee muscle scoping: mono-articular muscles (three vasti; short head of biceps femoris) get real origins inside the slice; bi-articular ones (rectus femoris, other hamstrings, gracilis, sartorius) get truncated origins at the proximal femur; gastrocnemius the mirror case (distal end truncated) | Paper |
| Skin strain: when skin constraints are built, compute per-face compression magnitude and principal direction and expose it as a vertex attribute; defer wrinkle rendering until art direction exists | Paper |

---

## 7. Open questions

For each: the question, the options on the table, what's known, and what would settle it. No recommendations.

### 7.1 How bones are represented geometrically
All candidates sit behind the same query (`ClosestSurface`), so this can be decided per bone.

**The deciding property is behaviour under non-uniform scaling**, because bone-length sliders (and ogre-to-fairy thickness) stretch bones unevenly.

| Representation | Scaling | Query | Weaknesses |
|---|---|---|---|
| **Analytic primitives** (capsule, cylinder, sphere, tapered capsule) | Exact — change parameters | Exact, very cheap (~10–15 flops each), smooth normals | Limited expressiveness; seams where primitives meet (§7.2) |
| **Baked SDF** (3D grid of distances in bone-local space) | Non-uniform scale distorts distances and gradients. Correctable to first order along the gradient, or **re-bake from the scaled mesh on slider change** (exact; slider changes are infrequent) | Transform + ~8 texture fetches, fixed cost; handles holes and concavity with no decomposition | Memory (64³ at 16-bit ≈ 512 KB/bone, ~10 MB/skeleton; 32³ under 2 MB total); thin features (rib, scapula blade) lost below grid resolution; interpolated normals noisy near surface at low res |
| **Convex decomposition** (several convex hulls per bone) | Exact for the core — a linearly transformed convex hull is still an exact convex hull | GJK-style closest point; costlier than capsules, cheap enough for small hulls (brute-force face/edge/vertex for 20–40 verts) | Flat faces meet at sharp edges; concave shapes need several hulls, creating seams again |
| **Rounded convex** (hull core swept by a sphere of radius `r`) | Core exact; `r` cannot be scaled non-uniformly, so it is kept in world units (capsules already work this way) | `q = closest on core; d = |p−q| − r; n = (p−q)/|p−q|` | Same seam behaviour as unions; slightly costlier than capsules |

Notes:
- **Origin:** the developer raised non-convex meshes and convex decomposition in the 2026-09-12 design session. That session steered toward SDFs; the convex-decomposition option was never recorded. The developer's stated concern with SDFs is the non-uniform scaling distortion.
- An earlier argument for SDFs: long bones scale non-uniformly (exact for capsules), while irregular bones (pelvis, scapula, vertebrae, skull, ribcage, mandible) scale roughly uniformly (where SDF sampling is exact). Whether irregular bones really only scale uniformly under this project's sliders was never checked.
- Crossover estimate: raw query speed favours an SDF above roughly 3–6 capsules; fidelity favours SDF sooner for irregular shapes and never for simple ones.
- **Capsules and spheres are themselves rounded convex shapes** (a rounded segment and a rounded point), so "analytic primitives" and "rounded convex" are one family at different complexity.
- For rounded convex, the edge radius `r` is an art knob: e.g. how sharp the shin crest reads.
- 2026-09-18 refinement recorded in the decisions log: "each bone is a small union of analytic primitives; SDFs are the fallback" replaced the earlier capsule-or-SDF binary after the femur (long shaft *and* irregular articular end) broke it.
- **Silhouette risk the developer flagged:** a simple model may not hold muscles properly or give the right silhouette once everything is in place, and that can't be known until tried. At the knee, bone *is* silhouette — patella, tibial tuberosity, the flat medial face and sharp anterior crest of the shin sit directly under skin. A round tibial capsule is visibly wrong for a thin character's shin.
- **Cost of switching later:** low **if** tissue code only consumes the surface query (point, normal, signed distance, owner) and never assumes a bone axis. The existing prototypes do assume an axis (§5.6).

*Would settle it:* trying the knee's subcutaneous regions (shin, patella) in more than one representation and comparing silhouette and slide behaviour.

### 7.2 Seams inside a union of primitives
Where the nearest primitive switches, the normal can jump.

- **Outward (convex) corners are harmless**: tissue sits at an offset, and the offset surface around an outward corner is automatically rounded (radius = the gap).
- **Inward valleys are the problem**: where two primitives overlap, their surfaces cross in a valley; the offset surface keeps a kink there, and the normal flips from one primitive's to the other's in a single step. A sliding particle crossing it gets kicked sideways.
- `KneeBonesV1` has two valleys, both in sliding territory: femur shaft (r 0.075) into condyle cylinder (r 0.11), and tibia shaft into plateau.

Options:
1. **Smooth union (smooth-min)**: `h = max(k − |dA − dB|, 0)/k; d = min(dA, dB) − h²k/4`, with the normal blended by the same factor. Fills the valley with a fillet of size ≈ `k`. Real bones flare into their ends, so `k` corresponds to real anatomy. Not an exact distance near the seam (slight underestimate). **Only within one bone** — never between bones, or it would fill the joint space.
2. Replace the union with one rounded convex piece where the combined region is convex.
3. Place seams where nothing slides.
4. Hysteresis on nearest-primitive choice (stops flicker, not the jump).

*Would settle it:* measuring the normal jump at the two knee valleys, with and without smoothing.

### 7.3 Sliding correspondence, sign and separation in general
The three requirements `SoftbodyLayersV1` got for free (§5.6), with the options discussed:

| Requirement | Options discussed |
|---|---|
| **Correspondence** | *Surface walking*: store each particle's current triangle; each step consider it and its neighbours and move to the closest. Match migrates as far as tissue actually slides, one triangle at a time, but can't jump folds. Removes the one-quad cap |
| **Sign** | Take it from consistent **triangle winding** (defines "outward" on any closed surface regardless of convexity); interpolate **vertex normals** with the barycentric weights (Phong-style) so the normal is continuous across triangle edges |
| **Separation** | **Range constraint** on the gap: `C = 0` while `gapMin ≤ gap ≤ gapMax`; push out below `gapMin` (no penetration), pull in only above `gapMax` (fat can bridge grooves but can't drift away). Where tissue is genuinely adhered, `gapMax ≈ gapMin` reproduces today's bilateral behaviour. The tether map and this range could become one authored property: *how tightly each region holds* |

Medial-axis ambiguity (a point in a groove equidistant from two walls, normal flipping between them) mostly doesn't matter with a range constraint: a particle bridging the groove is in the deadzone, so `C = 0` and the flipping normal has nothing to act on.

### 7.4 Contact patches and junction hand-off (the developer's proposal, 2026-09-18)
**The idea:** a way to declare what surface lies *between* joined things, so points sliding along a surface cannot go between already-joined surfaces.
- **Joints:** a socket says "don't go here" and, looking at the ball it's paired with, marks an area on the ball that changes as it rotates.
- **Fat/muscle/bone junctions:** where muscle meets bone, muscle and bone know what part lies between them, tell the fat "don't go here," and **pass the fat to whichever one is supposed to be the exterior**.

How it was elaborated in discussion (not decided):
- Joined pairs are **declared, not discovered** — articulations, attachments and stacked muscles already have authored relationships (depth index, tethers, attachment sites), so the pair list is known and short.
- Each joined pair marks a **contact patch** on both surfaces; patches are removed from the surface sliding layers may walk. The walkable surface for an outer layer is the *exposed* part of everything beneath it.
- A patch's edge is a **junction curve**; crossing it is an explicit **hand-off** to whichever body is exterior on the other side (depth index decides).
- **Static patches** (attachments): authored, scale with sliders. **Dynamic patches** (articulations): move with the joint.
- With analytic articular surfaces the dynamic case is cheap and exact — on the knee's condyle cylinder the plateau covers an angular arc that is just its span rotated by flexion; for the hip, the socket rim is a cone on the femoral head's sphere.
- Anatomical parallel: a synovial joint capsule attaches around the rim of the articular surface.
- Needs a rule for a particle that ends up *inside* a masked patch anyway (e.g. after fast motion) — push it to the patch edge, not only stop it walking in.
- This addresses the "no concrete mechanism for transitioning between bones" gap from §5.4 and the multi-body hand-off in §7.5.

Open: representation of patches on meshes (per-triangle flags recomputed for dynamic pairs?) vs analytic surfaces (parametric regions); cost; interaction with smooth unions; whether patches and the tether map are one data structure.

### 7.5 Fat's mixed substrate
Muscle is discrete bodies, so fat's inner surface drapes over several muscles *and* bare bone (at the knee: patella, tibial tuberosity, medial shin; elsewhere: elbows, clavicles, knuckles). Most visible on thin characters. Surface walking works within one mesh, but separate muscle meshes and bone primitives share no topology to walk across.

Options discussed: (a) hand-off by proximity with continuity checks (candidate on another body accepted only if its normal agrees and the distance doesn't jump; hysteresis); (b) a single contact shell over all muscles and exposed bone for fat to walk, refitted as muscles deform; (c) contact patches with junction hand-off (§7.4).

### 7.6 Joint representation (roadmap step 4d)
Seven options enumerated 2026-09-11 (none chosen; joint limits required regardless):
1. Deformable connection between the bones, joint-region particles attached to it (developer's) — simple, holds shape, poor fidelity
2. Larger gap between the bones — simple, poor fidelity; holds shape only if spanned by fully connected tissue (a sleeve, not a void); nothing stops the sleeve collapsing inward
3. Properly shaped articular geometry, surface tissue stretching over via self-collision (developer's) — hardest, best fidelity
4. **Blended anchor weights** — joint-region anchors take a weighted blend of both bones' transforms (standard skinning; dual-quaternion skinning exists to fix rotating-joint collapse). Was wrongly ruled out early on
5. **Sliding surface attachments** — the direction since adopted for all layers
6. **Helper / half-rotation bones** — an extra kinematic bone driven at a fraction of the child's rotation. *Now in use for the patella*
7. **Pose-dependent rest state** — rest lengths interpolate with joint angle

Also considered and not pursued for the end product:
- **Anisotropic sliding** (free along the bone axis, bounded around it) — the developer judged it a poor fit for the end product: it clamps a degree of freedom real anatomy doesn't clamp.
- **Sliding tracks** (developer's idea): every sliding particle gets its own track running parallel to bone A, over the joint cylinder's circumference in the bend plane, then parallel to bone B. Parked because discrete muscles would likely make it redundant — it restrains a degree of freedom discrete muscles don't have.

What's now known from the knee: articular surfaces must be centred on the rotation axis (§5.7); the patella works as a helper bone; the contact-patch idea (§7.4) gives the articulation a way to exclude sliding tissue.

### 7.7 Collision and self-collision (roadmap steps 3, 4f, 7)
- Synthetic de-risking cases: two free blobs; kinematic blob vs free blob; kinematic blob vs rigid body. The kinematic cases exist because a hard kinematic target can't be pushed back by any constraint.
- The developer's **two-tier idea** (2026-09-10): rigid volumes larger than the bone; limits on armature movement; detection of tissue over-compression that can resist the armature. The latter two reduce to "resist the bone's pull toward its target," which needs resistible anchors.
- Detection/resolution approach undecided (spatial hashing broad phase + PBD push-apart narrow phase was the 2026-04 plan).
- Under animation specifically: contacts appear and vanish each frame; fast relative motion risks tunnelling and missed contacts.
- **Joint-region tissue contact (4f):** where a closing joint brings two segments' surfaces together, tissue must press and bulge outward rather than invert. Measured onset on the sleeve limb: surfaces meet around 90–100°.
- Sliding attachment and collision are the same constraint type (normal-only, frictionless contact); a permanent interface just skips broad-phase because the pairing is known.

### 7.8 Range / deadzone constraints (the developer's idea)
`C = 0` while `d_min ≤ d ≤ d_max`, nonzero only outside. A single rest state cannot be correct for both a straight and a bent joint; a range makes both genuinely at rest. Applications identified so far:
- joint-region flesh (straight and bent both at rest)
- volume with a **positive floor** lower bound, so the same mechanism enforces "never invert"
- skin's tension/compression asymmetry (stiff upper bound, free lower)
- fat separation from muscle (§7.3)
- circumferential slide bounds (considered and set aside, §7.6)

Possibly the most reused primitive in the solver. Unbuilt. Alternative/extension: pose-dependent rest state (§7.6 option 7).

### 7.9 Skin
| | Geometric shell | Simulated membrane |
|---|---|---|
| What | Each frame: offset fat's outer surface by skin thickness, smooth (Laplacian/Taubin), render | Thin surface with in-plane stretch constraints, bending via dihedral angles, area (not volume) conservation |
| Smoothing | Post-process | **Physics** — tension bridges bumps instead of conforming. Replaces the shell rather than adding to it |
| Dynamics | None — pure function of fat | Real; tethered to fat |
| Cloth | Nothing reused | Most of a cloth solver comes with it (same stretch-stiff/compression-free asymmetry, sliding over a body beneath, area conservation). Differences: skin is tethered, cloth only pinned/draped; cloth self-collides far more |

- Skin vs fat: skin ~100 kPa–1 MPa (50–500× stiffer than fat), thin membrane, conserves area, buckles/wrinkles under compression, nearly inextensible under tension.
- **The developer's priority:** representing stretch resistance matters for the final appearance.
- A membrane only smooths if its tether to fat is loose enough — tight tethers make it follow every bump regardless of tension. Same balance real skin has (retinacula pull it down at points; tension smooths between).
- Probably still subdivide at render time for silhouette smoothness (a rendering concern, not a sim layer).
- Wrinkles: the developer's proposal — let skin faces squash, apply a wrinkle normal map oriented by per-face compression direction; big folds (fat rolls) come from fat geometry. Geometric wrinkles at that scale would need tens of thousands of skin vertices, far beyond budget. Anime styling may mean wrinkles end up dialled to zero.
- Resolution hierarchy: macro folds emerge from tethers; mid-scale folds probably; creases sharper than fat's particle spacing fall back to the wrinkle texture.
- The developer leans toward simulating skin. fat↔skin is entirely untested.

### 7.10 Tether / slide map authoring
Granularity and tooling undecided. The map is load-bearing well beyond physics: it decides where tendons attach, where skin anchors down, and therefore where fat rolls form. Candidate for merging with range-constraint tightness (§7.3) and contact patches (§7.4). Relationship to the 2026-04-25 body-authoring tool (§6) unexamined.

### 7.11 Muscle groups and fiber direction (roadmap 4b, 4c, 5)
- Which muscle set reads as anatomically correct across ogre-to-fairy; which bones must be represented to support it.
- Each group needs shape, depth index, tether relationships, and its own end taper.
- Fiber direction: hand-specified by a technical artist, or procedurally generated from bone landmarks. Intended to be decided on the slice muscles rather than in the abstract.
- Knee muscles (anatomy reference): extensors — vastus lateralis, medialis, intermedius (mono-articular, origin femur shaft), rectus femoris (bi-articular, origin pelvis); flexors — biceps femoris long head, semitendinosus, semimembranosus (bi-articular, origin ischial tuberosity), biceps femoris short head (mono-articular, origin femur shaft); gastrocnemius (origins on the femoral condyles, crosses the ankle); gracilis, sartorius (thin, hip and knee); popliteus (deep, small). Quadriceps insertion runs through the patella; the patellar ligament runs patella → tibial tuberosity.

### 7.12 PBD vs XPBD
| | PBD | XPBD |
|---|---|---|
| Stiffness parameter | Per-iteration relaxation factor `k` | Compliance `α = 1/stiffness`, real units |
| Depends on iteration count / timestep | Yes (effective ≈ `1−(1−k)ⁿ`) | No |
| Real material values | Can't express | Moduli convert directly |
| At high iterations | Saturates toward rigid | Soft stays soft |
| Stability | Unconditional | Unconditional |
| Implementation | Simplest | Per-constraint `λ` reset each substep; wants substepping; ~20–30 lines plus multiplier arrays |

- Surviving argument for XPBD: decouples material from solver budget. If profiling forces iterations down, PBD silently changes how every tissue feels; the muscle:fat ratio is a tuning artefact in PBD and a stable property in XPBD.
- The stability argument once made for XPBD did not survive: the instability appeared only in the broken overlapping-geometry regime.
- **The developer's decision:** defer the choice until right before material tuning. Switching cost is re-tuning everything already tuned, so it's cheap before material work and expensive after. Under the vertical-slice roadmap, material work begins inside step 4.

### 7.13 Material reference (for when values get chosen)
- PBD `k` is not a physical quantity; only ratios mean anything.
- Young's modulus (order of magnitude): fat ~2 kPa; passive muscle ~10 kPa (~5× fat); contracted muscle ~100 kPa; skin ~100 kPa–1 MPa, anisotropic; tendon ~1 GPa.
- **The load-bearing fact is Poisson's ratio ≈ 0.45–0.5**: soft tissue is nearly incompressible → high volume stiffness, low distance stiffness. The original defaults (0.8/0.3) had it backwards; the developer's by-eye values landed in the physically correct regime.
- Suggested starting ratios: volume 0.9–0.95 for everything; distance fat ≈ 0.1, muscle ≈ 0.4; blended single-body tissue ≈ 0.25/0.95.

### 7.14 Fat distribution model
Linear blend between regional presets (belly, hips, chest, limbs, face) vs a more principled anatomical model. Under the vertical slice: enough fat for the knee at 4e, whole-body model at step 5. Folds come from the tether map (§6).

### 7.15 Extreme body types and scaling
- Bone proxies must scale with bone-length sliders (non-uniformly for long bones).
- Muscle thickness is independent of bone length (2026-04-25).
- Particle resolution across ogre-to-fairy: the developer's idea is that subdivision or loop density could scale with character size.
- Does anything need manual correction at extremes? (Success criterion 2 says it must not.)

### 7.16 Base mesh / topology generation
- Fixed topology decided. How the base is produced is open: generated in Unity from pre-defined topology parameters (the developer's leaning) vs authored externally and imported/modified.
- For a real rig, generation must **invert**: bone positions define segment length and axis, rather than parameters defining geometry with bones placed to match. Rig axis conventions vary (Unity humanoid, Mixamo, custom), so derive axes from bone positions rather than assuming local +Y.

### 7.17 Live re-solve vs static solve (from the 2026-04 design chats; never revisited)
Live re-solve gives real-time feedback with secondary motion while sliders are dragged; a static solve gives a cleaner final result with no overshoot. "Both are valid depending on context."

### 7.18 Non-rigid detail attachments
Tails, wings and kemonomimi ears need their own physics (horns are rigid and bone-attached). Lighter secondary-motion system vs full PBD undecided. Late in the roadmap.

### 7.19 How validation is operationalised
The success criteria name failure modes (clipping, tearing, collapse, excessive pinching) but no metrics. Prototypes have used inverted-tet counts, gap errors, penetration depth, slide distance and the developer's visual read. What counts as "passing" for the slice's exit criterion, and later for the extremes, is not defined.

---

## 8. Considered and set aside
Recorded so they aren't retried unknowingly. Any can be reopened with a reason.

| Idea | Why set aside |
|---|---|
| Shared boundary particles between layers (2026-04-12) | Prevents sliding; replaced by sliding + tethers |
| One-way master/slave layer coupling | Wrong; the reasoning (two deformable surfaces can't be mutually constrained) was also wrong |
| Hard `invMass=0` anchors | Can't be resisted by any constraint; measurably worse at extremes |
| Bone as particle core | Interpenetrates at joints; conflates rigid bone with innermost tissue |
| Bone-core taper at the joint | ~13%; doesn't stop the outer surfaces meeting |
| Articular sphere at the pivot | Reduced popping, didn't eliminate; made the circumferential detour short and cheap |
| Compartment split without restraint | Worse — the closed ring was providing angular restraint |
| Septum anchoring of the seam edge | Not the structure being modelled (developer) |
| Anisotropic / angularly bounded sliding | Clamps a degree of freedom real anatomy doesn't (developer) |
| Sliding tracks | Probably redundant once muscles are discrete |
| Continuous tissue sleeve prototypes generally | A structure no real limb has; its failures are artefacts. **Don't resume patching them** |
| Systematic stiffness/iteration sweep | Would map where things break, which by the developer's framing is information not to act on |
| Condyle cylinder offset posteriorly | Breaks articular invariance (§5.7) |
| Min-over-all-pairs bone gap metric | Mixes articulating and non-articulating pairs |
| Stiffness defaults 0.8 distance / 0.3 volume | Backwards for near-incompressible tissue |
| Week-based implementation roadmap (2026-04) | Never matched the work |

---

## 9. Recovered by the transcript sweep
Items found in session transcripts, the original design chats and memory files that were **absent from, or understated in,** the project docs as of this snapshot. Each was checked against GDD, decisions log, ARCHIVE, TODO, PROJECT and CLAUDE.md; items already recorded there are not listed. For the developer to verify against their own memory.

| Item | In docs? | Source | In this brief |
|---|---|---|---|
| **Convex decomposition** as a bone representation (the developer's question), and non-convex meshes; SDF memory figures; scaled lookup vs re-bake; capsule-vs-SDF crossover | Absent | 2026-09-12 transcript | §7.1 |
| **2026-04-25 decisions:** muscle thickness is an independent slider; ScriptableObject + editor-window body authoring from landmarks with painted group assignments; Burst+Jobs tier with graph colouring; self-collision originally "low priority" | Absent (memory file only) | `project_architecture_decisions.md` | §1.7, §6 |
| The developer's **two-tier collision idea**: rigid volumes larger than the bone, limits on armature movement, over-compression detection resisting the rig | Understated (roadmap keeps only the kinematic-blob test cases) | 2026-09-10 transcript | §6, §7.7 |
| **Anisotropic sliding** proposed, and rejected by the developer as a poor fit for the end product | Understated (docs say only that angular bounds "would be redundant") | 2026-09-12 transcript | §7.6, §8 |
| **Sliding tracks**: the developer's full geometric description | Understated (named only) | 2026-09-12 transcript | §7.6 |
| **Joint cylinder observations**: popping no longer self-resolves; rings far from the joint drift toward the popping side; sliding particles never reach the cylinder | Absent | 2026-09-12 transcript | §5.4 |
| **No mechanism ever existed for tissue to transition between bones**, and transitions never actually happened (`switches = 0`) | Absent | 2026-09-12 transcript | §5.4 |
| V2 worse than V1 at 90° (3 vs 0) because V1's pinned inner layer had acted as a floor | Absent | 2026-09-11 transcript | §5.4 |
| Capsule-body overlap figures in V2 (clear at 110°, overlapping from ~130°) | Absent | 2026-09-11 transcript | §5.4 |
| Render-time subdivision for silhouette smoothness, separate from the sim | Absent | 2026-09-12 transcript | §7.9 |
| **Live re-solve vs static solve** | Absent | `inputs/chat_01_architecture.txt` | §7.17 |
| Blending skeletal animation with physics; sphere/capsule body colliders; baking physics for 10+ characters | Absent | `inputs/chat_02_planning.txt` | Early notes; flagged for completeness, not elaborated |
| Ziva Dynamics as precedent; animation scope achievable but adds tunnelling / missed-contact risk | Absent | 2026-09-10 transcript | §1.2, §7.7 |
| Rig axis conventions differ between rigs; derive axes from bone positions | Absent | 2026-09-11 transcript | §7.16 |
| Step 2's validation narrower than written (grid correspondence, axis normal, fixed-gap bilateral coupling) | Absent — new | 2026-09-18 discussion | §5.6 |
| Contact patches / junction hand-off (the developer's proposal) | Absent — new | 2026-09-18 discussion | §7.4 |
| Rounded convex; seam handling and smooth union | Absent — new | 2026-09-18 discussion | §7.1, §7.2 |

Not recoverable: sessions before the move to the desktop app (2026-04 to 2026-07, including the 2026-04-25 session) exist only through what they wrote to files and memory. Their transcripts are not on this machine.

---

## 10. Known documentation drift at snapshot time
- ~~`CLAUDE.md` still lists `SoftbodyLayersV1` as the active prototype, gives the capsule-or-SDF binary for bone representation, and uses pre-restructure step numbers.~~ **Fixed right after this snapshot:** active prototype corrected, bone representation marked open (pointing to §7.1), step numbers updated, and a pointer to this brief added.
- The GDD and decisions log present step 2 as validated without the §5.6 caveat.
- The 2026-04-25 decisions are in a memory file only.
- `conversation_history/current_state.md` is a stale 2026-04 snapshot, labelled as such.

---

## 11. Where to find things
| What | Where |
|---|---|
| Plan, success criteria, roadmap, design-question summaries | `docs/GDD.md` |
| Decision history with full reasoning | `conversation_history/decisions_log.md` |
| Completed tasks with outcomes and numbers | `conversation_history/ARCHIVE.md` |
| Current task queue and session notes | `conversation_history/TODO.md` |
| Project status | `conversation_history/PROJECT.md` |
| Original April design chats | `inputs/chat_01_architecture.txt`, `inputs/chat_02_planning.txt` |
| Active prototype | `Assets/Scripts/KneeBonesV1.cs` |
| Sliding + coupling reference implementation | `Assets/Scripts/SoftbodyLayersV1.cs` (`ProjectBoneConstraints`, `ProjectLayerCoupling`, `FindNearestMuscleTriangle`, `ProjectTethers`) |
| Joint-popping prototype | `Assets/Scripts/SoftbodyLimbV2.cs` (`NearestBone`, joint cylinder) |
| Play-mode measurement pattern and traps | Memory: `project_unity_playmode_validation.md` |
| Session start checklist (Unity must be open before the session starts for MCP) | `CLAUDE.md` |
