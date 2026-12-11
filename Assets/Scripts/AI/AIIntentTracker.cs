using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// 决策闭环的"执行结果"追踪器：记录一次意图下达后的前因后果，
/// 2.5 秒后判定成功/失败并写入历史，供下一轮 LLM 请求参考。
/// 纯 C#（不依赖 UnityEngine），便于脱离编辑器做单元测试。
/// </summary>
public class AIIntentTracker
{
    public const int HistoryCapacity = 4;
    public const float EvaluateAfter = 2.5f;

    private readonly List<string> history = new List<string>();

    private bool active;
    private string actionLabel;
    private string targetId;
    private bool fromLlm;
    private float startedAt;
    private float startDistance;
    private int startHp;
    private int damage;

    public string LastOutcome { get; private set; }

    public string[] History { get { return history.ToArray(); } }

    public bool IsActive { get { return active; } }

    /// <summary>意图发生变化时开始一段新的追踪。</summary>
    public void Begin(string label, string target, bool llm, float now, float distance, int hp)
    {
        if (active && actionLabel == label && targetId == target) return;
        if (active) Finalize("被新指令取代", distance, hp);

        active = true;
        actionLabel = label;
        targetId = target;
        fromLlm = llm;
        startedAt = now;
        startDistance = distance;
        startHp = hp;
        damage = 0;
    }

    public void ReportDamage(int amount)
    {
        if (active) damage += amount;
    }

    /// <summary>每帧调用；到评估窗口后给出结论并结束这段追踪。</summary>
    public void Tick(float now, bool targetValid, float distance, int hp)
    {
        if (!active) return;
        if (now - startedAt < EvaluateAfter) return;

        if (!targetValid)
        {
            Finalize("目标丢失", distance, hp);
            return;
        }

        float approach = startDistance - distance;
        float separated = distance - startDistance;

        switch (actionLabel)
        {
            case "FocusFire":
            case "Hold":
                Finalize(damage > 0 ? "命中 " + damage + " 点" : "一枪未中", distance, hp);
                break;

            case "Advance":
            case "Flank":
                Finalize(approach > 1f
                        ? "推进 " + F1(approach) + "m"
                        : "被阻挡/未前进 (" + F1(approach) + "m)",
                    distance, hp);
                break;

            case "Retreat":
                Finalize(separated > 1f || hp >= startHp
                        ? "拉开 " + F1(separated) + "m"
                        : "撤退失败（仍被压制）",
                    distance, hp);
                break;

            default:
                Finalize("巡逻中", distance, hp);
                break;
        }
    }

    private void Finalize(string reason, float distance, int hp)
    {
        var line = (fromLlm ? "[LLM] " : "[本地] ") + actionLabel +
                   (string.IsNullOrEmpty(targetId) ? "" : "->" + targetId) +
                   " : " + reason +
                   " (距 " + F1(startDistance) + "->" + F1(distance) + "m, HP " + startHp + "->" + hp + ")";

        LastOutcome = line;
        history.Add(line);
        while (history.Count > HistoryCapacity) history.RemoveAt(0);

        active = false;
        damage = 0;
    }

    private static string F1(float value)
    {
        return value.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
