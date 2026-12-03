using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Simulation.Core
{
    public enum HelpKind { RequestFood, OfferFood }
    public readonly struct HelpOffer
    {
        internal HelpOffer(long id, int sender, int recipient, HelpKind kind, long created, long expires)
        {
            Id = id;
            Sender = sender;
            Recipient = recipient;
            Kind = kind;
            Created = created;
            Expires = expires;
        }
        public long Id { get; }
        public int Sender { get; }
        public int Recipient { get; }
        public HelpKind Kind { get; }
        public long Created { get; }
        public long Expires { get; }
    }

    public sealed partial class SimulationWorld
    {
        private const long HelpLifespan = 24;
        private const long HelpCooldown = 45;
        private readonly SortedDictionary<int, HelpOffer> helpOffers = new SortedDictionary<int, HelpOffer>();
        private readonly Dictionary<int, long> helpReadyAt = new Dictionary<int, long>();
        private readonly List<int> resolvedHelp = new List<int>();
        private long nextHelpId;
        private (PlayerCommand Kind, int Target, long Offer) playerHelpCommand;

        public string SocialFeedback { get; private set; } = "";

        public bool CommunicateHelp(HelpKind kind, int target) => kind switch
        {
            HelpKind.RequestFood => QueuePlayerCommand(PlayerCommand.RequestHelp, target),
            HelpKind.OfferFood => QueuePlayerCommand(PlayerCommand.OfferHelp, target),
            _ => false
        };

        public HelpOffer GetIncomingHelp(int peer)
        {
            if (!SocialEnabled || !IsTravelerPresent || NearbyPeer(peer, Player.Position) < 0 ||
                !helpOffers.TryGetValue(peer, out var offer) || offer.Recipient != HumanPlayerId ||
                offer.Expires <= Tick)
                return default;
            return offer;
        }

        public bool ReplyToHelp(int peer, long offerId, bool accept) =>
            QueuePlayerCommand(accept ? PlayerCommand.AcceptHelp : PlayerCommand.RefuseHelp, peer, offerId);

        private static bool IsHelpCommand(PlayerCommand command) =>
            command >= PlayerCommand.RequestHelp && command <= PlayerCommand.RefuseHelp;

        private bool CanCommunicate(int sender, long tick) => !helpOffers.ContainsKey(sender) &&
            (!helpReadyAt.TryGetValue(sender, out long ready) || tick >= ready);

        private void Communicate(int sender, int recipient, HelpKind kind, long tick)
        {
            helpOffers.Add(sender, new HelpOffer(++nextHelpId, sender, recipient, kind, tick, tick + HelpLifespan));
            helpReadyAt[sender] = tick + HelpCooldown;
        }

        private bool SuggestHelpRequest(AgentState self, AgentIntent intent, long tick, ResearchResident research)
        {
            if (!SocialEnabled || self.Id == HumanPlayerId || self.Needs.Hunger < 0.54 ||
                self.Inventory.Food != 0 || self.Inventory.RemainingCapacity == 0 ||
                !CanPauseForHelp(intent) || self.Needs.PerceivedSafety < 0.50 ||
                !CanCommunicate(self.Id, tick))
                return false;

            PeerObservation candidate = default;
            double preference = 0;
            foreach (var peer in observationBuffer.VisiblePeers)
            {
                if (!Within(self.Position, peer.Position, AuthoritativeBarterRange) || !PeerReachable(self.Id, peer.PeerId))
                    continue;
                var relationship = FindRelationship(self.Id, peer.PeerId);
                double value = SocialInfluence ? relationship?.Preference ?? 0 : 0;
                if (research != null)
                {
                    double adjustment = 0;
                    long evidenceTick = 0, evidenceId = 0;
                    if (research.Adaptive && relationship != null)
                    {
                        // Reuse the actual directed episodes. Refusals are recent contrary evidence,
                        // and are superseded by a later cooperative outcome.
                        for (int i = relationship.Evidence.Count - 1; i >= 0; --i)
                        {
                            var experience = relationship.Evidence[i];
                            if (tick - experience.Tick > 600 || experience.Outcome == SocialExperience.Help ||
                                experience.Outcome == SocialExperience.Exchange)
                                break;
                            if (experience.Outcome == SocialExperience.Declined)
                            {
                                adjustment -= 0.045;
                                if (evidenceId == 0)
                                {
                                    evidenceTick = experience.Tick;
                                    evidenceId = experience.EventId;
                                }
                            }
                        }
                    }
                    value += adjustment;
                    research.Record(new CognitiveScore(AgentActionType.Idle, peer.PeerId,
                        "Help target preference (must exceed zero)", value, adjustment, evidenceTick, evidenceId));
                }
                if (value > preference || (value > 0 && value == preference && peer.PeerId < candidate.PeerId))
                {
                    preference = value;
                    candidate = peer;
                }
            }
            if (candidate.PeerId == 0)
                return false;
            Communicate(self.Id, candidate.PeerId, HelpKind.RequestFood, tick);
            research?.RecordHelpRequest(nextHelpId, candidate.PeerId);
            return true;
        }

        private (long Id, bool Accept) ApplyPlayerHelpCommand(long tick)
        {
            var input = playerHelpCommand;
            playerHelpCommand = default;
            if (input.Kind == PlayerCommand.None)
                return default;

            int playerIndex = FindAgentIndex(HumanPlayerId);
            if (NearbyPeer(input.Target, agents[playerIndex].Position) < 0 || tradedThisTickScratch[playerIndex])
            {
                RecordPlayer(tick, input, "Help unavailable: check range or another exchange.");
                return default;
            }
            if (input.Kind == PlayerCommand.AcceptHelp || input.Kind == PlayerCommand.RefuseHelp)
            {
                if (helpOffers.TryGetValue(input.Target, out var offer) && offer.Id == input.Offer &&
                    offer.Recipient == HumanPlayerId && offer.Created < tick && offer.Expires > tick)
                    return (offer.Id, input.Kind == PlayerCommand.AcceptHelp);
                RecordPlayer(tick, input, "Help expired or changed.");
                return default;
            }

            bool gift = input.Kind == PlayerCommand.OfferHelp;
            var inventory = workingInventoriesScratch[playerIndex];
            if (!CanCommunicate(HumanPlayerId, tick) || (gift ? inventory.Food == 0 : !inventory.CanAdd(1)))
            {
                RecordPlayer(tick, input, "Help unavailable: check stock, capacity, or cooldown.");
                return default;
            }

            Communicate(HumanPlayerId, input.Target, gift ? HelpKind.OfferFood : HelpKind.RequestFood, tick);
            SocialFeedback = gift ? "Offered one food." : "Asked for one food.";
            RecordPlayer(tick, input, SocialFeedback);
            return default;
        }

        private void ResolveHelp(long tick, AgentNeeds[] needs, (long Id, bool Accept) reply)
        {
            resolvedHelp.Clear();
            // Sorted by sender ID. A newly sent offer cannot resolve until a later tick.
            foreach (var item in helpOffers)
            {
                var offer = item.Value;
                int sender = FindAgentIndex(offer.Sender);
                int recipient = FindAgentIndex(offer.Recipient);
                if (offer.Created >= tick)
                    continue;
                if (sender < 0 || recipient < 0 || offer.Expires <= tick ||
                    !Within(agents[sender].Position, agents[recipient].Position, AuthoritativeBarterRange) ||
                    !PeerReachable(offer.Sender, offer.Recipient))
                {
                    RecordResearchHelp(offer, tick, CognitiveOutcome.NotObserved, false);
                    FinishHelp(offer, "Help request or offer expired or moved out of range.");
                    continue;
                }

                bool humanRecipient = offer.Recipient == HumanPlayerId;
                if (humanRecipient && reply.Id != offer.Id)
                    continue;

                bool gift = offer.Kind == HelpKind.OfferFood;
                int donor = gift ? sender : recipient;
                int receiver = gift ? recipient : sender;
                bool urgent = intentScratch[sender].Action == AgentActionType.Flee ||
                    intentScratch[recipient].Action == AgentActionType.Flee;
                double preference = SocialInfluence
                    ? FindRelationship(offer.Recipient, offer.Sender)?.Preference ?? 0 : 0;
                var willing = humanRecipient ? reply.Accept : gift
                    ? AcceptGift(needs[recipient], preference)
                    : WillGive(agents[recipient], workingInventoriesScratch[recipient], needs[recipient], preference);

                if (urgent)
                {
                    RecordResearchHelp(offer, tick, CognitiveOutcome.Interrupted, true);
                    FinishHelp(offer, "Danger interrupted help.");
                    continue;
                }

                // A participant can interrupt exploration or a peer approach, but cannot do
                // help alongside movement, player work, or a committed NPC task. Barter runs first.
                bool busy = !CanSettleHelp(sender) || !CanSettleHelp(recipient) ||
                    tradedThisTickScratch[donor] || tradedThisTickScratch[receiver];
                if (busy && !(humanRecipient && !reply.Accept))
                {
                    if (humanRecipient)
                        FinishHelp(offer, "Help could not transfer: participant busy or another exchange.");
                    continue;
                }

                if (!busy)
                {
                    intentScratch[sender] = HoldForHelp(agents[sender], intentScratch[sender]);
                    intentScratch[recipient] = HoldForHelp(agents[recipient], intentScratch[recipient]);
                }
                if (!willing)
                {
                    ObservePair(offer.Sender, offer.Recipient, tick, offer.Id, SocialExperience.Declined);
                    RecordResearchHelp(offer, tick, CognitiveOutcome.Refused, true);
                    FinishHelp(offer, "Help declined.");
                }
                else if (workingInventoriesScratch[donor].Food == 0 || !workingInventoriesScratch[receiver].CanAdd(1))
                {
                    RecordResearchHelp(offer, tick, CognitiveOutcome.Failed, true);
                    FinishHelp(offer, "Help could not transfer: stock or capacity.");
                }
                else
                {
                    workingInventoriesScratch[donor] = workingInventoriesScratch[donor].WithDelta(ResourceKind.Food, -1);
                    workingInventoriesScratch[receiver] = workingInventoriesScratch[receiver].WithDelta(ResourceKind.Food, 1);
                    tradedThisTickScratch[donor] = tradedThisTickScratch[receiver] = true;
                    ObservePair(offer.Sender, offer.Recipient, tick, offer.Id, SocialExperience.Help);
                    RecordResearchHelp(offer, tick, CognitiveOutcome.Success, true);
                    FinishHelp(offer, "Help accepted: one food transferred.");
                }
            }

            foreach (int sender in resolvedHelp)
                helpOffers.Remove(sender);
        }

        private bool CanSettleHelp(int index) => agents[index].Id == HumanPlayerId
            ? playerAction.Kind == PlayerCommand.None && intentScratch[index].Action == AgentActionType.Idle
            : CanPauseForHelp(intentScratch[index]);

        private static bool CanPauseForHelp(AgentIntent intent) =>
            intent.Action == AgentActionType.Idle || intent.Action == AgentActionType.Explore ||
            intent.Action == AgentActionType.ApproachPeer;

        private static AgentIntent HoldForHelp(AgentState agent, AgentIntent intent) =>
            new AgentIntent(AgentActionType.Idle, 0, agent.Position, intent.HasExploreTarget, intent.ExploreTarget,
                intent.Decision);

        private void FinishHelp(HelpOffer offer, string result)
        {
            resolvedHelp.Add(offer.Sender);
            if (offer.Sender == HumanPlayerId || offer.Recipient == HumanPlayerId)
                SocialFeedback = result;
        }

        private static bool AcceptGift(AgentNeeds needs, double preference) =>
            needs.PerceivedSafety >= 0.48 && (needs.Hunger >= 0.22 || preference >= 0.065);

        private static bool WillGive(AgentState self, AgentInventory inventory, AgentNeeds needs, double preference)
        {
            if (needs.PerceivedSafety < 0.60 || needs.Hunger >= 0.37 || inventory.Food < 2)
                return false;

            double willingness = preference + (1 - self.Weights.HungerWeight / 3) * 0.095 +
                Math.Min(4, inventory.Food - 2) * 0.045 - needs.Hunger * 0.10;
            return willingness >= 0.14;
        }

        private void CancelTravelerHelp()
        {
            foreach (var item in helpOffers.Where(entry => entry.Value.Sender == HumanPlayerId ||
                entry.Value.Recipient == HumanPlayerId).ToArray())
                helpOffers.Remove(item.Key);
            playerHelpCommand = default;
            SocialFeedback = "";
        }

        private void ResetSocialState()
        {
            relationships.Clear();
            tradeRefusals.Clear();
            helpOffers.Clear();
            helpReadyAt.Clear();
            nextHelpId = 0;
            playerHelpCommand = default;
            SocialFeedback = "";
        }
    }
}
