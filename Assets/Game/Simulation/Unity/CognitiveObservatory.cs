using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Game.Simulation.Core;
using UnityEngine;

namespace Game.Simulation.Unity
{
    public sealed class CognitiveObservatory : IDisposable
    {
        public const int ResidentHistoryLimit = 320;
        private const int ExchangeHistoryLimit = 96;
        private const int QueueLimit = 2048;
        private const long SessionByteLimit = 64L * 1024 * 1024;
        private const long FolderByteLimit = 512L * 1024 * 1024;

        public sealed class Row
        {
            public long Id { get; internal set; }
            public int Resident { get; internal set; }
            public long Start { get; internal set; }
            public long End { get; internal set; }
            public int Count { get; internal set; }
            public CognitiveActivity Activity { get; internal set; }
            public ReasoningExchange Exchange { get; internal set; }
            public CognitiveTrace Detail { get; internal set; }
        }

        [Serializable]
        private sealed class Record
        {
            public int schema = 1;
            public string session, utc, category, linkedId, action, intent, outcome, detail, payload, source, reason;
            public int seed, epoch, resident, target, count, promptTokens, outputTokens;
            public bool discrete, observationChanged, decisionChanged;
            public long sequence, startTick, endTick, requestLatencyMs;
        }

        private readonly SimulationWorld world;
        private readonly LocalReasoningScheduler scheduler;
        private readonly Row[] active = new Row[SettlementScenario.ResidentCount + 1];
        private readonly Queue<Row>[] history = new Queue<Row>[SettlementScenario.ResidentCount + 1];
        private readonly Queue<Row>[] exchanges = new Queue<Row>[SettlementScenario.ResidentCount + 1];
        private readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        private readonly Dictionary<string, int> rejectionCounts = new Dictionary<string, int>();
        private readonly ConcurrentQueue<Row> disk = new ConcurrentQueue<Row>();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly string archiveFolder;
        private readonly string started = DateTime.UtcNow.ToString("O");
        private readonly int seed;
        private readonly int epoch;
        private readonly long initialTick;
        private long sequence;
        private int queued;
        private int dropped;
        private int exporting;
        private volatile bool closing;
        private volatile string error;
        private volatile string exportError;

        public CognitiveObservatory(SimulationWorld world, LocalReasoningScheduler scheduler, string folder)
        {
            this.world = world;
            this.scheduler = scheduler;
            archiveFolder = folder;
            seed = world.Seed;
            epoch = world.ResearchEpoch;
            initialTick = world.Tick;
            Session = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            ArchivePath = Path.Combine(folder, Session + ".jsonl");
            world.CognitiveActivityRecorded += Capture;
            if (scheduler != null) scheduler.ExchangeRecorded += CaptureExchange;
            Completion = Task.Run(WriteSession);
        }

        public string Session { get; }
        public string ArchivePath { get; }
        public Task Completion { get; }
        public int Dropped => Volatile.Read(ref dropped);
        public string Error => error ?? exportError;
        public long Revision { get; private set; }
        public long TotalEvents => sequence;
        public int ResidentCoverage => history.Count(item => item != null) +
            active.Where((item, index) => item != null && history[index] == null).Count();
        public IReadOnlyDictionary<string, int> Counts => counts;
        public IReadOnlyDictionary<string, int> RejectionCounts => rejectionCounts;
        public ReasoningExchange LatestExchange(int id) =>
            id >= 1 && id < exchanges.Length ? exchanges[id]?.LastOrDefault()?.Exchange : null;

        public IReadOnlyList<Row> Rows(int id, bool llm = false)
        {
            if (id < 1 || id >= history.Length) return Array.Empty<Row>();
            if (llm) return exchanges[id]?.ToArray() ?? Array.Empty<Row>();
            var records = history[id]?.ToList() ?? new List<Row>();
            if (active[id] != null) records.Add(active[id]);
            return records;
        }

        private void Capture(CognitiveActivity item)
        {
            int id = item.AgentId;
            if (id < 1 || id >= active.Length) return;
            var previous = active[id];
            if (previous != null && !item.Discrete && !item.ObservationChanged && !item.DecisionChanged &&
                item.Tick == previous.End + 1 && previous.Count < 50 &&
                previous.Activity.Intent == item.Intent && previous.Activity.Action == item.Action &&
                previous.Activity.Target == item.Target && previous.Activity.Outcome == item.Outcome)
            {
                previous.End = item.Tick;
                ++previous.Count;
                if (previous.Detail == null) previous.Detail = item.Trace;
                return;
            }
            if (previous != null) CloseActivity(previous);
            var row = new Row { Id = ++sequence, Resident = id, Start = item.Tick, End = item.Tick,
                Count = 1, Activity = item, Detail = item.Trace };
            active[id] = item.Discrete ? null : row;
            if (item.Discrete) CloseActivity(row);
        }

        private void CloseActivity(Row row) => Append(row,
            history[row.Resident] ??= new Queue<Row>(ResidentHistoryLimit), ResidentHistoryLimit);

        private void CaptureExchange(ReasoningExchange item)
        {
            int id = item.Resident;
            counts.TryGetValue(item.Stage, out int count);
            counts[item.Stage] = count + 1;
            if (item.Reason != null)
            {
                rejectionCounts.TryGetValue(item.Reason, out int rejected);
                rejectionCounts[item.Reason] = rejected + 1;
            }
            var row = new Row { Id = ++sequence, Resident = id, Start = item.Tick, End = item.Tick, Count = 1, Exchange = item };
            Append(row, exchanges[id] ??= new Queue<Row>(ExchangeHistoryLimit), ExchangeHistoryLimit);
        }

        private void Append(Row row, Queue<Row> destination, int limit)
        {
            if (destination.Count == limit) destination.Dequeue();
            destination.Enqueue(row);
            ++Revision;
            if (error != null)
            {
                Interlocked.Increment(ref dropped);
                return;
            }
            if (Interlocked.Increment(ref queued) > QueueLimit)
            {
                Interlocked.Decrement(ref queued);
                Interlocked.Increment(ref dropped);
                return;
            }
            disk.Enqueue(row);
            if (error != null) DropPending();
            else if (queued == 1) wake.Set();
        }

        private void WriteSession()
        {
            try
            {
                Directory.CreateDirectory(archiveFolder);
                long available = FolderByteLimit -
                    Directory.EnumerateFiles(archiveFolder, "*.jsonl").Sum(path => new FileInfo(path).Length);
                if (available <= 4096)
                    throw new IOException("Archive folder limit reached.");
                using var output = new StreamWriter(new FileStream(ArchivePath, FileMode.CreateNew, FileAccess.Write,
                    FileShare.Read, 65536), new UTF8Encoding(false), 65536);
                output.WriteLine(JsonUtility.ToJson(new Record { session = Session, epoch = epoch, seed = seed,
                    utc = started, startTick = initialTick, category = "SessionStart" }));
                long bytes = 0;
                while (!closing || !disk.IsEmpty)
                {
                    int batch = 0;
                    while (batch++ < 128 && disk.TryDequeue(out var row))
                    {
                        Interlocked.Decrement(ref queued);
                        string line = JsonUtility.ToJson(ToRecord(row));
                        bytes += Encoding.UTF8.GetByteCount(line) + 2;
                        if (bytes > Math.Min(SessionByteLimit, available) - 4096)
                        {
                            Interlocked.Increment(ref dropped);
                            throw new IOException("Session archive limit reached.");
                        }
                        output.WriteLine(line);
                    }
                    output.Flush();
                    if (!closing && disk.IsEmpty) wake.WaitOne(250);
                }
                output.WriteLine(JsonUtility.ToJson(new Record { session = Session, epoch = epoch,
                    category = "SessionEnd", count = Dropped }));
            }
            catch (Exception exception)
            {
                error = exception is IOException && exception.Message.EndsWith("limit reached.", StringComparison.Ordinal)
                    ? exception.Message : "Archive write failed.";
                DropPending();
            }
        }

        private void DropPending()
        {
            while (disk.TryDequeue(out _))
            {
                Interlocked.Decrement(ref queued);
                Interlocked.Increment(ref dropped);
            }
        }

        private Record ToRecord(Row row)
        {
            var x = row.Exchange;
            return new Record
            {
                session = Session, seed = seed, epoch = epoch, sequence = row.Id, resident = row.Resident,
                startTick = row.Start, endTick = row.End, count = row.Count,
                category = x == null ? "Activity" : x.Stage,
                linkedId = x?.RequestId ?? (row.Detail?.Id ?? $"{row.Resident}@{row.Start}"),
                action = x == null ? row.Activity.Action.ToString() : "",
                intent = x == null ? row.Activity.Intent.ToString() : "",
                outcome = x == null ? row.Activity.Outcome.ToString() : "",
                target = row.Activity.Target,
                discrete = row.Activity.Discrete, observationChanged = row.Activity.ObservationChanged,
                decisionChanged = row.Activity.DecisionChanged,
                detail = x?.Summary ?? (row.Detail == null ? "" : string.Join("\n", ObservatoryText.Details(row.Detail))),
                source = x?.Source, payload = x?.Payload, reason = x?.Reason, requestLatencyMs = x?.Latency ?? 0,
                promptTokens = x?.InputTokens ?? 0, outputTokens = x?.OutputTokens ?? 0
            };
        }

        public string ExportResident(int id)
        {
            if (Interlocked.CompareExchange(ref exporting, 1, 0) != 0) return null;
            string path = Path.Combine(archiveFolder, $"{Session}-NPC{id:00}-{DateTime.UtcNow:HHmmssfff}.txt");
            var rows = Rows(id).Concat(Rows(id, true)).OrderBy(row => row.Start).ThenBy(row => row.Id)
                .Select(row => new Row { Id = row.Id, Resident = row.Resident, Start = row.Start, End = row.End,
                    Count = row.Count, Activity = row.Activity, Detail = row.Detail, Exchange = row.Exchange }).ToArray();
            _ = Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(archiveFolder);
                    using var file = new StreamWriter(path, false, new UTF8Encoding(false));
                    file.WriteLine($"Session {Session}  Epoch {epoch}  NPC {id}  Dropped {Dropped}");
                    file.WriteLine("Recent on-screen history. See the session JSONL for the full archive.");
                    foreach (var entry in rows.Select(ToRecord))
                        file.WriteLine($"{entry.startTick}–{entry.endTick} #{entry.sequence} {entry.category} {entry.linkedId} {entry.action} {entry.outcome}\n{entry.detail}\n{entry.payload}");
                }
                catch (Exception) { exportError = "Export failed."; }
                finally { Interlocked.Exchange(ref exporting, 0); }
            });
            return path;
        }

        public void Dispose()
        {
            if (closing) return;
            world.CognitiveActivityRecorded -= Capture;
            if (scheduler != null) scheduler.ExchangeRecorded -= CaptureExchange;
            foreach (var row in active)
                if (row != null) CloseActivity(row);
            closing = true;
            wake.Set();
            _ = Completion.ContinueWith(_ => wake.Dispose(), TaskScheduler.Default);
        }
    }
}
