// PepperVRSetup.cs
// One-shot Editor menu that:
//   1) Configures the ROS Message Browser to point at pepper_vr_msgs and generates the C# classes.
//   2) Builds a minimal PepperVR_Main.unity scene with XR Origin (Quest 3 HMD + 2 controllers) and a RosConnector.
//   3) Switches platform to Android and configures Player/XR settings for Quest 3.
//   4) Builds the APK.
//
// Menu: "Pepper VR" at the top of the editor menu bar.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using Unity.Robotics.ROSTCPConnector.MessageGeneration;
using Unity.Robotics.ROSTCPConnector.Editor.MessageGeneration;

using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

public static class PepperVRSetup
{
    // ---- Constants ----------------------------------------------------------

    public const string ROS_IP   = "192.168.0.49";
    public const int    ROS_PORT = 10000;

    public const string MSG_INPUT_PATH =
        @"E:\tools\vr-pepper-ros2\src\pepper_vr_msgs";
    public const string MSG_REL_OUT_PATH = "RosMessages/PepperVrMsgs";   // relative to Assets/
    public const string ROS_PACKAGE_NAME = "pepper_vr_msgs";

    public const string SCENE_PATH = "Assets/Scenes/PepperVR_Main.unity";
    public const string APK_OUT    = "Build/Android/PepperVR.apk";

    public const string ANDROID_BUNDLE_ID = "com.cowork.peppervr";
    public const string PRODUCT_NAME      = "Pepper VR";
    public const string COMPANY_NAME      = "Cowork";

    // -------------------------------------------------------------------------
    // 0. Run all
    // -------------------------------------------------------------------------
    [MenuItem("Pepper VR/0. Run All (Generate + Scene + Configure + Build)", priority = 0)]
    public static void RunAll()
    {
        if (!EditorUtility.DisplayDialog(
            "Pepper VR — Run All",
            "This will:\n" +
            "  • Configure ROS Message Browser and generate pepper_vr_msgs C#\n" +
            "  • Create Scenes/PepperVR_Main.unity (XR Origin + RosConnector)\n" +
            "  • Switch platform to Android with Quest 3 player settings\n" +
            "  • Build APK to " + APK_OUT + "\n\nProceed?",
            "Yes, do it",
            "Cancel"))
        {
            return;
        }

        GenerateRosMessages();
        EnsurePepperVRScene();
        ConfigureForQuest3();
        BuildApk();
    }

    // -------------------------------------------------------------------------
    // 1. Generate ROS messages
    // -------------------------------------------------------------------------
    [MenuItem("Pepper VR/1. Generate pepper_vr_msgs C# classes", priority = 11)]
    public static void GenerateRosMessages()
    {
        // We do NOT clobber the user's existing ROS Message Browser inputPath
        // (likely humble/share). Generate pepper_vr_msgs directly via the
        // MessageAutoGen API — same code path the GUI's "Build" button calls.
        var settings = MessageGenBrowserSettings.Get();
        // Only set relativeOutPath if blank, to preserve user choice
        if (string.IsNullOrEmpty(settings.relativeOutPath))
        {
            settings.relativeOutPath = MSG_REL_OUT_PATH;
            settings.Save();
        }

        if (!Directory.Exists(MSG_INPUT_PATH))
        {
            Debug.LogError($"[PepperVR] ROS message path not reachable: {MSG_INPUT_PATH}\n" +
                           "Make sure WSL Ubuntu-22.04 is running and the share is published.");
            EditorUtility.DisplayDialog(
                "Pepper VR",
                $"Cannot reach:\n{MSG_INPUT_PATH}\n\n" +
                "Make sure WSL is running and the path is accessible from File Explorer first.",
                "OK");
            return;
        }

        string absOut = Path.Combine(Application.dataPath, MSG_REL_OUT_PATH);
        Directory.CreateDirectory(absOut);

        Debug.Log($"[PepperVR] Generating {ROS_PACKAGE_NAME} -> Assets/{MSG_REL_OUT_PATH}");
        try
        {
            var generated = MessageAutoGen.GeneratePackageMessages(
                MSG_INPUT_PATH, absOut, ROS_PACKAGE_NAME, verbose: true);
            Debug.Log($"[PepperVR] Generated {generated.Count} files: " +
                      string.Join(", ", generated.Select(Path.GetFileName)));
        }
        catch (Exception e)
        {
            Debug.LogError($"[PepperVR] Message generation failed: {e}");
            EditorUtility.DisplayDialog(
                "Pepper VR",
                "Message generation failed. Check Console for details.\n\n" + e.Message,
                "OK");
            return;
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        Debug.Log("[PepperVR] ROS message generation done.");
    }

    // -------------------------------------------------------------------------
    // 2. Build scene with XR Origin + RosConnector
    // -------------------------------------------------------------------------
    [MenuItem("Pepper VR/2. Create PepperVR scene (XR Origin + RosConnector)", priority = 12)]
    public static void EnsurePepperVRScene()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SCENE_PATH));

        // Discard any unsaved Untitled scene without prompting (we're about to
        // either open or create the PepperVR_Main scene anyway).
        var activeSceneNow = EditorSceneManager.GetActiveScene();
        if (activeSceneNow.isDirty && string.IsNullOrEmpty(activeSceneNow.path))
        {
            // Replace the dirty Untitled scene with a fresh empty one so no
            // save prompt is generated when we Open/New below.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        Scene scene;
        if (File.Exists(SCENE_PATH))
        {
            scene = EditorSceneManager.OpenScene(SCENE_PATH, OpenSceneMode.Single);
        }
        else
        {
            scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, SCENE_PATH);
        }

        // --- 2a. XR Origin (VR) -------------------------------------------------
        // Use the XR Interaction Toolkit's built-in menu command to spawn a
        // properly-configured XR Origin. This single menu invocation drops in
        // an XR Origin with Camera + LeftHand/RightHand controllers preset for
        // OpenXR (Meta Quest Touch profile).
        if (GameObject.Find("XR Origin (XR Rig)") == null && GameObject.Find("XR Origin") == null)
        {
            bool ok = EditorApplication.ExecuteMenuItem("GameObject/XR/XR Origin (VR)");
            if (!ok)
            {
                // Older XR Interaction Toolkit menu name
                ok = EditorApplication.ExecuteMenuItem("GameObject/XR/Convert Main Camera To XR Rig");
            }
            if (!ok)
            {
                Debug.LogWarning("[PepperVR] Could not spawn XR Origin via menu — XR Interaction Toolkit may not be imported yet.");
            }
        }

        // --- 2b. Default light + ground so you can see something in headset ---
        if (GameObject.Find("Directional Light") == null)
        {
            var go = new GameObject("Directional Light");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.0f;
            go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }
        if (GameObject.Find("Ground") == null)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(2f, 1f, 2f);
        }
        if (GameObject.Find("RefCube") == null)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "RefCube";
            cube.transform.position = new Vector3(0f, 0.5f, 1.5f);
        }

        // --- 2c. RosConnector -------------------------------------------------
        var rosGo = GameObject.Find("RosConnector") ?? new GameObject("RosConnector");
        var rosConn = rosGo.GetComponent<Unity.Robotics.ROSTCPConnector.ROSConnection>()
                   ?? rosGo.AddComponent<Unity.Robotics.ROSTCPConnector.ROSConnection>();
        rosConn.RosIPAddress    = ROS_IP;
        rosConn.RosPort         = ROS_PORT;
        rosConn.ConnectOnStart  = true;
        rosConn.ShowHud         = true;
        EditorUtility.SetDirty(rosConn);
        Debug.Log($"[PepperVR] RosConnector wired to {ROS_IP}:{ROS_PORT}");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Ensure scene is in build settings
        var buildScenes = EditorBuildSettings.scenes.ToList();
        if (!buildScenes.Any(s => s.path == SCENE_PATH))
        {
            buildScenes.Insert(0, new EditorBuildSettingsScene(SCENE_PATH, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();
        }
        Debug.Log($"[PepperVR] Scene saved: {SCENE_PATH}");
    }

    // -------------------------------------------------------------------------
    // 3. Player + XR settings for Quest 3
    // -------------------------------------------------------------------------
    [MenuItem("Pepper VR/3. Configure For Quest 3 (Android + OpenXR)", priority = 13)]
    public static void ConfigureForQuest3()
    {
        // Switch platform
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            Debug.Log("[PepperVR] Switching active build target to Android…");
            EditorUserBuildSettings.SwitchActiveBuildTarget(
                BuildTargetGroup.Android, BuildTarget.Android);
        }

        // Player settings
        PlayerSettings.companyName  = COMPANY_NAME;
        PlayerSettings.productName  = PRODUCT_NAME;
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, ANDROID_BUNDLE_ID);

        PlayerSettings.colorSpace = ColorSpace.Linear;

        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion       = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.Android.targetSdkVersion    = AndroidSdkVersions.AndroidApiLevelAuto;

        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
            new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan,
                    UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);

        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

        // Wire XR Plug-in Management for Android with the OpenXR loader.
        EnsureXRLoaderEnabled(BuildTargetGroup.Android, "UnityEngine.XR.OpenXR.OpenXRLoader");
        Debug.Log("[PepperVR] XR loader configured: OpenXR (Android).");

        // Enable OpenXR features needed for Quest 3:
        //  • Meta Quest Support  (Android-only, makes the APK launch on Quest)
        //  • Oculus Touch Controller Profile  (controllers + hand poses)
        //  • Meta Quest Touch Plus Profile    (Quest 3 specific bindings)
        ConfigureOpenXRForQuest(BuildTargetGroup.Android);

        AssetDatabase.SaveAssets();
        Debug.Log("[PepperVR] Quest 3 configuration applied.");
    }

    private static void EnsureXRLoaderEnabled(BuildTargetGroup group, string loaderTypeName)
    {
        // Locate the persisted XRGeneralSettingsPerBuildTarget. The XR Plug-in
        // Management package creates it at Assets/XR/ when its Project Settings
        // page is first opened or when packages are imported with auto-config.
        var perBuild = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(
            "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");

        if (perBuild == null)
        {
            // Try to read it from EditorBuildSettings under the canonical key.
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out perBuild);
        }

        if (perBuild == null)
        {
            // Last resort — create it. Save to disk *before* AddConfigObject.
            Directory.CreateDirectory("Assets/XR");
            perBuild = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(perBuild, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
            AssetDatabase.SaveAssets();
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perBuild, true);
        }

        // Ensure per-target settings exist for `group`.
        var perTarget = perBuild.SettingsForBuildTarget(group);
        if (perTarget == null)
        {
            perBuild.CreateDefaultSettingsForBuildTarget(group);
            perTarget = perBuild.SettingsForBuildTarget(group);
        }
        if (perTarget == null)
        {
            Debug.LogError($"[PepperVR] Could not create XRGeneralSettings for {group}.");
            return;
        }

        if (perTarget.Manager == null)
        {
            var mgr = ScriptableObject.CreateInstance<XRManagerSettings>();
            mgr.name = group + " Providers";
            AssetDatabase.AddObjectToAsset(mgr, perTarget);
            perTarget.Manager = mgr;
        }

        XRPackageMetadataStore.AssignLoader(perTarget.Manager, loaderTypeName, group);
        EditorUtility.SetDirty(perTarget);
        EditorUtility.SetDirty(perTarget.Manager);
        AssetDatabase.SaveAssets();
    }

    /// <summary>Enable the OpenXR features required for Quest 3 on the given target group.</summary>
    private static void ConfigureOpenXRForQuest(BuildTargetGroup group)
    {
        // Asking for the settings auto-creates the Android section in OpenXR
        // Package Settings if it didn't exist yet.
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
        if (settings == null)
        {
            Debug.LogError($"[PepperVR] OpenXRSettings missing for {group}. Open Project Settings ▶ XR Plug-in Management ▶ OpenXR once to initialize, then retry.");
            return;
        }

        string[] wantedFeatureIds =
        {
            // Android-only — packages the Meta Quest manifest entries into the APK.
            "com.unity.openxr.feature.metaquest",
            // Controller bindings.
            "com.unity.openxr.feature.input.oculustouch",       // Quest 1/2/3 Touch
            "com.unity.openxr.feature.input.metaquestplus",     // Quest 3 Touch Plus
        };

        int turnedOn = 0;
        foreach (var feature in settings.GetFeatures())
        {
            if (feature == null) continue;
            // OpenXRFeature exposes a public 'featureIdInternal' via reflection
            // (private serialized field). Use it via the property if available,
            // otherwise reflect.
            string id = GetFeatureId(feature);
            if (id == null) continue;
            foreach (var wanted in wantedFeatureIds)
            {
                if (string.Equals(id, wanted, StringComparison.Ordinal))
                {
                    if (!feature.enabled)
                    {
                        feature.enabled = true;
                        turnedOn++;
                    }
                    EditorUtility.SetDirty(feature);
                }
            }
        }
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log($"[PepperVR] OpenXR ({group}) features enabled (newly toggled: {turnedOn}). " +
                  "Open Project Settings ▶ XR Plug-in Management ▶ OpenXR ▶ Android tab to verify.");
    }

    private static string GetFeatureId(OpenXRFeature feature)
    {
        // featureIdInternal is a private serialized string in OpenXRFeature; read by reflection.
        var f = typeof(OpenXRFeature).GetField("featureIdInternal",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        return f?.GetValue(feature) as string;
    }

    // -------------------------------------------------------------------------
    // 4. Build APK
    // -------------------------------------------------------------------------
    [MenuItem("Pepper VR/4. Build APK", priority = 14)]
    public static void BuildApk()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(APK_OUT));

        var scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();
        if (scenes.Length == 0) scenes = new[] { SCENE_PATH };

        var opts = new BuildPlayerOptions
        {
            scenes           = scenes,
            target           = BuildTarget.Android,
            targetGroup      = BuildTargetGroup.Android,
            locationPathName = APK_OUT,
            options          = BuildOptions.None
        };

        Debug.Log($"[PepperVR] Building APK -> {APK_OUT}");
        var report = UnityEditor.BuildPipeline.BuildPlayer(opts);
        var summary = report.summary;
        Debug.Log($"[PepperVR] Build result: {summary.result}, " +
                  $"size: {summary.totalSize / (1024 * 1024)} MB, " +
                  $"errors: {summary.totalErrors}");

        if (summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            EditorUtility.RevealInFinder(Path.GetFullPath(APK_OUT));
        }
        else
        {
            EditorUtility.DisplayDialog(
                "Pepper VR",
                $"Build failed: {summary.result}\nErrors: {summary.totalErrors}\nSee Console for details.",
                "OK");
        }
    }

    // -------------------------------------------------------------------------
    // 5. Build & Run (build APK + push to Quest 3 via internal adb)
    // -------------------------------------------------------------------------
    [MenuItem("Pepper VR/5. Build APK + Install To Quest 3 (Build And Run)", priority = 15)]
    public static void BuildAndRun()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (scenes.Length == 0) scenes = new[] { SCENE_PATH };

        Directory.CreateDirectory(Path.GetDirectoryName(APK_OUT));

        var opts = new BuildPlayerOptions
        {
            scenes           = scenes,
            target           = BuildTarget.Android,
            targetGroup      = BuildTargetGroup.Android,
            locationPathName = APK_OUT,
            options          = BuildOptions.AutoRunPlayer,   // auto-installs to connected device
        };
        Debug.Log("[PepperVR] Build + Run -> Quest 3 over USB");
        UnityEditor.BuildPipeline.BuildPlayer(opts);
    }
}
