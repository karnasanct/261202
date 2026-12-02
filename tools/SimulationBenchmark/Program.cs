using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Game.Simulation.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length > 0 && args[0] == "trace")
{
    foreach (int seed in new[] { 42, -17, 415 })
    {
        foreach (bool renewable in new[] { false, true })
        {
            var world = renewable
                ? SimulationWorld.CreateRenewable(seed, 100)
                : SimulationWorld.CreateResourceCirculation(seed, 100);
            for (int replay = 0; replay < 2; replay++)
            {
                world.Reset();
                Trace(world, seed, renewable, replay);
                for (int step = 1; step <= 320; step++)
                {
                    Intervene(world, step, renewable);
                    world.Step();
                    Trace(world, seed, renewable, replay);
                }
            }
        }
    }
    return;
}

bool profile = args.Length > 0 && args[0] == "profile";
const int warmup = 120;
const int sample = 180;
int repeats = profile ? 1 : 3;
Console.WriteLine($"{RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; {RuntimeInformation.ProcessArchitecture}; threads {Environment.ProcessorCount}; server GC {System.Runtime.GCSettings.IsServerGC}; timer {Stopwatch.Frequency} Hz");
Console.WriteLine($"Warmup={warmup}, measured={sample}, repeats={repeats}, seed=42, tiering={Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "runtime default"}");
Console.WriteLine("fixture,N,repeat,mean_ms,median_ms,p95_ms,alloc_B_per_tick,GC0,GC1,GC2,harvest_food,harvest_fuel,consume_food,consume_fuel,trades,refusals,renew_food,renew_fuel");

foreach (int population in profile ? new[] { 100, 1000 } : new[] { 100, 1000, 5000 })
{
    foreach (bool contended in new[] { false, true })
    {
        for (int repeat = 1; repeat <= repeats; repeat++)
        {
            // Equal density across the area-scaled series; increasing density across the fixed-area series.
            double side = contended ? 100 : 100 * Math.Sqrt(population / 100d);
            int supply = contended ? 6 : population / 10;
            var world = SimulationWorld.CreateRenewable(42, population, side, side,
                new RenewalSettings(24 * supply, 16 * supply, foodInterval: 1, fuelInterval: 2));
            for (int i = 0; i < warmup; i++)
                world.Step();
            var prior = world.GetLedgerSnapshot();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
            var times = new long[sample];
            long bytes = GC.GetAllocatedBytesForCurrentThread();
#if R5_PHASE_PROFILE
            PhaseProfile.Reset();
#endif
            for (int i = 0; i < times.Length; i++)
            {
                long start = Stopwatch.GetTimestamp();
                world.Step();
                times[i] = Stopwatch.GetTimestamp() - start;
            }
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            gc0 = GC.CollectionCount(0) - gc0;
            gc1 = GC.CollectionCount(1) - gc1;
            gc2 = GC.CollectionCount(2) - gc2;
#if R5_PHASE_PROFILE
            PhaseProfile.Print(sample);
#endif
            var next = world.GetLedgerSnapshot();
            CheckLedger(world.GetSnapshot());
            Array.Sort(times);
            double convert = 1000d / Stopwatch.Frequency;
            double median = (times[sample / 2 - 1] + times[sample / 2]) * 0.5 * convert;
            double p95 = times[(int)Math.Ceiling(sample * 0.95) - 1] * convert;
            Console.WriteLine($"{(contended ? "fixed" : "scaled")},{population},{repeat},{times.Average() * convert:F6},{median:F6},{p95:F6},{bytes / (double)sample:F1},{gc0},{gc1},{gc2},{next.FoodHarvested - prior.FoodHarvested},{next.FuelHarvested - prior.FuelHarvested},{next.FoodConsumed - prior.FoodConsumed},{next.FuelConsumed - prior.FuelConsumed},{next.CompletedTrades - prior.CompletedTrades},{next.RefusedTrades - prior.RefusedTrades},{next.NaturalFoodRegrowth - prior.NaturalFoodRegrowth},{next.NaturalFuelRegrowth - prior.NaturalFuelRegrowth}");
        }
    }
}

static void Intervene(SimulationWorld world, int step, bool renewable)
{
    switch (step)
    {
        case 40: world.AddOrMoveDanger(1, new WorldPosition(25, 28)); break;
        case 60:
            if (renewable)
            {
                world.SetRenewalSuspended(ResourceKind.Food, 1, true);
                world.SetSourceDisabled(ResourceKind.Fuel, 1, true);
            }
            world.DepleteSource(ResourceKind.Food, 1);
            break;
        case 120:
            if (renewable)
            {
                world.SetRenewalSuspended(ResourceKind.Food, 1, false);
                world.SetSourceDisabled(ResourceKind.Fuel, 1, false);
            }
            world.RemoveDanger(1);
            break;
        case 190: world.RemoveFoodSource(2); break;
        case 225: world.ReplenishFuelSource(3, 7); break;
    }
}

static void Trace(SimulationWorld world, int seed, bool renewable, int replay)
{
    var snapshot = world.GetSnapshot();
    CheckLedger(snapshot);
    // Serialize invariant, round-trip double values, in publication order. Include each agent's own memory.
    var state = new
    {
        snapshot.Seed, snapshot.Tick, snapshot.Width, snapshot.Height,
        Agents = snapshot.Agents.Select(agent => new { Agent = agent, Memory = snapshot.GetAgentMemory(agent.Id) }),
        snapshot.FoodSources, snapshot.FuelSources, snapshot.RestLocations, snapshot.DangerSources,
        snapshot.SourceOperations, snapshot.Ledger, snapshot.RecentTrades
    };
    Console.WriteLine($"{seed},{renewable},{replay},{snapshot.Tick},{Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(state)))}");
}

static void CheckLedger(WorldSnapshot snapshot)
{
    if (!snapshot.VerifyConservation(out var food, out var fuel) || food != 0 || fuel != 0)
        throw new InvalidOperationException($"Nonzero ledger error at tick {snapshot.Tick}: {food}/{fuel}");
}
