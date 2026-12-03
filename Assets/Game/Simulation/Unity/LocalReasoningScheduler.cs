using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Game.Simulation.Core;

namespace Game.Simulation.Unity
{
    public sealed class ReasoningExchange
    {
        internal ReasoningExchange(int resident, long tick, string requestId, string stage, string source,
            string summary, string payload, LocalReasoningResult result, string reason)
        {
            Resident = resident; Tick = tick; RequestId = requestId; Stage = stage; Source = source;
            Summary = summary; Payload = payload; Latency = result.DurationMs;
            InputTokens = result.PromptTokens; OutputTokens = result.OutputTokens;
            Reason = reason;
        }
        public int Resident { get; }
        public long Tick { get; }
        public string RequestId { get; }
        public string Stage { get; }
        public string Source { get; }
        public string Summary { get; }
        public string Payload { get; }
        public long Latency { get; }
        public int InputTokens { get; }
        public int OutputTokens { get; }
        public string Reason { get; }
    }

    public sealed class LocalReasoningScheduler : IDisposable
    {
        private sealed class Work
        {
            internal ReasoningContext Context;
            internal double QueuedAt;
            internal double StartedAt;
            internal int Agent => Context.Trace.AgentId;
        }

        private readonly SimulationWorld world;
        private readonly ILocalReasoningProvider provider;
        private readonly int[] residents;
        private readonly long cooldown;
        private readonly Queue<Work> queue = new Queue<Work>(3);
        private readonly Dictionary<int, Queue<string>> events = new Dictionary<int, Queue<string>>();
        private readonly Dictionary<int, long> ready = new Dictionary<int, long>();
        private readonly Dictionary<int, long> seen = new Dictionary<int, long>();
        private readonly Dictionary<int, int> failures = new Dictionary<int, int>();
        private readonly Dictionary<int, bool> foodGoal = new Dictionary<int, bool>();
        private readonly string providerStatus;
        private CancellationTokenSource cancellation;
        private Task<LocalReasoningResult> task;
        private Work active;
        private Work applying;
        private int epoch;
        private bool disposed;
        private bool timedOut;

        public LocalReasoningScheduler(SimulationWorld world, ILocalReasoningProvider provider,
            int[] residents, int cooldownSeconds, string providerStatus = "Ready")
        {
            this.world = world;
            this.provider = provider;
            this.residents = residents.Distinct().Where(id => id >= 1 && id <= SettlementScenario.ResidentCount)
                .Take(3).ToArray();
            this.providerStatus = providerStatus;
            cooldown = Math.Max(1, cooldownSeconds) * (long)world.TicksPerSecond;
            epoch = world.ResearchEpoch;
            foreach (int id in this.residents)
            {
                events.Add(id, new Queue<string>(28));
                if (world.Tick > 0) Record(id, "Restored: pending inference discarded");
            }
        }

        public int Pending => queue.Count;
        public bool InFlight => active != null;
        public event Action<ReasoningExchange> ExchangeRecorded;
        public bool IsEligible(int id) => events.ContainsKey(id);
        public string Status(int id) => !IsEligible(id) ? "연구 대상 아님" : provider == null ? $"설정 필요 · {providerStatus}" :
            active?.Agent == id ? "응답 대기" : applying?.Agent == id ? "적용 대기" :
            queue.Any(work => work.Agent == id) ? "전송 대기열" :
            ready.TryGetValue(id, out long tick) && tick > world.Tick ? $"재요청 대기 · t{tick}" :
            "연결 설정됨 · 트리거 대기";

        private void Emit(int id, string request, string stage, string summary, string payload = null,
            LocalReasoningResult result = default, string reason = null) =>
            ExchangeRecorded?.Invoke(new ReasoningExchange(id, world.Tick, request, stage,
                provider is LocalReasoningProvider ? "Live LAN" : "Test provider",
                summary, payload, result, reason));
        public IReadOnlyList<string> Inspect(int id)
        {
            if (!events.TryGetValue(id, out var history))
                return new[] { "Batch A cognition. Local inference ineligible." };
            var state = active?.Agent == id ? "in-flight" : applying?.Agent == id ? "awaiting tick" :
                queue.Any(work => work.Agent == id) ? "queued" : ready.TryGetValue(id, out long tick) && tick > world.Tick
                    ? $"cooldown until {tick}" : "watching for events";
            var applied = world.GetAppliedReasoning(id);
            var rows = new List<string> { $"Eligible | {providerStatus} | {state}" };
            if (applied.AppliedTick != 0)
                rows.Add($"Last applied {id}@{applied.RequestTick} at t{applied.AppliedTick}: {applied.Action}/{applied.Target}");
            rows.AddRange(history.Reverse());
            return rows;
        }

        public void Pump(double now)
        {
            if (disposed || world.ResearchMode != CognitiveResearchMode.Assisted)
                return;
            if (world.ResearchEpoch != epoch)
            {
                cancellation?.Cancel();
                queue.Clear();
                applying = null;
                ready.Clear(); seen.Clear(); failures.Clear(); foodGoal.Clear();
                foreach (int id in residents)
                {
                    events[id].Clear();
                    Record(id, "Reset: pending inference discarded");
                }
                epoch = world.ResearchEpoch;
                timedOut = true;
            }
            if (applying != null && world.Tick > applyAfter)
            {
                var decision = world.GetCognitiveTrace(applying.Agent).FirstOrDefault(trace => trace.Tick == applyAfter + 1);
                string result = world.GetReasoningDisposition(applying.Agent);
                string chosen = decision == null || decision.Tick != applyAfter + 1 ? "decision not sampled" :
                    $"{decision.Decision.Action}/{decision.Decision.TargetEntityId} at {decision.Id}";
                Record(applying.Agent, $"{applying.Context.Id} t{applyAfter + 1}: {result} | {chosen}");
                bool accepted = world.GetAppliedReasoning(applying.Agent).AppliedTick == applyAfter + 1;
                var score = decision?.Alternatives.FirstOrDefault(item => item.Stage == "Applied model proposal");
                string effect = score.HasValue && score.Value.Score.HasValue
                    ? $"\n점수 {score.Value.Score.Value - score.Value.Adjustment:F3} → {score.Value.Score:F3} (Δ {score.Value.Adjustment:F3})"
                    : "";
                Emit(applying.Agent, applying.Context.Id, accepted ? "Applied" : "Rejected",
                    (accepted ? "자원 계획 선호를 적용함" : ObservatoryText.Rejection(result)) +
                    $" · t{applyAfter + 1}\n{result}\n{chosen}{effect}", reason: accepted ? null : result);
                applying = null;
            }
            Complete(now);
            if (provider == null)
                return;
            foreach (int id in residents)
            {
                var trace = world.GetLatestCognitiveTrace(id);
                if (trace == null || seen.TryGetValue(id, out long last) && last == trace.Tick)
                    continue;
                seen[id] = trace.Tick;
                failures.TryGetValue(id, out int priorFailures);
                int missed = trace.Outcome == CognitiveOutcome.Failed || trace.Outcome == CognitiveOutcome.Blocked
                    ? priorFailures + 1 : 0;
                failures[id] = missed;
                bool resourceGoal = trace.GoalAfter.Kind == CognitiveGoalKind.Food || trace.GoalAfter.Kind == CognitiveGoalKind.Fuel;
                foodGoal.TryGetValue(id, out bool priorGoal);
                foodGoal[id] = resourceGoal;
                string trigger = missed == 2 ? "repeated failure" :
                    trace.AfterBelief.HasValue && trace.Outcome == CognitiveOutcome.Partial ? "partial outcome" :
                    resourceGoal && !priorGoal ? "new resource goal" : null;
                if (trigger == null)
                    continue;
                Emit(id, trace.Id, "Trigger", trigger);
                if (active?.Agent == id || applying?.Agent == id || queue.Any(item => item.Agent == id) ||
                    ready.TryGetValue(id, out long until) && world.Tick < until || queue.Count == 3)
                {
                    Record(id, $"{trace.Id} suppressed: outstanding, cooldown or queue full ({trigger})");
                    string suppression = active?.Agent == id || applying?.Agent == id || queue.Any(item => item.Agent == id)
                        ? "이미 진행 중인 요청" : ready.TryGetValue(id, out long next) && world.Tick < next
                            ? $"재요청 제한 · t{next}" : "대기열 한도";
                    Emit(id, trace.Id, "Suppressed", suppression);
                    continue;
                }
                var context = world.GetReasoningContext(id);
                if (context == null)
                {
                    Record(id, $"{trace.Id} suppressed: no supported local resource candidate");
                    Emit(id, trace.Id, "Suppressed", "근거가 있는 지원 자원 후보 없음");
                    continue;
                }
                queue.Enqueue(new Work { Context = context, QueuedAt = now });
                Record(id, $"{context.Id} queued: {trigger}");
                Emit(id, context.Id, "Queued", trigger);
            }
            if (active != null || applying != null)
                return;
            while (queue.Count != 0)
            {
                var work = queue.Dequeue();
                if (now - work.QueuedAt > 15)
                {
                    ready[work.Agent] = world.Tick + cooldown;
                    Record(work.Agent, $"{work.Context.Id} expired in queue; Batch A fallback");
                    Emit(work.Agent, work.Context.Id, "Expired", "대기열 보관 시간 초과");
                    continue;
                }
                active = work;
                active.StartedAt = now;
                cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                timedOut = false;
                var prompt = LocalReasoningProvider.FormatPrompt(work.Context);
                foreach (string line in prompt.TrimEnd().Split('\n'))
                    Record(work.Agent, line.TrimEnd('\r'));
                Record(work.Agent, $"{work.Context.Id} in-flight at t{world.Tick}, queue {(now - work.QueuedAt) * 1000:F0} ms");
                Emit(work.Agent, work.Context.Id, "Sent", $"대기 {(now - work.QueuedAt) * 1000:F0} ms · t{world.Tick}", prompt);
                try { task = provider.RequestAsync(prompt, cancellation.Token); }
                catch (Exception) { task = Task.FromResult(new LocalReasoningResult("Provider unavailable")); }
                break;
            }
        }

        private long applyAfter;
        private void Complete(double now)
        {
            if (task == null)
                return;
            if (!timedOut && (now - active.StartedAt >= 45 || cancellation.IsCancellationRequested))
            {
                timedOut = true;
                cancellation.Cancel();
                ready[active.Agent] = world.Tick + cooldown;
                Record(active.Agent, $"{active.Context.Id} deadline exceeded; Batch A fallback");
                Emit(active.Agent, active.Context.Id, "Timeout", "요청 제한 시간 초과 · 기본 판단 계속");
            }
            if (!task.IsCompleted)
                return;
            var work = active;
            var completed = task;
            task = null;
            active = null;
            cancellation.Dispose();
            cancellation = null;
            if (completed.IsFaulted)
                _ = completed.Exception;
            if (timedOut)
                return;
            ready[work.Agent] = world.Tick + cooldown;
            if (completed.Status != TaskStatus.RanToCompletion)
            {
                Record(work.Agent, $"{work.Context.Id} transport failure at t{world.Tick}; Batch A fallback");
                Emit(work.Agent, work.Context.Id, "Error", "연결 또는 응답 읽기 실패 · 기본 판단 계속");
                return;
            }
            var result = completed.Result;
            Emit(work.Agent, work.Context.Id, "Completed", $"{result.Status} · {result.Model}\n{result.DurationMs} ms · 토큰 {result.PromptTokens}/{result.OutputTokens}\n서버 처리 {result.PromptMs:F0} / 생성 {result.GenerationMs:F0} ms",
                result.ResponsePayload, result);
            if (result.RequestPayload != null)
                Emit(work.Agent, work.Context.Id, "RequestBody", "전송한 JSON 본문", result.RequestPayload);
            Record(work.Agent, $"{work.Context.Id} response t{world.Tick}: {result.Status}, {result.Model}, " +
                $"{result.DurationMs} ms, tokens {result.PromptTokens}/{result.OutputTokens}");
            if (result.PromptMs > 0 || result.GenerationMs > 0)
                Record(work.Agent, $"Server prompt {result.PromptMs:F0} ms | generation {result.GenerationMs:F0} ms");
            if (result.Status != "Validated JSON")
            {
                Emit(work.Agent, work.Context.Id, "Invalid", result.Status);
                return;
            }
            Emit(work.Agent, work.Context.Id, "Validated",
                $"후보 {result.Option} · 근거 {result.Evidence}\n모델이 생성한 설명: {result.Rationale}");
            Record(work.Agent, $"Proposed option {result.Option}, evidence {result.Evidence}");
            Record(work.Agent, "Model-generated rationale: " + result.Rationale);
            if (result.Option == 0 && result.Evidence == 0)
            {
                Emit(work.Agent, work.Context.Id, "NoChange", "모델이 변경 없음 선택");
                return;
            }
            string rejection = "EvidenceMismatch";
            if (result.Option != result.Evidence || !world.QueueReasoning(work.Context, result.Option, epoch, out rejection))
            {
                Record(work.Agent, "Rejected: unknown evidence, prior generation or superseded request");
                Emit(work.Agent, work.Context.Id, "Rejected", ObservatoryText.Rejection(rejection) + "\n" + rejection,
                    reason: rejection);
                return;
            }
            applyAfter = world.Tick;
            applying = work;
        }

        private void Record(int id, string message)
        {
            var history = events[id];
            if (history.Count == 28)
                history.Dequeue();
            history.Enqueue(message);
        }

        public void Dispose()
        {
            disposed = true;
            if (active != null) Emit(active.Agent, active.Context.Id, "Canceled", "월드 또는 세션 종료");
            if (applying != null) Emit(applying.Agent, applying.Context.Id, "Canceled", "적용 전 월드 또는 세션 종료");
            foreach (var work in queue) Emit(work.Agent, work.Context.Id, "Canceled", "전송 전 월드 또는 세션 종료");
            var pending = task;
            var source = cancellation;
            source?.Cancel();
            if (pending != null)
                _ = pending.ContinueWith(finished =>
                {
                    if (finished.IsFaulted) _ = finished.Exception;
                    source?.Dispose();
                }, TaskScheduler.Default);
            queue.Clear();
        }
    }
}
