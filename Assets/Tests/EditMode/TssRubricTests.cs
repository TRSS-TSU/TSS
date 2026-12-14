using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TssRubricTests
{
    private static TssRubricDefinition Definition() => JsonUtility.FromJson<TssExternalScenarioData>(
        File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Scenarios/capstone.json"))).rubric;

    private static void WithSession(Action<TssTrainingSession, TssScenarioDefinition> check)
    {
        var data = JsonUtility.FromJson<TssExternalScenarioData>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Scenarios/capstone.json")));
        var catalog = Resources.Load<TssScenarioCatalog>(TssScenarioCatalog.ResourcePath);
        Assert.IsTrue(TssExternalScenarioLoader.TryCreate(data, catalog, out var scenario, out var errors), string.Join("\n", errors));
        var go = new GameObject("RubricRegression");
        try { var session = go.AddComponent<TssTrainingSession>(); session.BeginScenario(scenario, "RUBRIC-TEST"); check(session, scenario); }
        finally { Object.DestroyImmediate(go); if (scenario) Object.DestroyImmediate(scenario); }
    }
    private static TssRubricTaskResult Task(TssTrainingSession session, string id) => new TssRubricEvaluator(session).Evaluate().Tasks.Single(t => t.Id == id);
    private static TssRubricEvidence Fact(string id, bool attempted, bool provided, bool correct) => new(id, id, attempted, provided, correct);

    [Test]
    public void FourFeedbackStatesAndPartialCreditAreIndependent()
    {
        var definition = new TssRubricTaskDefinition { id = "1.1", points = 4 };
        var untouched = Enumerable.Range(0, 4).Select(i => Fact(i.ToString(), false, false, false)).ToArray();
        var notAttempted = new TssRubricTaskResult(definition, untouched);
        Assert.AreEqual("not_attempted", notAttempted.State); Assert.AreEqual(0, notAttempted.Earned);
        untouched[0] = Fact("0", true, true, true);
        var partial = new TssRubricTaskResult(definition, untouched);
        Assert.AreEqual("partially_completed_incorrect", partial.State); Assert.AreEqual(1, partial.Earned);
        var incorrect = new TssRubricTaskResult(definition, Enumerable.Range(0, 4).Select(i => Fact(i.ToString(), true, true, i == 0)));
        Assert.AreEqual("completed_incorrect", incorrect.State); Assert.AreEqual(1, incorrect.Earned);
        var correct = new TssRubricTaskResult(definition, Enumerable.Range(0, 4).Select(i => Fact(i.ToString(), true, true, true)));
        Assert.AreEqual("completed_correct", correct.State); Assert.AreEqual(4, correct.Earned);
    }

    [Test]
    public void CriticalStepsRequireEverySubitemAndOverrideThePassingScore()
    {
        var definition = Definition();
        var results = definition.tasks.Select(t => new TssRubricTaskResult(t, new[] { Fact(t.id, true, true, t.id != "3.4") })).ToArray();
        var score = new TssRubricResult(definition, results, Array.Empty<string>());
        Assert.AreEqual(90, score.Score); Assert.IsFalse(score.Passed);
        CollectionAssert.AreEqual(new[] { "3.4" }, score.CriticalFailures);
        var critical = new TssRubricTaskResult(definition.tasks.Single(t => t.id == "3.2"), new[] { Fact("a", true, true, true), Fact("b", true, true, false) });
        Assert.AreEqual(0, critical.Earned);
    }

    [Test]
    public void SeventyIsInclusiveAndNonRubricDiagnosticsDoNotChangeTheGrade()
    {
        var definition = Definition();
        var results = definition.tasks.Select(t => new TssRubricTaskResult(t, new[] { Fact(t.id, true, true, !new[] { "1.1", "2.1", "4.2" }.Contains(t.id)) }));
        var score = new TssRubricResult(definition, results, Array.Empty<string>());
        Assert.AreEqual(83, score.Score); Assert.IsTrue(score.Passed);
        var threshold = new TssRubricDefinition { id = "threshold", version = "1", passingScore = 70 };
        var critical = new TssRubricTaskDefinition { id = "critical", critical = true, points = 70 };
        var other = new TssRubricTaskDefinition { id = "other", points = 30 };
        var atThreshold = new TssRubricResult(threshold, new[] { new TssRubricTaskResult(critical, new[] { Fact("a", true, true, true) }), new TssRubricTaskResult(other, new[] { Fact("b", false, false, false) }) }, Array.Empty<string>());
        Assert.IsTrue(atThreshold.Passed);
    }

    [Test]
    public void ScenarioRubricHasEighteenTasksAndTheCustomerSectionTotals()
    {
        var definition = Definition(); Assert.IsEmpty(definition.Validate()); Assert.AreEqual(18, definition.tasks.Length);
        CollectionAssert.AreEqual(new double[] { 25, 30, 30, 15 }, Enumerable.Range(1, 4).Select(w => definition.tasks.Where(t => t.workPackage == w).Sum(t => t.points)));
        CollectionAssert.AreEquivalent(new[] { "1.4", "2.3", "3.2", "3.4" }, definition.tasks.Where(t => t.critical).Select(t => t.id));
    }

    [Test]
    public void EmptyScenarioStillHasFixedTasksAndNoPhantomPoints()
    {
        WithSession((session, scenario) => {
            var result = new TssRubricEvaluator(session).Evaluate(); Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors));
            Assert.AreEqual(18, result.Tasks.Count); Assert.AreEqual(0, result.Score);
            Assert.IsTrue(result.Tasks.All(t => t.State == "not_attempted"));
            Assert.AreEqual(16, result.Tasks.Single(t => t.Id == "1.5").Evidence.Count);
            Assert.AreEqual(12, result.Tasks.Single(t => t.Id == "1.6").Evidence.Count);
            Assert.AreEqual(4, result.Tasks.Single(t => t.Id == "1.4").Evidence.Count);
        });
    }

    [Test]
    public void OneCorrectPduEarnsOnePointAndRequirementCountsFollowScenario()
    {
        WithSession((session, scenario) => {
            var equipment = ScriptableObject.CreateInstance<EquipmentDefinition>(); equipment.category = EquipmentCategory.Pdu; equipment.useRearRackPlacement = true;
            try {
                var required = scenario.expectedRackPlacements.Single(r => r.requiredName == "PDU1");
                ((IList<InstalledEquipmentRecord>)session.Installed).Add(new InstalledEquipmentRecord(required.rackId, equipment, required.startingU, 1, required.requiredName));
                var task = Task(session, "1.1"); Assert.AreEqual(4, task.Evidence.Count); Assert.AreEqual(1, task.CorrectCount); Assert.AreEqual(1, task.Earned);
                scenario.expectedRackPlacements = scenario.expectedRackPlacements.Where(r => r.requiredName != "IT2").ToArray();
                task = Task(session, "1.1"); Assert.AreEqual(3, task.Evidence.Count); Assert.AreEqual(1.33, task.Earned);
            } finally { Object.DestroyImmediate(equipment); }
        });
    }

    [Test]
    public void CorrectAccessVlanAssignmentsEarnCreditWithoutCarrierOrPortfast()
    {
        WithSession((session, scenario) => {
            var profile = session.NetworkProfile; var d = session.NetworkState.GetOrCreateDevice("switch", EquipmentCategory.Switch, "AN-1", "AN-1");
            foreach (var required in profile.RequiredPorts.Where(r => r.deviceRole == "AN-1"))
                d.Interfaces[required.interfaceName] = new NetworkInterfaceState { Name = required.interfaceName, AccessVlan = profile.VlanId(required.vlanName), SwitchportAccessVlanConfigured = true };
            var task = Task(session, "2.4"); Assert.IsTrue(task.IsCorrect); Assert.AreEqual(6, task.Earned);
            Assert.IsFalse(new TssNetworkWorkPackageEvaluator(session.NetworkState).EvaluateLayer2().IsComplete("WP2.Access:AN-1:Fa0/2"));
        });
    }

    [Test]
    public void RouterSubinterfaceCriticalStepRejectsAnyIncorrectMask()
    {
        WithSession((session, scenario) => {
            var p = session.NetworkProfile; var router = session.NetworkState.GetOrCreateDevice("router", EquipmentCategory.Router, p.RouterRole, p.RouterRole);
            router.Interfaces[p.RouterParentInterface] = new NetworkInterfaceState { Name = p.RouterParentInterface, AdminUp = true };
            foreach (var r in p.RouterSubinterfaceRequirements) {
                var name = p.RouterParentInterface + "." + p.VlanId(r.vlanName);
                router.Interfaces[name] = new NetworkInterfaceState { Name = name, Dot1qVlan = p.VlanId(r.vlanName), Address = p.NetworkAddress(r.networkName, r.addressSuffix), Mask = r.mask };
            }
            Assert.AreEqual(10, Task(session, "3.2").Earned);
            router.Interfaces.Values.First(i => i.Dot1qVlan > 0).Mask = "255.255.0.0";
            var task = Task(session, "3.2"); Assert.AreEqual(0, task.Earned); Assert.AreEqual("completed_incorrect", task.State);
        });
    }

    [Test]
    public void WirelessFieldsEarnPartialCreditAndFrozenReportsKeepThatGrade()
    {
        WithSession((session, scenario) => {
            var ap = session.NetworkState.AccessPoint; var p = session.NetworkProfile;
            ap.SettingsAttempted = true; ap.SubmittedSsid = p.Ssid; ap.SubmittedPassphrase = "WRONG_PSK"; ap.SubmittedChannel = p.WirelessChannel.ToString();
            ap.SubmittedAdminPassword = "WRONG_ADMIN"; ap.WpsDisabled = true;
            Assert.AreEqual(5.33, Task(session, "4.2").Earned); Assert.AreEqual(2.5, Task(session, "4.3").Earned);
            var snapshot = TssResultsSnapshot.Create(session, TssScenarioAssessmentCoordinator.Assess(session));
            var report = TssScormReport.Create(snapshot); Assert.IsTrue(report.hasScore); Assert.AreEqual(18, report.tasks.Count);
            Assert.AreEqual("completed_incorrect", report.tasks.Single(t => t.id == "B4.4.2").feedbackState);
            var oldScore = snapshot.Rubric.Score; ap.SubmittedPassphrase = p.WifiPassphrase;
            Assert.AreEqual(oldScore, TssScormReport.Create(snapshot).score);
            StringAssert.DoesNotContain("WRONG_PSK", JsonUtility.ToJson(report)); StringAssert.DoesNotContain("WRONG_ADMIN", JsonUtility.ToJson(report));
        });
    }

    [Test]
    public void ArchiveIncludesDeviceOutputsWithoutCommandHistory()
    {
        WithSession((session, scenario) => {
            var binding = session.NetworkProfile.RoleBindings.Single(b => b.role == "AN-1");
            var cli = new TssCliCommandProcessor(session, binding.deviceKey, EquipmentCategory.Switch, binding.role);
            foreach (var command in new[] { "enable", "conf t", "enable secret test-config-value", "vlan 42", "end", "write memory" })
                Assert.IsTrue(cli.Execute(command).Accepted, command);
            const string invalidCommand = "unique-command-that-is-not-part-of-the-configuration";
            Assert.IsFalse(cli.Execute(invalidCommand).Accepted);

            var snapshot = TssResultsSnapshot.Create(session, TssScenarioAssessmentCoordinator.Assess(session));
            var device = TssScormReport.Create(snapshot).devices.Single(d => d.key == binding.deviceKey);
            StringAssert.Contains("SHOW RUNNING-CONFIG", device.configuration);
            StringAssert.Contains("SHOW STARTUP-CONFIG", device.configuration);
            StringAssert.Contains("SHOW VLAN BRIEF", device.configuration);
            StringAssert.Contains("enable secret test-config-value", device.configuration);
            var json = JsonUtility.ToJson(device);
            StringAssert.DoesNotContain("enteredCommands", json);
            StringAssert.DoesNotContain(invalidCommand, json);
        });
    }

    [Test]
    public void UntouchedDefaultInterfacesAreNotAttemptsAndClearedEditsRemainAttempted()
    {
        WithSession((session, scenario) => {
            var p = session.NetworkProfile; var binding = p.RoleBindings.Single(b => b.role == "AN-1");
            var cli = new TssCliCommandProcessor(session, binding.deviceKey, EquipmentCategory.Switch, "AN-1");
            cli.Device.Interfaces["Fa0/2"] = new NetworkInterfaceState { Name = "Fa0/2", AdminUp = true };
            Assert.AreEqual("not_attempted", Task(session, "2.4").State);
            foreach (var command in new[] { "enable", "conf t", "interface Fa0/2", "switchport access vlan 1", "no switchport access vlan" }) cli.Execute(command);
            Assert.AreEqual("partially_completed_incorrect", Task(session, "2.4").State); Assert.AreEqual(0, Task(session, "2.4").Earned);
            Assert.IsTrue(cli.Device.Clone().ConfigurationEdits.Contains("interface:Fa0/2"));
        });
    }

    public void WriteSampleReportForTransportCheck()
    {
        WithSession((session, scenario) => {
            var equipment = ScriptableObject.CreateInstance<EquipmentDefinition>(); equipment.category = EquipmentCategory.Pdu; equipment.useRearRackPlacement = true;
            try {
                var required = scenario.expectedRackPlacements.Single(r => r.requiredName == "PDU1");
                ((IList<InstalledEquipmentRecord>)session.Installed).Add(new InstalledEquipmentRecord(required.rackId, equipment, required.startingU, 1, required.requiredName));
                var snapshot = TssResultsSnapshot.Create(session, TssScenarioAssessmentCoordinator.Assess(session));
                Directory.CreateDirectory("Temp");
                File.WriteAllText("Temp/ScormRubricReport.json", JsonUtility.ToJson(TssScormReport.Create(snapshot), true));
            } finally { Object.DestroyImmediate(equipment); }
        });
    }

    [Test]
    public void UnmappedNewCableBlocksGradingInsteadOfShrinkingDenominator()
    {
        WithSession((session, scenario) => {
            scenario.cableTypeRequirements = scenario.cableTypeRequirements.Concat(new[] { new ScenarioCableTypeRequirement { requirementId = "Unmapped", endpointAId = "a", endpointBId = "b" } }).ToArray();
            var result = new TssRubricEvaluator(session).Evaluate(); Assert.IsFalse(result.IsValid);
            Assert.IsTrue(result.Errors.Any(e => e.Contains("Unmapped")));
        });
    }
}
