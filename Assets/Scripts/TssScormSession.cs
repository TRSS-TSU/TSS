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
    public bool isComplete, critical;
    public double pointsEarned, pointsPossible;
    public int correctCount, requiredCount;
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
    public string scenarioId;
    public string applicationVersion;
    public int profileSeed;
    public List<TssScormObjective> objectives = new();
    public List<TssScormItem> items = new();

    public static TssScormReport Create(TssResultsSnapshot snapshot)
    {
        if (snapshot?.Assessment == null) throw new ArgumentException("A frozen assessment is required.");
        if (snapshot.Rubric != null && !snapshot.Rubric.IsValid) throw new ArgumentException("Rubric configuration is invalid.");
        var report = new TssScormReport {
            attemptId = snapshot.AttemptId, scenarioId = snapshot.Assessment.ScenarioId,
            applicationVersion = Application.version, profileSeed = snapshot.NetworkProfile?.Seed ?? 0
        };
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
    [DllImport("__Internal")] private static extern string TssScorm_GetState();
    [DllImport("__Internal")] private static extern string TssScorm_Submit(string report);
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize() => GetState();

    public static TssScormState GetState()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        try { return JsonUtility.FromJson<TssScormState>(TssScorm_GetState()) ?? new TssScormState(); }
        catch (Exception) { return new TssScormState { mode = "error", message = "LMS connection unavailable. Retry submission or contact your instructor." }; }
#else
        return new TssScormState();
#endif
    }

    public static TssScormState Submit(TssResultsSnapshot snapshot)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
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
