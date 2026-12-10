using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// DeepSeek（OpenAI 兼容）客户端：把战场快照发给 LLM，拿回一个高层意图。
/// 只做"意图"，不做移动/射击；任何失败都返回 null，调用方自动回退到 LocalBrain。
/// </summary>
public class LlmBrain : MonoBehaviour
{
    private const string SystemPrompt =
        "你是 FPS 游戏《FPSDemo》里敌方 AI 小队的战术大脑。你会收到一份战场快照 JSON，" +
        "请为快照中的 self 这个 AI 选择下一步的高层意图。\n" +
        "规则：\n" +
        "1. action 只能从 allowedActions 里选一个。\n" +
        "2. target 必须是快照中存在的 id（enemies 里的玩家 id，或 covers 里的掩体 id）；没有合适目标就填空字符串。\n" +
        "3. 低血量优先 Retreat 到掩体，距离远用 Advance，近距离交火用 FocusFire 或 Flank。\n" +
        "4. speech 是一句不超过 24 个字的中文战术短句，可以带点角色个性。\n" +
        "5. 只输出一个 JSON 对象，形如 {\"action\":\"Advance\",\"target\":\"player-1\",\"speech\":\"压制他！\"}，" +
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

    public string LastError { get; private set; }
    public int SuccessCount { get; private set; }
    public int FailureCount { get; private set; }

    public bool IsConfigured
    {
        get { return config != null && config.enabled && !string.IsNullOrEmpty(config.apiKey); }
    }

    public bool CanRequest
    {
        get
        {
            return IsConfigured && !busy && Time.unscaledTime - lastRequestAt >= Mathf.Max(0.2f, config.minRequestInterval);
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
        AIIntent result = default(AIIntent);

        var request = new ChatRequest
        {
            model = string.IsNullOrEmpty(config.model) ? "deepseek-chat" : config.model,
            messages = new[]
            {
                new ChatMessage { role = "system", content = SystemPrompt },
                new ChatMessage { role = "user", content = JsonUtility.ToJson(context) },
            },
            temperature = Mathf.Clamp(config.temperature, 0f, 1.5f),
            max_tokens = 220,
            response_format = new ResponseFormat { type = "json_object" },
        };

        var url = BuildEndpoint(config.baseUrl);
        var body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(request));

        using (var www = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
        {
            www.uploadHandler = new UploadHandlerRaw(body);
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");
            www.SetRequestHeader("Authorization", "Bearer " + config.apiKey);
            www.timeout = Mathf.Max(3, config.timeoutSeconds);

            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                Fail("请求失败 " + www.responseCode + " " + www.error);
            }
            else
            {
                var reply = ParseReply(www.downloadHandler.text);
                if (reply != null && TryBuildIntent(reply, out result))
                {
                    SuccessCount++;
                }
                else
                {
                    Fail("回复无法解析为合法意图：" + Shorten(www.downloadHandler.text, 200));
                }
            }
        }

        busy = false;
        if (onReply != null) onReply(result);
    }

    private void Fail(string reason)
    {
        FailureCount++;
        LastError = reason;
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
        var response = JsonUtility.FromJson<ChatResponse>(raw);
        if (response == null || response.choices == null || response.choices.Length == 0) return null;

        var content = response.choices[0].message != null ? response.choices[0].message.content : null;
        if (string.IsNullOrEmpty(content)) return null;

        content = content.Trim();
        if (content.StartsWith("```"))
        {
            var firstNewline = content.IndexOf('\n');
            if (firstNewline >= 0) content = content.Substring(firstNewline + 1);
            var lastFence = content.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0) content = content.Substring(0, lastFence);
        }

        return JsonUtility.FromJson<LlmReply>(content.Trim());
    }

    private static bool TryBuildIntent(LlmReply reply, out AIIntent intent)
    {
        intent = default(AIIntent);
        if (reply == null || string.IsNullOrEmpty(reply.action)) return false;

        AIAction action;
        if (!Enum.TryParse(reply.action, true, out action)) return false;
        if (action == AIAction.None) return false;

        intent = new AIIntent
        {
            action = action,
            targetId = reply.target,
            speech = reply.speech,
            fromLlm = true,
            expiresAt = Time.time + 4f,
        };
        return true;
    }

    private static string Shorten(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Length <= max ? text : text.Substring(0, max) + "...";
    }
}
