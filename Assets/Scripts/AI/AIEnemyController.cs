using System;
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using TMPro;
using UnityEngine;

/// <summary>
/// 敌方 AI：由 AIDirector 在 MasterClient 上生成并驱动。
/// 决策 = LLM 高层意图（可能为空/过期）+ LocalBrain 兜底；执行（移动/瞄准/射击）永远在本地完成。
/// </summary>
public class AIEnemyController : MonoBehaviourPunCallbacks, IPunObservable, IPunInstantiateMagicCallback
{
    private enum AIState { Patrol = 0, Chase = 1, Attack = 2, Retreat = 3, Dead = 4 }

    [Header("Combat")]
    public int maxHealth = 100;
    public int damage = 8;
    public float attackRange = 26f;
    public float preferredRange = 9f;
    public int burstSize = 4;
    public float fireInterval = 0.19f;
    public float burstPause = 1.15f;
    public float spreadDegrees = 2.2f;

    [Header("Movement")]
    public float moveSpeed = 3.2f;
    public float sprintSpeed = 5.2f;
    public float turnSpeed = 200f;
    public float patrolRadius = 14f;

    [Header("Perception")]
    public float sightRange = 34f;
    public float fieldOfView = 130f;

    [Header("Refs")]
    public Transform muzzle;
    public TextMeshPro nameLabel;
    public TextMeshPro speechLabel;
    public Renderer[] bodyRenderers;

    public string AiId { get; private set; }
    public int Health { get; private set; }
    public bool IsDead { get { return state == AIState.Dead; } }
    public bool IsAuthority { get { return photonView != null && photonView.IsMine; } }

    public event Action<AIEnemyController> Died;

    private Rigidbody body;
    private AIState state = AIState.Patrol;
    private AIIntent intent;
    private AIIntent llmIntent;
    private readonly AIIntentTracker tracker = new AIIntentTracker();
    private Health target;
    private Vector3 spawnPosition;
    private Vector3 wanderTarget;
    private float nextThinkAt;
    private float nextFireAt;
    private float nextBurstAt;
    private float nextWanderAt;
    private int burstRemaining;
    private float speechHideAt;

    private Vector3 netPosition;
    private float netYaw;
    private float netHealth;
    private byte netState;
    private bool hasNetState;

    private static readonly int ObstacleMask = ~0;

    private void Awake()
    {
        AiId = "AI";
        body = GetComponent<Rigidbody>();
        Health = maxHealth;
        spawnPosition = transform.position;
        wanderTarget = spawnPosition;
        netPosition = transform.position;
        netHealth = maxHealth;

        if (photonView != null)
        {
            photonView.OwnershipTransfer = OwnershipOption.Takeover;
        }
    }

    public void OnPhotonInstantiate(PhotonMessageInfo info)
    {
        var data = info.photonView != null ? info.photonView.InstantiationData : null;
        if (data != null && data.Length > 0 && data[0] is string)
        {
            AiId = (string)data[0];
        }
        spawnPosition = transform.position;
        wanderTarget = spawnPosition;
        UpdateLabel();
    }

    private void Start()
    {
        if (speechLabel != null) speechLabel.text = "";
    }

    private void Update()
    {
        if (IsAuthority) TickAuthority();
        else TickRemote();
        UpdateLabel();

        if (speechLabel != null && speechHideAt > 0f && Time.time > speechHideAt)
        {
            speechLabel.text = "";
            speechHideAt = 0f;
        }
    }

    #region Authority

    private void TickAuthority()
    {
        if (state == AIState.Dead)
        {
            if (body != null) body.velocity = new Vector3(0f, body.velocity.y, 0f);
            return;
        }

        if (transform.position.y < -10f)
        {
            ResetToSafePosition();
            return;
        }

        if (Time.time >= nextThinkAt)
        {
            nextThinkAt = Time.time + 0.2f;
            Think();
        }

        Act();
    }

    private void ResetToSafePosition()
    {
        Vector3 position;
        Quaternion rotation;

        if (AIDirector.Instance != null && AIDirector.Instance.TryGetSafeSpawn(out position, out rotation))
        {
            spawnPosition = position;
        }
        else
        {
            position = spawnPosition + Vector3.up * 0.5f;
            rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        }

        transform.position = position;
        transform.rotation = rotation;

        if (body != null)
        {
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        Debug.LogWarning("[AI] " + AiId + " 掉出地图，已重置到出生点。");
    }

    private void Think()
    {
        var found = AcquireTarget();
        bool hasTarget = found != null;
        if (hasTarget) target = found;

        bool visible = hasTarget && HasLineOfSight(target);
        float distance = hasTarget ? Vector3.Distance(transform.position, target.transform.position) : 999f;

        var local = LocalBrain.Decide(Time.time, Health, hasTarget, visible, distance, hasTarget ? ActorKey(target) : null);
        intent = (llmIntent.fromLlm && !llmIntent.IsExpiredAt(Time.time)) ? llmIntent : local;

        if (!string.IsNullOrEmpty(intent.targetId))
        {
            var resolved = FindPlayerByKey(intent.targetId);
            if (resolved != null) target = resolved;
        }

        // 闭环：判定上一段意图的执行结果，并开始追踪本段意图
        tracker.Tick(Time.time, target != null, distance, Health);
        tracker.Begin(intent.action.ToString(), intent.targetId, intent.fromLlm, Time.time, distance, Health);

        state = MapState(intent.action);
    }

    private void Act()
    {
        if (target == null && intent.action != AIAction.Patrol)
        {
            intent = AIIntent.Local(AIAction.Patrol, null, Time.time);
            state = AIState.Patrol;
        }

        float distance = target != null ? Vector3.Distance(transform.position, target.transform.position) : 999f;
        bool visible = target != null && HasLineOfSight(target);

        switch (intent.action)
        {
            case AIAction.Advance:
                MoveTowards(target != null ? target.transform.position : wanderTarget, moveSpeed);
                if (visible && distance < attackRange) TryShoot();
                break;

            case AIAction.Hold:
                Halt();
                FaceTarget();
                if (visible) TryShoot();
                break;

            case AIAction.FocusFire:
                Halt();
                FaceTarget();
                if (visible) TryShoot();
                break;

            case AIAction.Retreat:
                StepAway(target != null ? target.transform.position : transform.position, sprintSpeed);
                if (visible && distance < attackRange * 0.7f) TryShoot();
                break;

            case AIAction.Flank:
                StepSideways(target != null ? target.transform.position : transform.position);
                FaceTarget();
                if (visible) TryShoot();
                break;

            default:
                DoPatrol();
                break;
        }
    }

    private Health AcquireTarget()
    {
        Health best = null;
        float bestScore = float.MaxValue;

        foreach (var candidate in FindObjectsOfType<Health>())
        {
            if (candidate == null) continue;
            if (candidate.GetComponent<PhotonView>() == null) continue;
            if (candidate.transform.root == transform.root) continue;

            Vector3 toCandidate = candidate.transform.position - transform.position;
            float distance = toCandidate.magnitude;
            if (distance > sightRange) continue;
            if (Vector3.Angle(transform.forward, toCandidate) > fieldOfView * 0.5f) continue;
            if (!HasLineOfSight(candidate)) continue;

            float score = distance;
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }

        return best;
    }

    private bool HasLineOfSight(Health h)
    {
        if (h == null) return false;

        Vector3 eye = transform.position + Vector3.up * 1.5f;
        Vector3 aim = h.transform.position + Vector3.up * 1.1f;
        Vector3 delta = aim - eye;
        float distance = delta.magnitude;
        if (distance > sightRange) return false;

        RaycastHit hit;
        if (Physics.Raycast(eye, delta.normalized, out hit, distance, ObstacleMask, QueryTriggerInteraction.Ignore))
        {
            return hit.collider.transform.root == h.transform.root;
        }
        return true;
    }

    private void DoPatrol()
    {
        Vector3 flat = wanderTarget - transform.position;
        flat.y = 0f;

        if (flat.magnitude < 1.5f || Time.time > nextWanderAt)
        {
            Vector2 circle = UnityEngine.Random.insideUnitCircle * patrolRadius;
            wanderTarget = spawnPosition + new Vector3(circle.x, 0f, circle.y);
            nextWanderAt = Time.time + UnityEngine.Random.Range(3f, 6f);
            // 让新目标贴地
            RaycastHit ground;
            if (Physics.Raycast(wanderTarget + Vector3.up * 6f, Vector3.down, out ground, 12f, ObstacleMask, QueryTriggerInteraction.Ignore))
            {
                wanderTarget = ground.point;
            }
        }

        MoveTowards(wanderTarget, moveSpeed * 0.55f);
    }

    private void MoveTowards(Vector3 position, float speed)
    {
        if (body == null) return;

        Vector3 direction = position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.09f)
        {
            Halt();
            return;
        }

        direction = AvoidObstacles(direction.normalized);
        Vector3 velocity = direction * speed;
        velocity.y = body.velocity.y;
        body.velocity = velocity;
        FaceDirection(direction);
    }

    private Vector3 AvoidObstacles(Vector3 direction)
    {
        RaycastHit hit;
        Vector3 origin = transform.position + Vector3.up * 1.0f;
        if (!Physics.SphereCast(origin, 0.45f, direction, out hit, 1.8f, ObstacleMask, QueryTriggerInteraction.Ignore))
        {
            return direction;
        }
        if (hit.collider.transform.root == transform.root) return direction;

        Vector3 left = Quaternion.Euler(0f, -55f, 0f) * direction;
        Vector3 right = Quaternion.Euler(0f, 55f, 0f) * direction;

        float leftDistance = Clearance(origin, left);
        float rightDistance = Clearance(origin, right);
        return leftDistance >= rightDistance ? left : right;
    }

    private float Clearance(Vector3 origin, Vector3 direction)
    {
        RaycastHit hit;
        if (Physics.Raycast(origin, direction, out hit, 2.5f, ObstacleMask, QueryTriggerInteraction.Ignore))
        {
            return hit.collider.transform.root == transform.root ? 2.5f : hit.distance;
        }
        return 2.5f;
    }

    private void StepAway(Vector3 from, float speed)
    {
        Vector3 direction = transform.position - from;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.01f) direction = -transform.forward;
        MoveTowards(transform.position + direction.normalized * 4f, speed);
        FaceTarget();
    }

    private void StepSideways(Vector3 around)
    {
        Vector3 toTarget = around - transform.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.01f) return;

        Vector3 side = Vector3.Cross(Vector3.up, toTarget.normalized);
        MoveTowards(transform.position + side * 5f, sprintSpeed);
    }

    private void Halt()
    {
        if (body == null) return;
        body.velocity = new Vector3(0f, body.velocity.y, 0f);
    }

    private void FaceTarget()
    {
        if (target == null) return;
        Vector3 direction = target.transform.position - transform.position;
        direction.y = 0f;
        FaceDirection(direction.normalized);
    }

    private void FaceDirection(Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.0001f) return;
        float targetYaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, targetYaw, turnSpeed * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    private void TryShoot()
    {
        if (target == null || muzzle == null) return;
        if (Time.time < nextBurstAt) return;
        if (Time.time < nextFireAt) return;

        nextFireAt = Time.time + fireInterval;
        burstRemaining--;

        if (burstRemaining <= 0)
        {
            burstRemaining = burstSize;
            nextBurstAt = Time.time + burstPause;
        }

        Shoot();
    }

    private void Shoot()
    {
        Vector3 origin = muzzle.position;
        Vector3 aim = target.transform.position + Vector3.up * 1.1f;
        Vector3 direction = (aim - origin).normalized;
        direction = Quaternion.Euler(
            UnityEngine.Random.Range(-spreadDegrees, spreadDegrees),
            UnityEngine.Random.Range(-spreadDegrees, spreadDegrees),
            0f) * direction;

        Vector3 end = origin + direction * attackRange;
        var hits = Physics.RaycastAll(origin, direction, attackRange, ObstacleMask, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            if (hit.collider.transform.root == transform.root) continue;
            end = hit.point;

            var health = hit.collider.GetComponentInParent<Health>();
            var healthView = health != null ? health.GetComponent<PhotonView>() : null;
            if (healthView != null)
            {
                healthView.RPC("TakeDamage", RpcTarget.All, damage);
                tracker.ReportDamage(damage);
            }
            break;
        }

        photonView.RPC("FireFx", RpcTarget.All, origin, end);
    }

    [PunRPC]
    private void FireFx(Vector3 from, Vector3 to)
    {
        StartCoroutine(FireFxRoutine(from, to));
    }

    private IEnumerator FireFxRoutine(Vector3 from, Vector3 to)
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) yield break;

        var go = new GameObject("AI_Tracer");
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.startWidth = 0.04f;
        line.endWidth = 0.015f;
        line.material = new Material(shader);
        line.startColor = new Color(1f, 0.72f, 0.15f, 0.9f);
        line.endColor = new Color(1f, 0.92f, 0.45f, 0.05f);

        yield return new WaitForSeconds(0.06f);
        Destroy(go);
    }

    [PunRPC]
    public void TakeDamage(int amount, PhotonMessageInfo info)
    {
        if (!IsAuthority || state == AIState.Dead) return;

        Health -= amount;
        if (Health <= 0)
        {
            Health = 0;
            Die();
        }
    }

    private void Die()
    {
        state = AIState.Dead;
        nextFireAt = float.MaxValue;

        if (body != null)
        {
            body.velocity = Vector3.zero;
            body.isKinematic = true;
        }

        photonView.RPC("DieFx", RpcTarget.All);

        if (Died != null) Died(this);
        StartCoroutine(DespawnLater(3.5f));
    }

    [PunRPC]
    private void DieFx()
    {
        var collider = GetComponent<Collider>();
        if (collider != null) collider.enabled = false;

        transform.rotation = Quaternion.Euler(82f, transform.eulerAngles.y, 0f);

        if (nameLabel != null)
        {
            nameLabel.text = AiId + " · DOWN";
            nameLabel.color = new Color(0.75f, 0.75f, 0.75f);
        }

        ShowSpeech("……");
    }

    private IEnumerator DespawnLater(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (IsAuthority && photonView != null)
        {
            PhotonNetwork.Destroy(gameObject);
        }
    }

    #endregion

    #region Remote

    private void TickRemote()
    {
        if (!hasNetState) return;

        transform.position = Vector3.Lerp(transform.position, netPosition, Time.deltaTime * 12f);

        float yaw = Mathf.LerpAngle(transform.eulerAngles.y, netYaw, Time.deltaTime * 12f);
        if (state != AIState.Dead)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        Health = Mathf.RoundToInt(netHealth);
        state = (AIState)netState;
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(transform.position);
            stream.SendNext(transform.eulerAngles.y);
            stream.SendNext((float)Health);
            stream.SendNext((byte)state);
        }
        else
        {
            netPosition = (Vector3)stream.ReceiveNext();
            netYaw = (float)stream.ReceiveNext();
            netHealth = (float)stream.ReceiveNext();
            netState = (byte)stream.ReceiveNext();
            hasNetState = true;
        }
    }

    #endregion

    #region Intent / context

    /// <summary>由 AIDirector 在收到 LLM 回复后调用。</summary>
    public void ApplyIntent(AIIntent newIntent)
    {
        if (!IsAuthority || state == AIState.Dead) return;
        if (newIntent.action == AIAction.None) return;

        llmIntent = newIntent;
        llmIntent.expiresAt = Time.time + AIIntentValidator.LlmIntentTtl;

        float distance = target != null ? Vector3.Distance(transform.position, target.transform.position) : 999f;
        tracker.Tick(Time.time, target != null, distance, Health);
        tracker.Begin(newIntent.action.ToString(), newIntent.targetId, true, Time.time, distance, Health);

        if (!string.IsNullOrEmpty(newIntent.speech)) ShowSpeech(newIntent.speech);

        Debug.Log("[AI] " + AiId + " LLM 意图: " + newIntent.Describe() +
                  (string.IsNullOrEmpty(newIntent.speech) ? "" : " | " + newIntent.speech));
    }

    public AIContext BuildContext()
    {
        var views = new List<AIEnemyView>();
        foreach (var health in FindObjectsOfType<Health>())
        {
            if (health == null || health.GetComponent<PhotonView>() == null) continue;

            views.Add(new AIEnemyView
            {
                id = ActorKey(health),
                dist = Mathf.Round(Vector3.Distance(transform.position, health.transform.position) * 10f) / 10f,
                hp = health.health,
                visible = HasLineOfSight(health),
            });
        }

        return new AIContext
        {
            self = AiId,
            hp = Health,
            state = state.ToString(),
            lastAction = intent.Describe(),
            lastOutcome = tracker.LastOutcome,
            history = tracker.History,
            enemies = views.ToArray(),
            covers = AIDirector.Instance != null ? AIDirector.Instance.GetCoverViews(transform.position) : new AICoverView[0],
            allowedActions = new[] { "Patrol", "Advance", "Hold", "Retreat", "Flank", "FocusFire" },
        };
    }

    private static string ActorKey(Health health)
    {
        var view = health != null ? health.GetComponent<PhotonView>() : null;
        if (view != null && view.Owner != null)
        {
            return "player-" + view.Owner.ActorNumber;
        }
        return "player-0";
    }

    private static Health FindPlayerByKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        foreach (var health in FindObjectsOfType<Health>())
        {
            if (health != null && ActorKey(health) == key) return health;
        }
        return null;
    }

    private AIState MapState(AIAction action)
    {
        switch (action)
        {
            case AIAction.Advance: return AIState.Chase;
            case AIAction.Hold:
            case AIAction.FocusFire:
            case AIAction.Flank: return AIState.Attack;
            case AIAction.Retreat: return AIState.Retreat;
            default: return AIState.Patrol;
        }
    }

    private void UpdateLabel()
    {
        if (nameLabel == null) return;

        if (state == AIState.Dead)
        {
            nameLabel.text = AiId + " · DOWN";
            return;
        }

        nameLabel.text = AiId + "  " + Mathf.Max(0, Health);

        bool llmDriven = IsAuthority && intent.fromLlm && !intent.IsExpiredAt(Time.time);
        nameLabel.color = llmDriven ? new Color(1f, 0.84f, 0.35f) : Color.white;
    }

    private void ShowSpeech(string text)
    {
        if (speechLabel == null || string.IsNullOrEmpty(text)) return;
        speechLabel.text = "\"" + text + "\"";
        speechHideAt = Time.time + 4f;
    }

    public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
    {
        base.OnMasterClientSwitched(newMasterClient);

        if (PhotonNetwork.IsMasterClient && photonView != null && !photonView.IsMine)
        {
            photonView.TransferOwnership(PhotonNetwork.LocalPlayer);
        }
    }

    #endregion
}
