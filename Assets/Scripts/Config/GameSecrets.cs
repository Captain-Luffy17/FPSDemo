using System;
using Photon.Pun;
using UnityEngine;

[Serializable]
public class PhotonSecrets
{
    public string appId = "";
    public string region = "";
}

[Serializable]
public class AiSecrets
{
    public bool enabled = false;
    public string apiKey = "";
    public string baseUrl = "https://api.deepseek.com/v1";
    public string model = "deepseek-chat";
    public float decisionInterval = 2.5f;
    public float minRequestInterval = 1.5f;
    public int timeoutSeconds = 10;
    public int enemyCount = 3;
    public float temperature = 0.6f;
}

[Serializable]
public class GameSecretsData
{
    public bool offlineMode = false;
    public PhotonSecrets photon = new PhotonSecrets();
    public AiSecrets ai = new AiSecrets();
}

/// <summary>
/// 本地私密配置（Photon App ID / AI API Key）。仓库里只提交 Secrets.local.example.json，
/// 真正的 Secrets.local.json 被 .gitignore 忽略；也可用环境变量覆盖。
/// </summary>
public static class GameSecrets
{
    public const string ResourceName = "Secrets.local";
    public const string ExampleFileName = "Secrets.local.example.json";
    public const string EnvPhotonAppId = "PHOTON_APP_ID";
    public const string EnvAiApiKey = "AI_API_KEY";

    private static GameSecretsData data;

    public static GameSecretsData Data
    {
        get
        {
            if (data == null) Load();
            return data;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ApplyNetworkSettings()
    {
        Load();
        ApplyToPhoton();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ApplyOfflineMode()
    {
        if (!Data.offlineMode) return;
        if (PhotonNetwork.InRoom || PhotonNetwork.IsConnected) return;
        PhotonNetwork.OfflineMode = true;
        Debug.Log("[Secrets] offlineMode = true，使用单机演示模式（无需 Photon 联网）。");
    }

    public static void Load()
    {
        data = new GameSecretsData();

        var asset = Resources.Load<TextAsset>(ResourceName);
        if (asset != null && !string.IsNullOrWhiteSpace(asset.text))
        {
            try
            {
                JsonUtility.FromJsonOverwrite(asset.text, data);
            }
            catch (Exception e)
            {
                Debug.LogError("[Secrets] 解析 " + ResourceName + ".json 失败：" + e.Message);
            }
        }

        var envPhoton = Environment.GetEnvironmentVariable(EnvPhotonAppId);
        if (!string.IsNullOrEmpty(envPhoton)) data.photon.appId = envPhoton;

        var envKey = Environment.GetEnvironmentVariable(EnvAiApiKey);
        if (!string.IsNullOrEmpty(envKey)) data.ai.apiKey = envKey;

        if (string.IsNullOrEmpty(data.ai.apiKey)) data.ai.enabled = false;
    }

    public static void ApplyToPhoton()
    {
        var settings = PhotonNetwork.PhotonServerSettings;
        if (settings == null)
        {
            Debug.LogError("[Secrets] 找不到 PhotonServerSettings，无法注入 App ID。");
            return;
        }

        if (!string.IsNullOrEmpty(Data.photon.appId))
        {
            settings.AppSettings.AppIdRealtime = Data.photon.appId;
        }
        if (!string.IsNullOrEmpty(Data.photon.region))
        {
            settings.AppSettings.FixedRegion = Data.photon.region;
        }

        if (string.IsNullOrEmpty(settings.AppSettings.AppIdRealtime) && !Data.offlineMode)
        {
            Debug.LogError("[Secrets] 未配置 Photon App ID。请复制 Assets/Resources/" + ExampleFileName +
                           " 为 " + ResourceName + ".json 并填写 photon.appId，或设置环境变量 " + EnvPhotonAppId +
                           "；也可以把 offlineMode 设为 true 单机试玩。");
        }
    }
}
