# CharacterCreator — Technical Design: Model and Physics

**Status:** Draft v0.9, 2026-10-10 (4b-2b surface-contact constraint built and measured; v0.8 was the 4b-2 substrate contract and analytic bones; v0.7 the 4b-1 solver core). v0.1 (2026-09-18) was produced by the rework session from the design brief, now `archive/DESIGN_BRIEF_2026-09-18.md`; "brief §n" references point there. v0.2 (2026-09-26), v0.3 (2026-10-02) and v0.4 fold in the developer's three review rounds. Items the developer accepted are tagged **[Accepted]** and logged in `conversation_history/decisions_log.md`. Everything tagged *Proposed* still awaits a decision.
**Owner:** ultherinor
**Relationship to other docs:** `docs/GDD.md` holds concept, success criteria, scope and the roadmap. `conversation_history/decisions_log.md` holds decision history with reasoning. This document holds the model and physics design at implementation level. When a *Proposed* item is accepted it becomes a decisions-log entry and its tag here changes; when it is rejected it moves to §15 with the reason. The brief's §9 recovered items were confirmed by the developer on 2026-10-02 and it moved to `archive/`.
**Unfamiliar terms** are defined in Appendix C.

---

## Changes in v0.9 (4b-2b surface-contact constraint, 2026-10-09 to 10-10)

Code: `Assets/Physics/Core/` (`Constraints.cs`: `ContactConstraint`, `Xpbd.ProjectContact`, `Xpbd.ContactFriction`, `Xpbd.SolveTiers`; `ContactMaterial.cs`; `XpbdWorld.cs`), `Substrate/Planes.cs`, `Demo/ContactScenario.cs`, `Demo/XpbdContactDemo.cs`. Numbers: `outputs/4b-2b/`. Scene: `Assets/Physics/Demo/KneeContact.unity`.

| Section | Change | Source |
|---|---|---|
| A.6, §5.4, §5.6 | **The contact constraint is built**, in the "Contacts" slot of the substep loop, and proved on the analytic femur. One record and one update serve sliding layers and collisions | Built, 4b-2b |
| §3.6, §5.4, A.6 | **An interface has a thickness.** The contact is treated as a thin layer of thickness t, so gap ÷ t is a strain and the compliance rule is the usual α = R²/(M·V) with R = t, V = area × t. Default: 1 mm, 100 kPa, hard limits at ±50%. The "contact is not covered" exception is gone | Developer's question about raw metres, at the plan |
| §5.4 | **Rest band is exactly gap = 0**, no dead zone. The "small numerical tolerance" is the hard limits | Developer approved at the plan |
| §3.3, §5.6, A.1 | **One-sided or two-sided is data:** a collision's tiers have no upper bound. No branch, and no λ clamp | Developer approved at the plan |
| §2.2, §3.5, A.6 | **Friction is a position correction applied with each contact, not part of the velocity pass.** On velocities alone it cannot hold a particle on a slope: it creeps at g·sin θ·h. One coefficient | Developer approved at the plan |
| §3.3, A.0, A.1 | **A constraint's tiers are solved together** (distance and contact). Taken one after another, two stacked soft tiers settled 12% off the authored curve at 4 substeps, 3.7% at 8, 1% at 16; together, 0.002% at all three. Volume still takes its tiers in turn | Measured; developer chose to fix it at once |
| §5.1 | **A plane is a substrate kind.** The 4b-1 stopgap `FloorPlane` is removed; the blob drop gives the same result on the new floor (0.01% apart) | Developer approved at the plan |
| §3.2 | **A tether needs a row of particles, not one.** One string on one particle of soft tissue crushed the next tet to its volume floor. Tethers sit at a body's ends, as a muscle's do | Measured; developer's direction |
| §10.1 | Clipping tolerance **proposed** at 0.5 mm, the interface's hard limit. Worst measured in a passing test: 16 µm | Measured; awaits the developer |
| §10.3 | Measurement lessons from 4b-2b | 4b-2b |
| §13 | Rows 68–75 added | — |
| §14 | New open items: volume tiers, moving bones, the substep rule at knee scale, lattice firmness | 4b-2b |
| App. C | Gap, interface, friction angle, one-sided and two-sided contact, pad | — |

---

## Changes in v0.8 (4b-2 substrate contract and analytic bones, 2026-10-09)

Code: `Assets/Physics/Substrate/`, `Build/AnalyticBoneSetBuilder.cs`, `Build/SurfaceNets.cs`, `Debug/AnalyticBonesView.cs`. Numbers: `outputs/4b-2/`. Scene: `Assets/Physics/Demo/KneeBonesAnalytic.unity`.

| Section | Change | Source |
|---|---|---|
| §14, App. B | **Scene units: 1 unit = 1 metre.** The analytic knee is Appendix B × 0.375 | Developer, at the 4b-2 plan |
| §5.1, §4.2 | **The contract in code:** plain structs, a static class per substrate kind, dispatch by a `switch` on an enum. No interface in the query path. Piece id and a piece mask are built and tested | Developer, at the 4b-2 plan |
| A.7 | **The smooth-union value is not a true distance**; the query walks to the surface to correct it. Uncorrected error 0.33–0.39 mm near the surface, corrected 0.00004 mm | Measured |
| A.7, App. B | Femur blend width 7 mm: at 10 mm it reached the arc the tibia rides on | Test |
| A.8 | A point inside a piece's core takes its distance and direction from the core's nearest face | Built |
| §4.1 | Query cost measured for candidate A (criterion 4's first input) | Measured |
| App. B | **Kneecap track: opposite the bisector of the femur-tibia angle** (`sweep = 0.5 × flexion`). The old track put a flat-backed kneecap 6 mm into the femur near full extension | Developer, by eye |
| App. B | New measured clearance: the plateau comes within 2.1 mm of the back of the femur shaft at 140° | Test |
| WORK_PLAN §3 | **New step 4b-2b:** the surface-contact constraint (A.6), a pair step, built against the analytic bones before mesh walking | Developer, at the 4b-2 plan |
| §10.3 | A reference check needs checking too | 4b-2 |
| §13 | Rows 63–67 added | — |

---

## Changes in v0.7 (4b-1 solver core built and measured, 2026-10-02 to 10-03)

Code: `Assets/Physics/`. Numbers: `outputs/4b-1/`. Every item below was decided by the developer after seeing the measurement.

| Section | Change | Source |
|---|---|---|
| §3.6, A.0 | **Compliance formula: α = R² / (M · V)** for every strain-type constraint; tier bounds written as strain; mass lumped from tets. **[Accepted]** at plan approval, **[Validated]** by the resolution test | Developer approved the formula |
| §3.5, §2.2, A.0 | **Damping is stiffness-proportional, set by one relaxation time τ per tissue, and applied in a velocity pass** after the positions are solved. In the position update it shifted rest shape (+10% sag at τ = 0.01, +55% at τ = 0.05) | Developer chose constraint damping over per-body; then the velocity pass after measurement |
| §3.4, §2.2 | **Hard volume floors are re-projected after contacts.** With contacts last, the floor crushed 14 tets past zero on impact; with this, 0. Clipping may result instead, which §10.1 tolerates | Developer |
| §3.3, A.3 | The hard tier of a volume constraint is projected up to 4 times per substep. Volume is cubic; one pass let a weak-volume tet invert | Plan's fallback, triggered by the test |
| §3.1, §3.5, §11 | **Substep rule:** N stops changing how tissue behaves only once a wave crosses at most about one element per substep, h · √(modulus/ρ) / element size ≲ 1. Below that, tissue behaves softer than its material | Developer adopted it after the 4-vs-16 test failed |
| §3.6 | Firmness by size: the scaled-blob numbers are in; the decision stays **[Open]** for the developer | 4b-1 |
| §10.3 | Measurement lessons: the Unity connector re-sends calls over ~10 s; setting runInBackground in the editor persists to Player Settings | 4b-1 |
| §13 | Rows 42 and 57 updated; rows 58–62 added | — |

## Changes in v0.6 (developer's answers to the sanity check, 2026-10-02)

| Section | Change | Source |
|---|---|---|
| §3.6 | Per-element compliance **[Accepted]**, to be confirmed by testing in 4b-1 | Developer |
| §3.6 | Firmness by size stays **[Open]**: test before deciding | Developer |
| §5.4, §3.2, §10.1 | **Groove allowance reworked.** Contact stays firm so points stay on their substrate. Instead, fat's own edges get a soft first stretch tier, so a point can follow into a groove without jitter | Developer's correction |
| §2.1, §7.4 | One continuous fat shell **[Accepted]** as the ideal | Developer |
| §14 | All sanity-check questions answered | — |

## Changes in v0.5 (sanity check, 2026-10-02)

A full read-through after three review rounds. The maths in Appendix A checked out. Three design problems were found and are marked *[Proposed correction]* for the developer to confirm (§14):

| Section | Change | Why |
|---|---|---|
| §3.1, §3.6 (new), §2.5 | **Compliance is computed per constraint from a tissue's material value and the element's rest size**, not set as one number per tissue | v0.4 claimed XPBD alone keeps behaviour the same across scale. It does not. Without per-element compliance, switching resolution tier would change how firm tissue feels, and an ogre would not behave like a scaled fairy. *[Proposed correction]* |
| §5.4, §10.1 | **The narrow-groove allowance becomes a soft tier**, not a rest band one particle spacing wide | A rest band that wide would let fat lift off by up to a spacing anywhere, for example sagging off the underside of a limb. That is the air gap the developer ruled out. *[Proposed correction]* |
| §2.1, §7.4 | **Fat is one continuous shell** with regions as weights, not one shell per region | Separate shells would leave seams where regions meet, contradicting blended regions. *[Proposed correction]* |
| §3.3 | The rule that `λ` only pushes out applies to discovered collisions, not permanent contacts | Permanent contacts must also pull back |
| §5.5 | Joint-line masks stated by socket side and round side, not child and parent | At the hip the socket is the parent |
| §5.2 | Walking repeats, with a cap, when a particle moves more than one triangle in a substep | v0.4 let the match fall behind fast motion |
| §2.2, §2.4, §8 | Stale wording: joint-line masks added to the pipeline; generator also runs at tier rebuilds; editor window no longer assumed; skin anchor-line wording | Consistency |
| §0 | **[Deferred]** and **[Recorded]** tags defined | They were used but not defined |
| §2.1, §2.3, §2.4, §3.2, §3.4, §4.5, §5.2, §5.3, §5.5, §5.6, §10.1, §10.2 | Tagged **[Accepted]** | The developer re-read them |
| §13 | Register put in numeric order; new rows 53–55 | — |

## Changes in v0.4 (review round 3, 2026-10-02)

| Section | Change | Source |
|---|---|---|
| §2.5 | **[Accepted]**: topology fixed while simulating, changed only at explicit rebuild events with state transfer; tiers cover muscle rings and fat layers | Developer |
| §4.3 | Joint-kind treatment, envelope order and translating joints **[Accepted]**. Two extra options recorded for use only if the defaults fail: a bridged hole, and one combined mesh with painted weights | Developer |
| §9.2 | Editor window **deferred**: optional, decided at step 5; the slice is authored in code and the Inspector | Developer's question |
| §14 | Round 3 closed; only the reading list remains | — |
| header | Brief §9 items confirmed; brief moved to `archive/` | Developer |

## Changes in v0.3 (review round 2, 2026-10-02)

| Section | Change | Source |
|---|---|---|
| §1.2, §1.3, §3.3, §4.1 criteria, §4.3 overlap and symmetry, §5.4, §6.2, §6.3, §6.6, §7.1, §8 | Tagged **[Accepted]** | Developer |
| §6.5 | Knee muscle set accepted provisionally, to be revised by testing in 4c | Developer |
| §2.5 | **New:** changing resolution mid-simulation. Rebuild with state transfer; resolution tiers picked by a macro control; fixed topology refined to "fixed while simulating" | Developer's question and proposal |
| §4.1 | Mesh query cost estimated against capsules; faceting explained with sizes | Developer's question |
| §4.3 | **Enlarge the socket side**, not the round side; masking as a boolean union; which joint kinds lack a socket; joint-envelope alternatives; translating joints | Developer's correction and questions |
| §5.4 | Narrow-groove allowance clarified with the developer's V-groove picture | Developer |
| §7.1 | Release-triggered rebuild replaced by resolution tiers | Developer's proposal |
| §8 | Why skin was a geometric shell originally, and why that reason no longer applies | Developer's question |
| §14 | Round 3 questions, a reading list, and the brief §9 memory checklist | — |

## Changes in v0.2 (review round 1, 2026-09-26)

Re-review only these; everything else is unchanged from v0.1 apart from wording.

| Section | Change | Source |
|---|---|---|
| §1.1, §1.2, §1.4, §2.2, §3.1, §3.3, §12 | Tagged **[Accepted]** | Developer |
| §1.2, §3.3, A.1 | **Tiered response curve** added: rest band, graded corrective zones, hard limits. Built by stacking ranges | Developer's proposal |
| §1.3 | Clarified: bones are *authored* shapes that sliders transform; only soft tissue is *generated* | Developer's question |
| §2.1, §5.5 | Exposed regions move for **muscles as well as bones**. Covered regions are now derived from live contacts, not authored | Developer's correction |
| §2.3 | Slider effects table: girth from the muscle slider, length from the bone sliders; fat depth from the fat slider, fat extent from the bones | Developer |
| §2.4 | Data-flow diagram replaced with a plain table | Developer's question |
| §3.2 | Tethers never use pure slack; they use the tiered curve so tissue recentres gently | Developer's question |
| §3.4, §6.2, §11 | Graph colouring and Burst explained; a measured Burst test added to the plan | Developer's question |
| §4.1 | Bone representation **reopened as a two-way test in 4b**: analytic rounded-convex unions vs rigid triangle meshes on the same walking code as tissue | Developer's proposal (bones as meshes) |
| §4.3 | **Intentional overlap at the joint line** added as the proposed joint-space treatment; the centred-on-axis rule restated as a geometric rule that survives any representation; patella answered | Developer's proposal |
| §4.5 | Uniform and directional bone scaling; a Unity scaling pitfall recorded; rig scaling control left open | Developer |
| §5.4 | **No air gaps.** Normal contact is tight everywhere; the v0.1 "bridging" idea is withdrawn. Fat follows grooves on its inner surface and stays smooth outside by being thicker there | Developer's correction |
| §6.3 | Active contraction added as an open item; the mechanism already fits | Developer |
| §6.4, §6.5 | Muscle merging criteria; septum tether explained; omitted muscles' **volume is never dropped** | Developer's questions |
| §6.6 | Growth rule: the whole fleshy part scales, so the belly gains the most in absolute terms; tendons do not grow | Developer's question |
| §7.1 | Developer's smoothing-by-layer idea adopted, with a fixed layer count | Developer's proposal |
| §7.3 | What fat anchors to anatomically | Developer's question |
| §7.4 | Regions increase independently, bounded by their neighbours; the total slider scales all | Developer |
| §8 | Skin barely slides on fat, so **skin becomes membrane constraints on fat's outer surface**, not a separate layer with a loose contact | Developer's question; reopens shared particles for this one interface |
| §9.2–9.4 | Attachment map, editor window, generator inversion and "regenerated rest state" explained | Developer's questions |
| §10.1 | Popping metrics demoted to helpers; the developer's visual read is the gate | Developer |
| §14 | Replaced with this round's remaining questions | — |
| Appendix C | Glossary added | — |

---

## 0. How to read this

Every statement carries one of these tags:

| Tag | Meaning | How to treat it |
|---|---|---|
| **[Settled]** | Decided before the rework with a recorded reason. The rework looked at it and did not reopen it. | Reopen only with a reason. |
| **[Validated]** | Built, run, and a number came out. | Evidence. |
| **[Accepted]** | Proposed by the rework and approved by the developer in review. Logged in the decisions log. | Treat as decided. |
| **[Proposed]** | A recommendation, with reasoning and what would change it. | Awaiting the developer's call. |
| **[Challenged]** | An earlier decision or deferral this rework argues should be reopened. Paired with a *Proposed* alternative. | Read the reasoning, then decide. |
| **[Open]** | Undecided. Says what would settle it. | — |
| **[Deferred]** | Deliberately postponed to a named later step. | Revisit at that step. |
| **[Recorded]** | An alternative kept on file, to try only if the default fails. | Not scheduled. |

Reviewer short on time: read the change table above, then §14.

---

## 1. What this rework changes

### 1.1 One contact constraint, one substrate contract — [Accepted 2026-09-26]

Every sliding relationship in the body is the same constraint: a tissue particle held against a point on a surface, with the correction shared out to whatever particles define that surface point. Muscle on bone, fat on muscle, fat on bare bone, a muscle stacked on a deeper muscle, and dynamic collision between bodies that touch only sometimes are all instances of it. What differs is only where the surface point comes from.

That source is the **substrate query**, with one contract regardless of what the surface is. Tissue code consumes the contract and nothing else. Nothing above the skeleton assumes a bone axis, a grid alignment, or a single body underneath.

The brief's §5.6 caveats (correspondence, sign, separation) are the three things a substrate query has to provide in general. Once it does, every layer gets them.

**Could bones be meshes, so every substrate is the same kind?** Possibly, and it is a strong option. It is now one of the two candidates in the bone-representation test (§4.1).

### 1.2 Range is a property of every constraint, with a tiered response curve — [Accepted: ranges 2026-09-26, tiers 2026-10-02]

Distance, volume, area, contact and tether constraints all carry bounds on their measured quantity. A plain equality constraint is the case where the bounds coincide. This generalises the developer's deadzone idea from a constraint type to a field on every constraint.

**The developer's extension, adopted:** instead of a single band with force outside it, each constraint can carry a **response curve**:

```
 force
   ▲                                       ┃ hard limit
   │                                   ╱   ┃
   │                              ╱        ┃
   │                    ___---‾‾           ┃
   │        rest band                      ┃
 ──┼──────────[======]─────────────────────┃──▶ measured value
          no force     graded correction    never exceeded
```

- **Rest band:** any value in it is a valid rest. No force.
- **Graded zones:** outside the band, corrective force that grows with distance, getting stiffer the further out it goes.
- **Hard limit:** a value that is never exceeded.

This works with XPBD without new machinery. Stacking several range constraints on the same quantity, each with its own bounds and compliance, sums their forces. Each one switches on at its own bound, so the total force is continuous and stiffens in steps. A hard limit is the outermost range with zero compliance. Details in §3.3 and Appendix A.1.

It also fits real tissue. Skin and tendon have a well-known J-shaped stress-strain curve: nearly free at first, then stiffening sharply as collagen fibres straighten. A two- or three-tier curve is a close approximation to that.

One caution: many hard limits acting on the same particles can fight each other and jitter. Reserve them for true extremes.

### 1.3 Soft tissue is generated; bones are authored — [Accepted 2026-10-02]

v0.1 said "the authored asset is a generator, not a particle list." That was ambiguous about bones. The intended meaning matches the developer's understanding:

- **Bones are authored.** The asset stores each bone's shape: primitive parameters, or mesh vertices, in bone-local coordinates. Sliders *transform* that shape by scaling it. They do not regenerate it.
- **Muscle, fat and skin are generated.** The asset stores their *definitions*: attachment sites, belly profiles, depth order, fat thickness fields, the attachment map. Particles and constraints are built from those definitions at load. When a slider moves, only their rest state is recomputed (§9.4).

### 1.4 XPBD now — [Accepted 2026-09-26]

Adopted at the start of 4b. Reasoning in §3.1.

---

## 2. Architecture

### 2.1 Layer stack — [Settled], with the substrate rule [Accepted]

```
Skeleton   kinematic rigid shapes; no particles
  └─ Muscle   one body per muscle group, pinned at origin and insertion
       └─ Fat     one continuous shell; regions are weights on it (§7.4); inner surface rides a composite substrate
            └─ Skin    membrane constraints on fat's outer surface (§8)
                 └─ Cloth (future) · Detail attachments (late)
```

**The substrate rule:** a layer's inner surface rides on a substrate made of the *exposed* surfaces of the layers beneath it.

| Layer | Its substrate | Provides substrate to |
|---|---|---|
| Bone | none | muscle; fat where bone is exposed |
| Muscle | bone; a deeper muscle where stacked | fat; a shallower muscle where stacked |
| Fat | composite: exposed muscle + exposed bone | skin (shared surface, §8) |

**Which regions are exposed, and do they move? — [Accepted 2026-10-02]** Both bone and muscle regions move. v0.1 treated only joint surfaces as moving. The developer pointed out that a shallower muscle sliding over a deeper one moves the region it covers.

The rule is now: **a surface region is exposed unless another body is in contact with it, or it lies inside another body.** Covered regions are read off the live contact constraints each substep (§5.5), so nothing about them needs to be authored except the fixed attachment footprints at origins and insertions.

### 2.2 Frame pipeline — [Accepted 2026-09-26]

```
Animator poses bone Transforms                        (before physics; never touches the mesh)
→ bone shapes take their pose; joint limits clamp; helper bones (patella) computed; joint-line masks set from the joint angles (§5.5)
→ tether targets in bone-local space converted to world space
→ for each substep s = 1..N:
     predict:  x* = x + v·Δt_s + g·Δt_s²
     refresh covered-region masks from the previous substep's contacts
     project, in order:
        intra-body     distance, volume; skin area and bending on fat's outer surface
        tethers        tissue to bone-local targets; muscle-to-muscle septa
        contacts       inner to outer: muscle↔bone, muscle↔muscle, fat↔substrate
                       each one: surface query, normal update, then friction (a position correction, §5.4)
        discovered     collisions from the broad phase (same constraint, one-sided)
        hard floors    hard volume tiers once more, so no contact can crush a tet past its floor (§3.4)
     update:   v = (x* − x)/Δt_s ;  x = x*
     damp:     velocity pass: each constraint slows the rate its value changes, ∝ its stiffness (§3.5)
→ fat's outer-surface particles written to the render mesh (optional render-time subdivision)
```

Physics at 30 Hz with N substeps of one iteration each; rendering at 60 fps, interpolated between the last two physics states. N must satisfy the substep rule in §3.5. **[Validated 2026-10-03 in 4b-1]**, built as `XpbdWorld.Step`. **The contacts slot was filled in 4b-2b (2026-10-09).** Friction was first planned for the velocity pass and moved: see §3.5.

### 2.3 What each slider drives — [Accepted 2026-10-02]

A slider changes the rest state of the affected bodies; the solver drives to the new equilibrium from wherever the particles currently are. **[Validated]** on the muscle bulge (brief §5.5).

| Slider | Drives | Does not drive |
|---|---|---|
| Bone length | bone shape along its axis; attachment site positions, so **muscle length and path**; the **extent** of fat and skin along the limb | muscle girth; fat depth |
| Bone thickness | bone cross-section; attachment sites move outward with the surface | muscle girth; fat depth |
| Muscle volume | muscle **girth** along its fleshy part (§6.6) | muscle length, which comes from its bones |
| Fat total and regional | fat **depth** (thickness) | fat extent across the body, which comes from what it covers |

Muscle girth independent of bone length is **[Settled 2026-04-25]**. The table extends the same principle: each layer's "along" dimensions come from the skeleton, each layer's "thickness" comes from that layer's own slider.

Regeneration order, since later items depend on earlier ones:

1. Bone parameters give bone shapes.
2. Attachment sites are stored in normalised bone-local coordinates, so they follow for free.
3. Muscle rest shape: rest length from the sites; girth from the volume slider.
4. Fat rest thickness field from the fat sliders; fat rest shape from the new muscle surfaces (§7.1).
5. Skin rest lengths and areas from fat's new outer surface.
6. Constraint rest values and bounds updated in place.

### 2.4 Data flow — [Accepted 2026-10-02]

What v0.1's arrow diagram meant, in words:

| Stage | What it is | When it runs |
|---|---|---|
| **Anatomy asset** | The authored data: bone shapes, muscle attachment sites and profiles, fat regions, the attachment map. Edited in code and the Inspector for the slice; possibly an editor window later (§9.2). | Edited by hand, saved in the project |
| **Generator** | Code that reads the asset plus current slider values and builds everything the solver needs: particles, constraints, which body rides on which. | When the character loads, and at resolution-tier rebuilds (§2.5) |
| **Rest-state pass** | The part of the generator that only recomputes what each constraint considers "at rest". Never moves particles. | Every time a slider moves |
| **Runtime bodies** | The particles and constraints the solver actually simulates every frame. | Every frame |

### 2.5 Changing resolution mid-simulation — [Accepted 2026-10-02]

**Can the mesh change mid-simulation? Yes.** The fixed-topology decision was about never remeshing every frame, for example to follow deformation. Changing resolution at a discrete moment the player chooses is a different thing, and XPBD makes it cheap.

**Why it is cheap.** Between substeps, XPBD carries only particle positions and velocities. Every constraint's multiplier resets at the start of each substep, so there is no other hidden state to preserve. A body can therefore be rebuilt at a new resolution like this:

1. The generator builds the new body: particles, constraints, rest state.
2. Each new particle finds which old tetrahedron it lies in and takes the blended position and velocity of that tetrahedron's corners.
3. Layers above the rebuilt body re-find their substrate triangles with a one-off global search.

The result is a one-frame cost spike and no visible jump, as long as the blend is good. It is not a reset.

**Is it needed? Partly, and for thickness more than size.**
- **Overall size alone** does not need more particles. If an ogre is a fairy scaled up with the same proportions, the same particle count gives the same relative detail. Per-element compliance (§3.6) keeps the material consistent at both sizes and across tiers.
- **Thickness relative to the body** does. Fat ranges from a few millimetres to many centimetres on the same skeleton. With a fixed layer count, thick fat stretches its cells tall and thin, and badly shaped tetrahedra resist volume change strongly in one direction and weakly in another. More layers keep cells closer to cube-shaped. The same applies to muscle rings on a very heavily muscled body, whose cross-section can grow two or three times.

So resolution should follow how thick each tissue is, not how big the character is.

**The developer's proposal, adopted as the direction:** two controls. A **macro control**, a selector or coarse slider, picks a resolution tier for big changes and triggers a rebuild. The existing **fine sliders** adjust within the tier and never rebuild. Rebuilds then never happen during a drag, and the player can see when one happens. An alternative is switching tiers automatically when a slider crosses a threshold, with some hysteresis so it does not flicker. The separate control is simpler and keeps drags smooth.

**How to implement the switch — [Proposed]:**

| Option | How | Trade-off |
|---|---|---|
| **Rebuild and transfer** | the steps above | general; the generator needs this ability anyway. **Start here** |
| Prebuilt tiers | build each body at every tier in advance; switch and transfer | faster switch, more memory |
| Dormant layers | allocate the maximum layer count; simulate only the active layers, while inactive particles follow blended positions | no allocation at switch time; more complex bookkeeping |

**This refines a Settled decision, accepted 2026-10-02:** *topology is fixed while simulating, and changes only at explicit rebuild events, with state transferred by interpolation.* Tiers cover both **muscle rings and fat layers**.

---

## 3. Solver

### 3.1 XPBD with substeps — [Accepted 2026-09-26]

The deferral's stated cost was re-tuning. Everything tuned so far belonged to the abandoned sleeve prototypes, so the cost was zero, and every new constraint in this design would otherwise have been written twice.

What XPBD gives this project:

| Property | PBD | XPBD | Why it matters here |
|---|---|---|---|
| Stiffness parameter | relaxation factor `k`, no units | compliance `α` in real units | The aesthetic stiffness knob means the same thing at any substep count **above the substep rule's threshold (§3.5)**. Measured in 4b-1: the default jelly is 3.3% off its converged sag at 8 substeps, 1% at 16, but 12% at 4. |
| Muscle:fat stiffness ratio | drifts with iteration count | a stable material property | The ratio is what makes fat drape over muscle. It should not drift with the frame budget. |
| Scale and resolution | no length in the model | physically consistent across body size and mesh resolution, **provided compliance is computed per element (§3.6)** | Success criterion 2 forbids per-body-type correction, and resolution tiers (§2.5) must not change how tissue feels. |
| Rigid bones that can be pushed back (§4.4) | ad hoc | a published formulation exists (Müller et al. 2020) | The two-tier bone idea has a standard path only under XPBD. |
| Iterations vs substeps | many iterations per step | few substeps, one iteration each | Iterations were measured irrelevant to the joint failure. Substeps also reduce tunnelling under animation. |

"5–20 solver iterations per frame" in the older docs becomes "N substeps per 30 Hz step, one iteration each."

### 3.2 Constraint set — [Accepted 2026-10-02]

Five constraint types cover the design. Fibers, tethers, collision and joint-region flesh are uses of these.

| Type | Measured quantity | Particles | Typical curve | Used for |
|---|---|---|---|---|
| **Distance** | length between two points | 2 (either may be a fixed target) | joint flesh: wide rest band; skin: stiff when stretched, free when compressed; fat edges: soft first stretch tier (§5.4); tethers: see below | structural edges; fibers; **tethers** |
| **Tet volume** | signed volume | 4 | rest band around rest volume; hard floor above zero so a tet never inverts | muscle and fat interiors |
| **Triangle area** | area | 3 | stiff above rest, free below | skin |
| **Bending** | distance across a shared edge | 4 | soft | skin smoothing |
| **Surface contact** | distance from the particle to its substrate point, along the normal | 1 + up to 3 | tight (§5.4) | every sliding interface; every discovered collision |

Math in Appendix A. The surface contact constraint is the validated point-triangle coupling from `SoftbodyLayersV1`, with the sample taken from the substrate contract and the normal taken from the sample rather than a bone axis.

**Tethers.** A tether is a distance constraint whose far end is a point fixed in a bone's local frame, or a point on a neighbouring muscle. Origin and insertion are tight tethers on a footprint of particles. A loose fascial attachment is a tether that allows some sliding.

**Would a slack tether float around freely? — answered.** With a pure slack band, yes, within the band. That would not detach the tissue: the contact constraint still holds it against the surface, so it can only slide along it. But any steady force, gravity included, pushes it to the edge of its slack and it rests there, off-centre. The rest pose then depends on which way the limb was pointing, and tissue visibly creeps downhill by the slack distance.

**Resolution — [Accepted 2026-10-02]:** tethers never use a pure slack band. They use the tiered curve (§1.2) with a very soft zone around rest, so the tissue is always gently pulled back toward centre, then stiffer zones, then a hard limit on how far it can ever slide.

**A tether needs a row of particles, not one — measured in 4b-2b (2026-10-09), and the developer's direction (2026-10-10).** A test pad of soft tissue (3 kPa, 6 mm cells, 17 g) was first tied by one string on one particle. Its whole along-bone weight, 82 mN, went through one node. The next tet was crushed to its volume floor, and the floor pushed the tied particle 1.2 mm into the bone. Tied along a whole end row (7 particles) the same pad hangs cleanly: contacts within 8 µm, forces balanced to 0.3%. Tethers belong at a body's ends, as a muscle's are at its origin and insertion, and on a footprint. The tether used in 4b-2b is temporary test scaffolding (`ContactScenario.AddTemporaryTether`: an ordinary distance constraint to a pinned particle, with a string-like curve). The tether system proper is 4b-5 and 4c.

### 3.3 Range and tier semantics — [Accepted: ranges 2026-09-26, tiers 2026-10-02]

For one range constraint with bounds `[min, max]`:

```
if value > max:   C = value − max
elif value < min: C = value − min
else:             inactive this substep; λ := 0
```

The nearer bound is projected. A constraint with `min = max` is an ordinary equality constraint. Permanent contacts have both bounds, so they push a particle out when it is too close and pull it back when it drifts too far. Discovered collisions have no upper bound, so they only ever push out. **[Built 2026-10-09]**: that is all the difference there is. The same record and the same update serve both, and no `λ` clamp is coded, because a value above the surface is inside every band of a curve with no upper bound.

A **tiered curve** is several of these on the same quantity, nested, each with its own compliance:

| Tier | Bounds | Compliance | Effect |
|---|---|---|---|
| 1 | the rest band | soft | first corrective force outside the rest band |
| 2 | wider | stiffer | adds on top once the value passes tier 2's bounds |
| hard | widest | zero | never exceeded |

In code these can be one constraint record holding up to three bound pairs and three multipliers, so the cost is one evaluation, not three lookups. **[Validated 2026-10-03]**: built that way (`TierCurve`). The settled force is continuous across every boundary; a weight swept through all tiers settles within 0.08% of the curve and never passes the hard limit.

**A constraint's tiers are solved together — [Accepted 2026-10-10], found in 4b-2b.** The first build took the tiers one after another within a substep: tier 1 moved the particles, then tier 2 measured again and moved them further. Tier 1 never saw what tier 2 did. It sized its push for a value further out than where things ended up, and the pair came out stiffer than authored: tier 2 behaved as if stiffer by the factor (1 + w/α̃₁). The 4b-1 test above did not show it, because that factor was 1.002 there. A contact's gaps are tiny, and it showed at once:

| substeps | two stacked soft tiers, one after another | solved together |
|---|---|---|
| 4 | 12.4% off the authored curve | 0.002% |
| 8 | 3.7% | 0.002% |
| 16 | 1.0% | 0.002% |

Nested bands mean a value far outside is outside several bands at once, so several springs act together and their forces must add at the same final value. `Xpbd.SolveTiers` finds that value in one step (Appendix A.1). It is exact for distance and contact, where the value changes in a straight line with the correction. Volume does not, so it still takes its tiers in turn. No tissue has two soft volume tiers today; if one ever does, this applies to it **[Open]**.

**Its cost:** about 85 ns more per update in plain C# (a contact's normal update went from about 85 to about 170 ns). Every distance constraint pays it too: the edge-heavy 4b-1 tests take about 9% longer. It is plain arithmetic, three short loops over at most three tiers, and a candidate for tightening when the solve is profiled (4c-4).

**Its effect on 4b-1's numbers:** small. The hanging box's top edges stretch past their 30% tier, so its sag moved a little: 8 against 16 substeps is 2.55% (was 2.64%), 4 against 8 cells 9.78% (was 9.55%). All 25 earlier tests still pass.

**Hard volume tiers get up to 4 passes per substep [Accepted 2026-10-03].** Volume is cubic in the corner positions, so one linear correction can land well short of the bound when a tet arrives badly crushed. With a single pass, a weak-volume tet (K/E = 0.1) under violent motion inverted (V/V₀ = −0.011); with up to 4, the floor held at exactly 0.300. The repeats cost nothing when the floor is not violated. Distance needs none: both ends move along one line, so one correction is exact.

### 3.4 Solve order, coupling, and parallelism — [Validated] dominance; order and layout [Accepted 2026-10-02]; final hard pass [Accepted 2026-10-03]

Corrections in a shared constraint are divided by inverse mass, so inner-layer dominance falls out of the mass ratio (muscle 4 : fat 1, measured working) rather than a master/slave rule. **[Validated]**

Fixed order inside a substep: intra-body, then tethers, then contacts inner to outer, then discovered collisions, **then the hard volume floors once more**. Each layer finds its own shape before the layer above is fitted to it.

**Why the last pass — [Accepted 2026-10-03].** When two hard limits conflict, whichever is projected last wins. A tet pressed by a plane to 10% of its height ended at 0.16–0.19 of its rest volume, under its 0.30 floor, because the plane ran last. The 4b-1 blob drop then inverted 14 bottom tets on impact. Re-projecting only the hard volume tiers at the end of the substep gave 0 inversions. The price is clipping: the drop's deepest floor penetration was 0.0065 units for a substep. §10.1 makes inversion zero-tolerance and clipping small-tolerance, so the floor should win. The developer judged the clipping acceptable on the visual read. Expect the same trade-off where tissue is pinched between bones (4g).

**Not adopted: alternating the sweep direction.** Reversing the constraint order every other substep, to cancel solve-order drift, left a permanent 0.077 units/s jitter in a hanging box. The plain fixed order showed no drift.

**Constraint graph colouring, explained.** The solver works through constraints one at a time, each seeing the positions the previous ones produced. To use several CPU cores, you want many constraints processed at once. Two constraints that share a particle cannot run at the same moment, because both would write that particle and one write would be lost. Graph colouring assigns each constraint a colour so that no two constraints of the same colour share a particle. All constraints of one colour then run in parallel, and the colours run one after another. A chessboard is the picture: every black square can be worked on at once because no two touch.

**Burst and Jobs.** Burst is Unity's compiler that turns a restricted subset of C# into fast native code with vector instructions. The Job System splits work across CPU cores. They are used together.

**What to do now — [Accepted 2026-10-02]:** nothing parallel yet, but since the solver is being rewritten for XPBD anyway, write it Burst-ready from the start: particle data as flat arrays of plain structs, no Unity object references inside the solve loop. Porting later is then mechanical. Discrete bodies give easy coarse parallelism first (independent bodies on separate cores), before colouring within a body is needed.

### 3.5 Substeps, damping — rule and method [Accepted 2026-10-03]; values per scene [Open]

**The substep rule — [Accepted 2026-10-03, measured].** Substep count changes cost and not how tissue behaves *only above a threshold*. One solver pass per substep carries a correction about one element. A constraint whose waves travel faster than that cannot keep up, and the tissue behaves **softer** than its material. The condition, for the fastest wave in a body:

> h · √(M / ρ) / a ≲ 1  — h substep length, M the largest modulus (usually the volume modulus K), ρ density, a element size

Measured on a hanging box (4 × 8 × 4 cells, a = 0.075), sag compared with 64 substeps:

| substeps | soft volume (K/E = 1) | default jelly (K/E = 10) | fat-like (K/E = 50) |
|---|---|---|---|
| 4 | +8.7% | +12.4% | +19.7% |
| 8 | +2.2% | +3.3% | +6.4% |
| 16 | +0.6% | +1.0% | +1.9% |

The error quarters each time N doubles. The done-when "4 vs 16 within a few percent" failed (11.3%); the developer replaced it with "8 vs 16" (2.3%) plus this rule. Consequences: stiffer volume and smaller elements both raise the N a body needs, so thin fat layers with near-incompressible fat may need many substeps. That is an input to the 4c-4 budget. A body's N can be computed from its stiffest tissue and smallest element rather than tuned.

**Damping — [Accepted 2026-10-03].** Stiffness-proportional (Rayleigh) damping: each constraint resists the rate its value changes with a force τ × its active stiffness. **τ, a relaxation time in seconds, is one value per tissue** and is independent of element size and substep count. It damps fast jitter much more than slow wobble. It is applied in a **velocity pass after the positions are solved**, implicitly per constraint, so it can slow motion but never reverse it.

The developer first chose damping inside each constraint's position update (Macklin et al. 2016) over per-body velocity damping, which would also slow falling and later make tissue lag a moving limb. Inside the position update, with many constraints sharing particles, damping shifted where bodies came to rest: +10% sag at τ = 0.01 and +55% at τ = 0.05 at 4 substeps. In the velocity pass the shift is 0.002% across a 25× range of τ when fully settled. The test suite stops each run earlier, at a looser settle threshold, and reads 0.17%; either way damping changes only how fast a body settles. At rest every velocity is zero, so damping cannot touch rest shape. This is the same split Müller et al. (2020) use.

**Contact friction is not in this pass — [Accepted at the 4b-2b plan, 2026-10-09].** Earlier versions of this document put it here. Friction on velocities alone can stop a particle on a slope but cannot hold it: each substep moves the particle g·sin θ·h² down the slope before any velocity is touched, so it creeps at g·sin θ·h (14 mm/s at 20° and 8 substeps). Friction is instead a position correction applied with each contact (§5.4, A.6). Müller et al. also apply the holding part during the position solve.

Side effect, seen on the visual read: the slowest wobble is damped weakly, so a resting blob rocks slightly before it stops. Raise τ if that is ever unwanted.

**Values [Open]:** N and τ are chosen per scene with the rule above. The 4b-1 blob uses N = 8 and τ = 0.01 s.

### 3.6 Compliance from material values — [Accepted 2026-10-02]; formula [Validated 2026-10-03 in 4b-1]

**The problem the sanity check found.** Earlier versions said XPBD's compliance makes tissue behave the same at ogre and fairy scale. That is only half true. Compliance has units, but a single compliance number per tissue still means different things on different element sizes. The same spring setting between points 1 cm apart and between points 10 cm apart makes materials of very different firmness. Two places would break:

1. **Resolution tiers (§2.5).** Switching to a finer tier makes elements smaller. With one compliance per tissue, fat would suddenly feel firmer or softer after a rebuild, which is the visible jump the tiers must avoid.
2. **Body size.** An ogre's elements are larger than a fairy's, so the same number would make the ogre's tissue behave like a different material.

**The fix.** Each tissue has one **material value**, a stiffness per unit size, and that is what gets tuned by eye. Each constraint's compliance is computed from that value and the element's rest size whenever the generator builds or rebuilds rest state:

| Constraint | Compliance from |
|---|---|
| Distance (edges, fibres, tethers) | material value, edge rest length, and the cross-section the edge stands for |
| Tet volume | material value and the tet's rest volume |
| Triangle area (skin) | material value and the triangle's rest area |
| Contact | the interface's modulus and thickness, and the surface area each particle stands for |

A finer tier of the same fat then feels the same, and an ogre is made of the same material as a fairy. The stiffness knob stays aesthetic; it is set per tissue rather than per constraint. There is no runtime cost, since compliance is computed alongside rest state.

**The formula — [Accepted at the 4b-1 plan, 2026-10-02].** One rule for every constraint that measures a strain:

> **α = R² / (M · V)** — R the rest value, M the modulus (Pa), V the volume of material the element stands for

| Constraint | R | V | α |
|---|---|---|---|
| Distance | rest length L₀ | Σ over tets sharing the edge of V_tet / 6 | L₀² / (E · V_e) |
| Tet volume | rest volume V₀ | V₀ | V₀ / K |
| Triangle area (4h) | rest area A₀ | A₀ · skin thickness t | A₀ / (M · t) |
| Contact (4b-2b) | interface thickness t | A · t, with A the surface area the particle stands for | t / (M · A) |

*Why it works:* XPBD stores energy C²/(2α) in a constraint. With this α that becomes ½ · M · (C/R)² · V, which is modulus × strain² × volume, the energy of a continuous block of the material. Summed over elements it is the body's energy whatever the element size.

**Contact is covered by the same rule — [Accepted at the 4b-2b plan, 2026-10-09], the developer's question.** A contact measures a gap, whose rest value is 0, so there is no rest size to take a strain of. Earlier versions gave it a form of its own. The developer asked whether raw metres would do, since the length of the connection would then matter. The answer was to give the connection a length: the interface is treated as a thin layer of thickness t between the particle and the surface (in the body, the fascia between layers, or the covering of a bone). Gap ÷ t is then a strain, tier bounds are fractions of t, and the rule above applies with R = t and V = A · t. A thicker interface is both softer and looser; a thinner one firmer and tighter. The thickness is a length to measure against, not an offset: the particle still rests on the surface. It does not change with mesh resolution. Whether it scales with body size is the firmness-by-size question below.

What goes with it:
- **Tier bounds are written as strains**, turned into absolute bounds per element. Each tier adds its own modulus.
- **Mass is lumped from the tets**: each corner gets ρ · V_tet / 4.
- **A tissue is authored as** density ρ, firmness E, a volume ratio K/E, τ, and a stretch and a volume tier profile (`TissueMaterial`).

**Confirmed by test — [Validated 2026-10-03].** A hanging box at 3, 4, 6 and 8 cells across, 32 substeps, default jelly:
- **Per-element compliance converges.** 4 vs 8 cells differ by 9.8%, 6 vs 8 by 3.3%.
- **The remaining gap is coarse-mesh "locking".** Coarse tets resist bending that keeps volume constant, so a coarse mesh is stiffer than the material. It is worse for nearly incompressible fat: 15% between 4 and 8 cells at K/E = 50. Resolution tiers (§2.5) will show it, so the finer tier of a stiff-volume tissue may look slightly softer.
- **The control behaves as predicted.** One α for every edge, matched at 4 cells, makes the finer mesh stiffer. *(Edge- and volume-only control numbers: see `outputs/4b-1/resolution_independence.txt`.)*

**One consequence to decide on.** With the same material at every size, bodies behave like real bodies of that size. Weight grows faster than strength as things get bigger, so an ogre's flesh sags and jiggles more relative to its size than a fairy's. That is physically right and needs no per-body correction. If the art direction instead wants every size to look equally firm, that is one global "firmness by size" style setting, not a per-body fix. **[Open: test before deciding.]** The developer will judge it from results: a scaled-blob comparison in 4b-1, then the ogre-to-fairy presets at step 8.

**4b-1 numbers — the scaled-blob comparison.** The same 0.4-unit blob at 0.5×, 1× and 2×, drop heights scaled to match, 120 kPa, 40 substeps so even the 0.5× blob meets the substep rule:

| | 0.5× | 1× | 2× |
|---|---|---|---|
| Same material: rests at (height / rest height) | 0.924 | 0.893 | 0.844 |
| Same material: peak squash on impact | 0.78 | 0.66 | 0.54 |
| Firmness scaled with size: rests at | 0.892 | 0.893 | 0.893 |
| Firmness scaled with size: peak squash | 0.67 | 0.66 | 0.63 |

With the same material, relative sag grows with size (7.6% → 10.7% → 15.6%), less than in proportion because the stiffening tier engages. Scaling firmness with size makes every size look equally firm. The scene (`Assets/Physics/Demo/XpbdBlobTest.unity`, size-comparison mode) shows both, baked at 40 substeps and played back at real speed. Run live at 8 substeps, the small blob would look softer than its material.

**Developer's read (2026-10-03):**
- **Both look natural.**
- **With firmness scaled, the bigger blob still jiggles more**, just less. Scaling firmness matches resting sag but not timing: wobble time grows with roughly √size whatever the firmness. So even the "equally firm" style keeps some size character.
- **Decision deferred** until a more finished model; step 8's presets remain the planned check.


---

## 4. Skeleton

### 4.1 Bone representation — [Open: two-way comparison in 4b]

The developer asked whether bones should simply be meshes so every substrate is the same kind. That is now one of two candidates tested side by side.

**Candidate A — analytic rounded-convex unions.** Each bone is a few pieces, each a convex core swept by a sphere of radius `r`. Capsules and spheres are the simplest members of this family. Pieces within one bone combine by *smooth union* to avoid normal jumps at seams.

**Candidate B — rigid triangle meshes.** Each bone is a closed triangle mesh in bone-local space, queried by the same surface-walking code tissue uses (§5.2). Every vertex has zero inverse mass and moves rigidly with the bone. These are geometry, not simulated particles, so the "no bone particles" decision still holds.

| | A: analytic rounded convex | B: rigid mesh |
|---|---|---|
| Code paths | separate from tissue substrate | **same** as tissue substrate |
| Shape freedom | convex pieces only; concave shapes need several pieces | **any closed shape**, concave included (§5.3) |
| Non-uniform scaling | core scales exactly; `r` stays in world units | **exact**: scale the vertices, recompute normals, on slider change only |
| Seams between pieces | valleys need smooth union | none; a valley is just modelled geometry |
| Normals | exact and smooth | smooth only as far as mesh resolution and interpolated normals allow; facets on curved articular surfaces |
| Query cost | cheapest: one closed-form test per piece | a handful of triangle tests per particle per substep |
| Authoring | numeric parameters | modelled in a tool, or generated from primitives then edited |
| Resistible bones later (§4.4) | capsule-capsule contact is easy | mesh-mesh contact is harder |

**Current lean:** B removes three problems at once (seams, the convexity limit, scaling `r`) and unifies the code. Its costs are query speed and faceting on curved joint surfaces. A's costs are expressiveness and seam handling. The test decides.

**How much slower is a mesh query? — answered (estimates, to be measured by criterion 4).** Rough floating-point operation counts per query:

| Query | Approx. operations |
|---|---|
| Capsule | ~20 |
| Rounded convex piece with ~20 core vertices | ~150–600, depending on method |
| Mesh, closest point stays inside the remembered triangle | ~60–100 |
| Mesh, closest point reaches an edge, so neighbours are checked | ~600–1,200 |

**Measured for candidate A (4b-2, plain C# in the editor, no Burst), nanoseconds per query:** sphere 206, capsule 289, rounded cylinder 365, rounded triangular prism 1,530. Whole bones with the smooth-union correction: femur 663, tibia 5,139, patella 368; all three bones asked for one point, 4,286. For scale, one constraint update is about 290 ns. The prism is the expensive piece: it is eight triangle tests, and because the shin crest runs along the whole shaft, 80% of tibia queries need the correction (7% for the femur). A cheaper prism query is possible if candidate A wins. The matching mesh numbers come from 4b-3.

The second mesh row is the early-out: if the closest point on the remembered triangle lies inside it rather than on an edge, no neighbour can be closer locally, so the walk stops after one test. Under normal sliding most substeps take the early-out.

What matters is the share of total work. A tissue particle already spends very roughly 200–400 operations per substep on its own distance and volume constraints. So against a mesh bone, a particle adds about a quarter on a typical substep and two to four times on a substep where it crosses a triangle edge. Against a capsule the addition is negligible. Only particles touching bone pay this: muscle undersides and fat over bare bone. Muscle-on-muscle and fat-on-muscle queries are mesh walks whichever bone candidate wins, so candidate B adds no new *kind* of cost.

**Why faceting matters at a joint — answered.** A mesh approximates a curved surface with flat triangles. Two effects follow:

1. **Ripple.** Tissue sliding over a faceted curve rises and falls slightly as it crosses each flat panel, instead of riding a perfect circle.
2. **Wobble at the overlap.** The rotational-symmetry rule (§4.3) holds exactly for a true cylinder. A faceted cylinder only matches itself after rotating by a whole facet. In between, the overlap region and the intersection line shift slightly as the joint turns.

Both are the size of the facet's *sagitta*, the gap between the flat panel and the true curve at the panel's middle. For the knee's condyle radius of 0.11:

| Segments around the condyle | Sagitta | Compared with the 0.008 cartilage gap |
|---|---|---|
| 16 | 0.0021 | about a quarter |
| 32 | 0.0005 | under a tenth |
| 64 | 0.0001 | negligible |

So faceting is a minor cost, fixed by using finer triangles in articular regions only. Interpolated normals already keep the push direction smooth.

**The test, inside 4b — criteria [Accepted 2026-10-02]:** build the knee bones both ways behind the same contract. Compare on:

1. Silhouette at the shin crest and patella on a thin character.
2. Slide smoothness of a test blob crossing the shaft-to-condyle transition.
3. Behaviour of the joint-line overlap (§4.3) through the full flexion range.
4. Query time per particle.
5. Behaviour under directional scaling.

**What a "normal jump" is, and why it matters.** The contact constraint pushes a particle along the surface normal. In a union of shapes, a particle is pushed out of whichever shape is nearest. Where two shapes overlap they form a V-shaped valley. As a particle slides across the bottom of that valley, "nearest shape" switches from one to the other in a single step, and the push direction swings abruptly, say from straight out of the shaft to straight out of the condyle. The particle gets a sideways kick, like a ball rolling into a V-groove and bouncing. Repeated every time tissue crosses, that reads as jitter or popping. Smooth union rounds the valley so the normal turns gradually. A mesh avoids the issue by modelling a rounded valley directly.

**"Never smooth across bones" — what about the joint space itself?** Smooth union would fill the gap between femur and tibia with a fillet that does not move properly as the joint bends. The proposed treatment of the joint space is the developer's intentional-overlap idea in §4.3.

### 4.2 Surface query contract — [Built and Validated 2026-10-09, 4b-2]

Shared by both candidates and by tissue; defined in §5.1. Built for candidate A in `Assets/Physics/Substrate/`: the sample reports which piece won (`element`), and the query takes a set of excluded pieces that are skipped before the smooth union. Region masks (part of a piece's surface) arrive with the joint line in 4b-5.

### 4.3 Joints — [Settled] + [Validated] + [Accepted]

- **Joint limits are mandatory** and live in the rig. **[Settled; built in `KneeBonesV1`]**

- **Intentional overlap at the joint line — [Accepted 2026-10-02], the developer's idea.** Enlarge one bone's articular end so it overlaps the other bone instead of leaving a crevice at the joint line. The line where the two surfaces intersect becomes the junction where sliding tissue is handed from one bone to the other (§5.5). There is no gap for tissue to fall into, which was the failure the sleeve prototypes kept finding.
  - **Which side to enlarge: the socket side** *(developer's correction; v0.2 said the rounder side)*. The ball of a ball joint, or the cylinder of a hinge, is partly exposed depending on the angle: at the knee, the front of the condyles is uncovered and the patella rides on it. Enlarging that side would change surfaces tissue actually slides over. The socket's articular surface is always in contact with the ball, so an enlargement there always stays hidden inside the ball. At the knee, the tibial plateau's rim is raised to wrap the condyles.
  - **Masking works like a boolean union.** Each bone loses the part of its surface that lies inside the other. The walkable surface is the outer surface of the union of the two bones, and its crease is the intersection line. Nothing has to compute an actual mesh boolean: per-region masks plus the junction along the intersection line give the same result. Because the round side is rotationally symmetric, the socket's masked region is constant in the socket bone's own frame, and the ball's masked region simply rotates with the joint angle.
  - **Silhouette limit:** the enlargement stays inside the real joint's outer envelope. In reality the joint line is filled by the joint capsule, ligaments and menisci, so the knee is genuinely wider there than either shaft. The enlarged socket stands in for those tissues.
  - **Measurement change:** articulating bones now overlap by design. The articular metric becomes "overlap depth stays constant" instead of "gap stays constant". The shaft-gap metric is unchanged.
  - **Open risk:** the intersection line is a concave corner. Tissue crossing it changes normal abruptly. Crossing muscles are tethered at both ends and bridge over this corner rather than sliding across it, so the exposure is mainly fat at the sides of the knee. Measured in the 4b test.

- **Which joints the socket rule fits — [Accepted 2026-10-02].** Most joints have a clear socket side. For those that do not, the default is to treat them like ball joints wherever that works, and fuse those that barely move:

  | Joint kind | Examples | Fits? | Treatment |
  |---|---|---|---|
  | Hinge | knee, elbow, finger joints | yes | socket = the concave side (plateau, ulnar notch) |
  | Ball and socket | hip, shoulder | yes | socket = acetabulum, glenoid |
  | Pivot | forearm rotation at the elbow, top of the neck | yes | socket = the ring the rotating bone turns in |
  | Ellipsoid | wrist, knuckles | approximately | treat as a ball joint |
  | Saddle | base of the thumb, sternoclavicular | no clear socket | treat as a ball joint; small and low silhouette |
  | Plane / gliding | carpals, tarsals, spinal facets | no | barely move; fuse into one rigid bone, as game rigs already do |
  | Nearly immobile | pubic symphysis, sacroiliac | no | fuse |
  | Scapula on the ribcage | shoulder blade | **no**: not a true joint, it slides over the ribs | needs its own treatment; a question for the shoulder, not the knee or hip |

  **Extra option, only if the defaults fail — the developer's: a bridged hole.** Leave a hole in each bone's mesh at the joint and join the two rims with a loop of faces. The loop's vertices sit on the two rims and move with their bones, so the loop stretches and folds as the joint moves. Sliding tissue walks from one bone onto the loop and on to the other with no junction needed. Its weakness is that the loop's faces crease or pinch over a large range of motion, so it suits small-range joints, which is where it would be used. It is the simplest case of the painted-weight envelope below, with every vertex fully on one bone or the other.

- **The joint envelope — order [Accepted 2026-10-02]; which one the knee needs is [Open].** Options, tried in this order:
  1. **Enlarged socket** (above). Rigid, invariant, cheapest. The default.
  2. **Helper cuff.** A separate rigid shape over the joint line on a helper bone turned half as far as the joint, the same mechanism as the patella. The developer is sceptical of this one, so it is tried only if the enlarged socket's silhouette looks wrong.
  3. **Soft capsule.** A small deformable sleeve tethered to both bones' rims. The most anatomically correct, since a real capsule folds. It brings back a soft body spanning a bending joint, the structure that failed in the sleeve prototypes, though much smaller and pinned at both ends. Only if 1 and 2 both fail.

  Not an envelope on its own: **fat pads.** Real joints have them, such as the one under the kneecap. Fat already fills hollows (§7.2), but fat follows whatever is underneath, so it cannot replace a rigid envelope.

  **Extra option, only if the defaults fail — the developer's: one combined mesh over the joint with hand-painted weights.** A single mesh spans the joint, and each vertex follows a blend of the two bones' motion set by a painted weight. This is ordinary character skinning, applied to the envelope rather than the character, and it is joint option 4 from 2026-09-11 (blended anchor weights) in a new place. It fits the substrate contract unchanged: a mesh whose vertices are re-posed each frame and never simulated. It needs no rotational symmetry, because its shape is defined for every pose. Its known weaknesses are skinning's: a simple linear blend loses volume on the inside of a deep bend and pinches under twist. Dual-quaternion skinning is the standard fix. The weights must come from somewhere, which ties it to the authoring question in §9.2.

  At the knee the sides of the joint line show as a slight groove on lean people, so a rigid envelope that leaves a small groove is realistic. *Would settle it:* the developer's visual read of the knee's sides at full flexion in the 4b test.

- **The rotational-symmetry rule — [Accepted 2026-10-02].** "An articular piece is centred on the axis it rotates about" was validated for one primitive in one prototype. The underlying rule is geometric: **the round side's articular surface must be rotationally symmetric about the joint's rotation axis over the range where the other bone touches it.** A cylinder or sphere centred on the axis satisfies it, and so does a mesh whose articular region is a surface of revolution about the axis. With that property, the overlap keeps a constant shape as the joint moves. The socket side needs no symmetry at all, which is part of why enlarging it is free.

- **Bones that translate as they rotate — [Accepted 2026-10-02]: follow the rig's motion, no special handling.** Some real joints translate as they rotate: the femur rolls back on the tibia, the jaw slides forward as it opens wide. The symmetry rule applies to the motion the *rig* performs, and game rigs rotate each bone about a fixed pivot, so the anatomical translation never reaches the simulation. The developer judged the visual difference small. If a rig ever does translate a bone, the masks are recomputed each frame anyway; enlarging the socket enough to cover the worst-case gap would be the fix. The patella already slides as a helper bone and keeps a constant radius from the condyle axis, so it obeys the rule as it stands.

- **Helper bones.** The patella holds the quadriceps attachment line off the condyles. **[Validated]**
  - **Rig or physics? — answered:** rig. The patella is kinematic, positioned each frame by a formula of the flexion angle, before physics runs, the same as any other bone. In a real rig it becomes a helper bone driven by a constraint. A physics-driven patella, pulled by the quadriceps and patellar-ligament tethers and pressed into its groove by contact, is possible later once bones can be pushed by physics (§4.4). Nothing currently needs it.

- **Articulating and non-articulating bone pairs need separate measurements. [Validated]** This was v0.1's last bullet, restated. When checking whether bones collide, pairs that meet at a joint are *supposed* to touch, and with the overlap idea they overlap by design. Pairs that should never touch, like the femur and tibia shafts at full flexion, must stay apart. A single "smallest distance between any two bones" number is dominated by the joint, where it is always near zero, and hides whether the shafts are hitting. It read a flat −0.16 at every angle in `KneeBonesV1` for exactly this reason. So the two kinds of pair are measured separately.

- **Ball joints** (hip, shoulder) fit the same pattern: a sphere is rotationally symmetric about every axis through its centre. The socket rim marks a cap on the head. The recorded risk stands: the changing moment-arm direction is a muscle-path problem, tested at the hip slice.

### 4.4 Bone pose — [Settled] for the slice, [Proposed] beyond it, needs more thought

For the knee slice, bones are hard kinematic: the Animator pose, clamped by limits.

Beyond the slice, the developer's two-tier idea (bones that can be pushed back from their Animator targets by bone contact, environment contact, or tissue over-compression) would use the XPBD rigid-body formulation. Scheduled at step 7. The developer flagged this as needing more thorough consideration when it comes up; it does not block the slice.

### 4.5 Scaling under sliders — [Accepted 2026-10-02] + one [Open] item

- **Both uniform and directional scaling are supported.** Bone-length sliders scale along the bone axis; thickness sliders scale across it; a uniform size slider scales all three together. Both bone candidates handle this exactly.
- **Attachment sites and landmarks** are stored in normalised bone-local coordinates: fraction along the bone, offset in units of local radius. They follow any scaling with no per-site work.
- **A Unity pitfall to design around:** a Transform with non-uniform scale whose child is rotated gives the child a skew, which Unity cannot represent cleanly. So bone Transforms are never scaled. Scaling is applied to the bone shape data, and child bones are moved to the new joint positions.
- **Axes come from bone positions.** Rig conventions differ (Unity humanoid, Mixamo, custom), so each bone's axis is derived from its own position and its child's, never from an assumed local axis. **[Settled, brief §7.16]**
- **[Open] How the rig receives slider changes:** move child bones in the bind pose, keep a separate proportion layer on top of the animation, or something else. Decided at step 6, when a real rig first replaces placeholder Transforms. Does not block the slice.

---

## 5. The substrate and contact framework

### 5.1 The contract — [Accepted 2026-09-26; code form Accepted and Built 2026-10-09]

In plain terms: **given a point, the substrate answers four things.** Where the nearest point on the surface is. Which way is "out" there. How far away the point is, negative if it is inside. Which particles own that surface point, and in what proportions, so the correction can be shared with them.

```csharp
struct SurfaceSample {
    Vector3 point;          // nearest point on the substrate surface
    Vector3 normal;         // outward unit normal there, continuous across elements
    float   signedDist;     // positive outside, negative inside
    int     body;           // which substrate body
    int     element;        // piece id or triangle id
    int     p0, p1, p2;     // particles defining the point; −1 for rigid substrates
    float   u, v, w;        // their shares; ignored when rigid
}

struct SubstrateHint { int body; int element; }   // stored per sliding particle, updated each substep

interface ISubstrate {
    bool Sample(Vector3 p, ref SubstrateHint hint, out SurfaceSample s);
}
```

Example: a fat particle over the front of the thigh asks its substrate. The answer is a point on the rectus femoris surface, the outward normal there, a distance of 0.002 outside, and the three muscle particles of that triangle with shares 0.5, 0.3, 0.2. The contact constraint moves the fat particle and those three particles, by their shares and masses. It never needs to know it is dealing with a muscle.

**Form in code (accepted 2026-10-09).** The interface above is the idea, not the code: an interface call is a managed virtual call, which Burst cannot compile. In code the two structs are as written, each substrate kind is a static class working on flat arrays (`AnalyticBones.Sample(set, body, p, excludedPieces, ref hint, out sample)`), and one `Substrate.Sample` picks the kind with a `switch` on a `SubstrateKind` byte. `Sample` returns false when the substrate has no surface to offer. `element` is the piece id within its bone, or the triangle id within its mesh.

Implementations: **AnalyticBone** (candidate A; **built 4b-2**), **Plane** (a floor, or the plates of a press; exact at any distance; **built 4b-2b**), **MeshSurface** (muscles, fat, and bone candidate B; 4b-3), **Composite** (a list of substrates joined at junctions; §5.5; 4b-5).

### 5.2 Correspondence: surface walking — [Accepted 2026-10-02]

Each sliding particle remembers its current triangle. Each substep it checks that triangle and its neighbours, and at a junction edge the paired triangle on the other body. The closest wins and becomes the new memory. Matches travel exactly as far as the tissue actually slides and cannot jump to a distant fold. If a particle moves more than one triangle in a substep, the walk repeats until no neighbour is closer, capped at a few steps so a bad case cannot stall the solve. This removes the one-quad cap from `FindNearestMuscleTriangle` and works on any shape.

### 5.3 Sign: winding and interpolated normals — [Accepted 2026-10-02]

"Outward" comes from consistent triangle winding on every closed surface. The normal at a sample is blended from the vertex normals with the same shares as the position, so it turns smoothly across triangle edges.

**Does this mean bone meshes need not be convex? — answered: yes.** Convexity was only ever needed by candidate A's closest-point method and for exact scaling of `r`. Walking and winding work on any closed mesh. Deep grooves where two walls are close are handled by walking continuity and by particle spacing (§5.4).

### 5.4 Separation: no air gaps — [Accepted 2026-10-02]; the contact [Built and Validated on rigid substrates 2026-10-10, 4b-2b]

**The developer's correction, adopted:** there is never air between layers. Fat is in contact with muscle or bone everywhere, and skin with fat. v0.1's idea of a large `gapMax` so fat could "bridge" a groove was wrong on anatomy: a real groove between muscle bellies is filled with fat, not spanned over empty space.

So the contact's allowed band in the normal direction is **tight everywhere**, only as wide as a small numerical tolerance.

What v0.1 was trying to achieve still matters: fat's *outer* surface should stay smooth over a groove rather than dipping into it. The right mechanism is **thickness, not gap.** Fat's inner surface follows the groove; fat is thicker there; its outer surface stays smooth. That comes from how fat's rest shape is generated (§7.1), not from the contact.

**One practical allowance, clarified with the developer's picture.** Take a V-shaped groove narrower than fat's particle spacing, with fat sliding across it. Two situations alternate as it slides:

1. **Neighbouring fat points straddle the V,** one on each wall. Both are in contact with their wall, so every contact constraint is satisfied. The fat triangle between them bridges the V with a small gap beneath. This is the case the developer described, and yes, it is what was meant.
2. **One fat point sits over the bottom of the V.** Its neighbours hold it up, so it cannot reach the floor without stretching fat's own edges. It sits slightly above the surface.

Case 2 is the one that needs handling. If contact pulls the point down while fat's edges refuse to stretch, the two fight every time the point crosses a groove, which shows as jitter.

**How the allowance is built — [Accepted 2026-10-02], the developer's correction.** Two earlier versions got this wrong:
- v0.3 widened the contact's rest band to about one fat particle spacing, which would let fat lift off by that much anywhere.
- The v0.5 sanity check replaced that with a soft contact tier. But a contact soft enough to let a point float over a groove is also too soft to hold points to their substrate, and points must stay on their substrate as much as possible.

The developer's answer puts the softness where the problem is. The jitter comes from fat's own edges refusing to stretch and holding the point up off the groove floor. So the softness belongs in fat's edges, not in the contact:

| Constraint | Curve |
|---|---|
| **Contact**, fat to its substrate | tight rest band; a firm pull-back tier, stiff enough to hold the point to its substrate; hard limit. Never soft |
| **Fat's edges**, the distance constraints inside fat | rest band; a **soft first stretch tier**, so an edge can lengthen enough for a point to follow into a groove; stiffer tiers beyond; hard limit |

A point crossing a groove then reaches the floor by gently stretching its fat edges, without jitter, while contact stays firm everywhere. This also matches the material reference: fat is nearly incompressible but changes shape easily, which means stiff volume constraints and soft edges. The tet volume constraints keep fat's volume right while the edges give.

Case 1, neighbours straddling a groove, still leaves a tiny bridged gap beneath. With soft edges, points follow grooves more closely, so this only remains where a groove is much narrower than fat's particle spacing. It is invisible and costs no volume. If it ever reads wrong, the fix is finer fat resolution there.



The small bridged gaps in case 1 are invisible, because fat's inner surface is never rendered. They also do not affect fat's volume, which is held by fat's own tetrahedra. Grooves wider than the spacing are followed and filled normally. If a narrow groove ever reads wrong, the fix is finer fat resolution there, not a wider tolerance.

**Where the band is still wide:**
- Discovered collisions between bodies that are genuinely separate and only touch sometimes (a calf pressing a thigh at full flexion) have no upper bound, because those surfaces really are apart until they meet.
- Tangential freedom, meaning how far tissue may *slide along* a surface, is set by tethers with tiered curves (§3.2), not by the contact.

So "how tightly a region holds" now means how freely it slides, not how far it may lift off:

| Region kind | Tangential hold | Example |
|---|---|---|
| Fixed | tight tether, near-zero curve | muscle origin and insertion footprints |
| Anchor line | tight tether to a bone-local point | skin creases; where fat folds form |
| Moderate | soft centring, limited slide | fat over a muscle belly |
| Free | very soft centring, wide limit | skin and fat over the patella, which slide over a bursa in reality |

**The contact as built — 4b-2b, 2026-10-09 to 10-10.** Decisions made with the developer at the plan; numbers from `outputs/4b-2b/`.

- **The interface.** A contact's values belong to its interface (`ContactMaterial`): a thickness t, a modulus M, a tier curve written as strain of t, and a friction coefficient (§3.6). **Default: t = 1 mm, M = 100 kPa, hard limits at ±50%.** That is 100 kPa of pressure per millimetre of gap, and never more than 0.5 mm inside the surface or lifted off it.
- **The rest band is exactly gap = 0.** A dead zone of width b would only move every resting particle to its edge: b inside on top of a bone, b outside underneath. The "small numerical tolerance" above is the hard limits.
- **Friction: Coulomb, one coefficient μ, a position correction applied with the contact.** After the contact has pushed a particle out by some distance in a substep, up to μ times that distance of the particle's slide along the surface is cancelled; a shorter slide is cancelled completely, and the particle sticks. A contact that is not pressing (resting, or holding the particle on) gives no friction. Not in the velocity pass: §3.5. The substrate is taken as standing still; a moving bone's surface speed joins when bones move under tissue (4b-6).
- **A particle is told its substrate here.** Each record names one body. Nothing is discovered (step 3), and nothing is handed from one bone to the next (4b-5).

Measured on the analytic femur, a rigid substrate:

| Test | Result |
|---|---|
| One particle pressed and pulled, 4, 8 and 16 substeps | settles within 0.049% of the curve at all three (0.002% on the shaft, 0.049% in the valley's fillet); never past a hard limit |
| Friction, μ = 0.5 (friction angle 26.6°) | holds at 20° and 25° (creep under 0.001 µm in 1 s); slides at 28° and 35° within 0.007% of g(sin θ − μ cos θ) |
| A pad of soft tissue resting on the shaft | worst penetration 4.4 µm, worst lift-off 2.7 µm; contact and tether forces balance its weight to 0.08% |
| The pad across the shaft-to-condyle valley at 0.25 m/s | largest sideways velocity change in one substep: 1.7 mm/s at its centre of mass, 6.4 mm/s for a lone particle (0.80 of the bound set by 4b-2's turn rate). With smoothing off: 3.4 and 10.7 times as much, and the pad stalls in the corner |
| The pad under a shaft tilted 30° | no upper bound, untethered: falls clear. Upper bound, tethered at its up-slope end: stays on (lift-off 8 µm) and in place. Upper bound, untethered: stays on the surface and slides away along the bone |
| Inverted tets | none in any test |
| Cost per contact, plain C# | normal update about 170 ns, friction about 150 ns; the surface query is the rest: femur 816 ns, tibia 5,378 ns. Whole contact: plane 305, patella 789, femur 1,071, tibia 5,703 ns. The normal update was about 85 ns before the tiers were solved together (§3.3) |

**Not yet tested:** the correction shared with a soft surface's particles (the shares u, v, w). It is written, for the normal update and for friction, but every substrate so far is rigid. Its test belongs to 4b-3.

**Developer's visual read (2026-10-10):** a pad sliding across the valley, and another round the tibia over the shin crest: "the motion of the sliding looks great. Very smooth, no issues."

### 5.5 Composite substrates: contact patches and junction hand-off — [Accepted 2026-10-02], developer's idea

- **Joined pairs are declared, not discovered.** Articulations, attachments and stacked muscles are authored relationships, so the pair list is short and known.
- **Covered regions are masked.** A surface region covered by another body, or inside another body, is removed from what the layers above may walk on.
- **Covered regions move — the developer's correction.** v0.1 treated a stacking footprint as static. The developer's example: a shallower muscle lying beside a deeper one slides partly onto it; the region it covers on the deeper muscle must move to match. The fix is to stop authoring footprints and **read them from live contacts.** The shallower muscle's underside particles each have a contact sample on the deeper body, so the triangles under those samples are exactly the covered region. It is refreshed every substep for free from data the solver already has. This also covers the case where a muscle slides from bone onto a neighbour: its footprint simply moves from one body to the other.
- **Fixed footprints** remain only where tissue is tethered in place: origins and insertions. Those scale with sliders.
- **Joint-line masks** come from the overlap (§4.3): whatever lies inside the other bone is masked. Because the round side is rotationally symmetric, the masked region on the socket bone is constant in the socket bone's own frame, and the masked region on the round side rotates with the joint angle. At the knee the socket bone is the child (tibia); at the hip it is the parent (pelvis), so the rule is stated by side, not by parent and child.
- **Junctions and hand-off.** The edge of a covered region is a junction. A particle walking across it is handed to whichever body is on the outside there. The depth index decides which that is. The same rule serves fat moving from one muscle onto its neighbour, from muscle onto bare bone, and from femur to tibia across the overlap line.
- **A particle found inside a masked region** (after fast motion, or a slider change that grew a region under it) is moved to the nearest region edge and handed off. Stopping it at the edge is not enough.

Anatomical parallel: a joint capsule attaches around the rim of the articular surface, and muscle never attaches to articular cartilage. The masked regions are where, in a real body, nothing slides.

### 5.6 Collision is discovered contact — [Accepted 2026-10-02]; the constraint [Built 2026-10-09, 4b-2b], discovery is step 3

A permanent interface knows its pairing in advance. A collision is the same contact constraint with no upper bound, whose pairing is found by a **broad phase**.

**Built in 4b-2b:** the no-upper-bound form is the same record and the same update with different bounds (`ContactMaterial.Collision`). Measured: pressed, a particle settles where the curve says; pulled, it leaves in free flight and the contact's force stays exactly zero. The 4b-1 blob drop now lands on a plane substrate through this form, and gives the result it gave on the old stopgap floor (peak squash 0.6292 against 0.6291, resting height 0.8784 against 0.8783). What is not built is the pairing: every particle is still told its substrate.

**Spatial hashing, explained — answered.** It is not tied to rigid bodies. A broad phase answers "which things might be touching?" without testing every particle against every triangle in the scene, which grows with the square of the count. Spatial hashing divides space into a grid of cells and files each particle and triangle under the cells it occupies, using a hash table so empty space costs nothing. Only things in the same or neighbouring cells get the exact test. It suits deforming tissue because it is cheap to rebuild every substep.

For rigid bones (candidate B especially), a **bounding volume hierarchy** is better: a tree of nested boxes around the mesh, built once when a slider changes, since the bone's shape never changes during a frame.

Substepping reduces tunnelling, where a fast particle jumps through a thin surface in one step. Continuous collision detection is out of scope until a measured case needs it.

---

## 6. Muscle layer

### 6.1 Discrete bodies pinned at origin and insertion — [Settled]

A muscle is a closed body attached at origin and insertion by tight tethers, free between. It cannot migrate around the bone because its attachments prevent it. The muscle carries its own end taper; the tendon is a tether property, not geometry.

### 6.2 Body representation — [Proposed], budget re-derivation [Accepted 2026-10-02]

A spindle-shaped closed surface with interior particles, filled with tetrahedra carrying volume constraints with a hard floor. Coarse is acceptable; smoothness is fat's and skin's job.

**Budget challenge:** discrete muscles change the particle arithmetic. A rough knee-slice count is about 1,000 particles, so a whole body is more likely 5,000–10,000 than the recorded 1,000–5,000 per character. That is the Burst tier.

**Does the Burst tier need testing? — answered: yes.** The tier figures in the docs are April estimates, never measured. **[Accepted 2026-10-02] plan:** after the knee muscles exist (4c), profile the plain C# solve. If it exceeds the frame budget, port the solve loop to a Burst job and measure again. §3.4 keeps the data layout Burst-ready so the port is mechanical. Then rewrite the GDD's budget from the measured numbers.

### 6.3 Fiber direction and contraction — fibers [Accepted 2026-10-02], contraction [Open]

Fiber direction is the direction along which a muscle's distance constraints are stiffest. With volume conserved and fibers stiff, shortening the origin-to-insertion distance as the joint flexes forces the belly outward. Passive bulge on flexion therefore emerges with nothing extra authored.

For the slice, fibers are generated from origin footprint to insertion footprint, ring by ring. That is correct for every spindle-shaped knee muscle. Hand-authored overrides remain for fan-shaped or feather-shaped muscles elsewhere.

**Active contraction — [Open], the developer's addition.** Contraction is a muscle actively shortening its fibers, which thickens the belly beyond the passive bulge: a flexed biceps versus a relaxed bent arm. The mechanism already exists: it is the slider path applied to fibers, shortening rest lengths along the fiber direction while volume is conserved. What is open is what drives it. Options: per-muscle animation curves authored alongside the animation; an estimate from joint motion, since a flexor under load is contracting; or a pose-based lookup. In this design contraction changes shape only. The rig still drives the bones, so contraction never moves the skeleton. Scheduled after the slice's exit criterion unless it proves cheap earlier.

### 6.4 Relationships between muscles — [Proposed]

| Relationship | Mechanism |
|---|---|
| Stacked | depth index; the shallower muscle's underside uses the deeper one as its substrate; covered region read from contacts (§5.5) |
| Side by side in a compartment | septum tethers, with a tiered curve |
| Crossing a joint | both ends tethered, belly free; the patella holds the extensor line off the condyles |
| Touching only in some poses | discovered contact (§5.6); step 4g |

**What a septum tether is.** An intermuscular septum is a sheet of tough connective tissue between neighbouring muscles, anchored to the bone, which keeps them in their compartments. A septum tether links facing points on two neighbouring muscles' surfaces, or links a muscle surface point to the bone along the septum line. The two muscles can bulge and shift slightly relative to each other but cannot separate or slip past one another.

**Can side-by-side muscles be treated as one large muscle? — answered: yes, when three conditions hold.**

1. They cross the same joints with similar attachment lines, so they barely slide relative to each other.
2. The groove between them is not visible, even on a lean character.
3. They share a slider. The player adjusts muscle *groups*, not individual muscles, so a group can be one body.

Merging saves particles and contact constraints. It loses the groove between them and any independent motion.

### 6.5 The knee muscle set — [Accepted provisionally 2026-10-02; revisited by testing in 4c]

**Principle — [Proposed], from the developer's question: an omitted muscle's volume is never dropped.** A muscle that contributes little to the silhouette still contributes volume, and removing it would shrink the limb. Its volume goes somewhere:

| Option | When it fits |
|---|---|
| **Merge into a neighbour's body** | Superficial muscles that move with a neighbour. The merged body responds to the muscle slider correctly. |
| **Absorb into the bone shape** | Deep, flat muscles pressed against bone that barely change shape. They stop responding to the muscle slider, acceptable only when they are small. |
| Give it to fat | Not recommended: it would respond to the fat slider instead of the muscle slider. |
| Enlarge an unrelated neighbour | Not recommended: it shifts volume away from where it belongs. |

Revised slice set, applying the merge criteria from §6.4:

| Body | Contents | Kind | Origin | Insertion | Order |
|---|---|---|---|---|---|
| Vastus medialis | one muscle | mono-articular extensor | femur shaft, medial | patella | first |
| Lateral vasti | vastus lateralis + vastus intermedius | mono-articular extensors | femur shaft, lateral and anterior | patella | first |
| Biceps femoris, short head | one muscle | mono-articular flexor | femur shaft, posterior-lateral | lateral tibia (fibular head stand-in) | first |
| Rectus femoris | one muscle | bi-articular extensor | proximal femur stub | patella | second |
| Biceps femoris, long head | one muscle | bi-articular flexor | proximal stub | lateral tibia | second |
| Medial hamstrings | semitendinosus + semimembranosus | bi-articular flexors | proximal stub | medial tibia | second |
| Gastrocnemius | both heads | crosses knee and ankle | femoral condyles, posterior | calf stub | second |
| Medial strap | gracilis + sartorius | thin, hip and knee | proximal stub | medial tibia | second |
| Popliteus | absorbed into the posterior tibia's bone shape | deep, flat | — | — | — |

Reasons for the merges:
- **Vastus intermedius** lies entirely under rectus femoris and is never visible, and it moves with vastus lateralis.
- **Vastus medialis** stays separate: its teardrop above the inner knee is visible on lean characters.
- **Semitendinosus and semimembranosus** share attachments and move together.
- **Gracilis and sartorius** are thin straps on the same side with the same insertion region. Merged, their volume stays and one body responds to the slider.
- **Biceps femoris short head** stays separate even though it is hidden, because it is mono-articular and the long head is not. They behave differently once the hip moves.

### 6.6 Muscle shape and the volume slider — [Validated] + rule [Accepted 2026-10-02]

**"Fusiform" means spindle-shaped:** thick in the middle and tapering toward both ends. It is anatomy's word for exactly the "muscle shape" the developer described. The muscle keeps that profile at every slider setting, and never reaches zero volume.

**Does growth enlarge the whole muscle or mainly the middle? — answered.** Real muscle growth thickens the muscle fibres, so the cross-section grows along the whole fleshy part while the tendon does not grow. Because the fleshy part is already thickest in the middle, a proportional increase adds the most absolute thickness in the middle and little near the ends. So the answer is both: the whole fleshy part grows in proportion, and the belly grows most in absolute terms.

**[Accepted] rule:** the volume slider scales cross-sectional area uniformly along the fleshy part, blending to no change across the tendon transition. Radius therefore grows with the square root of the slider's volume factor. The `SoftbodyLayersV1` profile (maximum at the belly, zero at the ends) was close to this. **[Validated]** belly radius tracked the parameter exactly, and the tapered profile was what made the fat slide rather than just move outward.

---

## 7. Fat layer

### 7.1 Representation: a layered shell, smoothing outward — [Accepted 2026-10-02]

Fat is a thick sheet. It is discretised as an inner surface and an outer surface with matching topology, joined by prism-shaped cells split into tetrahedra, each with volume constraints and a hard floor.

**The developer's idea:** as fat increases, each layer from inner to outer is smoothed more than the one beneath it. With little fat, the outer surface nearly follows the muscles, so definition shows. With a lot, the outer surface is a smooth envelope that hides the muscles.

**Fixed layer count while the fat slider is dragged.** Within one resolution tier (§2.5) the number of layers stays fixed, so dragging never triggers a rebuild. The same visual effect comes from the layers' rest shapes:

- **Inner layer rest shape:** follows the substrate exactly.
- **Each layer outward:** offset by its share of the thickness, then smoothed, with smoothing strength that grows with the fat slider.
- **Thickness at any point** is whatever that construction produces. It comes out larger over grooves and smaller over bumps, which is what keeps the outer surface smooth without any air gap (§5.4).

**Thickness floor:** real people always have a few millimetres of subcutaneous fat, and very thin cells make volume constraints numerically poor. Rest thickness never goes below a floor.

**Bigger changes use a resolution tier — [Accepted 2026-10-02], the developer's idea.** The v0.2 fallback (rebuild when the slider is released) is replaced. A separate macro control picks a tier with more or fewer fat layers, and the fat slider makes fine adjustments within it. How the switch works is in §2.5.

### 7.2 Substrate — [Proposed, revised]

The composite substrate over exposed muscle and exposed bone. At the knee: the vasti and rectus femoris in front, the hamstrings behind, the gastrocnemius heads below, and bare bone at the patella, the tibial tuberosity and the inner shin.

**No bridging.** The popliteal fossa, the hollow behind the knee, is filled in reality by a fat pad. Fat fills it here too, by being thicker there. There is no air under it.

### 7.3 What fat is anchored to — [Proposed], the developer's question answered

In a real body, subcutaneous fat lies between the skin and the **deep fascia**, the tough sheet wrapping the muscles. Fibrous strands run through the fat connecting skin to the deep fascia. Where those strands are dense and short, skin is tied down tightly and a fold line forms: under the breast, the buttock crease, the groin, the back of the knee. Where the deep fascia itself attaches to bone, such as along the inner shin or around the kneecap, the anchoring effectively reaches bone.

So the answer is: **both, depending on place.** Fat is anchored to the muscle surface through the fascia over most of the body, since that fascia slides with the muscles. At certain lines it is anchored to bone. Between muscles, septa run from the fascia down to bone, so yes, some anchor lines do reach bone through the gap between muscles.

In the model:
- a fat tether to a muscle surface point, for anchoring over muscle;
- a fat tether to a bone-local point, for anchor lines over bone, including lines that pass between muscles;
- fold lines are the tight ones; everywhere else uses moderate or free curves (§5.4).

At the knee, the candidate anchor line is the popliteal crease behind the joint. Whether the fold above the kneecap at full flexion needs its own anchor line or emerges from the overlap junction is a slice question (step 4f).

### 7.4 Distribution model — [Proposed, revised per the developer]

v0.1 had regional sliders redistribute, so raising one region lowered the others. **The developer prefers regions that increase independently**, with limits based on the size of adjacent regions, and the overall slider scaling all regions. Adopted as the direction, exact method later:

- **Rest thickness** = authored base × overall slider × a blend of the regional values at that point.
- **One continuous fat shell [Accepted 2026-10-02]** carries all regions as weights. That is the ideal; it would only be split for a practical reason found in testing. Separate shells per region would leave seams where they meet.
- **Regions blend** at their borders with soft painted weights, so there is never a step between regions.
- **Neighbour limits** keep a region's value within some ratio of its neighbours' values, so no region grows implausibly isolated.

For the slice, one region ("limbs") and the overall slider are enough.

---

## 8. Skin layer — [Accepted 2026-10-02]

**Does skin slide over fat? — answered: barely.** Anatomically the subcutaneous fat is part of the skin's own structure, bound to it by the fibrous strands in §7.3. The main sliding plane is below the fat, at the deep fascia. Skin and fat move over the muscles together.

**Would a loose range cause an air gap? — answered: yes, and that design is withdrawn.**

**Revised proposal: skin is membrane constraints added to fat's outer-surface particles.** There is no separate skin body and no skin-to-fat contact. The same particles carry both fat's volume constraints and skin's membrane constraints.

This reopens shared particles, which the 2026-09-11 decision replaced, **for this one interface only.** The reason for that decision was that fascia exists so layers slide. No fascial sliding plane exists between skin and fat, so the reason does not apply here. It still applies to fat on muscle, which keeps the sliding contact.

| Aspect | Mechanism |
|---|---|
| Stretch | edge distance constraints, stiff when stretched, free when compressed, so skin buckles instead of resisting compression; a tiered curve gives the J-shaped response (§1.2) |
| Area | triangle area constraints, stiff above rest, free below |
| Bending | soft cross-edge constraints; tension bridges small bumps rather than conforming to every one |
| Anchor lines | fat's anchor-line tethers (§7.3) act on these same particles, so skin creases where fat is anchored |
| Over bare bone | fat at its thickness floor; skin and that thin fat slide over bone together through fat's inner contact, freely over the kneecap |
| Rendering | these particles are the render mesh vertices; optional render-time subdivision for silhouette smoothness |
| Strain | per-face compression amount and direction exposed as a vertex attribute; wrinkle rendering deferred until art direction exists |

**Gains:** no air gap is possible, no contact search, fewer particles. **Cost:** skin resolution is tied to fat's outer-surface resolution. Render-time subdivision and a wrinkle texture cover detail finer than that.

**Why skin was not a membrane originally — answered.** The 2026-04-12 architecture chose a "layered shell (smoothing pass)" for skin because it was *cheaper than full volumetric simulation* and skin only needed to look smooth. That comparison was against simulating skin as a volume. A membrane is a surface, not a volume, and here it adds no particles at all, only constraints on points fat already has. The cost reason no longer applies, and the membrane gives the stretch resistance the developer wanted. No other reason was recorded.

Skin still gets its own slice step (4h): membrane constraints, render mesh, and the exit check.

---

## 9. Authoring and data

### 9.1 The anatomy asset — [Proposed]

A ScriptableObject holding authored bone shapes and soft-tissue definitions:

| Section | Contents |
|---|---|
| Bones | per bone: its shape (candidate A pieces or candidate B mesh) in bone-local coordinates; landmarks |
| Joints | per joint: parent, child, axis (derived from bone positions), limits, articular ends and overlap, helper bones and their driving formula |
| Muscles | per muscle body: origin and insertion footprints as (bone, normalised region); profile; base volume; depth index; fiber override; compartment neighbours |
| Fat | region definitions; painted base thickness and region weights; layer count; smoothing parameters |
| Skin | anchor points; membrane material values |
| **Attachment map** | §9.2 |
| Materials | compliances per tissue type; mass per unit volume |

### 9.2 The attachment map and the editor window — map [Proposed], window [Deferred]

**What it is.** For every region of every soft-tissue surface, one record answers four questions:

1. **What does it lie on?** Its substrate: a bone, a muscle, or the composite.
2. **How freely can it slide along that surface?** A tiered tether curve: fixed, anchor line, moderate, or free (§5.4).
3. **Is it anchored to something specific?** A bone-local point, or a point on a neighbouring muscle.
4. **Is it a fixed footprint** that nothing above may slide over, such as a muscle origin?

Knee examples:

| Region | Lies on | Slide | Anchored to | Fixed footprint |
|---|---|---|---|---|
| Vastus medialis origin | femur | fixed | femur points | yes, on the femur |
| Vastus medialis belly underside | femur, lateral vasti | moderate | — | no; covered region read from contacts |
| Fat over the front of the thigh | composite | moderate | quadriceps fascia points | no |
| Fat behind the knee, along the crease | composite | anchor line | tibia and femur points | no |
| Fat over the kneecap | patella | free | — | no |

**"Tightness range" in v0.1** meant the gap band in each record. Since there are no air gaps (§5.4), that field is gone. "Tightness" now means only how freely the region slides.

**Why it matters beyond physics.** It decides where tendons attach, where skin creases, and therefore where fat folds form. It is an art-direction surface.

**The editor window (from the 2026-04-25 decisions).** A custom Unity Editor window for building a body:

1. **Place landmarks** on the bones, like dropping labelled pins: "tibial tuberosity here", "vastus medialis origin runs from here to here".
2. **Generate.** The tool builds muscle, fat and skin from those landmarks.
3. **Paint.** With a brush on the surfaces, the way weights are painted in Blender, paint the attachment map regions (slide freedom, anchor lines) and fat's region weights.

The 2026-04-25 version painted a tag onto each particle. That no longer works, because particles are regenerated whenever a slider moves. Here, what gets painted is regions of the surface, which survive regeneration.

**Is the editor window in the plan? — [Deferred 2026-10-02: optional, decided at step 5].** The developer judged it a reasonable idea but not strictly necessary. Agreed. What the plan *needs* is a way to fill in the anatomy asset, and a dedicated window is only one way:

| Way to author | Fits | Limits |
|---|---|---|
| **Code or Unity's default Inspector** | the knee slice: a handful of bones, about eight muscle bodies, a few attachment regions. `KneeBonesV1` already works this way | tedious for a whole body; regions are typed as numbers, not seen |
| **Derived from landmarks** | regions with a clear anatomical rule, such as "fat region weight falls off with distance from this landmark" or "anchor line runs between these two landmarks" | only as good as the rule; this is register item #43's "derived" option |
| **Editor window with painting** | the whole body at step 5, if many regions need hand shaping, or painted joint weights (§4.3 extra option) | the most tooling work |

The slice is authored in code and the Inspector, so nothing before step 5 requires the window. The choice is made at step 5, once it is clear how much hand shaping the whole body needs. The anatomy asset's data format (§9.1) does not depend on the choice.

### 9.3 The generator, and "inversion" — [Proposed], explained

Input: the anatomy asset plus current slider values. Output: bodies, constraints, the substrate graph, and starting memories for surface walking. Two entry points: a full build at load, and the rest-state pass on slider change.

**What "the generator inverts" means.** In the prototypes, the direction of control is: parameters in the script (femur length 1.2) define the geometry, and the script *places* bone Transforms to match. In a real game the character has an animation rig, a skeleton made in Blender or downloaded from Mixamo, and the rig's bones already have positions. The femur's length is the distance from the hip bone to the knee bone *in the rig*. So the direction must reverse: read bone positions from the rig, derive each segment's length and axis from them, and build geometry to fit. Bone-length sliders then move the rig's bones (§4.5), and the geometry follows. "Parameters never place bones to match geometry" is the same statement from the other side.

### 9.4 Reconciling the 2026-04-25 decisions — [Proposed]

**What "regenerated rest state" means.** Every constraint has a notion of "at rest": a rest length, a rest volume, a tether target. Together those describe the shape the body wants to be in. When a slider moves, the rest-state pass recomputes those values for the new proportions. It does not move any particle. The solver then pulls the particles toward the new rest shape over the next frames, which is the live feedback while dragging. If the asset stored particle positions, they would be out of date the moment any slider moved, so the stored thing has to be the definition, and the particles are always built from it.

| 2026-04-25 decision | Status now |
|---|---|
| Muscle thickness independent of bone length | **[Settled]**; extended in §2.3 |
| Rig drives physics; Animator never touches the mesh; rig before physics | **[Settled]** |
| Bone anchor particles with zero inverse mass | superseded: bones have no particles; tethers have finite compliance |
| Asset stores particle positions and per-particle tags | **[Challenged]** replaced by the generator (§9.3) |
| Editor window: landmarks, generate, paint | **[Deferred]** optional, decided at step 5; if built, paints surface regions, not particles (§9.2) |
| Self-collision low priority | superseded 2026-09-10 |
| Burst + Jobs tier; GPU later | **[Settled]**; now with a measured test (§6.2) |

---

## 10. Validation

### 10.1 Metrics — [Accepted 2026-10-02]

| Failure mode | Metric | Pass condition |
|---|---|---|
| Collapse or inversion | inverted tetrahedra per body across the full joint sweep | zero |
| Clipping into bone | most negative distance of any tissue particle to its substrate, per layer | not below **0.5 mm**, the default interface's hard limit — **[Proposed 2026-10-09 from the first measurement; awaits the developer]** |
| Clipping between tissues | same, for stacked pairs and discovered contacts | same |
| Air gaps or detachment | contacts outside their tight rest band after settling, including the underside of the limb under gravity | none beyond a small tolerance |
| Groove crossing | a fat point sliding across a groove between muscles | reaches the floor without jitter, judged by the developer |
| Slider correctness | measured quantity vs parameter: belly radius, fat thickness, bone length | tracks within tolerance |
| Popping, and excessive or implausible pinching | **the developer's visual read** | the gate |

**Popping helpers.** The developer is right that popping is hard to measure directly. Two cheap signals help point at where to look, without deciding pass or fail:
- **Hand-off events while a pose is held.** Count particles that change substrate body while nothing is moving. Discrete, easy to count, and in a settled pose it should be zero.
- **Displacement spikes relative to the substrate.** Per particle, frame-to-frame movement measured in its substrate's own frame, flagged when far above the typical value.

Articulating and non-articulating bone pairs keep separate metrics. **[Validated]**

**The clipping tolerance, from the first measurement (4b-2b).** In every passing test the deepest any contact particle sat inside the bone was 16 µm (a pad crossing the shaft-to-condyle valley), against a few µm at rest. The contact itself never lets a particle past its hard limit, 0.5 mm. A particle deeper than that means a hard volume floor has overruled a contact (§3.4), which is worth knowing about each time. The two cases that went past 0.5 mm were both faults: bones built with smoothing off (0.8 mm, at the 69° corner) and a tether tied to a single particle (1.2 mm, §3.2). So 0.5 mm separates the two cleanly. The same number serves for lift-off ("air gaps") with the default interface.

### 10.2 The slice exit criterion — [Accepted 2026-10-02]

The knee slice exits when, across the full −5° to 140° sweep and at three held poses (straight, 90°, full flexion), every metric in §10.1 passes for every body, with the muscle-volume and fat sliders each exercised at low, default and high, and with skin present. The developer does the visual read at the three held poses at the three slider settings.

### 10.3 Measurement protocol — [Validated] lessons

- Set `Application.runInBackground = true` and confirm `Time.frameCount` advances before trusting any number.
- Write results to a file; the console is unusable.
- Change one variable at a time; compare equal cycle counts.
- Measure the quantity itself, not something adjacent to it.
- When a metric and the visual disagree, ask the developer to watch and describe.
- *Added 2026-10-03, from 4b-1:*
  - **Prefer headless EditMode tests for solver numbers.** No play mode means no frozen-frame trap. They live in `Assets/Physics/Tests/` and write to `outputs/4b-1/`.
  - **Never run long work as a direct Unity-connector call.** Calls over ~10 s are re-sent, so the work runs several times over. Schedule it with `EditorApplication.delayCall`, or `TestLauncher.RunAsync`, and wait for its output file.
  - **Setting `Application.runInBackground` in the editor writes Player Settings**, and any later `AssetDatabase.SaveAssets()` saves it. Restore it afterwards.
  - **A test must be able to fail.** The first single-α control changed edges and volume together, and the two effects cancelled. The first squash case never reached the floor it claimed to test. Check that a control moves and that a limit is actually reached.
- *Added 2026-10-09, from 4b-2:*
  - **Check the reference as well as the code.** Both first mismatches against brute force were faults in the brute-force search (a polar grid pinched at a disc's centre; a zoom that locked onto a clamped edge), not in the query. When a test fails, look at the worst case by hand before changing either side.
  - **Split a clearance by pair, using masks.** "Plateau to femur" mixed the joint space (constant) with the plateau's approach to the femur shaft (2.1 mm at 140°). Masking one femur piece at a time separated them.
- *Added 2026-10-10, from 4b-2b:*
  - **A failing test can be the test's setup.** Three first failures were: pulling a particle off a hollow with a fixed-direction force (unstable, it runs off sideways); a tether on a single particle (it overloaded the tissue); and pass marks written for one tether that no longer fitted another. One was a real finding: stacked tiers (§3.3). Looking at the worst case by hand told them apart each time.
  - **Check a claim from two sides.** A force-balance check (contacts plus tethers must equal the weight) caught nothing wrong, and that is why the gap numbers can be trusted: it is independent of the solver's own gap bookkeeping.
  - **Start test runs from `EditorApplication.update`, not `delayCall`.** With the Unity window in the background, `update` fires within the second and `delayCall` may not fire at all. `TestLauncher` now uses `update`.
  - **Before running tests after a visual read, stop play mode and save the scene.** Changing one Inspector value in edit mode leaves the scene modified; the connector's test tool refuses a modified scene, and Unity's own runner asks to save it. (Not isolated here: the stall met in 4b-2b turned out to be `delayCall`, above.)
  - **Draw after every substep when judging motion by eye.** Interpolating between 30 Hz states draws a body cutting straight through a curve it went round. `XpbdContactDemo` steps the world one substep at a time, which is the same simulation, and draws each.
  - **Measure gaps from the solver's positions, not the drawn ones,** for the same reason.

---

## 11. Performance

- The per-character particle count is probably higher than the GDD's target (§6.2). Measure in the slice, then rewrite it.
- Substeps replace iterations; N changes cost, not how tissue feels, **once N meets the substep rule (§3.5)**. Stiff volume and small elements both raise the N needed.
- Measured in 4b-1, plain C# in the editor (Release code optimisation, no Burst): about **290 ns per constraint update**. A 343-particle blob at 8 substeps costs 0.37 s of CPU per simulated second. Burst is the planned fix (4c-4).
- The substrate query is the new per-particle cost, bounded by the walking neighbourhood.
- Discrete bodies give coarse parallelism first; graph colouring within a body is the finer step (§3.4).
- Burst gets a measured test after 4c (§6.2). GPU compute stays a later option.

---

## 12. Roadmap impact — [Accepted 2026-09-26], with review revisions

Applied to `docs/GDD.md` §6 and `conversation_history/TODO.md`.

**Step 3 splits.** Free-vs-free and kinematic-vs-free run after 4b, reusing its contact constraint. Kinematic-vs-rigid needs bones that can be pushed (§4.4) and moves to step 7.

| Step | Content |
|---|---|
| 4a | knee bones ✅ |
| **4b** | **contact framework on the knee bones, in XPBD:** substrate contract, tiered ranges, surface walking, junction hand-off, joint-line overlap. **Bone-representation comparison** (§4.1): both candidates behind the same contract, tested with a passive blob sliding over the knee through its range |
| 4c | knee muscles as discrete bodies, per the revised set (§6.5); Burst profiling after |
| 4d | fiber directions, generated first |
| 4e | joint representation: largely absorbed by 4a and 4b; what remains is verifying muscles cross the joint cleanly and joint-region flesh with tiered ranges |
| 4f | fat shell over the slice (§7) |
| 4g | joint-region tissue contact at full flexion |
| **4h** | **skin membrane on fat's outer surface** (§8) |
| exit | §10.2 |

Steps 5 through 10 are unchanged in content. Step 7 gains kinematic-vs-rigid collision and pushable bones.

---

## 13. Decision register

| # | Item | Tag | Where |
|---|---|---|---|
| 1 | Unity, C#, PC; layered body; independent body per muscle; fixed topology (refined 2026-10-02: fixed while simulating); surface particles are mesh vertices | Settled | brief §6, §2.5 |
| 2 | Rest-state regeneration is the slider path | Validated | §2.3 |
| 3 | Rig drives physics; Animator never touches the mesh; rig before physics | Settled | §2.2 |
| 4 | Joint limits mandatory; helper bones; separate bone-pair metrics | Settled / Validated | §4.3 |
| 5 | Bones are rigid shapes with no particles | Validated | §4 |
| 6 | Anatomy cut by silhouette | Settled | §6.1 |
| 7 | Sliding interfaces with tethering; two-way barycentric coupling; tethers on every layer | Validated (straight geometry) | §5 |
| 8 | Discrete muscles pinned at origin and insertion | Settled | §6.1 |
| 9 | Fat folds from anchor lines, not sculpting | Settled (paper) | §7.3 |
| 10 | Stiffness is aesthetic | Settled | §3.1 |
| 11 | Vertical slice at the knee, hip second | Settled | §12 |
| 12 | Muscle girth independent of bone length | Settled | §2.3 |
| 13 | **XPBD with substeps, from 4b** | **Accepted 2026-09-26** | §3.1 |
| 14 | **One contact constraint on one substrate contract** | **Accepted 2026-09-26** | §1.1, §5.1 |
| 15 | **Range on every constraint** | **Accepted 2026-09-26** | §1.2, §3.3 |
| 16 | **Frame pipeline** | **Accepted 2026-09-26** | §2.2 |
| 17 | **Roadmap: 4b framework, 4h skin, step 3 split** | **Accepted 2026-09-26** | §12 |
| 18 | **Tiered response curve as stacked ranges** (developer's idea) | **Accepted 2026-10-02** | §1.2, §3.3 |
| 19 | **Bones authored, soft tissue generated** | **Accepted 2026-10-02** | §1.3 |
| 20 | **Exposure derived from live contacts, for muscles and bones** (developer's correction) | **Accepted 2026-10-02** | §2.1, §5.5 |
| 21 | **Slider effects: along from bones, thickness from own layer** | **Accepted 2026-10-02** | §2.3 |
| 22 | **Tethers use tiered curves, never pure slack** | **Accepted 2026-10-02** | §3.2 |
| 23 | **Solve order; Burst-ready data layout from 4b** | **Accepted 2026-10-02** | §3.4 |
| 24 | Bone representation: A vs B comparison in 4b; **criteria accepted 2026-10-02** | Open, test planned | §4.1 |
| 25 | **Intentional overlap at the joint line, enlarging the socket side; boolean-union masking** (developer's idea and correction) | **Accepted 2026-10-02** | §4.3 |
| 26 | **Rotational-symmetry rule for the round side** | **Accepted 2026-10-02** | §4.3 |
| 27 | **Patella stays rig-driven** | **Accepted 2026-10-02** | §4.3 |
| 28 | **Bone scaling on shape data, never on Transforms; axes from bone positions** | **Accepted 2026-10-02** | §4.5 |
| 29 | How the rig receives slider changes | Open, step 6 | §4.5 |
| 30 | **No air gaps; tight normal contact; fat fills grooves by thickness** (developer's correction). Groove allowance rebuilt as a soft tier: see #54 | **Accepted 2026-10-02** | §5.4 |
| 31 | **Contact patches and junction hand-off** (developer's idea) | **Accepted 2026-10-02** | §5.5 |
| 32 | **Fibers generated first, hand overrides; passive bulge emergent** | **Accepted 2026-10-02** | §6.3 |
| 33 | Active contraction | Open | §6.3 |
| 34 | Muscle merge criteria; omitted volume never dropped | Proposed | §6.4, §6.5 |
| 35 | **Growth scales area along the fleshy part** | **Accepted 2026-10-02** | §6.6 |
| 36 | **Fat as a layered shell with outward smoothing that grows with the slider; fixed layer count within a tier** (developer's idea) | **Accepted 2026-10-02** | §7.1 |
| 37 | Independent fat regions with neighbour limits | Proposed (developer's direction) | §7.4 |
| 38 | **Skin as membrane constraints on fat's outer surface, shared particles** | **Accepted 2026-10-02** | §8 |
| 39 | Asset is authored bones plus soft-tissue definitions; attachment map | Proposed | §9 |
| 40 | **Slice exit metrics; popping judged visually** | **Accepted 2026-10-02** | §10 |
| 41 | **Particle budget re-derived from the slice; measured Burst test after 4c** | **Accepted 2026-10-02** | §6.2 |
| 42 | Substep count, damping values: **method and rule accepted 2026-10-03** (see #58, #60); values per scene | Open | §3.5 |
| 43 | Fat region weights painted vs derived | Open, step 5 | §7.4 |
| 44 | Live re-solve vs static settle | Open, low stakes | brief §7.17 |
| 45 | Detail attachments physics | Open, late | brief §7.18 |
| 46 | **Revised knee muscle set**, including popliteus absorbed into bone | **Accepted provisionally 2026-10-02**; revisited by testing in 4c | §6.5 |
| 47 | **Resolution tiers for muscle rings and fat layers, chosen by a macro control; rebuild with state transfer; topology fixed while simulating** (developer's idea) | **Accepted 2026-10-02** | §2.5, §7.1 |
| 48 | **Joint kinds without a clear socket: treat as ball where possible, fuse, or defer (scapula)** | **Accepted 2026-10-02** | §4.3 |
| 49 | Joint envelope: enlarged socket by default, helper cuff next, soft capsule last | **Order accepted 2026-10-02**; which one the knee needs is settled by the 4b visual read | §4.3 |
| 50 | **Translating joints: follow the rig's motion, no special handling** | **Accepted 2026-10-02** | §4.3 |
| 51 | Extra joint options if defaults fail: bridged hole; combined mesh with painted weights (developer's) | Recorded | §4.3 |
| 52 | Editor window for authoring | Deferred, decided at step 5 | §9.2 |
| 53 | **Compliance computed per constraint from a material value and the element's rest size** | **Accepted 2026-10-02**; confirmed by testing in 4b-1 | §3.6 |
| 54 | ~~Narrow-groove allowance as a soft contact tier~~ superseded by #56 | Withdrawn 2026-10-02 | §5.4 |
| 55 | **Fat is one continuous shell; regions are weights on it** | **Accepted 2026-10-02** | §2.1, §7.4 |
| 56 | **Contact stays firm; fat's edges get a soft first stretch tier so points follow grooves** (developer's correction) | **Accepted 2026-10-02** | §5.4, §3.2 |
| 57 | Firmness by size as a global style setting | Open: 4b-1 read done (both look natural); decided on a more finished model | §3.6 |
| 58 | **Damping: stiffness-proportional, τ per tissue, in a velocity pass after the position solve** | **Accepted 2026-10-03** | §3.5, A |
| 59 | **Hard volume floors re-projected after contacts; up to 4 passes on the hard volume tier** | **Accepted 2026-10-03** | §3.3, §3.4 |
| 60 | **Substep rule: h · √(M/ρ) / a ≲ 1 for the fastest wave; 4b-1 done-when is "8 vs 16"** | **Accepted 2026-10-03** | §3.5 |
| 61 | **Compliance formula α = R²/(M·V); tiers in strain; lumped mass** | **Accepted 2026-10-02, Validated 2026-10-03** | §3.6 |
| 62 | Float precision: simulate each character in its own local coordinates. Measured: a resting spring is off by up to 7% at 100 units from the origin at 32 substeps, ≤0.25% near it | Open, before 4c | §14 |
| 63 | **Scene units: 1 unit = 1 metre**; analytic knee = Appendix B × 0.375 | **Accepted 2026-10-09** | §14, App. B |
| 64 | **Substrate contract in code: plain structs, static functions, enum dispatch; no interface in the query path** | **Accepted and Built 2026-10-09** | §5.1 |
| 65 | **Analytic bones shown by a mesh built from the query itself** (surface nets, vertices snapped to the surface). Partly reusable for 4b-4a: the snap step and the reference shape, not the triangle layout | **Accepted and Built 2026-10-09** | §4.1 |
| 66 | **Surface-contact constraint built in its own pair step, 4b-2b**, against analytic bones, before 4b-3 | **Accepted 2026-10-09** | WORK_PLAN §3, A.6 |
| 67 | **Kneecap track: opposite the femur-tibia bisector** (rest angle 0, tracking 0.5), by eye | **Accepted 2026-10-09** | App. B |
| 68 | **Contact record: particle, substrate, excluded pieces, friction, tier curve; λ, hint and gap readout in parallel arrays; the list lives in the world** | **Accepted and Built 2026-10-09** | A.6 |
| 69 | **An interface has a thickness: contact compliance is α = R²/(M·V) with R = t, V = area × t. Default 1 mm, 100 kPa, hard at ±50%; rest band exactly 0** (from the developer's question) | **Accepted 2026-10-09, Validated 2026-10-10** | §3.6, §5.4 |
| 70 | **One-sided or two-sided contact is the tier curve's upper bound; one update for both, no λ clamp** | **Accepted and Built 2026-10-09** | §3.3, §5.6 |
| 71 | **Friction: Coulomb, one coefficient, a position correction applied with each contact; nothing added to the velocity pass** | **Accepted 2026-10-09, Validated 2026-10-10** | §3.5, §5.4 |
| 72 | **A plane is a substrate kind; `FloorPlane` removed** after a side-by-side run (0.01% apart) | **Accepted 2026-10-09, done 2026-10-10** | §5.1, §5.6 |
| 73 | **A constraint's tiers are solved together (distance, contact)**; volume still in turn | **Accepted 2026-10-10** | §3.3, A.1 |
| 74 | **Tethers at a body's ends, on a row of particles, never one particle.** The 4b-2b tether is temporary scaffolding | **Developer's direction 2026-10-10** | §3.2 |
| 75 | Clipping tolerance 0.5 mm | **Proposed 2026-10-09**, awaits the developer | §10.1 |

---

## 14. Open review items

Rounds 1–3 and the sanity check (2026-09-26 to 2026-10-02) answered every question put to the developer. Two items wait on test results rather than a decision:

- **Per-element compliance** (§3.6): accepted; **confirmed in 4b-1 (2026-10-03)**.
- **Firmness by size** (§3.6): the 4b-1 scaled-blob read is done, and both styles look natural. The developer decides on a more finished model, at step 8 at the latest.

**Still to read, at their slice steps:** §6.4 muscle relationships (4c) · §7.2–7.4 fat substrate, anchoring, distribution (4f) · §9.1–9.4 asset, attachment map, generator, 2026-04-25 reconciliation (step 5). None of these block 4b.

Questions that come up while building go here as they arise.

**From 4b-1 (2026-10-03), open:**
- **Simulate in character-local coordinates?** Near rest, each substep's net movement can fall below float resolution, and a particle freezes slightly off its true rest. The band grows with substep count and with distance from the origin: a resting spring is off by ≤0.25% near the origin, but up to 7% at 100 units out at 32 substeps. A character standing away from the world origin with many substeps would show it. Simulating each character in its own frame keeps coordinates small. Decide before 4c.
- ~~**Scene units vs gravity.**~~ **Closed 2026-10-09: 1 unit = 1 metre.** The analytic knee bones are Appendix B × 0.375 (femur 0.45 m). `SampleScene` and the old prototypes stay at their old size.

**From 4b-2b (2026-10-10), open:**
- **Clipping tolerance: 0.5 mm?** Proposed in §10.1 from the first measurement. Awaits the developer.
- **Volume tiers are still solved one after another.** Distance and contact solve theirs together (§3.3). Volume is not a straight-line quantity, so it has no exact joint answer. No tissue has two soft volume tiers today.
- **Moving bones.** A bone's pose is set once per frame, so a bone that moves jumps under its tissue between frames, and friction treats the surface as standing still. Both need the bone's motion within the step. Decide before 4b-6, where the knee flexes under a body.
- **The substep rule at knee scale.** With 6 mm cells, the 4b-1 jelly (K = 1.2 MPa) would need about 190 substeps. The 4b-2b test pad used a fat-like 3 kPa with K/E = 10 at 32 substeps to stay at about one cell per substep. The developer also noted the pad's particle density is far above what real use can afford: at 6 mm cells one thigh would be roughly 40,000 particles (a rough estimate) against a budget of 1,000 to 5,000 per character. Both are inputs to the 4c-4 budget.
- **Small features at real resolution.** The valley's fillet is about 7 mm wide and the crest's edge radius 4 mm. A body with cells larger than that will bridge them (§5.4, case 1), not follow them. How that looks is a question for 4b-6 and 4f.
- **"Firmness" is not the Young's modulus of the result.** A body built from tets with edge constraints sags about 2.5 times more under its own weight than a solid bar of modulus E would: 4b-1's hanging box sagged 0.150 m where the bar formula ρgL²/2E gives 0.059 m. The 4b-2b pad stretched accordingly when hung from one end. Firmness is tuned by eye, so nothing is wrong, but pascals typed into the material are not the pascals of real tissue. Noted for 4c-3.
- **Not yet measured:** the correction shared with a soft surface's particles (4b-3); and that a contact behaves the same at two mesh resolutions, which follows from the area in its compliance but has not been run.

---

## 15. Considered and set aside

Carried from the brief §8 (same reasons): shared boundary particles *between sliding layers*; one-way layer coupling; hard zero-inverse-mass anchors; bone as particle core; bone-core taper; articular sphere at the pivot; compartment split without restraint; septum anchoring of the seam edge; anisotropic or angularly bounded sliding; sliding tracks; continuous sleeve prototypes; systematic stiffness and iteration sweeps; posterior condyle offset; min-over-all-pairs bone gap; 0.8/0.3 stiffness defaults; week-based roadmap.

Added by the rework:

| Idea | Why set aside |
|---|---|
| A single refitted contact shell over all muscles and bone for fat to walk | Recomputes every frame what contacts already tell us; contact-derived masks do the same job exactly |
| Smooth union across the joint | Makes a fillet that does not move with the joint; the joint-line overlap handles the gap instead |
| Geometric skin shell as a staging step | Reuses nothing; the membrane's stretch behaviour is the wanted property |
| Storing generated particle positions in the asset | Contradicts rest-state regeneration |
| Pose-dependent rest state (joint option 7) | Subsumed by range constraints |
| Retuning stiffness per body size | Unnecessary under XPBD |
| **Large `gapMax` so fat bridges grooves** (v0.1) | Air gaps between tissue do not exist anatomically (developer, 2026-09-26). Fat thickness does the job |
| **Separate skin body with a loose contact to fat** (v0.1) | Also an air gap; skin does not slide on fat. Skin is membrane constraints on fat's outer surface instead |
| **Pure slack bands on tethers** | Tissue drifts to the edge of its slack under gravity and rests off-centre; tiered curves recentre it |
| **Authored static stacking footprints** (v0.1) | Footprints move as muscles slide (developer, 2026-09-26); read from live contacts instead |
| **Enlarging the round side of a joint** (v0.2) | The round side is partly exposed depending on the angle, so an enlargement would show. The socket side is always covered (developer, 2026-10-02) |
| **Rebuilding fat with more layers when the slider is released** (v0.2 fallback) | Replaced by resolution tiers chosen with a separate macro control (developer, 2026-10-02) |
| **Adding fat layers continuously as the slider is dragged** | Would rebuild on every slider step. Layers change only between resolution tiers (§2.5); within a tier a fixed count with graded smoothing gives the look |
| **Dropping omitted muscles outright** | Loses their volume; merge or absorb instead |

---

## Appendix A — Constraint math

All constraints use the XPBD update. For constraint `C` with compliance `α`, substep length `Δt_s`, and accumulated multiplier `λ` reset to 0 at the start of each substep:

```
α̃  = α / Δt_s²
Δλ = (−C − α̃·λ) / ( Σᵢ wᵢ |∇ᵢC|² + α̃ )
λ  += Δλ
Δxᵢ = wᵢ · ∇ᵢC · Δλ            (wᵢ = inverse mass; 0 for fixed points)
```

**Compliance (§3.6):** `α = R² / (M · V)` per tier, with that tier's modulus.

**Damping, velocity pass (§3.5)**, after `v = (x − x_prev)/Δt_s`, per constraint:
```
k_s   = Σ over active soft tiers of 1/α_k          (the constraint's stiffness here)
rate  = Σᵢ ∇ᵢC · vᵢ                                (how fast C is changing)
W     = Σᵢ wᵢ |∇ᵢC|²
κ     = τ · k_s · Δt_s · W
μ     = −rate · (κ / (1 + κ)) / W
vᵢ   += wᵢ · ∇ᵢC · μ                                (removes the fraction κ/(1+κ) of the rate; never reverses it)
```

### A.1 Ranges and tiers
One range: `C` per §3.3; inactive means skipped with `λ := 0`. A one-sided contact has no upper bound, so it can only push out; no clamp on `λ` is needed (§3.3).

Tiered curve on the same quantity `x`: tiers `k = 1..K`, nested bounds `[min_k, max_k]` widening with `k`, compliances `α_k` shrinking with `k`, and `α_K = 0` for a hard limit. Each tier keeps its own `λ_k`. The resulting force outside the rest band is the sum of the active tiers' forces, which is continuous and piecewise linear in `x`. The hard tier has the final word.

**Solving the tiers together (distance, contact) — `Xpbd.SolveTiers`, 2026-10-10.** For these constraints the value changes by exactly `W·Δλ` when the particles move, with `W = Σ wᵢ|∇ᵢC|²`. All the active soft tiers must then be in balance at the same final value `x'`:
```
x' = x + W · Σ_k λ_k ,      λ_k = −C_k(x') / α̃_k
```
With `s_k = W / α̃_k` and `past_k` = how far `x` is beyond tier k's bound (signed), the solution is one move of the value:
```
move = − Σ s_k · past_k / (1 + Σ s_k)        summed over the tiers active at x'
x'   = x + move ,   then clamped into the hard tier's band
Δλ   = move / W                                 (each particle moves by wᵢ · ∇ᵢC · Δλ)
```
The active tiers are found by adding them innermost first and stopping at the first whose bound the value is already back inside; because the bands are nested, that is exact. For a single tier this is the update of A.0. If the constraint has already acted in this substep, its soft `λ` is first taken back (`x − W·Σλ`), which is A.0's `−α̃·λ` term.

Volume (A.3) projects its tiers in order, `k = 1..K`, soft first and hard last: volume is cubic in the positions, so there is no exact joint move.

### A.2 Distance
```
d = |p₁ − p₀| ,  C from the range on d
∇₀ = −(p₁ − p₀)/d ,  ∇₁ = +(p₁ − p₀)/d
```
Tether: `p₁` is the target with `w₁ = 0`, recomputed each frame from its bone-local offset, or from the neighbouring body's current surface.

### A.3 Tetrahedral volume
```
V = ⅙ · ((p₁ − p₀) × (p₂ − p₀)) · (p₃ − p₀) ,   C from the range on V (hard floor > 0)
∇₁ = ⅙ (p₂ − p₀) × (p₃ − p₀)
∇₂ = ⅙ (p₃ − p₀) × (p₁ − p₀)
∇₃ = ⅙ (p₁ − p₀) × (p₂ − p₀)
∇₀ = −(∇₁ + ∇₂ + ∇₃)
```
The hard tier is re-projected up to 4 times per substep, and once more after contacts (§3.3, §3.4).

### A.4 Triangle area
```
n̂ = (b − a) × (c − a) ,  A = ½ |n̂| ,   C from the range on A (stiff above, free below)
∇ₐ = ½ ( (b − c) × n̂ ) / |n̂| ,  and cyclically for b, c
```

### A.5 Bending proxy
For two triangles sharing edge `(a, b)` with opposite vertices `c, d`: a distance constraint on `|d − c|`, rest value from the rest configuration, soft compliance. Replace with a dihedral-angle constraint if buckling looks wrong.

### A.6 Surface contact — [Built 2026-10-09, 4b-2b; validated on rigid substrates]
Sample point `q = u·a + v·b + w·c`, outward normal `n`, tissue particle `p`:
```
g = (p − q) · n ,   C from the tight range on g
∇p = n ,  ∇a = −u·n ,  ∇b = −v·n ,  ∇c = −w·n        (n treated as constant)
denominator = w_p + w_a u² + w_b v² + w_c w² + α̃
```
Rigid substrate: `w_a = w_b = w_c = 0`. Collision: no upper bound, pairing from the broad phase.

As built (`Xpbd.ProjectContact`): the substrate's answer gives `g` (its signed distance) and `n` directly, so the contact is the distance update with its direction supplied by the surface. One query per contact per substep; `n` is held fixed, so the tiers are solved together from it (A.1). The shares `u, v, w` are in the code and have not yet been exercised (4b-3).

**Compliance (§3.6):** `α = t / (M · A)`, the general rule with `R = t` and `V = A · t`. Tier bounds are strains of `t`: a bound at strain `e` is a gap of `e · t`.

**Friction (`Xpbd.ContactFriction`), straight after the normal update, for a contact with `λ_n = Σ_k λ_k > 0`:**
```
W      = w_p + w_a u² + w_b v² + w_c w²
moved  = (p − p_prev) − [u·(a − a_prev) + v·(b − b_prev) + w·(c − c_prev)]     travel this substep, relative to the surface point
slide  = moved − (moved · n) n                                                 the part along the surface
cancel = min(1, μ · W · λ_n / |slide|)                                         1 = it sticks
p     −= (w_p / W) · cancel · slide ,   a += (w_a u / W) · cancel · slide , …
```
`W · λ_n` is how far the contact opened the gap this substep, so this cancels up to `μ` times the push. No friction when `λ_n ≤ 0`.

### A.7 Smooth union within a bone (candidate A only)
```
h = max(k − |dA − dB|, 0) / k
d = min(dA, dB) − h²·k/4
n = normalise( lerp(n_far, n_near, m) )   with  m = clamp(½ + ½(d_far − d_near)/k, 0, 1)
```
Never applied across bones. Masked pieces are excluded first. With more than two pieces the union is folded over them in order, each piece with its own `k`.

**The blended value is not a true distance (measured 4b-2).** In a valley it changes up to about 30% too slowly: uncorrected, the distance was off by 0.33–0.39 mm within 2 mm of the surface. The query corrects it by walking to the surface: `q = p − d·∇d/|∇d|²`, then two more such steps from `q`, sliding along the surface between them so `q` ends under `p`. The returned distance is `(p − q)·n`. With that, error within 2 mm of the surface is 0.00004 mm. Where no other piece is within `1.5·k` of the nearest, or the point is more than `1.5·k` clear of the bone, the nearest piece's exact answer is returned directly.

**Side effect:** where two pieces' surfaces run flush, the blend swells the surface by up to `k/4`. Keep `k` small enough that the blend stays off articular arcs: the femur's is 7 mm for that reason (10 mm reached the arc near 140°).

### A.8 Closest point on a rounded convex piece (candidate A only)
```
q = closest point on the convex core to p      (segment, point, or small polyhedron)
d = |p − q| − r ,   n = (p − q) / |p − q|
```
If `p` is inside the core itself (possible for a cylinder or prism core, never for a segment), the core's nearest face gives the distance (negative) and the direction. The nearest surface point is always `p − d·n`.

---

## Appendix B — Knee slice reference

From `KneeBonesV1` (current scene defaults, in scene units, tuned by eye):

| Item | Value or definition |
|---|---|
| Femur | shaft capsule (length 1.20, r 0.075, offset anteriorly 0.035) + condyle cylinder on the flexion axis (r 0.11, half-width 0.075); shaft stops short of the pivot by 0.055 |
| Tibia | shaft capsule (length 1.05, r 0.055) + plateau capsule (r 0.085, half-width 0.055); geometry starts below the pivot |
| Articular gap | 0.008; constant across the range. Becomes an overlap under §4.3 |
| Patella | kinematic, r 0.058, standoff 0.012; `sweep = −20° + 0.8 × flexion` |
| Limits | −5° to 140° |
| Landmarks | `KneePivot`, `FlexionAxis`, `TibialTuberosity` |
| Query | `ClosestSurface(p) → surfacePoint, normal, signedDist, owner`; add piece id and mask test |
| Measured | shaft gap positive through the range (worst 0.0355 at 140°); articular gap 0.008 everywhere |

**The analytic bones (4b-2), in metres.** `KneeDimensions` in `Assets/Physics/Substrate/KneeBones.cs` holds the values above × 0.375 (1 unit = 1 m), plus the shapes that are new:

| Item | Value or definition |
|---|---|
| Femur | shaft capsule + condyle as a **rounded cylinder** (edge radius 8 mm); smooth union, k = 7 mm |
| Tibia | shaft capsule + plateau as a rounded cylinder (edge radius 6 mm), k = 10 mm + **shin crest: rounded triangular prism**, apex forward, tapering to 55% down the shin, edge radius 4 mm, k = 6 mm |
| Patella | a puck (rounded cylinder, radius 21.75 mm, half-thickness 11 mm), flat face one standoff clear of the condyle; **`sweep = 0.5 × flexion`** (replaces −20° + 0.8 × flexion) |
| Condyle and plateau width | `KneeBonesV1` drew these as flat-ended cylinders but queried them as capsules whose round ends reached a full radius further each side. The analytic bones follow the drawn shape |
| Pose | position + rotation per bone, copied from the rig's Transforms by `KneePoseDriver`; `KneeRig.Pose` is the same formula for headless tests (they agree to 0.00003 mm) |
| Measured | joint space 3.000 mm at every angle; shin to femur ≥ 33 mm; **plateau to femur shaft 2.1 mm at 140°**; kneecap to femur ≥ 3.5 mm |

Two rig-layout errors already fixed, kept so they are not rediscovered: tibia geometry must start below the pivot; the femur shaft must stop short of it.

---

## Appendix C — Glossary

| Term | Meaning here |
|---|---|
| **Substrate** | Whatever surface a layer's inner side rests on: a bone, a muscle, or several bodies joined together. |
| **Substrate query / contract** | The one question every layer asks its substrate: nearest point, outward direction, distance, and which particles own that point. |
| **Surface walking** | Finding the nearest surface point by starting from last substep's triangle and checking its neighbours, instead of searching everything. |
| **Winding** | The order a triangle's corners are listed in. Listing them consistently defines which side is "outside". |
| **Normal** | The direction pointing straight out of a surface at a point. Contact constraints push along it. |
| **Normal jump** | A sudden change in the normal between neighbouring surface points, typically at a crease. It kicks sliding particles sideways. |
| **Smooth union** | Combining two distance shapes so the crease where they meet becomes a rounded fillet. |
| **Rounded convex** | A convex shape with every point pushed out by a fixed radius, like a capsule is a line segment pushed out by a radius. |
| **Convex / concave** | Convex bulges outward everywhere, like an egg. Concave has hollows or dents, like a spoon's bowl. |
| **SDF** | Signed distance field: a 3D grid storing the distance to a surface at each cell. |
| **Compliance** | XPBD's stiffness setting, the inverse of stiffness. Zero compliance is perfectly rigid. |
| **Substep** | One small slice of a physics step. XPBD prefers many small substeps with one solver pass each. |
| **λ (lambda)** | The running total of force a constraint has applied this substep. XPBD keeps it per constraint. |
| **Range / deadzone** | Bounds on a constraint's measured value inside which it applies no force. |
| **Tiered curve** | Several nested ranges on one value, each stiffer than the last, plus an optional hard limit. |
| **Tether** | A constraint tying a tissue point to a fixed point on bone or on a neighbouring muscle, with some allowed slide. |
| **Septum / septum tether** | A connective-tissue sheet between neighbouring muscles; a tether that keeps two neighbours from separating or slipping past each other. |
| **Deep fascia** | The tough sheet wrapping muscles. Fat slides over it. |
| **Depth index** | A number saying which body is on the outside where two bodies stack. |
| **Contact patch / covered region** | A surface area another body is sitting on, so nothing above may slide there. |
| **Junction / hand-off** | The edge of a covered region; a sliding particle crossing it switches to the body on the outside. |
| **Fusiform** | Spindle-shaped: thick in the middle, tapering to both ends. The usual muscle shape. |
| **Mono-articular / bi-articular** | A muscle crossing one joint, or two. |
| **Kinematic** | Moved by animation or script, not by physics. |
| **Helper bone** | An extra kinematic bone driven by a formula of another bone's motion, such as the patella. |
| **Broad phase** | A cheap first pass that finds which things might be touching, before exact tests. |
| **Spatial hashing** | A broad phase that files objects into grid cells through a hash table. Suits deforming tissue. |
| **BVH** | Bounding volume hierarchy: a tree of nested boxes around a shape. Suits rigid shapes. |
| **Tunnelling** | A fast particle passing through a thin surface between two steps without being caught. |
| **Burst** | Unity's compiler that turns restricted C# into fast native code. |
| **Job System** | Unity's system for splitting work across CPU cores. |
| **Graph colouring** | Grouping constraints so no two in a group share a particle, letting each group run in parallel. |
| **Rest state** | The shape a body wants to be in: all its constraints' rest lengths, volumes and targets. |
| **Rest-state pass** | Recomputing the rest state after a slider change, without moving any particle. |
| **Generator** | Code that builds particles and constraints from the anatomy asset and slider values. |
| **Inversion (of generation)** | Reversing the direction of control so rig bone positions define geometry, instead of parameters placing bones. |
| **Inversion (of a tetrahedron)** | A cell turned inside out, with negative volume. A failure. |
| **Sagitta** | The gap between a flat facet and the true curve it approximates, measured at the facet's middle. |
| **Boolean union** | Combining two shapes into one; the parts of each inside the other disappear. |
| **Socket side** | The concave half of a joint, whose articular surface is always covered by the other bone. |
| **Resolution tier** | A preset number of layers or rings for a body. Changing tier rebuilds the body; sliders adjust within a tier. |
| **Macro control** | The selector or coarse slider that picks a resolution tier. |
| **State transfer** | Giving a rebuilt body's new particles positions and velocities blended from the old body, so a rebuild shows no jump. |
| **Material value** | One stiffness number per tissue, per unit size, tuned by eye. Each constraint's compliance is computed from it and the element's rest size (§3.6). |
| **Gap** | How far a particle is from its surface, measured along the surface's outward normal. Negative means inside. The value a contact constraint measures. |
| **Interface** | The thin layer a contact stands for, between a tissue and the surface it lies on: the fascia between layers, or the covering of a bone. It has a thickness and a modulus (§3.6, §5.4). |
| **One-sided / two-sided contact** | Two-sided: the curve has an upper bound, so a particle that lifts is pulled back (every sliding layer). One-sided: no upper bound, so the contact only ever pushes out (a collision). |
| **Friction coefficient (μ)** | How much of the pressing force a surface can turn into resistance to sliding. 0 is perfectly slippery. |
| **Friction angle** | The tilt at which something resting on a slope starts to slide: its tangent equals μ. |
| **Pad** | The 4b-2b test body: a small slab of soft tissue whose underside is built lying on a bone. |
