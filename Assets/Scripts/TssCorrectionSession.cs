using System;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

[Serializable]
public sealed class TssCorrectionState
{
    public string phase = "initial", message;
    public bool available, busy, pending, readOnly, hasCheckpoint, canSave, blocked, error, progression;
    public float officialGrade, correctionGrade;
    public bool Done => phase == "done";
    public bool Initial => phase == "initial";
    public bool CanSave => canSave && !busy && !Done && !blocked;
}

public static class TssCorrectionSession
{
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
    [DllImport("__Internal")] private static extern string TssCorrection_State();
    [DllImport("__Internal")] private static extern string TssCorrection_Read();
    [DllImport("__Internal")] private static extern string TssCorrection_InitialReport();
    [DllImport("__Internal")] private static extern int TssCorrection_Save(string json, int manual);
    [DllImport("__Internal")] private static extern void TssCorrection_Submit(string stage, string report, string snapshot);
    [DllImport("__Internal")] private static extern void TssCorrection_Close();
#else
    private static TssCorrectionState local = new() { available = true };
    private static TssScormReport localInitialReport;
#endif

    public static TssCorrectionState GetState()
    {
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
        return JsonUtility.FromJson<TssCorrectionState>(TssCorrection_State()) ?? new();
#else
        return local;
#endif
    }

    public static string Read()
    {
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
        return TssCorrection_Read();
#else
        return null;
#endif
    }

    public static bool Save(string json, bool manual)
    {
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
        return TssCorrection_Save(json, manual ? 1 : 0) != 0;
#else
        return false;
#endif
    }

    public static TssScormReport InitialReport()
    {
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
        var json = TssCorrection_InitialReport();
        return json == "null" ? null : JsonUtility.FromJson<TssScormReport>(json);
#else
        return localInitialReport;
#endif
    }

    public static bool Qualifies(TssRubricResult rubric) =>
        rubric is { IsValid: true } && rubric.CriticalFailures.Count == 0 && RawPoints(rubric) >= 70;

    private static double RawPoints(TssRubricResult rubric) =>
        rubric.Tasks.Sum(task => !task.WasAttempted || task.Evidence.Count == 0 ? 0 :
            task.Critical ? task.Earned : task.Maximum * task.CorrectCount / task.Evidence.Count);

    public static void Submit(TssTrainingSession session, TssResultsSnapshot snapshot, bool final)
    {
        var state = GetState();
        var stage = final ? "final" : "initial";
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
        if (state.pending)
        {
            TssCorrection_Submit(stage, "", "");
            return;
        }
        var report = TssScormReport.Create(snapshot);
        report.sessionId = session.RunId;
        using var hash = System.Security.Cryptography.SHA256.Create();
        report.attemptId = BitConverter.ToString(hash.ComputeHash(
            System.Text.Encoding.ASCII.GetBytes(session.RunId + ":" + stage)), 0, 16).Replace("-", "").ToLowerInvariant();
        report.submissionStage = stage;
        report.submittedAt = DateTime.UtcNow.ToString("O");
        report.scenarioRevision = session.Scenario.CheckpointRevision;
        report.progression = Qualifies(snapshot.Rubric) || final && state.progression;
        if (snapshot.Rubric is { } rubric)
            report.passed = rubric.CriticalFailures.Count == 0 && RawPoints(rubric) >= rubric.PassingScore;
        TssCorrection_Submit(stage, JsonUtility.ToJson(report), session.CaptureCheckpoint().Encode());
#else
        local.progression |= Qualifies(snapshot.Rubric);
        if (final) local.correctionGrade = (float)(snapshot.Rubric?.Score ?? 0);
        else
        {
            local.officialGrade = (float)(snapshot.Rubric?.Score ?? 0);
            localInitialReport = TssScormReport.Create(snapshot);
        }
        local.phase = final ? "done" : "correction";
#endif
    }

    public static void Restart()
    {
#if !UNITY_WEBGL || UNITY_EDITOR || TSS_AFNET_DEMO
        local = new() { available = true };
        localInitialReport = null;
#endif
    }

    public static void Close()
    {
#if UNITY_WEBGL && !UNITY_EDITOR && !TSS_AFNET_DEMO
        TssCorrection_Close();
#endif
    }
}
