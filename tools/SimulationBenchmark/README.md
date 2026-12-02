# Simulation Benchmark

The harness builds the actual Simulation Core sources with the installed .NET 10 SDK. Run from the repository root in PowerShell. Start with a clean baseline build, complete it before timing the candidate, and avoid running other CPU-heavy tooling during the timed runs.

```powershell
$env:DOTNET_TieredCompilation = '0'
New-Item -ItemType Directory -Force Logs/R5 | Out-Null
git archive --format=zip -o Logs/R5/baseline.zip 6c5bd5b Assets/Game/Simulation/Core
Expand-Archive Logs/R5/baseline.zip Logs/R5/Baseline
$baseline = Join-Path (Resolve-Path Logs/R5/Baseline) 'Assets/Game/Simulation/Core'

dotnet build tools/SimulationBenchmark -c Release "-p:CorePath=$baseline" -o Logs/R5/baseline
dotnet Logs/R5/baseline/SimulationBenchmark.dll trace > Logs/R5/before-trace.csv
dotnet Logs/R5/baseline/SimulationBenchmark.dll > Logs/R5/before.csv

dotnet build tools/SimulationBenchmark -c Release -o Logs/R5/optimized
dotnet Logs/R5/optimized/SimulationBenchmark.dll trace > Logs/R5/after-trace.csv
dotnet Logs/R5/optimized/SimulationBenchmark.dll > Logs/R5/after.csv
Get-FileHash Logs/R5/before-trace.csv, Logs/R5/after-trace.csv
```

The headless fixtures use the renewable R4 policy and seed 42. The fixed fixture uses a 100 × 100 map and capacities of 144 food and 96 fuel per site at every population. The scaled fixture uses a square side of `100 × sqrt(population/100)` with site capacities of `24 × population/10` food and `16 × population/10` fuel. There are three sites of each type in both fixtures. Food renews one unit per eligible tick and fuel one per two eligible ticks. Each repeat uses 120 untimed warmup ticks and 180 measured ticks. Construction, warmup, GC setup, and result capture occur outside the timing loop. Allocation totals are current-thread measurements and GC counts are process-wide per-generation deltas. The operation counts expose where fixed supply limits activity.

The trace uses 100 agents, seeds 42, -17, and 415, both finite and renewable scenarios, and a fresh run and reset replay per case. It records tick zero and every tick to 320. It tests depletion, suspension, access changes, risk, restoration, removal, and a debug replenishment. Each row hashes public agent state, memory, world entities, renewal state, ledger, and recent trade outcomes, preserving order. Double values serialize in invariant round-trip form with exact comparison. Timing and UI strings are outside the trace.

Run the instrumented phase probe separately from the timing runs. It patches a disposable copy of Core and includes timer overhead. Peer query and memory totals are subsets of perception.

```powershell
./tools/SimulationBenchmark/ProfilePhases.ps1 $baseline before > Logs/R5/phase-before.txt
./tools/SimulationBenchmark/ProfilePhases.ps1 Assets/Game/Simulation/Core after > Logs/R5/phase-after.txt
```

### Unity presentation probe

Temporarily copy `UnityPresentationProbe.cs` to `Assets/Game/Simulation/Tests/PlayMode/` on each version and run only `Game.Simulation.Tests.PlayMode.UnityPresentationProbe.MeasurePresentation` with the same Editor, Game view settings, and graphics backend. Remove the temporary script and generated meta before the regular suites. The `R5VIEW` log rows contain population, mean/median/P95 for view publication, mean/median/P95 for forced Canvas updates, allocation counter values, and resolution. The test measures CPU presentation work with an agent selected, excluding the Core step and GPU rendering time. Compare these numbers separately from the headless results. Treat allocation counters that return zero for the full snapshot workload as unavailable.
