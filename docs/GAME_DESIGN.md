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
