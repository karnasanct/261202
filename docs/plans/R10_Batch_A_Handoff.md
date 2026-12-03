# R10 Batch A handoff

R10.1–R10.3 exercise the existing 10 Hz simulation with opt-in causal recording and deterministic, agent-local learning. The V1 formal closeout remains pending. Baseline head is `9beb061a57118b740c676d0361e3638a8badee78`. The [approved work order](https://app.notion.com/p/42be0a98b17f8171a6cbffc8d6b2a093) defines the research scope.

## Baseline and implementation

`PerceptionSystem` builds bounded, tick-start local observations with spatial visibility and hidden addressed-offer filtering. `AgentMemory` retains up to 16 entity observations with freshness, confidence, and contradiction handling within local visibility. `UtilityCognitionPolicy` scores candidates from needs, stable weights, skills, inventory, remembered targets, risk, directed social preferences, and existing action commitment. Each action category promotes its best eligible target into arbitration. That step retains the top three in the ordinary decision summary. Within target categories ties use stable IDs. Final arbitration keeps the existing score and action/ID tiebreak rules. `SocialHelp` can interrupt an idle/exploration/peer approach intent after utility selection. `SimulationWorld` resolves claims, consumption, trades and help, commits motion, and publishes state. The old decision summary omits the full evaluated set, differences between proposed and executed actions, outcome expectations, and explicit learned reliability from personal outcomes.

| Path | Batch A change |
| --- | --- |
| `Assets/Game/Simulation/Core/CognitiveResearch.cs` | Bounded causal records, persistent goals, typed resource and route reliability, local one-step expectations and actor feedback |
| `Assets/Game/Simulation/Core/Settlement/CognitiveResearchWorld.cs` | Opt-in modes, actor event linkage, read-only history retrieval and research save section |
| `Assets/Game/Simulation/Core/UtilityCognitionPolicy.cs` | Actual per-target evaluations, action arbitration, trade rejections and bounded goal/reliability adjustments |
| `Assets/Game/Simulation/Core/SimulationWorld.cs` | Hooks at perception, authoritative claims, consumption, rest, barter and final publication |
| `Assets/Game/Simulation/Core/SocialHelp.cs` | Actual partner choices and results, plus recent directed refusal evidence in Adaptive mode |
| `Assets/Game/Simulation/Core/Settlement/SettlementWorld.cs` | Captures the selected actor’s actual movement progress, retry waiting and failure to progress |
| `Assets/Game/Simulation/Core/WorldPersistence.cs` | Opt-in v6 slot format and validation. The original v5 entry points are retained. |
| `Assets/Game/Simulation/Unity/R8Host.cs`, `Assets/Game/Simulation/Unity/R7Player.cs` | Research configuration, slot isolation and Inspector binding inside NPC Experience |
| `Assets/Game/Simulation/Unity/CognitiveResearchInspector.cs` | Selected-resident Decision, Evidence and History views with on-demand text export |
| `Assets/Game/Simulation/Editor/Settlement/CognitiveResearchSceneBuilder.cs`, `Assets/Game/Simulation/Scenes/R10_CognitiveResearch.unity` | Reproducible scene composition from the saved V1 settlement, opt-in Adaptive by default |
| `Assets/Game/Simulation/Tests/EditMode/CognitiveResearchTests.cs`, `Assets/Game/Simulation/Tests/PlayMode/CognitiveResearchSceneTests.cs` | Baseline parity, slot continuity, bounded history, read-only inspection, resident selection and 1x lifecycle |
| `tools/SimulationBenchmark/R10Experiments.cs`, `tools/SimulationBenchmark/Program.cs`, `tools/SimulationBenchmark/SimulationBenchmark.csproj` | Controlled A/B experiment and real 50-resident workload entry point |

The Unity-authored additions include their `.meta` files. No assembly definition changed during R10. Project references remain acyclic and the compiled Core references `netstandard` only. The copied scene shares the existing V1 dependencies and stays out of the player build scene list.

### Defaults and interpretation

- **Off** uses the original policy and stays on v5 in the V1 settlement. **Baseline (A)** records the original policy. A forecast and a persistent goal are explicitly marked unavailable in A. **Adaptive (B)** equips every NPC with the same goal and learning mechanisms. The traveler remains player-controlled.
- A dated goal can persist across seeking, gathering, and using a resource. While applicable, it adds `0.12` (`0.05` for exploration) for up to 80 ticks. Existing commitment and need-based utility remain in arbitration. An urgent threat or a competing critical need (`0.88`) suppresses the extra bonus as applicable. Strong counterevidence can clear the target’s active goal.
- The supply proposition estimates reliability of obtaining the locally expected yield at a known source. It begins at `0.75` and moves `0.32` of the gap toward observed fulfillment. The adjustment is `1.05 × (reliability − 0.75)`. A failed harvest does not establish that a source is objectively depleted. Observed quantity and learned reliability remain separate.
- Route reliability records personally experienced stalls on a known destination. It moves `0.55` of the gap toward zero on eligible evidence. The destination penalty applies for 30 ticks. The same destination can contribute new stall evidence at most once per 10 ticks. Local geometry, collision and stock authority remain in the existing resolvers.
- Help choice reuses directed social episodes. Each recent decline contributes `−0.045` when considering that peer, stopping at a newer cooperative episode or 600 ticks. The actor’s preferences can change without mutating stable needs weights. Help request and resolution use the same existing help ID.
- Observation provenance uses resident ID, entity kind, entity ID and observation tick. A decision and immediate action result share `resident@tick`. B records forecast, executed action, outcome, and available before/after evidence. Candidate records contain actual evaluated target scores and arbitration scores. Only explicitly checked gates are labeled as rejections. The trace does not attribute an unobserved cause to a failure. Body feedback uses committed hunger and fatigue. Expected harvest is a local short-horizon forecast. Travel normally predicts progress, and provides no forecast for route length or eventual resource acquisition.
- Research bounds per resident are 12 learned propositions, 16 recorded decision frames, 120 evaluated rows per frame, 8 recorded social events per frame, 16 existing memory entries and 12 visible peers. Learned propositions expire after 2,400 ticks. Events and changes are sampled along with a sparse heartbeat. Old trace frames can be evicted. The latest decision after load starts fresh trace history from the restored causal state. Research saves use `R10Adaptive/world.slot` or `R10Baseline/world.slot`. V5 remains available through `V1Settlement/world.slot`.

## Controlled experiments

The same interventions were replayed under seeds `42`, `-17`, `415` using existing actions, arbitration and authoritative resolution. Small fixtures deliberately control initial positions, needs and accessible opportunities. The 50-resident case uses the real baked V1 map.

| Fixture | A, original policy | B, adaptive policy |
| --- | --- | --- |
| Food source 1 visible but contested twice. Source 2 becomes observable at tick 3. | Three failed claims on source 1. | Two failures. At tick 3 resident 11 chose source 2 and obtained one food. Erasing the one relevant learned belief restored the failed source 1 choice. Adding irrelevant fuel evidence left the choice unchanged. |
| Partial harvest, two units observed before another claimant takes one | Committed one unit. | Expected two, observed one. Supply reliability changed `0.75 → 0.67`. |
| Same needs and positions, vary one directed refusal memory | Asked peer 10 with or without the memory. | Asked peer 10 with trusted history and peer 11 with the relevant refusal. The irrelevant refusal left peer 10 selected. |
| Live refusal, reused on next request after cooldown | Peer 10 refused help `#1`, then refused `#2` at the next opportunity. | Peer 10 refused `#1`, then the agent asked peer 11 at tick 46 and received food on `#2`. |
| Known route blocked after tick 1 | Stalled at tick 6, selected the alternate at tick 8, stayed on the permitted surface. | Stalled at tick 6, used the observed stall penalty at tick 7 to select the alternate, and stayed on the permitted surface. |
| Danger appears during a food trip | Selected Flee at tick 6. | Switched from Food (held since tick 1) to Safety at tick 6. The legacy threat interruption remained effective. |

The actual headless records include `11@3` where the stock-1 learned adjustment was `−0.423` and the two raw site scores were both `1.491`. They also include `12@46` when the selected help recipient diverged after `Help #1 peer 10: Refused`. All measured conservation checks passed. Same-seed Adaptive runs were byte-identical at tick 3,300. Restored slots were byte-identical at all 30 subsequent checkpoints. The observed counterfactual effects apply to these controlled scenarios. The 300-second settlement run did not show a change in the reported aggregate food or trade totals.

Reproduce the experiment from the project root.

```powershell
$env:DOTNET_TieredCompilation = '0'
dotnet run --project tools/SimulationBenchmark -c Release -- r10 Assets/Game/Simulation/Scenes/V1_LivingSettlementNavigation.bytes
```

## 50-resident workload

Seed 42, traveler present, 300 warmup ticks then 3,000 measured Core ticks in .NET 10.0.15 Release. `GC.GetTotalMemory(true)` gives an approximate retained managed heap difference from before world setup with the parsed map already shared. These are headless tick times.

| Mode | Tick median / P95 | Allocated per tick | Approx. retained managed bytes | Retained records / learned propositions |
| --- | --- | ---: | ---: | ---: |
| Off | 0.3529 / 0.4724 ms | 57,205.7 B | 251,984 | 0 / 0 |
| A | 0.3891 / 0.5521 ms | 64,902.5 B | 1,408,928 | 800 / 0 |
| B | 0.4076 / 0.5637 ms | 75,880.4 B | 1,414,576 | 800 / 1 |

The Editor sample processed 40 ticks in 4.000 seconds with zero peak backlog. In each measured workload there were two food units harvested, zero consumed during the measurement window, two trades, and mean resident hunger rose from `0.3864` to `0.3976`. B’s measured interval allocated about `10,978 B/tick` more than the traced baseline. Trace sampling reached the 16-record cap for each resident, with zero omitted candidate rows in the retained samples. The trace heap stayed near its warmup size.

The connected Editor’s NPC 43 export shows stock observation `Food/1@1`, a committed one-unit harvest at `43@1`, and an actual hunger change from `0.72` to `0.48` at `43@2` while the food goal remains active. Evidence artifacts are `Logs/R10/inspector.png`, `Logs/R10/inspector-export.txt`, `Logs/R10/experiments.txt`, and the Unity Test Runner XML files in the same directory.

## Verification and remaining V1 gates

| Check | Result |
| --- | --- |
| Connected Unity Editor `6000.6.11f1` | `compilationFailed: false`, 0 console errors, 0 warnings. `Assets/Game/Simulation/Scenes/R10_CognitiveResearch.unity` open in Edit Mode. |
| All project EditMode | 99/99 passed, 0 failed, 0 skipped, 0 inconclusive |
| Scoped project PlayMode | 24/24 passed, 0 failed, 0 skipped, 0 inconclusive. Focused Inspector rerun 1/1 passed. |
| Headless legacy regression | 3,852/3,852 checkpoints identical across the existing R3 / renewable comparison at seeds 42, −17 and 415, two replays each. SHA-256 `FA98FB6687245A711601C4187F15B3FD6F8B67245F900D1C4C18A5D9CBC43BA9`. |
| V1 preservation | 6,119 pre-existing dirty/untracked files checked. Eight previously dirty code/build files changed through scoped R10 additions. All other captured paths, including the V1 scene, navigation, avatars, third-party assets, project settings and packages, were byte-identical. |
| UniVRM upstream fixtures | Known 11 failures from the V1.4 combined run, caused by missing packaged test models. Batch A ran project assemblies, as scoped. Upstream tests were left intact. |

V1 formal Live QA, package fixture disposition, asset redistribution permission review, and Git closeout remain pending. Batch A does not close those gates.

## Local inference readiness

Read-only inspection of the active development laptop found an Intel Core i7-12700H with 20 logical processors and 31.63 GiB of usable physical RAM. Available RAM with R10 running was 7.24 GiB. The connected Unity Editor process had a 6.27 GiB working set and 5.88 GiB of private committed memory. The RTX 4070 Laptop GPU reported 8,188 MiB total, 4,411 MiB free and 3,538 MiB in use in a Play Mode sample. These are system and device snapshots with other applications open.

No Ollama, LM Studio or llama.cpp binaries, running processes, or active listeners on the checked ports (11434, 1234, 8080, 5000, 9931) were found through command lookup, standard locations and the connected Editor’s host process inspection. The inspected Hugging Face cache contained a CLIP vision-model directory and no discovered inference-ready text model. Custom locations and unusual ports were outside the inspection.

Candidate for a later approved setup: Windows CUDA llama.cpp (MIT) with official Qwen3-4B Q4_K_M GGUF (Apache 2.0, approximately 2.5 GB weights), bound to loopback, one request at a time, initial 2,048-token context. The measured free VRAM suggests testing with Unity active. CUDA buffers, context, prompt latency and structured decision quality remain unmeasured. Qwen3-1.7B at 4-bit or partial GPU offload are lower-memory options if the 4B run exceeds measured headroom. Installation, downloads, provider calls, model execution and runtime integration were outside this preflight. [Qwen3-4B GGUF](https://huggingface.co/Qwen/Qwen3-4B-GGUF) · [Qwen3-1.7B](https://huggingface.co/Qwen/Qwen3-1.7B) · [llama.cpp server](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md) · [MIT license](https://github.com/ggml-org/llama.cpp/blob/master/LICENSE)

## Director Live QA

1. Open `Game > Simulation > Settlement > Open R10 Cognitive Research`, enter Play Mode and press **F3**. Cycle residents with **Page Up / Down** and check the NPC ID, local observations, needs, intent and executed outcome follow the selected resident. **F6** changes views. **Left / Right** reviews sampled decisions and **Home** returns to latest.
2. Inspect resident 43 or 45 near a food source early in the run. Compare observed stock, the chosen action, expected units and actual pack change. Use **F8** and review the resulting decision and evidence IDs in the text export under `Application.persistentDataPath/R10TraceExports`.
3. Return to Traveler with **F3**, use **F5**, let the settlement advance, then **F9**. Confirm the older tick and individual state restore and new Inspector entries resume. **L / K** exercises traveler departure/return while the settlement keeps running.
