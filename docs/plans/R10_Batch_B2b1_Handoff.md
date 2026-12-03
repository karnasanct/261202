# R10 Batch B2b-1 · Cognitive Stability & Navigation Recovery

## Causal findings

- **F01.** Seed 42 reproduces the Director's t260–265 trace. At t260, NPC 43's approach score was 0.38434645684514135 versus exploration at 0.3842215188792963. At t261 the direct surface visibility check flipped to false while planar distance decreased from 16.05 m to 15.94 m inside the 22 m range. The approach candidate disappeared and NPC 43 reversed movement. The cycle repeated at t264–265. The score difference was larger than the actual comparator tolerance. A separate Observatory bug made the displayed visible peers unreliable because the trace held the shared perception buffer until the end of the tick. The trace now takes the observer's own snapshot.
- **F02.** In the matched baseline at t58–63, NPC 48 obstructed NPC 42's attempted crossing from surface 176 to 179. A legal sidestep let NPC 42 return to a preceding point on surface 176 without reaching rest site 14. The legacy navigator reset its consecutive failure count on the sidestep and retried the same crossing. Route evidence then had little effect when no better destination was scored. NPCs 4/28/30/40/48 also accumulated repeated blocked and retry ticks. Only the NPC 42 portal and occupant were instrumented individually.

## Implementation

- Adaptive and Assisted retain a previously selected approach using its last observed offer and position for up to 15 ticks. The approach score decays with uncertainty. Visible invalidation, expiry, reaching the last location, urgent needs and danger can end pursuit. Fresh local perception and the existing authoritative resolver still govern trade and refusal.
- Research navigation measures progress toward the current waypoint or through a portal. It distinguishes short crowd waits, failed advances and movement that merely repeats an ineffective route. It samples other points on an open crossing and searches surfaces the resident has learned. An exhausted episode defers that specific destination for an expiring interval, evaluates known alternatives and can defer the goal or choose another exploration waypoint. The same collision and step bounds apply to recovery. The Observatory retains distinct recovery decisions and real movement outcomes.
- New Adaptive and Assisted saves use v7 for pursuit and recovery evidence. The reader accepts existing v6 research saves, and ordinary settlement v5 and research Baseline v6 remain supported. Existing LLM proposal semantics, API, scoring and permissions were retained. F8 usability was deferred.

| Area | Files |
| --- | --- |
| Intention, scores, trace | `Assets/Game/Simulation/Core/CognitiveResearch.cs`, `Assets/Game/Simulation/Core/UtilityCognitionPolicy.cs` |
| Navigation | `Assets/Game/Simulation/Core/Settlement/SettlementNavigation.cs`, `Assets/Game/Simulation/Core/Settlement/SettlementRouteRecovery.cs` and its Unity meta, `Assets/Game/Simulation/Core/Settlement/SettlementMap.cs`, `Assets/Game/Simulation/Core/Settlement/SettlementWorld.cs` |
| Save format | `Assets/Game/Simulation/Core/WorldPersistence.cs`, `Assets/Game/Simulation/Core/Settlement/CognitiveResearchWorld.cs` |
| Observatory and regression | `Assets/Game/Simulation/Unity/ObservatoryText.cs`, `Assets/Game/Simulation/Tests/EditMode/CognitiveResearchTests.cs`, `Assets/Game/Simulation/Tests/PlayMode/CognitiveResearchSceneTests.cs` |

Assembly definitions and their dependency direction were preserved. Simulation Core remains engine-independent.

## Matched results

The Director JSONL `20261203-161038-534-9f391165.jsonl` supplies the natural QA evidence, including the t260–265 cycle. It includes live inference and one applied proposal for NPC 45. The comparison below uses two fresh Adaptive worlds, seed 42, the same settlement bake and 2,983 ticks with observation enabled. The comparison does not replay the Director's live model choices or Traveler inputs.

| Measure | Before | After |
| --- | ---: | ---: |
| NPC 43 Explore ↔ ApproachPeer switches | 2,518 | 12 |
| NPC 43 approach ticks | 1,359 | 86 |
| NPC 43 approach bouts / longest bout | 1,259 / 3 ticks | 6 / 17 ticks |
| NPC 42 blocked + waiting ticks | 975 | 24 |
| NPC 42 successful rest ticks | 0 | 2,296, first at t688 at site 14 |
| NPC 4 / 28 / 30 blocked + waiting | 1,004 / 2,426 / 1,790 | 240 / 213 / 20 |
| NPC 40 / 48 blocked + waiting | 2,230 / 977 | 587 / 65 |
| All residents blocked + waiting | 9,411 | 2,553 |
| Longest consecutive blocked + waiting | 10 | 27, NPC 27 |
| Settlement successful trade commits | 4 | 5 |

NPC 43's remaining approach decisions include pursuit on remembered evidence. The total time approaching decreased because the full simulation diverges after real navigation and action changes. In seed 73 over 1,200 ticks, NPC 43's Explore ↔ ApproachPeer transitions fell from 27 to 0, while settlement blockage plus waiting increased from 1,477 to 1,520 and the longest run rose from 19 to 67 ticks. NPC 4, 43 and 47 also accumulated more blocked/waiting ticks in some matched samples. Recovery improves the seed-42 failure cases, and persistent local congestion and cross-seed regressions remain visible.

## Verification

| Check | Result |
| --- | --- |
| Unity C# compilation | Core, Unity, EditMode and PlayMode assemblies compiled offline using the installed Unity Roslyn and the project's Unity response files. |
| Focused offline verification | 4/4 C# NUnit test methods/cases passed outside the Editor. Controlled fixtures passed temporary obstacle clearance, occupied portal detour at t21, persistent deferral at t22, known rest alternative, no alternate and reopening. Pursuit fixtures passed loss, last observed position, fresh local eligibility, observed invalidation, urgency and expiry. |
| Save and legacy | v6 Adaptive and Assisted migrated. Matched v7 restore continuation was byte-identical at 30/30 ticks. With the observer enabled and disabled, saves stayed byte-identical at 12 matched checkpoints over 600 ticks, capturing 30,000 resident observations. The 3,852-line legacy trace hash matches B2a. Settlement ledger conservation passed both seeds. |
| Host pacing | Headless `SimulationRuntime` advanced 40 ticks in 4.01 seconds with peak backlog 0. This measures Core scheduling and excludes Unity rendering. |
| Connected Unity Editor | EditMode 118/118 and PlayMode 24/24 passed. Compilation succeeded and the Console had 0 errors and 0 warnings. `R10_CognitiveResearch` was open in Edit Mode. |

The first PlayMode run passed 23/24. The Observatory test inherited the machine's Assisted setting while expecting Adaptive. The test now forces Adaptive through a process-local flag for its duration and restores the previous value in teardown. The rerun passed all 24 tests. In the connected Editor, the 50-resident R10 scene advanced 40 ticks in 4.006 seconds with peak backlog 0. The final evidence is in `unity-reconnected-edit.xml`, `unity-retry-play.xml` and `unity-retry-console-after.txt`.

The comparison output, coordinate traces, controlled fixtures, offline test output and Unity startup log are in `Logs/R10-B2b1`.

## Director QA

1. Open `R10_CognitiveResearch` in Adaptive mode with seed 42. Open `F3 → 3` for NPC 43 and expand a pursuit decision that cites the last observed offer. Check that loss of visibility can preserve an approach and that it ends or updates when evidence changes.
2. Use `F3 → 2` for NPC 42. Look for crowd wait, alternate crossing or destination deferral, and then an actual `Rest/14` success. The matched headless run first rested at t688. NPC 27 is the longest remaining consecutive stall in that run.
3. Save during a recovery episode and load the slot. Confirm the world continues from the restored tick and the Observatory starts a new session.
