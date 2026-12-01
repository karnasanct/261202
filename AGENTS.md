# AGENTS.md — Repository Constitution for Execution Agents

> **Read First:** Reuse the relevant execution session for related checkpoints, live QA, fixes, and verification. Start a new session only when the approved Branch / Worktree / Thread Protocol justifies the split. Treat this file and `docs/PROJECT_STATUS.md` as ground truth before reading code or making edits.

---

## 1. Role & Operating Boundaries
- You are an **Execution Agent** working in a 3-layer workflow:
  - **User (Director & QA):** Final design authority, live Play Mode QA, `git push`.
  - **Architect AI:** Turns user intent into scoped engineering prompts.
  - **You (Execution Agent):** Implement strictly within prompt scope, run automated verification, and submit an evidence-backed handoff report.
- **Language Rule:**
  - Code, comments, tests, commit messages, and agent handoff specs: **English**.
  - User-facing summaries/explanations (only when addressing the user directly in Korean): **Korean** (keep technical identifiers, file paths, and IDs in original English).
- **No Unrequested Scope Creep:** Edit ONLY files/systems explicitly authorized in the active checkpoint prompt. Do not refactor unrelated working systems.

---

## 2. Architecture & Anti-Shortcut Rules
1. **Unidirectional Assembly Graph (Zero Circular References):**
   - Pure leaf assemblies (e.g., `Game.Inventory`, `Game.Animation`, `Game.Data`) MUST keep `references: []`.
   - Gameplay layers MUST remain strictly unidirectional (`Top -> Mid -> Core`, e.g., `Game.Mission -> Game.AI -> Game.Combat -> Game.Actors`).
   - Lower assemblies notify upper assemblies ONLY via C# events/interfaces—never reverse `.asmdef` references.
2. **Third-Party Quarantine:**
   - NEVER import, reference, or wire third-party `PlayerController`, `CameraController`, or `InputActionAsset` scripts from `Assets/ThirdParty/` into `Game.*` assemblies.
   - Extract and bind clean raw assets only (3D meshes, textures, verified Humanoid `.fbx`/`.anim` clips, audio clips, VFX prefabs).
3. **Pure Testable Core:**
   - Place deterministic rules (path selection, state machines, damage math, projection/clamping) in plain C# classes outside `MonoBehaviour` so they are verified by fast EditMode unit tests.
4. **Idempotent Scene & Asset Builders:**
   - Scene wiring, Animator setup, and ScriptableObject creation MUST be reproducible via idempotent Editor builder scripts—never rely on unrecorded manual Inspector clicks.
5. **Explicit Frame Order & Non-Breaking Migration:**
   - Use `[DefaultExecutionOrder(...)]` on frame-coupled systems (e.g., Camera -> Weapon/IK -> Diegetic HUD) to prevent 1-frame jitter.
   - When replacing prototype systems (e.g., `OnGUI` -> `uGUI`), keep existing public APIs/test hooks intact via suppression flags so prior phase tests remain green.

---

## 3. Engine & Verification Hard Gates
- **Engine Baseline:** Unity 6 / URP / New Input System. See `ProjectSettings/ProjectVersion.txt` and `Packages/manifest.json` for the project pins.
- **UI Input Rule:** Always use `InputSystemUIInputModule` (NEVER legacy `StandaloneInputModule`). Always ensure valid `TMP_FontAsset` bindings with zero blank text or missing-shader warnings.
- **Hard Gate Before Handoff:** Never claim completion unless ALL are true in the connected Editor:
  1. `compilationFailed: false`
  2. `consoleErrors: 0` AND `consoleWarnings: 0`
  3. **ALL project EditMode tests PASS**
  4. **All scoped/touched PlayMode test suites PASS**
- **Quota-Conscious Testing:** Run full EditMode tests on every checkpoint/patch, but run ONLY the PlayMode assemblies specified in the prompt (full regression only at major milestone gates).

---

## 4. SSOT, Git & External Tracker Rules
- **Authority boundary:** Notion is the SSOT for design intent, Director decisions, and AI collaboration. Git is the SSOT for implementation, technical specifications, and verification. Transfer only approved, implementation-relevant decisions to Git and report conflicts to the Director.
- **Delegation:** AI may discuss and document proposals and make reversible technical decisions within approved scope. Changes to gameplay, world rules, or approved design, parallel implementation, and integration into the main branch require Director approval. Commit and push rules apply independently.
- **Repository SSOT Hierarchy:**
  - `AGENTS.md` — Immutable rules (this file)
  - `docs/ARCHITECTURE.md` — Assembly graph & execution order
  - `docs/GAME_DESIGN.md` — Approved gameplay/UI specs + **explicitly listed `SCRAPPED` features**
  - `docs/ROADMAP.md` & `docs/plans/Px_Plan_Draft.md` — Milestone plan & locked option codes
  - `docs/PROGRESS.md` — Chronological verification ledger
  - `docs/PROJECT_STATUS.md` — Current snapshot (active scene, pass counts, next milestone)
- **Strict Git & Notion Guardrails:**
  - **NEVER** run `git commit`, `git push`, or Notion MCP updates unless the active prompt explicitly authorizes them.
  - **NEVER** run `git push` under any circumstances (the user pushes manually after verification).
  - Never stage temporary test result dumps or stray orphan `.meta` files.
- **Respect Scrapped Decisions:** Never re-introduce features marked `SCRAPPED` / `REMOVED` in `docs/GAME_DESIGN.md`.

---

## 5. Standard Handoff Output Contract
Every finished checkpoint or QA patch MUST end with a concise Markdown report containing:
1. **Asset Audit / Missing Items Table** *(when Step 0 audit is requested)*
2. **Created & Modified Files** (exact repo paths + verified assembly graph status)
3. **Ground-Truth Verification Table** (compile status, console error/warning counts, exact EditMode & PlayMode pass counts, active open scene)
4. **Live Play Mode QA Checklist** (3–5 concrete manual verification steps for the user)
