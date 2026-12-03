using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Simulation.Core
{
    public enum SocialExperience { Exchange, Help, Declined, Unfulfilled }

    public readonly struct SocialEvidence
    {
        public SocialEvidence(long tick, long eventId, SocialExperience outcome)
        {
            Tick = tick;
            EventId = eventId;
            Outcome = outcome;
        }
        public long Tick { get; }
        public long EventId { get; }
        public SocialExperience Outcome { get; }
    }

    public sealed class SocialRelationship
    {
        internal const int EvidenceLimit = 6;
        internal const int ScoreLimit = 12;
        internal readonly List<SocialEvidence> Evidence = new List<SocialEvidence>(EvidenceLimit);
        internal long LastExchange;
        internal long LastHelp;
        internal long LastDecline;
        internal long LastUnfulfilled;
        internal long LastPlayerDecline;

        public int Familiarity { get; internal set; }
        public int Trust { get; internal set; }
        public int Affinity { get; internal set; }
        public int Misses { get; internal set; }
        public long LastTick { get; internal set; }
        public IReadOnlyList<SocialEvidence> RecentEvidence => Array.AsReadOnly(Evidence.ToArray());
        internal double Preference => (Familiarity * 0.003) + (Trust * 0.015) + (Affinity * 0.008) - (Misses * 0.016);

        internal SocialRelationship Snapshot()
        {
            var copy = new SocialRelationship
            {
                Familiarity = Familiarity, Trust = Trust, Affinity = Affinity, Misses = Misses, LastTick = LastTick
            };
            copy.Evidence.AddRange(Evidence);
            return copy;
        }

        internal void Learn(long tick, long id, SocialExperience outcome, int affinityWeight)
        {
            if (Evidence.Count == EvidenceLimit)
                Evidence.RemoveAt(0);
            Evidence.Add(new SocialEvidence(tick, id, outcome));
            LastTick = tick;
            if (outcome == SocialExperience.Exchange || outcome == SocialExperience.Help)
            {
                Familiarity = Math.Min(ScoreLimit, Familiarity + (Familiarity < 6 ? 2 : 1));
                Trust = Math.Min(ScoreLimit, Trust + (Trust < 6 && outcome == SocialExperience.Help ? 2 : 1));
                Affinity = Math.Min(ScoreLimit, Affinity + (Affinity < 5 ? affinityWeight : Math.Min(1, affinityWeight)));
                Misses = Math.Max(0, Misses - 1);
            }
            else if (outcome == SocialExperience.Unfulfilled)
                Misses = Math.Min(4, Misses + 1);
        }
    }

    public sealed partial class SimulationWorld
    {
        private readonly Dictionary<int, Dictionary<int, SocialRelationship>> relationships =
            new Dictionary<int, Dictionary<int, SocialRelationship>>();
        // Repeatable failures live only as long as their validated trade offer. Acceptance consumes
        // the trade offer, and every resolved help offer is removed, so those events cannot replay.
        private readonly Dictionary<int, HashSet<(int Responder, SocialExperience Outcome)>> tradeRefusals =
            new Dictionary<int, HashSet<(int, SocialExperience)>>();

        public bool SocialEnabled { get; private set; }
        public bool SocialInfluence { get; private set; }

        public static SimulationWorld CreateSocial(int seed = 42, int npcCount = InitialAgentCount, bool influence = true)
        {
            var world = CreatePlayable(seed, npcCount);
            world.SocialEnabled = true;
            world.SocialInfluence = influence;
            return world;
        }

        public void EnableSocialForLegacySave()
        {
            if (HumanPlayerId == 0)
                throw new InvalidOperationException("A traveler world is required.");
            if (!SocialEnabled)
            {
                ClearLegacyOfferBeliefs();
                SocialEnabled = SocialInfluence = true;
            }
        }

        public SocialRelationship GetRelationship(int owner, int peer) => FindRelationship(owner, peer)?.Snapshot();

        private SocialRelationship FindRelationship(int owner, int peer) =>
            relationships.TryGetValue(owner, out var peers) && peers.TryGetValue(peer, out var relationship)
                ? relationship : null;

        public int DirectedRelationshipCount => relationships.Values.Sum(peers => peers.Count);

        private Dictionary<int, SocialRelationship> GetLocalRelationships(int id)
        {
            return SocialInfluence && relationships.TryGetValue(id, out var peers) ? peers : null;
        }

        private void ObserveSocialTrade(TradeRecord record)
        {
            if (record.Accepted)
                ObservePair(record.ProposerId, record.ResponderId, record.Tick, record.OfferId, SocialExperience.Exchange);
            else if (record.Reason == TradeOutcomeReason.RefusedInsufficientUtility)
                ObserveTradeRefusal(record.ProposerId, record.ResponderId, record.Tick, record.OfferId, SocialExperience.Declined);
            else if (record.Reason == TradeOutcomeReason.RefusedInsufficientStock ||
                     record.Reason == TradeOutcomeReason.RefusedInsufficientCapacity)
                ObserveTradeRefusal(record.ProposerId, record.ResponderId, record.Tick, record.OfferId, SocialExperience.Unfulfilled);
        }

        private void ObserveTradeRefusal(int proposer, int responder, long tick, long offer, SocialExperience outcome)
        {
            if (RememberTradeRefusal(proposer, responder, outcome))
                ObservePair(proposer, responder, tick, offer, outcome);
        }

        private bool RememberTradeRefusal(int proposer, int responder, SocialExperience outcome)
        {
            if (!tradeRefusals.TryGetValue(proposer, out var refusals))
                tradeRefusals.Add(proposer, refusals = new HashSet<(int, SocialExperience)>());
            return refusals.Add((responder, outcome));
        }

        private void ObservePair(int first, int second, long tick, long eventId, SocialExperience outcome)
        {
            if (first == second || FindAgentIndex(first) < 0 || FindAgentIndex(second) < 0)
                return;
            Learn(first, second, tick, eventId, outcome);
            Learn(second, first, tick, eventId, outcome);
        }

        private void Learn(int owner, int peer, long tick, long eventId, SocialExperience outcome)
        {
            if (owner == HumanPlayerId)
                return;
            if (!relationships.TryGetValue(owner, out var peers))
                relationships.Add(owner, peers = new Dictionary<int, SocialRelationship>());
            if (!peers.TryGetValue(peer, out var relationship))
                peers.Add(peer, relationship = new SocialRelationship());

            // The same objective outcome has different value to agents with different needs.
            var self = agents[FindAgentIndex(owner)];
            int affinity = self.Needs.Hunger * self.Weights.HungerWeight >= 0.35 ||
                self.Needs.Fatigue * self.Weights.FatigueWeight >= 0.55 ? 2 : 1;
            relationship.Learn(tick, eventId, outcome, affinity);
        }
    }
}
