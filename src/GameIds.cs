#nullable enable
using System;
using System.Collections.Generic;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Mining;

namespace Melvor2MultiSkillMod.Automation
{
    internal enum GameIdKind
    {
        SkillEntity,
        Currency,
        Item,
        EquipmentSlot,
        FiremakingCategory,
        MasteryTask
    }

    internal sealed record GameIdEntry(string IdOrLocalId, GameIdKind Kind, bool Optional = false);

    /// <summary>
    /// Centralized registry of game IDs referenced by automation rules.
    /// Checked at startup against the loaded game data so renamed or removed IDs surface in Mod health.
    /// </summary>
    internal static class GameIds
    {
        // Skill Entities (full IDs)
        internal const string Attack = "MelvorBase:Attack";
        internal const string Strength = "MelvorBase:Strength";
        internal const string Defence = "MelvorBase:Defence";
        internal const string Hitpoints = "MelvorBase:Hitpoints";
        internal const string Ranged = "MelvorBase:Ranged";
        internal const string Magic = "MelvorBase:Magic";
        internal const string Prayer = "MelvorBase:Prayer";
        internal const string Slayer = "MelvorBase:Slayer";
        internal const string Woodcutting = "MelvorBase:Woodcutting";
        internal const string Mining = "MelvorBase:Mining";
        internal const string Fishing = "MelvorBase:Fishing";
        internal const string Firemaking = "MelvorBase:Firemaking";
        internal const string Cooking = "MelvorBase:Cooking";
        internal const string Smithing = "MelvorBase:Smithing";
        internal const string Fletching = "MelvorBase:Fletching";
        internal const string Crafting = "MelvorBase:Crafting";
        internal const string Runecrafting = "MelvorBase:Runecrafting";
        internal const string Herblore = "MelvorBase:Herblore";
        internal const string Hunting = "MelvorBase:Hunting";
        internal const string Beastcrafting = "MelvorBase:Beastcrafting";
        internal const string Astrology = "MelvorBase:Astrology";
        internal const string Agility = "MelvorBase:Agility";
        internal const string Thieving = "MelvorBase:Thieving";
        internal const string Farming = "MelvorBase:Farming";
        internal const string Ranching = "MelvorBase:Ranching";

        // Support Entities (LocalIds)
        internal const string BankLocal = "Bank";
        internal const string ShopLocal = "Shop";
        internal const string QuestsLocal = "Quests";
        internal const string CombatLocal = "Combat";

        // Currencies (LocalIds)
        internal const string GoldPiecesLocal = "GoldPieces";
        internal const string PrayerPointsLocal = "PrayerPoints";

        // Equipment slots (LocalIds)
        internal const string WeaponSlotLocal = "Weapon";
        internal const string AmmoSlotLocal = "Ammo";
        internal const string OffhandSlotLocal = "Offhand";

        // Referenced items
        internal const string Junk = "MelvorBase:Junk";
        internal const string EmptyBirdNest = "MelvorBase:EmptyBirdNest";
        internal const string EmptyEagleNest = "MelvorBase:EmptyEagleNest";
        internal const string Soot = "MelvorBase:Soot";
        internal const string EmptyVialLocal = "EmptyVial";
        internal const string GeodeDustLocal = "GeodeDust";
        internal const string GrainLocal = "Grain";
        internal const string DesertHatLocal = "DesertHat";
        internal const string SlayerChallengeContractLocal = "SlayerChallengeContract";
        internal const string MonsterLureLocal = "MonsterLure";

        // Category / special task references
        internal const string FiremakingPrayerCategoryLocal = "Prayer";
        internal const string FiremakingLanternsCategoryLocal = "Lanterns";
        internal const string MiningTask16 = "MelvorBase:MiningTask16";
        internal const string MiningTask19 = "MelvorBase:MiningTask19";
        internal const string MiningTask77 = "MelvorBase:MiningTask77";

        internal static readonly GameIdEntry[] CheckedEntries =
        {
            new(Attack, GameIdKind.SkillEntity),
            new(Strength, GameIdKind.SkillEntity),
            new(Defence, GameIdKind.SkillEntity),
            new(Hitpoints, GameIdKind.SkillEntity),
            new(Ranged, GameIdKind.SkillEntity),
            new(Magic, GameIdKind.SkillEntity),
            new(Prayer, GameIdKind.SkillEntity),
            new(Slayer, GameIdKind.SkillEntity),
            new(Woodcutting, GameIdKind.SkillEntity),
            new(Mining, GameIdKind.SkillEntity),
            new(Fishing, GameIdKind.SkillEntity),
            new(Firemaking, GameIdKind.SkillEntity),
            new(Cooking, GameIdKind.SkillEntity),
            new(Smithing, GameIdKind.SkillEntity),
            new(Fletching, GameIdKind.SkillEntity),
            new(Crafting, GameIdKind.SkillEntity),
            new(Runecrafting, GameIdKind.SkillEntity),
            new(Herblore, GameIdKind.SkillEntity),
            new(Hunting, GameIdKind.SkillEntity),
            new(Beastcrafting, GameIdKind.SkillEntity),
            new(Astrology, GameIdKind.SkillEntity),
            new(Agility, GameIdKind.SkillEntity),
            new(Thieving, GameIdKind.SkillEntity),
            new(Farming, GameIdKind.SkillEntity),
            new(Ranching, GameIdKind.SkillEntity),
            new(GoldPiecesLocal, GameIdKind.Currency),
            new(PrayerPointsLocal, GameIdKind.Currency),
            new(WeaponSlotLocal, GameIdKind.EquipmentSlot),
            new(AmmoSlotLocal, GameIdKind.EquipmentSlot),
            new(OffhandSlotLocal, GameIdKind.EquipmentSlot),
            new(Junk, GameIdKind.Item),
            new(EmptyBirdNest, GameIdKind.Item),
            new(EmptyEagleNest, GameIdKind.Item),
            new(Soot, GameIdKind.Item),
            new(EmptyVialLocal, GameIdKind.Item),
            new(GeodeDustLocal, GameIdKind.Item),
            new(GrainLocal, GameIdKind.Item),
            new(DesertHatLocal, GameIdKind.Item),
            new(SlayerChallengeContractLocal, GameIdKind.Item),
            new(MonsterLureLocal, GameIdKind.Item, Optional: true),
            new(FiremakingPrayerCategoryLocal, GameIdKind.FiremakingCategory),
            new(FiremakingLanternsCategoryLocal, GameIdKind.FiremakingCategory),
            new(MiningTask16, GameIdKind.MasteryTask),
            new(MiningTask19, GameIdKind.MasteryTask),
            new(MiningTask77, GameIdKind.MasteryTask)
        };

        internal static IReadOnlyList<string> LastMissingIds { get; private set; } = Array.Empty<string>();

        internal static void ResetSessionState() => LastMissingIds = Array.Empty<string>();

        internal static bool ExistsInCache(StaticGameCache cache, GameIdEntry entry)
        {
            switch (entry.Kind)
            {
                case GameIdKind.SkillEntity:
                    return cache.SkillById.ContainsKey(entry.IdOrLocalId);
                case GameIdKind.Currency:
                    if (string.Equals(entry.IdOrLocalId, GoldPiecesLocal, StringComparison.OrdinalIgnoreCase))
                        return cache.GoldCurrency != null;
                    foreach (var curr in cache.Game.Data.GetDataRegistryOutput<Currency>().GetAllObjects())
                        if (string.Equals(curr.LocalId, entry.IdOrLocalId, StringComparison.OrdinalIgnoreCase))
                            return true;
                    return false;
                case GameIdKind.Item:
                    if (entry.IdOrLocalId.Contains(':', StringComparison.Ordinal))
                        return cache.Game.Data.TryGetObject<Item>(entry.IdOrLocalId, out _);
                    return cache.ItemByLocalId.ContainsKey(entry.IdOrLocalId);
                case GameIdKind.EquipmentSlot:
                    foreach (var slot in cache.AllEquipmentSlots)
                        if (string.Equals(slot.LocalId, entry.IdOrLocalId, StringComparison.OrdinalIgnoreCase))
                            return true;
                    return false;
                case GameIdKind.FiremakingCategory:
                    foreach (var cat in cache.Game.Data.GetDataRegistryOutput<GamesByMalcs.Melvor2.Data.Recipes.RecipeCategory>().GetAllObjects())
                        if (string.Equals(cat.LocalId, entry.IdOrLocalId, StringComparison.OrdinalIgnoreCase))
                            return true;
                    return false;
                case GameIdKind.MasteryTask:
                    return cache.TaskCanonicalIndexBySkill.TryGetValue(Mining, out var byTask)
                        && (byTask.ContainsKey(entry.IdOrLocalId)
                            || (entry.IdOrLocalId.StartsWith("MelvorBase:", StringComparison.Ordinal)
                                && byTask.ContainsKey(entry.IdOrLocalId["MelvorBase:".Length..])));
                default:
                    return false;
            }
        }

        internal static IReadOnlyList<string> ValidateAtStartup(Game? game, StaticGameCache? cache)
        {
            if (game == null || cache == null || cache.SkillEntities.Count == 0)
            {
                LastMissingIds = Array.Empty<string>();
                return LastMissingIds;
            }

            var missing = new List<string>();
            foreach (var entry in CheckedEntries)
            {
                if (entry.Optional) continue;
                try
                {
                    if (!ExistsInCache(cache, entry))
                        missing.Add(entry.IdOrLocalId);
                }
                catch
                {
                    missing.Add(entry.IdOrLocalId);
                }
            }

            LastMissingIds = missing;
            if (missing.Count == 0)
            {
                ModHealth.Record("Game IDs", true, $"All {CheckedEntries.Length} checked IDs resolved");
            }
            else
            {
                string detail = $"Missing IDs ({missing.Count}): {string.Join(", ", missing)}";
                ModHealth.Record("Game IDs", false, detail);
                ModNotifications.Post(NoticeLevel.Warning, $"Some expected game IDs were not found ({string.Join(", ", missing)}).");
            }
            return LastMissingIds;
        }
    }
}
