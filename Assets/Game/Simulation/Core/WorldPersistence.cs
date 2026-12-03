using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        private const int SaveMagic = 0x38365254;
        private const int SaveVersion = 1;
        private const int LegacySocialSaveVersion = 3;
        private const int SocialSaveVersion = 4;
        private const int SettlementSaveVersion = 5;
        private const int CognitiveResearchSaveVersion = 6;
        private const int StableCognitionSaveVersion = 7;
        private const int MaxSaveBytes = 16 * 1024 * 1024;
        private const int MaxEntries = 10_000;

        // Version 1 supports the built-in playable scenario. Policy, dimensions, tick rate and
        // renewal parameters are fixed by this schema. The RNG is only used at initialization.
        public byte[] CaptureSave()
        {
            if (HumanPlayerId == 0)
                throw new InvalidOperationException("This slot supports the built-in playable scenario.");
            int version = IsSettlement
                ? ResearchMode == CognitiveResearchMode.Off ? SettlementSaveVersion :
                    ResearchMode == CognitiveResearchMode.Baseline ? CognitiveResearchSaveVersion : StableCognitionSaveVersion
                : SocialEnabled ? SocialSaveVersion : SaveVersion;
            byte[] payload = CapturePayload(version);
            Require(payload.Length <= MaxSaveBytes, "Save exceeds the supported size.");
            using var sha = SHA256.Create();
            using var output = new MemoryStream();
            using var writer = new BinaryWriter(output);
            writer.Write(SaveMagic);
            writer.Write(version);
            writer.Write(payload.Length);
            writer.Write(sha.ComputeHash(payload));
            writer.Write(payload);
            return output.ToArray();
        }

        public static SimulationWorld RestoreSave(byte[] bytes) => RestoreSave(bytes, null);

        public static SimulationWorld RestoreSave(byte[] bytes, SettlementScenario scenario) =>
            RestoreSave(bytes, scenario, CognitiveResearchMode.Off);

        public static SimulationWorld RestoreSave(byte[] bytes, SettlementScenario scenario, CognitiveResearchMode research)
        {
            if (bytes == null || bytes.Length > MaxSaveBytes + 44)
                throw new InvalidDataException("Save exceeds the supported size.");
            try
            {
                using var input = new MemoryStream(bytes, false);
                using var reader = new BinaryReader(input);
                Require(reader.ReadInt32() == SaveMagic, "Unknown save format.");
                int version = reader.ReadInt32();
                Require(version == SaveVersion || version == LegacySocialSaveVersion || version == SocialSaveVersion ||
                    version == SettlementSaveVersion || version == CognitiveResearchSaveVersion ||
                    version == StableCognitionSaveVersion, "Unsupported save version.");
                Require((version >= SettlementSaveVersion) == (scenario != null), "Save belongs to a different scenario.");
                Require((version >= CognitiveResearchSaveVersion) == (research != CognitiveResearchMode.Off) &&
                    (version != StableCognitionSaveVersion || research != CognitiveResearchMode.Baseline),
                    "Save belongs to a different research configuration.");
                int size = reader.ReadInt32();
                Require(size >= 0 && size <= MaxSaveBytes && input.Length == 44L + size, "Truncated or invalid save length.");
                byte[] checksum = reader.ReadBytes(32);
                byte[] payload = reader.ReadBytes(size);
                using var sha = SHA256.Create();
                Require(checksum.SequenceEqual(sha.ComputeHash(payload)), "Save checksum mismatch.");
                using var decoded = new BinaryReader(new MemoryStream(payload, false));
                var world = ReadPayload(decoded, version, scenario, research);
                Require(payload.SequenceEqual(world.CapturePayload(version)), "Invalid or noncanonical save state.");
                if (version == LegacySocialSaveVersion)
                    world.UpgradeLegacySocialState();
                return world;
            }
            catch (Exception exception) when (exception is EndOfStreamException || exception is ArgumentException ||
                                               exception is OverflowException)
            {
                throw new InvalidDataException("Malformed save state.", exception);
            }
        }

        private byte[] CapturePayload(int version)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            if (version >= SettlementSaveVersion)
                writer.Write(settlementScenario.Identity);
            writer.Write(Seed);
            writer.Write(PopulationAtReset);
            writer.Write(Tick);
            writer.Write(HumanPlayerId);
            writer.Write(nextOfferId);
            writer.Write(agents.Length);
            for (int i = 0; i < agents.Length; i++)
            {
                Write(writer, agents[i]);
                WriteMemory(writer, memories[i]);
                writer.Write(hasExploreTarget[i]);
                Write(writer, exploreTargets[i]);
                writer.Write(lastRefusedOfferId[i]);
            }

            WriteArray(writer, foodSources, Write);
            WriteArray(writer, fuelSources, Write);
            WriteArray(writer, restLocations, Write);
            WriteArray(writer, dangerSources, Write);
            WriteArray(writer, recentTrades.ToArray(), Write);
            writer.Write(sourceClocks.Count);
            foreach (var entry in sourceClocks.OrderBy(kv => kv.Key.Item1).ThenBy(kv => kv.Key.Item2))
            {
                writer.Write((int)entry.Key.Item1);
                writer.Write(entry.Key.Item2);
                writer.Write(entry.Value.EligibleTicks);
                writer.Write(entry.Value.Suspended);
                writer.Write(entry.Value.Disabled);
            }

            writer.Write(initialWorldFood);
            writer.Write(initialInventoryFood);
            writer.Write(naturalFoodRegrowth);
            writer.Write(debugFoodInjections);
            writer.Write(debugFoodRemovals);
            writer.Write(foodHarvested);
            writer.Write(foodConsumed);
            writer.Write(foodTraded);
            writer.Write(initialWorldFuel);
            writer.Write(initialInventoryFuel);
            writer.Write(naturalFuelRegrowth);
            writer.Write(debugFuelInjections);
            writer.Write(debugFuelRemovals);
            writer.Write(fuelHarvested);
            writer.Write(fuelConsumed);
            writer.Write(fuelTraded);
            writer.Write(completedTrades);
            writer.Write(refusedTrades);

            writer.Write(absentTraveler.HasValue);
            if (absentTraveler.HasValue)
            {
                Write(writer, absentTraveler.Value);
                WriteMemory(writer, absentMemory);
                writer.Write(formerTravelerIndex);
            }
            Write(writer, playerMovement);
            Write(writer, playerInput);
            Write(writer, playerAction);
            writer.Write(actionEnd);
            writer.Write(intendedPeer);
            if (SocialEnabled)
                WriteSocial(writer, version == LegacySocialSaveVersion);
            if (version >= SettlementSaveVersion)
                WriteSettlement(writer);
            if (version >= CognitiveResearchSaveVersion)
                WriteCognitiveResearch(writer, version == StableCognitionSaveVersion);
            return stream.ToArray();
        }

        private static SimulationWorld ReadPayload(BinaryReader reader, int version, SettlementScenario scenario,
            CognitiveResearchMode research)
        {
            if (scenario != null)
                Require(reader.ReadBytes(32).SequenceEqual(scenario.Identity), "Settlement geometry version does not match save.");
            int seed = reader.ReadInt32();
            int startingPopulation = ReadCount(reader, MaxEntries - 1);
            long tick = reader.ReadInt64();
            Require(tick >= 0 && tick < long.MaxValue - DefaultOfferLifetimeTicks, "Invalid world tick.");
            Require(scenario == null || startingPopulation == 0, "Invalid settlement population baseline.");
            var world = scenario == null ? CreatePlayable(seed, startingPopulation) : CreateSettlement(scenario, seed);
            world.clock.Restore(tick);
            Require(reader.ReadInt32() == world.HumanPlayerId, "Invalid traveler identity.");
            world.nextOfferId = ReadNonNegativeLong(reader);
            int count = ReadCount(reader, MaxEntries);
            world.agents = new AgentState[count];
            world.memories = new AgentMemory[count];
            world.hasExploreTarget = new bool[count];
            world.exploreTargets = new WorldPosition[count];
            world.lastRefusedOfferId = new long[count];
            var ids = new HashSet<int>();
            var offers = new HashSet<long>();
            for (int i = 0; i < count; ++i)
            {
                var agent = ReadAgentState(reader);
                world.ValidateAgent(agent, ids, offers);
                world.agents[i] = agent;
                world.memories[i] = world.ReadMemory(reader, agent);
                world.hasExploreTarget[i] = reader.ReadBoolean();
                world.exploreTargets[i] = ReadWorldPosition(reader);
                world.lastRefusedOfferId[i] = ReadNonNegativeLong(reader);
                Require(world.IsWorldPosition(world.exploreTargets[i]) &&
                    world.lastRefusedOfferId[i] <= world.nextOfferId, "Invalid agent exploration/refusal state.");
            }

            world.foodSources = world.ReadSites(reader, ReadFoodSourceState, s => s.Id, s => s.Position);
            world.fuelSources = world.ReadSites(reader, ReadFuelSourceState, s => s.Id, s => s.Position);
            world.restLocations = world.ReadSites(reader, ReadRestLocationState, s => s.Id, s => s.Position);
            world.dangerSources = world.ReadSites(reader, ReadDangerSourceState, s => s.Id, s => s.Position);
            world.recentTrades.Clear();
            foreach (var trade in ReadArray(reader, RecentTradeCapacity, ReadTradeRecord))
            {
                Require(trade.Tick >= 0 && trade.Tick <= tick && trade.OfferId >= 0 &&
                    trade.OfferId <= world.nextOfferId, "Invalid trade history.");
                world.recentTrades.Enqueue(trade);
            }

            world.sourceClocks.Clear();
            world.disabledCount = 0;
            int clocks = ReadCount(reader, MaxEntries);
            Require(clocks == world.foodSources.Length + world.fuelSources.Length, "Missing renewal clocks.");
            for (int i = 0; i < clocks; ++i)
            {
                var kind = ReadEnum<ResourceKind>(reader);
                int id = reader.ReadInt32();
                int interval = kind == ResourceKind.Food ? world.renewal.FoodInterval : world.renewal.FuelInterval;
                int eligible = ReadCount(reader, interval - 1);
                bool suspended = reader.ReadBoolean();
                bool disabled = reader.ReadBoolean();
                Require(kind != ResourceKind.None && world.SourceExists(kind, id) &&
                    !world.sourceClocks.ContainsKey((kind, id)) && (!(suspended || disabled) || eligible == 0),
                    "Invalid renewal clock.");
                world.sourceClocks.Add((kind, id), new RenewalClock { EligibleTicks = eligible, Suspended = suspended, Disabled = disabled });
                if (disabled)
                    ++world.disabledCount;
            }

            world.initialWorldFood = ReadNonNegativeDouble(reader);
            world.initialInventoryFood = ReadNonNegativeInt(reader);
            world.naturalFoodRegrowth = ReadNonNegativeDouble(reader);
            world.debugFoodInjections = ReadNonNegativeDouble(reader);
            world.debugFoodRemovals = ReadNonNegativeDouble(reader);
            world.foodHarvested = ReadNonNegativeDouble(reader);
            world.foodConsumed = ReadNonNegativeDouble(reader);
            world.foodTraded = ReadNonNegativeInt(reader);
            world.initialWorldFuel = ReadNonNegativeInt(reader);
            world.initialInventoryFuel = ReadNonNegativeInt(reader);
            world.naturalFuelRegrowth = ReadNonNegativeInt(reader);
            world.debugFuelInjections = ReadNonNegativeInt(reader);
            world.debugFuelRemovals = ReadNonNegativeInt(reader);
            world.fuelHarvested = ReadNonNegativeInt(reader);
            world.fuelConsumed = ReadNonNegativeInt(reader);
            world.fuelTraded = ReadNonNegativeInt(reader);
            world.completedTrades = ReadNonNegativeInt(reader);
            world.refusedTrades = ReadNonNegativeInt(reader);

            if (reader.ReadBoolean())
            {
                var traveler = ReadAgentState(reader);
                world.ValidateAgent(traveler, ids, offers);
                Require(traveler.Id == world.HumanPlayerId && !traveler.ActiveOffer.IsValid &&
                    traveler.CurrentAction == AgentActionType.Idle, "Invalid absent traveler.");
                world.absentTraveler = traveler;
                world.absentMemory = world.ReadMemory(reader, traveler);
                world.formerTravelerIndex = ReadCount(reader, count);
            }

            world.playerMovement = ReadWorldPosition(reader);
            world.previousMovement = world.playerMovement;
            world.playerInput = ReadCommand(reader);
            world.playerAction = ReadCommand(reader);
            world.actionEnd = ReadNonNegativeLong(reader);
            world.intendedPeer = ReadNonNegativeInt(reader);
            world.playerFeedback = world.IsTravelerPresent ? "Save restored." : "Save restored. Traveler is absent.";
            Require(ids.Contains(world.HumanPlayerId) && ids.Count >= startingPopulation + 1 &&
                Enumerable.Range(1, startingPopulation).All(ids.Contains), "Missing starting identities.");
            bool activeAction = world.playerAction.Kind >= PlayerCommand.GatherFood && world.playerAction.Kind <= PlayerCommand.Rest;
            Require(activeAction ? (world.PlayerSettlementResting ? world.actionEnd == 0 :
                    world.actionEnd > tick && world.actionEnd - tick < ActionTicks)
                : world.playerAction.Kind == PlayerCommand.None && world.actionEnd == 0, "Invalid pending player action.");
            Require(world.playerInput.Kind != PlayerCommand.Move &&
                (version >= SocialSaveVersion || !IsHelpCommand(world.playerInput.Kind)) &&
                (world.IsTravelerPresent || (world.playerInput.Kind == PlayerCommand.None &&
                    !activeAction && world.intendedPeer == 0 && world.playerMovement.Equals(default(WorldPosition)))),
                "An absent traveler cannot issue commands.");
            Require(world.intendedPeer == 0 || (world.intendedPeer != world.HumanPlayerId &&
                ids.Contains(world.intendedPeer)), "Invalid addressed offer.");
            Require(world.GetSnapshot().VerifyConservation(out _, out _), "Resource ledger does not balance.");
            if (version != SaveVersion)
                world.ReadSocial(reader, ids, version == LegacySocialSaveVersion);
            if (scenario != null)
                world.ReadSettlement(reader, ids);
            if (version >= CognitiveResearchSaveVersion)
                world.ReadCognitiveResearch(reader, ids, research, version == StableCognitionSaveVersion);
            return world;
        }

        private void ValidateAgent(AgentState agent, HashSet<int> ids, HashSet<long> offers)
        {
            Require(agent.Id > 0 && ids.Add(agent.Id) && IsWorldPosition(agent.Position) &&
                IsWorldPosition(agent.Decision.TargetPosition) && double.IsFinite(agent.PerceptionRadius) &&
                agent.PerceptionRadius > 0 && agent.Inventory.Capacity <= MaxEntries &&
                agent.Inventory.Food <= agent.Inventory.Capacity && agent.Inventory.Fuel <= agent.Inventory.Capacity,
                "Invalid or duplicate agent.");
            var offer = agent.ActiveOffer;
            Require(offer.Equals(TradeOffer.None) || (offer.IsValid && offer.ProposerId == agent.Id &&
                offer.OfferId <= nextOfferId && offers.Add(offer.OfferId) && offer.CreatedTick >= 0 &&
                offer.CreatedTick <= Tick && offer.ExpiresAtTick > offer.CreatedTick), "Invalid or duplicate active offer.");
        }

        private static void WriteMemory(BinaryWriter writer, AgentMemory memory)
        {
            writer.Write(memory.Capacity);
            writer.Write(memory.MaxAgeTicks);
            WriteArray(writer, memory.CopyEntries(), Write);
        }

        private AgentMemory ReadMemory(BinaryReader reader, AgentState agent)
        {
            int capacity = ReadCount(reader, MaxEntries);
            long maxAge = reader.ReadInt64();
            var memory = new AgentMemory(capacity, maxAge);
            foreach (var entry in ReadArray(reader, capacity, ReadMemoryEntry))
            {
                Require(entry.Kind != WorldEntityKind.None && entry.EntityId > 0 &&
                    IsWorldPosition(entry.LastSeenPosition) && entry.LastObservedTick >= 0 &&
                    entry.LastObservedTick <= Tick, "Invalid remembered observation.");
                memory.Upsert(entry);
            }
            Require(memory.Count == agent.MemoryCount, "Agent and memory counts differ.");
            return memory;
        }

        private T[] ReadSites<T>(BinaryReader reader, Func<BinaryReader, T> decode, Func<T, int> id, Func<T, WorldPosition> position)
        {
            var sites = ReadArray(reader, MaxEntries, decode);
            var ids = new HashSet<int>();
            foreach (var site in sites)
                Require(id(site) > 0 && ids.Add(id(site)) && IsWorldPosition(position(site)), "Invalid or duplicate site.");
            return sites;
        }

        private static void Write(BinaryWriter writer, (PlayerCommand Kind, int Target, long Offer) command)
        {
            writer.Write((int)command.Kind);
            writer.Write(command.Target);
            writer.Write(command.Offer);
        }

        private static (PlayerCommand, int, long) ReadCommand(BinaryReader reader) =>
            (ReadEnum<PlayerCommand>(reader), reader.ReadInt32(), reader.ReadInt64());

        private static void WriteArray<T>(BinaryWriter writer, T[] values, Action<BinaryWriter, T> encode)
        {
            writer.Write(values.Length);
            foreach (var value in values)
                encode(writer, value);
        }

        private static T[] ReadArray<T>(BinaryReader reader, int limit, Func<BinaryReader, T> decode)
        {
            var result = new T[ReadCount(reader, limit)];
            for (int i = 0; i < result.Length; i++)
                result[i] = decode(reader);
            return result;
        }

        private static int ReadCount(BinaryReader reader, int limit)
        {
            int value = ReadNonNegativeInt(reader);
            Require(value <= limit, "Save count exceeds supported limit.");
            return value;
        }

        private static long ReadNonNegativeLong(BinaryReader reader)
        {
            long value = reader.ReadInt64();
            Require(value >= 0, "Unexpected negative value.");
            return value;
        }

        private static int ReadNonNegativeInt(BinaryReader reader) => ReadCountValue(reader.ReadInt32());

        private static int ReadCountValue(int value)
        {
            Require(value >= 0, "Unexpected negative value.");
            return value;
        }

        private static double ReadNonNegativeDouble(BinaryReader reader)
        {
            double value = reader.ReadDouble();
            Require(double.IsFinite(value) && value >= 0, "Invalid resource amount.");
            return value;
        }

        private static T ReadEnum<T>(BinaryReader reader) where T : struct, Enum
        {
            int value = reader.ReadInt32();
            Require(Enum.IsDefined(typeof(T), value), "Unknown save enum value.");
            return (T)Enum.ToObject(typeof(T), value);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidDataException(message);
        }

        private static void Write(BinaryWriter writer, WorldPosition value)
        {
            writer.Write(value.X);
            writer.Write(value.Y);
        }

        private static WorldPosition ReadWorldPosition(BinaryReader reader) => new WorldPosition(
            reader.ReadDouble(),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, AgentNeeds value)
        {
            writer.Write(value.Hunger);
            writer.Write(value.Fatigue);
            writer.Write(value.PerceivedSafety);
        }

        private static AgentNeeds ReadAgentNeeds(BinaryReader reader) => new AgentNeeds(
            reader.ReadDouble(),
            reader.ReadDouble(),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, AgentWeights value)
        {
            writer.Write(value.HungerWeight);
            writer.Write(value.FatigueWeight);
            writer.Write(value.SafetyWeight);
            writer.Write(value.Curiosity);
            writer.Write(value.RiskTolerance);
        }

        private static AgentWeights ReadAgentWeights(BinaryReader reader) => new AgentWeights(
            reader.ReadDouble(),
            reader.ReadDouble(),
            reader.ReadDouble(),
            reader.ReadDouble(),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, AgentInventory value)
        {
            writer.Write(value.Food);
            writer.Write(value.Fuel);
            writer.Write(value.Capacity);
        }

        private static AgentInventory ReadAgentInventory(BinaryReader reader) => new AgentInventory(
            reader.ReadInt32(),
            reader.ReadInt32(),
            reader.ReadInt32());

        private static void Write(BinaryWriter writer, AgentSkills value)
        {
            writer.Write(value.FoodGatherEfficiency);
            writer.Write(value.FuelGatherEfficiency);
        }

        private static AgentSkills ReadAgentSkills(BinaryReader reader) => new AgentSkills(
            reader.ReadDouble(),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, TradeOffer value)
        {
            writer.Write(value.OfferId);
            writer.Write(value.ProposerId);
            writer.Write((int)value.OfferedKind);
            writer.Write(value.OfferedQuantity);
            writer.Write((int)value.RequestedKind);
            writer.Write(value.RequestedQuantity);
            writer.Write(value.CreatedTick);
            writer.Write(value.ExpiresAtTick);
        }

        private static TradeOffer ReadTradeOffer(BinaryReader reader) => new TradeOffer(
            reader.ReadInt64(),
            reader.ReadInt32(),
            ReadEnum<ResourceKind>(reader),
            reader.ReadInt32(),
            ReadEnum<ResourceKind>(reader),
            reader.ReadInt32(),
            reader.ReadInt64(),
            reader.ReadInt64());

        private static void Write(BinaryWriter writer, ActionScore value)
        {
            writer.Write((int)value.Action);
            writer.Write(value.TargetEntityId);
            writer.Write(value.Score);
            writer.Write((int)value.Reason);
        }

        private static ActionScore ReadActionScore(BinaryReader reader) => new ActionScore(
            ReadEnum<AgentActionType>(reader),
            reader.ReadInt32(),
            reader.ReadDouble(),
            ReadEnum<DecisionReason>(reader));

        private static void Write(BinaryWriter writer, AgentDecisionSummary value)
        {
            writer.Write((int)value.Action);
            writer.Write(value.TargetEntityId);
            writer.Write(value.HasTargetPosition);
            Write(writer, value.TargetPosition);
            writer.Write((int)value.Reason);
            writer.Write(value.CommitmentTicksRemaining);
            writer.Write(value.ScoreCount);
            Write(writer, value.TopScore1);
            Write(writer, value.TopScore2);
            Write(writer, value.TopScore3);
        }

        private static AgentDecisionSummary ReadAgentDecisionSummary(BinaryReader reader) => new AgentDecisionSummary(
            ReadEnum<AgentActionType>(reader),
            reader.ReadInt32(),
            reader.ReadBoolean(),
            ReadWorldPosition(reader),
            ReadEnum<DecisionReason>(reader),
            reader.ReadInt32(),
            reader.ReadInt32(),
            ReadActionScore(reader),
            ReadActionScore(reader),
            ReadActionScore(reader));

        private static void Write(BinaryWriter writer, AgentState value)
        {
            writer.Write(value.Id);
            Write(writer, value.Position);
            Write(writer, value.Needs);
            Write(writer, value.Weights);
            writer.Write((int)value.CurrentAction);
            writer.Write(value.PerceptionRadius);
            Write(writer, value.Decision);
            writer.Write(value.MemoryCount);
            Write(writer, value.Inventory);
            Write(writer, value.Skills);
            Write(writer, value.ActiveOffer);
            writer.Write((int)value.LastTradeReason);
            writer.Write(value.TradeCooldownTicks);
        }

        private static AgentState ReadAgentState(BinaryReader reader) => new AgentState(
            reader.ReadInt32(),
            ReadWorldPosition(reader),
            ReadAgentNeeds(reader),
            ReadAgentWeights(reader),
            ReadEnum<AgentActionType>(reader),
            reader.ReadDouble(),
            ReadAgentDecisionSummary(reader),
            reader.ReadInt32(),
            ReadAgentInventory(reader),
            ReadAgentSkills(reader),
            ReadTradeOffer(reader),
            ReadEnum<TradeOutcomeReason>(reader),
            reader.ReadInt32());

        private static void Write(BinaryWriter writer, MemoryEntry value)
        {
            writer.Write((int)value.Kind);
            writer.Write(value.EntityId);
            Write(writer, value.LastSeenPosition);
            writer.Write(value.LastObservedTick);
            writer.Write(value.Confidence);
            writer.Write(value.LastKnownValue);
        }

        private static MemoryEntry ReadMemoryEntry(BinaryReader reader) => new MemoryEntry(
            ReadEnum<WorldEntityKind>(reader),
            reader.ReadInt32(),
            ReadWorldPosition(reader),
            reader.ReadInt64(),
            reader.ReadDouble(),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, FoodSourceState value)
        {
            writer.Write(value.Id);
            Write(writer, value.Position);
            writer.Write(value.Quantity);
            writer.Write(value.MaxQuantity);
        }

        private static FoodSourceState ReadFoodSourceState(BinaryReader reader) => new FoodSourceState(
            reader.ReadInt32(),
            ReadWorldPosition(reader),
            reader.ReadDouble(),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, FuelSourceState value)
        {
            writer.Write(value.Id);
            Write(writer, value.Position);
            writer.Write(value.Quantity);
            writer.Write(value.MaxQuantity);
        }

        private static FuelSourceState ReadFuelSourceState(BinaryReader reader) => new FuelSourceState(
            reader.ReadInt32(),
            ReadWorldPosition(reader),
            reader.ReadInt32(),
            reader.ReadInt32());

        private static void Write(BinaryWriter writer, RestLocationState value)
        {
            writer.Write(value.Id);
            Write(writer, value.Position);
            writer.Write(value.Radius);
        }

        private static RestLocationState ReadRestLocationState(BinaryReader reader) => new RestLocationState(
            reader.ReadInt32(),
            ReadWorldPosition(reader),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, DangerSourceState value)
        {
            writer.Write(value.Id);
            Write(writer, value.Position);
            writer.Write(value.Radius);
            writer.Write(value.Intensity);
        }

        private static DangerSourceState ReadDangerSourceState(BinaryReader reader) => new DangerSourceState(
            reader.ReadInt32(),
            ReadWorldPosition(reader),
            reader.ReadDouble(),
            reader.ReadDouble());

        private static void Write(BinaryWriter writer, TradeRecord value)
        {
            writer.Write(value.Tick);
            writer.Write(value.OfferId);
            writer.Write(value.ProposerId);
            writer.Write(value.ResponderId);
            writer.Write((int)value.OfferedKind);
            writer.Write(value.OfferedQuantity);
            writer.Write((int)value.RequestedKind);
            writer.Write(value.RequestedQuantity);
            writer.Write(value.Accepted);
            writer.Write((int)value.Reason);
        }

        private static TradeRecord ReadTradeRecord(BinaryReader reader) => new TradeRecord(
            reader.ReadInt64(),
            reader.ReadInt64(),
            reader.ReadInt32(),
            reader.ReadInt32(),
            ReadEnum<ResourceKind>(reader),
            reader.ReadInt32(),
            ReadEnum<ResourceKind>(reader),
            reader.ReadInt32(),
            reader.ReadBoolean(),
            ReadEnum<TradeOutcomeReason>(reader));
    }
}
