using System;
using System.Collections.Generic;

namespace Game.Simulation.Core
{
    public enum PlayerCommand
    {
        None, GatherFood, GatherFuel, Eat, Rest, ProposeFood, ProposeFuel, Accept, Refuse, Cancel, Move,
        RequestHelp, OfferHelp, AcceptHelp, RefuseHelp
    }

    public sealed partial class SimulationWorld
    {
        private const int ActionTicks = 10;
        private readonly Queue<(long Tick, PlayerCommand Command, int Target, long Offer, string Outcome)> playerEvents =
            new Queue<(long, PlayerCommand, int, long, string)>();
        private WorldPosition playerMovement;
        private WorldPosition previousMovement;
        private (PlayerCommand Kind, int Target, long Offer) playerInput;
        private (PlayerCommand Kind, int Target, long Offer) playerAction;
        private long actionEnd;
        private int intendedPeer;
        private bool withdrawOffer;
        private bool completingAction;
        private string playerFeedback;

        public int HumanPlayerId { get; private set; }
        public AgentState Player => absentTraveler ?? (HumanPlayerId != 0
            ? agents[FindAgentIndex(HumanPlayerId)] : throw new InvalidOperationException("No human player."));
        public int PlayerActionTicksRemaining => (int)Math.Max(0, actionEnd - Tick);
        public bool PlayerSettlementResting => IsSettlement && playerAction.Kind == PlayerCommand.Rest;
        public string PlayerFeedback => playerFeedback;
        public IReadOnlyList<(long Tick, PlayerCommand Command, int Target, long Offer, string Outcome)> GetPlayerHistory() =>
            playerEvents.ToArray();

        public static SimulationWorld CreatePlayable(int seed = 42, int npcCount = InitialAgentCount)
        {
            var world = CreateRenewable(seed, npcCount);
            world.HumanPlayerId = checked(npcCount + 1);
            world.ResetPlayer();
            return world;
        }

        private void ResetPlayer(WorldPosition? spawn = null)
        {
            absentTraveler = null;
            absentMemory = null;
            formerTravelerIndex = 0;
            RegisterAgent(HumanPlayerId, spawn ?? new WorldPosition(28, 27), new AgentNeeds(0.45, 0.4, 1),
                AgentWeights.Default, PerceptionSystem.DefaultPerceptionRadius, new AgentInventory(1, 1), AgentSkills.Default);
            playerMovement = previousMovement = default;
            playerInput = playerAction = default;
            actionEnd = intendedPeer = 0;
            withdrawOffer = completingAction = false;
            playerEvents.Clear();
            playerFeedback = "Walk to a site or NPC.";
        }

        public void SetPlayerMovement(WorldPosition tickDisplacement)
        {
            if (IsTravelerPresent)
                playerMovement = tickDisplacement;
        }

        public bool QueuePlayerCommand(PlayerCommand command, int target = 0, long offer = 0)
        {
            // One command crosses the tick boundary. The first wins unless Cancel replaces it.
            if (!IsTravelerPresent ||
                (!(command > PlayerCommand.None && command <= PlayerCommand.Cancel) &&
                 !(SocialEnabled && IsHelpCommand(command))) ||
                (playerInput.Kind != PlayerCommand.None && command != PlayerCommand.Cancel))
                return false;
            playerInput = (command, target, offer);
            return true;
        }

        public TradeOffer GetNearbyOffer(int npcId)
        {
            if (!IsTravelerPresent)
                return TradeOffer.None;
            int index = NearbyPeer(npcId, Player.Position);
            if (index < 0)
                return TradeOffer.None;
            var offer = agents[index].ActiveOffer;
            return offer.IsExpiredAt(Tick) ? TradeOffer.None : offer;
        }

        private int NearbyPeer(int id, WorldPosition position)
        {
            int index = id == HumanPlayerId ? -1 : FindAgentIndex(id);
            return index >= 0 && Within(position, agents[index].Position, AuthoritativeBarterRange) &&
                PeerReachable(HumanPlayerId, id) ? index : -1;
        }

        private AgentIntent DecidePlayer(AgentState self, long tick)
        {
            var input = playerInput;
            playerInput = default;
            playerHelpCommand = default;
            completingAction = false;
            withdrawOffer = false;
            var position = self.Position;
            var idle = PlayerIntent(AgentActionType.Idle, 0, position);
            bool moving = !playerMovement.Equals(default(WorldPosition));
            if (!playerMovement.Equals(previousMovement))
            {
                previousMovement = playerMovement;
                LogPlayer(tick, (PlayerCommand.Move, 0, 0),
                    FormattableString.Invariant($"Movement input ({playerMovement.X:R}, {playerMovement.Y:R})."));
            }
            if (moving || input.Kind == PlayerCommand.Cancel)
            {
                if (playerAction.Kind != PlayerCommand.None)
                    RecordPlayer(tick, playerAction, "Action cancelled.");
                playerAction = default;
                actionEnd = 0;
                if (input.Kind == PlayerCommand.Cancel && self.ActiveOffer.IsValid)
                {
                    withdrawOffer = true;
                    RecordPlayer(tick, input, "Offer withdrawn.");
                }
                if (moving)
                {
                    // Clamp components before addition so even extreme finite input stays finite.
                    double limit = AuthoritativeMaxMoveSpeedPerTick;
                    var desired = new WorldPosition(position.X + Math.Clamp(playerMovement.X, -limit, limit),
                        position.Y + Math.Clamp(playerMovement.Y, -limit, limit));
                    if (input.Kind != PlayerCommand.None && input.Kind != PlayerCommand.Cancel)
                        RecordPlayer(tick, input, "Stop moving before interacting.");
                    return PlayerIntent(AgentActionType.Explore, 0, desired);
                }
                return idle;
            }

            if (IsHelpCommand(input.Kind))
            {
                if (playerAction.Kind == PlayerCommand.None)
                {
                    playerHelpCommand = input;
                    return idle;
                }
                RecordPlayer(tick, input, "Finish or cancel the current action.");
                input = default;
            }

            if (input.Kind >= PlayerCommand.ProposeFood)
            {
                if (playerAction.Kind != PlayerCommand.None)
                {
                    RecordPlayer(tick, input, "Finish or cancel the current action.");
                    return idle;
                }

                int peer = NearbyPeer(input.Target, position);
                if (peer < 0)
                {
                    RecordPlayer(tick, input, "NPC out of barter range.");
                    return idle;
                }

                if (input.Kind == PlayerCommand.Accept || input.Kind == PlayerCommand.Refuse)
                {
                    if (input.Kind == PlayerCommand.Accept && self.TradeCooldownTicks > 0)
                    {
                        RecordPlayer(tick, input, "Wait for the trade cooldown.");
                        return idle;
                    }
                    var offer = agents[peer].ActiveOffer;
                    if (!offer.IsValid || offer.OfferId != input.Offer || offer.IsExpiredAt(tick))
                    {
                        RecordPlayer(tick, input, "Offer expired or changed.");
                        return idle;
                    }
                    if (input.Kind == PlayerCommand.Refuse)
                    {
                        if (SocialEnabled)
                            ObserveTradeRefusal(offer.ProposerId, HumanPlayerId, tick, offer.OfferId, SocialExperience.Declined);
                        RecordPlayer(tick, input, "You declined the offer.");
                        return idle;
                    }
                    RecordPlayer(tick, input, "Accept requested.");
                    return new AgentIntent(AgentActionType.Trade, input.Target, position, false, default,
                        AgentDecisionSummary.Empty, acceptedOfferId: offer.OfferId);
                }

                var give = input.Kind == PlayerCommand.ProposeFood ? ResourceKind.Food : ResourceKind.Fuel;
                var want = give == ResourceKind.Food ? ResourceKind.Fuel : ResourceKind.Food;
                if (self.TradeCooldownTicks > 0 || !self.Inventory.CanSwap(give, 1, want, 1))
                {
                    RecordPlayer(tick, input, "Cannot offer: check stock and trade cooldown.");
                    return idle;
                }
                intendedPeer = input.Target;
                withdrawOffer = true;
                RecordPlayer(tick, input, "Offer proposed. Waiting for NPC consent.");
                return new AgentIntent(AgentActionType.Idle, 0, position, false, default,
                    AgentDecisionSummary.Empty, wantsAdvertiseOffer: true, advertiseOfferKind: give,
                    advertiseOfferQuantity: 1, advertiseRequestKind: want, advertiseRequestQuantity: 1);
            }

            if (input.Kind != PlayerCommand.None)
            {
                if (playerAction.Kind != PlayerCommand.None)
                    RecordPlayer(tick, input, "Finish or cancel the current action.");
                else
                {
                    playerAction = input;
                    actionEnd = PlayerSettlementResting ? 0 : tick + ActionTicks - 1;
                    RecordPlayer(tick, input, "Action started.");
                }
            }
            if (playerAction.Kind == PlayerCommand.None)
                return idle;

            var action = ValidatePlayerAction(self, playerAction.Kind, playerAction.Target);
            if (action == AgentActionType.Idle)
            {
                RecordPlayer(tick, playerAction, "Unavailable: check range, stock, or capacity.");
                playerAction = default;
                actionEnd = 0;
                return idle;
            }

            completingAction = PlayerSettlementResting ? self.Needs.Fatigue <= 0.04 : tick == actionEnd;
            return completingAction || action == AgentActionType.Rest
                ? PlayerIntent(action, playerAction.Target, position) : idle;
        }

        private AgentActionType ValidatePlayerAction(AgentState self, PlayerCommand command, int id)
        {
            if (command == PlayerCommand.Eat && self.Inventory.Food > 0)
                return AgentActionType.EatFromInventory;
            if (command == PlayerCommand.Rest)
            {
                int index = FindRestIndex(restLocations, id);
                if (index >= 0 && Within(self.Position, restLocations[index].Position, restLocations[index].Radius) &&
                    CanInteractInSettlement(self.Id, WorldEntityKind.Rest, id, restLocations[index].Radius))
                    return AgentActionType.Rest;
            }
            if (command == PlayerCommand.GatherFood && self.Inventory.RemainingCapacity > 0)
            {
                int index = FindFoodIndex(foodSources, id);
                if (index >= 0 && !foodSources[index].IsDepleted && !IsDisabled(ResourceKind.Food, id) &&
                    Within(self.Position, foodSources[index].Position, AuthoritativeInteractionRange) &&
                    CanInteractInSettlement(self.Id, WorldEntityKind.Food, id, AuthoritativeInteractionRange))
                    return AgentActionType.GatherFood;
            }
            if (command == PlayerCommand.GatherFuel && self.Inventory.RemainingCapacity > 0)
            {
                int index = FindFuelIndex(fuelSources, id);
                if (index >= 0 && !fuelSources[index].IsDepleted && !IsDisabled(ResourceKind.Fuel, id) &&
                    Within(self.Position, fuelSources[index].Position, AuthoritativeInteractionRange) &&
                    CanInteractInSettlement(self.Id, WorldEntityKind.Fuel, id, AuthoritativeInteractionRange))
                    return AgentActionType.GatherFuel;
            }
            return AgentActionType.Idle;
        }

        private void FinishPlayerTick(long tick)
        {
            if (Player.ActiveOffer.IsValid && Player.ActiveOffer.IsExpiredAt(tick) && !withdrawOffer)
                RecordPlayer(tick, (Player.ActiveOffer.OfferedKind == ResourceKind.Food
                    ? PlayerCommand.ProposeFood : PlayerCommand.ProposeFuel, intendedPeer, Player.ActiveOffer.OfferId),
                    "Offer expired.");
            if (completingAction)
            {
                bool success = playerAction.Kind switch
                {
                    PlayerCommand.GatherFood or PlayerCommand.GatherFuel =>
                        gatheredThisTickScratch[FindAgentIndex(HumanPlayerId)],
                    _ => true
                };
                RecordPlayer(tick, playerAction, success ? "Action complete." : "Another agent took the available stock.");
                playerAction = default;
                actionEnd = 0;
            }
        }

        private void RecordPlayerTrade(TradeRecord record)
        {
            if (record.ProposerId != HumanPlayerId && record.ResponderId != HumanPlayerId)
                return;
            var command = record.ProposerId == HumanPlayerId
                ? (record.OfferedKind == ResourceKind.Food ? PlayerCommand.ProposeFood : PlayerCommand.ProposeFuel)
                : PlayerCommand.Accept;
            int peer = record.ProposerId == HumanPlayerId ? record.ResponderId : record.ProposerId;
            RecordPlayer(record.Tick, (command, peer, record.OfferId),
                record.Accepted ? "Trade complete." : $"Trade declined: {record.Reason}");
        }

        private void RecordPlayer(long tick, (PlayerCommand Kind, int Target, long Offer) command, string outcome)
        {
            playerFeedback = outcome;
            LogPlayer(tick, command, outcome);
        }

        private void LogPlayer(long tick, (PlayerCommand Kind, int Target, long Offer) command, string outcome)
        {
            if (playerEvents.Count == 32)
                playerEvents.Dequeue();
            playerEvents.Enqueue((tick, command.Kind, command.Target, command.Offer, outcome));
        }

        private static bool Within(WorldPosition origin, WorldPosition target, double range) =>
            PerceptionSystem.DistanceSquared(origin, target) <= range * range;

        private static AgentIntent PlayerIntent(AgentActionType action, int target, WorldPosition position) =>
            new AgentIntent(action, target, position, false, default, AgentDecisionSummary.Empty);
    }
}

