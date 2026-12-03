using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        private long legacyReplyId;
        private bool legacyReplyAccept;

        private void WriteSocial(BinaryWriter writer, bool legacy)
        {
            writer.Write(SocialInfluence);
            writer.Write(nextHelpId);
            if (legacy)
            {
                writer.Write(legacyReplyId);
                writer.Write(legacyReplyAccept);
            }
            writer.Write(helpOffers.Count);
            foreach (var offer in helpOffers.Values)
            {
                writer.Write(offer.Id);
                writer.Write(offer.Sender);
                writer.Write(offer.Recipient);
                writer.Write((int)offer.Kind);
                writer.Write(offer.Created);
                writer.Write(offer.Expires);
            }

            writer.Write(helpReadyAt.Count);
            foreach (var entry in helpReadyAt.OrderBy(kv => kv.Key))
            {
                writer.Write(entry.Key);
                writer.Write(entry.Value);
            }

            writer.Write(DirectedRelationshipCount);
            foreach (var owner in relationships.OrderBy(kv => kv.Key))
            foreach (var peer in owner.Value.OrderBy(kv => kv.Key))
            {
                var relationship = peer.Value;
                writer.Write(owner.Key);
                writer.Write(peer.Key);
                writer.Write(relationship.Familiarity);
                writer.Write(relationship.Trust);
                writer.Write(relationship.Affinity);
                writer.Write(relationship.Misses);
                writer.Write(relationship.LastTick);
                if (legacy)
                {
                    writer.Write(relationship.LastExchange);
                    writer.Write(relationship.LastHelp);
                    writer.Write(relationship.LastDecline);
                    writer.Write(relationship.LastUnfulfilled);
                    writer.Write(relationship.LastPlayerDecline);
                }
                writer.Write(relationship.Evidence.Count);
                foreach (var e in relationship.Evidence)
                {
                    writer.Write(e.Tick);
                    writer.Write(e.EventId);
                    writer.Write((int)e.Outcome);
                }
            }

            if (legacy)
                return;
            writer.Write(tradeRefusals.Count);
            foreach (var proposer in tradeRefusals.OrderBy(entry => entry.Key))
            {
                writer.Write(proposer.Key);
                writer.Write(proposer.Value.Count);
                foreach (var refusal in proposer.Value.OrderBy(entry => entry.Responder).ThenBy(entry => entry.Outcome))
                {
                    writer.Write(refusal.Responder);
                    writer.Write((int)refusal.Outcome);
                }
            }
        }

        private void ReadSocial(BinaryReader reader, HashSet<int> agentsAtSave, bool legacy)
        {
            SocialEnabled = true;
            SocialInfluence = reader.ReadBoolean();
            nextHelpId = ReadNonNegativeLong(reader);
            if (legacy)
            {
                legacyReplyId = ReadNonNegativeLong(reader);
                legacyReplyAccept = reader.ReadBoolean();
            }
            int pending = ReadCount(reader, agentsAtSave.Count);
            var offerIds = new HashSet<long>();
            for (int i = 0; i < pending; ++i)
            {
                long id = ReadNonNegativeLong(reader);
                int sender = reader.ReadInt32();
                int recipient = reader.ReadInt32();
                var kind = ReadEnum<HelpKind>(reader);
                long created = ReadNonNegativeLong(reader);
                long expires = ReadNonNegativeLong(reader);
                Require(id > 0 && id <= nextHelpId && offerIds.Add(id) &&
                    sender != recipient && FindAgentIndex(sender) >= 0 && FindAgentIndex(recipient) >= 0 &&
                    created <= Tick && expires > Tick && expires - created == HelpLifespan &&
                    !helpOffers.ContainsKey(sender), "Invalid pending help.");
                helpOffers.Add(sender, new HelpOffer(id, sender, recipient, kind, created, expires));
            }

            Require(legacyReplyId == 0 ? !legacyReplyAccept : helpOffers.Values.Any(o =>
                o.Id == legacyReplyId && o.Recipient == HumanPlayerId), "Invalid pending help response.");

            int cooldowns = ReadCount(reader, agentsAtSave.Count);
            for (int i = 0; i < cooldowns; ++i)
            {
                int id = reader.ReadInt32();
                long ready = ReadNonNegativeLong(reader);
                Require(agentsAtSave.Contains(id) && !helpReadyAt.ContainsKey(id) &&
                    (ready <= Tick || ready - Tick <= HelpCooldown), "Invalid help cooldown.");
                helpReadyAt.Add(id, ready);
            }

            int edges = ReadCount(reader, 500_000);
            for (int i = 0; i < edges; ++i)
            {
                int owner = reader.ReadInt32();
                int peer = reader.ReadInt32();
                Require(owner != peer && owner != HumanPlayerId && agentsAtSave.Contains(owner) &&
                    agentsAtSave.Contains(peer), "Invalid social relationship.");
                if (!relationships.TryGetValue(owner, out var peers))
                    relationships.Add(owner, peers = new Dictionary<int, SocialRelationship>());
                Require(!peers.ContainsKey(peer), "Duplicate social relationship.");
                var relationship = new SocialRelationship
                {
                    Familiarity = ReadCount(reader, SocialRelationship.ScoreLimit),
                    Trust = ReadCount(reader, SocialRelationship.ScoreLimit),
                    Affinity = ReadCount(reader, SocialRelationship.ScoreLimit),
                    Misses = ReadCount(reader, 4),
                    LastTick = ReadNonNegativeLong(reader)
                };
                if (legacy)
                {
                    relationship.LastExchange = ReadNonNegativeLong(reader);
                    relationship.LastHelp = ReadNonNegativeLong(reader);
                    relationship.LastDecline = ReadNonNegativeLong(reader);
                    relationship.LastUnfulfilled = ReadNonNegativeLong(reader);
                    relationship.LastPlayerDecline = ReadNonNegativeLong(reader);
                }
                Require(relationship.LastTick <= Tick && relationship.LastExchange <= nextOfferId &&
                    relationship.LastHelp <= nextHelpId && relationship.LastDecline <= nextHelpId &&
                    relationship.LastUnfulfilled <= nextOfferId && relationship.LastPlayerDecline <= nextOfferId,
                    "Invalid relationship counters.");
                int evidenceCount = ReadCount(reader, SocialRelationship.EvidenceLimit);
                long previousTick = 0;
                for (int j = 0; j < evidenceCount; ++j)
                {
                    long tick = ReadNonNegativeLong(reader);
                    long id = ReadNonNegativeLong(reader);
                    var outcome = ReadEnum<SocialExperience>(reader);
                    Require(id > 0 && tick >= previousTick && tick <= relationship.LastTick, "Invalid social evidence.");
                    relationship.Evidence.Add(new SocialEvidence(tick, id, outcome));
                    previousTick = tick;
                }
                Require(evidenceCount > 0 && previousTick == relationship.LastTick, "Missing social evidence.");
                peers.Add(peer, relationship);
            }

            if (!legacy)
                ReadTradeRefusals(reader, agentsAtSave);
        }

        private void ReadTradeRefusals(BinaryReader reader, HashSet<int> agentsAtSave)
        {
            int proposers = ReadCount(reader, agents.Length);
            for (int i = 0; i < proposers; ++i)
            {
                int proposer = reader.ReadInt32();
                int index = FindAgentIndex(proposer);
                Require(index >= 0 && agents[index].ActiveOffer.IsValid && !tradeRefusals.ContainsKey(proposer),
                    "Invalid proposer for live trade refusals.");
                int count = ReadCount(reader, (agentsAtSave.Count - 1) * 2);
                Require(count > 0, "Empty trade refusal group.");
                for (int j = 0; j < count; ++j)
                {
                    int responder = reader.ReadInt32();
                    var outcome = ReadEnum<SocialExperience>(reader);
                    Require(responder != proposer && agentsAtSave.Contains(responder) &&
                        (proposer != HumanPlayerId || responder == intendedPeer) &&
                        (outcome == SocialExperience.Declined || outcome == SocialExperience.Unfulfilled) &&
                        RememberTradeRefusal(proposer, responder, outcome), "Invalid or duplicate trade refusal.");
                }
            }
        }

        private void UpgradeLegacySocialState()
        {
            // V3 stored per-pair high-water marks rather than exact identities. Keep its
            // suppression rule only for offers already live at import. No evidence is added.
            var activeOffers = agents.Where(agent => agent.ActiveOffer.IsValid)
                .ToDictionary(agent => agent.Id, agent => agent.ActiveOffer.OfferId);
            foreach (var owner in relationships)
            foreach (var peer in owner.Value)
            {
                RestoreLegacyRefusals(owner.Key, peer.Key, peer.Value);
                RestoreLegacyRefusals(peer.Key, owner.Key, peer.Value);
            }

            void RestoreLegacyRefusals(int proposer, int responder, SocialRelationship opinion)
            {
                if (!activeOffers.TryGetValue(proposer, out long id) ||
                    (proposer == HumanPlayerId && responder != intendedPeer))
                    return;
                if (id <= opinion.LastPlayerDecline)
                    RememberTradeRefusal(proposer, responder, SocialExperience.Declined);
                if (id <= opinion.LastUnfulfilled)
                    RememberTradeRefusal(proposer, responder, SocialExperience.Unfulfilled);
            }

            // A previously queued normal action (including Cancel) keeps the single command slot.
            if (legacyReplyId != 0 && playerInput.Kind == PlayerCommand.None)
            {
                var offer = helpOffers.Values.Single(entry => entry.Id == legacyReplyId);
                playerInput = (legacyReplyAccept ? PlayerCommand.AcceptHelp : PlayerCommand.RefuseHelp,
                    offer.Sender, offer.Id);
            }
            ClearLegacyOfferBeliefs();
        }

        private void ClearLegacyOfferBeliefs()
        {
            var offer = Player.ActiveOffer;
            for (int i = 0; i < agents.Length; ++i)
            {
                var memory = memories[i];
                for (int j = 0; j < memory.Count; ++j)
                {
                    var entry = memory.Entries[j];
                    if (entry.Kind == WorldEntityKind.Peer && entry.EntityId == HumanPlayerId &&
                        entry.LastKnownValue != 0 && (agents[i].Id != intendedPeer || !offer.IsValid ||
                            entry.LastKnownValue != (double)offer.OfferId))
                        memory.Upsert(new MemoryEntry(entry.Kind, entry.EntityId, entry.LastSeenPosition,
                            entry.LastObservedTick, entry.Confidence, 0));
                }
            }
        }
    }
}
