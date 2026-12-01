# Architecture

Core owns the clock, seeded world, independent agent state, immutable snapshots, decision policy, and tick backlog. The Unity viewer consumes snapshots and translates UI input and elapsed time into runtime commands.

| Assembly | Project references | Role |
| --- | --- | --- |
| `Game.Simulation.Core` | None | Simulation and scheduling. `noEngineReferences: true`. Compiled dependency is only `netstandard`. |
| `Game.Simulation.Unity` | Core | Bootstrap indicator, viewer, and agent plot. |
| `Game.Simulation.Editor` | Unity | Scene and asset builders. Editor only. |
| `Game.Simulation.Tests.EditMode` | Core | Core contracts and deterministic scheduler tests. |
| `Game.Simulation.Tests.PlayMode` | Unity, Core | Bootstrap and viewer scene tests. |

The compiled project graph is acyclic. The viewer uses uGUI and TMP, and the scene uses `InputSystemUIInputModule`. `SimulationViewer` runs at execution order `-50` to process elapsed time before UI events. It accrues elapsed time at the active speed before a pause or speed change. Each frame processes up to eight ticks and retains whole and fractional backlog.

Use **Game > Simulation > Rebuild R0 Bootstrap Scene** or **Rebuild R0 Simulation Scene**. Both scenes are registered in Build Settings. Rebuilding the research scene retains its GUID and a single enabled entry.
