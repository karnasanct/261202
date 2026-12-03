# R10 Batch B1 handoff

B1 adds opt-in Assisted (C) cognition to the R10 research scene. The existing Adaptive (B) mode remains the default. The three initial eligible residents are 43, 45, and 47. Every resident keeps the Batch A decision loop. V1 formal closeout is pending. [Approved B1 work order](https://app.notion.com/p/42be0a98b17f8171a6cbffc8d6b2a093)

## Local setup

Set these environment variables in Windows user scope on the Unity laptop. Each new Play session reads them. A process-local setting takes precedence.

| Variable | Value |
| --- | --- |
| `R10_LLM_ENABLED` | `1` enables Assisted in the R10 Adaptive scene |
| `R10_LLM_ENDPOINT` | `http://192.168.0.7:8080` |
| `R10_LLM_API_KEY` | The existing llama.cpp server API key. Enter it locally with the masked prompt below. |
| `R10_LLM_MODEL` | Optional exact server alias. Leave unset for the server default. |

```powershell
[Environment]::SetEnvironmentVariable('R10_LLM_ENABLED', '1', 'User')
[Environment]::SetEnvironmentVariable('R10_LLM_ENDPOINT', 'http://192.168.0.7:8080', 'User')
$r10Secret = Read-Host 'llama.cpp API key' -AsSecureString
[Environment]::SetEnvironmentVariable('R10_LLM_API_KEY', [Net.NetworkCredential]::new('', $r10Secret).Password, 'User')
```

User-scope variables keep the key outside project assets and logs. They are visible to the Windows account. With HTTP, the key and request travel in plaintext on the trusted LAN. Use the Director-configured private host and firewall. The client accepts literal private IPv4 endpoints, validates ordinary HTTPS certificates when applicable, and disables proxies and redirects. The server receives a schema-constrained request with non-thinking selected and a 192 output-token cap. Installed-server compatibility requires a live response. [llama.cpp request format](https://github.com/ggml-org/llama.cpp/blob/master/tools/server/README.md)

## Implementation

| Paths | Behavior |
| --- | --- |
| `Assets/Game/Simulation/Core/Settlement/CognitiveProposal.cs`, `Assets/Game/Simulation/Core/Settlement/CognitiveResearchWorld.cs`, `Assets/Game/Simulation/Core/CognitiveResearch.cs`, `Assets/Game/Simulation/Core/SimulationWorld.cs` | Typed option backed by local observation and belief. At a tick boundary, reject a prior epoch, unknown or stale evidence, incompatible goal or needs, unsafe state, or a duplicate. A valid option adds 0.32 to one existing resource action/target score for at most 30 ticks. Existing policy and world resolvers still arbitrate. The Assisted v6 slot saves applied provenance and uses its own `R10Assisted/world.slot`. |
| `Assets/Game/Simulation/Unity/LocalReasoningProvider.cs`, `Assets/Game/Simulation/Unity/LocalReasoningScheduler.cs` | Shared asynchronous HTTP transport. One in flight, at most three pending, one outstanding per resident. FIFO on resource-goal entry, repeated recorded failure, or partial outcome. Queue age 15 wall seconds, request deadline 45 wall seconds, per-agent cooldown 60 simulated seconds. Invalid, canceled or failed results fall back to Batch A. |
| `Assets/Game/Simulation/Unity/R8Host.cs`, `Assets/Game/Simulation/Unity/R7Player.cs`, `Assets/Game/Simulation/Unity/CognitiveResearchInspector.cs` | Host config and cancellation on reset, load or stop. The existing Inspector adds Local Reasoning in Assisted mode, with eligibility, request/evidence, timings and token counts when returned, proposal, labeled model-generated rationale, and application/rejection. Export uses the existing F8 path. The R10 scene asset and assembly references are unchanged. |
| `Assets/Game/Simulation/Tests/EditMode/LocalReasoningTests.cs`, `tools/SimulationBenchmark/Program.cs`, `tools/SimulationBenchmark/R10Experiments.cs` | Schema and endpoint validation, scheduling/fallback tests, deterministic proposal counterfactual and restoration. |

The model can select one of up to four already-evaluated gather/seek options with that resident's own evidence. Option zero makes no change. This increment does not ask the model to form social plans or invent actions. Scheduling history is transient. The applied action, target, observation tick, request tick, and application tick are persisted. Live inference can vary between runs.

## Verification and Director QA

- Connected Unity project EditMode **113/113**, PlayMode **24/24**. Latest observed compile state **false** for compilation failure and Console errors/warnings **0/0**. All project assembly definitions were untouched.
- Deterministic matched run: control selected `SeekFood/1`; a recorded valid proposal and its replay selected `SeekFood/2` at tick 2. Removing the relevant evidence caused rejection. Repro command: `dotnet run --project tools/SimulationBenchmark -c Release -- r10-b1 Assets/Game/Simulation/Scenes/V1_LivingSettlementNavigation.bytes`.
- Legacy trace **3,852 checkpoints identical**, SHA-256 `FA98FB6687245A711601C4187F15B3FD6F8B67245F900D1C4C18A5D9CBC43BA9`. The 50-resident Assisted slot round-tripped and matched the next 30 ticks. Raw evidence is under `Logs/R10-B1/`.
- Live 50-resident Editor sample used the user's authenticated private LAN and reported `Qwen3-4B-Q4_K_M.gguf`. Over 25.01 seconds the scene advanced 253 ticks, peak backlog zero, with 2,445 Editor update callbacks. The three structured requests took 1.675, 1.615, and 2.224 seconds, with 192 prompt tokens each and 39, 53, and 94 completion tokens. Queue waits were 0, 1,783, and 3,475 ms. All three model proposals were rejected after the residents changed their goal to rest. No pending requests or transport failure were recorded. The other 47 residents continued Batch A cognition. Desktop VRAM and distribution of rendered frame times were outside this sample.
- In a separate two-resource fixture with stable local evidence, the same Unity provider and scheduler received a valid Qwen response in 1.614 seconds (229 input, 46 output tokens). NPC 43's request at tick 1 applied at tick 2, and its actual `SeekFood/1` target evaluation included the proposal's **+0.320** contribution. The live model favored the current target. The deterministic matched run above shows the effect of endorsing the alternate target. Natural settlement applications remain an item for Director QA.

1. Configure the laptop and enter Play Mode in `R10_CognitiveResearch`. Use **F3**, **Page Up / Down** and **F6** to compare Local Reasoning for residents 43, 45 and 47 with an ordinary resident.
2. Compare one returned proposal and its tick disposition with the actual next decision. In Decision view look for an `Applied model proposal` score row where the option remains eligible, then use **F8** to export both views.
3. From Traveler mode, save and load the Assisted slot while a request is pending. The previous request should be discarded, and all residents should continue running. Test Director-controlled loss of LAN connectivity to observe ordinary fallback.
