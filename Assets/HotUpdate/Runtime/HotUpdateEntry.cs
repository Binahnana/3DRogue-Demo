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
        private const string MainSceneLocation = "SampleScene";
        private const string PlayerPrefabLocation = "Player";

        /// <summary>
        /// 热更新逻辑启动入口。
        /// </summary>
        public static void StartGame()
        {
            Debug.Log("[HotUpdate] 热更新代码启动成功！准备通过 YooAsset 加载主场景...");

            var existing = Object.FindFirstObjectByType<HotUpdateBootstrap>();
            if (existing == null)
            {
                var go = new GameObject("HotUpdateBootstrap");
                Object.DontDestroyOnLoad(go);
                existing = go.AddComponent<HotUpdateBootstrap>();
            }

            existing.Begin(MainSceneLocation, PlayerPrefabLocation);
        }
    }

    /// <summary>
    /// 热更新运行时引导组件，负责异步切换主玩法场景并验证核心资源。
    /// </summary>
    public sealed class HotUpdateBootstrap : MonoBehaviour
    {
        private Coroutine _bootstrapCoroutine;

        /// <summary>
        /// 开始加载主场景并校验资源可用性。
        /// </summary>
        public void Begin(string sceneLocation, string playerPrefabLocation)
        {
            if (_bootstrapCoroutine != null)
            {
                StopCoroutine(_bootstrapCoroutine);
            }

            _bootstrapCoroutine = StartCoroutine(LoadMainSceneRoutine(sceneLocation, playerPrefabLocation));
        }

        private IEnumerator LoadMainSceneRoutine(string sceneLocation, string playerPrefabLocation)
        {
            if (!ResourceCenter.IsLocationValid(sceneLocation))
            {
                Debug.LogError($"[HotUpdate] 主场景资源地址无效: {sceneLocation}");
                yield break;
            }

            YooAsset.SceneHandle sceneHandle = ResourceCenter.LoadSceneAsync(sceneLocation, LoadSceneMode.Single);
            yield return sceneHandle;

            if (sceneHandle.Status != EOperationStatus.Succeeded)
            {
                Debug.LogError($"[HotUpdate] 主场景 {sceneLocation} 加载失败: {sceneHandle.Error}");
                yield break;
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
