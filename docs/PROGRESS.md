# Verification Ledger

## 2026-12-02 — R0.1 preflight

- Confirmed the workspace and Git root were both `C:\Users\leejk\Documents\00_DEV\Games\261202`. Git reported an unborn `main` with only `AGENTS.md`, `FIRST_TASK.md`, and `NOTION_PROTOCOL.md` untracked.
- The workspace had no Unity project, existing scene, tests, third-party assets, or `docs/PROJECT_STATUS.md`. R0.1 requires no third-party assets. The original quarter-view brief was archived without changing its bytes.
- Read the Notion work order, governance documents, workflow playbook, and Game Vision v0.1. Updated the authorized local governance files for the approved SSOT and session rules.
- Selected installed Unity `6000.6.11f1 (34837772f4f8)` and its bundled blank URP template. The `6000.3.1f1` Hub directory had no Unity executable at its expected editor path.
- Unity Package Manager resolved URP `17.6.0`, Input System `1.20.0`, and Unity Test Framework `1.8.0`.

## 2026-12-02 — R0.1 implementation and verification

- Seeded the blank URP baseline, pinned packages, and selected the New Input System. The builder generated the scene and an unlit marker material, then registered one enabled build scene entry. Rebuilding preserved the scene GUID.
- The sandboxed Editor startup hit license and Burst IPC timeouts. The installed Editor completed the project work in the regular user environment. Replaced a deprecated Unity API overload to clear compiler warnings and removed an unused `AudioListener` after PlayMode reported it belonged to a disabled package.
- Final Unity compilation and scene build exited 0. The compiled Core assembly references only `netstandard`. Compiled project references match the acyclic graph in [Architecture](ARCHITECTURE.md). All Assets have matching metadata and no orphan metadata was found.
- Final NUnit results in `Logs/R01-final-editmode.xml` and `Logs/R01-final-playmode.xml` each show 1 passed, 0 failed, 0 skipped, and 0 inconclusive. EditMode ran without an assembly filter. PlayMode ran with the `Game.Simulation.Tests.PlayMode` filter.
- In the open Unity Editor, the active scene was `R0_Bootstrap`, the Game view rendered the teal marker, and the Console showed 0 errors and 0 warnings. Director Live QA is pending.
- Git remains on unborn `main` with nothing staged. No commit, push, or external update was made.

## R0.1 file inventory

The three pre-existing files were modified. All other listed files were created for R0.1.

- Modified `AGENTS.md`, `FIRST_TASK.md`, and `NOTION_PROTOCOL.md`.
- Created the paths below, including Unity metadata. Test output and editor caches are ignored.

- `.gitignore`
- `Assets/Game.meta`
- `Assets/Game/Simulation.meta`
- `Assets/Game/Simulation/Core.meta`
- `Assets/Game/Simulation/Core/BootstrapCheckpoint.cs`
- `Assets/Game/Simulation/Core/BootstrapCheckpoint.cs.meta`
- `Assets/Game/Simulation/Core/Game.Simulation.Core.asmdef`
- `Assets/Game/Simulation/Core/Game.Simulation.Core.asmdef.meta`
- `Assets/Game/Simulation/Editor.meta`
- `Assets/Game/Simulation/Editor/BootstrapSceneBuilder.cs`
- `Assets/Game/Simulation/Editor/BootstrapSceneBuilder.cs.meta`
- `Assets/Game/Simulation/Editor/Game.Simulation.Editor.asmdef`
- `Assets/Game/Simulation/Editor/Game.Simulation.Editor.asmdef.meta`
- `Assets/Game/Simulation/Scenes.meta`
- `Assets/Game/Simulation/Scenes/BootstrapIndicator.mat`
- `Assets/Game/Simulation/Scenes/BootstrapIndicator.mat.meta`
- `Assets/Game/Simulation/Scenes/R0_Bootstrap.unity`
- `Assets/Game/Simulation/Scenes/R0_Bootstrap.unity.meta`
- `Assets/Game/Simulation/Tests.meta`
- `Assets/Game/Simulation/Tests/EditMode.meta`
- `Assets/Game/Simulation/Tests/EditMode/BootstrapCheckpointTests.cs`
- `Assets/Game/Simulation/Tests/EditMode/BootstrapCheckpointTests.cs.meta`
- `Assets/Game/Simulation/Tests/EditMode/Game.Simulation.Tests.EditMode.asmdef`
- `Assets/Game/Simulation/Tests/EditMode/Game.Simulation.Tests.EditMode.asmdef.meta`
- `Assets/Game/Simulation/Tests/PlayMode.meta`
- `Assets/Game/Simulation/Tests/PlayMode/BootstrapSceneTests.cs`
- `Assets/Game/Simulation/Tests/PlayMode/BootstrapSceneTests.cs.meta`
- `Assets/Game/Simulation/Tests/PlayMode/Game.Simulation.Tests.PlayMode.asmdef`
- `Assets/Game/Simulation/Tests/PlayMode/Game.Simulation.Tests.PlayMode.asmdef.meta`
- `Assets/Game/Simulation/Unity.meta`
- `Assets/Game/Simulation/Unity/BootstrapIndicator.cs`
- `Assets/Game/Simulation/Unity/BootstrapIndicator.cs.meta`
- `Assets/Game/Simulation/Unity/Game.Simulation.Unity.asmdef`
- `Assets/Game/Simulation/Unity/Game.Simulation.Unity.asmdef.meta`
- `Assets/Settings.meta`
- `Assets/Settings/DefaultVolumeProfile.asset`
- `Assets/Settings/DefaultVolumeProfile.asset.meta`
- `Assets/Settings/Mobile_RPAsset.asset`
- `Assets/Settings/Mobile_RPAsset.asset.meta`
- `Assets/Settings/Mobile_Renderer.asset`
- `Assets/Settings/Mobile_Renderer.asset.meta`
- `Assets/Settings/PC_RPAsset.asset`
- `Assets/Settings/PC_RPAsset.asset.meta`
- `Assets/Settings/PC_Renderer.asset`
- `Assets/Settings/PC_Renderer.asset.meta`
- `Assets/Settings/SampleSceneProfile.asset`
- `Assets/Settings/SampleSceneProfile.asset.meta`
- `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`
- `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset.meta`
- `Packages/manifest.json`
- `Packages/packages-lock.json`
- `ProjectSettings/AudioManager.asset`
- `ProjectSettings/ClusterInputManager.asset`
- `ProjectSettings/DynamicsManager.asset`
- `ProjectSettings/EditorBuildSettings.asset`
- `ProjectSettings/EditorSettings.asset`
- `ProjectSettings/GraphicsSettings.asset`
- `ProjectSettings/InputManager.asset`
- `ProjectSettings/MemorySettings.asset`
- `ProjectSettings/MultiplayerManager.asset`
- `ProjectSettings/NavMeshAreas.asset`
- `ProjectSettings/PackageManagerSettings.asset`
- `ProjectSettings/Physics2DSettings.asset`
- `ProjectSettings/PhysicsCoreProjectSettings2D.asset`
- `ProjectSettings/PresetManager.asset`
- `ProjectSettings/ProjectAuditorSettings.asset`
- `ProjectSettings/ProjectSettings.asset`
- `ProjectSettings/ProjectVersion.txt`
- `ProjectSettings/QualitySettings.asset`
- `ProjectSettings/SceneTemplateSettings.json`
- `ProjectSettings/ShaderGraphSettings.asset`
- `ProjectSettings/Switch2PlayerSettings.asset`
- `ProjectSettings/TagManager.asset`
- `ProjectSettings/TimeManager.asset`
- `ProjectSettings/URPProjectSettings.asset`
- `ProjectSettings/UnityConnectSettings.asset`
- `ProjectSettings/VFXManager.asset`
- `ProjectSettings/VersionControlSettings.asset`
- `ProjectSettings/XRSettings.asset`
- `docs/ARCHITECTURE.md`
- `docs/GAME_DESIGN.md`
- `docs/PROGRESS.md`
- `docs/PROJECT_STATUS.md`
- `docs/ROADMAP.md`
- `docs/archive/FIRST_TASK_legacy.md`
- `docs/plans/R0_Plan_Draft.md`

## 2026-12-02 — R0–R1 closeout

- R0.2 verified a deterministic clock and world, stable IDs, reset, immutable snapshots, and a replaceable policy. Its checkpoint passed 13 EditMode and 1 PlayMode tests.
- Integrated R0.3 + R1 verified fixed-tick playback, queued backlog, seeded reset, configurable world state, agent inspection, and UI raycasts. Unity 6000.6.11f1 compiled successfully. In the connected Editor, the Console showed 0 errors and 0 warnings, all 21 EditMode tests passed, and all 4 scoped PlayMode tests passed, with 0 failures, skips, or inconclusive results. The PlayMode run included the original bootstrap test. The research scene was left open.
- Director Live QA was approved on 2026-12-02. Closeout reused the existing test evidence. R2 Autonomous Agent Cognition & Decision-Making is next and requires a separate work order.

### Headless Core performance

Intel Core i7-12700H (20 logical processors), Windows x64 build 26300, .NET 10.0.15 Release, single thread, workstation GC, tiered compilation disabled. Stopwatch ran at 10 MHz. Each population used seed 42 and the placeholder policy, with 2,000 warmup ticks, a reset, and 5,000 timed ticks of SimulationWorld.Step(). Snapshot creation and Unity rendering were outside the timed loop. Full collections were requested before each timed sample.

| Agents | Mean ms/tick | Median ms/tick | P95 ms/tick | Allocated bytes/tick | Gen 0 / 1 / 2 collections |
| ---: | ---: | ---: | ---: | ---: | --- |
| 10 | 0.000378 | 0.000200 | 0.000300 | 264 | 0 / 0 / 0 |
| 100 | 0.003130 | 0.002100 | 0.007200 | 2,424 | 0 / 0 / 0 |
| 1,000 | 0.022599 | 0.021800 | 0.025200 | 24,024 | 9 / 0 / 0 |
| 10,000 | 0.246702 | 0.230200 | 0.468800 | 240,024 | 357 / 357 / 357 |

Each tick allocates a replacement agent-state array to preserve previously published snapshots. Allocation scales with population. At 10,000 agents the array crosses .NET's large-object threshold, and the timed run recorded 357 Gen 2 collections. The generation counts are cumulative by generation. These measurements characterize the placeholder Core workload on this host. Viewer frame rate and future policy costs require their own measurements.

Deferred candidates include reusing or pooling state buffers with explicit snapshot ownership and profiling Viewer mesh updates independently. Any buffer change must preserve the read-only snapshot contract and deterministic replay.

## 2026-12-02 — R2 implementation, QA patch, and closeout

- Implemented individual agent cognition in `Game.Simulation.Core` (`CognitionTypes.cs`, `PerceptionSystem.cs`, `UtilityCognitionPolicy.cs`, `AgentState.cs`, `SimulationWorld.cs`, `SimulationRuntime.cs`) while preserving `PlaceholderDecisionPolicy` and `IAgentDecisionPolicy` for R0.2/R1 regression. Compiled `Game.Simulation.Core.dll` references only `netstandard 2.1.0.0`.
- Perception and memory enforce a limited `PerceptionRadius` (`22.0`), bounded capacity (`12`), time-based confidence decay/expiry (`240` ticks), and contradictory-evidence invalidation only when a remembered location is re-observed within perception range. Policies receive only self-state, local observations, and own memory.
- Authoritative tick execution separates snapshot-consistent perception/decision from validation/application. Finite shared food conflict resolves deterministically by `(distance squared ascending, AgentId ascending)` without creating resources or producing negative quantities (slight deterministic low-ID tie-break bias on exact equidistance).
- Upgraded `AgentPlot.cs`, `SimulationViewer.cs`, and `SimulationSceneBuilder.cs` to render food, rest, danger, perception range, and remembered targets (`+Memory`), separate `World Truth` from `Agent Memory`, and expose deterministic intervention controls (`Move Food 1`, `Remove Food 1`, `Replenish`, `Place/Remove Danger`). Rebuilt `R0_Simulation.unity` cleanly; `R0_Bootstrap.unity` remained untouched.
- **R2 QA Patch (Risk-Aware Decision Stability)**: Live QA identified occasional post-flee oscillation back into danger zones. Root causes were (1) a step-function cliff (`Math.Max(..., 1.85 * SafetyWeight)`) at `urgentRange`, (2) insufficient `Flee` exit hysteresis, and (3) risk-blind `Explore` waypoints and movement lookahead. Fixed in `UtilityCognitionPolicy.cs` by making `Flee` utility smooth and continuous (retaining `hasUrgentThreat` strictly for commitment interruption), adding `Flee` exit hysteresis (`fleeThreshold * 0.55`, `FleeCommitmentBonus = 0.22`), and adding memory-only `EvaluateMovementDangerPenalty` + `PickRiskAwareExploreWaypoint` while preserving intentional high-need/high-risk-tolerance risk-taking. Added two regression tests in `CognitionAndDecisionTests.cs`.
- **Final Verified Results (Post-Patch)**: Unity `6000.6.11f1` compiled cleanly (`compilationFailed: false`, 0 console errors, 0 console warnings). All **30/30** EditMode tests passed (`0` failed, `0` skipped, `0` inconclusive), and all **5/5** scoped PlayMode tests (`Game.Simulation.Tests.PlayMode`) passed (`0` failed, `0` skipped, `0` inconclusive).
- Director Live QA approved R2 (including the stability patch) on 2026-12-02. Next milestone: **R3 — Agent Interaction & Resource Circulation**.

### Headless R2 Core performance (Pre-Patch Baseline)

> **Note:** These measurements were collected on the **pre-patch R2 implementation** (prior to the `UtilityCognitionPolicy.cs` risk-aware stability patch) and represent a different workload from R1's placeholder movement policy. The stability patch adds a constant-time 2.5-tick lookahead check per movement candidate and up to 3 candidate checks on new explore waypoint selection; post-patch benchmark rerun was not requested for closeout.

Windows x64 (`26300`), `.NET 10.0.15` Release, single thread, tiered compilation disabled, `Stopwatch` 10 MHz. `SimulationWorld.CreateAutonomous(seed: 42, population: N)`, 2,000 warmup ticks, `Reset()`, and 5,000 timed ticks of `SimulationWorld.Step()`. Snapshot creation and Unity rendering were outside the timed loop.

| Agents | Mean ms/tick | Median ms/tick | P95 ms/tick | Allocated bytes/tick | Gen 0 / 1 / 2 collections |
| ---: | ---: | ---: | ---: | ---: | --- |
| 10 | 0.008548 | 0.008400 | 0.013200 | 2,496 | 0 / 0 / 0 |
| 100 | 0.074552 | 0.067400 | 0.106700 | 23,376 | 9 / 0 / 0 |
| 1,000 | 0.932853 | 0.942700 | 1.437400 | 232,176 | 357 / 357 / 357 |

**Known performance limitations**: `AgentState` carries an inline `AgentDecisionSummary` (top 3 candidate scores), increasing struct size (~232 bytes/agent). At 1,000 agents, the per-tick replacement `AgentState[]` (~232 KB) exceeds .NET's 85 KB Large Object Heap threshold, causing Gen 2 collections. Pooling state buffers or separating cold decision summaries from hot agent state remains a deferred optimization candidate.


## 2026-12-02 — R3 closeout

Director accepted video Live QA. Prior verification reported compile success, Console 0 errors and 0 warnings, EditMode 37/37 and scoped PlayMode 6/6 in R0_Simulation. Closeout did not rerun those tests.

Seed 42, eight agents, 350 ticks: food/fuel harvest 70/39, consumption 39/3, trades completed/refused 15/23, both balance errors zero. Offer 31 was refused by three peers before A1 accepted at tick 347. The scenario uses finite stocks and fixed 1:1 advertised quantities.

Headless benchmark reported on Windows x64, .NET 10.0.15 Release, single thread, seed 42, 500 warmup and 1,000 timed Core Step ticks. Source maxima were scaled by max(1,N/10).

| Agents | Median ms | P95 ms | Bytes/tick | Completed / refused |
| ---: | ---: | ---: | ---: | ---: |
| 10 | 0.0406 | 0.0659 | 3417 | 23 / 205 |
| 100 | 0.6399 | 0.9089 | 31518 | 187 / 5906 |
| 1000 | 8.2518 | 12.4459 | 312383 | 582 / 42943 |

At 1,000 agents, Gen 0/1/2 counts were 90 each. Large state arrays and dense peer evaluation remain limits. Separately, the 5,000-agent viewer video showed backlog at 5x, recovery at 1x, and rapid depletion at unchanged supply. That run was a viewer stress observation.

## 2026-12-02 — R4 closeout

- Director approval was explicitly received. No R4 video or observation notes were supplied for independent review. The execution agent directly observed the renewable scene starting paused with eight agents, the map, ecology controls, and telemetry in Unity. Those observations came from the Editor, separate from any video QA.
- Existing Unity 6000.6.11f1 evidence shows compile success, Console 0 errors and 0 warnings, all 41 EditMode and all 7 scoped PlayMode tests passing, zero failures and skips. R0_Simulation was left open at the verification handoff. Closeout reused the evidence without rerunning tests.

### Controlled renewable resource experiment

Headless Core, seed 42, eight agents, 100 × 100 world, 3,000 ticks per run. Control and shock runs shared the R4 default tuning (three food sites at 24 units and +1 per four eligible ticks, three fuel sites at 16 units and +1 per nine). Food renewal was suspended at all three sites before tick 1,001 and restored before tick 2,001 in the shock run. The R3 finite reference started at 40 units per site. All runs recorded zero food and fuel conservation error at every tick and zero debug injections.

| Run | Ticks | End stock F/W | Renewal F/W | Harvest F/W | Consumption F/W | Trades success/refused | Hunger ≥ 0.8 agent-ticks |
| --- | --- | --- | --- | --- | --- | --- | ---: |
| Both renewable runs | 1–1,000 | 72/48 | 139/43 | 139/43 | 105/5 | 17/48 | 0 |
| Control | 1,001–2,000 | 72/48 | 100/0 | 100/0 | 100/0 | 2/23 | 0 |
| Control | 2,001–3,000 | 72/48 | 103/2 | 103/2 | 100/0 | 0/35 | 0 |
| Shock | 1,001–2,000 | 0/48 | 0/0 | 72/0 | 95/1 | 2/128 | 66 |
| Shock | 2,001–2,500 | 72/48 | 141/8 | 69/8 | 55/4 | 2/88 | 18 |
| Shock | 2,501–3,000 | 72/48 | 59/2 | 59/2 | 48/1 | 1/15 | 0 |
| R3 finite | 1–1,000 | 8/77 | 0/0 | 112/43 | 101/8 | 16/136 | 153 |
| R3 finite | 1,001–2,000 | 0/46 | 0/0 | 8/31 | 19/52 | 1/69 | 5,534 |
| R3 finite | 2,001–3,000 | 0/25 | 0/0 | 0/21 | 0/33 | 0/0 | 8,000 |

F/W is food/fuel. During ticks 1,501–2,000, shock-run agent A1 spent 121 ticks exploring. Following restoration, A1 gathered and ate in each of the final two 500-tick windows. Results characterize a single seed, population, tuning, and horizon. The finite reference starts with different capacities. The paired comparison measures food renewal suspension and restoration. Long-run sustainability, other interventions, multi-seed generalization, and R4 scaling remain unmeasured. R5 Scalability & Performance is proposed.

## 2026-12-02 — R5 closeout

Director confirmed Live QA without issues. Prior verification recorded Unity 6000.6.11f1 compile success, Console zero errors and warnings, 43/43 EditMode and 8/8 scoped PlayMode passes. All 3,852 checks across three seeds, finite and renewable scenarios, shocks and reset matched exactly, with zero food or fuel conservation error. Closeout reused the existing results.

Headless R4 workload on Intel i7-12700H, Windows x64 build 26300, .NET 10.0.15 Release, single thread, workstation GC, tiering disabled, seed 42, 120 warmup and 180 measured ticks per repeat, three repeats. The fixed workload held area and supply constant. The scaled workload grew area and site capacities with population. Entries are medians of repeat statistics. See [the benchmark harness](../tools/SimulationBenchmark/README.md).

| Fixture | Agents | Mean ms/tick | Median ms/tick | P95 ms/tick | Allocated B/tick |
| --- | ---: | ---: | ---: | ---: | ---: |
| Fixed | 100 | 0.507 → 0.298 | 0.536 → 0.282 | 0.691 → 0.394 | 31536 → 312 |
| Fixed | 1,000 | 15.010 → 2.903 | 17.150 → 2.874 | 18.637 → 3.357 | 312393 → 369 |
| Fixed | 5,000 | 112.040 → 16.727 | 98.134 → 16.564 | 224.326 → 18.513 | 1561856 → 1832 |
| Scaled | 100 | 0.566 → 0.300 | 0.550 → 0.283 | 0.703 → 0.409 | 31521 → 297 |
| Scaled | 1,000 | 6.457 → 3.152 | 6.945 → 3.101 | 7.924 → 3.669 | 312420 → 396 |
| Scaled | 5,000 | 32.321 → 13.668 | 33.408 → 13.542 | 36.558 → 15.042 | 1560436 → 412 |

All optimized measured windows had zero collections. Baseline Gen 0/1/2 counts were 0/0/0 at 100, 16/16/16 at 1,000 and 44/44/44 at 5,000 in both fixtures. Benchmark operation counts matched. The instrumented 1,000-agent fixed fixture measured peer queries at 5.382 → 0.428 ms/tick. The separate Unity 5,000-agent CPU probe measured viewer publication at 5.715 → 2.190 ms median and Canvas work at 5.071 → 5.152 ms median. Canvas remains a presentation bottleneck. GPU timing and reliable Unity allocation metrics were unavailable.

## 2026-12-02 — R6 closeout

Automated verification on Unity 6000.6.11f1 recorded successful compilation, 46/46 EditMode passes, and 11/11 scoped R0–R6 PlayMode passes, with no failures or skips. Tests covered coordinate projection, scene startup, stable visual identity, deterministic equivalence with Core under matched tick inputs, reset, inspection, and research interventions. Rebuilding twice retained the scene GUID and a single Build Settings entry. The compiled Core referenced only netstandard.

Editor observation recorded zero Console errors and warnings during R6 Play Mode. The Game view showed the paused seed-42, eight-agent world and supported click inspection of an NPC and food source. Separately, the Director confirmed that physical keyboard and mouse input worked correctly and approved R6. Closeout reused the existing verification results. The 3D scene was verified at its default eight-agent population. R7 — Embodied Player & World Interaction is proposed next.

## 2026-12-02 — R7 closeout

Unity 6000.6.11f1 compiled successfully. Existing automated results were 55/55 EditMode and 12/12 scoped PlayMode passes. The 3,852 no-player reference checkpoints matched SHA-256 FA98FB6687245A711601C4187F15B3FD6F8B67245F900D1C4C18A5D9CBC43BA9. The Editor showed zero Console errors and warnings, progressing ticks, NPC movement, and the player HUD. PlayMode verified progression and eating with the pack open. The Director approved progression. A full physical-input recording was not part of the evidence. Closeout reused existing results.

## 2026-12-02 — R8 closeout

Director Live QA confirmed departure, reentry, save, and restore. Existing Unity 6000.6.11f1 verification recorded successful compilation, Console 0/0, 63/63 EditMode and 13/13 scoped PlayMode passes. The 3,852 no-player checkpoints matched the existing reference SHA-256.

Seed 42, ticks 21–121: traveler 9 retained position (28, 27), hunger 0.5445, fatigue 0.4252, food 1, and fuel 1. NPC cumulative food harvest rose from 26 to 52 and trades from 2 to 12. Return preserved identity and conservation. Four present/absent save cases across seeds 42, -17, and 415 restored tick 32 and matched uninterrupted state through tick 97. PlayMode covered file replacement, backup, invalid load, and detached presentation. The controlled restoration reconstructed world instances. Physical process restart was not run. Closeout reused previous test results.

## 2026-12-03 — R9 closeout

The Director approved progression after the NPC movement correction. Existing Unity 6000.6.11f1 verification recorded successful compilation, Console 0 errors and 0 warnings, 72/72 EditMode and 14/14 scoped PlayMode passes. All 3,852 no-player legacy checkpoints matched SHA-256 FA98FB6687245A711601C4187F15B3FD6F8B67245F900D1C4C18A5D9CBC43BA9. Closeout reused those results.

In the controlled seed-42 comparison, matched tick-1 offers selected NPC 3 with neutral influence and NPC 4 with learned history. Across ticks 0–2, a learned NPC requested and received one food while the neutral control made no request. Tests also recorded voluntary refusal, danger interruption, conservation, preservation through traveler absence, exact continuation for 50 ticks after restore, and neutral import from R8 version 1 into the separate R9 slot.

In matched 1,000-tick R9 runs at 1x, moving NPCs averaged 16.00 world units per simulated second before the correction. Afterward, ordinary movement averaged 2.32–2.47, peer approach 2.95, and flight 3.89. Player movement stayed 6.50. The authoritative speed change intentionally changed R9 timing and outcomes in this seed. Food harvested changed from 139 to 102, fuel from 44 to 68, and completed trades from 18 to 33. Both runs conserved resources. Legacy trace equivalence applies to the earlier no-player scenarios.

## 2026-12-03 — A1 audit and A2 foundation acceptance

The independent A1 audit reviewed baseline `5704c6bf58a2f7c20af253da130bfe7fbb789a44` and found the foundation ready with targeted fixes. A2 confirmed and addressed F01–F06 and the selected verification gaps in F10. The Director explicitly accepted A2 following automated verification and video Live QA. R0–R9 and A1–A2 are complete. V0 — Vertical Slice Design is current.

| Finding | Disposition and evidence |
| --- | --- |
| F01 | Offer lifecycle and active trade refusal deduplication replace the resolution-ID watermark. Reverse-order trade and help, replay after save, and directed relationship evidence passed. |
| F02 | Current camera and movement route input between ticks. Actual Update-path virtual devices exercised same-frame aim/refusal, expiry at execution, and release-plus-departure. |
| F03 | Help commands use the persistent tick queue. Paused queueing, busy and moving actors, invalid, expired and duplicate inputs, and conservation passed. A2 addressed the related NPC action conflict from F08. |
| F04 | Food source recreation restores renewal clocks. Tick-zero replacement preserves explicit stock history and inventory. Mixed resources, per-tick conservation, and save continuation passed. |
| F05 | Current perception selects the nearest 12 by distance squared and stable ID. Private terms are filtered before memory updates. Dense queries, equal distances, range, and third-party visibility passed. |
| F06 | Valid rest uses the shared base recovery every tick. One fuel may be used on completion at the post-recovery threshold of 0.35. Matched recovery, interruption, and accounting passed. |
| F10 | Actual Update-path input and current R9 social and persistence regressions passed. The unchanged legacy trace covers R3/R4 no-player scenarios. |

The connected Unity 6000.6.11f1 Editor verified successful compilation (`compilationFailed: false`), Console 0 errors and 0 warnings, 85/85 EditMode and 16/16 scoped R0–R9 PlayMode passes. Failed, skipped, and inconclusive counts were zero in both suites. Five project assemblies were acyclic and Core referenced only netstandard 2.1. R9_World was left open. The 3,852 legacy checkpoints matched SHA-256 `FA98FB6687245A711601C4187F15B3FD6F8B67245F900D1C4C18A5D9CBC43BA9`. Closeout reused this evidence.

R9 writes v4. Valid v1 and v3 imports, invalid-slot rejection, backup recovery, exact continuation, and traveler absence were covered. V3 history missing under the old codec cannot be reconstructed. Legacy refusal suppression applies only to offers already live at import, and a queued ordinary command takes precedence over a simultaneous legacy help reply. OS restart and forced-termination recovery were untested.

The focused dense perception probe clustered 101 agents. Median cost rose from 0.168 to 7.575 µs/query across five samples of 250,000 queries per build. This measures the query path and supplies no whole-world timing. F07 host suspension and catch-up policy remains deferred. The remaining F08 items cover urgent help from neutral peers, proactive gifts, and social interaction UX. F09 decomposition, large-map grid scaling, and long-run retention also remain deferred.

The video evidence below comes from the Director-supplied review of the approximately 2m14s recording.

- 01:58–02:04 showed the target change from NPC 02 to NPC 06 and a trade refusal. The exact physical input sequence was not established.
- Help QA was partial. A food offer and expiry/out-of-range feedback were visible. Successful final transfer was not observed in the video and remains covered by automated tests.
- 00:19–00:22 showed fatigue falling from 60% to 0% during rest. The video did not establish movement interruption during rest. Automated coverage passed.
- Departure and return were observed. During the first absence the world advanced from tick 52 to 142, trades rose from 0 to 8, directed ties rose from 0 to 16, and the traveler's position, needs, and possessions stayed frozen.
- Hunger/fatigue accumulation, overlapping NPC bodies and obstructed sight, and repeated offer expiry or range failures were observed as design inputs for V0.

## 2026-12-03 — V1.1 regional terrain acceptance

The Director approved V1.1 following automated verification and spatial/video Live QA. V1.2 — Settlement Architecture & Navigation is the current design phase.

**Automated verification.** Unity `6000.6.11f1` reported `compilationFailed: false`, Console 0 errors and 0 warnings, all 88/88 EditMode tests passing, and 20/20 scoped R0–V1.1 PlayMode tests passing. Both suites reported zero failures, skips, or inconclusive results. Focused checks covered coordinate bounds, builder reproducibility, route grades, terrain collision, passage clearance, sightlines, and observer input and grounding. The assembly graph was acyclic, Core referenced only netstandard, and the R0–R9 scene files were preserved. The scene was left open in Edit Mode. Closeout reused the verification evidence. Built-in Terrain and Terrain Physics `1.0.0` were activated with the existing engine and other package pins retained.

**Spatial survey.** The 2,000 × 2,000 m region uses a 1,025 × 1,025 heightmap. The square is 36 × 36 m, the main built envelope is 330 × 350 m, the main living envelope is 700 × 700 m, and the neighbor built envelope is 200 × 200 m. Main roads are 5 m wide.

| Route | Horizontal | Ground-following 3D | P90 / maximum center grade | Maximum crossfall |
| --- | ---: | ---: | ---: | ---: |
| North exit to dungeon entrance | 473.241 m | 475.247 m | 15.0% / 15.7% | 1.3% |
| Trade route between built-area exits | 1,228.223 m | 1,228.353 m | 2.2% / 2.5% | 0.7% |

Terrain elevation ranged from 2.55 to 138.56 m. River surface elevation fell from 15.70 m north to 4.70 m south. The west crossing at (222.05, 700) has a 33 m deck and 5 m clear width. The deck is 2.55 m above water at its center. The maximum measured surface change over a 0.25 m interval on the approaches and seams was 0.03 m.

The north exit ground elevation was 23.22 m and the entrance was 57.70 m, a difference of 34.49 m before rounding. At 1.65 m eye height, terrain collider rays showed all entrance targets occluded at the square, north exit, 105 m, and 95 m. At 85 m the lintel and opening center were clear while the threshold remained hidden. All three targets were clear at 75 m, 60 m, and 28 m. Unity captures show the ridge from the square and the entrance from the final approach.

**Director video QA.** Approval followed the Director's spatial/video review. That approval records acceptance of the regional graybox. Individual video observations are limited to the Director's reported review; the numerical results above come from the Unity survey and automated checks.

**Unverified.** Normal walking across the full bridge, unrestricted off-road traversal, regional performance, and Unity 7 compatibility. Bridge surface and clearance checks are automated geometry evidence.

## Interim checkpoint — V1 and R10 through B2b-1

- V1: living settlement, 50 residents, and VRoid character presentation are implemented. Formal V1 acceptance remains open. Physical stairs and upstairs traveler save/restore remain Director QA.
- R10 A: shared deterministic cognition for all residents. B1: optional local Qwen proposals can bias existing candidate scores; Core retains decision authority. Natural behavioral benefit is not established. B2a: Korean Cognitive Observatory accepted by the Director; F8 export feedback remains open.
- B2b-1: pursuit and navigation recovery are implemented. Seed 42 improved; in seed 73, blocked/waiting ticks rose from 1,477 to 1,520 and the longest stall rose from 19 to 67 ticks. Focused Director Live QA remains pending.
- Existing final artifacts checked: EditMode 118/118, PlayMode 24/24, compilation succeeded, Console 0 errors and 0 warnings. The handoff records 3,852 matching legacy checkpoints. These are project test results, not a claim that the unrelated UniVRM fixture suite passed.
- Adaptive and Assisted research saves write v7 and read v6. Research Baseline stays on v6; ordinary V1 settlement remains on v5.
- Next: focused B2b-1 Director Live QA; then B2b-2 evidence-linked beliefs, deeper reasoning, reflection and conditional planning; B2c controlled A/B/C comparisons. Track F8 export usability and local congestion separately. V2 production, economy, trade and learning remain pending. Neither V1 nor R10 is formally complete.