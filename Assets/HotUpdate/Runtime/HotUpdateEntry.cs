using System.Collections;
using Game.AoT;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;

namespace Game.HotUpdate
{
    /// <summary>
    /// 热更新程序集统一入口（由 AoT 层 HybridClrLoader 反射调用）。
    /// </summary>
    public static class HotUpdateEntry
    {
        public const string StartMenuSceneLocation = "Startmenu";
        public const string GameplaySceneLocation = "Run";
        private const string FallbackGameplaySceneLocation = "SampleScene";
        private const string PlayerPrefabLocation = "Player";

        /// <summary>
        /// 热更新逻辑启动入口。
        /// </summary>
        public static void StartGame()
        {
            ControlSchemeDetector.ApplyMobileRuntimeSettings();
            Debug.Log("[HotUpdate] 热更新代码启动成功！准备加载主菜单场景...");

            var existing = HotUpdateBootstrap.Instance;
            if (existing == null)
            {
                existing = Object.FindFirstObjectByType<HotUpdateBootstrap>();
            }

            if (existing == null)
            {
                var go = new GameObject("HotUpdateBootstrap");
                Object.DontDestroyOnLoad(go);
                existing = go.AddComponent<HotUpdateBootstrap>();
            }

            if (ResourceCenter.IsLocationValid(StartMenuSceneLocation))
            {
                existing.LoadStartMenuViaYooAsset(StartMenuSceneLocation);
            }
            else if (ResourceCenter.IsLocationValid(GameplaySceneLocation))
            {
                Debug.LogWarning($"[HotUpdate] YooAsset 清单未收录 {StartMenuSceneLocation}，回退加载玩法场景 {GameplaySceneLocation}。");
                existing.Begin(GameplaySceneLocation, PlayerPrefabLocation);
            }
            else
            {
                Debug.LogWarning($"[HotUpdate] YooAsset 清单未收录 {StartMenuSceneLocation}/{GameplaySceneLocation}，回退加载 {FallbackGameplaySceneLocation}。");
                existing.Begin(FallbackGameplaySceneLocation, PlayerPrefabLocation);
            }
        }
    }

    /// <summary>
    /// 热更新运行时引导组件，负责主菜单与玩法场景间的异步切换及核心资源校验。
    /// </summary>
    public sealed class HotUpdateBootstrap : MonoBehaviour
    {
        private const string DefaultPlayerPrefabLocation = "Player";

        public static HotUpdateBootstrap Instance { get; private set; }

        private Coroutine _bootstrapCoroutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// 开始加载主菜单场景（YooAsset 优先）。
        /// </summary>
        public void LoadStartMenuViaYooAsset(string sceneLocation = HotUpdateEntry.StartMenuSceneLocation)
        {
            if (_bootstrapCoroutine != null)
            {
                StopCoroutine(_bootstrapCoroutine);
            }

            _bootstrapCoroutine = StartCoroutine(LoadStartMenuRoutine(sceneLocation));
        }

        /// <summary>
        /// 进入玩法场景并初始化 GameSession（YooAsset 不可用时平滑回退 SceneManager）。
        /// </summary>
        public void EnterGameplayScene(string sceneLocation = HotUpdateEntry.GameplaySceneLocation)
        {
            Begin(sceneLocation, DefaultPlayerPrefabLocation);
        }

        /// <summary>
        /// 返回主菜单场景并恢复时间与鼠标状态。
        /// </summary>
        public void ReturnToStartMenu()
        {
            Time.timeScale = 1f;
            CrosshairCursorController.RestoreDefaultSystemCursor();

            if (_bootstrapCoroutine != null)
            {
                StopCoroutine(_bootstrapCoroutine);
            }

            _bootstrapCoroutine = StartCoroutine(LoadStartMenuRoutine(HotUpdateEntry.StartMenuSceneLocation));
        }

        /// <summary>
        /// 开始加载主玩法场景并校验资源可用性。
        /// </summary>
        public void Begin(string sceneLocation, string playerPrefabLocation)
        {
            if (_bootstrapCoroutine != null)
            {
                StopCoroutine(_bootstrapCoroutine);
            }

            _bootstrapCoroutine = StartCoroutine(LoadMainSceneRoutine(sceneLocation, playerPrefabLocation));
        }

        private IEnumerator LoadStartMenuRoutine(string sceneLocation)
        {
            Time.timeScale = 1f;
            CrosshairCursorController.RestoreDefaultSystemCursor();

            if (ResourceCenter.IsLocationValid(sceneLocation))
            {
                YooAsset.SceneHandle sceneHandle = ResourceCenter.LoadSceneAsync(sceneLocation, LoadSceneMode.Single);
                yield return sceneHandle;

                if (sceneHandle.Status == EOperationStatus.Succeeded)
                {
                    Debug.Log($"[HotUpdate] 主菜单场景 {sceneLocation} 加载完成。");
                    _bootstrapCoroutine = null;
                    yield break;
                }

                Debug.LogError($"[HotUpdate] 主菜单场景 {sceneLocation} YooAsset 加载失败: {sceneHandle.Error}，尝试 SceneManager 回退。");
            }

            AsyncOperation fallbackOp = SceneManager.LoadSceneAsync(sceneLocation, LoadSceneMode.Single);
            if (fallbackOp != null)
            {
                yield return fallbackOp;
            }

            _bootstrapCoroutine = null;
        }

        private IEnumerator LoadMainSceneRoutine(string sceneLocation, string playerPrefabLocation)
        {
            if (ResourceCenter.IsLocationValid(sceneLocation))
            {
                YooAsset.SceneHandle sceneHandle = ResourceCenter.LoadSceneAsync(sceneLocation, LoadSceneMode.Single);
                yield return sceneHandle;

                if (sceneHandle.Status != EOperationStatus.Succeeded)
                {
                    Debug.LogError($"[HotUpdate] 主场景 {sceneLocation} 加载失败: {sceneHandle.Error}");
                    _bootstrapCoroutine = null;
                    yield break;
                }
            }
            else
            {
                Debug.LogWarning($"[HotUpdate] 主场景资源地址无效或 YooAsset 未初始化 ({sceneLocation})，回退 SceneManager.LoadSceneAsync。");
                AsyncOperation fallbackOp = SceneManager.LoadSceneAsync(sceneLocation, LoadSceneMode.Single);
                if (fallbackOp == null)
                {
                    Debug.LogError($"[HotUpdate] SceneManager 无法加载场景: {sceneLocation}");
                    _bootstrapCoroutine = null;
                    yield break;
                }

                yield return fallbackOp;
            }

            bool playerValid = ResourceCenter.IsLocationValid(playerPrefabLocation);
            Debug.Log($"[HotUpdate] 主场景 {sceneLocation} 加载完成，验证 {playerPrefabLocation} 预制体资源可用性: {playerValid}");

            var session = Object.FindFirstObjectByType<GameSession>();
            if (session == null)
            {
                var sessionGo = new GameObject("GameSession");
                session = sessionGo.AddComponent<GameSession>();
            }

            session.Initialize(playerPrefabLocation);
            while (session != null && session.IsInitializing)
            {
                yield return null;
            }

            if (session != null && session.IsReady)
            {
                Debug.Log("[HotUpdate] GameSession 已就绪，玩家与俯视角摄像机初始化完成。");
            }
            else
            {
                Debug.LogError("[HotUpdate] GameSession 初始化未完成，请检查上述错误日志。");
            }

            _bootstrapCoroutine = null;
        }
    }
}
