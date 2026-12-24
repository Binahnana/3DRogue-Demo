using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>
    /// 玩家与敌人硬碰撞过滤协调器：
    /// 通过 Physics.IgnoreCollision 解除玩家 CharacterController 与存活敌人非 Trigger 碰撞体之间的硬卡死阻挡，
    /// 同时完整保留敌人碰撞体用于子弹命中、Raycast 检测与物理查询。
    /// </summary>
    public static class CharacterCollisionFilter
    {
        private static readonly List<CharacterController> s_players = new List<CharacterController>(4);
        private static readonly HashSet<Collider> s_enemyColliderSet = new HashSet<Collider>();
        private static readonly List<Collider> s_enemyColliders = new List<Collider>(64);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_players.Clear();
            s_enemyColliderSet.Clear();
            s_enemyColliders.Clear();
        }

        /// <summary>当前已注册的活跃玩家 CharacterController 数量。</summary>
        public static int RegisteredPlayerCount => s_players.Count;

        /// <summary>当前已注册的活跃敌人碰撞体数量。</summary>
        public static int RegisteredEnemyColliderCount => s_enemyColliders.Count;

        /// <summary>注册玩家 CharacterController，并对所有当前活跃的敌人碰撞体应用忽略碰撞。</summary>
        public static void RegisterPlayer(CharacterController player)
        {
            if (player == null)
            {
                return;
            }

            if (!s_players.Contains(player))
            {
                s_players.Add(player);
            }

            ApplyIgnoreAgainstAllEnemies(player);
        }

        /// <summary>注销玩家 CharacterController。</summary>
        public static void UnregisterPlayer(CharacterController player)
        {
            if (player == null)
            {
                return;
            }

            s_players.Remove(player);
        }

        /// <summary>注册一组敌人非 Trigger 碰撞体，并对所有已注册玩家应用忽略碰撞。</summary>
        public static void RegisterEnemyColliders(Collider[] colliders)
        {
            if (colliders == null || colliders.Length == 0)
            {
                return;
            }

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                if (s_enemyColliderSet.Add(col))
                {
                    s_enemyColliders.Add(col);
                }

                ApplyIgnoreAgainstAllPlayers(col);
            }
        }

        /// <summary>
        /// 刷新一组敌人碰撞体的忽略碰撞状态。
        /// Unity PhysX 在 Collider 或 GameObject 禁用再启用后会重置 IgnoreCollision，因此重新启用后必须调用此方法。
        /// </summary>
        public static void RefreshEnemyColliders(Collider[] colliders)
        {
            RegisterEnemyColliders(colliders);
        }

        /// <summary>注销一组敌人碰撞体。</summary>
        public static void UnregisterEnemyColliders(Collider[] colliders)
        {
            if (colliders == null || colliders.Length == 0)
            {
                return;
            }

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null)
                {
                    continue;
                }

                if (s_enemyColliderSet.Remove(col))
                {
                    s_enemyColliders.Remove(col);
                }
            }
        }

        private static void ApplyIgnoreAgainstAllEnemies(CharacterController player)
        {
            if (!IsActiveCharacterController(player))
            {
                return;
            }

            for (int i = s_enemyColliders.Count - 1; i >= 0; i--)
            {
                Collider col = s_enemyColliders[i];
                if (col == null)
                {
                    s_enemyColliders.RemoveAt(i);
                    continue;
                }

                if (IsActiveSolidCollider(col))
                {
                    Physics.IgnoreCollision(player, col, true);
                }
            }
        }

        private static void ApplyIgnoreAgainstAllPlayers(Collider enemyCol)
        {
            if (!IsActiveSolidCollider(enemyCol))
            {
                return;
            }

            for (int i = s_players.Count - 1; i >= 0; i--)
            {
                CharacterController player = s_players[i];
                if (player == null)
                {
                    s_players.RemoveAt(i);
                    continue;
                }

                if (IsActiveCharacterController(player))
                {
                    Physics.IgnoreCollision(player, enemyCol, true);
                }
            }
        }

        private static bool IsActiveCharacterController(CharacterController cc)
        {
            return cc != null && cc.enabled && cc.gameObject.activeInHierarchy;
        }

        private static bool IsActiveSolidCollider(Collider col)
        {
            return col != null && !col.isTrigger && col.enabled && col.gameObject.activeInHierarchy;
        }
    }
}
