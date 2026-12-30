using System;
using System.Collections.Generic;
using Grimhand.Expedition;
using Grimhand.Expedition.Model;

namespace Grimhand.Persistence
{
    public static class SaveDataMapper
    {
        public static PlayerProfileSaveData ToDto(PlayerProfileState profile)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));

            var dto = new PlayerProfileSaveData
            {
                saveVersion = PlayerProfileState.CurrentSaveVersion,
                lastSavedUtc = DateTime.UtcNow.ToString("o"),
                accountGold = profile.AccountGold,
                collectionCapacity = profile.CollectionCapacity,
                collectionEntries = profile.Collection?.Entries?.ToArray() ?? Array.Empty<string>(),
                collectionEngravedFlags = profile.Collection != null
                    ? ToEngravedFlagsArray(profile.Collection)
                    : Array.Empty<bool>()
            };

            var characters = new List<CharacterMetaProgressDto>();
            if (profile.Meta?.Characters != null)
            {
                foreach (var pair in profile.Meta.Characters)
                {
                    var progress = pair.Value;
                    if (progress == null)
                        continue;

                    characters.Add(new CharacterMetaProgressDto
                    {
                        characterDefinitionId = progress.CharacterDefinitionId,
                        outOfRunLevel = progress.OutOfRunLevel,
                        outOfRunXp = progress.OutOfRunXp,
                        selectedSlot1TalentId = progress.SelectedSlot1TalentId ?? "",
                        selectedSlot2TalentId = progress.SelectedSlot2TalentId ?? ""
                    });
                }
            }

            dto.characters = characters.ToArray();

            var members = new List<CampMemberLoadoutDto>();
            if (profile.Roster?.Members != null)
            {
                foreach (var member in profile.Roster.Members)
                {
                    if (member == null)
                        continue;

                    members.Add(new CampMemberLoadoutDto
                    {
                        characterDefinitionId = member.CharacterDefinitionId ?? "",
                        displayName = member.DisplayName ?? "",
                        deckCardIds = member.DeckCardIds?.ToArray() ?? Array.Empty<string>(),
                        deckCollectionEntryIndices = member.DeckCollectionEntryIndices?.ToArray() ?? Array.Empty<int>()
                    });
                }
            }

            dto.rosterMembers = members.ToArray();
            dto.hasActiveRun = profile.HasActiveRun;
            if (profile.ActiveRun != null && profile.ActiveRun.HasRun)
            {
                dto.activeRunVersion = profile.ActiveRun.Version;
                dto.activeRunMapStartLayer = profile.ActiveRun.MapStartLayer;
                dto.activeRunSeed = profile.ActiveRun.RunSeed;
                dto.activeRunRngState = profile.ActiveRun.RngState.ToString();
                dto.activeRunMetaGoldSynced = profile.ActiveRun.MetaGoldSyncedRunGold;
                dto.activeRunJson = profile.ActiveRun.RunJson ?? "";
            }

            dto.seenEnemyIds = ToIdArray(profile.Codex?.SeenEnemyIds);
            dto.seenEnemyCardIds = ToIdArray(profile.Codex?.SeenEnemyCardIds);
            dto.seenRelicIds = ToIdArray(profile.Codex?.SeenRelicIds);
            dto.hasCompletedTutorial = profile.HasCompletedTutorial;
            dto.berserkerUnlocked = profile.Meta?.BerserkerUnlocked == true;
            dto.lichUnlocked = profile.Meta?.LichUnlocked == true;
            dto.achievementIds = ToIdArray(profile.Achievements?.Unlocked);
            dto.completedEngravings = profile.Achievements?.CompletedEngravings ?? 0;
            dto.achievementSteamAccountId = profile.Achievements?.SteamAccountId ?? "";
            dto.highestChapterUnlocked = profile.Meta?.HighestChapterUnlocked ?? 1;

            return dto;
        }

        static string[] ToIdArray(HashSet<string> ids)
        {
            if (ids == null || ids.Count == 0)
                return Array.Empty<string>();

            var list = new List<string>(ids.Count);
            foreach (var id in ids)
            {
                if (!string.IsNullOrEmpty(id))
                    list.Add(id);
            }

            list.Sort(StringComparer.Ordinal);
            return list.ToArray();
        }

        public static PlayerProfileState FromDto(PlayerProfileSaveData dto)
        {
            if (dto == null)
                throw new ArgumentNullException(nameof(dto));

            var profile = new PlayerProfileState
            {
                AccountGold = dto.accountGold,
                CollectionCapacity = dto.collectionCapacity > 0
                    ? dto.collectionCapacity
                    : CampCollectionState.DefaultCapacity
            };

            // 旧档默认 30 → 抬到新开局上限 40；已手动升级的更高值保留。
            if (profile.CollectionCapacity < CampCollectionState.DefaultCapacity)
                profile.CollectionCapacity = CampCollectionState.DefaultCapacity;
            if (profile.CollectionCapacity > CampCollectionState.MaxCapacity)
                profile.CollectionCapacity = CampCollectionState.MaxCapacity;

            if (dto.collectionEntries != null)
            {
                for (var i = 0; i < dto.collectionEntries.Length; i++)
                {
                    var entry = dto.collectionEntries[i];
                    var engraved = dto.collectionEngravedFlags != null
                        && i < dto.collectionEngravedFlags.Length
                        && dto.collectionEngravedFlags[i];
                    profile.Collection.TryAddEntry(entry, engraved);
                }
            }

            profile.Collection.EnsureEngravedFlagsAligned();

            if (dto.characters != null)
            {
                foreach (var characterDto in dto.characters)
                {
                    if (characterDto == null || string.IsNullOrEmpty(characterDto.characterDefinitionId))
                        continue;

                    var progress = new CharacterMetaProgress
                    {
                        CharacterDefinitionId = characterDto.characterDefinitionId,
                        OutOfRunLevel = characterDto.outOfRunLevel,
                        OutOfRunXp = characterDto.outOfRunXp,
                        SelectedSlot1TalentId = characterDto.selectedSlot1TalentId ?? "",
                        SelectedSlot2TalentId = characterDto.selectedSlot2TalentId ?? ""
                    };
                    MetaProgressionRules.NormalizeProgress(progress);
                    if(progress.CharacterDefinitionId==TalentCatalog.BerserkerId)TalentRules.PruneInvalidSelections(progress);
                    profile.Meta.Characters[characterDto.characterDefinitionId] = progress;
                }
            }

            if (dto.rosterMembers != null)
            {
                foreach (var memberDto in dto.rosterMembers)
                {
                    if (memberDto == null)
                        continue;

                    var member = new CampMemberLoadout
                    {
                        CharacterDefinitionId = memberDto.characterDefinitionId ?? "",
                        DisplayName = memberDto.displayName ?? ""
                    };

                    if (memberDto.deckCardIds != null)
                    {
                        foreach (var cardId in memberDto.deckCardIds)
                            member.DeckCardIds.Add(cardId ?? "");
                    }

                    if (memberDto.deckCollectionEntryIndices != null)
                    {
                        foreach (var entryIndex in memberDto.deckCollectionEntryIndices)
                            member.DeckCollectionEntryIndices.Add(entryIndex);
                    }

                    CampRosterLoadoutRules.EnsureDeckStructure(member);

                    profile.Roster.Members.Add(member);
                }
            }

            CampRosterLoadoutRules.SanitizeRoster(profile.Roster, profile.Collection, null);

            if (dto.hasActiveRun && !string.IsNullOrWhiteSpace(dto.activeRunJson))
            {
                ulong.TryParse(dto.activeRunRngState, out var rngState);
                profile.ActiveRun = new ActiveRunSnapshot
                {
                    Version = dto.activeRunVersion > 0 ? dto.activeRunVersion : ActiveRunSnapshot.CurrentVersion,
                    MapStartLayer = dto.activeRunMapStartLayer > 0 ? dto.activeRunMapStartLayer : 1,
                    RunSeed = dto.activeRunSeed,
                    RngState = rngState > 0 ? rngState : 1,
                    MetaGoldSyncedRunGold = dto.activeRunMetaGoldSynced,
                    RunJson = dto.activeRunJson
                };
            }

            FillCodexSet(profile.Codex.SeenEnemyIds, dto.seenEnemyIds);
            FillCodexSet(profile.Codex.SeenEnemyCardIds, dto.seenEnemyCardIds);
            FillCodexSet(profile.Codex.SeenRelicIds, dto.seenRelicIds);
            if (dto.saveVersion >= 8)
            {
                FillCodexSet(profile.Achievements.Unlocked, dto.achievementIds);
                profile.Achievements.CompletedEngravings = dto.completedEngravings;
                profile.Achievements.SteamAccountId = dto.achievementSteamAccountId ?? "";
            }
            else
            {
                // V8 extensions are not covered by legacy signatures. Ignore
                // their IDs, counter and owner even if present in the old wire.
                // Retained source flags prove a minimum; removed cards leave no
                // recoverable history. V8's stored counter remains authoritative.
                profile.Achievements.CompletedEngravings = 0;
                for (var i = 0; i < profile.Collection.Entries.Count; i++)
                    if (!string.IsNullOrEmpty(profile.Collection.Entries[i]) && profile.Collection.IsEngravedAt(i))
                        profile.Achievements.CompletedEngravings++;
            }

            // 旧档（<5）视为已完成教程，避免打断已有进度；新档默认 false。
            profile.HasCompletedTutorial = dto.saveVersion < 5 || dto.hasCompletedTutorial;
            // Grandfather existing players. Only the new unlock fields change;
            // collection, currencies, party, progress and active run stay intact.
            profile.Meta.BerserkerUnlocked = dto.saveVersion < 7 || dto.berserkerUnlocked;
            profile.Meta.LichUnlocked = dto.saveVersion < 7 || dto.lichUnlocked;
            profile.Meta.HighestChapterUnlocked = dto.saveVersion >= 9
                ? Math.Max(1, Math.Min(ExpeditionRegionRules.ChapterCount, dto.highestChapterUnlocked))
                : InferHighestChapterFromAchievements(profile.Achievements);
            if(dto.saveVersion<7)
            {
                profile.Meta.GetOrCreate(TalentCatalog.BerserkerId);
                profile.Meta.GetOrCreate(TalentCatalog.LichQueenId);
            }

            return profile;
        }

        /// <summary>旧档没有章节字段：打过第一、二章 Boss 的玩家直接保留进度。</summary>
        static int InferHighestChapterFromAchievements(AchievementProgressState achievements)
        {
            var unlocked = achievements?.Unlocked;
            if (unlocked == null)
                return 1;

            if (unlocked.Contains("ACH_DEFEAT_WARDEN") || unlocked.Contains("ACH_DEFEAT_DARK_KNIGHT"))
                return 3;

            return unlocked.Contains("ACH_DEFEAT_SKELETON_KING") || unlocked.Contains("ACH_DEFEAT_GHOST_QUEEN")
                ? 2
                : 1;
        }

        static bool[] ToEngravedFlagsArray(CampCollectionState collection)
        {
            if (collection == null)
                return Array.Empty<bool>();

            collection.EnsureEngravedFlagsAligned();
            return collection.EngravedFlags.ToArray();
        }

        static void FillCodexSet(HashSet<string> target, string[] source)
        {
            if (target == null || source == null)
                return;

            foreach (var id in source)
            {
                if (!string.IsNullOrEmpty(id))
                    target.Add(id);
            }
        }
    }
}
