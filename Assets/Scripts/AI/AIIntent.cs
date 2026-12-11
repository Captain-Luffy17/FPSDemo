using System;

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

    public static AIIntent Local(AIAction action, string targetId, float now, float ttl = 2.5f)
    {
        return new AIIntent
        {
            action = action,
            targetId = targetId,
            fromLlm = false,
            expiresAt = now + ttl,
        };
    }

    public bool IsExpiredAt(float now)
    {
        return now > expiresAt;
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

/// <summary>
/// 发给 LLM 的战场快照。除当前状态外，还带上上一轮决策的执行结果（闭环回灌）与近期历史，
/// 让模型知道自己上一次下过什么命令、产生了什么后果。
/// </summary>
[Serializable]
public class AIContext
{
    public string self;
    public int hp;
    public string state;
    public string lastAction;
    public string lastOutcome;
    public string[] history;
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
