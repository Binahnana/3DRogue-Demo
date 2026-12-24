using System.Collections;
using System.Collections.Generic;
using Game.HotUpdate;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Game.Tests.PlayMode
{
    public sealed class WeaponAudioPlayModeTests
    {
        private const string PlayerPrefabPath = "Assets/Resource/Prefab/Player.prefab";
        private const string ShootClipPath = "Assets/Resource/Audios/shoot.mp3";
        private const string ReloadClipPath = "Assets/Resource/Audios/reload.mp3";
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

        private GameObject CreateAudioTestHost(out PistolWeapon weapon)
        {
            if (Object.FindFirstObjectByType<AudioListener>() == null)
            {
                var listenerGo = new GameObject("TempAudioListener");
                listenerGo.AddComponent<AudioListener>();
                _spawnedObjects.Add(listenerGo);
            }

            var host = new GameObject("WeaponAudioTestHost");
            _spawnedObjects.Add(host);
            weapon = host.AddComponent<PistolWeapon>();
            return host;
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator PlayerPrefab_HasShootAndReloadAudioWiredCorrectly()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(prefab, $"未找到玩家预制体: {PlayerPrefabPath}");

            var weapon = prefab.GetComponent<PistolWeapon>();
            Assert.IsNotNull(weapon, "Player.prefab 根节点缺少 PistolWeapon 组件。");

            var so = new UnityEditor.SerializedObject(weapon);
            var audioSource = so.FindProperty("_audioSource").objectReferenceValue as AudioSource;
            var fireClip = so.FindProperty("_fireClip").objectReferenceValue as AudioClip;
            var reloadClip = so.FindProperty("_reloadClip").objectReferenceValue as AudioClip;

            Assert.IsNotNull(audioSource, "Player.prefab 的 PistolWeapon._audioSource 未绑定。");
            Assert.IsFalse(audioSource.playOnAwake, "Player.prefab 根节点 AudioSource 不应开启 playOnAwake。");
            Assert.IsFalse(audioSource.loop, "Player.prefab 根节点 AudioSource 不应开启 loop。");
            Assert.AreEqual(0f, audioSource.spatialBlend, 0.001f, "Player.prefab 根节点 AudioSource 应为 2D (spatialBlend = 0)。");

            Assert.IsNotNull(fireClip, "Player.prefab 的 PistolWeapon._fireClip 未绑定。");
            Assert.AreEqual("shoot", fireClip.name, "开火音效剪辑应为 shoot.mp3。");

            Assert.IsNotNull(reloadClip, "Player.prefab 的 PistolWeapon._reloadClip 未绑定。");
            Assert.AreEqual("reload", reloadClip.name, "换弹音效剪辑应为 reload.mp3。");

            yield return null;
        }
#endif

        [UnityTest]
        public IEnumerator RunScene_PlayerInheritsWeaponAudioAndHasSingleAudioListener()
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

            PistolWeapon weapon = playerGo.GetComponent<PistolWeapon>();
            Assert.IsNotNull(weapon, "Run 场景 /Player 缺少 PistolWeapon。");
            Assert.IsNotNull(weapon.FireClip, "Run 场景 /Player 未继承 FireClip。");
            Assert.AreEqual("shoot", weapon.FireClip.name, "Run 场景 /Player 的 FireClip 应为 shoot。");
            Assert.IsNotNull(weapon.ReloadClip, "Run 场景 /Player 未继承 ReloadClip。");
            Assert.AreEqual("reload", weapon.ReloadClip.name, "Run 场景 /Player 的 ReloadClip 应为 reload。");

            AudioListener[] listeners = Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            int enabledCount = 0;
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i].enabled && listeners[i].gameObject.activeInHierarchy)
                {
                    enabledCount++;
                }
            }

            Assert.AreEqual(1, enabledCount, $"Run 场景应有且仅有 1 个启用的 AudioListener，实际为 {enabledCount}。");
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator PistolWeapon_RapidFire_CapsVoicesAndStopsSilentTail()
        {
            AudioClip shootClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(ShootClipPath);
            Assert.IsNotNull(shootClip, $"未找到开火音频: {ShootClipPath}");

            GameObject host = CreateAudioTestHost(out PistolWeapon weapon);
            weapon.SetMagazineSize(20, true);
            weapon.SetFireInterval(0.03f);
            weapon.ConfigureAudioForTesting(
                fireClip: shootClip,
                fireMaxPlaybackDuration: 0.35f,
                fireAudioPoolSize: 4);

            yield return null;

            Assert.AreEqual(4, weapon.FireAudioPoolSize, "测试池大小应为 4。");

            Vector3 aimPoint = host.transform.position + Vector3.forward * 10f;
            int firedCount = 0;
            for (int i = 0; i < 8; i++)
            {
                bool fired = weapon.TryFire(aimPoint);
                Assert.IsTrue(fired, $"第 {i + 1} 枪应成功开火。");
                firedCount++;
                Assert.LessOrEqual(weapon.ActiveFireAudioVoiceCount, 4, "活跃开火声道数不得超过池上限 4。");
                yield return new WaitForSeconds(0.035f);
            }

            Assert.AreEqual(8, firedCount);
            Assert.Greater(weapon.ActiveFireAudioVoiceCount, 0, "连射刚结束时应仍有活跃开火声道。");
            Assert.LessOrEqual(weapon.ActiveFireAudioVoiceCount, 4, "连射后活跃开火声道数应被池上限 4 限制。");

            yield return new WaitForSeconds(0.6f);

            Assert.AreEqual(0, weapon.ActiveFireAudioVoiceCount, "停火超过最大播放时长后，开火声道应已全部自动停止并回收。");
        }

        [UnityTest]
        public IEnumerator PistolWeapon_ReloadAudio_PlaysOnBeginAndStopsImmediatelyOnCancel()
        {
            AudioClip shootClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(ShootClipPath);
            AudioClip reloadClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(ReloadClipPath);
            Assert.IsNotNull(shootClip, $"未找到开火音频: {ShootClipPath}");
            Assert.IsNotNull(reloadClip, $"未找到换弹音频: {ReloadClipPath}");

            GameObject host = CreateAudioTestHost(out PistolWeapon weapon);
            weapon.ConfigureAudioForTesting(fireClip: shootClip, reloadClip: reloadClip);

            yield return null;

            Assert.IsTrue(weapon.TryFire(host.transform.position + Vector3.forward * 10f), "需先消耗 1 发子弹以便触发换弹。");
            Assert.IsTrue(weapon.BeginReload(), "BeginReload 应返回 true。");
            Assert.IsTrue(weapon.IsReloadAudioPlaying, "开始换弹后 IsReloadAudioPlaying 应为 true。");

            weapon.CancelReload();
            Assert.IsFalse(weapon.IsReloadAudioPlaying, "取消换弹后换弹音效必须立即停止。");
        }

        [UnityTest]
        public IEnumerator PistolWeapon_TimeScaleZero_PausesAndResumesReloadAudio()
        {
            AudioClip shootClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(ShootClipPath);
            AudioClip reloadClip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(ReloadClipPath);
            Assert.IsNotNull(shootClip, $"未找到开火音频: {ShootClipPath}");
            Assert.IsNotNull(reloadClip, $"未找到换弹音频: {ReloadClipPath}");

            GameObject host = CreateAudioTestHost(out PistolWeapon weapon);
            weapon.ConfigureAudioForTesting(fireClip: shootClip, reloadClip: reloadClip);

            yield return null;

            Assert.IsTrue(weapon.TryFire(host.transform.position + Vector3.forward * 10f), "需先消耗 1 发子弹以便触发换弹。");
            Assert.IsTrue(weapon.BeginReload(), "BeginReload 应返回 true。");
            Assert.IsTrue(weapon.IsReloadAudioPlaying, "开始换弹后应处于播放中。");

            yield return null;
            Assert.IsTrue(weapon.IsReloadAudioPlaying, "第 2 帧换弹音效仍应处于播放中。");

            Time.timeScale = 0f;
            yield return null;
            yield return null;

            Assert.IsTrue(weapon.IsWeaponAudioPaused, "Time.timeScale = 0 时应标记武器音效已暂停。");
            Assert.IsFalse(weapon.IsReloadAudioPlaying, "Time.timeScale = 0 时换弹音效不应继续播放。");

            Time.timeScale = 1f;
            yield return null;
            yield return null;

            Assert.IsFalse(weapon.IsWeaponAudioPaused, "恢复 Time.timeScale = 1 后应解除暂停标记。");
            Assert.IsTrue(weapon.IsReloadAudioPlaying, "恢复 Time.timeScale = 1 后换弹音效应继续播放。");
        }
#endif
    }
}
