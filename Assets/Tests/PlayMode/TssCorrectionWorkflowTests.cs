using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class TssCorrectionWorkflowTests
{
    [UnityTest]
    public IEnumerator CapstoneCheckpointRestoresPhysicalAndNetworkStateAndReviewKeepsSceneLoaded()
    {
        TssCorrectionSession.Restart();
        yield return SceneManager.LoadSceneAsync("TSS");
        var session = TssTrainingSession.Instance;
        session.BeginScenario(CreateCapstone(), "CHECKPOINT-TEST");
        var automation = new TssScenarioAutomation(session);
        var setup = automation.RunAll();
        Assert.That(setup.failedPlacements + setup.failedConnections + setup.failedTerminations, Is.Zero, setup.ToString());
        var router = session.Installed.First(record => record.Equipment.category == EquipmentCategory.Router);
        var key = TssTrainingSession.GetRackOwnerPrefix(router.RackId, router.StartingU, router.Equipment);
        var device = session.NetworkState.GetOrCreateDevice(key, EquipmentCategory.Router, router.DeviceName);
        device.Hostname = "INCORRECT-HOST";
        device.Vlans[321] = "Example";
        device.StartupSnapshot = device.Clone();
        device.Hostname = "UNSAVED-HOST";
        session.RubricPlacementAttempts.Add("name:REMOVED-WRONG-DEVICE");
        var json = session.CaptureCheckpoint().Encode();
        var checkpoint = TssTrainingCheckpoint.Decode(json);
        var before = new TssRubricEvaluator(session).Evaluate().Score;

        yield return SceneManager.LoadSceneAsync("TSS");
        session = TssTrainingSession.Instance;
        session.BeginScenario(CreateCapstone(), checkpoint.student);
        session.RestoreCheckpoint(checkpoint);
        Assert.That(session.RunId, Is.EqualTo(checkpoint.run));
        Assert.That(session.EndpointPlacements.Select(p => p.PlacementId), Is.EqualTo(checkpoint.stations.Select(p => p.id)));
        Assert.That(session.PhysicalConnections.Count(c => !c.IsPermanent), Is.EqualTo(checkpoint.cables.Length));
        Assert.That(session.GetTerminationModuleStates().Count, Is.EqualTo(checkpoint.terminations.Length));
        Assert.That(session.RubricPlacementAttempts, Does.Contain("name:REMOVED-WRONG-DEVICE"));
        Assert.That(session.NetworkState.TryGetDevice(key, out var restored), Is.True);
        Assert.That(restored.Hostname, Is.EqualTo("UNSAVED-HOST"));
        Assert.That(restored.StartupSnapshot.Hostname, Is.EqualTo("INCORRECT-HOST"));
        Assert.That(restored.Vlans[321], Is.EqualTo("Example"));
        Assert.That(new TssRubricEvaluator(session).Evaluate().Score, Is.EqualTo(before));

        TssRuntimeUi.Instance.ShowEndScenarioMenu();
        GameObject.Find("EndScenarioPanel").transform.Find("ConfirmButton").GetComponent<Button>().onClick.Invoke();
        yield return new WaitUntil(() => SceneManager.GetSceneByName("Results").isLoaded);
        Assert.That(SceneManager.GetSceneByName("TSS").isLoaded, Is.True);
        Assert.That(TssTrainingSession.Instance, Is.SameAs(session));
        Assert.That(TssRuntimeUi.Instance.IsGameplayInputBlocked, Is.True);
        GameObject.Find("MainMenuButton").GetComponent<Button>().onClick.Invoke();
        yield return new WaitUntil(() => !SceneManager.GetSceneByName("Results").isLoaded);
        Assert.That(TssRuntimeUi.Instance.IsGameplayInputBlocked, Is.False);
        Assert.That(TssTrainingSession.Instance, Is.SameAs(session));
    }

    private static TssScenarioDefinition CreateCapstone()
    {
        var data = JsonUtility.FromJson<TssExternalScenarioData>(
            File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Scenarios", "capstone.json")));
        Assert.That(TssExternalScenarioLoader.TryCreate(data, Resources.Load<TssScenarioCatalog>(TssScenarioCatalog.ResourcePath),
            out var scenario, out var errors), Is.True, string.Join("\n", errors));
        return scenario;
    }
}
