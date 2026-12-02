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
        private readonly Stopwatch clock = new Stopwatch();
        private TimeSpan previous;

        public SimulationWorld World { get; private set; }
        public SimulationRuntime Runtime { get; private set; }
        public string Feedback { get; private set; } = "";
        public string SavePath => Path.Combine(Application.persistentDataPath, "R8", "world.slot");

        private void Awake()
        {
            Attach(SimulationWorld.CreatePlayable());
            clock.Start();
        }

        private void Update()
        {
            var now = clock.Elapsed;
            Runtime.Advance(now - previous);
            previous = now;
        }

        private void Attach(SimulationWorld world)
        {
            World = world;
            Runtime = new SimulationRuntime(world);
            Runtime.Run();
            previous = clock.Elapsed;
        }

        public bool Save() => SaveTo(SavePath);
        public bool Load() => LoadFrom(SavePath);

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

        private static SimulationWorld ReadSlot(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 16 * 1024 * 1024 + 44)
                throw new InvalidDataException("Save slot exceeds its size limit.");
            using var reader = new BinaryReader(stream);
            return SimulationWorld.RestoreSave(reader.ReadBytes((int)stream.Length));
        }

        private static bool IsStorageFailure(Exception exception) =>
            exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException ||
            exception is NotSupportedException || exception is InvalidDataException;
    }
}
