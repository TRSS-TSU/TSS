using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class TssAfnetDemoBuild
{
    [MenuItem("TSS/Developer/Build Standalone AFNET Demo")]
    public static void Build()
    {
        const string root = "Builds/AFNET_Demo";
        Directory.CreateDirectory(root);
        var status = Path.Combine(root, "BuildStatus.txt");
        var template = PlayerSettings.WebGL.template;
        var compression = PlayerSettings.WebGL.compressionFormat;
        try
        {
            if (EditorApplication.isPlaying || EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new InvalidOperationException("Exit Play Mode and select WebGL before building.");
            for (var i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save scene edits before building.");

            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (!scenes.Contains("Assets/Scenes/Results.unity"))
                throw new InvalidOperationException("The Results scene must be enabled.");

            // A fresh output keeps files from an earlier package out of the transfer.
            var output = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"), "Simulator");
            File.WriteAllText(status, "BUILDING: " + output);
            PlayerSettings.WebGL.template = "PROJECT:TssAfnetDemo";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = scenes, locationPathName = output, target = BuildTarget.WebGL,
                extraScriptingDefines = new[] { "TSS_AFNET_DEMO" }
            });
            if (build.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("WebGL build " + build.summary.result + ". Errors: " + build.summary.totalErrors);

            File.WriteAllText(status, "SUCCEEDED: " + Path.GetFullPath(output));
            Debug.Log("[TSS AFNET] Standalone WebGL built at " + output);
        }
        catch (Exception error)
        {
            File.WriteAllText(status, "FAILED: " + error.Message);
            throw;
        }
        finally
        {
            PlayerSettings.WebGL.template = template;
            PlayerSettings.WebGL.compressionFormat = compression;
        }
    }
}
