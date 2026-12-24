using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    public sealed class PlayerVoiceAudioPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Resource/Prefab/Player.prefab";
        private const string RunSceneName = "Run";

        private readonly List<GameObject> _spawnedObjects = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            Time.timeScale = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            for (int i = 0; i < _spawnedObjects.Count; i++)
            {
                if (_spawnedObjects[i] != null)
                {
                    Object.Destroy(_spawnedObjects[i]);
                }
            }

            _spawnedObjects.Clear();
        }

        private GameObject InstantiatePlayerFromPrefab(
            out PlayerController controller,
            out PlayerHealth health,
            out PistolWeapon weapon)
        {
            if (Object.FindFirstObjectByType<AudioListener>() == null)
            {
                var listenerGo = new GameObject("TempAudioListener");
                listenerGo.AddComponent<AudioListener>();
                _spawnedObjects.Add(listenerGo);
            }

#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"未找到玩家预制体: {PlayerPrefabPath}");
            var playerGo = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            playerGo.name = "TestPlayerVoiceHost";
            _spawnedObjects.Add(playerGo);

            controller = playerGo.GetComponent<PlayerController>();
            health = playerGo.GetComponent<PlayerHealth>();
            weapon = playerGo.GetComponent<PistolWeapon>();
            Assert.IsNotNull(controller, "Player.prefab 缺少 PlayerController。");
            Assert.IsNotNull(health, "Player.prefab 缺少 PlayerHealth。");
            Assert.IsNotNull(weapon, "Player.prefab 缺少 PistolWeapon。");
            return playerGo;
#else
            controller = null;
            health = null;
            weapon = null;
            Assert.Fail("此测试仅在 Editor PlayMode 下运行。");
            return null;
#endif
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator PlayerPrefab_HasHurtAndDeathAudioWiredOnDedicatedVoiceSource()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"未找到玩家预制体: {PlayerPrefabPath}");

            var health = prefab.GetComponent<PlayerHealth>();
            var weapon = prefab.GetComponent<PistolWeapon>();
            Assert.IsNotNull(health, "Player.prefab 根节点缺少 PlayerHealth。");
            Assert.IsNotNull(weapon, "Player.prefab 根节点缺少 PistolWeapon。");

            var hso = new UnityEditor.SerializedObject(health);
            var wso = new UnityEditor.SerializedObject(weapon);

            var voiceSource = hso.FindProperty("_voiceAudioSource").objectReferenceValue as AudioSource;
            var weaponSource = wso.FindProperty("_audioSource").objectReferenceValue as AudioSource;
            var hurtClip = hso.FindProperty("_hurtClip").objectReferenceValue as AudioClip;
            var deathClip = hso.FindProperty("_deathClip").objectReferenceValue as AudioClip;
            float invuln = hso.FindProperty("_invulnerabilityDuration").floatValue;

            Assert.IsNotNull(voiceSource, "PlayerHealth._voiceAudioSource 未绑定。");
            Assert.AreEqual("PlayerVoiceAudio", voiceSource.gameObject.name, "人声音频源应挂载于独立子对象 PlayerVoiceAudio。");
            Assert.IsFalse(ReferenceEquals(voiceSource, weaponSource), "PlayerHealth._voiceAudioSource 必须与 PistolWeapon._audioSource 实例隔离。");
            Assert.IsFalse(voiceSource.playOnAwake, "PlayerVoiceAudio 不应开启 playOnAwake。");
            Assert.IsFalse(voiceSource.loop, "PlayerVoiceAudio 不应开启 loop。");
            Assert.AreEqual(0f, voiceSource.spatialBlend, 0.001f, "PlayerVoiceAudio 应为 2D (spatialBlend = 0)。");

            Assert.IsNotNull(hurtClip, "PlayerHealth._hurtClip 未绑定。");
            Assert.AreEqual("hurt", hurtClip.name, "受伤音效剪辑应为 hurt.mp3。");

            Assert.IsNotNull(deathClip, "PlayerHealth._deathClip 未绑定。");
            Assert.AreEqual("dead", deathClip.name, "死亡音效剪辑应为 dead.mp3。");

            Assert.GreaterOrEqual(invuln, 0.75f, "Player.prefab 受击无敌帧应保持 >= 0.75s。");

            yield return null;
        }
#endif

        [UnityTest]
        public IEnumerator RunScene_PlayerInheritsHurtAndDeathAudio()
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(RunSceneName, LoadSceneMode.Single);
            Assert.IsNotNull(op, $"无法加载玩法场景: {RunSceneName}");
            while (!op.isDone)
            {
                yield return null;
            }

            yield return null;
            yield return null;

            GameObject playerGo = GameObject.Find("Player");
            Assert.IsNotNull(playerGo, "Run 场景中未找到 /Player。");

            var health = playerGo.GetComponent<PlayerHealth>();
            var weapon = playerGo.GetComponent<PistolWeapon>();
            Assert.IsNotNull(health, "Run 场景 /Player 缺少 PlayerHealth。");
            Assert.IsNotNull(weapon, "Run 场景 /Player 缺少 PistolWeapon。");

            Assert.IsNotNull(health.HurtClip, "Run 场景 /Player 未继承 HurtClip。");
            Assert.AreEqual("hurt", health.HurtClip.name);
            Assert.IsNotNull(health.DeathClip, "Run 场景 /Player 未继承 DeathClip。");
            Assert.AreEqual("dead", health.DeathClip.name);
            Assert.IsNotNull(health.VoiceAudioSource, "Run 场景 /Player 缺少 VoiceAudioSource。");
            Assert.AreEqual("PlayerVoiceAudio", health.VoiceAudioSource.gameObject.name);

#if UNITY_EDITOR
            var wso = new UnityEditor.SerializedObject(weapon);
            var weaponSource = wso.FindProperty("_audioSource").objectReferenceValue as AudioSource;
            Assert.IsFalse(ReferenceEquals(health.VoiceAudioSource, weaponSource), "Run 场景 /Player 的人声源必须与武器根声道隔离。");
#endif
        }

        [UnityTest]
        public IEnumerator PlayerHealth_TakeDamage_PlaysHurt_AndShieldOrBloodPactDoesNotPlayHurt_AndDoesNotCutReload()
        {
            GameObject playerGo = InstantiatePlayerFromPrefab(out var controller, out var health, out var weapon);
            yield return null;

            health.ConfigureForTesting(maxHealth: 100f, invulnerabilityDuration: 0f, triggerPlayerHitOnDamage: true);
            health.ConfigureAudioForTesting(hurtAudioCooldown: 0f);

            // 1. 血之契约非致死自损不播受伤音
            float consumed = health.ConsumeHealthNonLethal(15f);
            Assert.Greater(consumed, 0f, "ConsumeHealthNonLethal 应成功扣除血量。");
            Assert.IsFalse(health.IsHurtAudioPlaying, "血之契约自损不应播放受伤音效。");

            // 2. 护盾全额吸收不播受伤音
            health.AddShield(40f);
            Assert.IsTrue(health.TakeDamage(30f));
            Assert.IsFalse(health.IsHurtAudioPlaying, "护盾 100% 吸收伤害时不应播放受伤音效。");

            // 消耗掉剩余护盾以便后续真实扣血
            health.AddShield(0f);
            Assert.IsTrue(weapon.TryFire(playerGo.transform.position + Vector3.forward * 10f), "需消耗 1 发子弹以便换弹。");

            // 3. 坚定装填免疫打断时，真实扣血同时播放 hurt 与 reload，互不掐断
            controller.SetReloadInterruptImmune(true);
            controller.ActionStateMachine.ChangeState(PlayerActionStateId.Reload);
            Assert.AreEqual(PlayerActionStateId.Reload, controller.CurrentActionState, "应已进入 Reload 动作状态。");
            Assert.IsTrue(weapon.IsReloadAudioPlaying, "进入换弹后换弹音效必须正在播放。");

            Assert.IsTrue(health.TakeDamage(25f));
            Assert.IsTrue(health.IsHurtAudioPlaying, "真实非致死扣血后应播放受伤音效。");
            Assert.IsTrue(weapon.IsReloadAudioPlaying, "坚定装填受击时不得掐断换弹音效。");
            Assert.AreEqual(PlayerActionStateId.Reload, controller.CurrentActionState, "坚定装填受击后仍应保持在 Reload 状态。");

            // 4. 非坚定装填受击打断换弹时，CancelReload 停止换弹音效，但绝不得掐断受伤音效
            controller.SetReloadInterruptImmune(false);
            Assert.IsTrue(health.TakeDamage(20f));
            Assert.IsFalse(weapon.IsReloadAudioPlaying, "受击打断换弹后换弹音效必须立即停止。");
            Assert.IsTrue(health.IsHurtAudioPlaying, "CancelReload 绝不能掐断独立声道上的受伤音效。");
        }

        [UnityTest]
        public IEnumerator PlayerHealth_FatalDamage_PlaysDeathOnly_AndDoesNotPauseOnTimeScaleZero()
        {
            InstantiatePlayerFromPrefab(out _, out var health, out _);
            yield return null;

            health.ConfigureForTesting(maxHealth: 100f, invulnerabilityDuration: 0f, triggerPlayerHitOnDamage: true);

            Assert.IsTrue(health.TakeDamage(999f));
            Assert.IsFalse(health.IsAlive, "致死伤害后玩家应死亡。");
            Assert.IsTrue(health.IsDeathAudioPlaying, "致死伤害后应播放死亡音效。");
            Assert.IsFalse(health.IsHurtAudioPlaying, "致死伤害不得同时播放受伤音效。");

            Time.timeScale = 0f;
            yield return null;
            yield return null;

            Assert.IsTrue(health.IsDeathAudioPlaying, "死亡音效在 Time.timeScale = 0 时不得被暂停。");
            Assert.IsFalse(health.IsVoiceAudioPaused, "死亡音效期间 IsVoiceAudioPaused 应保持 false。");

            health.ResetHealth();
            Assert.IsFalse(health.IsDeathAudioPlaying, "ResetHealth 后应停止死亡音效。");
            Assert.IsFalse(health.IsHurtAudioPlaying, "ResetHealth 后不应处于受伤音效播放状态。");
        }

        [UnityTest]
        public IEnumerator PlayerHealth_HurtAudio_PausesAndResumesOnTimeScaleZero()
        {
            InstantiatePlayerFromPrefab(out _, out var health, out _);
            yield return null;

            health.ConfigureForTesting(maxHealth: 100f, invulnerabilityDuration: 0f, triggerPlayerHitOnDamage: false);

            Assert.IsTrue(health.TakeDamage(20f));
            Assert.IsTrue(health.IsHurtAudioPlaying, "非致死扣血后受伤音效必须正在播放。");

            yield return null;
            Assert.IsTrue(health.IsHurtAudioPlaying, "第 2 帧受伤音效仍应正在播放。");

            Time.timeScale = 0f;
            yield return null;
            yield return null;

            Assert.IsTrue(health.IsVoiceAudioPaused, "Time.timeScale = 0 时受伤音效必须标记为已暂停。");
            Assert.IsFalse(health.IsHurtAudioPlaying, "Time.timeScale = 0 时 IsHurtAudioPlaying 应返回 false。");

            Time.timeScale = 1f;
            yield return null;
            yield return null;

            Assert.IsFalse(health.IsVoiceAudioPaused, "恢复 Time.timeScale = 1 后应解除暂停标记。");
            Assert.IsTrue(health.IsHurtAudioPlaying, "恢复 Time.timeScale = 1 后受伤音效应继续播放。");
        }
    }
}
