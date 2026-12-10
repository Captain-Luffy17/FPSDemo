#if UNITY_EDITOR
using System.Collections.Generic;
using Photon.Pun;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 生成 AI 敌人预制体（Assets/resources/AIEnemy.prefab）。
/// Photon 需要在 Resources 里有同名预制体才能在各端实例化，所以用脚本生成、且可重复执行。
/// 菜单：Tools/FPS/AI/Rebuild AI Enemy Prefab
/// </summary>
public static class AIEnemyPrefabBuilder
{
    private const string PrefabPath = "Assets/resources/AIEnemy.prefab";
    private const string MaterialFolder = "Assets/Materials";

    [MenuItem("Tools/FPS/AI/Rebuild AI Enemy Prefab")]
    public static void Rebuild()
    {
        EnsureFolder("Assets", "Materials");

        var bodyMaterial = CreateMaterial("AI_Body", new Color(0.13f, 0.15f, 0.19f), 0.35f, 0.55f, Color.black);
        var headMaterial = CreateMaterial("AI_Head", new Color(0.2f, 0.22f, 0.26f), 0.45f, 0.5f, Color.black);
        var visorMaterial = CreateMaterial("AI_Visor", new Color(0.75f, 0.08f, 0.06f), 0.8f, 0.2f, new Color(1.8f, 0.12f, 0.08f));
        var gunMaterial = CreateMaterial("AI_Gun", new Color(0.08f, 0.08f, 0.09f), 0.5f, 0.7f, Color.black);

        var root = new GameObject("AIEnemy");
        root.transform.position = Vector3.zero;

        var rigidbody = root.AddComponent<Rigidbody>();
        rigidbody.mass = 75f;
        rigidbody.drag = 0f;
        rigidbody.angularDrag = 0.05f;
        rigidbody.useGravity = true;
        rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
        rigidbody.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

        var capsule = root.AddComponent<CapsuleCollider>();
        capsule.radius = 0.35f;
        capsule.height = 1.8f;
        capsule.center = new Vector3(0f, 0.9f, 0f);

        var body = CreatePrimitive("Body", PrimitiveType.Capsule, root.transform, bodyMaterial);
        body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        body.transform.localScale = new Vector3(0.7f, 0.85f, 0.7f);

        var head = CreatePrimitive("Head", PrimitiveType.Sphere, root.transform, headMaterial);
        head.transform.localPosition = new Vector3(0f, 1.66f, 0f);
        head.transform.localScale = Vector3.one * 0.5f;

        var visor = CreatePrimitive("Visor", PrimitiveType.Cube, root.transform, visorMaterial);
        visor.transform.localPosition = new Vector3(0f, 1.68f, 0.22f);
        visor.transform.localScale = new Vector3(0.34f, 0.08f, 0.06f);

        var gun = CreatePrimitive("Gun", PrimitiveType.Cube, root.transform, gunMaterial);
        gun.transform.localPosition = new Vector3(0.46f, 1.22f, 0.28f);
        gun.transform.localScale = new Vector3(0.1f, 0.13f, 0.6f);

        var muzzle = new GameObject("Muzzle");
        muzzle.transform.SetParent(root.transform, false);
        muzzle.transform.localPosition = new Vector3(0.46f, 1.22f, 0.62f);

        var nameTag = new GameObject("NameTag");
        nameTag.transform.SetParent(root.transform, false);
        nameTag.transform.localPosition = new Vector3(0f, 2.15f, 0f);
        nameTag.AddComponent<FaceObjectToCamera>();

        var nameLabel = CreateLabel("Name", nameTag.transform, 3.2f, Color.white, new Vector3(0f, 0.15f, 0f));
        var speechLabel = CreateLabel("Speech", nameTag.transform, 2.4f, new Color(1f, 0.9f, 0.5f), new Vector3(0f, -0.3f, 0f));
        speechLabel.text = "";

        var controller = root.AddComponent<AIEnemyController>();
        controller.muzzle = muzzle.transform;
        controller.nameLabel = nameLabel;
        controller.speechLabel = speechLabel;
        controller.bodyRenderers = new Renderer[]
        {
            body.GetComponent<Renderer>(),
            head.GetComponent<Renderer>(),
            visor.GetComponent<Renderer>(),
            gun.GetComponent<Renderer>(),
        };

        var view = root.AddComponent<PhotonView>();
        view.Synchronization = ViewSynchronization.UnreliableOnChange;
        view.OwnershipTransfer = OwnershipOption.Takeover;
        view.ObservedComponents = new List<Component> { controller };

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[AI] 已生成预制体 " + PrefabPath);
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
    }

    private static GameObject CreatePrimitive(string name, PrimitiveType type, Transform parent, Material material)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);

        var collider = go.GetComponent<Collider>();
        if (collider != null) Object.DestroyImmediate(collider);

        var renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.sharedMaterial = material;

        return go;
    }

    private static TextMeshPro CreateLabel(string name, Transform parent, float fontSize, Color color, Vector3 localPosition)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        // FaceObjectToCamera 会把 +Z 朝向相机，而 TMP 正面是 -Z，这里翻转 180° 以免文字镜像
        go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

        var label = go.AddComponent<TextMeshPro>();
        label.font = TMP_Settings.defaultFontAsset;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.sizeDelta = new Vector2(6f, 1f);
        label.text = "AI";
        return label;
    }

    private static Material CreateMaterial(string name, Color color, float smoothness, float metallic, Color emission)
    {
        var path = MaterialFolder + "/" + name + ".mat";
        var shader = Shader.Find("Standard");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        material.shader = shader;
        material.color = color;
        material.SetFloat("_Glossiness", smoothness);
        material.SetFloat("_Metallic", metallic);

        if (emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        EditorUtility.SetDirty(material);
        return material;
    }

    private static void EnsureFolder(string parent, string child)
    {
        var path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
#endif
