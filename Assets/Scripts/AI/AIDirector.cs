using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// AI 小队指挥官（只在 MasterClient 上工作）：
/// 1) 按配置生成/补充 AI 敌人；
/// 2) 收集掩体点给 AI 使用；
/// 3) 轮流为某个 AI 请求 LLM 高层意图，失败自动忽略（该 AI 继续用本地状态机）。
/// </summary>
public class AIDirector : MonoBehaviourPunCallbacks
{
    public static AIDirector Instance { get; private set; }

    public const string EnemyPrefabName = "AIEnemy";

    private readonly List<AIEnemyController> enemies = new List<AIEnemyController>();
    private readonly Dictionary<string, Vector3> covers = new Dictionary<string, Vector3>();
    private readonly List<Transform> spawnPoints = new List<Transform>();

    private LlmBrain brain;
    private AiSecrets settings;
    private float nextSpawnAt;
    private float nextLlmAt;
    private int llmCursor;
    private int spawnedCount;

    public int AliveCount
    {
        get { return enemies.FindAll(e => e != null && !e.IsDead).Count; }
    }

    public bool LlmReady
    {
        get { return brain != null && brain.IsConfigured; }
    }

    /// <summary>调试/监控用：LLM 客户端的统计信息。</summary>
    public LlmBrain Brain
    {
        get { return brain; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindObjectOfType<AIDirector>() != null) return;

        var go = new GameObject("AI Director");
        go.AddComponent<AIDirector>();
    }

    private void Awake()
    {
        Instance = this;
        settings = GameSecrets.Data.ai;
    }

    private void Start()
    {
        CollectCovers();
        CollectSpawnPoints();

        brain = gameObject.AddComponent<LlmBrain>();
        brain.Init(settings);

        Debug.Log("[AI] AIDirector 就绪：每局 " + Mathf.Clamp(settings.enemyCount, 0, 8) + " 个 AI，" +
                  (LlmReady ? "LLM 决策已启用" : "使用本地状态机决策"));
    }

    private void Update()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;

        MaintainEnemies();
        TickLlm();
    }

    #region Spawning

    private void MaintainEnemies()
    {
        enemies.RemoveAll(e => e == null);

        int target = Mathf.Clamp(settings.enemyCount, 0, 8);
        if (enemies.Count >= target) return;
        if (Time.time < nextSpawnAt) return;

        nextSpawnAt = Time.time + 3f;

        Vector3 position;
        Quaternion rotation;
        PickSpawn(out position, out rotation);

        var data = new object[] { "AI-" + (++spawnedCount).ToString("00") };
        var instance = PhotonNetwork.Instantiate(EnemyPrefabName, position, rotation, 0, data);
        if (instance == null)
        {
            Debug.LogWarning("[AI] 生成 AI 失败：Resources 中缺少 " + EnemyPrefabName + " 预制体。");
            return;
        }

        var controller = instance.GetComponent<AIEnemyController>();
        if (controller != null) enemies.Add(controller);
    }

    private void PickSpawn(out Vector3 position, out Quaternion rotation)
    {
        TryGetSafeSpawn(out position, out rotation);
    }

    /// <summary>找一个地面上的安全出生点（避免刷到地图外掉下去）。</summary>
    public bool TryGetSafeSpawn(out Vector3 position, out Quaternion rotation)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            Vector3 probe;
            Quaternion candidateRotation;

            if (spawnPoints.Count > 0)
            {
                var point = spawnPoints[Random.Range(0, spawnPoints.Count)];
                probe = point.position;
                candidateRotation = point.rotation;
            }
            else
            {
                var circle = Random.insideUnitCircle * 12f;
                probe = new Vector3(circle.x, 2f, circle.y - 4f);
                candidateRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }

            RaycastHit ground;
            if (Physics.Raycast(probe + Vector3.up * 20f, Vector3.down, out ground, 60f, ~0, QueryTriggerInteraction.Ignore)
                && ground.point.y > -5f)
            {
                position = ground.point + Vector3.up * 0.2f;
                rotation = candidateRotation;
                return true;
            }
        }

        position = new Vector3(2.6f, 2f, -3.4f);
        rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        return false;
    }

    private void CollectSpawnPoints()
    {
        spawnPoints.Clear();
        foreach (var t in FindObjectsOfType<Transform>())
        {
            if (t.name.StartsWith("SpawnPoint")) spawnPoints.Add(t);
        }
    }

    private void CollectCovers()
    {
        covers.Clear();
        foreach (var t in FindObjectsOfType<Transform>())
        {
            if (t.parent != null) continue;
            if (!t.name.StartsWith("Pallette") && !t.name.StartsWith("Hesco")) continue;
            covers[t.name] = t.position;
        }
    }

    public AICoverView[] GetCoverViews(Vector3 from)
    {
        var list = new List<AICoverView>(covers.Count);
        foreach (var pair in covers)
        {
            list.Add(new AICoverView
            {
                id = pair.Key,
                dist = Mathf.Round(Vector3.Distance(from, pair.Value) * 10f) / 10f,
            });
        }

        list.Sort((a, b) => a.dist.CompareTo(b.dist));
        if (list.Count > 4) list.RemoveRange(4, list.Count - 4);
        return list.ToArray();
    }

    #endregion

    #region LLM

    private void TickLlm()
    {
        if (brain == null || !brain.IsConfigured) return;
        if (Time.time < nextLlmAt || !brain.CanRequest) return;

        var alive = enemies.FindAll(e => e != null && !e.IsDead);
        if (alive.Count == 0) return;

        var enemy = alive[llmCursor % alive.Count];
        llmCursor++;

        nextLlmAt = Time.time + Mathf.Max(1f, settings.decisionInterval);

        var context = enemy.BuildContext();
        brain.Request(context, reply =>
        {
            if (enemy == null || reply.action == AIAction.None) return;
            enemy.ApplyIntent(reply);
        });
    }

    #endregion
}
