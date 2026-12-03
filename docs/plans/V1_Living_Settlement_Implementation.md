# V1.2d + V1.3 implementation notes

Open `Assets/Game/Simulation/Scenes/V1_LivingSettlement.unity`. The scene is composed from the saved V1.2c settlement. In Unity, use **Game > Simulation > Settlement > Bake Walkable Settlement** from saved scenes, then **Open Living Settlement**. Composition creates a separate scene and keeps its reference to the baked data on repeated runs. The settlement build uses the installed Unity NavMesh module. There are no added packages, architecture meshes, or changes to the approved placement.

## Spatial authority and knowledge

Unity bakes existing static collision geometry to triangles in meters and exports the triangle mesh plus site and spawn anchors. The local bounds are X175–605 and Z582.5–829.5. The bake includes the village, bridge, connected bank approaches, 18 homes and the shared facilities. The acceptance probe validates that these anchors, the A02/B05 upper floors, the Lodging upper rest anchor, and the bridge and west bank belong to the square's connected component. It ignores roofs or other islands when selecting spawns and anchors.

Core owns the XYZ pose and walkable surface ID at 10 Hz. It traces short moves across open shared edges, including matching segments across tiled seams. A closed edge immediately blocks traversal. Unity projects and interpolates committed poses. Actors use a 0.49 m planar spacing below 1.4 m vertical separation, rotated tick priority and two bounded side-step attempts. After three consecutive blocked steps an NPC waits four to eight ticks and tries another known connection when available. The player and NPC trade, help and resource paths check the same spatial authority. NPC sight uses a conservative direct walkable-surface trace, so it can omit views across uneven or nonwalkable open space. The player additionally aims through the existing scene colliders. There is no sound propagation.

NPCs know their starting surface, nearby connection edges, and a local route to their assigned home rest anchor if one is available within the home search radius. They learn newly encountered connections as they move. Each agent retains up to 128 surfaces and has separate resource/peer memories. Exploration routes select learned connections and prioritize unvisited local frontiers. NPCs can queue at narrow entrances and occasional local starvation remains possible. The absent traveler research HUD shows an individual surface, known count, current intent/target and needs. It provides inspection of the running world.

## Population, resources, and physiology

Seed 42 creates 50 stable residents across 18 houses and traveler 51. Residents have individual needs, weights, packs, memories and relationships. The first 14 homes have three residents each and the remaining four have two. One resident per home begins outside, and four residents begin near public stock anchors to exercise existing utility decisions. Two homes have upstairs spots. Assignments and stock are test setup. Both wells are reserved. The other settlement and dungeon are outside the active navigation area.

| Anchor | XYZ, meters | Stock or access |
| --- | --- | --- |
| Store1, Food 1 | (542.78, 18.44, 622.78) | 24 portions |
| Store2, Food 2 | (567.78, 18.52, 622.78) | 24 portions |
| Workshop1, Fuel 1 | (547.22, 18.32, 652.22) | 16 units |
| Workshop2, Fuel 2 | (570.22, 18.36, 652.22) | 16 units |
| Hall, Rest 100 | (540.74, 18.84, 730.22) | Public within 2.5 m |
| Lodging upper floor, Rest 101 | (537.78, 21.44, 677.78) | Public within 2.5 m |

The resource ledger accounts for starting stocks and packs. Food renews one portion per 30 eligible simulated minutes and fuel one unit per 60. Private home rest is available to assigned residents within 2 m. Fuel stays available for exchange; regional rest uses no fuel.

At real-time 1x, hunger rises by 0.8 per six simulated hours and a food portion recovers 0.24. Awake fatigue rises by 0.75 per 14 hours at idle, scaled by 1.07 for ordinary activity and 1.25 on successful gathering ticks. Rest recovers 0.12/hour at fatigue at least 0.50 and 0.09/hour below that. Continuous rest takes about seven hours to go from 0.75 to 0.06. Player rest continues until fatigue reaches 0.04, movement or cancellation, or loss of access. Seeded NPC hunger/fatigue ranges are 0.18–0.84 and 0.12–0.81. The traveler starts at 0.45 and 0.40. Player walking is about 1.4 m/s on flat ground, NPCs vary with curiosity, and fleeing can reach 2.05 m/s. These are provisional rates.

## Slot and verification boundaries

Regional save v5 uses a separate `V1Settlement/world.slot` and validates the baked data's SHA-256 before applying state. It persists XYZ/surface, personal known and visited surfaces, blocked connections, local movement retry state, pending commands, inventories, resource clocks and ledger, and existing social state. Short routes are recomputed from captured state. The standard backup mechanism applies. R8/R9 slots remain readable in their respective scenes. Regional saves require matching geometry and have no legacy world conversion.

The Unity bake depends on the pinned engine and actual collider assets. Cross-platform bitwise determinism, full-region gameplay and performance, OS restart/crash recovery, and the physical keyboard/mouse Director playtest are outside the available verification.

## Verification record

Pinned Unity 6000.6.11f1 passed 97/97 EditMode and 21/21 scoped PlayMode, with zero failures, skips or inconclusive tests. Unity's Console recorded zero errors and warnings. The Core binary references only netstandard 2.1. The legacy 3,852-checkpoint trace matched SHA-256 FA98FB6687245A711601C4187F15B3FD6F8B67245F900D1C4C18A5D9CBC43BA9. The regional tests cover the actual exported bridge and multistory routes, wall and stacked-floor isolation, blocked edges, distinct identities/home knowledge, hour-scale physiology, virtual input at 1x, departure/return, and regional slot continuation with residents upstairs.

Core benchmark on an Intel i7-12700H, Windows, .NET 10.0.15 Release, tiering disabled, seed 42, 300 warmup ticks and 51 present participants. Path requests count searches of the known network. Blocked first attempts include mesh and occupancy rejection. A recovery is a same-tick successful alternative.

| Measured duration | Median / P95 Core tick | Allocated bytes/tick | Path requests | Blocked / recovered | Food / fuel gathered, trades |
| --- | --- | ---: | ---: | ---: | --- |
| 5 simulated minutes, 3,000 ticks | 0.2943 / 0.4586 ms | 57,205.7 | 45,184 | 16,557 / 10,641 | 2 / 0, 2 |
| 2 simulated hours, 72,000 ticks | 0.3127 / 0.4903 ms | 99,322.8 | 1,295,846 | 764,616 / 528,091 | 14 / 0, 6 |

The warmup gathered 16 food and 12 fuel, consumed 31 food and completed two trades. Both measured runs balanced food and fuel. The repeated blocked attempts justify Director QA in occupied doorways and stairs even though measured Core CPU cost stayed under the tick budget. Research mileage and activity rates are provisional.

## Changed paths

- `Assets/Game/Simulation/Core/Settlement/` contains `SettlementMap.cs`, `SettlementNavigation.cs`, `SettlementScenario.cs`, `SettlementWorld.cs`, `SettlementPhysiology.cs`, and `SettlementPersistence.cs`.
- Shared Core hooks are in `PerceptionSystem.cs`, `PlayerParticipation.cs`, `SimulationWorld.cs`, `SocialHelp.cs`, `TravelerLifecycle.cs`, and `WorldPersistence.cs`.
- Unity adapters are `Assets/Game/Simulation/Unity/R6World.cs`, `R7Player.cs`, and `R8Host.cs`.
- Editor setup is in `Assets/Game/Simulation/Editor/Settlement/LivingSettlementBuilder.cs`, `Assets/Game/Simulation/Editor/R6SceneBuilder.cs`, and `Assets/Game/Simulation/Editor/Game.Simulation.Editor.asmdef`.
- Scene and topology are `Assets/Game/Simulation/Scenes/V1_LivingSettlement.unity` and `Assets/Game/Simulation/Scenes/V1_LivingSettlementNavigation.bytes`, registered in `ProjectSettings/EditorBuildSettings.asset`.
- Tests are `Assets/Game/Simulation/Tests/EditMode/LivingSettlementTests.cs`, `SettlementNavigationTests.cs`, and `Assets/Game/Simulation/Tests/PlayMode/LivingSettlementSceneTests.cs`.
- Headless workload uses `tools/SimulationBenchmark/Program.cs` and `tools/SimulationBenchmark/SimulationBenchmark.csproj`.

A separate ten-second Unity Editor sample at 1x advanced 101 ticks with zero peak backlog. Across 1,139 frame samples, median was 8.338 ms and P95 was 11.497 ms. Food and fuel balanced. These are Editor wall-frame observations. Visual records and test XML are under the local ignored Logs/V1-Living directory.

GitHub main and the local tracking reference were both at V1.1 closeout 9beb061a57118b740c676d0361e3638a8badee78 during preflight. This integration was built from the saved local V1.2c settlement. The original settlement remains in the local worktree.

## V1 QA patch: locomotion and NPC readability

Settlement traveler defaults are 2.5 m/s on WASD and 4.5 m/s while either Shift key is held. In the settlement Traveler's R7Player component, configure Settlement Walk Metres Per Second and Settlement Run Metres Per Second. The 10 Hz Core consumes normalized XZ displacement and applies the existing physical checks in walking-sized segments. Settlement NPC speed and legacy scene input retain their existing values. The v5 format still stores pending movement as displacement.

F2 toggles an optional research readout for the visible, currently aimed-at nearby NPC. It shows the committed action and labels a locomotion action stationary when the published pose did not advance. The usual sight, range, and wall checks apply.

Humanoid presentation requires a licensed, rigged low-poly human FBX with a valid Unity Humanoid Avatar, URP-compatible materials, meter scale with the origin at the feet, and +Z facing. Import shared in-place idle, walk, and run clips first. Task clips can be added for gathering, eating, resting, trade, and help when their interaction phases are available. Keep root motion disabled and keep the character prefab free of movement controllers and gameplay colliders. The locally installed assets are environment meshes, so NPCs still use the capsule placeholders.

## V1.4 — Resident embodiment and experience modes

### Director-authored models

`Assets/Game/Characters/Models/world_male_test.vrm` and `world_female_test.vrm` are original Director-authored VRoid models (embedded credit: karnasanct). Use the local author-approved project copies. Both are VRM 1.0 and carry author-only avatar permission, required credit, and redistribution disabled in their embedded metadata. The embedded commercial field reads personal non-profit, and modification is prohibited. The original files and metadata are preserved. Confirm the Director's separate permission and any constituent material terms before distributing a repository or a build. The integration uses the Director-installed embedded UniGLTF and VRM 1.0 packages, both version 0.131.4.

Bind in Unity using **Game > Simulation > Settlement > Bind Resident Characters** from the saved integrated scene. The project-owned male and female presentation prefabs and shared controller are under `Assets/Game/Simulation/Scenes/V1_ResidentPresentation`. Model assignment is stable odd/even resident ID and does not encode a gameplay attribute. Humanoid presentation retains the existing pick proxy and simulation spacing. Root motion, VRM runtime behaviours, and secondary hair/spring control are disabled on the presentation instances. URP-native materials are kept when available. The motion adapter chooses locomotion and facing from committed pose deltas. Gather only cues from an unambiguous food-stock gain at a committed gather tick. Moving interrupts the cue. No clip writes gameplay state.

| Motion | Source under Kevin Iglesias / Human Animations / Animations / Male | V1.4 use |
| --- | --- | --- |
| Idle | Idles/HumanM@Idle01.fbx | Stationary fallback |
| Walk | Movement/Walk/HumanM@Walk01_Forward.fbx | In-place at realized movement speed |
| Run | Movement/Run/HumanM@Run01_Forward.fbx | In-place above 1.8 m/s of realized movement |
| Gather | Work/Gathering/HumanM@Gathering01.fbx | Short cue on confirmed local food gain, skipped when attribution is ambiguous |

Animation backlog. AN-01, the Motifect `lie_down_on_bed.fbx` is a transition and no sustained sleep loop with a compatible bed anchor is bound. AN-02, exchange/give/receive remains neutral. The installed handshake and conversation clips do not match the committed transaction phase. AN-03, a door-opening clip exists, with door closing and door phases deferred. AN-04 to AN-06, wood chopping, sawing and cooking have no mapped gameplay phases. AN-07 and AN-08, book grip poses and whiteboard writing are insufficient for an authored reading or writing sequence in this setting. AN-09, the longbow examine idle exists with detailed object examination deferred. Fork eating and chair sitting were inspected as candidate Motifect clips. They depend on props/anchors that the current scenario does not supply, so eating and rest use a neutral pose. No sensory modality or new simulation action was added.

### Experience controls

Traveler is the default. F3 switches to or from NPC Experience, selecting the aimed-at resident if available or the lowest available resident ID otherwise. Page Up and Page Down cycle by stable ID. NPC Experience clears held traveler movement and routes camera only. The traveler stays present at the same committed position, or stays absent if already logged out. Leaving NPC Experience restores the normal Traveler view or the existing absent-traveler view. Normal logout and return remain L/K in Traveler mode. A world rebind resets the selection. Gameplay, save/load and lifecycle hotkeys are isolated while viewing an NPC. F2 remains a separate Traveler research aid.

The eye camera is a steady 1.55 m approximation based on interpolated committed placement and realized heading. The selected resident's skin is suppressed only for that camera render because the imported skin includes the face. Other cameras retain the resident. The overlay shows implemented needs/action and the subset of Core beliefs recorded this tick. The visual camera can see things the simulation has not recorded.

### Repository requirements

The original VRMs and metadata are untracked at the V1.1 Git baseline, approximately 28.9 MiB together. Both embedded packages are untracked with roughly 9.5 MiB total. The third-party animation tree is untracked and approximately 384.6 MiB including archives. Keep source files plus their Unity metadata available for a reproducible local import. Generated prefab GUID references require the exact imported source files and metadata. Separate permission review is needed before inclusion, particularly the VRM redistribution fields and Kevin Iglesias Asset Store source redistribution. Motifect's local README permits project use and prohibits distributing/reselling raw files as a standalone product. No archive or blanket ThirdParty inclusion is proposed. Preserve UniVRM's MIT notices when distributing the dependency.

### V1.4 verification

Unity 6000.6.11f1 with URP produced 50 visible animated VRoid residents, 25 of each source. The project EditMode assembly passed 97/97. The combined Editor test run registered 273 cases with 262 passed and 11 failed. The failures were embedded UniVRM upstream tests that expected repository fixture models under Tests/Models (Alicia and migration samples), which are absent in these installed packages. The project PlayMode assembly passed 23/23. After the HUD visibility change the focused living-settlement suite passed 3/3. The connected Editor compiled and reported 0 errors / 0 warnings after returning from tests and capture.

The final 50-resident sample advanced 100 ticks in approximately ten seconds at 1x with zero peak backlog. Its 936 Editor frame samples measured 10.236 ms median and 13.278 ms P95. A separate 300-tick Core replay in that Editor measured 1.242 ms median and 1.532 ms P95. The former capsule sample measured 8.34 / 11.50 ms, with different measurement windows and scene load. This is an Editor comparison, independent of any player-build GPU profiling.

Tests exercised actual virtual-device routing, camera target cycling, isolation of held player keys, returning while the traveler is present or absent, and byte-identical v5 continuation versus an input-free control while observing. No Core or save schema changes in V1.4, so the previous legacy trace was not repeated. Physical stairs and upstairs traveler save/restore remain Director QA.
