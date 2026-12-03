# Architecture

Core owns the clock, seeded world, independent agent state, immutable snapshots, perception and bounded memory, replaceable decision policies (`IAgentDecisionPolicy` for R0.2/R1 regression and `ICognitionPolicy` / `UtilityCognitionPolicy` for R2), authoritative conflict resolution, tick-stamped interventions, and tick backlog. The Unity viewer consumes immutable snapshots and translates UI input and elapsed time into runtime commands.

| Assembly | Project references | Role |
| --- | --- | --- |
| `Game.Simulation.Core` | None | Simulation, cognition, and scheduling. `noEngineReferences: true`. Compiled dependency is only `netstandard 2.1.0.0`. |
| `Game.Simulation.Unity` | Core | Bootstrap indicator, viewer, cognition inspector, intervention controls, and 2D agent/world plot. |
| `Game.Simulation.Editor` | Unity, Core | Scene and asset builders. Editor only. |
| `Game.Simulation.Tests.EditMode` | Core, Unity, Editor | Core contracts, deterministic scheduler, and Editor integration tests. |
| `Game.Simulation.Tests.PlayMode` | Unity, Core | Bootstrap, viewer, and R2 cognition/intervention scene tests. |

## R2 Cognition & Tick Pipeline

The compiled project graph is strictly acyclic. In autonomous cognition mode (`SimulationWorld.CreateAutonomous`), each logical tick runs in three snapshot-consistent phases:

1. **Perception & Memory (`PerceptionSystem`, `AgentMemory`)**: Every agent observes the same tick-start world state within its limited `PerceptionRadius` (`22.0`). Beliefs decay and expire over time (`DefaultMaxAgeTicks = 240`, bounded capacity `12`). Contradictory evidence invalidates stale beliefs only when the remembered location is re-observed within perception range; changes outside perception range remain stale.
2. **Pure Decision (`ICognitionPolicy` / `UtilityCognitionPolicy`)**: Policies receive only self-state, current local observations, and the agent's own memory—never global world arrays. Candidates (`Flee`, `Eat`, `SeekFood`, `Rest`, `SeekRest`, `Explore`, `Idle`) are scored continuously by needs, individual weights, remembered confidence, and risk-aware movement lookahead, with commitment hysteresis (including smooth `Flee` exit hysteresis), urgent threat interruption, and deterministic tie-breaking.
3. **Authoritative Application (`SimulationWorld`)**: Movement is clamped to authoritative speed and world bounds (no teleportation). Finite shared food consumption is resolved deterministically by `(distance squared ascending, AgentId ascending)`, never creating resources or going negative.

## Settlement and R10 boundaries

- V1 settlement builders bake local collider geometry to a project-owned triangle graph. Engine-independent Core owns committed XYZ/surface poses, personal route knowledge, spacing, access checks, resource accounting, and tick application. Unity handles input, presentation, and the authoring bake.
- R10 Adaptive and Assisted use bounded last-observed pursuit evidence and route-recovery state. Recovery evaluates learned surfaces, tries alternative crossing points and can defer a blocked destination. Trade still passes authoritative checks. V1 settlement saves remain v5, research Baseline uses v6, and Adaptive/Assisted write v7 while reading v6.
- The Unity-only Assisted scheduler uses local asynchronous Qwen calls. Validated proposals can apply a temporary candidate score preference. Core retains the decision and world authority. Research recording receives actual evidence and outcomes and writes bounded JSONL asynchronously outside project assets. Sessions and F8 exports are local.

## Viewer & Scene Builders

The viewer uses uGUI and TMP, and the scene uses `InputSystemUIInputModule`. `SimulationViewer` runs at execution order `-50` to process elapsed time before UI events, accruing elapsed time at the active speed before a pause or speed change and processing up to eight ticks per frame while retaining backlog. The viewer separates `World Truth` from `Agent Memory` and renders food, rest, danger, perception radius, and remembered target overlays in `AgentPlot`.

Use **Game > Simulation > Rebuild R0 Bootstrap Scene** or **Rebuild R0 Simulation Scene**. Both scenes are registered in Build Settings. Rebuilding the research scene retains its GUID and a single enabled entry.

## R3 resource circulation

The pure Core owns source stocks, individual inventories, local observations, voluntary atomic barter and the conservation ledger. Unity displays snapshots and submits explicit source interventions. The R3 world uses finite sources, while the earlier reference scenarios remain available.

## R4 renewal and interventions

Core owns per-site renewal clocks. Eligible, accessible sites with room earn one unit per configured interval. Full, suspended, and disabled sites accrue no renewal credit. Depletion leaves a recoverable site, while removal drops the site and its clock for the current run. Disabled sites are unavailable to harvest and absent from local observations. Agents update memories through the existing perception rules. The ledger accounts for natural inflow, debug injections and removals, and consumption. Harvest and barter transfer existing units. Unity renders snapshots and submits interventions through the adapter. The Core dependency remains netstandard only, and the project assembly graph is acyclic.

## R5 performance boundary

The Core swaps two privately owned agent buffers and copies agent state when publishing immutable snapshots. Packed spatial cells preserve traversal order and candidate semantics. The viewer publishes positions for all agents and copies beliefs for the inspected agent. The public viewer snapshot still exposes every agent's captured memory. Tick rate, queued backlog, and deterministic conflict handling remain unchanged.

## R6 3D research presentation

R6_World starts paused at seed 42 with eight agents in a renewable scenario. SimulationWorld and SimulationRuntime own logical ticks, decisions, memories, stocks, and conservation. R6World projects Core XY onto Unity XZ at 0.6 scene units per Core unit and interpolates stable-ID visual instances. The grounded first-person observer reads snapshots and submits the existing local research interventions. The Unity adapter references Core and the existing Input System. Core still references only netstandard. R6SceneBuilder regenerates the separate scene with a stable GUID and single enabled Build Settings entry. The bootstrap and 2D research scenes remain available.

## R7 embodied player

R7 adds one human controller alongside eight autonomous NPCs. Core maps tick input to intents and shares movement bounds, resource contention, inventory consumption, rest, and atomic voluntary barter. Unity displays own state and local offers. R6 retains the separate research observer.

## R8 persistence and session boundary

R8Host advances SimulationRuntime independently of the traveler and presentation. Core owns completed-tick state and the versioned binary codec. The Unity host publishes one local slot using a flushed temporary file and retains a previous valid slot on replacement. Restore validates a new world before swapping. Detached traveler goods still count in the ledger. No wall-clock catch-up occurs while the host is closed.

## R9 social cognition and locomotion

R9 opts into sparse directed relationship records and local help offers. Personal interaction evidence is bounded to six entries per relationship. Summary scores saturate and do not decay with time. R9 v4 persists pending offers, cooldowns, the queued player command, and deduplication for live trade refusals. Valid R8 v1 saves import with neutral relationships. Valid R9 v3 saves preserve existing relationship evidence and apply legacy refusal suppression only to offers already live on import. Missing historical v3 events cannot be reconstructed. A queued ordinary player command takes precedence if a legacy help reply was also queued. Loading leaves the source slot intact. The research view exposes directed state while the traveler is absent.

The Core applies R9 walking pace to NPC intent, risk lookahead, and authoritative movement limits. Individual curiosity scales pace, and exploration, peer approach, and flight use distinct multipliers. The host stays at 10 ticks per simulated second at 1x. Unity retains its 0.6 scene-unit projection and interpolation. Earlier scenarios retain their movement rules.

## A2 authoritative boundaries

The Unity host, world presentation, and player input run at execution orders -70, -50, and -40 respectively. The player samples current camera and movement before routing interactions each frame. Core validates queued commands at the tick boundary. The first command in the slot wins unless replaced by Cancel. Barter resolves before help, and help resolves in sender ID order beginning on a tick after publication. Completed offers close on resolution. Repeatable trade refusal identity lives with the active offer.

Current traveler scenarios select up to 12 observable peers by squared distance and stable ID. Private player trade terms are filtered before memory updates. Legacy no-player trace fixtures retain historical traversal. Recreated food sources register new renewal clocks. Replacing stock after an explicit intervention accounts for the actual change. Player rest applies the shared base recovery each valid tick and can consume one fuel on completion if fatigue after base recovery is at least 0.35.

## V1.1 regional presentation

`V1_1_Region.unity` is a separate regional research scene. `V11Layout` defines deterministic meter-space anchors and surfaces. `V11SceneBuilder` regenerates the terrain, road surfaces, collision-backed crossing, entrance marker, and first-person research observer. `V11Captures` and `V11Survey` produce the orthographic and eye-level views and measured evidence. Unity Terrain, physics, rendering, and observer input stay on the presentation side. Core remains engine-independent, historical R0–R9 scenes retain their coordinate mappings, and the project assembly graph is acyclic. EditMode tests reference the Editor assembly to verify builder reproducibility.

The project enables the built-in `com.unity.modules.terrain` and `com.unity.modules.terrainphysics` packages at `1.0.0` under Unity `6000.6.11f1`. The existing engine and package versions are retained. Unity 7 compatibility remains unverified.
