using System.IO;
using UnityEditor;

// Batch: Unity.exe -batchmode -quit -projectPath <unity> -executeMethod BuildBundles.Build -logFile <log>
public static class BuildBundles
{
    [MenuItem("Manabound/Build bundle")]
    public static void Build()
    {
        CradleClip.Build();
        const string outDir = "../bundles";
        Directory.CreateDirectory(outDir);
        var build = new AssetBundleBuild
        {
            assetBundleName = "manabound.bundle",
            // Crawl clips from the alpha (Akipo, humanoid muscle curves).
            assetNames = new[] { "Assets/Crawl/root_Crawl Start.anim", "Assets/Crawl/root_Crawl Loop Fwd.anim", "Assets/Crawl/root_Crawl Stop.anim",
                // our own cradle pose, generated from the config muscles (CradleClip)
                CradleClip.Path, CradleClip.MirrorPath },
        };
        BuildPipeline.BuildAssetBundles(outDir, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
    }
}
