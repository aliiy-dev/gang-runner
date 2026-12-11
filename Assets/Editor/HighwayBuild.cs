using System;
using System.IO;
using System.Linq;
using HighwayHeat;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class HighwayBuild
{
    const string Scene = "Assets/Highway/Highway.unity";
    const string Version = "1.2.0";

    [MenuItem("Highway Heat/Generate startup scene")]
    public static void CreateScene()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("Highway Heat").AddComponent<HighwayGame>();
        var serialized = new SerializedObject(root);
        serialized.FindProperty("litShader").objectReferenceValue = Shader.Find("Universal Render Pipeline/Lit");
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (!EditorSceneManager.SaveScene(root.gameObject.scene, Scene))
            throw new InvalidOperationException("The startup scene could not be saved.");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
        PlayerSettings.companyName = "Runner Studio";
        PlayerSettings.productName = "Gang Runner";
        PlayerSettings.bundleVersion = Version;
        PlayerSettings.runInBackground = true;
        PlayerSettings.defaultScreenWidth = 1440;
        PlayerSettings.defaultScreenHeight = 900;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        SetIcon(NamedBuildTarget.Standalone);
        SetIcon(NamedBuildTarget.Android);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Highway Heat/Build Windows")]
    public static void Windows()
    {
        // URP only packs the render pipeline of the active target's quality level; building Windows while the
        // editor is on Android left the player without its PC renderer resources (blank white screen).
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        CreateScene();
        Build(BuildTarget.StandaloneWindows64, "Builds/Windows/GangRunner.exe");
        CopyCredits("Builds/Windows");
    }

    // Opens the game scene in the Editor and presses Play (used to launch the game from the command line).
    [MenuItem("Highway Heat/Play in Editor")]
    public static void Play()
    {
        if (EditorApplication.isPlaying) return;
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        EditorSceneManager.OpenScene(Scene);
        EditorApplication.isPlaying = true;
    }

    // Browser build for web game portals: Brotli with a JavaScript fallback, so it also runs from any plain web
    // server, and a full-window page template (Assets/WebGLTemplates/GangRunner).
    [MenuItem("Highway Heat/Build WebGL")]
    public static void WebGL()
    {
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
        CreateScene();
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = true;
        PlayerSettings.WebGL.template = "PROJECT:GangRunner";
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.runInBackground = false;
        Build(BuildTarget.WebGL, "Builds/WebGL");
        CopyCredits("Builds/WebGL");
    }

    [MenuItem("Highway Heat/Build Android APK")]
    public static void Android() => BuildAndroid(bundle: false);

    public static void AndroidBundle() => BuildAndroid(bundle: true);

    static void BuildAndroid(bool bundle)
    {
        string destination = AndroidDestination(bundle);
        string keystore = bundle ? RequiredEnvironment("HIGHWAY_ANDROID_KEYSTORE") : null;
        string alias = bundle ? RequiredEnvironment("HIGHWAY_ANDROID_KEY_ALIAS") : null;
        string storePassword = bundle ? RequiredEnvironment("HIGHWAY_ANDROID_STORE_PASSWORD") : null;
        string keyPassword = bundle ? RequiredEnvironment("HIGHWAY_ANDROID_KEY_PASSWORD") : null;
        if (bundle && (!Path.IsPathFullyQualified(keystore) || !File.Exists(keystore)))
            throw new ArgumentException("HIGHWAY_ANDROID_KEYSTORE must point to an existing absolute keystore path.");

        int versionCode = 2;
        string version = bundle ? Environment.GetEnvironmentVariable("HIGHWAY_ANDROID_VERSION_CODE") : null;
        if (version != null && (!int.TryParse(version, out versionCode) || versionCode < 1 || versionCode > 2100000000))
            throw new ArgumentException("HIGHWAY_ANDROID_VERSION_CODE must be between 1 and 2100000000.");

        CreateScene();
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.runnerstudio.highwayheat");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;

        bool oldBundle = EditorUserBuildSettings.buildAppBundle;
        bool oldCustom = PlayerSettings.Android.useCustomKeystore;
        string oldKeystore = PlayerSettings.Android.keystoreName;
        string oldAlias = PlayerSettings.Android.keyaliasName;
        string oldStorePassword = PlayerSettings.Android.keystorePass;
        string oldKeyPassword = PlayerSettings.Android.keyaliasPass;
        int oldVersionCode = PlayerSettings.Android.bundleVersionCode;
        try
        {
            PlayerSettings.Android.bundleVersionCode = versionCode;
            EditorUserBuildSettings.buildAppBundle = bundle;
            if (bundle)
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keystorePass = storePassword;
                PlayerSettings.Android.keyaliasPass = keyPassword;
            }
            Build(BuildTarget.Android, destination);
            CopyCredits(Path.GetDirectoryName(destination));
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = oldBundle;
            if (bundle)
            {
                PlayerSettings.Android.useCustomKeystore = oldCustom;
                PlayerSettings.Android.keystoreName = oldKeystore;
                PlayerSettings.Android.keyaliasName = oldAlias;
                PlayerSettings.Android.keystorePass = oldStorePassword;
                PlayerSettings.Android.keyaliasPass = oldKeyPassword;
                PlayerSettings.Android.bundleVersionCode = oldVersionCode;
                AssetDatabase.SaveAssets();
            }
        }
    }

    static string RequiredEnvironment(string name)
    {
        string value = Environment.GetEnvironmentVariable(name);
        return !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentException($"{name} is required.");
    }

    static void SetIcon(NamedBuildTarget target)
    {
        Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Highway/GangRunnerIcon.png");
        if (icon == null) throw new FileNotFoundException("Gang Runner launcher icon is missing.");
        int slots = PlayerSettings.GetIconSizes(target, IconKind.Application).Length;
        if (slots > 0)
            PlayerSettings.SetIcons(target, Enumerable.Repeat(icon, slots).ToArray(), IconKind.Application);
    }

    static string AndroidDestination(bool bundle)
    {
        string option = bundle ? "-highway-aab" : "-highway-apk";
        string extension = bundle ? ".aab" : ".apk";
        string[] arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, option);
        if (index < 0) return $"Builds/Android/GangRunner-{Version}{extension}";
        if (index + 1 >= arguments.Length || !Path.IsPathFullyQualified(arguments[index + 1])
            || !string.Equals(Path.GetExtension(arguments[index + 1]), extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"{option} requires an absolute {extension} output path.");
        return arguments[index + 1];
    }

    static void Build(BuildTarget target, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { Scene },
            locationPathName = path,
            target = target
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException($"{target} build failed.");
    }

    static void CopyCredits(string destination)
    {
        foreach (string file in new[] { "README.md", "ASSET_LICENSES.md", "SuperTux-LICENSE.txt", "Xonotic-COPYING.txt", "Barlow-OFL.txt" })
            File.Copy(file, Path.Combine(destination, file), true);
    }
}


