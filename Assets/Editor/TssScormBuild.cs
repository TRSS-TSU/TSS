using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class TssScormBuild
{
    public const string Output = "Builds/WebGL_SCORM";
    public const string ZipPath = "Builds/TSS2_SCORM_12.zip";
    private const string StatusPath = "Builds/ScormBuildStatus.txt";

    [MenuItem("TSS/Build/Build WebGL and SCORM 1.2")]
    public static void Build()
    {
        Directory.CreateDirectory("Builds");
        var compression = PlayerSettings.WebGL.compressionFormat;
        try
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before building.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new InvalidOperationException("Select the WebGL build target first.");
            if (PlayerSettings.WebGL.template != "PROJECT:TssLmsResponsive")
                throw new InvalidOperationException("The TssLmsResponsive WebGL template is required.");
            for (var i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save your scene edits before building.");
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0 || !scenes.Contains("Assets/Scenes/Results.unity"))
                throw new InvalidOperationException("Enabled build scenes must include Results.");
            File.WriteAllText(StatusPath, "BUILDING: " + DateTime.UtcNow.ToString("O"));
            // Moodle and Python HTTP hosting do not need special Content-Encoding headers.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = scenes, locationPathName = Output, target = BuildTarget.WebGL, options = BuildOptions.None });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("WebGL build " + report.summary.result + "; errors=" + report.summary.totalErrors);
            Package(Output, ZipPath);
            File.Copy("Tools/ScormReview.html", "Builds/ScormReview.html", true);
            File.WriteAllText(StatusPath, "SUCCEEDED: " + Path.GetFullPath(ZipPath) + "\n" + DateTime.UtcNow.ToString("O"));
            Debug.Log("[TSS SCORM] Built local-compatible WebGL and SCORM 1.2 ZIP: " + ZipPath);
        }
        catch (Exception e)
        {
            File.WriteAllText(StatusPath, "FAILED: " + e.Message);
            Debug.LogError("[TSS SCORM] " + e);
        }
        finally { PlayerSettings.WebGL.compressionFormat = compression; }
    }

    public static void Package(string folder, string zipPath)
    {
        if (!File.Exists(Path.Combine(folder, "scorm.js")) || !File.ReadAllText(Path.Combine(folder, "index.html")).Contains("scorm.js"))
            throw new InvalidOperationException("Build with the SCORM-enabled template before packaging.");
        var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => f.Substring(folder.TrimEnd(Path.DirectorySeparatorChar, '/').Length + 1).Replace('\\', '/'))
            .Where(f => f != "imsmanifest.xml" && !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        XNamespace ims = "http://www.imsproject.org/xsd/imscp_rootv1p1p2";
        XNamespace adl = "http://www.adlnet.org/xsd/adlcp_rootv1p2";
        var resource = new XElement(ims + "resource", new XAttribute("identifier", "TSS2_RESOURCE"), new XAttribute("type", "webcontent"), new XAttribute(adl + "scormtype", "sco"), new XAttribute("href", "index.html"), files.Select(f => new XElement(ims + "file", new XAttribute("href", f))));
        var manifest = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(ims + "manifest", new XAttribute("identifier", "TSS2_SCORM_12"), new XAttribute("version", "1"), new XAttribute(XNamespace.Xmlns + "adlcp", adl),
                new XElement(ims + "metadata", new XElement(ims + "schema", "ADL SCORM"), new XElement(ims + "schemaversion", "1.2")),
                new XElement(ims + "organizations", new XAttribute("default", "TSS2_ORGANIZATION"),
                    new XElement(ims + "organization", new XAttribute("identifier", "TSS2_ORGANIZATION"), new XElement(ims + "title", "TSS2 Training Simulator"),
                        new XElement(ims + "item", new XAttribute("identifier", "TSS2_ACTIVITY"), new XAttribute("identifierref", "TSS2_RESOURCE"), new XElement(ims + "title", "TSS2 - Evaluation Review")))),
                new XElement(ims + "resources", resource)));
        manifest.Save(Path.Combine(folder, "imsmanifest.xml"));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath)));
        using (var archive = new ZipArchive(File.Create(zipPath), ZipArchiveMode.Create))
            foreach (var file in files.Concat(new[] { "imsmanifest.xml" }))
                archive.CreateEntryFromFile(Path.Combine(folder, file), file, System.IO.Compression.CompressionLevel.Optimal);
    }
}
