using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 零 GC 加权无放回三选一抽卡器：支持满级过滤、前置解锁、防同质化与保底规则。
    /// </summary>
    public static class UpgradeRoller
    {
        private static readonly List<UpgradeDefinition> s_candidates = new List<UpgradeDefinition>(16);
        private static readonly List<UpgradeDefinition> s_filtered = new List<UpgradeDefinition>(16);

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
            int requestedCount = 3)
        {
            if (pool == null || results == null || results.Length == 0 || requestedCount <= 0)
            {
                return 0;
            }

            int maxCount = Mathf.Min(requestedCount, results.Length);
            s_candidates.Clear();

            bool isFullHealth = playerHealth == null || playerHealth.CurrentHealth >= playerHealth.MaxHealth - 0.5f;
            float healthRatio = playerHealth != null ? playerHealth.NormalizedHealth : 1f;

            for (int i = 0; i < pool.Count; i++)
            {
                UpgradeDefinition def = pool[i];
                if (def == null)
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

                // 满血时不抽纯回复词条，避免废卡。
                if (def.Id == UpgradeId.FieldBandage && isFullHealth)
                {
                    continue;
                }

                s_candidates.Add(def);
            }

            if (s_candidates.Count == 0)
            {
                return 0;
            }

            int pickedCount = 0;
            bool needRarityPity = currentLevel > 0 && currentLevel % 5 == 0;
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
                        picked = PickWeighted(s_filtered, healthRatio);
                        if (picked != null && picked.Rarity >= UpgradeRarity.Rare)
                        {
                            needRarityPity = false;
                        }
                    }
                }

                // 槽位 0 优先满足 5 级保底稀有/史诗。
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
                        picked = PickWeighted(s_filtered, healthRatio);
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
                        picked = PickWeighted(s_filtered, healthRatio);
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
                        picked = PickWeighted(s_filtered, healthRatio);
                    }
                }

                if (picked == null)
                {
                    picked = PickWeighted(s_candidates, healthRatio);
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

        private static UpgradeDefinition PickWeighted(List<UpgradeDefinition> list, float healthRatio)
        {
            if (list.Count == 0)
            {
                return null;
            }

            int totalWeight = 0;
            for (int i = 0; i < list.Count; i++)
            {
                totalWeight += ComputeEffectiveWeight(list[i], healthRatio);
            }

            if (totalWeight <= 0)
            {
                return list[Random.Range(0, list.Count)];
            }

            int roll = Random.Range(0, totalWeight);
            int accum = 0;
            for (int i = 0; i < list.Count; i++)
            {
                accum += ComputeEffectiveWeight(list[i], healthRatio);
                if (roll < accum)
                {
                    return list[i];
                }
            }

            return list[list.Count - 1];
        }

        private static int ComputeEffectiveWeight(UpgradeDefinition def, float healthRatio)
        {
            int weight = Mathf.Max(1, def.BaseWeight);

            // 低血量时抬高应急绷带权重，提高生存反馈。
            if (def.Id == UpgradeId.FieldBandage && healthRatio < 0.55f)
            {
                weight = Mathf.RoundToInt(weight * 1.6f);
            }

            return weight;
        }
    }
}
