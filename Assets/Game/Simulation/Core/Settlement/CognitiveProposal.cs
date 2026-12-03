using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Game.Simulation.Core
{
    public readonly struct ReasoningOption
    {
        internal ReasoningOption(AgentActionType action, MemoryEntry evidence, double score, double reliability)
        { Action = action; Evidence = evidence; Score = score; Reliability = reliability; }
        public AgentActionType Action { get; }
        public MemoryEntry Evidence { get; }
        public double Score { get; }
        public double Reliability { get; }
    }

    public sealed class ReasoningContext
    {
        internal ReasoningContext(SimulationWorld world, CognitiveTrace trace, ReasoningOption[] options)
        { World = world; Epoch = world.ResearchEpoch; Trace = trace; Options = Array.AsReadOnly(options); }
        internal SimulationWorld World { get; }
        internal int Epoch { get; }
        public CognitiveTrace Trace { get; }
        public IReadOnlyList<ReasoningOption> Options { get; }
        public string Id => Trace.Id;
    }

    public readonly struct AppliedReasoning
    {
        internal AppliedReasoning(long observed, long request, long applied, AgentActionType action, int target)
        { ObservationTick = observed; RequestTick = request; AppliedTick = applied; Action = action; Target = target; }
        public long ObservationTick { get; }
        public long RequestTick { get; }
        public long AppliedTick { get; }
        public AgentActionType Action { get; }
        public int Target { get; }
        public const double ScoreBonus = 0.32;
        internal const int DurationTicks = 30;
    }

    public sealed partial class SimulationWorld
    {
        private readonly Dictionary<int, (ReasoningContext Context, int Index)> pendingReasoning =
            new Dictionary<int, (ReasoningContext, int)>();
        public int ResearchEpoch { get; private set; }
        public AppliedReasoning GetAppliedReasoning(int id) => FindResearchResident(id)?.AppliedProposal ?? default;
        public CognitiveTrace GetLatestCognitiveTrace(int id) => FindResearchResident(id)?.Latest;
        public void CancelPendingReasoning()
        {
            pendingReasoning.Clear();
            ++ResearchEpoch;
        }

        public string GetReasoningDisposition(int id) => FindResearchResident(id)?.ProposalDisposition ?? "";

        public ReasoningContext GetReasoningContext(int id)
        {
            if (ResearchMode != CognitiveResearchMode.Assisted)
                return null;
            var resident = FindResearchResident(id);
            var trace = resident?.Latest;
            if (trace == null)
                return null;
            var candidates = new List<ReasoningOption>();
            foreach (var score in trace.Alternatives.Where(item => item.Stage == "Target evaluation" &&
                item.Score.HasValue && IsResourceProposal(item.Action)).OrderByDescending(item => item.Score))
            {
                var kind = ResearchResident.Entity(score.Action);
                var evidence = trace.Memory.FirstOrDefault(item => item.Kind == kind && item.EntityId == score.Target);
                if (evidence.EntityId == 0 || evidence.LastKnownValue < 1 || evidence.Confidence < 0.25 ||
                    candidates.Any(item => item.Action == score.Action && item.Evidence.EntityId == score.Target))
                    continue;
                var belief = resident.Beliefs.FirstOrDefault(item => item.Kind == CognitiveEvidenceKind.Supply &&
                    item.Entity == kind && item.Target == score.Target);
                candidates.Add(new ReasoningOption(score.Action, evidence, score.Score.Value,
                    belief.Target == 0 ? 0.75 : belief.Reliability));
                if (candidates.Count == 4)
                    break;
            }
            return candidates.Count == 0 ? null : new ReasoningContext(this, trace, candidates.ToArray());
        }

        public bool QueueReasoning(ReasoningContext context, int index, int epoch) =>
            QueueReasoning(context, index, epoch, out _);

        public bool QueueReasoning(ReasoningContext context, int index, int epoch, out string reason)
        {
            reason = ResearchMode != CognitiveResearchMode.Assisted ? "NotAssisted" :
                epoch != ResearchEpoch || (context != null && context.Epoch != epoch) ? "PriorEpoch" :
                context == null || context.World != this ? "ContextMismatch" :
                index < 1 || index > context.Options.Count ? "UnknownOption" :
                context.Trace.Tick > Tick ? "FutureRequest" : null;
            if (reason != null) return false;
            int id = context.Trace.AgentId;
            var resident = FindResearchResident(id);
            reason = resident == null ? "ResidentMissing" :
                resident.LastProposalRequest >= context.Trace.Tick ? "Superseded" :
                pendingReasoning.ContainsKey(id) ? "AlreadyPending" :
                pendingReasoning.Count >= 3 ? "ApplyQueueFull" : null;
            if (reason != null) return false;
            pendingReasoning.Add(id, (context, index));
            return true;
        }

        private static bool IsResourceProposal(AgentActionType action) =>
            action == AgentActionType.GatherFood || action == AgentActionType.SeekFood ||
            action == AgentActionType.GatherFuel || action == AgentActionType.SeekFuel;

        private void ApplyReasoning(ResearchResident resident)
        {
            if (!pendingReasoning.TryGetValue(resident.Self.Id, out var proposal))
                return;
            pendingReasoning.Remove(resident.Self.Id);
            var trace = proposal.Context.Trace;
            var option = proposal.Context.Options[proposal.Index - 1];
            var evidence = option.Evidence;
            resident.LastProposalRequest = trace.Tick;
            resident.ProposalEvaluatedAt = resident.Tick;
            resident.ProposalDisposition = resident.Tick - trace.Tick > 720 ? "Expired" :
                resident.Goal.Kind != trace.GoalAfter.Kind || resident.Goal.Target != trace.GoalAfter.Target ? "GoalChanged" :
                resident.Self.Needs.PerceivedSafety < 0.5 ? "SafetyChanged" :
                resident.Self.Inventory.RemainingCapacity == 0 ? "PackFull" : null;
            if (resident.ProposalDisposition != null)
                return;
            bool gathers = option.Action == AgentActionType.GatherFood || option.Action == AgentActionType.GatherFuel;
            if (gathers && (PerceptionSystem.DistanceSquared(resident.Self.Position, evidence.LastSeenPosition) >
                AuthoritativeInteractionRange * AuthoritativeInteractionRange ||
                !CanInteractInSettlement(resident.Self.Id, evidence.Kind, evidence.EntityId, AuthoritativeInteractionRange)))
            {
                resident.ProposalDisposition = "OutOfReach";
                return;
            }
            resident.ProposalDisposition = "MissingEvidence";
            foreach (var known in resident.Memory)
            {
                if (known.Kind != evidence.Kind || known.EntityId != evidence.EntityId)
                    continue;
                if (!known.LastSeenPosition.Equals(evidence.LastSeenPosition) || known.LastObservedTick < evidence.LastObservedTick ||
                    known.LastKnownValue < 1 || known.Confidence < 0.25 || known.LastKnownValue < evidence.LastKnownValue ||
                    resident.Beliefs.Any(item => item.Entity == evidence.Kind && item.Target == evidence.EntityId &&
                        item.EvidenceTick > trace.Tick && item.Reliability < (item.Kind == CognitiveEvidenceKind.Route ? 0.5 : option.Reliability)))
                {
                    resident.ProposalDisposition = "ContradictoryEvidence";
                    return;
                }
                resident.AppliedProposal = new AppliedReasoning(evidence.LastObservedTick, trace.Tick, resident.Tick,
                    option.Action, evidence.EntityId);
                resident.ProposalDisposition = "Applied: temporary resource plan preference";
                return;
            }
        }

        private static void WriteReasoning(BinaryWriter writer, ResearchResident state)
        {
            var p = state.AppliedProposal;
            writer.Write(state.LastProposalRequest);
            writer.Write(p.ObservationTick);
            writer.Write(p.RequestTick);
            writer.Write(p.AppliedTick);
            writer.Write((int)p.Action);
            writer.Write(p.Target);
        }

        private void ReadReasoning(BinaryReader reader, ResearchResident state)
        {
            state.LastProposalRequest = ReadNonNegativeLong(reader);
            long observed = ReadNonNegativeLong(reader), request = ReadNonNegativeLong(reader), applied = ReadNonNegativeLong(reader);
            var action = ReadEnum<AgentActionType>(reader);
            int target = ReadNonNegativeInt(reader);
            Require(state.LastProposalRequest <= Tick && observed <= request && request <= state.LastProposalRequest &&
                (applied == 0 ? observed == 0 && request == 0 && action == AgentActionType.Idle && target == 0 :
                    applied > request && applied <= Tick && target > 0 && IsResourceProposal(action)), "Invalid reasoning provenance.");
            state.AppliedProposal = new AppliedReasoning(observed, request, applied, action, target);
        }
    }
}
