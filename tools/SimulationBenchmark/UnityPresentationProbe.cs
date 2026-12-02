using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Game.Simulation.Core;
using Game.Simulation.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Simulation.Tests.PlayMode
{
    public sealed class UnityPresentationProbe
    {
        [UnityTest]
        public IEnumerator MeasurePresentation()
        {
            const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            const int warmup = 20;
            const int samples = 80;
            foreach (int population in new[] { 100, 1000, 5000 })
            {
                yield return SceneManager.LoadSceneAsync(
                    "Assets/Game/Simulation/Scenes/R0_Simulation.unity", LoadSceneMode.Single);
                yield return null;
                var viewer = UnityEngine.Object.FindAnyObjectByType<SimulationViewer>();
                var world = SimulationWorld.CreateRenewable(population: population);
                typeof(SimulationViewer).GetField("runtime", PrivateInstance)
                    .SetValue(viewer, new SimulationRuntime(world));
                var publish = (Action)Delegate.CreateDelegate(typeof(Action), viewer,
                    typeof(SimulationViewer).GetMethod("PublishSnapshot", PrivateInstance));
                publish();
                typeof(SimulationViewer).GetMethod("SelectAgent", PrivateInstance)
                    .Invoke(viewer, new object[] { (int?)1 });

                var update = new long[samples];
                var canvas = new long[samples];
                long updateBytes = 0, canvasBytes = 0;
                for (int index = -warmup; index < samples; index++)
                {
                    world.Step();
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    long start = Stopwatch.GetTimestamp();
                    publish();
                    long middle = Stopwatch.GetTimestamp();
                    long middleBytes = GC.GetAllocatedBytesForCurrentThread();
                    Canvas.ForceUpdateCanvases();
                    long end = Stopwatch.GetTimestamp();
                    if (index < 0)
                        continue;
                    update[index] = middle - start;
                    canvas[index] = end - middle;
                    updateBytes += middleBytes - bytes;
                    canvasBytes += GC.GetAllocatedBytesForCurrentThread() - middleBytes;
                }

                UnityEngine.Debug.Log(FormattableString.Invariant(
                    $"R5VIEW,{population},{Summary(update)},{Summary(canvas)},{updateBytes / samples},{canvasBytes / samples},{Screen.width}x{Screen.height}"));
            }
        }

        private static string Summary(long[] ticks)
        {
            Array.Sort(ticks);
            double scale = 1000d / Stopwatch.Frequency;
            double median = (ticks[ticks.Length / 2 - 1] + ticks[ticks.Length / 2]) * 0.5 * scale;
            double p95 = ticks[(int)Math.Ceiling(ticks.Length * 0.95) - 1] * scale;
            return string.Format(CultureInfo.InvariantCulture, "{0:F6},{1:F6},{2:F6}",
                ticks.Average() * scale, median, p95);
        }
    }
}
