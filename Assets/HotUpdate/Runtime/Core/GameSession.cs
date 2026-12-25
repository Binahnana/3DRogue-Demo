using System.Collections;
using Game.AoT;
using UnityEngine;
using YooAsset;

namespace Game.HotUpdate
{
    /// <summary>
    /// 当前玩法会话引导器：负责异步加载玩家预制体并绑定俯视角跟随摄像机。
    /// </summary>
    public sealed class GameSession : MonoBehaviour
    {
        private const string SpawnPointObjectName = "PlayerSpawnPoint";
        private static readonly Vector3 DefaultSpawnPosition = new Vector3(0f, 0.05f, 0f);

        private AssetHandle _playerAssetHandle;
        private Coroutine _initCoroutine;

        /// <summary>当前会话的玩家控制器。</summary>
        public PlayerController CurrentPlayer { get; private set; }

        /// <summary>当前会话的玩家生命值组件。</summary>
        public PlayerHealth CurrentPlayerHealth { get; private set; }

        /// <summary>当前会话的玩家经验与肉鸽成长组件。</summary>
        public PlayerExperience CurrentPlayerExperience { get; private set; }

        /// <summary>当前会话的玩家局内升级状态组件。</summary>
        public PlayerUpgradeState CurrentPlayerUpgradeState { get; private set; }

        /// <summary>当前会话绑定的肉鸽升级流程控制器。</summary>
        public LevelUpFlowController ActiveLevelUpFlow { get; private set; }

        /// <summary>当前会话绑定的敌人刷怪控制器。</summary>
        public EnemySpawner ActiveEnemySpawner { get; private set; }

        /// <summary>当前会话绑定的波次刷怪导演。</summary>
        public WaveSpawner ActiveWaveSpawner { get; private set; }

        /// <summary>当前会话绑定的主摄像机。</summary>
        public Camera ActiveCamera { get; private set; }

        /// <summary>当前会话是否已完成初始化。</summary>
        public bool IsReady { get; private set; }

        /// <summary>当前会话是否正在初始化。</summary>
        public bool IsInitializing => _initCoroutine != null;

        /// <summary>
        /// 初始化当前局玩法（加载并生成玩家、挂载与绑定俯视角摄像机）。
        /// </summary>
        public void Initialize(string playerPrefabLocation)
        {
            ControlSchemeDetector.ApplyMobileRuntimeSettings();
            if (_initCoroutine != null)
            {
                StopCoroutine(_initCoroutine);
            }

            IsReady = false;
            _initCoroutine = StartCoroutine(InitializeRoutine(playerPrefabLocation));
        }

        private IEnumerator InitializeRoutine(string playerPrefabLocation)
        {
            CurrentPlayer = FindFirstObjectByType<PlayerController>();

            if (CurrentPlayer == null)
            {
                if (!ResourceCenter.IsLocationValid(playerPrefabLocation))
                {
                    Debug.LogError($"[GameSession] 玩家预制体资源地址无效: {playerPrefabLocation}");
                    _initCoroutine = null;
                    yield break;
                }

                ReleasePlayerHandle();
                _playerAssetHandle = ResourceCenter.LoadAssetAsync<GameObject>(playerPrefabLocation);
                yield return _playerAssetHandle;

                if (_playerAssetHandle == null || !_playerAssetHandle.IsValid || _playerAssetHandle.Status != EOperationStatus.Succeeded)
                {
                    string error = (_playerAssetHandle != null && _playerAssetHandle.IsValid) ? _playerAssetHandle.Error : "句柄已失效";
                    Debug.LogError($"[GameSession] 加载玩家预制体 {playerPrefabLocation} 失败: {error}");
                    ReleasePlayerHandle();
                    _initCoroutine = null;
                    yield break;
                }

                GameObject prefab = _playerAssetHandle.GetAssetObject<GameObject>();
                if (prefab == null)
                {
                    Debug.LogError($"[GameSession] 预制体资源 {playerPrefabLocation} 对象为空！");
                    ReleasePlayerHandle();
                    _initCoroutine = null;
                    yield break;
                }

                GetSpawnPose(out Vector3 spawnPos, out Quaternion spawnRot);
                GameObject playerGo = Instantiate(prefab, spawnPos, spawnRot);
                playerGo.name = "Player";

                CurrentPlayer = playerGo.GetComponent<PlayerController>();
                if (CurrentPlayer == null)
                {
                    CurrentPlayer = playerGo.AddComponent<PlayerController>();
                }
            }

            CurrentPlayerHealth = CurrentPlayer.GetComponent<PlayerHealth>();
            if (CurrentPlayerHealth == null)
            {
                CurrentPlayerHealth = CurrentPlayer.gameObject.AddComponent<PlayerHealth>();
            }
            CurrentPlayerHealth.EnsureInitialized();

            CurrentPlayerExperience = CurrentPlayer.GetComponent<PlayerExperience>();
            if (CurrentPlayerExperience == null)
            {
                CurrentPlayerExperience = CurrentPlayer.gameObject.AddComponent<PlayerExperience>();
            }

            ActiveEnemySpawner = FindFirstObjectByType<EnemySpawner>();
            ActiveWaveSpawner = FindFirstObjectByType<WaveSpawner>();
            if (ActiveWaveSpawner != null)
            {
                ActiveWaveSpawner.BindTarget(CurrentPlayer.transform, CurrentPlayer, CurrentPlayerExperience);
                if (!ActiveWaveSpawner.IsRunning)
                {
                    ActiveWaveSpawner.StartWaves();
                }
            }
            else if (ActiveEnemySpawner != null)
            {
                ActiveEnemySpawner.BindTarget(CurrentPlayer.transform, CurrentPlayer, CurrentPlayerExperience);
                if (!ActiveEnemySpawner.IsRunning)
                {
                    ActiveEnemySpawner.StartSpawning();
                }
            }

            var damageVignette = FindFirstObjectByType<PlayerDamageVignetteHUD>();
            if (damageVignette != null)
            {
                damageVignette.BindPlayer(CurrentPlayer);
            }

            var playerHud = FindFirstObjectByType<PlayerHudController>();
            if (playerHud != null)
            {
                playerHud.BindPlayer(
                    CurrentPlayer,
                    CurrentPlayerHealth,
                    CurrentPlayerExperience,
                    CurrentPlayer.GetComponent<PistolWeapon>());
            }

            CurrentPlayerUpgradeState = CurrentPlayer.GetComponent<PlayerUpgradeState>();
            if (CurrentPlayerUpgradeState == null)
            {
                CurrentPlayerUpgradeState = CurrentPlayer.gameObject.AddComponent<PlayerUpgradeState>();
            }
            CurrentPlayerUpgradeState.EnsureInitialized(
                CurrentPlayer,
                CurrentPlayerHealth,
                CurrentPlayerExperience,
                CurrentPlayer.GetComponent<PistolWeapon>());
            CurrentPlayerUpgradeState.BindEnemySpawner(ActiveEnemySpawner);

            ActiveLevelUpFlow = FindFirstObjectByType<LevelUpFlowController>();
            if (ActiveLevelUpFlow == null)
            {
                ActiveLevelUpFlow = gameObject.AddComponent<LevelUpFlowController>();
            }
            ActiveLevelUpFlow.Bind(
                CurrentPlayerExperience,
                CurrentPlayerHealth,
                CurrentPlayerUpgradeState,
                CurrentPlayer.GetComponent<PlayerInputHandler>(),
                ActiveWaveSpawner,
                ActiveEnemySpawner,
                FindFirstObjectByType<CrosshairCursorController>(),
                FindFirstObjectByType<LevelUpPanelController>());

            if (ActiveEnemySpawner != null)
            {
                HealthPickupSpawner pickupSpawner = FindFirstObjectByType<HealthPickupSpawner>();
                if (pickupSpawner == null)
                {
                    pickupSpawner = gameObject.AddComponent<HealthPickupSpawner>();
                }
                pickupSpawner.Bind(ActiveEnemySpawner, CurrentPlayer.transform, CurrentPlayerHealth);
            }

            HudUtilityMenuController utilityMenu = HudUtilityMenuFactory.CreateOrFind();
            if (utilityMenu != null)
            {
                utilityMenu.Bind(
                    CurrentPlayerUpgradeState,
                    ActiveLevelUpFlow,
                    CurrentPlayer.GetComponent<PlayerInputHandler>(),
                    ActiveWaveSpawner,
                    ActiveEnemySpawner,
                    FindFirstObjectByType<CrosshairCursorController>());
            }

            DeathMenuController deathMenu = DeathMenuFactory.CreateOrFind();
            if (deathMenu != null)
            {
                deathMenu.Bind(
                    CurrentPlayerHealth,
                    CurrentPlayerExperience,
                    CurrentPlayer.GetComponent<PlayerInputHandler>(),
                    ActiveWaveSpawner,
                    ActiveEnemySpawner,
                    FindFirstObjectByType<CrosshairCursorController>(),
                    CurrentPlayerUpgradeState);
            }

            WaveHudController waveHud = WaveHudFactory.CreateOrFind();
            if (waveHud != null)
            {
                waveHud.Bind(
                    ActiveWaveSpawner,
                    ActiveEnemySpawner,
                    CurrentPlayer.transform,
                    CurrentPlayer,
                    CurrentPlayer.GetComponent<PistolWeapon>());
            }

            TouchControlsController touchControls = TouchControlsFactory.CreateOrFind();
            if (touchControls != null)
            {
                touchControls.Bind(
                    CurrentPlayer,
                    CurrentPlayer.GetComponent<PlayerInputHandler>(),
                    CurrentPlayer.GetComponent<PistolWeapon>());
            }

            ActiveCamera = Camera.main;
            if (ActiveCamera == null)
            {
                ActiveCamera = FindFirstObjectByType<Camera>();
            }

            if (ActiveCamera != null)
            {
                var topDownCam = ActiveCamera.GetComponent<TopDownCamera>();
                if (topDownCam == null)
                {
                    topDownCam = ActiveCamera.gameObject.AddComponent<TopDownCamera>();
                }

                topDownCam.SetTarget(CurrentPlayer.transform, CurrentPlayer);
                topDownCam.SnapToTarget();
                CurrentPlayer.SetCamera(ActiveCamera);
            }
            else
            {
                Debug.LogWarning("[GameSession] 场景中未找到可用摄像机，无法绑定 TopDownCamera。");
            }

            IsReady = true;
            _initCoroutine = null;
            Debug.Log($"[GameSession] 初始化完成！Player={CurrentPlayer.name}, Camera={(ActiveCamera != null ? ActiveCamera.name : "null")}, Spawner={(ActiveEnemySpawner != null ? ActiveEnemySpawner.name : "none")}, WaveSpawner={(ActiveWaveSpawner != null ? ActiveWaveSpawner.name : "none")}");
        }

        private void OnDestroy()
        {
            ReleasePlayerHandle();
        }

        private void ReleasePlayerHandle()
        {
            if (_playerAssetHandle != null)
            {
                if (_playerAssetHandle.IsValid)
                {
                    _playerAssetHandle.Release();
                }

                _playerAssetHandle = null;
            }
        }

        private static void GetSpawnPose(out Vector3 position, out Quaternion rotation)
        {
            GameObject spawnObj = GameObject.Find(SpawnPointObjectName);
            if (spawnObj != null)
            {
                position = spawnObj.transform.position;
                rotation = spawnObj.transform.rotation;
                return;
            }

            position = DefaultSpawnPosition;
            rotation = Quaternion.identity;
        }
    }
}
