using System;
using System.Linq;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        private AgentState? absentTraveler;
        private AgentMemory absentMemory;
        private int formerTravelerIndex;

        public bool IsTravelerPresent => HumanPlayerId != 0 && !absentTraveler.HasValue;

        public bool TryDepart(out string feedback)
        {
            if (!IsTravelerPresent)
            {
                feedback = "Traveler is already absent.";
                return false;
            }

            if (!playerMovement.Equals(default(WorldPosition)) || playerAction.Kind != PlayerCommand.None ||
                playerInput.Kind != PlayerCommand.None)
            {
                feedback = "Stop and finish or cancel the current action before leaving.";
                return false;
            }

            int index = FindAgentIndex(HumanPlayerId);
            var player = agents[index];
            absentTraveler = new AgentState(player.Id, player.Position, player.Needs, player.Weights,
                AgentActionType.Idle, player.PerceptionRadius, AgentDecisionSummary.Empty, player.MemoryCount,
                player.Inventory, player.Skills, TradeOffer.None, player.LastTradeReason, player.TradeCooldownTicks);
            absentMemory = memories[index];
            settlement?.SetAbsent(HumanPlayerId);
            formerTravelerIndex = index;
            agents = RemoveAt(agents, index);
            memories = RemoveAt(memories, index);
            hasExploreTarget = RemoveAt(hasExploreTarget, index);
            exploreTargets = RemoveAt(exploreTargets, index);
            lastRefusedOfferId = RemoveAt(lastRefusedOfferId, index);
            tradeRefusals.Remove(HumanPlayerId);
            intendedPeer = 0;
            previousMovement = default;
            withdrawOffer = completingAction = false;
            if (SocialEnabled)
                CancelTravelerHelp();
            playerFeedback = feedback = "Traveler departed. Host continues.";
            return true;
        }

        public bool TryReturn(out string feedback)
        {
            if (!absentTraveler.HasValue)
            {
                feedback = "Traveler is already present.";
                return false;
            }

            var traveler = absentTraveler.Value;
            if (!IsWorldPosition(traveler.Position) || FindAgentIndex(traveler.Id) >= 0 ||
                (settlement != null && !settlement.CanReturn(HumanPlayerId)))
            {
                feedback = "The original return location or identity is invalid.";
                return false;
            }

            int index = formerTravelerIndex;
            agents = InsertAt(agents, index, traveler);
            memories = InsertAt(memories, index, absentMemory);
            hasExploreTarget = InsertAt(hasExploreTarget, index, false);
            exploreTargets = InsertAt(exploreTargets, index, default);
            lastRefusedOfferId = InsertAt(lastRefusedOfferId, index, 0L);
            absentTraveler = null;
            settlement?.SetAbsent(0);
            absentMemory = null;
            formerTravelerIndex = 0;
            playerFeedback = feedback = "Traveler returned.";
            return true;
        }

        private bool IsWorldPosition(WorldPosition p) =>
            p.X >= 0 && p.X <= WorldWidth && p.Y >= 0 && p.Y <= WorldHeight;

        private static T[] RemoveAt<T>(T[] source, int index) =>
            source.Take(index).Concat(source.Skip(index + 1)).ToArray();

        private static T[] InsertAt<T>(T[] source, int index, T value) =>
            source.Take(index).Append(value).Concat(source.Skip(index)).ToArray();
    }
}
