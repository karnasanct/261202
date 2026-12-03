using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Simulation.Core
{
    public enum CognitiveResearchMode { Off, Baseline, Adaptive, Assisted }
    public enum CognitiveGoalKind { None, Safety, Food, Fuel, Rest, Exchange, Explore }
    public enum CognitiveOutcome { NotObserved, Progress, Success, Partial, Failed, Refused, Interrupted, Blocked, Waiting }
    public enum CognitiveExpectation { NotImplemented, None, Move, Gather, Eat, Rest, Exchange }
    public enum CognitiveEvidenceKind { Supply, Route }

    public readonly struct CognitiveActivity
    {
        internal CognitiveActivity(ResearchResident resident, AgentIntent executed, CognitiveOutcome outcome,
            bool discrete, bool observed, bool decisionChanged, CognitiveTrace trace)
        {
            AgentId = resident.Self.Id; Tick = resident.Tick; Intent = resident.Intent.Action;
            Action = executed.Action; Target = resident.Intent.TargetEntityId; Outcome = outcome;
            Discrete = discrete; ObservationChanged = observed; DecisionChanged = decisionChanged; Trace = trace;
        }
        public int AgentId { get; }
        public long Tick { get; }
        public AgentActionType Intent { get; }
        public AgentActionType Action { get; }
        public int Target { get; }
        public CognitiveOutcome Outcome { get; }
        public bool Discrete { get; }
        public bool ObservationChanged { get; }
        public bool DecisionChanged { get; }
        public CognitiveTrace Trace { get; }
    }

    public readonly struct CognitiveGoal
    {
        internal CognitiveGoal(CognitiveGoalKind kind, int target, long since)
        {
            Kind = kind;
            Target = target;
            Since = since;
        }

        public CognitiveGoalKind Kind { get; }
        public int Target { get; }
        public long Since { get; }
        public override string ToString() => $"{Kind}/{Target} since {Since}";
    }

    public readonly struct CognitiveBelief
    {
        internal CognitiveBelief(CognitiveEvidenceKind kind, WorldEntityKind entity, int target,
            double reliability, long tick)
        {
            Kind = kind;
            Entity = entity;
            Target = target;
            Reliability = reliability;
            EvidenceTick = tick;
        }

        public CognitiveEvidenceKind Kind { get; }
        public WorldEntityKind Entity { get; }
        public int Target { get; }
        public double Reliability { get; }
        public long EvidenceTick { get; }
        public override string ToString() => $"{Kind} {Entity}/{Target}={Reliability:F2} @t{EvidenceTick}";
    }

    public readonly struct CognitiveScore
    {
        internal CognitiveScore(AgentActionType action, int target, string stage, double? score, double adjustment,
            long evidenceTick = 0, long reference = 0)
        {
            Action = action;
            Target = target;
            Stage = stage;
            Score = score;
            Adjustment = adjustment;
            EvidenceTick = evidenceTick;
            Reference = reference;
        }

        public AgentActionType Action { get; }
        public int Target { get; }
        public string Stage { get; }
        public double? Score { get; }
        public double Adjustment { get; }
        public long EvidenceTick { get; }
        public long Reference { get; }
        public override string ToString() => $"{Stage} {Action}/{Target} {(Score.HasValue ? Score.Value.ToString("F3") : "not scored")} (delta {Adjustment:F3}, evidence t{EvidenceTick}, ref {Reference})";
    }

    public readonly struct CognitiveSocialEvent
    {
        internal CognitiveSocialEvent(string kind, long id, int peer, CognitiveOutcome outcome)
        {
            Kind = kind;
            Id = id;
            Peer = peer;
            Outcome = outcome;
        }

        public string Kind { get; }
        public long Id { get; }
        public int Peer { get; }
        public CognitiveOutcome Outcome { get; }
        public override string ToString() => $"{Kind} #{Id} peer {Peer}: {Outcome}";
    }

    public sealed class CognitiveTrace
    {
        internal CognitiveTrace(ResearchResident state, AgentState after, AgentIntent executed, CognitiveOutcome outcome,
            CognitiveBelief? beforeBelief, CognitiveBelief? afterBelief)
        {
            Tick = state.Tick;
            AgentId = after.Id;
            NeedBefore = state.Self.Needs;
            NeedAfter = after.Needs;
            Weights = state.Self.Weights;
            InventoryBefore = state.Self.Inventory;
            InventoryAfter = after.Inventory;
            PositionBefore = state.Self.Position;
            PositionAfter = after.Position;
            Memory = Array.AsReadOnly(state.Memory.ToArray());
            Alternatives = Array.AsReadOnly(state.Scores.ToArray());
            VisiblePeers = Array.AsReadOnly(state.VisiblePeers.ToArray());
            MovementEvidence = state.MovementEvidence;
            ScoresOmitted = state.Omitted;
            GoalBefore = state.PriorGoal;
            GoalAfter = state.Goal;
            Decision = state.Intent.Decision;
            Executed = executed.Action;
            Forecast = state.Expectation;
            ExpectedAmount = state.ExpectedAmount;
            ActualAmount = state.Amount;
            Outcome = outcome;
            SocialEvents = Array.AsReadOnly(state.SocialEvents.ToArray());
            HelpPeer = state.HelpPeer;
            HelpRequestId = state.HelpRequestId;
            TradeEventId = state.TradeEventId;
            TradeReason = state.TradeReason;
            BeforeBelief = beforeBelief;
            AfterBelief = afterBelief;
        }

        public long Tick { get; }
        public int AgentId { get; }
        public string Id => $"{AgentId}@{Tick}";
        public AgentNeeds NeedBefore { get; }
        public AgentNeeds NeedAfter { get; }
        public AgentWeights Weights { get; }
        public AgentInventory InventoryBefore { get; }
        public AgentInventory InventoryAfter { get; }
        public WorldPosition PositionBefore { get; }
        public WorldPosition PositionAfter { get; }
        // Observation IDs are (agent, kind, entity ID, last observed tick). Tick-zero entries may be seeded knowledge.
        public IReadOnlyList<MemoryEntry> Memory { get; }
        public IReadOnlyList<CognitiveScore> Alternatives { get; }
        public IReadOnlyList<PeerObservation> VisiblePeers { get; }
        public string MovementEvidence { get; }
        public int ScoresOmitted { get; }
        public CognitiveGoal GoalBefore { get; }
        public CognitiveGoal GoalAfter { get; }
        public AgentDecisionSummary Decision { get; }
        public AgentActionType Executed { get; }
        public CognitiveExpectation Forecast { get; }
        public int ExpectedAmount { get; }
        public int ActualAmount { get; }
        public CognitiveOutcome Outcome { get; }
        public IReadOnlyList<CognitiveSocialEvent> SocialEvents { get; }
        public int HelpPeer { get; }
        public long HelpRequestId { get; }
        public long TradeEventId { get; }
        public TradeOutcomeReason TradeReason { get; }
        public CognitiveBelief? BeforeBelief { get; }
        public CognitiveBelief? AfterBelief { get; }
    }

    internal sealed class ResearchResident
    {
        internal const int BeliefLimit = 12;
        internal const int TraceLimit = 16;
        internal const int ScoreLimit = 120;
        internal const int BeliefLifetime = 2400;
        internal readonly List<CognitiveBelief> Beliefs = new List<CognitiveBelief>(BeliefLimit);
        internal readonly Queue<CognitiveTrace> History = new Queue<CognitiveTrace>(TraceLimit);
        internal readonly List<CognitiveScore> Scores = new List<CognitiveScore>(ScoreLimit);
        internal readonly List<CognitiveSocialEvent> SocialEvents = new List<CognitiveSocialEvent>(8);
        internal readonly bool Adaptive;
        private CognitiveTrace last;
        internal CognitiveTrace Latest => last;
        internal AppliedReasoning AppliedProposal;
        internal long LastProposalRequest;
        internal long ProposalEvaluatedAt;
        internal string ProposalDisposition;
        internal AgentState Self;
        internal IReadOnlyList<MemoryEntry> Memory;
        internal AgentIntent Intent;
        internal IReadOnlyList<PeerObservation> VisiblePeers;
        internal CognitiveGoal Goal;
        internal CognitiveGoal PriorGoal;
        internal CognitiveExpectation Expectation;
        internal CognitiveOutcome LastOutcome;
        internal TradeOutcomeReason TradeReason;
        internal long Tick;
        internal long HelpRequestId;
        internal int HelpPeer;
        internal long TradeEventId;
        internal int Amount;
        internal int ClaimAmount;
        internal int ExpectedAmount;
        internal int Omitted;
        internal bool Rested;
        internal bool RouteStalled;
        internal bool RetryWaiting;
        internal bool MovementAttempted;
        internal PeerObservation Pursuit;
        internal long PursuitSeen;
        internal string MovementEvidence;
        internal readonly RouteRecovery Recovery = new RouteRecovery();

        internal ResearchResident(bool adaptive) => Adaptive = adaptive;

        internal PeerObservation RememberedPursuit(IReadOnlyList<PeerObservation> visible, bool urgent)
        {
            if (!Adaptive || urgent || PursuitSeen == 0 || Tick - PursuitSeen > 15 ||
                Pursuit.AdvertisedOffer.IsExpiredAt(Tick) || Self.Needs.Hunger >= 0.88 || Self.Needs.Fatigue >= 0.88 ||
                PerceptionSystem.DistanceSquared(Self.Position, Pursuit.Position) <= 0.25)
                return default;
            foreach (var peer in visible)
                if (peer.PeerId == Pursuit.PeerId)
                    return default;
            return Pursuit;
        }

        internal bool RouteDeferred(AgentActionType action, int target)
        {
            if (!Adaptive || !Recovery.TryDeferred(action, target, Tick, out long evidence))
                return false;
            Record(new CognitiveScore(action, target, "Route deferred after failed recovery", null, 0, evidence));
            return true;
        }

        internal void Begin(AgentState self, IReadOnlyList<MemoryEntry> memory, long tick)
        {
            Self = self;
            Memory = memory;
            Tick = tick;
            PriorGoal = Goal;
            Scores.Clear();
            Omitted = ExpectedAmount = Amount = ClaimAmount = HelpPeer = 0;
            HelpRequestId = TradeEventId = 0;
            SocialEvents.Clear();
            TradeReason = TradeOutcomeReason.None;
            Rested = RouteStalled = RetryWaiting = MovementAttempted = false;
            MovementEvidence = null;
            for (int i = Beliefs.Count - 1; i >= 0; --i)
                if (Tick - Beliefs[i].EvidenceTick > BeliefLifetime)
                    Beliefs.RemoveAt(i);
        }

        internal void RecordSocial(CognitiveSocialEvent experience)
        {
            if (SocialEvents.Count < 8)
                SocialEvents.Add(experience);
        }

        internal void Record(CognitiveScore score)
        {
            if (Scores.Count < ScoreLimit)
                Scores.Add(score);
            else
                ++Omitted;
        }

        internal double Evaluate(AgentActionType action, int target, double score, long observation = 0, long reference = 0)
        {
            double adjustment = 0;
            long evidence = 0;
            if (Adaptive)
            {
                var entity = Entity(action);
                bool resource = entity == WorldEntityKind.Food || entity == WorldEntityKind.Fuel;
                bool route = action == AgentActionType.SeekFood || action == AgentActionType.SeekFuel || action == AgentActionType.SeekRest;
                foreach (var belief in Beliefs)
                {
                    if (belief.Entity != entity || belief.Target != target)
                        continue;
                    if (belief.Kind == CognitiveEvidenceKind.Supply && resource)
                        adjustment += (belief.Reliability - 0.75) * 1.05;
                    else if (belief.Kind == CognitiveEvidenceKind.Route && route && Tick - belief.EvidenceTick <= 30)
                        adjustment -= 0.42 * (1 - belief.Reliability);
                    else
                        continue;
                    evidence = Math.Max(evidence, belief.EvidenceTick);
                }
            }
            if (AppliedProposal.AppliedTick > 0 && Tick - AppliedProposal.AppliedTick < AppliedReasoning.DurationTicks &&
                AppliedProposal.Action == action && AppliedProposal.Target == target && Self.Needs.PerceivedSafety >= 0.5)
            {
                adjustment += AppliedReasoning.ScoreBonus;
                Record(new CognitiveScore(action, target, "Applied model proposal", score + adjustment,
                    AppliedReasoning.ScoreBonus, AppliedProposal.ObservationTick, AppliedProposal.RequestTick));
            }
            Record(new CognitiveScore(action, target, "Target evaluation", score + adjustment, adjustment,
                evidence, reference != 0 ? reference : observation));
            return score + adjustment;
        }

        internal ActionScore Arbitrate(ActionScore score, bool urgent)
        {
            double bonus = 0;
            var kind = GoalKind(score.Action);
            if (Adaptive && !urgent && kind == Goal.Kind && kind != CognitiveGoalKind.None && Tick - Goal.Since <= 80 &&
                (Goal.Target == score.TargetEntityId || score.Action == AgentActionType.EatFromInventory) &&
                (Self.Needs.Hunger < 0.88 || kind == CognitiveGoalKind.Food) &&
                (Self.Needs.Fatigue < 0.88 || kind == CognitiveGoalKind.Rest))
                bonus = kind == CognitiveGoalKind.Explore ? 0.05 : 0.12;
            var adjusted = new ActionScore(score.Action, score.TargetEntityId, score.Score + bonus, score.Reason);
            Record(new CognitiveScore(score.Action, score.TargetEntityId, "Action arbitration", adjusted.Score, bonus,
                bonus > 0 ? Goal.Since : 0));
            return adjusted;
        }

        internal void Propose(AgentIntent intent, in AgentPerceptionView local, bool pendingFoodHelp)
        {
            Intent = intent;
            // The perception buffer is reused by the next resident before Finish publishes this trace.
            VisiblePeers = local.VisiblePeers.Count == 0 ? Array.Empty<PeerObservation>() : local.VisiblePeers.ToArray();
            if (Adaptive && intent.Action == AgentActionType.ApproachPeer)
            {
                foreach (var peer in local.VisiblePeers)
                    if (peer.PeerId == intent.TargetEntityId && peer.HasOffer)
                    {
                        Pursuit = peer;
                        PursuitSeen = Tick;
                        break;
                    }
            }
            else
            {
                Pursuit = default;
                PursuitSeen = 0;
            }
            if (!Adaptive)
            {
                Expectation = CognitiveExpectation.NotImplemented;
                return;
            }
            var previous = Goal;
            var kind = GoalKind(intent.Action);
            int target = intent.Action == AgentActionType.EatFromInventory && previous.Kind == kind
                ? previous.Target : intent.TargetEntityId;
            if (pendingFoodHelp && (kind == CognitiveGoalKind.Explore || kind == CognitiveGoalKind.None))
            {
                kind = CognitiveGoalKind.Food;
                target = 0;
            }
            if (kind != previous.Kind || target != previous.Target)
                Goal = new CognitiveGoal(kind, target, Tick);

            switch (intent.Action)
            {
                case AgentActionType.GatherFood:
                    Expectation = CognitiveExpectation.Gather;
                    foreach (var item in local.VisibleFood)
                        if (item.Id == target)
                            ExpectedAmount = Math.Min(Self.Inventory.RemainingCapacity,
                                Math.Min(Self.Skills.FoodHarvestYield, (int)Math.Floor(item.Quantity + 1e-9)));
                    break;
                case AgentActionType.GatherFuel:
                    Expectation = CognitiveExpectation.Gather;
                    foreach (var item in local.VisibleFuel)
                        if (item.Id == target)
                            ExpectedAmount = Math.Min(Self.Inventory.RemainingCapacity, Math.Min(Self.Skills.FuelHarvestYield, item.Quantity));
                    break;
                case AgentActionType.EatFromInventory:
                    Expectation = CognitiveExpectation.Eat;
                    ExpectedAmount = 1;
                    break;
                case AgentActionType.Rest:
                    Expectation = CognitiveExpectation.Rest;
                    break;
                case AgentActionType.Trade:
                    Expectation = CognitiveExpectation.Exchange;
                    break;
                default:
                    Expectation = IsMovement(intent.Action) ? CognitiveExpectation.Move : CognitiveExpectation.None;
                    break;
            }
        }

        internal void RecordHelpRequest(long id, int peer)
        {
            HelpRequestId = id;
            HelpPeer = peer;
            if (Adaptive && Goal.Kind != CognitiveGoalKind.Food)
                Goal = new CognitiveGoal(CognitiveGoalKind.Food, 0, Tick);
        }

        private int? observedSignature;

        internal void Finish(AgentState after, AgentIntent executed, bool moved, Action<CognitiveActivity> observe)
        {
            var outcome = CognitiveOutcome.NotObserved;
            var action = Intent.Action;
            int target = Intent.TargetEntityId;
            bool gathering = action == AgentActionType.GatherFood || action == AgentActionType.GatherFuel;
            if (action != executed.Action)
                outcome = CognitiveOutcome.Interrupted;
            else if (gathering || action == AgentActionType.EatFromInventory)
                outcome = Amount == 0 ? CognitiveOutcome.Failed : Amount < ClaimAmount ? CognitiveOutcome.Partial : CognitiveOutcome.Success;
            else if (action == AgentActionType.Rest)
                outcome = Rested ? CognitiveOutcome.Success : CognitiveOutcome.Failed;
            else if (action == AgentActionType.Trade && TradeEventId == Intent.AcceptedOfferId)
                outcome = TradeReason == TradeOutcomeReason.AcceptedAndCommitted ? CognitiveOutcome.Success : CognitiveOutcome.Refused;
            else if (IsMovement(action))
                outcome = moved ? CognitiveOutcome.Progress : RetryWaiting ? CognitiveOutcome.Waiting :
                    MovementAttempted ? CognitiveOutcome.Blocked : CognitiveOutcome.NotObserved;

            CognitiveBelief? before = null, afterBelief = null;
            if (Adaptive && gathering && action == executed.Action && ExpectedAmount > 0)
                Revise(CognitiveEvidenceKind.Supply, Entity(action), target, Math.Min(1, Amount / (double)ExpectedAmount),
                    out before, out afterBelief);
            else if (Adaptive && MovementEvidence == null && RouteStalled && target > 0 && !HasRecentRouteEvidence(Entity(action), target) &&
                (action == AgentActionType.SeekFood || action == AgentActionType.SeekFuel || action == AgentActionType.SeekRest))
                Revise(CognitiveEvidenceKind.Route, Entity(action), target, 0, out before, out afterBelief);

            if (afterBelief.HasValue && Goal.Target == target && afterBelief.Value.Reliability < 0.40)
                Goal = new CognitiveGoal(CognitiveGoalKind.None, 0, Tick);

            bool decisionChanged = last == null || last.Decision.Action != action ||
                last.Decision.TargetEntityId != target || !PriorGoal.Equals(Goal);

            // Preserve the policy and scheduler's original sampling cadence.
            if (ProposalEvaluatedAt == Tick || last == null || last.Decision.Action != action || last.Decision.TargetEntityId != target ||
                outcome != LastOutcome || HelpRequestId != 0 || SocialEvents.Count != 0 || TradeEventId != 0 ||
                gathering || action == AgentActionType.EatFromInventory || RouteStalled || Tick - last.Tick >= 10)
            {
                if (History.Count == TraceLimit)
                    History.Dequeue();
                last = new CognitiveTrace(this, after, executed, outcome, before, afterBelief);
                History.Enqueue(last);
            }
            if (observe != null)
            {
                var signature = new HashCode();
                foreach (var entry in Memory)
                {
                    signature.Add(entry.Kind);
                    signature.Add(entry.EntityId);
                    if (entry.Kind != WorldEntityKind.Peer)
                        signature.Add(entry.LastSeenPosition);
                    signature.Add(entry.LastKnownValue);
                }
                int currentSignature = signature.ToHashCode();
                bool changed = currentSignature != observedSignature;
                observedSignature = currentSignature;
                bool discrete = gathering || action == AgentActionType.EatFromInventory ||
                    (TradeEventId != 0 || HelpRequestId != 0 || SocialEvents.Count != 0) || ProposalEvaluatedAt == Tick ||
                    ((outcome == CognitiveOutcome.Blocked || outcome == CognitiveOutcome.Waiting) && MovementAttempted) ||
                    outcome == CognitiveOutcome.Interrupted ||
                    (outcome == CognitiveOutcome.Failed && action == AgentActionType.Rest) || MovementEvidence != null;
                bool needsDetails = discrete || changed || decisionChanged || last.Tick == Tick;
                var trace = last.Tick == Tick ? last : needsDetails
                    ? new CognitiveTrace(this, after, executed, outcome, before, afterBelief) : null;
                observe(new CognitiveActivity(this, executed, outcome, discrete, changed, decisionChanged, trace));
            }
            LastOutcome = outcome;
            Memory = null;
            VisiblePeers = null;
        }

        private bool HasRecentRouteEvidence(WorldEntityKind entity, int target)
        {
            foreach (var belief in Beliefs)
                if (belief.Kind == CognitiveEvidenceKind.Route && belief.Entity == entity && belief.Target == target &&
                    Tick - belief.EvidenceTick < 10)
                    return true;
            return false;
        }

        private void Revise(CognitiveEvidenceKind kind, WorldEntityKind entity, int target, double result,
            out CognitiveBelief? before, out CognitiveBelief? after)
        {
            int slot = -1, oldest = 0;
            for (int i = 0; i < Beliefs.Count; ++i)
            {
                if (Beliefs[i].Kind == kind && Beliefs[i].Entity == entity && Beliefs[i].Target == target)
                    slot = i;
                if (Beliefs[i].EvidenceTick < Beliefs[oldest].EvidenceTick)
                    oldest = i;
            }
            before = slot < 0 ? (CognitiveBelief?)null : Beliefs[slot];
            double prior = before?.Reliability ?? 0.75;
            double next = prior + (result - prior) * (kind == CognitiveEvidenceKind.Route ? 0.55 : 0.32);
            var revised = new CognitiveBelief(kind, entity, target, next, Tick);
            if (slot >= 0)
                Beliefs[slot] = revised;
            else if (Beliefs.Count == BeliefLimit)
                Beliefs[oldest] = revised;
            else
                Beliefs.Add(revised);
            after = revised;
        }

        internal static CognitiveGoalKind GoalKind(AgentActionType action) => action switch
        {
            AgentActionType.Flee => CognitiveGoalKind.Safety,
            AgentActionType.GatherFood or AgentActionType.SeekFood or AgentActionType.Eat or AgentActionType.EatFromInventory => CognitiveGoalKind.Food,
            AgentActionType.GatherFuel or AgentActionType.SeekFuel => CognitiveGoalKind.Fuel,
            AgentActionType.Rest or AgentActionType.SeekRest => CognitiveGoalKind.Rest,
            AgentActionType.Trade or AgentActionType.ApproachPeer => CognitiveGoalKind.Exchange,
            AgentActionType.Explore => CognitiveGoalKind.Explore,
            _ => CognitiveGoalKind.None
        };

        internal static WorldEntityKind Entity(AgentActionType action) => GoalKind(action) switch
        {
            CognitiveGoalKind.Food => WorldEntityKind.Food,
            CognitiveGoalKind.Fuel => WorldEntityKind.Fuel,
            CognitiveGoalKind.Rest => WorldEntityKind.Rest,
            CognitiveGoalKind.Safety => WorldEntityKind.Danger,
            _ => WorldEntityKind.Peer
        };

        internal static bool IsMovement(AgentActionType action) => action == AgentActionType.Explore ||
            action == AgentActionType.Flee || action == AgentActionType.SeekFood || action == AgentActionType.SeekFuel ||
            action == AgentActionType.SeekRest || action == AgentActionType.ApproachPeer;
    }
}
