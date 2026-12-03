# Game Design

[Game Vision v0.1](https://app.notion.com/p/429e0a98b17f810383d9e432255073d5) holds design decisions. The [R0 work order](https://app.notion.com/p/429e0a98b17f81289696e54064d27eb5) approves Unity and C#, URP, an engine-independent simulation core, and continuous 2D space for research. The [R2 work order](https://app.notion.com/p/42ae0a98b17f81d69203eab4fd4f68ea) approves an experimental individual cognition prototype.

## Current Research Baseline (R0–R2)

- **Bootstrap & Playback (R0–R1)**: `R0_Bootstrap` remains intact as a smoke scene. `R0_Simulation` starts paused and supports run, pause, resume, single-step, reset, 1x/2x/5x speeds, configurable population/dimensions/seed, telemetry, and a 6-entry event log.
- **Autonomous Cognition Prototype (R2)**: Each agent owns bounded needs (`Hunger`, `Fatigue`, `PerceivedSafety`), seeded temperament weights (`HungerWeight`, `FatigueWeight`, `SafetyWeight`, `Curiosity`, `RiskTolerance`), bounded decaying memory, and a deterministic utility policy (`Explore`, `SeekFood`, `Eat`, `SeekRest`, `Rest`, `Flee`, `Idle`). The world includes finite food sources, rest locations, and noncombat danger sources.
- **Inspection & Interventions (R2)**: The 2D viewer renders actual world entities alongside the selected agent's perception range and remembered targets (`+Memory`), explicitly separating `World Truth` from `Agent Memory`. Deterministic debug controls support moving/removing/replenishing food and placing/removing danger.
- **Prototype Caveat**: R2 parameters, survival rules, and utility weights are experimental research mechanisms, not final world canon or approved species/personality models.

## SCRAPPED

- Fixed quarter-view as a project premise.
- Automatic carryover of the historical P1 quarter-view demo. See [archived task](archive/FIRST_TASK_legacy.md).

## Deferred

Social interaction, resource circulation/economy, long-term goals, full emotions/values evolution, occlusion/line-of-sight/pathfinding, injury/death, combat, save/load, 3D gameplay, DOTS, and LLM/AI API integration remain deferred.

## R3 research scenario

Agents gather finite food and fuel, consume owned goods, and may voluntarily exchange them based on local knowledge and individual needs. Advertised quantities are fixed at 1:1 for this prototype. Source depletion can cause scarcity. Debug replenishment is logged separately. No currency is used.

## R4 renewable research scenario

The renewable viewer defaults to seed 42 and eight agents in a 100 × 100 world. Three food sites start at 24 units each and renew one unit per four eligible ticks. Three fuel sites start at 16 units each and renew one unit per nine eligible ticks. Population does not scale supply. The viewer can switch to the R3 finite reference, cycle sites, suspend or restore renewal and access, and deplete stock. It reports stock, capacity, natural and debug flows, recent tick-window activity, unmet hunger, and mean fatigue. Reset restores initial stocks and intervention state. Agents retain local perception, independent decisions, risk-aware behavior, and voluntary barter.

## R7 everyday-life prototype

The traveler starts with one food and one fuel. Gathering, eating, and resting take ten ticks. Food and fuel exchange at 1:1 by mutual consent. The world continues at 1x while the pack is open. Player risk response is manual. R6 remains the separate research scene.

## R8 traveler lifecycle

Normal departure requires a stopped traveler with no active or queued action. Departure withdraws active offers and freezes the traveler outside local perception and physical interaction. NPC memories follow normal expiry and observation. Return restores the same identity, position, needs, and inventory. The research save slot and observation view are prototype controls.

## R9 social research prototype

Individual NPCs learn from personally experienced exchanges and assistance. Two participants may interpret the same outcome differently. Ordinary refusal does not reduce trust. Relationships influence partner choice and help decisions. Food assistance requires local range, voluntary consent, stock, and capacity. NPC needs and danger can interrupt cooperation. Normal gameplay exposes communicated terms and outcomes. Directed scores are visible in the absent-traveler research view.

## V1.1 approved regional spatial design

V1 presentation uses meters with X east, Z north, and Y up. The region covers X/Z 0–2,000. The main square is centered at (500, 700), with X482–518 and Z682–718. The main built envelope is X335–665, Z525–875 (330 × 350 m). The living envelope is X150–850, Z350–1050 (700 × 700 m). The neighbor is centered at (1750, 1000), with built bounds X1650–1850 and Z900–1100 (200 × 200 m). Main roads are 5 m wide.

The north road climbs toward the dungeon entrance at (650, 1320), which the intervening terrain hides from village eye-level views. The east road connects the settlements. The west road crosses the south-flowing river. The first-person observer and its waypoint controls are research tools. The entrance is a closed graybox marker and the settlement envelopes reserve space for V1.2 design. See the [approved work order](https://app.notion.com/p/42be0a98b17f81ca8d14d175d4cb05f3).
