using System;
using System.Collections.Generic;

namespace Game.Simulation.Core
{
    public interface ICognitionPolicy
    {
        AgentIntent Decide(
            AgentState self,
            in AgentPerceptionView observation,
            IReadOnlyList<MemoryEntry> memory,
            WorldBounds bounds,
            int worldSeed,
            long nextTick,
            bool hasExploreTarget,
            WorldPosition currentExploreTarget);
    }

    public sealed class UtilityCognitionPolicy : ICognitionPolicy
    {
        public const double DefaultMoveSpeedPerTick = 1.6d;
        public const double DefaultInteractionRange = 3.0d;
        public const int DefaultCommitmentTicks = 8;
        private const double CommitmentBonus = 0.12d;
        private const double FleeCommitmentBonus = 0.22d;
        private const double ScoreEpsilon = 1e-9d;

        public double MoveSpeedPerTick { get; }
        public double InteractionRange { get; }
        public int CommitmentTicks { get; }

        public UtilityCognitionPolicy(
            double moveSpeedPerTick = DefaultMoveSpeedPerTick,
            double interactionRange = DefaultInteractionRange,
            int commitmentTicks = DefaultCommitmentTicks)
        {
            if (!double.IsFinite(moveSpeedPerTick) || moveSpeedPerTick <= 0d)
                throw new ArgumentOutOfRangeException(nameof(moveSpeedPerTick));
            if (!double.IsFinite(interactionRange) || interactionRange <= 0d)
                throw new ArgumentOutOfRangeException(nameof(interactionRange));
            if (commitmentTicks < 0)
                throw new ArgumentOutOfRangeException(nameof(commitmentTicks));

            MoveSpeedPerTick = moveSpeedPerTick;
            InteractionRange = interactionRange;
            CommitmentTicks = commitmentTicks;
        }

        public AgentIntent Decide(
            AgentState self,
            in AgentPerceptionView observation,
            IReadOnlyList<MemoryEntry> memory,
            WorldBounds bounds,
            int worldSeed,
            long nextTick,
            bool hasExploreTarget,
            WorldPosition currentExploreTarget)
        {
            var top1 = default(ActionScore);
            var top2 = default(ActionScore);
            var top3 = default(ActionScore);
            int scoreCount = 0;

            bool hasWinningTarget = false;
            WorldPosition winningTargetPos = self.Position;
            ActionScore winner = default;
            bool hasWinner = false;

            var prevAction = self.Decision.Action;
            var prevTargetId = self.Decision.TargetEntityId;
            int prevCommit = self.Decision.CommitmentTicksRemaining;

            // --- 1. Evaluate Flee (from visible or remembered danger) ---
            bool hasUrgentThreat = false;
            int bestDangerId = 0;
            WorldPosition bestDangerPos = default;
            double bestDangerThreat = 0d;

            for (int i = 0; i < observation.VisibleDanger.Count; i++)
            {
                var danger = observation.VisibleDanger[i];
                double threat = PerceptionSystem.EvaluateDangerThreat(
                    self.Position, danger.Position, danger.Radius, danger.Intensity, 1.0d);
                if (threat > bestDangerThreat)
                {
                    bestDangerThreat = threat;
                    bestDangerId = danger.Id;
                    bestDangerPos = danger.Position;
                }

                double dist = PerceptionSystem.Distance(self.Position, danger.Position);
                double urgentRange = danger.Radius * (1.20d - 0.45d * self.Weights.RiskTolerance);
                if (dist <= urgentRange && danger.Intensity > 0.1d)
                    hasUrgentThreat = true;
            }

            if (bestDangerId == 0)
            {
                for (int i = 0; i < memory.Count; i++)
                {
                    var entry = memory[i];
                    if (entry.Kind != WorldEntityKind.Danger)
                        continue;

                    double threat = PerceptionSystem.EvaluateDangerThreat(
                        self.Position, entry.LastSeenPosition, 16.0d, entry.LastKnownValue, entry.Confidence);
                    if (threat > bestDangerThreat)
                    {
                        bestDangerThreat = threat;
                        bestDangerId = entry.EntityId;
                        bestDangerPos = entry.LastSeenPosition;
                    }
                }
            }

            double fleeThreshold = 0.08d + 0.32d * self.Weights.RiskTolerance;
            bool wasFleeing = prevAction == AgentActionType.Flee && prevCommit > 0;
            double effectiveFleeThreshold = wasFleeing ? fleeThreshold * 0.55d : fleeThreshold;
            if (bestDangerId != 0 && (bestDangerThreat >= effectiveFleeThreshold || hasUrgentThreat))
            {
                // Smooth, continuous threat utility (no step cliff at urgentRange) so cautious agents
                // escape cleanly while bold/desperate agents can still take intentional risks.
                double riskAversion = 1.45d - 0.85d * self.Weights.RiskTolerance;
                double fleeScore = bestDangerThreat * self.Weights.SafetyWeight * riskAversion * 1.95d;

                var reason = hasUrgentThreat && prevAction != AgentActionType.Flee
                    ? DecisionReason.UrgentThreatInterrupt
                    : DecisionReason.FleeingPerceivedDanger;

                double effectiveScore = fleeScore + (wasFleeing ? FleeCommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.Flee, bestDangerId, effectiveScore, reason);
                WorldPosition fleeTarget = ComputeFleeTarget(self.Position, bestDangerPos, bounds, worldSeed, self.Id, nextTick);
                ConsiderCandidate(candidate, true, fleeTarget, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget);
            }

            // --- 2. Evaluate Eat (visible food within interaction range) ---
            double interactionRangeSq = InteractionRange * InteractionRange;
            int bestEatId = 0;
            WorldPosition bestEatPos = default;
            double bestEatScore = double.NegativeInfinity;

            for (int i = 0; i < observation.VisibleFood.Count; i++)
            {
                var food = observation.VisibleFood[i];
                if (food.IsDepleted)
                    continue;
                if (PerceptionSystem.DistanceSquared(self.Position, food.Position) > interactionRangeSq)
                    continue;

                double dangerPenalty = EvaluateLocalDangerPenalty(food.Position, self.Weights, observation, memory);
                double score = self.Needs.Hunger * self.Weights.HungerWeight * 1.40d - dangerPenalty;
                if (score > bestEatScore || (Math.Abs(score - bestEatScore) <= ScoreEpsilon && food.Id < bestEatId))
                {
                    bestEatScore = score;
                    bestEatId = food.Id;
                    bestEatPos = food.Position;
                }
            }

            if (bestEatId != 0 && self.Needs.Hunger > 0.05d)
            {
                bool committed = !hasUrgentThreat && prevAction == AgentActionType.Eat && prevTargetId == bestEatId && prevCommit > 0;
                double effectiveScore = bestEatScore + (committed ? CommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.Eat, bestEatId, effectiveScore,
                    committed ? DecisionReason.CommittedAction : DecisionReason.EatingAtFoodSource);
                ConsiderCandidate(candidate, true, bestEatPos, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget);
            }

            // --- 3. Evaluate SeekFood (remembered food with LastKnownValue > 0) ---
            bool hasKnownFood = false;
            int bestSeekFoodId = 0;
            WorldPosition bestSeekFoodPos = default;
            double bestSeekFoodScore = double.NegativeInfinity;

            for (int i = 0; i < memory.Count; i++)
            {
                var entry = memory[i];
                if (entry.Kind != WorldEntityKind.Food || entry.LastKnownValue <= 1e-6d)
                    continue;

                hasKnownFood = true;
                double dist = PerceptionSystem.Distance(self.Position, entry.LastSeenPosition);
                if (dist <= InteractionRange && bestEatId == entry.EntityId)
                    continue;

                double distFactor = 1.0d / (1.0d + dist / 45.0d);
                double dangerPenalty = EvaluateMovementDangerPenalty(
                    self.Position, entry.LastSeenPosition, MoveSpeedPerTick, bounds, self.Weights, observation, memory);
                double score = self.Needs.Hunger * self.Weights.HungerWeight * entry.Confidence * (0.65d + 0.55d * distFactor) - dangerPenalty;

                if (score > bestSeekFoodScore || (Math.Abs(score - bestSeekFoodScore) <= ScoreEpsilon && entry.EntityId < bestSeekFoodId))
                {
                    bestSeekFoodScore = score;
                    bestSeekFoodId = entry.EntityId;
                    bestSeekFoodPos = entry.LastSeenPosition;
                }
            }

            if (bestSeekFoodId != 0 && self.Needs.Hunger > 0.08d)
            {
                bool committed = !hasUrgentThreat && prevAction == AgentActionType.SeekFood && prevTargetId == bestSeekFoodId && prevCommit > 0;
                double effectiveScore = bestSeekFoodScore + (committed ? CommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.SeekFood, bestSeekFoodId, effectiveScore,
                    committed ? DecisionReason.CommittedAction : DecisionReason.HungrySeekingKnownFood);
                ConsiderCandidate(candidate, true, bestSeekFoodPos, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget);
            }

            // --- 4. Evaluate Rest (visible rest location within its radius) ---
            int bestRestId = 0;
            WorldPosition bestRestPos = default;
            double bestRestScore = double.NegativeInfinity;

            for (int i = 0; i < observation.VisibleRest.Count; i++)
            {
                var rest = observation.VisibleRest[i];
                if (PerceptionSystem.DistanceSquared(self.Position, rest.Position) > rest.Radius * rest.Radius)
                    continue;

                double dangerPenalty = EvaluateLocalDangerPenalty(rest.Position, self.Weights, observation, memory);
                double score = self.Needs.Fatigue * self.Weights.FatigueWeight * 1.32d - dangerPenalty;
                if (score > bestRestScore || (Math.Abs(score - bestRestScore) <= ScoreEpsilon && rest.Id < bestRestId))
                {
                    bestRestScore = score;
                    bestRestId = rest.Id;
                    bestRestPos = rest.Position;
                }
            }

            if (bestRestId != 0 && self.Needs.Fatigue > 0.05d)
            {
                bool committed = !hasUrgentThreat && prevAction == AgentActionType.Rest && prevTargetId == bestRestId && prevCommit > 0;
                double effectiveScore = bestRestScore + (committed ? CommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.Rest, bestRestId, effectiveScore,
                    committed ? DecisionReason.CommittedAction : DecisionReason.RestingAtLocation);
                ConsiderCandidate(candidate, true, bestRestPos, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget);
            }

            // --- 5. Evaluate SeekRest (remembered rest location) ---
            bool hasKnownRest = false;
            int bestSeekRestId = 0;
            WorldPosition bestSeekRestPos = default;
            double bestSeekRestScore = double.NegativeInfinity;

            for (int i = 0; i < memory.Count; i++)
            {
                var entry = memory[i];
                if (entry.Kind != WorldEntityKind.Rest)
                    continue;

                hasKnownRest = true;
                if (bestRestId == entry.EntityId)
                    continue;

                double dist = PerceptionSystem.Distance(self.Position, entry.LastSeenPosition);
                double distFactor = 1.0d / (1.0d + dist / 45.0d);
                double dangerPenalty = EvaluateMovementDangerPenalty(
                    self.Position, entry.LastSeenPosition, MoveSpeedPerTick, bounds, self.Weights, observation, memory);
                double score = self.Needs.Fatigue * self.Weights.FatigueWeight * entry.Confidence * (0.60d + 0.55d * distFactor) - dangerPenalty;

                if (score > bestSeekRestScore || (Math.Abs(score - bestSeekRestScore) <= ScoreEpsilon && entry.EntityId < bestSeekRestId))
                {
                    bestSeekRestScore = score;
                    bestSeekRestId = entry.EntityId;
                    bestSeekRestPos = entry.LastSeenPosition;
                }
            }

            if (bestSeekRestId != 0 && self.Needs.Fatigue > 0.08d)
            {
                bool committed = !hasUrgentThreat && prevAction == AgentActionType.SeekRest && prevTargetId == bestSeekRestId && prevCommit > 0;
                double effectiveScore = bestSeekRestScore + (committed ? CommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.SeekRest, bestSeekRestId, effectiveScore,
                    committed ? DecisionReason.CommittedAction : DecisionReason.TiredSeekingKnownRest);
                ConsiderCandidate(candidate, true, bestSeekRestPos, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget);
            }

            // --- 6. Evaluate Explore (always feasible) ---
            double unknownNeedDrive = 0d;
            if (!hasKnownFood)
                unknownNeedDrive = Math.Max(unknownNeedDrive, self.Needs.Hunger * self.Weights.HungerWeight * 0.92d);
            if (!hasKnownRest)
                unknownNeedDrive = Math.Max(unknownNeedDrive, self.Needs.Fatigue * self.Weights.FatigueWeight * 0.80d);

            double curiosityDrive = self.Weights.Curiosity * 0.52d * (1.0d - 0.45d * self.Needs.Fatigue);
            double exploreBase = Math.Max(curiosityDrive, unknownNeedDrive);
            bool exploreCommitted = !hasUrgentThreat && prevAction == AgentActionType.Explore && prevCommit > 0;
            WorldPosition exploreTarget;
            if (hasExploreTarget &&
                PerceptionSystem.DistanceSquared(self.Position, currentExploreTarget) > 9.0d &&
                EvaluateMovementDangerPenalty(self.Position, currentExploreTarget, MoveSpeedPerTick, bounds,
                    self.Weights, observation, memory) < 0.25d)
            {
                exploreTarget = currentExploreTarget;
            }
            else
            {
                exploreTarget = PickRiskAwareExploreWaypoint(
                    self.Position, MoveSpeedPerTick, bounds, worldSeed, self.Id, nextTick,
                    self.Weights, observation, memory);
            }

            double exploreDangerPenalty = EvaluateMovementDangerPenalty(
                self.Position, exploreTarget, MoveSpeedPerTick, bounds, self.Weights, observation, memory);
            double exploreScore = Math.Max(0d, exploreBase - exploreDangerPenalty) +
                                  (exploreCommitted ? CommitmentBonus * 0.6d : 0d);
            var exploreReason = unknownNeedDrive > curiosityDrive
                ? DecisionReason.ExploringUnknown
                : (exploreCommitted ? DecisionReason.CommittedAction : DecisionReason.CuriosityExplore);

            var exploreCandidate = new ActionScore(AgentActionType.Explore, 0, exploreScore, exploreReason);
            ConsiderCandidate(exploreCandidate, true, exploreTarget, ref top1, ref top2, ref top3, ref scoreCount,
                ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget);

            // --- 7. Evaluate Idle (always feasible) ---
            double idleScore = (1.0d - self.Needs.Hunger) * (1.0d - self.Needs.Fatigue) *
                               (1.0d - self.Weights.Curiosity * 0.85d) * 0.48d * self.Needs.PerceivedSafety;
            var idleCandidate = new ActionScore(AgentActionType.Idle, 0, idleScore, DecisionReason.LowNeedIdle);
            ConsiderCandidate(idleCandidate, false, self.Position, ref top1, ref top2, ref top3, ref scoreCount,
                ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget);

            // --- 8. Translate winning candidate into movement / intent ---
            WorldPosition desiredPosition = self.Position;
            bool nextHasExploreTarget = false;
            WorldPosition nextExploreTarget = default;

            switch (winner.Action)
            {
                case AgentActionType.SeekFood:
                case AgentActionType.SeekRest:
                case AgentActionType.Flee:
                    desiredPosition = StepToward(self.Position, winningTargetPos, MoveSpeedPerTick, bounds);
                    break;

                case AgentActionType.Explore:
                    desiredPosition = StepToward(self.Position, exploreTarget, MoveSpeedPerTick, bounds);
                    nextHasExploreTarget = true;
                    nextExploreTarget = exploreTarget;
                    break;

                case AgentActionType.Eat:
                case AgentActionType.Rest:
                case AgentActionType.Idle:
                default:
                    desiredPosition = self.Position;
                    break;
            }

            int nextCommitment;
            if (winner.Action == AgentActionType.Idle)
            {
                nextCommitment = 0;
            }
            else if (winner.Action == prevAction && winner.TargetEntityId == prevTargetId && prevCommit > 0)
            {
                nextCommitment = prevCommit - 1;
            }
            else
            {
                nextCommitment = CommitmentTicks;
            }

            var summary = new AgentDecisionSummary(
                winner.Action,
                winner.TargetEntityId,
                hasWinningTarget,
                winningTargetPos,
                winner.Reason,
                nextCommitment,
                scoreCount,
                top1,
                top2,
                top3);

            return new AgentIntent(
                winner.Action,
                winner.TargetEntityId,
                desiredPosition,
                nextHasExploreTarget,
                nextExploreTarget,
                summary);
        }

        private static double EvaluateMovementDangerPenalty(
            WorldPosition from,
            WorldPosition target,
            double moveSpeedPerTick,
            WorldBounds bounds,
            AgentWeights weights,
            in AgentPerceptionView observation,
            IReadOnlyList<MemoryEntry> memory)
        {
            double targetPenalty = EvaluateLocalDangerPenalty(target, weights, observation, memory);
            WorldPosition lookahead = StepToward(from, target, moveSpeedPerTick * 2.5d, bounds);
            double stepPenalty = EvaluateLocalDangerPenalty(lookahead, weights, observation, memory);
            return targetPenalty >= stepPenalty ? targetPenalty : stepPenalty;
        }

        private static WorldPosition PickRiskAwareExploreWaypoint(
            WorldPosition current,
            double moveSpeedPerTick,
            WorldBounds bounds,
            int worldSeed,
            int agentId,
            long tick,
            AgentWeights weights,
            in AgentPerceptionView observation,
            IReadOnlyList<MemoryEntry> memory)
        {
            WorldPosition bestTarget = PickExploreWaypoint(current, bounds, worldSeed, agentId, tick);
            double bestPenalty = EvaluateMovementDangerPenalty(
                current, bestTarget, moveSpeedPerTick, bounds, weights, observation, memory);

            if (bestPenalty <= 1e-6d)
                return bestTarget;

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                WorldPosition candidate = PickExploreWaypoint(current, bounds, worldSeed, agentId, tick + attempt * 17L);
                double penalty = EvaluateMovementDangerPenalty(
                    current, candidate, moveSpeedPerTick, bounds, weights, observation, memory);
                if (penalty < bestPenalty - 1e-6d)
                {
                    bestPenalty = penalty;
                    bestTarget = candidate;
                    if (bestPenalty <= 1e-6d)
                        break;
                }
            }

            return bestTarget;
        }

        private static double EvaluateLocalDangerPenalty(
            WorldPosition location,
            AgentWeights weights,
            in AgentPerceptionView observation,
            IReadOnlyList<MemoryEntry> memory)
        {
            double maxThreat = 0d;
            for (int i = 0; i < observation.VisibleDanger.Count; i++)
            {
                var danger = observation.VisibleDanger[i];
                double threat = PerceptionSystem.EvaluateDangerThreat(
                    location, danger.Position, danger.Radius, danger.Intensity, 1.0d);
                if (threat > maxThreat)
                    maxThreat = threat;
            }

            for (int i = 0; i < memory.Count; i++)
            {
                var entry = memory[i];
                if (entry.Kind != WorldEntityKind.Danger)
                    continue;

                double threat = PerceptionSystem.EvaluateDangerThreat(
                    location, entry.LastSeenPosition, 16.0d, entry.LastKnownValue, entry.Confidence);
                if (threat > maxThreat)
                    maxThreat = threat;
            }

            return maxThreat * weights.SafetyWeight * (1.15d - 0.65d * weights.RiskTolerance);
        }

        private static WorldPosition ComputeFleeTarget(
            WorldPosition agentPos,
            WorldPosition dangerPos,
            WorldBounds bounds,
            int worldSeed,
            int agentId,
            long tick)
        {
            double dx = agentPos.X - dangerPos.X;
            double dy = agentPos.Y - dangerPos.Y;
            double lenSq = dx * dx + dy * dy;

            if (lenSq < 1e-6d)
            {
                uint hash = MixHash(worldSeed, agentId, tick);
                double angle = (hash / 4294967296d) * Math.PI * 2d;
                dx = Math.Cos(angle);
                dy = Math.Sin(angle);
            }
            else
            {
                double len = Math.Sqrt(lenSq);
                dx /= len;
                dy /= len;
            }

            double fleeDist = 25.0d;
            var candidate = bounds.Clamp(new WorldPosition(agentPos.X + dx * fleeDist, agentPos.Y + dy * fleeDist));

            // If pinned against a corner/edge, slide tangentially away from the threat.
            if (PerceptionSystem.DistanceSquared(agentPos, candidate) < 0.25d)
            {
                var tangentA = bounds.Clamp(new WorldPosition(agentPos.X - dy * fleeDist, agentPos.Y + dx * fleeDist));
                var tangentB = bounds.Clamp(new WorldPosition(agentPos.X + dy * fleeDist, agentPos.Y - dx * fleeDist));
                candidate = PerceptionSystem.DistanceSquared(tangentA, dangerPos) >=
                            PerceptionSystem.DistanceSquared(tangentB, dangerPos)
                    ? tangentA
                    : tangentB;
            }

            return candidate;
        }

        private static WorldPosition PickExploreWaypoint(
            WorldPosition current,
            WorldBounds bounds,
            int worldSeed,
            int agentId,
            long tick)
        {
            double marginX = Math.Min(6.0d, bounds.Width * 0.1d);
            double marginY = Math.Min(6.0d, bounds.Height * 0.1d);
            double usableW = Math.Max(0.1d, bounds.Width - 2d * marginX);
            double usableH = Math.Max(0.1d, bounds.Height - 2d * marginY);

            uint h1 = MixHash(worldSeed, agentId, tick);
            uint h2 = MixHash(worldSeed ^ unchecked((int)0x9E3779B9u), agentId, tick + 31);

            double x = marginX + (h1 / 4294967296d) * usableW;
            double y = marginY + (h2 / 4294967296d) * usableH;

            // Ensure waypoint is reasonably distinct from current position.
            var target = bounds.Clamp(new WorldPosition(x, y));
            if (PerceptionSystem.DistanceSquared(current, target) < 64.0d && bounds.Width >= 20d && bounds.Height >= 20d)
            {
                x = current.X < bounds.Width * 0.5d ? bounds.Width - marginX : marginX;
                y = current.Y < bounds.Height * 0.5d ? bounds.Height - marginY : marginY;
                target = bounds.Clamp(new WorldPosition(x, y));
            }

            return target;
        }

        private static WorldPosition StepToward(
            WorldPosition from,
            WorldPosition to,
            double maxStep,
            WorldBounds bounds)
        {
            double dx = to.X - from.X;
            double dy = to.Y - from.Y;
            double distSq = dx * dx + dy * dy;
            if (distSq <= maxStep * maxStep)
                return bounds.Clamp(to);

            double dist = Math.Sqrt(distSq);
            double scale = maxStep / dist;
            return bounds.Clamp(new WorldPosition(from.X + dx * scale, from.Y + dy * scale));
        }

        private static void ConsiderCandidate(
            ActionScore candidate,
            bool hasTargetPos,
            WorldPosition targetPos,
            ref ActionScore top1,
            ref ActionScore top2,
            ref ActionScore top3,
            ref int scoreCount,
            ref ActionScore winner,
            ref bool hasWinner,
            ref WorldPosition winningTargetPos,
            ref bool hasWinningTarget)
        {
            if (!hasWinner || IsBetter(candidate, winner))
            {
                winner = candidate;
                hasWinner = true;
                winningTargetPos = targetPos;
                hasWinningTarget = hasTargetPos;
            }

            if (scoreCount == 0 || IsBetter(candidate, top1))
            {
                top3 = top2;
                top2 = top1;
                top1 = candidate;
                if (scoreCount < 3) scoreCount++;
            }
            else if (scoreCount == 1 || IsBetter(candidate, top2))
            {
                top3 = top2;
                top2 = candidate;
                if (scoreCount < 3) scoreCount++;
            }
            else if (scoreCount == 2 || IsBetter(candidate, top3))
            {
                top3 = candidate;
                if (scoreCount < 3) scoreCount++;
            }
        }

        private static bool IsBetter(ActionScore a, ActionScore b)
        {
            if (a.Score > b.Score + ScoreEpsilon)
                return true;
            if (b.Score > a.Score + ScoreEpsilon)
                return false;

            int priorityA = GetActionPriority(a.Action);
            int priorityB = GetActionPriority(b.Action);
            if (priorityA != priorityB)
                return priorityA > priorityB;

            return a.TargetEntityId < b.TargetEntityId;
        }

        private static int GetActionPriority(AgentActionType action)
        {
            switch (action)
            {
                case AgentActionType.Flee: return 7;
                case AgentActionType.Eat: return 6;
                case AgentActionType.SeekFood: return 5;
                case AgentActionType.Rest: return 4;
                case AgentActionType.SeekRest: return 3;
                case AgentActionType.Explore: return 2;
                case AgentActionType.Idle: return 1;
                default: return 0;
            }
        }

        private static uint MixHash(int seed, int agentId, long tick)
        {
            uint x = unchecked((uint)seed * 747796405u + (uint)agentId * 2891336453u + (uint)tick * 1664525u + 1013904223u);
            x ^= x >> 16;
            x = unchecked(x * 2246822519u);
            x ^= x >> 13;
            x = unchecked(x * 3266489917u);
            x ^= x >> 16;
            return x;
        }
    }
}
