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
        public const double DefaultBarterInteractionRange = 6.0d;
        public const int DefaultCommitmentTicks = 8;
        public const double MinTradeGainThreshold = 0.05d;

        private const double CommitmentBonus = 0.12d;
        private const double FleeCommitmentBonus = 0.22d;
        private const double ScoreEpsilon = 1e-9d;
        private const double WalkingUnitsPerSecond = 2.5d;

        internal static double WalkingStep(AgentWeights weights, AgentActionType action, int ticksPerSecond)
        {
            double pace = 0.85d + 0.30d * weights.Curiosity;
            double effort = action switch
            {
                AgentActionType.Explore => 0.9d,
                AgentActionType.ApproachPeer => 1.2d,
                AgentActionType.Flee => 1.65d,
                _ => 1d
            };
            return WalkingUnitsPerSecond * pace * effort / ticksPerSecond;
        }

        public double MoveSpeedPerTick { get; }
        public double InteractionRange { get; }
        public double BarterInteractionRange { get; }
        public int CommitmentTicks { get; }
        public bool EnableResourceCirculation { get; }

        public UtilityCognitionPolicy(
            double moveSpeedPerTick = DefaultMoveSpeedPerTick,
            double interactionRange = DefaultInteractionRange,
            int commitmentTicks = DefaultCommitmentTicks,
            bool enableResourceCirculation = false,
            double barterInteractionRange = DefaultBarterInteractionRange)
        {
            if (!double.IsFinite(moveSpeedPerTick) || moveSpeedPerTick <= 0d)
                throw new ArgumentOutOfRangeException(nameof(moveSpeedPerTick));
            if (!double.IsFinite(interactionRange) || interactionRange <= 0d)
                throw new ArgumentOutOfRangeException(nameof(interactionRange));
            if (!double.IsFinite(barterInteractionRange) || barterInteractionRange <= 0d)
                throw new ArgumentOutOfRangeException(nameof(barterInteractionRange));
            if (commitmentTicks < 0)
                throw new ArgumentOutOfRangeException(nameof(commitmentTicks));

            MoveSpeedPerTick = moveSpeedPerTick;
            InteractionRange = interactionRange;
            BarterInteractionRange = barterInteractionRange;
            CommitmentTicks = commitmentTicks;
            EnableResourceCirculation = enableResourceCirculation;
        }

        public static double EvaluateInventoryUtility(AgentState self, int foodQty, int fuelQty)
        {
            double foodVal = (0.45d + 1.35d * self.Needs.Hunger) * self.Weights.HungerWeight * DiminishingCurve(foodQty);
            double fuelVal = (0.35d + 1.15d * self.Needs.Fatigue) * self.Weights.FatigueWeight * DiminishingCurve(fuelQty);
            return foodVal + fuelVal;
        }

        public static double EvaluateOfferNetUtility(
            AgentState self,
            ResourceKind giveKind,
            int giveQty,
            ResourceKind receiveKind,
            int receiveQty)
        {
            if (!self.Inventory.CanSwap(giveKind, giveQty, receiveKind, receiveQty))
                return double.NegativeInfinity;

            double before = EvaluateInventoryUtility(self, self.Inventory.Food, self.Inventory.Fuel);
            var afterInv = self.Inventory.WithSwap(giveKind, giveQty, receiveKind, receiveQty);
            double after = EvaluateInventoryUtility(self, afterInv.Food, afterInv.Fuel);
            return after - before;
        }

        private static double DiminishingCurve(int quantity)
        {
            if (quantity <= 0) return 0d;
            switch (quantity)
            {
                case 1: return 1.00d;
                case 2: return 1.65d;
                case 3: return 2.10d;
                case 4: return 2.40d;
                case 5: return 2.60d;
                default: return 2.60d + (quantity - 5) * 0.10d;
            }
        }

        public AgentIntent Decide(
            AgentState self,
            in AgentPerceptionView observation,
            IReadOnlyList<MemoryEntry> memory,
            WorldBounds bounds,
            int worldSeed,
            long nextTick,
            bool hasExploreTarget,
            WorldPosition currentExploreTarget) =>
            Decide(self, observation, memory, bounds, worldSeed, nextTick, hasExploreTarget, currentExploreTarget, null);

        internal AgentIntent Decide(
            AgentState self,
            in AgentPerceptionView observation,
            IReadOnlyList<MemoryEntry> memory,
            WorldBounds bounds,
            int worldSeed,
            long nextTick,
            bool hasExploreTarget,
            WorldPosition currentExploreTarget,
            ResearchResident research)
        {
            var top1 = default(ActionScore);
            var top2 = default(ActionScore);
            var top3 = default(ActionScore);
            int scoreCount = 0;

            bool hasWinningTarget = false;
            WorldPosition winningTargetPos = self.Position;
            ActionScore winner = default;
            bool hasWinner = false;
            long winningOfferId = 0;

            var prevAction = self.Decision.Action;
            int walkingTicks = observation.WalkingTicksPerSecond;
            double Pace(AgentActionType action) => walkingTicks > 0
                ? WalkingStep(self.Weights, action, walkingTicks)
                : MoveSpeedPerTick;
            double seekStep = Pace(AgentActionType.SeekFood);
            double exploreStep = Pace(AgentActionType.Explore);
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
                ConsiderCandidate(candidate, true, fleeTarget, 0, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
            }

            // --- 2. Evaluate EatFromInventory (R3: consume carried food anywhere) ---
            if (EnableResourceCirculation && self.Inventory.Food >= 1 && self.Needs.Hunger >= 0.35d)
            {
                double score = self.Needs.Hunger * self.Weights.HungerWeight * 1.52d;
                var candidate = new ActionScore(AgentActionType.EatFromInventory, 0, score, DecisionReason.EatingOwnedFood);
                ConsiderCandidate(candidate, false, self.Position, 0, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
            }

            // --- 3. Evaluate Eat / GatherFood at visible food source within interaction range ---
            double interactionRangeSq = InteractionRange * InteractionRange;
            int bestEatId = 0;
            WorldPosition bestEatPos = default;
            double bestEatScore = double.NegativeInfinity;

            int bestGatherFoodId = 0;
            WorldPosition bestGatherFoodPos = default;
            double bestGatherFoodScore = double.NegativeInfinity;

            for (int i = 0; i < observation.VisibleFood.Count; i++)
            {
                var food = observation.VisibleFood[i];
                if (food.IsDepleted)
                {
                    research?.Record(new CognitiveScore(EnableResourceCirculation ? AgentActionType.GatherFood : AgentActionType.Eat,
                        food.Id, "Observed source empty", null, 0, 0, nextTick));
                    continue;
                }
                if (PerceptionSystem.DistanceSquared(self.Position, food.Position) > interactionRangeSq)
                    continue;

                double dangerPenalty = EvaluateLocalDangerPenalty(food.Position, self.Weights, observation, memory);

                if (!EnableResourceCirculation)
                {
                    double score = self.Needs.Hunger * self.Weights.HungerWeight * 1.40d - dangerPenalty;
                    if (research != null)
                        score = research.Evaluate(AgentActionType.Eat, food.Id, score, nextTick);
                    if (score > bestEatScore || (Math.Abs(score - bestEatScore) <= ScoreEpsilon && food.Id < bestEatId))
                    {
                        bestEatScore = score;
                        bestEatId = food.Id;
                        bestEatPos = food.Position;
                    }
                }
                else if (self.Inventory.RemainingCapacity >= 1 && food.Quantity >= 1.0d)
                {
                    int yield = Math.Min(self.Skills.FoodHarvestYield, Math.Min(self.Inventory.RemainingCapacity, (int)Math.Floor(food.Quantity)));
                    if (yield <= 0)
                        continue;

                    double marginal = EvaluateInventoryUtility(self, self.Inventory.Food + yield, self.Inventory.Fuel) -
                                      EvaluateInventoryUtility(self, self.Inventory.Food, self.Inventory.Fuel);
                    double skillBonus = self.Skills.FoodGatherEfficiency * 0.22d;
                    double surplusTradeDrive = (self.Inventory.Fuel == 0 && self.Inventory.Food < 4) ? 0.18d : 0d;
                    double score = marginal * 0.72d + skillBonus + surplusTradeDrive - dangerPenalty;
                    if (research != null)
                        score = research.Evaluate(AgentActionType.GatherFood, food.Id, score, nextTick);
                    if (score > bestGatherFoodScore || (Math.Abs(score - bestGatherFoodScore) <= ScoreEpsilon && food.Id < bestGatherFoodId))
                    {
                        bestGatherFoodScore = score;
                        bestGatherFoodId = food.Id;
                        bestGatherFoodPos = food.Position;
                    }
                }
            }

            if (!EnableResourceCirculation && bestEatId != 0 && self.Needs.Hunger > 0.05d)
            {
                bool committed = !hasUrgentThreat && prevAction == AgentActionType.Eat && prevTargetId == bestEatId && prevCommit > 0;
                double effectiveScore = bestEatScore + (committed ? CommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.Eat, bestEatId, effectiveScore,
                    committed ? DecisionReason.CommittedAction : DecisionReason.EatingAtFoodSource);
                ConsiderCandidate(candidate, true, bestEatPos, 0, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
            }

            if (EnableResourceCirculation && bestGatherFoodId != 0 && self.Inventory.Food < 6)
            {
                bool committed = !hasUrgentThreat && prevAction == AgentActionType.GatherFood && prevTargetId == bestGatherFoodId && prevCommit > 0;
                double effectiveScore = bestGatherFoodScore + (committed ? CommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.GatherFood, bestGatherFoodId, effectiveScore,
                    committed ? DecisionReason.CommittedAction : DecisionReason.GatheringFoodForStock);
                ConsiderCandidate(candidate, true, bestGatherFoodPos, 0, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
            }

            // --- 4. Evaluate SeekFood (remembered food with LastKnownValue > 0) ---
            bool hasKnownFood = false;
            int bestSeekFoodId = 0;
            WorldPosition bestSeekFoodPos = default;
            double bestSeekFoodScore = double.NegativeInfinity;

            for (int i = 0; i < memory.Count; i++)
            {
                var entry = memory[i];
                if (entry.Kind != WorldEntityKind.Food || entry.LastKnownValue <= 1e-6d ||
                    research?.RouteDeferred(AgentActionType.SeekFood, entry.EntityId) == true)
                    continue;
                if (EnableResourceCirculation && entry.LastKnownValue < 1.0d)
                    continue;

                hasKnownFood = true;
                double dist = PerceptionSystem.Distance(self.Position, entry.LastSeenPosition);
                if (dist <= InteractionRange && (bestEatId == entry.EntityId || bestGatherFoodId == entry.EntityId))
                    continue;

                double distFactor = 1.0d / (1.0d + dist / 45.0d);
                double dangerPenalty = EvaluateMovementDangerPenalty(
                    self.Position, entry.LastSeenPosition, seekStep, bounds, self.Weights, observation, memory);

                double score;
                if (!EnableResourceCirculation)
                {
                    score = self.Needs.Hunger * self.Weights.HungerWeight * entry.Confidence * (0.65d + 0.55d * distFactor) - dangerPenalty;
                }
                else
                {
                    if (self.Inventory.RemainingCapacity < 1 || self.Inventory.Food >= 5)
                        continue;

                    double foodNeedDrive = Math.Max(self.Needs.Hunger * self.Weights.HungerWeight,
                        (self.Inventory.Food == 0 ? 0.65d : 0.35d) * self.Skills.FoodGatherEfficiency);
                    score = foodNeedDrive * entry.Confidence * (0.55d + 0.55d * distFactor) - dangerPenalty;
                }

                if (research != null)
                    score = research.Evaluate(AgentActionType.SeekFood, entry.EntityId, score, entry.LastObservedTick);
                if (score > bestSeekFoodScore || (Math.Abs(score - bestSeekFoodScore) <= ScoreEpsilon && entry.EntityId < bestSeekFoodId))
                {
                    bestSeekFoodScore = score;
                    bestSeekFoodId = entry.EntityId;
                    bestSeekFoodPos = entry.LastSeenPosition;
                }
            }

            bool wantSeekFood = bestSeekFoodId != 0 &&
                (!EnableResourceCirculation ? self.Needs.Hunger > 0.08d : (self.Inventory.Food < 5 && self.Inventory.RemainingCapacity > 0));
            if (wantSeekFood)
            {
                bool committed = !hasUrgentThreat && prevAction == AgentActionType.SeekFood && prevTargetId == bestSeekFoodId && prevCommit > 0;
                double effectiveScore = bestSeekFoodScore + (committed ? CommitmentBonus : 0d);
                var candidate = new ActionScore(AgentActionType.SeekFood, bestSeekFoodId, effectiveScore,
                    committed ? DecisionReason.CommittedAction : DecisionReason.HungrySeekingKnownFood);
                ConsiderCandidate(candidate, true, bestSeekFoodPos, 0, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
            }

            // --- 5. Evaluate GatherFuel & SeekFuel (R3 only) ---
            bool hasKnownFuel = false;
            if (EnableResourceCirculation)
            {
                int bestGatherFuelId = 0;
                WorldPosition bestGatherFuelPos = default;
                double bestGatherFuelScore = double.NegativeInfinity;

                for (int i = 0; i < observation.VisibleFuel.Count; i++)
                {
                    var fuel = observation.VisibleFuel[i];
                    if (fuel.IsDepleted || self.Inventory.RemainingCapacity < 1)
                    {
                        research?.Record(new CognitiveScore(AgentActionType.GatherFuel, fuel.Id,
                            fuel.IsDepleted ? "Observed source empty" : "No pack capacity", null, 0, 0, nextTick));
                        continue;
                    }
                    if (PerceptionSystem.DistanceSquared(self.Position, fuel.Position) > interactionRangeSq)
                        continue;

                    int yield = Math.Min(self.Skills.FuelHarvestYield, Math.Min(self.Inventory.RemainingCapacity, fuel.Quantity));
                    if (yield <= 0)
                        continue;

                    double dangerPenalty = EvaluateLocalDangerPenalty(fuel.Position, self.Weights, observation, memory);
                    double marginal = EvaluateInventoryUtility(self, self.Inventory.Food, self.Inventory.Fuel + yield) -
                                      EvaluateInventoryUtility(self, self.Inventory.Food, self.Inventory.Fuel);
                    double skillBonus = self.Skills.FuelGatherEfficiency * 0.22d;
                    double surplusTradeDrive = (self.Inventory.Food == 0 && self.Inventory.Fuel < 4) ? 0.18d : 0d;
                    double score = marginal * 0.72d + skillBonus + surplusTradeDrive - dangerPenalty;

                    if (research != null)
                        score = research.Evaluate(AgentActionType.GatherFuel, fuel.Id, score, nextTick);
                    if (score > bestGatherFuelScore || (Math.Abs(score - bestGatherFuelScore) <= ScoreEpsilon && fuel.Id < bestGatherFuelId))
                    {
                        bestGatherFuelScore = score;
                        bestGatherFuelId = fuel.Id;
                        bestGatherFuelPos = fuel.Position;
                    }
                }

                if (bestGatherFuelId != 0 && self.Inventory.Fuel < 6)
                {
                    bool committed = !hasUrgentThreat && prevAction == AgentActionType.GatherFuel && prevTargetId == bestGatherFuelId && prevCommit > 0;
                    double effectiveScore = bestGatherFuelScore + (committed ? CommitmentBonus : 0d);
                    var candidate = new ActionScore(AgentActionType.GatherFuel, bestGatherFuelId, effectiveScore,
                        committed ? DecisionReason.CommittedAction : DecisionReason.GatheringFuelForStock);
                    ConsiderCandidate(candidate, true, bestGatherFuelPos, 0, ref top1, ref top2, ref top3, ref scoreCount,
                        ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
                }

                int bestSeekFuelId = 0;
                WorldPosition bestSeekFuelPos = default;
                double bestSeekFuelScore = double.NegativeInfinity;

                for (int i = 0; i < memory.Count; i++)
                {
                    var entry = memory[i];
                    if (entry.Kind != WorldEntityKind.Fuel || entry.LastKnownValue < 1.0d ||
                        research?.RouteDeferred(AgentActionType.SeekFuel, entry.EntityId) == true)
                        continue;

                    hasKnownFuel = true;
                    double dist = PerceptionSystem.Distance(self.Position, entry.LastSeenPosition);
                    if (dist <= InteractionRange && bestGatherFuelId == entry.EntityId)
                        continue;
                    if (self.Inventory.RemainingCapacity < 1 || self.Inventory.Fuel >= 5)
                        continue;

                    double distFactor = 1.0d / (1.0d + dist / 45.0d);
                    double dangerPenalty = EvaluateMovementDangerPenalty(
                        self.Position, entry.LastSeenPosition, seekStep, bounds, self.Weights, observation, memory);
                    double fuelNeedDrive = Math.Max(self.Needs.Fatigue * self.Weights.FatigueWeight * 0.90d,
                        (self.Inventory.Fuel == 0 ? 0.58d : 0.30d) * self.Skills.FuelGatherEfficiency);
                    double score = fuelNeedDrive * entry.Confidence * (0.52d + 0.52d * distFactor) - dangerPenalty;

                    if (research != null)
                        score = research.Evaluate(AgentActionType.SeekFuel, entry.EntityId, score, entry.LastObservedTick);
                    if (score > bestSeekFuelScore || (Math.Abs(score - bestSeekFuelScore) <= ScoreEpsilon && entry.EntityId < bestSeekFuelId))
                    {
                        bestSeekFuelScore = score;
                        bestSeekFuelId = entry.EntityId;
                        bestSeekFuelPos = entry.LastSeenPosition;
                    }
                }

                if (bestSeekFuelId != 0 && self.Inventory.Fuel < 5 && self.Inventory.RemainingCapacity > 0)
                {
                    bool committed = !hasUrgentThreat && prevAction == AgentActionType.SeekFuel && prevTargetId == bestSeekFuelId && prevCommit > 0;
                    double effectiveScore = bestSeekFuelScore + (committed ? CommitmentBonus : 0d);
                    var candidate = new ActionScore(AgentActionType.SeekFuel, bestSeekFuelId, effectiveScore,
                        committed ? DecisionReason.CommittedAction : DecisionReason.SeekingFuelSource);
                    ConsiderCandidate(candidate, true, bestSeekFuelPos, 0, ref top1, ref top2, ref top3, ref scoreCount,
                        ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
                }
            }

            // --- 6. Evaluate Rest (visible rest location within its radius) ---
            int bestRestId = 0;
            WorldPosition bestRestPos = default;
            double bestRestScore = double.NegativeInfinity;

            for (int i = 0; i < observation.VisibleRest.Count; i++)
            {
                var rest = observation.VisibleRest[i];
                if (PerceptionSystem.DistanceSquared(self.Position, rest.Position) > rest.Radius * rest.Radius)
                    continue;

                double dangerPenalty = EvaluateLocalDangerPenalty(rest.Position, self.Weights, observation, memory);
                double fuelBonus = EnableResourceCirculation && self.Inventory.Fuel >= 1 && self.Needs.Fatigue >= 0.35d ? 0.25d : 0d;
                double score = self.Needs.Fatigue * self.Weights.FatigueWeight * 1.32d + fuelBonus - dangerPenalty;
                if (research != null)
                    score = research.Evaluate(AgentActionType.Rest, rest.Id, score, nextTick);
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
                ConsiderCandidate(candidate, true, bestRestPos, 0, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
            }

            // --- 7. Evaluate SeekRest (remembered rest location) ---
            bool hasKnownRest = false;
            int bestSeekRestId = 0;
            WorldPosition bestSeekRestPos = default;
            double bestSeekRestScore = double.NegativeInfinity;

            for (int i = 0; i < memory.Count; i++)
            {
                var entry = memory[i];
                if (entry.Kind != WorldEntityKind.Rest || research?.RouteDeferred(AgentActionType.SeekRest, entry.EntityId) == true)
                    continue;

                hasKnownRest = true;
                if (bestRestId == entry.EntityId)
                    continue;

                double dist = PerceptionSystem.Distance(self.Position, entry.LastSeenPosition);
                double distFactor = 1.0d / (1.0d + dist / 45.0d);
                double dangerPenalty = EvaluateMovementDangerPenalty(
                    self.Position, entry.LastSeenPosition, seekStep, bounds, self.Weights, observation, memory);
                double fuelBoost = EnableResourceCirculation && self.Inventory.Fuel >= 1 ? 0.14d : 0d;
                double score = self.Needs.Fatigue * self.Weights.FatigueWeight * entry.Confidence * (0.60d + 0.55d * distFactor) + fuelBoost - dangerPenalty;

                if (research != null)
                    score = research.Evaluate(AgentActionType.SeekRest, entry.EntityId, score, entry.LastObservedTick);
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
                ConsiderCandidate(candidate, true, bestSeekRestPos, 0, ref top1, ref top2, ref top3, ref scoreCount,
                    ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
            }

            // --- 8. Evaluate Voluntary Barter (Trade & ApproachPeer, R3 only, local perception only) ---
            long refusedOfferId = 0;
            int refusedPeerId = 0;

            if (EnableResourceCirculation && self.TradeCooldownTicks == 0)
            {
                double barterRangeSq = BarterInteractionRange * BarterInteractionRange;
                int bestTradePeerId = 0;
                long bestTradeOfferId = 0;
                WorldPosition bestTradePos = default;
                double bestTradeScore = double.NegativeInfinity;

                int bestApproachPeerId = 0;
                long bestApproachOfferId = 0;
                WorldPosition bestApproachPos = default;
                double bestApproachScore = double.NegativeInfinity;

                var unseen = research?.RememberedPursuit(observation.VisiblePeers, hasUrgentThreat) ?? default;
                int visibleCount = observation.VisiblePeers.Count;
                for (int i = 0; i < visibleCount + (unseen.HasOffer ? 1 : 0); i++)
                {
                    bool remembered = i == visibleCount;
                    var peer = remembered ? unseen : observation.VisiblePeers[i];
                    if (!peer.HasOffer || peer.PeerId == self.Id)
                        continue;

                    var offer = peer.AdvertisedOffer;
                    if (offer.IsExpiredAt(nextTick))
                    {
                        research?.Record(new CognitiveScore(AgentActionType.Trade, peer.PeerId, "Offer expired", null, 0, 0, offer.OfferId));
                        continue;
                    }

                    double distSq = PerceptionSystem.DistanceSquared(self.Position, peer.Position);
                    double netGain = EvaluateOfferNetUtility(
                        self, offer.RequestedKind, offer.RequestedQuantity, offer.OfferedKind, offer.OfferedQuantity);

                    if (netGain <= MinTradeGainThreshold)
                    {
                        research?.Record(new CognitiveScore(AgentActionType.Trade, peer.PeerId, "Net utility below threshold",
                            netGain, 0, 0, offer.OfferId));
                        // Voluntarily refuse unsuitable local offer within interaction range.
                        if (!remembered && distSq <= barterRangeSq && refusedOfferId == 0 &&
                            self.Inventory.GetQuantity(offer.RequestedKind) >= offer.RequestedQuantity)
                        {
                            refusedOfferId = offer.OfferId;
                            refusedPeerId = peer.PeerId;
                        }
                        continue;
                    }

                    if (!remembered && distSq <= barterRangeSq)
                    {
                        double dangerPenalty = EvaluateLocalDangerPenalty(peer.Position, self.Weights, observation, memory);
                        double score = netGain * 1.65d + 0.35d - dangerPenalty + observation.PartnerPreference(peer.PeerId);
                        if (research != null)
                            score = research.Evaluate(AgentActionType.Trade, peer.PeerId, score, 0, offer.OfferId);
                        if (score > bestTradeScore || (Math.Abs(score - bestTradeScore) <= ScoreEpsilon && peer.PeerId < bestTradePeerId))
                        {
                            bestTradeScore = score;
                            bestTradePeerId = peer.PeerId;
                            bestTradeOfferId = offer.OfferId;
                            bestTradePos = peer.Position;
                        }
                    }
                    else
                    {
                        if (research?.RouteDeferred(AgentActionType.ApproachPeer, peer.PeerId) == true)
                            continue;
                        double dist = Math.Sqrt(distSq);
                        double distFactor = 1.0d / (1.0d + dist / 24.0d);
                        double dangerPenalty = EvaluateMovementDangerPenalty(
                            self.Position, peer.Position, Pace(AgentActionType.ApproachPeer), bounds, self.Weights, observation, memory);
                        double score = (netGain * 1.35d + 0.25d) * distFactor - dangerPenalty +
                            observation.PartnerPreference(peer.PeerId) * distFactor;
                        if (remembered)
                        {
                            double uncertainty = 0.006d * (nextTick - research.PursuitSeen);
                            score -= uncertainty;
                            research.Record(new CognitiveScore(AgentActionType.ApproachPeer, peer.PeerId,
                                "Last observed offer", score, -uncertainty, research.PursuitSeen, offer.OfferId));
                        }
                        if (research != null)
                            score = research.Evaluate(AgentActionType.ApproachPeer, peer.PeerId, score, 0, offer.OfferId);
                        if (score > bestApproachScore || (Math.Abs(score - bestApproachScore) <= ScoreEpsilon && peer.PeerId < bestApproachPeerId))
                        {
                            bestApproachScore = score;
                            bestApproachPeerId = peer.PeerId;
                            bestApproachOfferId = offer.OfferId;
                            bestApproachPos = peer.Position;
                        }
                    }
                }

                if (bestTradePeerId != 0)
                {
                    var candidate = new ActionScore(AgentActionType.Trade, bestTradePeerId, bestTradeScore,
                        DecisionReason.VoluntaryBarterAccepted);
                    ConsiderCandidate(candidate, true, bestTradePos, bestTradeOfferId, ref top1, ref top2, ref top3, ref scoreCount,
                        ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
                }

                if (bestApproachPeerId != 0)
                {
                    bool committed = !hasUrgentThreat && prevAction == AgentActionType.ApproachPeer &&
                                     prevTargetId == bestApproachPeerId && prevCommit > 0;
                    double effectiveScore = bestApproachScore + (committed ? CommitmentBonus : 0d);
                    var candidate = new ActionScore(AgentActionType.ApproachPeer, bestApproachPeerId, effectiveScore,
                        committed ? DecisionReason.CommittedAction : DecisionReason.ApproachingPeerToTrade);
                    ConsiderCandidate(candidate, true, bestApproachPos, bestApproachOfferId, ref top1, ref top2, ref top3, ref scoreCount,
                        ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);
                }
            }

            // --- 9. Evaluate Explore (always feasible) ---
            double unknownNeedDrive = 0d;
            if (!hasKnownFood && (!EnableResourceCirculation || self.Inventory.Food == 0))
                unknownNeedDrive = Math.Max(unknownNeedDrive, self.Needs.Hunger * self.Weights.HungerWeight * 0.92d);
            if (!hasKnownRest)
                unknownNeedDrive = Math.Max(unknownNeedDrive, self.Needs.Fatigue * self.Weights.FatigueWeight * 0.80d);
            if (EnableResourceCirculation && !hasKnownFuel && self.Inventory.Fuel == 0)
                unknownNeedDrive = Math.Max(unknownNeedDrive, self.Needs.Fatigue * self.Weights.FatigueWeight * 0.55d);

            double curiosityDrive = self.Weights.Curiosity * 0.52d * (1.0d - 0.45d * self.Needs.Fatigue);
            double exploreBase = Math.Max(curiosityDrive, unknownNeedDrive);
            bool exploreCommitted = !hasUrgentThreat && prevAction == AgentActionType.Explore && prevCommit > 0;

            WorldPosition exploreTarget;
            if (hasExploreTarget && research?.Recovery.RepickExplore != true &&
                PerceptionSystem.DistanceSquared(self.Position, currentExploreTarget) > 9.0d &&
                EvaluateMovementDangerPenalty(self.Position, currentExploreTarget, exploreStep, bounds,
                    self.Weights, observation, memory) < 0.25d)
            {
                exploreTarget = currentExploreTarget;
            }
            else
            {
                exploreTarget = PickRiskAwareExploreWaypoint(
                    self.Position, exploreStep, bounds, worldSeed, self.Id, nextTick,
                    self.Weights, observation, memory);
            }

            double exploreDangerPenalty = EvaluateMovementDangerPenalty(
                self.Position, exploreTarget, exploreStep, bounds, self.Weights, observation, memory);
            double exploreScore = Math.Max(0d, exploreBase - exploreDangerPenalty) +
                                  (exploreCommitted ? CommitmentBonus * 0.6d : 0d);
            var exploreReason = unknownNeedDrive > curiosityDrive
                ? DecisionReason.ExploringUnknown
                : (exploreCommitted ? DecisionReason.CommittedAction : DecisionReason.CuriosityExplore);

            var exploreCandidate = new ActionScore(AgentActionType.Explore, 0, exploreScore, exploreReason);
            ConsiderCandidate(exploreCandidate, true, exploreTarget, 0, ref top1, ref top2, ref top3, ref scoreCount,
                ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);

            // --- 10. Evaluate Idle (always feasible) ---
            double idleScore = (1.0d - self.Needs.Hunger) * (1.0d - self.Needs.Fatigue) *
                               (1.0d - self.Weights.Curiosity * 0.85d) * 0.48d * self.Needs.PerceivedSafety;
            var idleCandidate = new ActionScore(AgentActionType.Idle, 0, idleScore, DecisionReason.LowNeedIdle);
            ConsiderCandidate(idleCandidate, false, self.Position, 0, ref top1, ref top2, ref top3, ref scoreCount,
                ref winner, ref hasWinner, ref winningTargetPos, ref hasWinningTarget, ref winningOfferId, research, hasUrgentThreat);

            // --- 11. Translate winning candidate into movement / intent ---
            WorldPosition desiredPosition = self.Position;
            bool nextHasExploreTarget = false;
            WorldPosition nextExploreTarget = default;

            switch (winner.Action)
            {
                case AgentActionType.SeekFood:
                case AgentActionType.SeekFuel:
                case AgentActionType.SeekRest:
                case AgentActionType.ApproachPeer:
                case AgentActionType.Flee:
                    desiredPosition = StepToward(self.Position, winningTargetPos, Pace(winner.Action), bounds);
                    break;

                case AgentActionType.Explore:
                    desiredPosition = StepToward(self.Position, exploreTarget, exploreStep, bounds);
                    nextHasExploreTarget = true;
                    nextExploreTarget = exploreTarget;
                    break;

                case AgentActionType.Eat:
                case AgentActionType.EatFromInventory:
                case AgentActionType.GatherFood:
                case AgentActionType.GatherFuel:
                case AgentActionType.Rest:
                case AgentActionType.Trade:
                case AgentActionType.Idle:
                default:
                    desiredPosition = self.Position;
                    break;
            }

            // --- 12. Decide whether to advertise a voluntary local barter offer (R3) ---
            bool wantsAdvertise = false;
            ResourceKind adOfferKind = ResourceKind.None;
            int adOfferQty = 0;
            ResourceKind adReqKind = ResourceKind.None;
            int adReqQty = 0;

            if (EnableResourceCirculation &&
                self.TradeCooldownTicks == 0 &&
                winner.Action != AgentActionType.Flee &&
                winner.Action != AgentActionType.Trade &&
                !hasUrgentThreat)
            {
                if (self.Inventory.Food >= 2 && self.Inventory.Fuel <= 1 &&
                    EvaluateOfferNetUtility(self, ResourceKind.Food, 1, ResourceKind.Fuel, 1) > MinTradeGainThreshold)
                {
                    wantsAdvertise = true;
                    adOfferKind = ResourceKind.Food;
                    adOfferQty = 1;
                    adReqKind = ResourceKind.Fuel;
                    adReqQty = 1;
                }
                else if (self.Inventory.Fuel >= 2 && self.Inventory.Food <= 1 &&
                    EvaluateOfferNetUtility(self, ResourceKind.Fuel, 1, ResourceKind.Food, 1) > MinTradeGainThreshold)
                {
                    wantsAdvertise = true;
                    adOfferKind = ResourceKind.Fuel;
                    adOfferQty = 1;
                    adReqKind = ResourceKind.Food;
                    adReqQty = 1;
                }
            }

            int nextCommitment;
            if (winner.Action == AgentActionType.Idle || winner.Action == AgentActionType.Trade ||
                winner.Action == AgentActionType.EatFromInventory)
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
                summary,
                acceptedOfferId: winner.Action == AgentActionType.Trade ? winningOfferId : 0,
                wantsAdvertiseOffer: wantsAdvertise,
                advertiseOfferKind: adOfferKind,
                advertiseOfferQuantity: adOfferQty,
                advertiseRequestKind: adReqKind,
                advertiseRequestQuantity: adReqQty,
                refusedOfferId: refusedOfferId,
                refusedPeerId: refusedPeerId);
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
            long offerId,
            ref ActionScore top1,
            ref ActionScore top2,
            ref ActionScore top3,
            ref int scoreCount,
            ref ActionScore winner,
            ref bool hasWinner,
            ref WorldPosition winningTargetPos,
            ref bool hasWinningTarget,
            ref long winningOfferId,
            ResearchResident research,
            bool urgent)
        {
            if (research != null)
                candidate = research.Arbitrate(candidate, urgent);
            if (!hasWinner || IsBetter(candidate, winner))
            {
                winner = candidate;
                hasWinner = true;
                winningTargetPos = targetPos;
                hasWinningTarget = hasTargetPos;
                winningOfferId = offerId;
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
                case AgentActionType.Flee: return 12;
                case AgentActionType.EatFromInventory: return 11;
                case AgentActionType.Eat: return 10;
                case AgentActionType.Trade: return 9;
                case AgentActionType.GatherFood: return 8;
                case AgentActionType.GatherFuel: return 7;
                case AgentActionType.Rest: return 6;
                case AgentActionType.SeekFood: return 5;
                case AgentActionType.SeekFuel: return 4;
                case AgentActionType.ApproachPeer: return 3;
                case AgentActionType.SeekRest: return 2;
                case AgentActionType.Explore: return 1;
                case AgentActionType.Idle: return 0;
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
