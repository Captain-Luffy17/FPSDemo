using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// DeepSeek（OpenAI 兼容）客户端：把战场快照发给 LLM，拿回一个高层意图。
/// 只做"意图"，不做移动/射击；输出经过三层校验，可修复的带提示重试一次，
/// 连续失败会触发熔断，调用方自动回退到 LocalBrain。
/// </summary>
public class LlmBrain : MonoBehaviour
{
    public const int MaxAttempts = 2;

    private const string SystemPrompt =
        "你是 FPS 游戏《FPSDemo》里敌方 AI 小队的战术大脑。你会收到一份战场快照 JSON，" +
        "请为快照中的 self 这个 AI 选择下一步的高层意图。\n" +
        "规则：\n" +
        "1. action 只能从 allowedActions 里选一个。\n" +
        "2. target 必须是快照中存在的 id；Advance / Flank / FocusFire 必须指定可见的玩家，" +
        "没有合适目标就用 Patrol / Hold。\n" +
        "3. 低血量优先 Retreat，距离远用 Advance，近距离交火用 FocusFire 或 Flank。\n" +
        "4. speech 是一句不超过 24 个字的中文战术短句，可以带点角色个性。\n" +
        "5. lastOutcome / history 是你之前指令的执行结果（[LLM] 表示你下达的，[本地] 表示兜底逻辑下达的）。" +
        "必须据此修正：上一轮 Flank 被阻挡就换一侧或先 Hold 压制；FocusFire 一枪未中就拉近距离。\n" +
        "6. 只输出一个 JSON 对象，形如 {\"action\":\"Advance\",\"target\":\"player-1\",\"speech\":\"压制他！\"}，" +
        "不要输出 Markdown、注释或任何其他文字。";

    [Serializable]
    private class ChatMessage
    {
        public string role;
        public string content;
    }

    [Serializable]
    private class ResponseFormat
    {
        public string type;
    }

    [Serializable]
    private class ChatRequest
    {
        public string model;
        public ChatMessage[] messages;
        public float temperature;
        public int max_tokens;
        public ResponseFormat response_format;
    }

    [Serializable]
    private class Choice
    {
        public ChatMessage message;
    }

    [Serializable]
    private class ChatResponse
    {
        public Choice[] choices;
    }

    private AiSecrets config;
    private bool busy;
    private float lastRequestAt = -999f;
    private float lastErrorLogAt = -999f;
    private readonly LlmRetryPolicy policy = new LlmRetryPolicy(MaxAttempts);

    public string LastError { get; private set; }
    public int SuccessCount { get; private set; }
    public int FailureCount { get; private set; }
    public int RepairAttempts { get; private set; }
    public int RepairedCount { get; private set; }

    public bool IsCircuitOpen
    {
        get { return policy.IsCircuitOpen(Time.unscaledTime); }
    }

    public int ConsecutiveFailures
    {
        get { return policy.ConsecutiveFailures; }
    }

    public bool IsConfigured
    {
        get { return config != null && config.enabled && !string.IsNullOrEmpty(config.apiKey); }
    }

    public bool CanRequest
    {
        get
        {
            return IsConfigured
                   && !busy
                   && !IsCircuitOpen
                   && Time.unscaledTime - lastRequestAt >= Mathf.Max(0.2f, config.minRequestInterval);
        }
    }

    public void Init(AiSecrets secrets)
    {
        config = secrets;
        if (!IsConfigured)
        {
            Debug.Log("[AI] 未配置 API Key，AI 敌人使用本地状态机决策（功能完整，只是没有 LLM 战术）。");
        }
        else
        {
            Debug.Log("[AI] LLM 决策已启用：" + config.baseUrl + " / " + config.model);
        }
    }

    /// <summary>异步请求一个意图；失败或超时回调 null。</summary>
    public void Request(AIContext context, Action<AIIntent> onReply)
    {
        if (!CanRequest)
        {
            if (onReply != null) onReply(default(AIIntent));
            return;
        }

        busy = true;
        lastRequestAt = Time.unscaledTime;
        StartCoroutine(RequestRoutine(context, onReply));
    }

    private IEnumerator RequestRoutine(AIContext context, Action<AIIntent> onReply)
    {
        AIIntent accepted = default(AIIntent);
        string repairHint = null;

        for (int attempt = 1; attempt <= policy.MaxAttempts; attempt++)
        {
            if (IsCircuitOpen)
            {
                RecordFailure("熔断中，跳过请求");
                break;
            }

            string raw = null;
            string transportError = null;

            using (var www = CreateRequest(BuildBody(context, repairHint)))
            {
                yield return www.SendWebRequest();

                if (www.result != UnityWebRequest.Result.Success)
                {
                    transportError = "请求失败 " + www.responseCode + " " + www.error;
                }
                else
                {
                    raw = www.downloadHandler.text;
                }
            }

            if (transportError != null)
            {
                RecordFailure(transportError);
                break;
            }

            var reply = ParseReply(raw);
            var validation = AIIntentValidator.Validate(reply, context, Time.time, out accepted);

            if (validation.IsOk)
            {
                if (attempt > 1) RepairedCount++;
                policy.OnSuccess();
                SuccessCount++;
                break;
            }

            if (!policy.ShouldRetry(validation.status, attempt - 1))
            {
                RecordFailure(validation.status == ValidationStatus.Fatal
                    ? validation.reason + " | " + Shorten(raw, 160)
                    : validation.reason);
                accepted = default(AIIntent);
                break;
            }

            RepairAttempts++;
            repairHint = AIIntentValidator.BuildRepairHint(validation, context);
            Debug.Log("[AI] LLM 输出不合法（" + validation.reason + "），带修正提示重试一次。");
        }

        busy = false;
        if (onReply != null) onReply(accepted);
    }

    private UnityWebRequest CreateRequest(string body)
    {
        var www = new UnityWebRequest(BuildEndpoint(config.baseUrl), UnityWebRequest.kHttpVerbPOST);
        www.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
        www.downloadHandler = new DownloadHandlerBuffer();
        www.SetRequestHeader("Content-Type", "application/json");
        www.SetRequestHeader("Authorization", "Bearer " + config.apiKey);
        www.timeout = Mathf.Max(3, config.timeoutSeconds);
        return www;
    }

    private string BuildBody(AIContext context, string repairHint)
    {
        var messages = new List<ChatMessage>(3)
        {
            new ChatMessage { role = "system", content = SystemPrompt },
            new ChatMessage { role = "user", content = JsonUtility.ToJson(context) },
        };

        if (!string.IsNullOrEmpty(repairHint))
        {
            messages.Add(new ChatMessage { role = "user", content = repairHint });
        }

        var request = new ChatRequest
        {
            model = string.IsNullOrEmpty(config.model) ? "deepseek-chat" : config.model,
            messages = messages.ToArray(),
            temperature = Mathf.Clamp(config.temperature, 0f, 1.5f),
            max_tokens = 220,
            response_format = new ResponseFormat { type = "json_object" },
        };

        return JsonUtility.ToJson(request);
    }

    private void RecordFailure(string reason)
    {
        FailureCount++;
        LastError = reason;

        if (policy.OnFailure(Time.unscaledTime))
        {
            lastErrorLogAt = Time.unscaledTime;
            Debug.LogWarning("[AI] LLM 连续失败，熔断 " + policy.CooldownSeconds +
                             " 秒，期间全部走本地状态机。原因：" + reason);
            return;
        }

        if (Time.unscaledTime - lastErrorLogAt > 15f)
        {
            lastErrorLogAt = Time.unscaledTime;
            Debug.LogWarning("[AI] LLM 不可用，已回退本地状态机：" + reason);
        }
    }

    private static string BuildEndpoint(string baseUrl)
    {
        var root = string.IsNullOrEmpty(baseUrl) ? "https://api.deepseek.com/v1" : baseUrl.TrimEnd('/');
        return root + "/chat/completions";
    }

    private static LlmReply ParseReply(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;

        ChatResponse response;
        try
        {
            response = JsonUtility.FromJson<ChatResponse>(raw);
        }
        catch (Exception)
        {
            return null;
        }

        if (response == null || response.choices == null || response.choices.Length == 0) return null;

        var message = response.choices[0].message;
        var content = message != null ? message.content : null;
        if (string.IsNullOrEmpty(content)) return null;

        var json = ExtractJsonObject(content);
        if (json == null) return null;

        try
        {
            return JsonUtility.FromJson<LlmReply>(json);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>从可能带 Markdown 包裹或前后缀说明的文本里抠出第一个完整的 JSON 对象。</summary>
    private static string ExtractJsonObject(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        return text.Substring(start, end - start + 1);
    }

    private static string Shorten(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Length <= max ? text : text.Substring(0, max) + "...";
    }
}
