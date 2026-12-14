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
        => BuildTo(Output, ZipPath, StatusPath, false);

    [MenuItem("TSS/Build/Build Attempt Archive Test SCORM")]
    public static void BuildAttemptArchiveTest()
        => BuildTo("Builds/AttemptArchiveTesting/WebGL_SCORM", "Builds/AttemptArchiveTesting/TSS2_AttemptArchive_TEST.zip", "Builds/AttemptArchiveTesting/BuildStatus.txt", true);

    [MenuItem("TSS/Build/Build CAPSTONE Moodle Grading Test")]
    public static void BuildCapstoneMoodleGradingTest()
        => BuildTo("Builds/CapstoneMoodleTest/WebGL_SCORM", "Builds/CapstoneMoodleTest/TSS2_CAPSTONE_MOODLE_GRADING_TEST.zip",
            "Builds/CapstoneMoodleTest/BuildStatus.txt", false, true);

    [MenuItem("TSS/Build/Build Moodle Correction Workflow Test")]
    public static void BuildMoodleCorrectionWorkflowTest()
        => BuildTo("Builds/CorrectionWorkflowTest/WebGL_SCORM", "Builds/CorrectionWorkflowTest/TSS2_MOODLE_CORRECTIONS_TEST.zip",
            "Builds/CorrectionWorkflowTest/BuildStatus.txt", false, true, true);

    [MenuItem("TSS/Build/Build Moodle Release Candidate")]
    public static void BuildMoodleReleaseCandidate()
        => BuildTo("Builds/MoodleReleaseCandidate/WebGL_SCORM", "Builds/MoodleReleaseCandidate/TSS2_MOODLE_RELEASE_CANDIDATE.zip",
            "Builds/MoodleReleaseCandidate/BuildStatus.txt", false, false, false, true);

    private static void BuildTo(string output, string zipPath, string statusPath, bool archiveTest,
        bool capstoneMoodleTest = false, bool correctionWorkflowTest = false, bool moodleRelease = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(statusPath));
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
            File.WriteAllText(statusPath, "BUILDING: " + DateTime.UtcNow.ToString("O"));
            // Moodle and Python HTTP hosting do not need special Content-Encoding headers.
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes, locationPathName = output, target = BuildTarget.WebGL, options = BuildOptions.None,
                extraScriptingDefines = capstoneMoodleTest ? new[] { "TSS_CAPSTONE_COMPLETION_TEST" } : Array.Empty<string>()
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("WebGL build " + report.summary.result + "; errors=" + report.summary.totalErrors);
            if (archiveTest) File.WriteAllText(Path.Combine(output, "archive-config.js"), "window.TssArchiveConfig = { enabled: true, environment: 'test', endpoint: 'https://taylortoast.tech/tss2-attempts/api/attempts' };\n");
            if (capstoneMoodleTest || moodleRelease)
            {
                File.Copy("Assets/Editor/TssMoodleAttemptArchive.js.txt", Path.Combine(output, "attempt-archive.js"), true);
                File.WriteAllText(Path.Combine(output, "archive-config.js"),
                    "window.TssArchiveConfig = { enabled: true, hostname: 'moodle.foundry.prod.texnet1.net', databaseId: 13, activityId: 31840, attemptField: 'field_55', reportField: 'field_56'" +
                    (correctionWorkflowTest ? ", showScenarioTestControl: true" : string.Empty) + " };\n");
            }
            Package(output, zipPath, archiveTest, capstoneMoodleTest, moodleRelease);
            File.Copy("Tools/ScormReview.html", Path.Combine(Path.GetDirectoryName(statusPath), "ScormReview.html"), true);
            File.WriteAllText(statusPath, "SUCCEEDED: " + Path.GetFullPath(zipPath) + "\n" + DateTime.UtcNow.ToString("O"));
            Debug.Log("[TSS SCORM] Built local-compatible WebGL and SCORM 1.2 ZIP: " + zipPath);
        }
        catch (Exception e)
        {
            File.WriteAllText(statusPath, "FAILED: " + e.Message);
            Debug.LogError("[TSS SCORM] " + e);
        }
        finally { PlayerSettings.WebGL.compressionFormat = compression; }
    }

    public static void Package(string folder, string zipPath, bool archiveTest = false, bool capstoneMoodleTest = false, bool moodleRelease = false)
    {
        if (!File.Exists(Path.Combine(folder, "scorm.js")) || !File.ReadAllText(Path.Combine(folder, "index.html")).Contains("scorm.js"))
            throw new InvalidOperationException("Build with the SCORM-enabled template before packaging.");
        var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => f.Substring(folder.TrimEnd(Path.DirectorySeparatorChar, '/').Length + 1).Replace('\\', '/'))
            .Where(f => f != "imsmanifest.xml" && !f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        XNamespace ims = "http://www.imsproject.org/xsd/imscp_rootv1p1p2";
        XNamespace adl = "http://www.adlnet.org/xsd/adlcp_rootv1p2";
        var resource = new XElement(ims + "resource", new XAttribute("identifier", "TSS2_RESOURCE"), new XAttribute("type", "webcontent"), new XAttribute(adl + "scormtype", "sco"), new XAttribute("href", "index.html"), files.Select(f => new XElement(ims + "file", new XAttribute("href", f))));
        var manifestId = moodleRelease ? "TSS2_MOODLE_RELEASE" : capstoneMoodleTest ? "TSS2_CAPSTONE_MOODLE_TEST" : archiveTest ? "TSS2_ARCHIVE_TEST" : "TSS2_SCORM_12";
        var title = moodleRelease ? "TSS2 Training Simulator" : capstoneMoodleTest ? "TSS2 CAPSTONE Moodle Grading Test" : archiveTest ? "TSS2 Attempt Archive Test" : "TSS2 Training Simulator";
        var itemTitle = capstoneMoodleTest ? title : archiveTest ? "TSS2 - Attempt Archive Test" : "TSS2 - Evaluation Review";
        var manifest = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(ims + "manifest", new XAttribute("identifier", manifestId), new XAttribute("version", "1"), new XAttribute(XNamespace.Xmlns + "adlcp", adl),
                new XElement(ims + "metadata", new XElement(ims + "schema", "ADL SCORM"), new XElement(ims + "schemaversion", "1.2")),
                new XElement(ims + "organizations", new XAttribute("default", "TSS2_ORGANIZATION"),
                    new XElement(ims + "organization", new XAttribute("identifier", "TSS2_ORGANIZATION"), new XElement(ims + "title", title),
                        new XElement(ims + "item", new XAttribute("identifier", "TSS2_ACTIVITY"), new XAttribute("identifierref", "TSS2_RESOURCE"), new XElement(ims + "title", itemTitle)))),
                new XElement(ims + "resources", resource)));
        manifest.Save(Path.Combine(folder, "imsmanifest.xml"));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath)));
        using (var archive = new ZipArchive(File.Create(zipPath), ZipArchiveMode.Create))
            foreach (var file in files.Concat(new[] { "imsmanifest.xml" }))
                archive.CreateEntryFromFile(Path.Combine(folder, file), file, System.IO.Compression.CompressionLevel.Optimal);
    }
}
