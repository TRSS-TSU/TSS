using System;
using System.Linq;
using NUnit.Framework;

public sealed class TssScormTests
{
    [Test]
    public void ReportAggregatesRepeatedConditionsWithoutInventingGrades()
    {
        var conditions = new[] {
            new TssAssessmentCondition("WP3.Subinterfaces", "Management gateway", true),
            new TssAssessmentCondition("WP3.Subinterfaces", "Reception gateway", false),
            new TssAssessmentCondition("WP3.Wan", "WAN", true)
        };
        var assessment = new TssScenarioAssessment("capstone", "Capstone", false,
            Enumerable.Range(1, 4).Select(wp => new TssAssessmentWorkPackage(wp, wp != 3, Array.Empty<string>(), Array.Empty<string>(), wp == 3 ? conditions : Array.Empty<TssAssessmentCondition>())).ToArray());
        var snapshot = TssResultsSnapshot.Create(null, assessment);
        var report = TssScormReport.Create(snapshot);
        Assert.AreEqual(snapshot.AttemptId, report.attemptId);
        Assert.AreEqual("capstone", report.scenarioId);
        Assert.AreEqual(4, report.objectives.Count);
        Assert.AreEqual(2, report.items.Count);
        Assert.IsFalse(report.items.Single(i => i.id.EndsWith("Subinterfaces")).isComplete);
        Assert.IsTrue(report.items.Single(i => i.id.EndsWith("Wan")).isComplete);
        Assert.IsFalse(report.objectives.Single(o => o.id == "WP3").isComplete);
        Assert.IsFalse(report.hasScore);
        Assert.IsEmpty(report.tasks);
        StringAssert.DoesNotContain("password", UnityEngine.JsonUtility.ToJson(report));
    }

    [Test]
    public void IdentifiersAreStableBoundedAndScorm12Safe()
    {
        var value = "WP1.Termination. A / " + new string('x', 500);
        var id = TssScormReport.Identifier(value);
        Assert.LessOrEqual(id.Length, 255);
        Assert.IsTrue(id.All(c => c >= '!' && c <= '~'));
        Assert.AreEqual(id, TssScormReport.Identifier(value));
        Assert.AreNotEqual(id, TssScormReport.Identifier(value + "different"));
    }

    [Test]
    public void LocalEditorModeNeverPretendsToSubmitToLms()
    {
        var state = TssScormSession.GetState();
        Assert.AreEqual("local", state.mode);
        Assert.IsFalse(state.CanSubmit);
        Assert.AreEqual("local", TssScormSession.Submit(null).mode);
    }
}
