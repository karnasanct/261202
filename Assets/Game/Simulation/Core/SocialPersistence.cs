using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        private void WriteSocial(BinaryWriter writer)
        {
            writer.Write(SocialInfluence);
            writer.Write(nextHelpId);
            writer.Write(humanReplyId);
            writer.Write(humanReplyAccept);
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
                writer.Write(relationship.LastExchange);
                writer.Write(relationship.LastHelp);
                writer.Write(relationship.LastDecline);
                writer.Write(relationship.LastUnfulfilled);
                writer.Write(relationship.LastPlayerDecline);
                writer.Write(relationship.Evidence.Count);
                foreach (var e in relationship.Evidence)
                {
                    writer.Write(e.Tick);
                    writer.Write(e.EventId);
                    writer.Write((int)e.Outcome);
                }
            }
        }

        private void ReadSocial(BinaryReader reader, HashSet<int> agentsAtSave)
        {
            SocialEnabled = true;
            SocialInfluence = reader.ReadBoolean();
            nextHelpId = ReadNonNegativeLong(reader);
            humanReplyId = ReadNonNegativeLong(reader);
            humanReplyAccept = reader.ReadBoolean();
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

            Require(humanReplyId == 0 ? !humanReplyAccept : helpOffers.Values.Any(o =>
                o.Id == humanReplyId && o.Recipient == HumanPlayerId), "Invalid pending help response.");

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
                    LastTick = ReadNonNegativeLong(reader),
                    LastExchange = ReadNonNegativeLong(reader),
                    LastHelp = ReadNonNegativeLong(reader),
                    LastDecline = ReadNonNegativeLong(reader),
                    LastUnfulfilled = ReadNonNegativeLong(reader),
                    LastPlayerDecline = ReadNonNegativeLong(reader)
                };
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
        }
    }
}
