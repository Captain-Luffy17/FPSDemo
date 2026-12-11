using System;

internal static class Program
{
    private static int passed;
    private static int failed;

    private static void Check(string name, bool condition, string detail = null)
    {
        if (condition) { passed++; Console.WriteLine("  PASS  " + name); }
        else { failed++; Console.WriteLine("  FAIL  " + name + (detail == null ? "" : "  -> " + detail)); }
    }

    private static AIContext Context()
    {
        return new AIContext
        {
            self = "AI-01",
            hp = 100,
            state = "Attack",
            enemies = new[]
            {
                new AIEnemyView { id = "player-1", dist = 7.5f, hp = 100, visible = true },
                new AIEnemyView { id = "player-2", dist = 22f, hp = 60, visible = false },
            },
            covers = new[] { new AICoverView { id = "Pallet", dist = 4f } },
            allowedActions = new[] { "Patrol", "Advance", "Hold", "Retreat", "Flank", "FocusFire" },
        };
    }

    private static void ValidatorTests()
    {
        Console.WriteLine("Validator");
        var ctx = Context();
        AIIntent intent;
        ValidationResult r;

        r = AIIntentValidator.Validate(null, ctx, 10f, out intent);
        Check("null reply -> Fatal", r.status == ValidationStatus.Fatal, r.status.ToString());

        r = AIIntentValidator.Validate(new LlmReply { action = null }, ctx, 10f, out intent);
        Check("missing action -> Repairable", r.status == ValidationStatus.Repairable, r.status.ToString());
        Check("missing action reason", r.reason != null && r.reason.Contains("action"), r.reason);

        r = AIIntentValidator.Validate(new LlmReply { action = "绕侧" }, ctx, 10f, out intent);
        Check("bad action -> Repairable", r.status == ValidationStatus.Repairable, r.status.ToString());

        r = AIIntentValidator.Validate(new LlmReply { action = "Flank" }, ctx, 10f, out intent);
        Check("Flank without target -> Repairable", r.status == ValidationStatus.Repairable, r.reason);

        r = AIIntentValidator.Validate(new LlmReply { action = "Flank", target = "player-9" }, ctx, 10f, out intent);
        Check("unknown target -> Repairable", r.status == ValidationStatus.Repairable, r.reason);

        r = AIIntentValidator.Validate(new LlmReply { action = "Flank", target = "player-2" }, ctx, 10f, out intent);
        Check("invisible target + Flank -> Repairable", r.status == ValidationStatus.Repairable, r.reason);

        r = AIIntentValidator.Validate(new LlmReply { action = "Flank", target = "player-1" }, ctx, 10f, out intent);
        Check("valid Flank -> Ok", r.IsOk, r.reason);
        Check("valid Flank sets fromLlm", intent.fromLlm);
        Check("valid Flank ttl = now+4", Math.Abs(intent.expiresAt - 14f) < 0.001f, intent.expiresAt.ToString());

        r = AIIntentValidator.Validate(new LlmReply { action = "focusfire", target = "player-1" }, ctx, 10f, out intent);
        Check("case-insensitive action -> Ok", r.IsOk, r.reason);
        Check("parsed to FocusFire", intent.action == AIAction.FocusFire, intent.action.ToString());

        r = AIIntentValidator.Validate(new LlmReply { action = "Patrol", target = "player-1" }, ctx, 10f, out intent);
        Check("Patrol -> Ok", r.IsOk, r.reason);
        Check("Patrol drops target", intent.targetId == null, intent.targetId);

        r = AIIntentValidator.Validate(new LlmReply { action = "Advance" }, ctx, 10f, out intent);
        Check("Advance without target -> Repairable", r.status == ValidationStatus.Repairable, r.reason);

        var longSpeech = new string('字', 80);
        r = AIIntentValidator.Validate(new LlmReply { action = "Hold", speech = longSpeech }, ctx, 10f, out intent);
        Check("long speech -> Ok (auto trimmed)", r.IsOk, r.reason);
        Check("speech trimmed to 40", intent.speech != null && intent.speech.Length == 40,
            intent.speech == null ? "null" : intent.speech.Length.ToString());

        var quoted = AIIntentValidator.Validate(new LlmReply { action = "FocusFire", target = " \"player-1\" " }, ctx, 10f, out intent);
        Check("quoted/whitespace target sanitized", quoted.IsOk && intent.targetId == "player-1", intent.targetId);

        r = AIIntentValidator.Validate(new LlmReply { action = "Flank", target = "player-9" }, ctx, 10f, out intent);
        var hint = AIIntentValidator.BuildRepairHint(r, ctx);
        Check("repair hint mentions allowed actions", hint.Contains("Flank"), hint);
        Check("repair hint mentions visible target", hint.Contains("player-1"), hint);
        Check("repair hint excludes hidden target", !hint.Contains("player-2"), hint);
    }

    private static void TrackerTests()
    {
        Console.WriteLine("Tracker");
        var t = new AIIntentTracker();

        t.Begin("FocusFire", "player-1", true, 0f, 8f, 100);
        t.ReportDamage(10);
        t.ReportDamage(6);
        t.Tick(1f, true, 8f, 100);
        Check("no verdict before window", t.LastOutcome == null, t.LastOutcome);

        t.Tick(3f, true, 8f, 100);
        Check("FocusFire hit recorded", t.LastOutcome != null && t.LastOutcome.Contains("命中 16 点"), t.LastOutcome);
        Check("tagged as LLM", t.LastOutcome != null && t.LastOutcome.Contains("[LLM]"), t.LastOutcome);

        var t2 = new AIIntentTracker();
        t2.Begin("Advance", "player-1", false, 0f, 20f, 100);
        t2.Tick(3f, true, 10f, 96);
        Check("Advance progress", t2.LastOutcome != null && t2.LastOutcome.Contains("推进 10.0m"), t2.LastOutcome);
        Check("tagged as local", t2.LastOutcome != null && t2.LastOutcome.Contains("[本地]"), t2.LastOutcome);

        var t3 = new AIIntentTracker();
        t3.Begin("Flank", "player-1", true, 0f, 12f, 100);
        t3.Tick(3f, true, 11.9f, 100);
        Check("Flank blocked", t3.LastOutcome != null && t3.LastOutcome.Contains("被阻挡"), t3.LastOutcome);

        var t4 = new AIIntentTracker();
        t4.Begin("Retreat", "player-1", true, 0f, 6f, 40);
        t4.Tick(3f, true, 6.2f, 40);
        Check("Retreat without damage counts as success", t4.LastOutcome != null && t4.LastOutcome.Contains("拉开"), t4.LastOutcome);

        var t5 = new AIIntentTracker();
        t5.Begin("Advance", "player-1", true, 0f, 20f, 100);
        t5.Tick(3f, false, 20f, 100);
        Check("target lost", t5.LastOutcome != null && t5.LastOutcome.Contains("目标丢失"), t5.LastOutcome);

        var t6 = new AIIntentTracker();
        t6.Begin("Advance", "player-1", true, 0f, 20f, 100);
        t6.Tick(1f, true, 15f, 100);
        t6.Begin("Hold", "player-1", true, 1.5f, 15f, 100);
        Check("superseded recorded", t6.LastOutcome != null && t6.LastOutcome.Contains("被新指令取代"), t6.LastOutcome);
        Check("new segment active", t6.IsActive);

        t6.ReportDamage(4);
        t6.Tick(4.5f, true, 15f, 100);
        Check("second segment verdict", t6.LastOutcome != null && t6.LastOutcome.Contains("命中 4 点"), t6.LastOutcome);
        Check("history has 2 entries", t6.History.Length == 2, t6.History.Length.ToString());

        var t7 = new AIIntentTracker();
        for (int i = 0; i < 6; i++)
        {
            t7.Begin("Patrol", null, false, i * 3f, 5f, 100);
            t7.Tick(i * 3f + 3f, true, 5f, 100);
        }
        Check("history capped at capacity", t7.History.Length == AIIntentTracker.HistoryCapacity, t7.History.Length.ToString());

        var t8 = new AIIntentTracker();
        t8.Begin("Hold", "player-1", true, 0f, 5f, 100);
        t8.Begin("Hold", "player-1", true, 1f, 5f, 100);
        Check("same intent does not restart segment", t8.IsActive);
    }

    private static void PolicyTests()
    {
        Console.WriteLine("RetryPolicy");
        var p = new LlmRetryPolicy(2, 5, 60f);

        Check("retry on repairable first attempt", p.ShouldRetry(ValidationStatus.Repairable, 0));
        Check("no retry on last attempt", !p.ShouldRetry(ValidationStatus.Repairable, 1));
        Check("no retry on fatal", !p.ShouldRetry(ValidationStatus.Fatal, 0));

        for (int i = 0; i < 4; i++) p.OnFailure(0f);
        Check("4 failures not open", !p.IsCircuitOpen(0f), p.ConsecutiveFailures.ToString());
        Check("4 failures counted", p.ConsecutiveFailures == 4, p.ConsecutiveFailures.ToString());

        var tripped = p.OnFailure(0f);
        Check("5th failure trips circuit", tripped);
        Check("circuit open", p.IsCircuitOpen(30f));
        Check("counter reset after trip", p.ConsecutiveFailures == 0, p.ConsecutiveFailures.ToString());
        Check("circuit closes after cooldown", !p.IsCircuitOpen(61f));
        Check("remaining seconds", Math.Abs(p.CircuitRemaining(20f) - 40f) < 0.01f, p.CircuitRemaining(20f).ToString());

        var reopened = p.OnFailure(62f);
        Check("single failure after cooldown does not reopen", !reopened);

        p.OnSuccess();
        Check("success resets counter", p.ConsecutiveFailures == 0, p.ConsecutiveFailures.ToString());

        var p2 = new LlmRetryPolicy(3, 2, 10f);
        Check("custom max attempts", p2.MaxAttempts == 3);
        Check("retry allowed on middle attempt", p2.ShouldRetry(ValidationStatus.Repairable, 1));
        p2.OnFailure(0f);
        Check("custom threshold trips at 2", p2.OnFailure(0f));
    }

    private static int Main()
    {
        ValidatorTests();
        TrackerTests();
        PolicyTests();
        Console.WriteLine();
        Console.WriteLine("passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
