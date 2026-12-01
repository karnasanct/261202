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
