param(
    [Parameter(Mandatory)] [string] $CorePath,
    [Parameter(Mandatory)] [ValidatePattern('^[a-zA-Z0-9-]+$')] [string] $Label
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$source = (Resolve-Path $CorePath).Path
$output = Join-Path $repo "Logs/R5/phase-$Label"
$copy = (New-Item -ItemType Directory -Force -Path (Join-Path $output 'Core')).FullName
Copy-Item (Join-Path $source '*.cs') $copy

$p = Join-Path $copy 'SimulationWorld.cs'
$code = Get-Content -Raw $p
$code = $code.Replace('                PerceptionSystem.ObserveAndUpdateMemory(',
    "                long perceptionStart = PhaseProfile.Now;`n                PerceptionSystem.ObserveAndUpdateMemory(")
$code = $code -replace '(?m)(^                    (?:observationBuffer|useTickStartPositions: true)\);)', "`$1`n                PhaseProfile.Record(0, perceptionStart);"
$code = $code.Replace('                intentScratch[i] = cognitionPolicy.Decide(',
    "                long decisionStart = PhaseProfile.Now;`n                intentScratch[i] = cognitionPolicy.Decide(")
$code = $code.Replace('                    exploreTargets[i]);', "                    exploreTargets[i]);`n                PhaseProfile.Record(1, decisionStart);")
$code = $code.Replace('                ResolveVoluntaryBarter(count, nextTick, nextNeedsArray);',
    "                long tradeStart = PhaseProfile.Now;`n                ResolveVoluntaryBarter(count, nextTick, nextNeedsArray);`n                PhaseProfile.Record(2, tradeStart);")
Set-Content $p $code -NoNewline

$p = Join-Path $copy 'PerceptionSystem.cs'
$code = Get-Content -Raw $p
$code = $code.Replace('                spatialGrid.QueryPeers(',
    "                long queryStart = PhaseProfile.Now;`n                spatialGrid.QueryPeers(")
$code = $code -replace '(?m)(^                    buffer.VisiblePeers, AgentObservationBuffer.MaxObservedPeers[^\r\n]*\);)', "`$1`n                PhaseProfile.Record(3, queryStart);"
$code = $code.Replace('            memory.DecayAndExpire(currentTick);',
    "            long memoryStart = PhaseProfile.Now;`n            memory.DecayAndExpire(currentTick);")
$code = $code -replace '(?m)^        }(?=\r?\n\r?\n        public static double ComputePerceivedSafety)', "            PhaseProfile.Record(4, memoryStart);`n        }"
Set-Content $p $code -NoNewline

@'
using System;
using System.Diagnostics;
using System.Linq;

namespace Game.Simulation.Core
{
    internal static class PhaseProfile
    {
        private static readonly long[] Phases = new long[5];
        public static long Now => Stopwatch.GetTimestamp();
        public static void Record(int phase, long start) => Phases[phase] += Now - start;
        public static void Reset() => Array.Clear(Phases);
        public static void Print(int samples) => Console.WriteLine(
            "phase_ms_per_tick(perception_and_memory,decision,barter,peer_query_subset,memory_subset)=" +
            string.Join(",", Phases.Select(value => (1000d * value / (samples * (double)Stopwatch.Frequency)).ToString("F4"))));
    }
}
'@ | Set-Content (Join-Path $copy 'PhaseProfile.cs')

dotnet build (Join-Path $PSScriptRoot 'SimulationBenchmark.csproj') -c Release -p:NuGetAudit=false "-p:CorePath=$copy" -p:DefineConstants=R5_PHASE_PROFILE -o $output
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet (Join-Path $output 'SimulationBenchmark.dll') profile
exit $LASTEXITCODE
