using System;

public enum ValidationStatus
{
    Ok = 0,
    Repairable = 1,
    Fatal = 2,
}

public struct ValidationResult
{
    public ValidationStatus status;
    public string reason;

    public bool IsOk { get { return status == ValidationStatus.Ok; } }
}

/// <summary>
/// LLM 输出的三层校验（语法层由解析器负责，这里做结构层 + 语义层）：
/// 能自动修的修（截断台词、规整 target），能靠重试修的返回 Repairable 并给出原因，
/// 彻底不可用的返回 Fatal。纯 C#，便于脱离编辑器测试。
/// </summary>
public static class AIIntentValidator
{
    public const int MaxSpeechLength = 40;
    public const float LlmIntentTtl = 4f;

    public static ValidationResult Validate(LlmReply reply, AIContext context, float now, out AIIntent intent)
    {
        intent = default(AIIntent);

        if (reply == null)
        {
            return Fail(ValidationStatus.Fatal, "回复不是合法 JSON 对象");
        }

        if (string.IsNullOrEmpty(reply.action))
        {
            return Fail(ValidationStatus.Repairable, "缺少 action 字段");
        }

        AIAction action;
        if (!Enum.TryParse(reply.action.Trim(), true, out action) || action == AIAction.None)
        {
            return Fail(ValidationStatus.Repairable, "action=\"" + reply.action + "\" 不在 allowedActions 内");
        }

        var speech = Sanitize(reply.speech);
        if (!string.IsNullOrEmpty(speech) && speech.Length > MaxSpeechLength)
        {
            speech = speech.Substring(0, MaxSpeechLength);
        }

        var target = Sanitize(reply.target);

        if (RequiresTarget(action))
        {
            if (string.IsNullOrEmpty(target))
            {
                return Fail(ValidationStatus.Repairable, action + " 必须指定 target");
            }

            var seen = FindEnemy(context, target);
            if (seen == null)
            {
                return Fail(ValidationStatus.Repairable, "target=\"" + target + "\" 不在 enemies 列表中");
            }

            if (!seen.visible && (action == AIAction.Flank || action == AIAction.FocusFire))
            {
                return Fail(ValidationStatus.Repairable, "target=\"" + target + "\" 当前不可见，无法 " + action);
            }
        }
        else
        {
            target = null;
        }

        intent = new AIIntent
        {
            action = action,
            targetId = target,
            speech = speech,
            fromLlm = true,
            expiresAt = now + LlmIntentTtl,
        };

        return new ValidationResult { status = ValidationStatus.Ok };
    }

    /// <summary>生成给模型看的修正提示（重试时追加进对话）。</summary>
    public static string BuildRepairHint(ValidationResult result, AIContext context)
    {
        var hint = "上一次回复被拒绝：" + result.reason + "。请重新输出一个 JSON 对象："
                   + "action 只能是 " + string.Join(" / ", context != null && context.allowedActions != null
                       ? context.allowedActions
                       : new[] { "Patrol", "Advance", "Hold", "Retreat", "Flank", "FocusFire" });

        var ids = CollectVisibleIds(context);
        if (ids.Length > 0)
        {
            hint += "；可用 target 仅限于 " + string.Join(", ", ids);
        }
        else
        {
            hint += "；当前没有可用目标，只能用 Patrol / Hold";
        }

        return hint + "。不要输出 Markdown 或任何解释文字。";
    }

    private static bool RequiresTarget(AIAction action)
    {
        return action == AIAction.Advance
               || action == AIAction.Flank
               || action == AIAction.FocusFire;
    }

    private static AIEnemyView FindEnemy(AIContext context, string target)
    {
        if (context == null || context.enemies == null) return null;

        foreach (var enemy in context.enemies)
        {
            if (enemy != null && string.Equals(enemy.id, target, StringComparison.OrdinalIgnoreCase))
            {
                return enemy;
            }
        }
        return null;
    }

    private static string[] CollectVisibleIds(AIContext context)
    {
        if (context == null || context.enemies == null) return new string[0];

        var list = new System.Collections.Generic.List<string>();
        foreach (var enemy in context.enemies)
        {
            if (enemy != null && !string.IsNullOrEmpty(enemy.id) && enemy.visible)
            {
                list.Add(enemy.id);
            }
        }
        return list.ToArray();
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return value.Trim().Trim('"').Trim();
    }

    private static ValidationResult Fail(ValidationStatus status, string reason)
    {
        return new ValidationResult { status = status, reason = reason };
    }
}
