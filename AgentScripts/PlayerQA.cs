using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Game.HotUpdate;

/// <summary>Playtest-only helper (lives outside Assets so it never triggers import/reload).</summary>
public static class PlayerQA
{
    private static readonly BindingFlags Priv = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Vector2[] Dirs8 =
    {
        new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1),
        new Vector2(0.70710678f, 0.70710678f), new Vector2(-0.70710678f, 0.70710678f),
        new Vector2(0.70710678f, -0.70710678f), new Vector2(-0.70710678f, -0.70710678f)
    };

    private static MouseState MouseAt(Vector2 pos, bool left)
    {
        var s = new MouseState { position = pos };
        if (left) s = s.WithButton(MouseButton.Left);
        return s;
    }

    private static KeyboardState KeysFor(Vector2 dir, bool dash)
    {
        var keys = new List<Key>();
        if (dir.y > 0.3f) keys.Add(Key.W);
        if (dir.y < -0.3f) keys.Add(Key.S);
        if (dir.x > 0.3f) keys.Add(Key.D);
        if (dir.x < -0.3f) keys.Add(Key.A);
        if (dash) keys.Add(Key.Space);
        return keys.Count == 0 ? new KeyboardState() : new KeyboardState(keys.ToArray());
    }

    private static List<EnemySpawnTracker> LiveEnemies()
    {
        var es = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
        var list = new List<EnemySpawnTracker>();
        if (es == null) return list;
        foreach (var t in es.ActiveEnemies)
        {
            if (t != null && t.IsActiveInWorld && !t.IsKilled) list.Add(t);
        }
        return list;
    }

    public static string Status()
    {
        var p = GameObject.Find("Player");
        if (p == null) return "no player";
        var pc = p.GetComponent<PlayerController>();
        var ph = p.GetComponent<PlayerHealth>();
        var px = p.GetComponent<PlayerExperience>();
        var pw = p.GetComponentInChildren<PistolWeapon>();
        var ws = UnityEngine.Object.FindFirstObjectByType<WaveSpawner>();
        var es = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
        var lv = UnityEngine.Object.FindFirstObjectByType<LevelUpFlowController>();
        var us = p.GetComponent<PlayerUpgradeState>();
        var menu = UnityEngine.Object.FindFirstObjectByType<HudUtilityMenuController>();
        var dm = UnityEngine.Object.FindFirstObjectByType<DeathMenuController>();
        string enemyStr = string.Join(" | ", LiveEnemies().Select(e =>
            $"{(e.IsBoss ? "B" : e.IsElite ? "E" : "Z")} {e.name} d={Vector3.Distance(e.transform.position, p.transform.position):F1} @{e.transform.position:F1}"));
        return $"t={Time.time:F1} ts={Time.timeScale} run={ws.IsRunning} wave={ws.CurrentWaveIndex} elapsed={ws.ElapsedTime:F1} alive={es.AliveCount} bossSpawned={ws.BossSpawned} bossDefeated={ws.IsBossDefeated}\n" +
               $"hp={ph.CurrentHealth:F0}/{ph.MaxHealth:F0} shield={ph.CurrentShield:F0} dead={!ph.IsAlive} lvl={px.CurrentLevel} exp={px.CurrentExp}/{px.ExpToNextLevel} pending={px.PendingLevelUpCount} sel={lv.IsSelectionActive} rerolls={lv.RerollCharges}\n" +
               $"ammo={pw?.CurrentAmmo}/{pw?.MagazineSize} reloading={pw?.IsReloading} pos={p.transform.position:F1} enemies={es.AliveCount}\n" +
               $"menuOpen={menu?.IsOpen} deathOpen={dm?.IsOpen} upgrades=[{OwnedSummary(us)}]\n" +
               $"enemies: {enemyStr}";
    }

    private static string OwnedSummary(PlayerUpgradeState us)
    {
        if (us == null) return "";
        var dict = typeof(PlayerUpgradeState).GetField("_stackCounts", Priv).GetValue(us) as Dictionary<int, int>;
        if (dict == null) return "";
        var parts = new List<string>();
        foreach (var kv in dict)
        {
            if (kv.Value <= 0) continue;
            var def = DefaultUpgradeTable.All.FirstOrDefault(d => d.Id == kv.Key);
            parts.Add(def != null ? $"{def.Title}x{kv.Value}" : $"#{kv.Key}x{kv.Value}");
        }
        return string.Join(", ", parts);
    }

    /// <summary>Plays the game for a while: aims at the nearest enemy, holds fire, kites away, dashes when crowded.</summary>
    public static async Task<string> AutoPlay(float seconds, bool freezeAtEnd = true, string shotsPrefix = null, float shotInterval = 0.5f)
    {
        var p = GameObject.Find("Player");
        var ph = p.GetComponent<PlayerHealth>();
        var ws = UnityEngine.Object.FindFirstObjectByType<WaveSpawner>();
        var es = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
        var lv = UnityEngine.Object.FindFirstObjectByType<LevelUpFlowController>();
        var cam = Camera.main;
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        var pw = p.GetComponentInChildren<PistolWeapon>();
        int shots = 0;
        int hits = 0;
        float dealt = 0f;
        Action onFired = () => shots++;
        Action<RaycastHit, float> onHit = (h, d) => { hits++; dealt += d; };
        if (pw != null) { pw.OnFired += onFired; pw.OnBulletHit += onHit; }
        if (Time.timeScale == 0f && !lv.IsSelectionActive && ph.IsAlive) Time.timeScale = 1f;

        var min = es.ArenaBoundsMin;
        var max = es.ArenaBoundsMax;
        Vector2 curDir = Vector2.zero;
        float nextDash = 0f;
        float nextMoveThink = 0f;
        Vector2 lastMouse = mouse.position.ReadValue();
        int killsBefore = es.TotalKilledCount;
        float realEnd = Time.realtimeSinceStartup + seconds;
        string stop = "timeout";
        int shotIndex = 0;
        float nextShotAt = 0f;
        string shotDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "PlaytestReview3"));

        while (Time.realtimeSinceStartup < realEnd)
        {
            if (!ph.IsAlive) { stop = "dead"; break; }
            if (lv.IsSelectionActive) { stop = "levelup"; break; }
            if (Time.timeScale == 0f) { stop = "paused"; break; }

            var enemies = LiveEnemies();
            Vector3 pp = p.transform.position;
            Vector2 ppos = new Vector2(pp.x, pp.z);

            // ---- aim / fire ----
            EnemySpawnTracker nearest = null;
            float nearestSqr = float.MaxValue;
            foreach (var e in enemies)
            {
                float sq = (e.transform.position - pp).sqrMagnitude;
                if (sq < nearestSqr) { nearestSqr = sq; nearest = e; }
            }
            float nearestDist = Mathf.Sqrt(nearestSqr);
            bool fire = nearest != null;
            if (nearest != null)
            {
                Vector3 aimPoint = nearest.transform.position + Vector3.up * 1.66f;
                Vector3 sp = cam.WorldToScreenPoint(aimPoint);
                if (sp.z > 0f)
                {
                    lastMouse = new Vector2(sp.x, sp.y);
                }
            }
            InputSystem.QueueStateEvent(mouse, MouseAt(lastMouse, fire));

            // ---- movement decision ----
            if (Time.time >= nextMoveThink)
            {
                nextMoveThink = Time.time + 0.12f;
                Vector2 best = Vector2.zero;
                float bestScore = -999f;
                for (int i = 0; i < Dirs8.Length; i++)
                {
                    Vector2 d = Dirs8[i];
                    Vector2 probe = ppos + d * 3.0f;
                    float minD = 20f;
                    foreach (var e in enemies)
                    {
                        Vector2 ep = new Vector2(e.transform.position.x, e.transform.position.z);
                        float dd = (ep - probe).magnitude;
                        if (dd < minD) minD = dd;
                    }
                    // Prefer the probe that keeps the greatest clearance from every enemy.
                    float score = Mathf.Min(minD, 8f) * 2.0f;
                    // Stay inside arena.
                    float margin = Mathf.Min(Mathf.Min(probe.x - min.x, max.x - probe.x), Mathf.Min(probe.y - min.y, max.y - probe.y));
                    if (margin < 1.5f) score -= (1.5f - margin) * 5f;
                    // Slight inertia so we don't jitter.
                    score += Vector2.Dot(d, curDir) * 0.5f;
                    // If safe, prefer open space (pull toward center gently).
                    if (minD > 7f)
                    {
                        Vector2 toCenter = (new Vector2((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f) - ppos);
                        if (toCenter.sqrMagnitude > 25f) score += Vector2.Dot(d, toCenter.normalized) * 0.3f;
                    }
                    if (score > bestScore) { bestScore = score; best = d; }
                }
                curDir = enemies.Count > 0 ? best : Vector2.zero;
            }

            bool dash = false;
            if (nearest != null && nearestDist < 2.6f && Time.time >= nextDash)
            {
                dash = true;
                nextDash = Time.time + 1.4f;
            }
            InputSystem.QueueStateEvent(kb, KeysFor(curDir, dash));

            if (!string.IsNullOrEmpty(shotsPrefix) && Time.time >= nextShotAt)
            {
                nextShotAt = Time.time + Mathf.Max(0.05f, shotInterval);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shotDir, $"{shotsPrefix}_{shotIndex:000}.png"));
                shotIndex++;
            }

            await Task.Delay(16);
        }

        if (pw != null) { pw.OnFired -= onFired; pw.OnBulletHit -= onHit; }
        // Release everything and park the pointer where it was.
        InputSystem.QueueStateEvent(mouse, new MouseState { position = lastMouse });
        InputSystem.QueueStateEvent(kb, new KeyboardState());
        await Task.Delay(60);
        if (freezeAtEnd && ph.IsAlive && !lv.IsSelectionActive) Time.timeScale = 0f;
        return $"[{stop}] t={Time.time:F1} killed+={es.TotalKilledCount - killsBefore} totalKills={es.TotalKilledCount} shots={shots} hits={hits} dmg={dealt:F0} hp={ph.CurrentHealth:F0}/{ph.MaxHealth:F0} shield={ph.CurrentShield:F0} lvl={p.GetComponent<PlayerExperience>().CurrentLevel} exp={p.GetComponent<PlayerExperience>().CurrentExp}/{p.GetComponent<PlayerExperience>().ExpToNextLevel} pending={p.GetComponent<PlayerExperience>().PendingLevelUpCount} sel={lv.IsSelectionActive} alive={es.AliveCount} wave={ws.CurrentWaveIndex} elapsed={ws.ElapsedTime:F1} ammo={pw?.CurrentAmmo}/{pw?.MagazineSize} shots={shotIndex}";
    }

    /// <summary>Reads the three currently shown level-up choices and their shown texts.</summary>
    public static string DescribeLevelUp()
    {
        var lv = UnityEngine.Object.FindFirstObjectByType<LevelUpFlowController>();
        var panel = UnityEngine.Object.FindFirstObjectByType<LevelUpPanelController>();
        if (lv == null || panel == null) return "no levelup controller";
        var choices = typeof(LevelUpFlowController).GetField("_currentChoices", Priv).GetValue(lv) as UpgradeDefinition[];
        var stacks = typeof(LevelUpFlowController).GetField("_currentStacks", Priv).GetValue(lv) as int[];
        var cues = typeof(LevelUpFlowController).GetField("_currentSynergyCues", Priv).GetValue(lv) as string[];
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"t={Time.time:F1} ts={Time.timeScale} sel={lv.IsSelectionActive} rerolls={lv.RerollCharges} lvl={GameObject.Find("Player").GetComponent<PlayerExperience>().CurrentLevel} pending={GameObject.Find("Player").GetComponent<PlayerExperience>().PendingLevelUpCount} panelOpen={panel.IsOpen}");
        if (choices != null)
        {
            for (int i = 0; i < choices.Length; i++)
            {
                var c = choices[i];
                if (c == null) continue;
                sb.AppendLine($"[{i}] id={c.Id} {c.Title} ({DefaultUpgradeTable.GetRarityName(c.Rarity)}) stack={stacks?[i]} :: {c.Description}");
                sb.AppendLine($"    cue={cues?[i]}");
            }
        }
        // Dump the actual rendered texts from the card views so we can spot clipping/placeholder text.
        var viewsField = typeof(LevelUpPanelController).GetField("_cardViews", Priv);
        var views = viewsField?.GetValue(panel) as UpgradeCardView[];
        if (views != null)
        {
            for (int i = 0; i < views.Length; i++)
            {
                var v = views[i];
                if (v == null || !v.gameObject.activeInHierarchy) continue;
                var texts = v.GetComponentsInChildren<TMPro.TMP_Text>(true).Select(t => t.text.Replace("\n", " / ")).ToArray();
                sb.AppendLine($"  view{i} active={v.gameObject.activeSelf} :: {string.Join(" || ", texts)}");
            }
        }
        return sb.ToString();
    }

    /// <summary>Clicks the centre of a visible upgrade card using the real uGUI raycast path.</summary>
    public static async Task<string> ClickCard(int index)
    {
        var panel = UnityEngine.Object.FindFirstObjectByType<LevelUpPanelController>();
        if (panel == null || !panel.IsOpen) return "panel not open";
        var views = typeof(LevelUpPanelController).GetField("_cardViews", Priv).GetValue(panel) as UpgradeCardView[];
        if (views == null || index < 0 || index >= views.Length || views[index] == null || !views[index].gameObject.activeInHierarchy) return "card not active";
        var rt = views[index].transform as RectTransform;
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        var canvas = panel.GetComponentInParent<Canvas>();
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, (corners[0] + corners[2]) * 0.5f);
        var mouse = Mouse.current;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
        await Task.Delay(80);
        InputSystem.QueueStateEvent(mouse, MouseAt(screen, true));
        await Task.Delay(80);
        InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
        await Task.Delay(120);
        return $"clicked card {index} at {screen:F0}; open={panel.IsOpen} sel={UnityEngine.Object.FindFirstObjectByType<LevelUpFlowController>().IsSelectionActive}";
    }

    public static async Task<string> ClickReroll()
    {
        var panel = UnityEngine.Object.FindFirstObjectByType<LevelUpPanelController>();
        if (panel == null || !panel.IsOpen) return "panel not open";
        var bf = typeof(LevelUpPanelController).GetField("_rerollButton", Priv);
        var b = bf?.GetValue(panel) as UnityEngine.UI.Button;
        if (b == null) return "no reroll button";
        var rt = b.transform as RectTransform;
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        var canvas = panel.GetComponentInParent<Canvas>();
        Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, (corners[0] + corners[2]) * 0.5f);
        var mouse = Mouse.current;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
        await Task.Delay(80);
        InputSystem.QueueStateEvent(mouse, MouseAt(screen, true));
        await Task.Delay(80);
        InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
        await Task.Delay(120);
        return $"clicked reroll at {screen:F0} interactable={b.interactable}; " + DescribeLevelUp();
    }

    public static async Task<string> WaitFrames(int count)
    {
        for (int i = 0; i < count; i++) await Task.Delay(16);
        return Status();
    }

    /// <summary>Presses the digit key for the chosen card (through InputSystem) until no selection is pending; then freezes.</summary>
    public static async Task<string> AutoPick(int index = 0)
    {
        var lv = UnityEngine.Object.FindFirstObjectByType<LevelUpFlowController>();
        var kb = Keyboard.current;
        var sb = new System.Text.StringBuilder();
        for (int guard = 0; guard < 12; guard++)
        {
            if (lv == null || !lv.IsSelectionActive) break;
            var choices = typeof(LevelUpFlowController).GetField("_currentChoices", Priv).GetValue(lv) as UpgradeDefinition[];
            var stacks = typeof(LevelUpFlowController).GetField("_currentStacks", Priv).GetValue(lv) as int[];
            int i = Mathf.Clamp(index, 0, choices.Length - 1);
            if (choices[i] == null) i = choices.ToList().FindIndex(c => c != null);
            var c = choices[i];
            sb.Append($"picked[{i}] {c?.Title} (id {c?.Id}, stack {stacks?[i]})\n");
            var key = i == 0 ? Key.Digit1 : i == 1 ? Key.Digit2 : Key.Digit3;
            InputSystem.QueueStateEvent(kb, new KeyboardState(key));
            await Task.Delay(70);
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            await Task.Delay(140);
        }
        if (lv != null && lv.IsSelectionActive)
        {
            sb.AppendLine("still active after 12 picks!");
        }
        else
        {
            Time.timeScale = 0f;
        }
        return sb + Status();
    }

    /// <summary>Plays continuously for up to <paramref name="totalSeconds"/> real seconds, auto-picking card 0 at level-ups.</summary>
    public static async Task<string> Rush(float totalSeconds)
    {
        var lv = UnityEngine.Object.FindFirstObjectByType<LevelUpFlowController>();
        var ph = GameObject.Find("Player").GetComponent<PlayerHealth>();
        var es = UnityEngine.Object.FindFirstObjectByType<EnemySpawner>();
        var ws = UnityEngine.Object.FindFirstObjectByType<WaveSpawner>();
        var sb = new System.Text.StringBuilder();
        float realEnd = Time.realtimeSinceStartup + totalSeconds;
        int picks = 0;
        while (Time.realtimeSinceStartup < realEnd)
        {
            if (!ph.IsAlive) { sb.AppendLine("DIED"); break; }
            if (lv.IsSelectionActive)
            {
                var choices = typeof(LevelUpFlowController).GetField("_currentChoices", Priv).GetValue(lv) as UpgradeDefinition[];
                sb.AppendLine($"LVL {GameObject.Find("Player").GetComponent<PlayerExperience>().CurrentLevel}: {choices.Where(c => c != null).Select(c => c.Title).Aggregate((a, b) => a + " / " + b)}");
                var kb = Keyboard.current;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit1));
                await Task.Delay(70);
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                await Task.Delay(140);
                picks++;
                continue;
            }
            string chunk = await AutoPlay(Mathf.Min(2.5f, Mathf.Max(0.2f, realEnd - Time.realtimeSinceStartup)), false);
            sb.AppendLine(chunk);
            if (chunk.StartsWith("[dead]")) break;
            if (chunk.StartsWith("[paused]")) break;
        }
        if (ph.IsAlive && !lv.IsSelectionActive) Time.timeScale = 0f;
        var boss = es.ActiveEnemies.FirstOrDefault(t => t != null && t.IsBoss);
        var zc = boss != null ? boss.GetComponent<ZombieController>() : null;
        sb.AppendLine($"END picks={picks} bossAlive={(boss != null)} bossHp={(zc != null ? zc.CurrentHealth.ToString("F0") : "-")} bossDefeated={ws.IsBossDefeated} hp={ph.CurrentHealth:F0} shield={ph.CurrentShield:F0} lvl={GameObject.Find("Player").GetComponent<PlayerExperience>().CurrentLevel}");
        return sb.ToString();
    }

    /// <summary>Measures unscaled frame-time samples for a while (optionally while AutoPlay is driving the game).</summary>
    public static async Task<string> Perf(float seconds, bool autoPlay = false)
    {
        var samples = new List<float>(8192);
        var hitches = new List<string>();
        var ph = GameObject.Find("Player").GetComponent<PlayerHealth>();
        int frames0 = Time.frameCount;
        int gc0 = GC.CollectionCount(0);
        int gc1 = GC.CollectionCount(1);
        long managed0 = GC.GetTotalMemory(false);
        float realStart = Time.realtimeSinceStartup;
        float timeStart = Time.time;
        if (!autoPlay && Time.timeScale == 0f && !UnityEngine.Object.FindFirstObjectByType<LevelUpFlowController>().IsSelectionActive) Time.timeScale = 1f;
        Task<string> play = autoPlay ? AutoPlay(seconds, false) : null;
        float end = realStart + seconds;
        while (Time.realtimeSinceStartup < end && Time.timeScale > 0f && ph.IsAlive)
        {
            await Task.Delay(2);
            float dt = Time.unscaledDeltaTime;
            samples.Add(dt);
            if (dt > 0.025f) hitches.Add($"@{Time.realtimeSinceStartup - realStart:F2}s {dt * 1000f:F0}ms frame={Time.frameCount}");
        }
        string playResult = play != null ? await play : "";
        float realDur = Time.realtimeSinceStartup - realStart;
        float gameDur = Time.time - timeStart;
        samples.Sort();
        int n = samples.Count;
        if (n == 0) return "no samples";
        float Sum(int from, int to) { float s = 0; for (int i = from; i < to; i++) s += samples[i]; return s; }
        float avgMs = Sum(0, n) / n * 1000f;
        int over25 = samples.Count(v => v > 0.025f);
        int over33 = samples.Count(v => v > 0.0333f);
        int over50 = samples.Count(v => v > 0.05f);
        int over100 = samples.Count(v => v > 0.1f);
        int under60 = samples.Count(v => v > 0.0167f);
        return $"samples={n} real={realDur:F2}s game={gameDur:F2}s frames={Time.frameCount - frames0} avg={avgMs:F1}ms (~{1000f / avgMs:F0}fps) " +
               $"p50={samples[n / 2] * 1000f:F1} p90={samples[(int)(n * 0.9f)] * 1000f:F1} p99={samples[(int)(n * 0.99f)] * 1000f:F1} max={samples[n - 1] * 1000f:F1} " +
               $"over16.7={under60} over25={over25} over33={over33} over50={over50} over100={over100}\n" +
               $"gc0={GC.CollectionCount(0) - gc0} gc1={GC.CollectionCount(1) - gc1} managed={managed0}->{GC.GetTotalMemory(false)}\n" +
               $"hitches: {string.Join(" | ", hitches)}\n{playResult}";
    }
}
