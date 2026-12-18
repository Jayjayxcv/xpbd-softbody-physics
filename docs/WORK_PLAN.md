# CharacterCreator — Work Plan

**Written:** 2026-10-02, from `docs/GDD.md` §6 (roadmap), `conversation_history/TODO.md`, and `docs/TDD_MODEL_AND_PHYSICS.md` v0.5.
**Purpose:** break the roadmap into steps that say **what** to do, **how**, **when it is done**, and **who** should do it: you by hand, Claude, or both together. Each Claude step also says whether to start a new session, which model and effort to use, and how to prompt it.
**Living document.** Tick steps off in `TODO.md` as usual. When a step's outcome changes the plan, edit this file in the same session.

---

## 1. How the "who" is decided

| Who | Means | Used for |
|---|---|---|
| **You** | You do it by hand; Claude may write a checklist or spec first | Anything judged by eye or by anatomy: modelling in Blender, placing attachment sites, tuning how tissue feels, visual reads, final decisions |
| **Pair** | Claude writes it; you read it until you can explain it back, and ask questions until you can | The core physics you said you need to understand yourself: the XPBD update loop, the contact constraint, surface walking, hand-off, the generators' rest-state pass |
| **Claude** | Claude does it; you review the result, not every line | Plumbing: test harnesses, measurement scripts, file formats, validators, profiling, doc upkeep |

Two rules carry over from how the project has worked so far:
- **Your visual read is the gate** for popping, pinching and silhouette. Claude measures; you watch and describe. Every step that ends in a visual check says so.
- **Decisions stay yours.** Where a step ends in a choice (bone representation, joint envelope, muscle set), Claude prepares the evidence and you decide.

---

## 2. Models, effort and sessions

### Which model

**The developer's choice (2026-10-02): Opus 5.5 for every step.** It does not use the developer's usage credits, and the developer rates it above the currently released Fable models. Select `opus` in the Code tab's model picker, or type `/model opus`.

What varies from step to step is **effort**, set with `/effort` ([model configuration docs](https://code.claude.com/docs/en/model-config)):

| Effort | Use it for in this project |
|---|---|
| **medium** | Clear-scope work: a validator, a profiling run, fibre generation, a spec or checklist |
| **high** | Work where verification matters or edge cases are likely: most implementation and measurement steps |
| **xhigh** | The steps that most need deep reasoning: the solver core, joint hand-off, the muscle and fat generators, design sessions, pushable bones |
| **low** | Doc housekeeping and TODO updates |


### When to start a new session

Start a **new session**:
- at the start of every step below that is marked "new session";
- when moving from a design discussion to building what it decided, so the build session starts with a clean context and a written spec;
- after correcting Claude twice on the same problem. A fresh session with a better prompt beats a long one full of failed attempts, as the [best-practices guide](https://code.claude.com/docs/en/best-practices) notes.

**Before any session that needs Unity:** open the Unity Editor *first*, then start the session, then check that the `ai-game-developer` connector shows as connected. It does not reconnect on its own.

**End every session the same way:** commit, tick `TODO.md`, add a decisions-log entry if anything was decided, and update the memory file if the project state changed. Ask Claude to do this as the last instruction.

### Plan mode

For any step that touches several files, start in **plan mode**: Claude reads and proposes a plan without editing anything. You approve, edit or reject the plan before code is written. This also gives you the explanation up front. Switch it on with the permission-mode selector in the Code tab.

### The prompt template

Paste this at the start of a step's session and fill the brackets. The per-step sections below give the step-specific parts.

```text
Step [ID]: [step name] — see docs/WORK_PLAN.md §[section].

Read first: conversation_history/TODO.md, docs/WORK_PLAN.md §[section],
and docs/TDD_MODEL_AND_PHYSICS.md §[sections].

Goal: [one or two sentences: the outcome, not the steps].

Done when: [the step's "done when" list, copied].

How I want to work:
- Start in plan mode. Explain the approach and why before writing code; wait for my OK.
- [Pair steps only] I need to understand [the core piece] myself. After writing it,
  walk me through it line by line and answer my questions before moving on.
- Results go to a file, not the console. Follow the measurement protocol in TDD §10.3.
- When something is judged by eye, stop and ask me to watch and describe.
- Don't start the next step. Stop when this one's "done when" is met.

At the end: commit, update TODO.md, log decisions, update memory.
```

**For xhigh steps**, describe the outcome rather than the steps, and hand the problem over whole. Keep the "Goal" and "Done when" lines sharp and leave the method to Claude. The "How I want to work" lines stay, because they are about you, not the method.

---

## 3. The steps

Each step lists **What**, **How**, **Done when**, **Who**, and **Session**.

### Step 0 — Before 4b (short)

**0.1 Confirm the sanity-check corrections — done 2026-10-02.** Per-element compliance and one continuous fat shell were accepted. The groove allowance was reworked by the developer: contact stays firm, and fat's edges get a soft first stretch tier. Firmness by size is decided after testing.

An off-machine git backup was considered and skipped by the developer.


---

### Step 4b — Contact framework on the knee bones, in XPBD

The biggest step, split into six parts plus 4b-2b. Parts 1–3 can be built and tested without each other; 2b needs 1 and 2; 5 needs 2 to 4; 6 needs all of them.

**4b-1 XPBD solver core**
- **What:** the new solver every later step uses. Particles and constraints as flat arrays of plain structs, ready for Burst. Constraint records carry tiered ranges (TDD §3.3). Compliance is computed per element from a material value (TDD §3.6). There is a substep loop with gravity and mild damping, plus distance and tet-volume constraints.
- **How:** a new folder and assembly for the solver, separate from the old prototypes. Unit tests go in Unity's Test Framework so Claude can run them through the Unity connector.
- **Done when:**
  - Tests pass for the following:
    - a tiered curve's force is continuous across each tier boundary;
    - a squashed tet never inverts;
    - a hanging blob's sag changes by only a few percent between ~~4~~ **8** and 16 substeps (revised 2026-10-03: 4 vs 16 was 11% for the default jelly; the developer adopted the substep rule, TDD §3.5);
    - the same material at two mesh resolutions sags about the same, which confirms per-element compliance.
  - The same blob at half and double size is run so you can see how firmness changes with size. This is the first input to the firmness-by-size decision (TDD §3.6).
  - You watch a soft blob drop and settle, and it looks right.
  - You can explain the substep loop and one constraint update in your own words.
- **Who:** **Pair.** This is the heart of the project, so it is the code you should know best. It is short: the update itself is a few dozen lines.
- **Session:** **new session, Opus, xhigh effort, plan mode first.**
- **Prompt goal:** "Build the XPBD solver core described in TDD §3 and Appendix A, with per-element compliance (§3.6) and tiered ranges (§3.3), Burst-ready. Prove it with the tests listed in WORK_PLAN 4b-1."
- **Outcome (2026-10-03):** built in `Assets/Physics/`. Decisions made along the way are in TDD v0.7 and the decisions log:
  - the compliance formula;
  - damping moved to a velocity pass;
  - a final hard-volume pass;
  - the substep rule.

  For later steps:
  - **Slow tests run through `TestLauncher.RunAsync`, not the connector directly.** The full suite takes about 30 minutes in plain C#.
  - **The visual-read overlay (`XpbdDebugLines`) is reusable** for every later visual read.

**4b-2 Substrate contract and analytic bones (candidate A)**
- **What:** the surface-query contract (TDD §5.1), and the knee bones rebuilt as rounded-convex pieces with smooth union inside each bone. That includes a rounded triangular prism for the shin crest, a piece id per piece, and a mask test. `KneeBonesV1` stays as the pose driver.
- **Done when:**
  - Signed distance matches a brute-force check at random points.
  - The normal turns smoothly across the shaft-to-condyle valley, with a stated maximum angle change per millimetre.
  - The shin crest piece is visible in the scene.
- **Who:** Claude. **Session:** new session, Opus, high effort, plan mode first.
- **Outcome (2026-10-09):** built in `Assets/Physics/Substrate/`; numbers in `outputs/4b-2/`; scene `Assets/Physics/Demo/KneeBonesAnalytic.unity`. Decided along the way (TDD v0.8, decisions log):
  - scene units are metres;
  - the contract is plain structs and static functions, not an interface;
  - the bones are shown by a mesh built from the query;
  - the contact constraint gets its own step, 4b-2b;
  - the kneecap sits opposite the femur-tibia bisector.

  For later steps:
  - **`TestLauncher.RunAsync(step, testClass)` now takes the step**, and each test names its own `outputs/<step>/` folder.
  - **The query is accurate within 2 mm of the surface** (0.00004 mm). Beyond about 10 mm, near a valley, it is good to a few millimetres only.
  - **The shin crest prism is the costly piece** (1,530 ns against 200–370 for the others). Worth a cheaper query only if candidate A wins.
  - **The plateau comes within 2.1 mm of the back of the femur shaft at 140°.** 4b-5 enlarges the plateau, so check this pair there.
  - **`AnalyticBonesView` works in edit mode**, so a still visual read needs no play mode.

**4b-2b Surface-contact constraint** *(added 2026-10-09)*
- **What:** the contact constraint of TDD Appendix A.6, built once for every sliding layer: tight range on the gap along the substrate normal, shared correction by the sample's shares and masses, friction in the velocity pass. It takes the "Contacts" slot in the substep loop and retires the temporary `FloorPlane`.
- **How:** tested against the analytic bones from 4b-2, which are rigid and have exact normals, so any fault found is the constraint's. The shared-correction part is written here and tested in 4b-3, when a soft surface exists. *(As built, friction is applied with the contact in the position solve, not in the velocity pass: see the outcome note.)* The tethered test needs something to tether with, and the tether system is scheduled for 4b-5 and 4c: the session proposes the smallest thing that lets the test run (a distance constraint to a kinematic target is already possible) and does not build the tether system.
- **Done when:**
  - Tests pass for the following:
    - a single particle pressed onto a bone settles at the gap the tier curve predicts for that force, at 4, 8 and 16 substeps. This checks the contact on its own before any blob is involved, as the single-spring test did in 4b-1;
    - a blob resting on the femur stays within its rest band, with a stated worst penetration and worst lift-off, and the clipping tolerance of TDD §10.1 fixed from it;
    - a blob pushed across the shaft-to-condyle valley slides without a kick, with a control on bones built with smoothing off;
    - a blob on the underside of a bone: untethered and unconstrained (its contact has no upper bound) it comes away; tethered it stays on. Both asserted. *(Wording corrected by the developer 2026-10-09: untethered but constrained, with an upper bound, it hangs at the lowest point and does not come away.)*
    - friction: a particle on a tilted surface holds below the friction angle and slides above it;
    - no inverted tets in any of the above;
    - the 4b-1 blob drop gives the same result on the new contact as on `FloorPlane`;
    - the 14 tests from 4b-2 and the 11 from 4b-1 still pass.
  - Cost per contact update is reported, with the surface query's share shown separately.
  - You've watched a blob slide over the knee, across the valley and over the shin crest, and it looks right.
  - You can explain the contact update in your own words.
- **Who:** **Pair.** **Session:** new session, Opus, high effort, plan mode first.
- **Outcome (2026-10-09 to 10-10):** built in `Assets/Physics/Core/` (`Xpbd.ProjectContact`, `ContactFriction`, `SolveTiers`, `ContactMaterial`), `Substrate/Planes.cs`, `Demo/ContactScenario.cs`; numbers in `outputs/4b-2b/`; scene `Assets/Physics/Demo/KneeContact.unity`. Decided along the way (TDD v0.9, decisions log):
  - an interface has a thickness, so a contact's compliance uses the same rule as every other constraint (default 1 mm, 100 kPa, hard limits at ±50%);
  - one-sided or two-sided is the curve's upper bound, with one update for both;
  - friction is a position correction applied with each contact, not part of the velocity pass;
  - a plane is a substrate kind, and `FloorPlane` is removed;
  - a constraint's tiers are solved together (distance and contact);
  - tethers sit at a body's ends, on a row of particles.

  For later steps:
  - **The shared correction for soft surfaces is written and untested.** Its test is the first thing 4b-3's mesh surface makes possible.
  - **The tether here is temporary scaffolding** (`ContactScenario.AddTemporaryTether`): a string from a pinned particle. 4b-5 and 4c build the real one. One string on one particle crushes soft tissue; use a row.
  - **A particle is told one bone.** The demo hides the bones a body was not told about, because it passes straight through them.
  - **Bones are treated as standing still within a step.** Before 4b-6 flexes the knee under a body, decide how a bone's motion reaches the contact (TDD §14).
  - **At 6 mm cells the test body needed a 3 kPa tissue and 32 substeps** to meet the substep rule, and its particle density is far above what a whole character can afford. Both feed 4c-4.
  - **The surface query is most of a contact's cost:** 76% on the femur, 94% on the tibia (about 170 ns for the update and 150 ns for friction, against 800 to 5,400 ns for the query).
  - **Solving the tiers together costs about 85 ns more per update** in plain C#, for every distance constraint as well as every contact. Worth tightening when the solve is profiled (4c-4).
  - **`TestLauncher` now starts from an update callback.** `delayCall` does not fire while Unity is in the background. After a visual read, stop play mode and save the scene before launching tests.
  - **`XpbdContactDemo` draws after every substep,** so slow motion shows what the solver did. Reuse that for later visual reads.

**4b-3 Mesh surfaces and walking**
- **What:** the mesh implementation of the contract: surface walking with the early-out and capped repeat (TDD §5.2), plus winding and blended vertex normals (§5.3). Also a **mesh validator** that runs at import. It checks the mesh is closed and consistently wound, counts triangles, checks facet density in articular regions, and checks the round side's articular region is symmetric about its axis.
- **Done when:**
  - A test point dragged around a sphere and a torus stays matched with no jumps.
  - Early-out rate and query cost are logged.
  - The validator rejects a deliberately broken mesh.
  - *(Carried from 4b-2b, 2026-10-10.)* The contact's shared correction is tested on a soft surface: a particle pressed onto a soft sheet moves the particle and the sheet's three owning particles by their shares and masses, for the normal update and for friction. It was written in 4b-2b and could not be tested against rigid bones.
- **Who:** **Pair** for walking, since tissue rides on it everywhere; Claude for the validator.
- **Session:** new session, Opus, high effort.

**4b-4 Mesh bones (candidate B)**
- **(a) Code-built meshes.**
  - **What:** the same shapes as 4b-2, turned into triangles by code at a chosen density, with 32+ segments in articular regions. This makes the comparison fair: same shape, different representation.
  - **Who:** Claude. **Session:** continue 4b-3's session if it is not long, otherwise new; Opus, medium.
- **(b) Anatomical knee meshes, made by you in Blender.**
  - **What:** the distal femur, proximal tibia and patella as real shapes. These test what meshes are *for*, which is shapes primitives can't make. The tibia's crest and flat medial face matter most.
  - **How:** Claude first writes a one-page modelling spec covering:
    - scale and units;
    - each bone's local frame and its axis from bone positions;
    - closed mesh with outward-facing normals;
    - the condyle's articular region as a surface of revolution about the flexion axis, 32+ segments;
    - the tibial plateau rim raised to overlap the condyles, staying inside the real knee's width;
    - a triangle budget;
    - export format and naming.
  
    You model to the spec and export. Claude's validator from 4b-3 checks the result on import.
  - **Who:** **You**, with an optional Blender connector (§5).
  - **Session:** a short Claude session to write the spec, Opus, medium. Then your Blender work.
- **Done when:** both mesh sets pass the validator, and you are happy with the anatomical meshes' silhouette in Blender.

**4b-5 Joint line, masks and hand-off**
- **What:** the composite substrate (TDD §5.5).
  - **Joint-line overlap:** the socket side is enlarged, and the intersection line is the junction.
  - **Masks:** for the knee joint itself, and covered regions read from live contacts.
  - **Hand-off:** done by depth index, with masked-region recovery.
  - **Pose-driven masks:** the socket side's mask is fixed, and the round side's rotates with flexion.
- **Done when:**
  - A test particle walked from femur to tibia across the overlap line hands off once and never sits inside a masked region.
  - Masks stay correct through the full −5° to 140° sweep.
  - This works for both bone candidates.
- **Who:** **Pair** for the hand-off logic. **Session:** new session, **Opus, xhigh effort**, plan mode first. This is the subtlest code in the framework.

**4b-6 Comparison run and decisions**
- **What:**
  1. A passive soft blob, loosely tethered, slides over the knee through repeated full flexion.
  2. It runs on candidate A, candidate B (code-built) and candidate B (yours).
  3. Metrics from TDD §10.1 and the five comparison criteria from §4.1 go into a results file and a comparison table.
- **Done when:**
  - The comparison table is filled in.
  - **You** have done two visual reads: the shin crest and kneecap on a thin setting, and the sides of the knee at full flexion. The second decides whether the enlarged socket is enough or the next envelope option is needed.
  - **You** have decided the bone representation.
  - Both decisions are logged, and the TDD and GDD are updated.
- **Who:** Claude runs and reports; **you decide.** **Session:** new session, Opus, high effort.

---

### Step 3 — Synthetic collision (after 4b)

- **What:** discovered contact (TDD §5.6). This means a spatial-hash broad phase for soft bodies, and a bounding-box tree for rigid bones. Two cases: two free blobs, and a kinematic blob against a free one.
- **Done when:**
  - No penetration beyond tolerance.
  - No tunnelling at a stated maximum speed.
  - You've watched both cases.
- **Who:** Claude; your visual read.
- **Session:** new session, Opus, high. It can run in parallel with 4c in its own worktree, since it touches different files.

---

### Step 4c — Knee muscles

**4c-1 Attachment sites and relationships**
- **What:** for each body in the provisional set (TDD §6.5), fill in four things:
  - its origin and insertion footprints on the knee bones;
  - its depth index;
  - its compartment neighbours;
  - its end taper.
- **How:** Claude writes a checklist per muscle, including where each attaches anatomically. You place the footprints using anatomy references, as marked regions on your Blender bone meshes or as positions in the Unity Inspector. This is anatomy judgement, and the step most worth doing yourself.
- **Done when:** every body's footprints and relationships are in the anatomy asset, and you've checked them against a reference.
- **Who:** **You.** **Session:** a short Claude session for the checklist, Opus, medium.

**4c-2 Muscle generator**
- **What:** builds each muscle from its definition. That covers:
  - the spindle-shaped closed body with interior tets;
  - origin and insertion tethers;
  - septum tethers between neighbours;
  - stacking contacts by depth index;
  - the volume slider's rest-state pass (TDD §6.6);
  - resolution tiers for muscle rings (§2.5).
- **Done when:**
  - All bodies build from the asset.
  - Belly radius tracks the volume slider.
  - No body inverts through the flexion sweep.
  - A tier switch shows no visible jump.
- **Who:** **Pair** on the rest-state pass and tier switch; Claude for the rest.
- **Session:** new session, **Opus, xhigh effort**, plan mode first.

**4c-3 Bring-up and feel**
- **What:** run the knee with muscles, fix what breaks, and tune each tissue's material value.
- **Done when:** muscles cross the joint without popping, and the knee looks right to you at three poses.
- **Who:** Claude fixes; **you tune feel by eye**, since stiffness is aesthetic. **Session:** new session, Opus, high. Raise effort to xhigh if a failure resists two attempts.

**4c-4 Profile, Burst test, budget**
- **What:**
  1. Time the plain C# solve.
  2. If it is over budget, port the solve loop to a Burst job and time it again.
  3. Rewrite the particle budget in the GDD from the measurements.
- **Done when:** the numbers are in the GDD and decisions log.
- **Who:** Claude. **Session:** new session, Opus, medium.

---

### Step 4d — Fiber directions

- **What:** fibres generated from origin to insertion (TDD §6.3), as the stiffest direction of each muscle's distance constraints.
- **Done when:**
  - The belly visibly thickens as the knee flexes, judged by you.
  - Belly radius measurably increases with flexion.
- **Who:** Claude; your visual read. **Session:** new session, Opus, medium.

### Step 4e — Joint verification

- **What:** confirm muscles cross the joint cleanly, and hold joint-region flesh with tiered ranges. If 4b-6 found the enlarged socket insufficient, try the next envelope option here.
- **Done when:** a full sweep shows no inversion and no penetration, and you see no popping at the joint.
- **Who:** Claude; your visual read. **Session:** new session, Opus, high.

### Step 4f — Fat over the knee

**4f-1 Fat generator**
- **What:** one continuous layered shell (TDD §7), covering:
  - smoothing that grows outward and with the fat slider;
  - a rest-thickness field with a floor;
  - the composite substrate;
  - firm contact to the substrate, and a soft first stretch tier on fat's own edges so points can follow grooves (§5.4);
  - tethers;
  - resolution tiers with state transfer behind a macro control.
- **Done when:**
  - Fat thickness tracks the slider.
  - Fat stays on its substrate everywhere, including the underside of the limb under gravity.
  - A tier switch shows no jump.
  - The popliteal hollow fills without an air gap.
  - A fat point sliding across a groove between muscles reaches the floor without jitter, judged by you.
- **Who:** **Pair** on the rest-shape smoothing. **Session:** new session, **Opus, xhigh effort**, plan mode first.

**4f-2 Anchor lines and look**
- **What:** decide where fat is anchored and how fat feels: the crease behind the knee, and whether the fold above the kneecap needs its own anchor line.
- **Done when:** folds appear where you expect at full flexion and deepen with more fat.
- **Who:** **You** decide and tune; Claude implements what you choose. **Session:** new session, Opus, medium.

### Step 4g — Joint-region tissue contact

- **What:** discovered contact at full flexion, such as calf pressing thigh. Tissue bulges rather than inverts.
- **Done when:** there is no inversion at 140°, and you judge the bulge plausible.
- **Who:** Claude; your visual read. **Session:** new session, Opus, high.

### Step 4h — Skin

- **What:** membrane constraints on fat's outer surface (TDD §8), plus:
  - the J-shaped stretch curve;
  - the render mesh, with optional subdivision;
  - a strain attribute for later wrinkle maps.
- **Done when:** the skin looks smooth over the knee at all three poses and you see no pinching you'd call implausible.
- **Who:** Claude for the constraints. **You** for the material and shader look, kept simple until art direction exists.
- **Session:** new session, Opus, high.

### Step 4 exit — The knee proof of concept

- **What:** the exit protocol in TDD §10.2: a full sweep plus three held poses, with the muscle and fat sliders each at low, default and high.
- **How:** Claude automates the sweep and writes a metrics report. You do the nine visual reads.
- **Done when:** every metric passes and you sign off. That is the project's central proof.
- **Who:** Claude reports; **you decide.** **Session:** new session, Opus, high.

---

### Step 5 — Generalize outward

**5-0 Hip slice design**
- **What:** the ball-joint risk recorded at the vertical-slice decision. This covers the femoral head as the round side, the acetabulum as the enlarged socket, muscles whose pull direction changes through the range, and three rotational degrees of freedom.
- **How:** a design-only session. It ends in additions to the TDD, not code.
- **Who:** Pair; you decide. **Session:** new session, **Opus, xhigh effort, plan mode throughout.**

**5-1 to 5-n Hip, then region by region**
- The same pattern as the knee for each region. **You** do bone meshes in Blender, if meshes won, and attachment sites. **Claude** reuses the generators.
- One new session per region, on Opus. Use xhigh effort when a region needs new design, such as the shoulder blade sliding over the ribs.

**5-x Whole-body fat model and the editor window decision**
- **You** decide whether authoring needs a painting window (TDD §9.2). **Claude** builds what you decide.

### Step 6 — First test character

- **What:** one full body on a real rig. Geometry is driven by rig bone positions, not the reverse (TDD §9.3). This step also decides how the rig receives slider changes (TDD §4.5, still open).
- **Who:**
  - **You** make or choose the rig in Blender, or use a Mixamo or Unity humanoid rig.
  - **You** make or choose a few test animations: walk, squat, arm raise.
  - **Claude** handles the rig import, generator inversion and slider mechanism.
- **Session:** a design session first (Opus, xhigh), then a build session (Opus, high).

### Step 7 — Self-collision, stability, pushable bones

- **What:** test the whole body under animation. Build bones that physics can push back from their animation targets (TDD §4.4), and the kinematic-blob-against-rigid-body case moved here from step 3.
- **Who:** Claude; your visual reads. **Session:** **Opus, xhigh effort** for the pushable bones; high for the stability runs.

### Step 8 — Ogre to fairy

- **What:** body presets across the full range, tested static and animated. This is the direct test of success criteria 1 and 2.
- **Who:** **You** make the presets and do the visual reads; Claude measures. **Session:** Opus, medium.

### Step 9 — Detail attachments

- **Horns:** you model them in Blender; Claude attaches them to bones.
- **Tails, wings and ears:** these need their own physics. Start with a design session at xhigh effort, then build at high.

### Step 10 — Reassess

- **Who:** You. Continue into future work such as cloth, or stop.

---

## 4. Summary table

| Step | Who | New session | Model, effort (all Opus) |
|---|---|---|---|
| 0.1 confirmations | You | — | done |
| 4b-1 solver core | **Pair** | yes | **Opus, xhigh** |
| 4b-2 analytic bones | Claude | — | done 2026-10-09 |
| 4b-2b surface-contact constraint | **Pair** | — | done 2026-10-10 |
| 4b-3 mesh walking, validator | **Pair** + Claude | yes | Opus, high |
| 4b-4a code-built meshes | Claude | maybe | Opus, medium |
| 4b-4b anatomical knee meshes | **You** (Blender) | spec only | Opus, medium |
| 4b-5 joint line, masks, hand-off | **Pair** | yes | **Opus, xhigh** |
| 4b-6 comparison, decisions | Claude runs, **you decide** | yes | Opus, high |
| 3 synthetic collision | Claude | yes, parallel | Opus, high |
| 4c-1 attachment sites | **You** | checklist only | Opus, medium |
| 4c-2 muscle generator | **Pair** + Claude | yes | **Opus, xhigh** |
| 4c-3 bring-up, feel | Claude + **you tune** | yes | Opus, high |
| 4c-4 profile, Burst, budget | Claude | yes | Opus, medium |
| 4d fibers | Claude | yes | Opus, medium |
| 4e joint verification | Claude | yes | Opus, high |
| 4f-1 fat generator | **Pair** + Claude | yes | **Opus, xhigh** |
| 4f-2 anchor lines, look | **You** + Claude | yes | Opus, medium |
| 4g joint contact | Claude | yes | Opus, high |
| 4h skin | Claude + **you** (look) | yes | Opus, high |
| 4 exit | Claude reports, **you decide** | yes | Opus, high |
| 5-0 hip design | Pair, you decide | yes | **Opus, xhigh** |
| 5 regions | **You** (bones, sites) + Claude | per region | Opus |
| 6 test character | **You** (rig, anims) + Claude | design, then build | Opus, xhigh then high |
| 7 pushable bones | Claude | yes | **Opus, xhigh** |
| 8 extremes | **You** + Claude | yes | Opus, medium |
| 9 attachments | **You** (horns) + Claude | yes | Opus, xhigh for design |

---

## 5. The Blender connector

**Can it be used? Yes.** Blender's developers built an official connector for Claude, released with Anthropic's *Claude for Creative Work* in 2026. It gives Claude access to the open Blender scene through Blender's Python API. Claude can read scene data, run Python scripts and batch-apply changes. According to [Claude Academy](https://academy.claude.com/tutorials/using-the-blender-connector-in-claude), it needs Blender 4.2 or later and runs on the same machine as Claude. It is added under Customize, then Connectors, in Claude Desktop, and works with Claude Code through a separate MCP setup.

**Should it be? For some of the Blender work, not most.**

| Good use | Why |
|---|---|
| Building geometry that must satisfy a rule exactly: the condyle's articular region as a surface of revolution with 32+ segments, the plateau rim's overlap | Precise and repetitive, and a script gets it exactly right every time |
| Checking a mesh: closed, winding, triangle count, symmetric about the axis | Faster than eyeballing; the same checks as Claude's Unity validator, run before export |
| Placing many markers from a list, such as attachment-site markers | Tedious by hand |
| Export with consistent settings | Avoids scale and axis mistakes between Blender and Unity |

| Not a good use | Why |
|---|---|
| Shaping the shin crest, tibial tuberosity or kneecap | That is silhouette judgement, which the project relies on your eye for |
| Placing attachment sites | Anatomy judgement, and the step most worth learning by doing |

**How to use it so you still understand everything:**
- Ask Claude to save any script it would run as a `.py` file in `scripts/blender/`, and read it before running. You can rerun it later without Claude, and it's in git.
- Use the connector live mainly for inspection and checks.
- Save the `.blend` file before letting Claude change the scene. Changes only persist when you save, and a script can change many things at once.

**When to set it up:** at step 4b-4(b), when you start the knee meshes. Not before, since nothing earlier uses Blender.
