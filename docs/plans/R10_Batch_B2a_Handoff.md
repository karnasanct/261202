# R10 Batch B2a — Cognitive Observatory

Open `R10_CognitiveResearch` in Unity. Recording starts for all 50 residents in the R10 research modes and is independent of the camera. NPC Experience opens with **F3**. **Page Up / Down** selects the resident. **1–6** or **F6** selects State, Action History, Decisions, Memory/Learning, LLM Exchange or Statistics. The UI defaults to Korean and uses the Windows-installed Malgun Gothic font in the research panel. Qwen text and stable identifiers retain their original form.

Use the wheel or arrow keys to navigate. **Enter** expands the selected event, **End** toggles follow-live, and **Home** returns to the latest record. These controls leave world time running. **F7** toggles recording and starts a new location-independent session when enabled. **F8** exports recent on-screen history for the selected resident.

The prior Inspector exposed a 16-entry Core trace and only offered its LLM page in Assisted mode. The laptop had an API key at preflight but neither an enabled flag nor endpoint configured. The new LLM tab remains visible even in Adaptive mode and displays the missing setup. For real Qwen calls, set Windows user variables `R10_LLM_ENABLED=1`, `R10_LLM_ENDPOINT=http://192.168.0.7:8080` and the already configured `R10_LLM_API_KEY`, then enter Play Mode. Set the enable flag to 0 for the next Play session to use Adaptive mode. The eligible residents are 43, 45 and 47. [Batch B1 setup](R10_Batch_B1_Handoff.md)

## Data and boundaries

- The observer receives actual completed tick intent, outcome, current observations, scored candidates and linked help/trade/belief records. Discrete resource attempts and blocked moves retain individual ticks. Identical continuing activity is grouped into ranges at most 50 ticks long. Candidate and evidence details belong to the indicated trace tick. Unobserved outcomes remain labeled as such.
- Inference rows share the request ID and carry the prompt, redacted request body and model response content when returned, timing/token metadata, lifecycle status, and the tick disposition. Model rationale and the recorded score/choice are labeled separately. The application conditions, local prompt, model, scheduling bounds and world resolution behavior are the same as B1. Rejection reasons identify the first failed validation condition.
- Session archives are UTF-8 JSONL under `Application.persistentDataPath/R10Observatory`. Session and sequence identify records, and ticks identify simulation order. Closed activity ranges may be appended after other earlier-finished work. Reset, load and recording restart create new sessions. The prior files remain available. JSONL streams independently of save slots and resident cognition.
- The UI keeps 320 closed activity rows plus the active range and 96 exchange events per resident. The archive worker batches up to 128 records from a queue capped at 2,048. Archive budgets are 64 MiB per session and approximately 512 MiB total for JSONL archives. Older sessions are retained for manual archiving. The UI reports a disk failure or dropped event count. F8 makes a bounded, recent TXT export. The full recorded session remains in JSONL.

## Changed files

| Area | Repository paths |
| --- | --- |
| Tick trace and disposition | `Assets/Game/Simulation/Core/CognitiveResearch.cs`, `Assets/Game/Simulation/Core/SimulationWorld.cs`, `Assets/Game/Simulation/Core/Settlement/CognitiveResearchWorld.cs`, `Assets/Game/Simulation/Core/Settlement/CognitiveProposal.cs` |
| Recorder, display and entry points | `Assets/Game/Simulation/Unity/CognitiveObservatory.cs`, `Assets/Game/Simulation/Unity/ObservatoryText.cs`, `Assets/Game/Simulation/Unity/CognitiveResearchInspector.cs`, `Assets/Game/Simulation/Unity/R8Host.cs`, `Assets/Game/Simulation/Unity/R7Player.cs` |
| Inference telemetry | `Assets/Game/Simulation/Unity/LocalReasoningProvider.cs`, `Assets/Game/Simulation/Unity/LocalReasoningScheduler.cs` |
| Focused coverage | `Assets/Game/Simulation/Tests/EditMode/CognitiveObservatoryTests.cs`, `Assets/Game/Simulation/Tests/PlayMode/CognitiveResearchSceneTests.cs` |

The R10 scene assets and assembly definitions retain their existing references. Core remains engine-independent.

## Live LAN evidence

Unity played the standard 50-resident R10 scene in Assisted mode for 180.00 seconds with no injected events or proposals. The game advanced 1,801 measured ticks at frame median 10.17 ms and p95 21.42 ms. Peak runtime backlog was 8 ticks. The finalized archive contains 9,116 JSONL records covering 90,250 resident-ticks, all 50 residents and zero drops. The archive is 9,782,018 bytes and its final record is `SessionEnd`. The configured key and authorization headers were absent from the recorded payloads.

| Qwen measure | Observed result |
| --- | --- |
| Natural triggers / sent / completed / schema-valid | 5 / 4 / 4 / 4 |
| Applied / rejected / suppressed | 1 / 3 / 1 |
| Rejection and suppression | `GoalChanged` for all three rejections. One trigger was suppressed during cooldown. |
| Successful proposal linkage | `45@1122` returned at t1139 and applied at t1140. `SeekFood/2` scored 0.466 → 0.786 (Δ +0.320) and was selected at `45@1140`. |
| Request latency | 915–1,780 ms |

The sample archive is `20261203-155840-600-fe68ec47.jsonl` under the configured persistent data folder. The first sample exposed a missing Hangul glyph issue. A separate 26.00-second run confirmed the corrected Korean rendering and three actual Qwen exchanges in the UI. This run advanced 262 ticks with zero backlog and zero archive drops. The resident 43 TXT export was written. Screenshots and raw measurement summaries are under `Logs/R10-B2a`.

## Verification

| Gate | Result |
| --- | --- |
| Connected Unity Editor 6000.6.11f1 | Compilation succeeded. Console 0 errors and 0 warnings after the corrected run and tests. `R10_CognitiveResearch` open in Edit Mode. |
| EditMode / Simulation PlayMode | 116/116 / 24/24 passed. XML results are under `Logs/R10-B2a`. |
| Determinism | Recording on/off produced identical saves at matched ticks. All 3,852 legacy trace rows match the B1 baseline byte for byte. |
| Security and persistence | Both LAN archives closed with `SessionEnd` and zero drops. Verified the actual configured key was absent from both archives and the NPC 43 TXT export. |

Unity touched the existing Liberation Sans TMP fallback asset during verification. The worktree version was retained to protect existing local changes. The Observatory uses an operating-system font at runtime.

## Director QA

1. In R10 Play Mode, press **F3 → 2**. Expand a completed food or movement event with **Enter** and use **Page Up / Down** to confirm each resident has separate history.
2. With Assisted enabled, select NPC 43, 45 or 47 and press **5**. Inspect a request and its response using their shared ID. Compare the exact rejection reason or score contribution with the next actual decision.
3. Press **F8** to export recent rows. Use **F7** to stop and restart recording, and confirm that the world continues and the archive starts a new session file.
