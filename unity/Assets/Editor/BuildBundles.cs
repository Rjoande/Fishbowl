using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Builds the shader asset bundle(s) shipped in GameData/Fishbowl/Shaders.
// Batch mode: Unity.exe -batchmode -quit -projectPath unity -executeMethod BuildBundles.BuildWindows
public static class BuildBundles
{
    private const string ShaderFolder = "Assets/Shaders";

    [MenuItem("Fishbowl/Build Windows bundle")]
    public static void BuildWindows()
    {
        // KSP on Windows runs D3D11 by default, OpenGL Core with -force-glcore
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
            new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.OpenGLCore });
        Build("fishbowl-windows.bundle", BuildTarget.StandaloneWindows64);
    }

    private static void Build(string bundleName, BuildTarget target)
    {
        string[] shaders = Directory.GetFiles(ShaderFolder, "*.shader")
            .Select(p => p.Replace('\\', '/'))
            .ToArray();

        // Unity writes manifests next to the bundle: build in a scratch folder, ship only the bundle
        string buildDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Build"));
        string shipDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../GameData/Fishbowl/Shaders"));
        Directory.CreateDirectory(buildDir);
        Directory.CreateDirectory(shipDir);

        var build = new AssetBundleBuild { assetBundleName = bundleName, assetNames = shaders };
        var manifest = BuildPipeline.BuildAssetBundles(buildDir, new[] { build },
            BuildAssetBundleOptions.ForceRebuildAssetBundle, target);
        if (manifest == null)
            throw new System.Exception("[Fishbowl] Asset bundle build failed");

        File.Copy(Path.Combine(buildDir, bundleName), Path.Combine(shipDir, bundleName), true);
        Debug.Log("[Fishbowl] Built " + bundleName + " with " + shaders.Length + " shader(s): " + string.Join(", ", shaders));
    }
}
