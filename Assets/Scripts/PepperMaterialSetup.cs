#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

public class PepperMaterialSetup : MonoBehaviour
{
    [MenuItem("Tools/Setup Pepper Materials")]
    static void SetupMaterials()
    {
        GameObject pepper = GameObject.Find("JulietteY20MP");
        if (pepper == null)
        {
            Debug.LogError("Cannot find JulietteY20MP in scene!");
            return;
        }

        string matFolder = "Assets/Materials/PepperMaterials";
        if (!AssetDatabase.IsValidFolder(matFolder))
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(matFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "PepperMaterials");
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");

        Material whitePlastic = CreateMat(matFolder, "Pepper_WhiteBody", urpLit);
        SetColor(whitePlastic, new Color(0.92f, 0.92f, 0.90f, 1f));
        whitePlastic.SetFloat("_Metallic", 0.0f);
        whitePlastic.SetFloat("_Smoothness", 0.55f);

        Material lightGray = CreateMat(matFolder, "Pepper_LightGray", urpLit);
        SetColor(lightGray, new Color(0.75f, 0.75f, 0.75f, 1f));
        lightGray.SetFloat("_Metallic", 0.05f);
        lightGray.SetFloat("_Smoothness", 0.5f);

        Material darkGray = CreateMat(matFolder, "Pepper_DarkGray", urpLit);
        SetColor(darkGray, new Color(0.2f, 0.2f, 0.22f, 1f));
        darkGray.SetFloat("_Metallic", 0.15f);
        darkGray.SetFloat("_Smoothness", 0.4f);

        Material eyeMat = CreateMat(matFolder, "Pepper_Eyes", urpLit);
        SetColor(eyeMat, new Color(0.03f, 0.03f, 0.05f, 1f));
        eyeMat.SetFloat("_Metallic", 0.0f);
        eyeMat.SetFloat("_Smoothness", 0.92f);

        Material tabletMat = CreateMat(matFolder, "Pepper_Tablet", urpLit);
        SetColor(tabletMat, new Color(0.08f, 0.08f, 0.1f, 1f));
        tabletMat.SetFloat("_Metallic", 0.0f);
        tabletMat.SetFloat("_Smoothness", 0.95f);
        tabletMat.EnableKeyword("_EMISSION");
        tabletMat.SetColor("_EmissionColor", new Color(0.01f, 0.03f, 0.06f, 1f));

        Material wheelMat = CreateMat(matFolder, "Pepper_Wheels", urpLit);
        SetColor(wheelMat, new Color(0.15f, 0.15f, 0.15f, 1f));
        wheelMat.SetFloat("_Metallic", 0.0f);
        wheelMat.SetFloat("_Smoothness", 0.25f);

        MeshRenderer[] renderers = pepper.GetComponentsInChildren<MeshRenderer>(true);
        int count = 0;
        foreach (MeshRenderer mr in renderers)
        {
            string n = mr.gameObject.name.ToLower();
            Material assignMat = whitePlastic;

            if (n.Contains("wheel") || n.Contains("caster"))
                assignMat = wheelMat;
            else if (n.Contains("eye") || n.Contains("camera_top") || n.Contains("camera_bottom") || n.Contains("camera_depth"))
                assignMat = eyeMat;
            else if (n.Contains("laser") || n.Contains("sonar") || n.Contains("infrared") || n.Contains("sensor") || n.Contains("bumper"))
                assignMat = darkGray;
            else if (n.Contains("tablet") || n.Contains("screen") || n.Contains("display"))
                assignMat = tabletMat;
            else if (n.Contains("hip") || n.Contains("knee") || n.Contains("ankle") || n.Contains("wrist") || n.Contains("elbow") || n.Contains("hand"))
                assignMat = lightGray;
            else if (n.Contains("finger") || n.Contains("thumb") || n.Contains("phalanx"))
                assignMat = lightGray;

            Material[] mats = new Material[Mathf.Max(1, mr.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = assignMat;
            mr.sharedMaterials = mats;
            count++;
        }

        SkinnedMeshRenderer[] skinned = pepper.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (SkinnedMeshRenderer smr in skinned)
        {
            Material[] mats = new Material[Mathf.Max(1, smr.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++)
                mats[i] = whitePlastic;
            smr.sharedMaterials = mats;
            count++;
        }

        EditorUtility.SetDirty(pepper);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Pepper materials applied to " + count + " renderers!");
    }

    static Material CreateMat(string folder, string name, Shader shader)
    {
        string path = folder + "/" + name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            mat.name = name;
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }
        return mat;
    }

    static void SetColor(Material mat, Color c)
    {
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
    }
}
#endif