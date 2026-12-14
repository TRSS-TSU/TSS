using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

[Serializable]
public sealed class TssScormState
{
    public string mode = "local";
    public string learnerId;
    public string learnerName;
    public string message = "Local testing - LMS reporting unavailable.";
    public string submittedAttemptId;
    public bool hasPendingSubmission;
    public bool CanSubmit => mode == "connected" || mode == "error";
}

[Serializable]
public sealed class TssScormObjective
{
    public string id;
    public bool isComplete;
    public double score, maximumScore;
}

[Serializable]
public sealed class TssScormItem
{
    public string id;
    public string objectiveId;
    public bool isComplete;
}

[Serializable]
public sealed class TssScormTask
{
    public string id, objectiveId, feedbackState;
    public string title;
    public string[] remaining;
    public bool isComplete, critical;
    public double pointsEarned, pointsPossible;
    public int correctCount, requiredCount;
}

[Serializable]
public sealed class TssArchiveState
{
    public string mode = "disabled", message = "", attemptId = "";
}

[Serializable]
public sealed class TssArchiveDevice
{
    public string key, label, category, location, configuration, stateMessage;
    public bool installed, startingConfiguration;
}

[Serializable]
public sealed class TssScormReport
{
    public int schemaVersion = 2;
    public bool hasScore, passed;
    public double score, maximumScore = 100, passingScore;
    public string rubricId, rubricVersion;
    public string[] criticalFailures = Array.Empty<string>();
    public List<TssScormTask> tasks = new();
    public string attemptId;
    public string sessionId, submissionStage, submittedAt, scenarioRevision;
    public bool progression;
    public string scenarioId;
    public string applicationVersion;
    public int profileSeed;
    public string studentId;
    public float elapsedSeconds;
    public List<TssArchiveDevice> devices = new();
    public List<TssScormObjective> objectives = new();
    public List<TssScormItem> items = new();

    public static TssScormReport Create(TssResultsSnapshot snapshot)
    {
        if (snapshot?.Assessment == null) throw new ArgumentException("A frozen assessment is required.");
        if (snapshot.Rubric != null && !snapshot.Rubric.IsValid) throw new ArgumentException("Rubric configuration is invalid.");
        var report = new TssScormReport {
            attemptId = snapshot.AttemptId, scenarioId = snapshot.Assessment.ScenarioId,
            applicationVersion = Application.version, profileSeed = snapshot.NetworkProfile?.Seed ?? 0,
            studentId = snapshot.StudentId, elapsedSeconds = snapshot.ElapsedSeconds
        };
        foreach (var device in snapshot.DeviceConfigurations)
            report.devices.Add(new TssArchiveDevice {
                key = device.StableKey, label = device.Label, category = device.Category.ToString(), location = device.Location,
                installed = device.IsInstalled, startingConfiguration = device.IsStartingConfiguration, stateMessage = device.StateMessage,
                configuration = device.HasTerminalState && device.Configuration != null ?
                    TssCliCommandProcessor.BuildResultsShowReview(device.Configuration, device.PossibleIncorrectConfiguration, device.ConfigurationErrors) : string.Empty
            });
        foreach (var wp in snapshot.Assessment.WorkPackages)
        {
            var objectiveId = "WP" + wp.WorkPackage;
            report.objectives.Add(new TssScormObjective { id = objectiveId, isComplete = wp.IsComplete });
            // Existing repeated IDs represent one requirement: every matching check must pass.
            foreach (var group in wp.Conditions.GroupBy(c => c.Id, StringComparer.Ordinal))
                report.items.Add(new TssScormItem {
                    id = Identifier(objectiveId + "." + group.Key), objectiveId = objectiveId,
                    isComplete = group.All(c => c.IsComplete)
                });
        }
        if (snapshot.Rubric != null)
        {
            var rubric = snapshot.Rubric;
            report.hasScore = true; report.score = rubric.Score; report.passed = rubric.Passed;
            report.rubricId = rubric.Id; report.rubricVersion = rubric.Version; report.passingScore = rubric.PassingScore;
            report.criticalFailures = rubric.CriticalFailures.ToArray();
            foreach (var task in rubric.Tasks)
                report.tasks.Add(new TssScormTask {
                    id = "B4." + task.Id, objectiveId = "WP" + task.WorkPackage, feedbackState = task.State,
                    title = task.Title, remaining = task.Evidence.Where(e => !e.Correct).Select(e => e.Label).ToArray(),
                    isComplete = task.IsCorrect, critical = task.Critical, pointsEarned = task.Earned, pointsPossible = task.Maximum,
                    correctCount = task.CorrectCount, requiredCount = task.Evidence.Count
                });
            foreach (var objective in report.objectives)
            {
                var tasks = report.tasks.Where(t => t.objectiveId == objective.id).ToArray();
                objective.score = tasks.Sum(t => t.pointsEarned); objective.maximumScore = tasks.Sum(t => t.pointsPossible);
                objective.isComplete = tasks.Length > 0 && tasks.All(t => t.isComplete);
            }
        }
        return report;
    }

    public static string Identifier(string value)
    {
        var encoded = Uri.EscapeDataString(value ?? string.Empty);
        if (encoded.Length <= 240) return encoded;
        uint hash = 2166136261;
        foreach (var c in value) { hash ^= c; hash *= 16777619; }
        return encoded.Substring(0, 220) + "-" + hash.ToString("x8");
    }
}

// The browser owns the SCO session; Unity scene changes must not initialize or finish it.
public static class TssScormSession
{
#if UNITY_WEBGL && !UNITY_EDITOR
#if TSS_AFNET_DEMO
    [DllImport("__Internal")] private static extern string TssDemo_GetState(string attemptId);
    [DllImport("__Internal")] private static extern void TssDemo_Submit(string attemptId, string report);
#else
    [DllImport("__Internal")] private static extern string TssScorm_GetState();
    [DllImport("__Internal")] private static extern string TssScorm_Submit(string report);
    [DllImport("__Internal")] private static extern string TssArchive_GetState();
#endif
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize() => GetState();

    public static TssArchiveState GetArchiveState()
    {
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
        try { return JsonUtility.FromJson<TssArchiveState>(TssArchive_GetState()) ?? new TssArchiveState(); }
        catch (Exception) { return new TssArchiveState { mode = "error", message = "Attempt archive unavailable. Please retry." }; }
#else
        return new TssArchiveState();
#endif
    }

    public static TssScormState GetState(string attemptId = "")
    {
#if UNITY_WEBGL && !UNITY_EDITOR && TSS_AFNET_DEMO
        return JsonUtility.FromJson<TssScormState>(TssDemo_GetState(attemptId ?? "")) ?? new TssScormState();
#elif UNITY_WEBGL && !UNITY_EDITOR
        try { return JsonUtility.FromJson<TssScormState>(TssScorm_GetState()) ?? new TssScormState(); }
        catch (Exception) { return new TssScormState { mode = "error", message = "LMS connection unavailable. Retry submission or contact your instructor." }; }
#else
        return new TssScormState();
#endif
    }

    public static TssScormState Submit(TssResultsSnapshot snapshot)
    {
#if UNITY_WEBGL && !UNITY_EDITOR && TSS_AFNET_DEMO
        var report = TssScormReport.Create(snapshot);
        // IIS supplies the participant identity for this build.
        report.studentId = string.Empty;
        try { TssDemo_Submit(report.attemptId, JsonUtility.ToJson(report)); }
        catch (Exception) { return new TssScormState { mode = "error", message = "Could not save the attempt. Retry submission." }; }
        return GetState(report.attemptId);
#elif UNITY_WEBGL && !UNITY_EDITOR
        try {
            var state = GetState();
            var report = state.hasPendingSubmission ? string.Empty : JsonUtility.ToJson(TssScormReport.Create(snapshot));
            return JsonUtility.FromJson<TssScormState>(TssScorm_Submit(report)) ?? new TssScormState();
        }
        catch (Exception) { return new TssScormState { mode = "error", message = "LMS submission failed. Your results remain available; please retry." }; }
#else
        return new TssScormState();
#endif
    }
}
