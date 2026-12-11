using System;

/// <summary>
/// LLM 请求的重试与熔断策略（纯 C#，可脱离 Unity 测试）。
/// 职责：决定"这次失败要不要重试"以及"连续失败多少次后暂停请求"。
/// </summary>
public class LlmRetryPolicy
{
    public int MaxAttempts { get; private set; }
    public int FailureThreshold { get; private set; }
    public float CooldownSeconds { get; private set; }

    private int consecutiveFailures;
    private float circuitOpenUntil = float.NegativeInfinity;

    public LlmRetryPolicy(int maxAttempts = 2, int failureThreshold = 5, float cooldownSeconds = 60f)
    {
        MaxAttempts = Math.Max(1, maxAttempts);
        FailureThreshold = Math.Max(1, failureThreshold);
        CooldownSeconds = Math.Max(1f, cooldownSeconds);
    }

    public int ConsecutiveFailures
    {
        get { return consecutiveFailures; }
    }

    public bool IsCircuitOpen(float now)
    {
        return now < circuitOpenUntil;
    }

    public float CircuitRemaining(float now)
    {
        return Math.Max(0f, circuitOpenUntil - now);
    }

    public void OnSuccess()
    {
        consecutiveFailures = 0;
    }

    /// <summary>记录一次失败；返回 true 表示本次失败刚好触发了熔断。</summary>
    public bool OnFailure(float now)
    {
        consecutiveFailures++;

        if (consecutiveFailures >= FailureThreshold && !IsCircuitOpen(now))
        {
            circuitOpenUntil = now + CooldownSeconds;
            // 熔断后重新计数：冷却结束仍失败时需要再累计到阈值才会再次熔断
            consecutiveFailures = 0;
            return true;
        }

        return false;
    }

    /// <summary>校验失败后是否值得带提示再试一次（Fatal 不重试）。</summary>
    public bool ShouldRetry(ValidationStatus status, int attemptIndex)
    {
        return status == ValidationStatus.Repairable && attemptIndex + 1 < MaxAttempts;
    }
}
