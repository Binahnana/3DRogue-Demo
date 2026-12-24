using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 零 GC 加权无放回三选一抽卡器：支持满级过滤、前置解锁、防同质化与保底规则。
    /// </summary>
    public static class UpgradeRoller
    {
        public const float MythicUnlockSeconds = 300f;
        public const float LegendaryUnlockSeconds = 180f;
        public const int LegendaryUnlockLevel = 6;

        private static readonly List<UpgradeDefinition> s_candidates = new List<UpgradeDefinition>(24);
        private static readonly List<UpgradeDefinition> s_excludedBackup = new List<UpgradeDefinition>(8);
        private static readonly List<UpgradeDefinition> s_filtered = new List<UpgradeDefinition>(24);
        private static readonly List<UpgradeDefinition> s_nonLegendaryPool = new List<UpgradeDefinition>(24);

        /// <summary>
        /// 判断神话觉醒词条是否已解锁（满 5 分钟 / 300 秒后开放；无时间参数时按波次 >= 5 判定）。
        /// </summary>
        public static bool IsMythicUnlocked(float elapsedSeconds, int currentWaveIndex = 0)
        {
            if (elapsedSeconds >= 0f)
            {
                return elapsedSeconds >= MythicUnlockSeconds;
            }

            return currentWaveIndex >= 5;
        }

        /// <summary>
        /// 判断金色传说词条是否已解锁（需达到 Lv.6，且提供对局时间时满 3 分钟 / 180 秒）。
        /// </summary>
        public static bool IsLegendaryUnlocked(int currentLevel, float elapsedSeconds = -1f)
        {
            return currentLevel >= LegendaryUnlockLevel &&
                   (elapsedSeconds < 0f || elapsedSeconds >= LegendaryUnlockSeconds);
        }

        /// <summary>
        /// 计算等级与局内波次/时间融合后的归一化进度 [0, 1]。
        /// </summary>
        public static float ComputeProgress(int currentLevel, int currentWaveIndex = 0, float elapsedSeconds = -1f)
        {
            float levelProgress = Mathf.Clamp01((Mathf.Max(1, currentLevel) - 1f) / 14f);

            if (elapsedSeconds >= 0f)
            {
                float stageProgress = Mathf.Clamp01(elapsedSeconds / 540f);
                return Mathf.Clamp01(0.50f * levelProgress + 0.50f * stageProgress);
            }

            if (currentWaveIndex > 0)
            {
                float stageProgress = Mathf.Clamp01((currentWaveIndex - 1f) / 6f);
                return Mathf.Clamp01(0.50f * levelProgress + 0.50f * stageProgress);
            }

            return levelProgress;
        }

        /// <summary>
        /// 根据稀有度、归一化进度与当前等级计算动态权重倍率（抑制前期出高阶，后期 SmoothStep 缓升并封顶）。
        /// </summary>
        public static float ComputeRarityWeightMultiplier(int rarity, float progress, int currentLevel)
        {
            float p = Mathf.Clamp01(progress);
            float smooth = p * p * (3f - 2f * p);

            switch (rarity)
            {
                case UpgradeRarity.Common:
                    return Mathf.Lerp(1.32f, 0.78f, smooth);
                case UpgradeRarity.Rare:
                    return Mathf.Lerp(0.84f, 1.16f, smooth);
                case UpgradeRarity.Epic:
                    float epicT = Mathf.Clamp01((p - 0.10f) / 0.90f);
                    float epicSmooth = epicT * epicT * (3f - 2f * epicT);
                    return Mathf.Lerp(0.08f, 0.90f, epicSmooth);
                case UpgradeRarity.Legendary:
                    if (currentLevel < LegendaryUnlockLevel || p < 0.32f)
                    {
                        return 0f;
                    }

                    float legT = Mathf.Clamp01((p - 0.32f) / 0.68f);
                    float legSmooth = legT * legT * (3f - 2f * legT);
                    return Mathf.Lerp(0.06f, 0.80f, legSmooth);
                case UpgradeRarity.Mythic:
                    return 1.0f;
                default:
                    return 1.0f;
            }
        }

        /// <summary>
        /// 按规则抽取最多 requestedCount 张不重复升级卡，结果写入 results。
        /// </summary>
        /// <returns>实际抽到的卡片数量。</returns>
        public static int RollChoices(
            IReadOnlyList<UpgradeDefinition> pool,
            PlayerUpgradeState upgradeState,
            PlayerHealth playerHealth,
            int currentLevel,
            UpgradeDefinition[] results,
            int requestedCount = 3,
            UpgradeDefinition[] excludedPrevious = null,
            int excludedCount = 0,
            int currentWaveIndex = 0,
            float elapsedSeconds = -1f)
        {
            if (pool == null || results == null || results.Length == 0 || requestedCount <= 0)
            {
                return 0;
            }

            int maxCount = Mathf.Min(requestedCount, results.Length);
            s_candidates.Clear();
            s_excludedBackup.Clear();

            float progress = ComputeProgress(currentLevel, currentWaveIndex, elapsedSeconds);
            bool mythicUnlocked = IsMythicUnlocked(elapsedSeconds, currentWaveIndex);
            bool legendaryUnlocked = IsLegendaryUnlocked(currentLevel, elapsedSeconds);
            float healthRatio = playerHealth != null ? playerHealth.NormalizedHealth : 1f;
            bool shouldBlockBandage = playerHealth == null || healthRatio >= 0.70f;
            int safeExcludedCount = excludedPrevious != null ? Mathf.Min(excludedCount, excludedPrevious.Length) : 0;

            for (int i = 0; i < pool.Count; i++)
            {
                UpgradeDefinition def = pool[i];
                if (def == null)
                {
                    continue;
                }

                // 神话满 5 分钟解锁，传说需 Lv.6 且满 3 分钟解锁。
                if (def.Rarity == UpgradeRarity.Mythic && !mythicUnlocked)
                {
                    continue;
                }

                if (def.Rarity == UpgradeRarity.Legendary && !legendaryUnlocked)
                {
                    continue;
                }

                int currentStack = upgradeState != null ? upgradeState.GetStackCount(def.Id) : 0;
                if (def.MaxStacks > 0 && currentStack >= def.MaxStacks)
                {
                    continue;
                }

                if (def.RequiredUpgradeId != 0 &&
                    (upgradeState == null || upgradeState.GetStackCount(def.RequiredUpgradeId) < def.RequiredMinStack))
                {
                    continue;
                }

                if (def.RequiredUpgradeId2 != 0 &&
                    (upgradeState == null || upgradeState.GetStackCount(def.RequiredUpgradeId2) < def.RequiredMinStack2))
                {
                    continue;
                }

                // 70% 血及以上时不抽应急绷带，防止浪费选卡槽。
                if (def.Id == UpgradeId.FieldBandage && shouldBlockBandage)
                {
                    continue;
                }

                if (safeExcludedCount > 0 && IsExcluded(def.Id, excludedPrevious, safeExcludedCount))
                {
                    s_excludedBackup.Add(def);
                    continue;
                }

                s_candidates.Add(def);
            }

            if (s_candidates.Count < maxCount && s_excludedBackup.Count > 0)
            {
                for (int i = 0; i < s_excludedBackup.Count; i++)
                {
                    s_candidates.Add(s_excludedBackup[i]);
                }
            }

            if (s_candidates.Count == 0)
            {
                return 0;
            }

            int pickedCount = 0;
            bool needEpicPity = currentLevel >= 5 && currentLevel % 5 == 0;
            bool needRarityPity = currentLevel == 2 || currentLevel % 2 == 0 || currentLevel % 5 == 0;
            bool needOffensivePity = currentLevel > 0 && currentLevel % 2 == 0;

            while (pickedCount < maxCount && s_candidates.Count > 0)
            {
                UpgradeDefinition picked = null;

                // 槽位 0 优先保底弹出已解锁的双前置觉醒卡，保证构筑成型正反馈。
                if (pickedCount == 0)
                {
                    s_filtered.Clear();
                    for (int i = 0; i < s_candidates.Count; i++)
                    {
                        if (s_candidates[i].IsEvolution)
                        {
                            s_filtered.Add(s_candidates[i]);
                        }
                    }

                    if (s_filtered.Count > 0)
                    {
                        picked = PickWeighted(s_filtered, healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
                        if (picked != null)
                        {
                            if (picked.Rarity >= UpgradeRarity.Epic)
                            {
                                needEpicPity = false;
                            }
                            if (picked.Rarity >= UpgradeRarity.Rare)
                            {
                                needRarityPity = false;
                            }
                        }
                    }
                }

                // 槽位 0 优先满足 Lv.5 / Lv.10 / Lv.15 里程碑史诗保底（Lv.5 仅给纯史诗避免硬塞金卡）。
                if (picked == null && needEpicPity && !HasRarityAtLeast(results, pickedCount, UpgradeRarity.Epic))
                {
                    s_filtered.Clear();
                    if (currentLevel <= 5)
                    {
                        for (int i = 0; i < s_candidates.Count; i++)
                        {
                            if (s_candidates[i].Rarity == UpgradeRarity.Epic)
                            {
                                s_filtered.Add(s_candidates[i]);
                            }
                        }
                    }

                    if (s_filtered.Count == 0)
                    {
                        for (int i = 0; i < s_candidates.Count; i++)
                        {
                            if (s_candidates[i].Rarity >= UpgradeRarity.Epic)
                            {
                                s_filtered.Add(s_candidates[i]);
                            }
                        }
                    }

                    if (s_filtered.Count > 0)
                    {
                        List<UpgradeDefinition> poolToPick = ApplyLegendaryCap(s_filtered, results, pickedCount);
                        picked = PickWeighted(poolToPick, healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
                        needEpicPity = false;
                        needRarityPity = false;
                    }
                    else
                    {
                        needEpicPity = false;
                        needRarityPity = true;
                    }
                }

                // Lv.2、偶数级或 5 级倍数保底稀有及以上。
                if (picked == null && needRarityPity && !HasRarityAtLeast(results, pickedCount, UpgradeRarity.Rare))
                {
                    s_filtered.Clear();
                    for (int i = 0; i < s_candidates.Count; i++)
                    {
                        if (s_candidates[i].Rarity >= UpgradeRarity.Rare)
                        {
                            s_filtered.Add(s_candidates[i]);
                        }
                    }

                    if (s_filtered.Count > 0)
                    {
                        List<UpgradeDefinition> poolToPick = ApplyLegendaryCap(s_filtered, results, pickedCount);
                        picked = PickWeighted(poolToPick, healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
                        needRarityPity = false;
                    }
                }

                // 偶数级至少保底 1 张输出/机制词条，避免后期打不动精英。
                if (picked == null && pickedCount == maxCount - 1 && needOffensivePity && !HasOffensive(results, pickedCount))
                {
                    s_filtered.Clear();
                    for (int i = 0; i < s_candidates.Count; i++)
                    {
                        if (s_candidates[i].IsOffensive)
                        {
                            s_filtered.Add(s_candidates[i]);
                        }
                    }

                    if (s_filtered.Count > 0)
                    {
                        List<UpgradeDefinition> poolToPick = ApplyLegendaryCap(s_filtered, results, pickedCount);
                        picked = PickWeighted(poolToPick, healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
                        needOffensivePity = false;
                    }
                }

                // 防同质化：第 3 张优先避开前两张相同的分类。
                if (picked == null && pickedCount >= 2 && results[0].Category == results[1].Category)
                {
                    int repeatedCategory = results[0].Category;
                    s_filtered.Clear();
                    for (int i = 0; i < s_candidates.Count; i++)
                    {
                        if (s_candidates[i].Category != repeatedCategory)
                        {
                            s_filtered.Add(s_candidates[i]);
                        }
                    }

                    if (s_filtered.Count > 0)
                    {
                        List<UpgradeDefinition> poolToPick = ApplyLegendaryCap(s_filtered, results, pickedCount);
                        picked = PickWeighted(poolToPick, healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
                    }
                }

                if (picked == null)
                {
                    List<UpgradeDefinition> poolToPick = ApplyLegendaryCap(s_candidates, results, pickedCount);
                    picked = PickWeighted(poolToPick, healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
                }

                if (picked == null)
                {
                    break;
                }

                results[pickedCount++] = picked;
                s_candidates.Remove(picked);
            }

            return pickedCount;
        }

        private static bool IsExcluded(int id, UpgradeDefinition[] excludedPrevious, int excludedCount)
        {
            for (int i = 0; i < excludedCount; i++)
            {
                UpgradeDefinition ex = excludedPrevious[i];
                if (ex != null && ex.Id == id)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasRarity(UpgradeDefinition[] results, int count, int targetRarity)
        {
            for (int i = 0; i < count; i++)
            {
                if (results[i] != null && results[i].Rarity == targetRarity)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasRarityAtLeast(UpgradeDefinition[] results, int count, int minRarity)
        {
            for (int i = 0; i < count; i++)
            {
                if (results[i] != null && results[i].Rarity >= minRarity)
                {
                    return true;
                }
            }

            return false;
        }

        private static List<UpgradeDefinition> ApplyLegendaryCap(
            List<UpgradeDefinition> source,
            UpgradeDefinition[] results,
            int pickedCount)
        {
            if (!HasRarity(results, pickedCount, UpgradeRarity.Legendary))
            {
                return source;
            }

            s_nonLegendaryPool.Clear();
            for (int i = 0; i < source.Count; i++)
            {
                if (source[i].Rarity != UpgradeRarity.Legendary)
                {
                    s_nonLegendaryPool.Add(source[i]);
                }
            }

            return s_nonLegendaryPool.Count > 0 ? s_nonLegendaryPool : source;
        }

        private static bool HasOffensive(UpgradeDefinition[] results, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (results[i] != null && results[i].IsOffensive)
                {
                    return true;
                }
            }

            return false;
        }

        private static UpgradeDefinition PickWeighted(
            List<UpgradeDefinition> list,
            float healthRatio,
            PlayerUpgradeState upgradeState,
            int currentLevel,
            float progress,
            bool mythicUnlocked)
        {
            if (list.Count == 0)
            {
                return null;
            }

            float totalWeight = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                totalWeight += ComputeEffectiveWeight(list[i], healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
            }

            if (totalWeight <= 0f)
            {
                return list[Random.Range(0, list.Count)];
            }

            float roll = Random.Range(0f, totalWeight);
            float accum = 0f;
            UpgradeDefinition lastPositive = null;
            for (int i = 0; i < list.Count; i++)
            {
                float w = ComputeEffectiveWeight(list[i], healthRatio, upgradeState, currentLevel, progress, mythicUnlocked);
                if (w <= 0f)
                {
                    continue;
                }

                lastPositive = list[i];
                accum += w;
                if (roll < accum)
                {
                    return list[i];
                }
            }

            return lastPositive ?? list[list.Count - 1];
        }

        private static float ComputeEffectiveWeight(
            UpgradeDefinition def,
            float healthRatio,
            PlayerUpgradeState upgradeState,
            int currentLevel,
            float progress,
            bool mythicUnlocked)
        {
            float weight = Mathf.Max(1, def.BaseWeight);

            // 动态进度稀有度曲线（抑制前期出高阶，未解锁时直接返回 0，防止被保底权重复活）。
            float rarityMultiplier = ComputeRarityWeightMultiplier(def.Rarity, progress, currentLevel);
            if (rarityMultiplier <= 0f)
            {
                return 0f;
            }

            weight *= rarityMultiplier;

            // 低血量时抬高应急绷带权重，提高生存反馈。
            if (def.Id == UpgradeId.FieldBandage && healthRatio < 0.45f)
            {
                weight *= 1.75f;
            }

            // 前 3 级仅对稀有机制词条做轻量过渡引导，绝不对史诗/传说提前抬权。
            if (currentLevel <= 3 && def.Rarity == UpgradeRarity.Rare && def.Category == UpgradeCategory.Special)
            {
                weight *= 1.12f;
            }

            // 构筑导向：仅在中后期或神话解锁后适度提高未达标觉醒前置权重，避免前期隐性抬高元素史诗词条。
            if (upgradeState != null &&
                !def.IsEvolution &&
                (mythicUnlocked || progress >= 0.45f) &&
                HasSynergyPartnerOwned(def.Id, upgradeState))
            {
                weight *= 1.45f;
            }

            return Mathf.Max(0.05f, weight);
        }

        private static bool HasSynergyPartnerOwned(int upgradeId, PlayerUpgradeState upgradeState)
        {
            IReadOnlyList<UpgradeDefinition> all = DefaultUpgradeTable.All;
            int selfStack = upgradeState.GetStackCount(upgradeId);

            for (int i = 0; i < all.Count; i++)
            {
                UpgradeDefinition evo = all[i];
                if (evo == null || !evo.IsEvolution)
                {
                    continue;
                }

                if (upgradeState.GetStackCount(evo.Id) > 0)
                {
                    continue;
                }

                if (evo.RequiredUpgradeId == upgradeId)
                {
                    if (selfStack < evo.RequiredMinStack && upgradeState.GetStackCount(evo.RequiredUpgradeId2) > 0)
                    {
                        return true;
                    }
                }
                else if (evo.RequiredUpgradeId2 == upgradeId)
                {
                    if (selfStack < evo.RequiredMinStack2 && upgradeState.GetStackCount(evo.RequiredUpgradeId) > 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
