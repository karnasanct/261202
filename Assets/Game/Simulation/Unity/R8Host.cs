using System;
using System.Diagnostics;
using System.IO;
using Game.Simulation.Core;
using UnityEngine;

namespace Game.Simulation.Unity
{
    [DefaultExecutionOrder(-70)]
    public sealed class R8Host : MonoBehaviour
    {
        [SerializeField] private bool social;
        [SerializeField] private TextAsset settlementNavigation;
        [SerializeField] private CognitiveResearchMode cognitiveResearch;
        [SerializeField] private int[] reasoningResidents = { 43, 45, 47 };
        [SerializeField, Min(1)] private int reasoningCooldownSeconds = 60;
        private CognitiveResearchMode effectiveMode;
        public LocalReasoningScheduler Reasoning { get; private set; }
        public CognitiveObservatory Observatory { get; private set; }
        private bool recordResearch = true;
        public bool RecordingResearch => Observatory != null;
        private readonly Stopwatch clock = new Stopwatch();
        private TimeSpan previous;

        public SimulationWorld World { get; private set; }
        public SimulationRuntime Runtime { get; private set; }
        public string Feedback { get; private set; } = "";
        public string SavePath => Path.Combine(Application.persistentDataPath,
            effectiveMode == CognitiveResearchMode.Assisted ? "R10Assisted" :
            effectiveMode == CognitiveResearchMode.Adaptive ? "R10Adaptive" :
            effectiveMode == CognitiveResearchMode.Baseline ? "R10Baseline" :
            settlementNavigation != null ? "V1Settlement" : social ? "R9" : "R8", "world.slot");
        public bool Social => social;
        public bool Settlement => settlementNavigation != null;
        private SettlementScenario scenario;

        public void EnableSocialScenario() => social = true;
        public void BindSettlement(TextAsset navigation)
        {
            settlementNavigation = navigation;
            social = true;
        }

        private void Awake()
        {
            effectiveMode = cognitiveResearch;
            if (Settlement && effectiveMode == CognitiveResearchMode.Adaptive &&
                LocalReasoningProvider.Setting("R10_LLM_ENABLED") == "1")
                effectiveMode = CognitiveResearchMode.Assisted;
            if (Settlement)
                scenario = SettlementScenario.Read(settlementNavigation.bytes);
            Attach(scenario != null ? SimulationWorld.CreateSettlementResearch(scenario, mode: effectiveMode)
                : social ? SimulationWorld.CreateSocial() : SimulationWorld.CreatePlayable());
            clock.Start();
        }

        private void Update()
        {
            var now = clock.Elapsed;
            Runtime.Advance(now - previous);
            previous = now;
            Reasoning?.Pump(now.TotalSeconds);
        }

        private void Attach(SimulationWorld world)
        {
            StopReasoning();
            StopObservatory();
            if (World != null) World.CognitiveObservationReset -= RotateObservatory;
            World = world;
            if (world.ResearchMode != CognitiveResearchMode.Off)
                World.CognitiveObservationReset += RotateObservatory;
            Runtime = new SimulationRuntime(world);
            Runtime.Run();
            previous = clock.Elapsed;
            if (isActiveAndEnabled)
            {
                StartReasoning();
                StartObservatory();
            }
        }

        private void OnEnable()
        {
            StartReasoning();
            StartObservatory();
        }

        private void OnDisable()
        {
            StopReasoning();
            StopObservatory();
        }

        public void ToggleObservatory()
        {
            recordResearch = !recordResearch;
            RotateObservatory();
        }

        private void RotateObservatory()
        {
            StopObservatory();
            StartObservatory();
        }

        private void StartObservatory()
        {
            if (isActiveAndEnabled && recordResearch && World != null &&
                World.ResearchMode != CognitiveResearchMode.Off && Observatory == null)
                Observatory = new CognitiveObservatory(World, Reasoning,
                    Path.Combine(Application.persistentDataPath, "R10Observatory"));
        }

        private void StopObservatory()
        {
            Observatory?.Dispose();
            Observatory = null;
        }

        private void StartReasoning()
        {
            if (World == null || World.ResearchMode != CognitiveResearchMode.Assisted || Reasoning != null)
                return;
            ILocalReasoningProvider provider = null;
            string status = "Ready";
            try
            {
                provider = new LocalReasoningProvider(LocalReasoningProvider.Setting("R10_LLM_ENDPOINT"),
                    LocalReasoningProvider.Setting("R10_LLM_MODEL"), LocalReasoningProvider.Setting("R10_LLM_API_KEY"));
            }
            catch (ArgumentException)
            {
                status = "Missing or invalid local endpoint/key; Batch A fallback";
            }
            var eligible = reasoningResidents != null && reasoningResidents.Length != 0 ? reasoningResidents : new[] { 43, 45, 47 };
            Reasoning = new LocalReasoningScheduler(World, provider, eligible, reasoningCooldownSeconds, status);
        }

        private void StopReasoning()
        {
            if (Reasoning == null)
                return;
            Reasoning.Dispose();
            Reasoning = null;
            World.CancelPendingReasoning();
        }

        public bool Save() => SaveTo(SavePath);
        public bool Load() => LoadFrom(SavePath);
        public bool ImportR8() => social && !Settlement && LoadFrom(Path.Combine(Application.persistentDataPath, "R8", "world.slot"));

        public bool SaveTo(string path)
        {
            string temporary = null;
            try
            {
                byte[] data = World.CaptureSave();
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush(true);
                }

                if (File.Exists(path))
                {
                    string backup = path + ".bak";
                    try { ReadSlot(path); }
                    catch (InvalidDataException) { backup = null; }
                    File.Replace(temporary, path, backup);
                }
                else
                {
                    File.Move(temporary, path);
                }
                Feedback = $"Admin save published at tick {World.Tick}.";
                return true;
            }
            catch (Exception exception) when (IsStorageFailure(exception))
            {
                Feedback = "Save failed: " + exception.Message;
                return false;
            }
            finally
            {
                if (temporary != null && File.Exists(temporary))
                {
                    try { File.Delete(temporary); }
                    catch (Exception exception) when (IsStorageFailure(exception)) { }
                }
            }
        }

        public bool LoadFrom(string path)
        {
            try
            {
                var restored = ReadSlot(path);
                if (social)
                    restored.EnableSocialForLegacySave();
                else if (restored.SocialEnabled)
                    throw new InvalidDataException("Use the R9 host for social saves.");
                Attach(restored);
                Feedback = $"Admin load restored tick {World.Tick}.";
                return true;
            }
            catch (Exception exception) when (IsStorageFailure(exception))
            {
                Feedback = "Load failed: " + exception.Message;
                return false;
            }
        }

        private SimulationWorld ReadSlot(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 16 * 1024 * 1024 + 44)
                throw new InvalidDataException("Save slot exceeds its size limit.");
            using var reader = new BinaryReader(stream);
            return SimulationWorld.RestoreSave(reader.ReadBytes((int)stream.Length), scenario, effectiveMode);
        }

        private static bool IsStorageFailure(Exception exception) =>
            exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException ||
            exception is NotSupportedException || exception is InvalidDataException;
    }
}
