using UnityEngine;

/// <summary>
/// 本地兜底决策：没有 LLM 或请求超时/失败时，用它保证 AI 永远有行为。
/// 这里只产生"高层意图"，具体移动/瞄准/射击由 AIEnemyController 执行。
/// </summary>
public static class LocalBrain
{
    public static AIIntent Decide(float now, int hp, bool hasTarget, bool targetVisible, float targetDistance, string targetId)
    {
        if (!hasTarget || !targetVisible)
        {
            return AIIntent.Local(AIAction.Patrol, null, now);
        }

        if (hp <= 35)
        {
            return AIIntent.Local(AIAction.Retreat, targetId, now);
        }

        if (targetDistance > 14f)
        {
            return AIIntent.Local(AIAction.Advance, targetId, now);
        }

        if (targetDistance < 5f)
        {
            return AIIntent.Local(AIAction.Retreat, targetId, now);
        }

        return AIIntent.Local(AIAction.FocusFire, targetId, now);
    }
}
