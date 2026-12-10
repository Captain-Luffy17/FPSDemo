using System;
using UnityEngine;

public enum AIAction
{
    None = 0,
    Patrol = 1,
    Advance = 2,
    Hold = 3,
    Retreat = 4,
    Flank = 5,
    FocusFire = 6,
}

/// <summary>敌方 AI 的高层意图：由本地状态机或 LLM 产生，由 AIEnemyController 负责执行。</summary>
public struct AIIntent
{
    public AIAction action;
    public string targetId;
    public string speech;
    public bool fromLlm;
    public float expiresAt;

    public static AIIntent Local(AIAction action, string targetId)
    {
        return new AIIntent
        {
            action = action,
            targetId = targetId,
            fromLlm = false,
            expiresAt = Time.time + 2.5f,
        };
    }

    public bool IsExpired
    {
        get { return Time.time > expiresAt; }
    }

    public string Describe()
    {
        return action + (string.IsNullOrEmpty(targetId) ? "" : " -> " + targetId);
    }
}

[Serializable]
public class AIEnemyView
{
    public string id;
    public float dist;
    public int hp;
    public bool visible;
}

[Serializable]
public class AICoverView
{
    public string id;
    public float dist;
}

/// <summary>发给 LLM 的战场快照（保持扁平、字段少，省 token 也更好解析）。</summary>
[Serializable]
public class AIContext
{
    public string self;
    public int hp;
    public string state;
    public string lastAction;
    public AIEnemyView[] enemies;
    public AICoverView[] covers;
    public string[] allowedActions;
}

[Serializable]
public class LlmReply
{
    public string action;
    public string target;
    public string speech;
}
