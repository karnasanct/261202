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
        private long humanReplyId;
        private bool humanReplyAccept;

        public string SocialFeedback { get; private set; } = "";

        public bool CommunicateHelp(HelpKind kind, int target)
        {
            if (!SocialEnabled || !IsTravelerPresent || (kind != HelpKind.RequestFood && kind != HelpKind.OfferFood))
                return false;
            if (NearbyPeer(target, Player.Position) < 0 || !CanCommunicate(HumanPlayerId, Tick))
            {
                SocialFeedback = "Help unavailable: check range or wait for cooldown.";
                return false;
            }
            if (kind == HelpKind.OfferFood && Player.Inventory.Food == 0)
            {
                SocialFeedback = "No food to offer.";
                return false;
            }
            Communicate(HumanPlayerId, target, kind, Tick);
            SocialFeedback = kind == HelpKind.RequestFood ? "Asked for one food." : "Offered one food.";
            return true;
        }

        public HelpOffer GetIncomingHelp(int peer)
        {
            if (!SocialEnabled || !IsTravelerPresent || NearbyPeer(peer, Player.Position) < 0 ||
                !helpOffers.TryGetValue(peer, out var offer) || offer.Recipient != HumanPlayerId ||
                offer.Expires <= Tick)
                return default;
            return offer;
        }

        public bool ReplyToHelp(int peer, long offerId, bool accept)
        {
            if (offerId <= 0 || GetIncomingHelp(peer).Id != offerId || humanReplyId != 0)
                return false;
            humanReplyId = offerId;
            humanReplyAccept = accept;
            return true;
        }

        private bool CanCommunicate(int sender, long tick) => !helpOffers.ContainsKey(sender) &&
            (!helpReadyAt.TryGetValue(sender, out long ready) || tick >= ready);

        private void Communicate(int sender, int recipient, HelpKind kind, long tick)
        {
            helpOffers.Add(sender, new HelpOffer(++nextHelpId, sender, recipient, kind, tick, tick + HelpLifespan));
            helpReadyAt[sender] = tick + HelpCooldown;
        }

        private void SuggestHelpRequest(AgentState self, AgentIntent intent, long tick)
        {
            if (!SocialEnabled || self.Id == HumanPlayerId || self.Needs.Hunger < 0.54 ||
                self.Inventory.Food != 0 || self.Inventory.RemainingCapacity == 0 ||
                intent.Action == AgentActionType.Flee || self.Needs.PerceivedSafety < 0.50 ||
                !CanCommunicate(self.Id, tick))
                return;

            PeerObservation candidate = default;
            double preference = 0;
            foreach (var peer in observationBuffer.VisiblePeers)
            {
                if (!Within(self.Position, peer.Position, AuthoritativeBarterRange))
                    continue;
                var relationship = FindRelationship(self.Id, peer.PeerId);
                double value = SocialInfluence ? relationship?.Preference ?? 0 : 0;
                if (value > preference || (value > 0 && value == preference && peer.PeerId < candidate.PeerId))
                {
                    preference = value;
                    candidate = peer;
                }
            }
            if (candidate.PeerId != 0)
                Communicate(self.Id, candidate.PeerId, HelpKind.RequestFood, tick);
        }

        private void ResolveHelp(long tick, AgentNeeds[] needs)
        {
            resolvedHelp.Clear();
            foreach (var item in helpOffers)
            {
                var offer = item.Value;
                int sender = FindAgentIndex(offer.Sender);
                int recipient = FindAgentIndex(offer.Recipient);
                if (offer.Created >= tick)
                    continue;
                if (sender < 0 || recipient < 0 || offer.Expires <= tick ||
                    !Within(agents[sender].Position, agents[recipient].Position, AuthoritativeBarterRange))
                {
                    FinishHelp(offer, "Help request or offer expired or moved out of range.");
                    continue;
                }

                bool humanRecipient = offer.Recipient == HumanPlayerId;
                if (humanRecipient && humanReplyId != offer.Id)
                    continue;

                bool gift = offer.Kind == HelpKind.OfferFood;
                int donor = gift ? sender : recipient;
                int receiver = gift ? recipient : sender;
                bool urgent = intentScratch[sender].Action == AgentActionType.Flee ||
                    intentScratch[recipient].Action == AgentActionType.Flee;
                double preference = SocialInfluence
                    ? FindRelationship(offer.Recipient, offer.Sender)?.Preference ?? 0 : 0;
                var willing = humanRecipient ? humanReplyAccept : gift
                    ? AcceptGift(needs[recipient], preference)
                    : WillGive(agents[recipient], workingInventoriesScratch[recipient], needs[recipient], preference);

                if (urgent)
                {
                    FinishHelp(offer, "Danger interrupted help.");
                }
                else if (!willing)
                {
                    ObservePair(offer.Sender, offer.Recipient, tick, offer.Id, SocialExperience.Declined, helpChannel: true);
                    FinishHelp(offer, "Help declined.");
                }
                else if (tradedThisTickScratch[donor] || tradedThisTickScratch[receiver] ||
                    workingInventoriesScratch[donor].Food == 0 || !workingInventoriesScratch[receiver].CanAdd(1))
                {
                    FinishHelp(offer, "Help could not transfer: stock, capacity, or another exchange.");
                }
                else
                {
                    workingInventoriesScratch[donor] = workingInventoriesScratch[donor].WithDelta(ResourceKind.Food, -1);
                    workingInventoriesScratch[receiver] = workingInventoriesScratch[receiver].WithDelta(ResourceKind.Food, 1);
                    tradedThisTickScratch[donor] = tradedThisTickScratch[receiver] = true;
                    ObservePair(offer.Sender, offer.Recipient, tick, offer.Id, SocialExperience.Help, helpChannel: true);
                    FinishHelp(offer, "Help accepted: one food transferred.");
                }
            }

            foreach (int sender in resolvedHelp)
                helpOffers.Remove(sender);
            humanReplyId = 0;
            humanReplyAccept = false;
        }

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
            humanReplyId = 0;
            humanReplyAccept = false;
            SocialFeedback = "";
        }

        private void ResetSocialState()
        {
            relationships.Clear();
            helpOffers.Clear();
            helpReadyAt.Clear();
            nextHelpId = humanReplyId = 0;
            humanReplyAccept = false;
            SocialFeedback = "";
        }
    }
}
