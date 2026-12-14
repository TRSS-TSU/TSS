using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class TssScenarioAutomationPlayModeTests
{
    [UnityTest]
    public IEnumerator CapstoneHudTabsScrollAndMoveCompletedTasks()
    {
        yield return SceneManager.LoadSceneAsync("TSS");
        var session = TssTrainingSession.Instance;
        Assert.IsNotNull(session);
        var data = JsonUtility.FromJson<TssExternalScenarioData>(
            File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Scenarios", "capstone.json")));
        Assert.IsTrue(TssExternalScenarioLoader.TryCreate(
            data,
            Resources.Load<TssScenarioCatalog>(TssScenarioCatalog.ResourcePath),
            out var scenario,
            out var errors), string.Join("\n", errors));
        session.BeginScenario(scenario, "HUD-CHECK");

        var panel = Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Single(rect => rect.name == "HudWp1SlidePanel" && rect.Find("WP2Button"));
        Assert.AreEqual(new Vector2(1090, 1500), panel.rect.size);
        panel.parent.Find("WP1Button").GetComponent<Button>().onClick.Invoke();

        for (var workPackage = 1; workPackage <= 4; workPackage++)
        {
            panel.Find($"WP{workPackage}Button").GetComponent<Button>().onClick.Invoke();
            var visible = panel.GetComponentsInChildren<ScrollRect>().Single();
            Assert.AreEqual($"WorkPackage{workPackage}", visible.transform.parent.name);
            Assert.IsTrue(visible.vertical);
            Assert.IsFalse(visible.horizontal);
            Assert.AreEqual(36f, visible.content.GetComponent<TMP_Text>().fontSize);
            if (workPackage == 2)
            {
                var tasks = visible.content.GetComponent<TMP_Text>().text;
                StringAssert.Contains("[ ] <b>Configure the required access ports</b>", tasks);
                StringAssert.Contains("[ ] <b>Configure the required switch trunks</b>", tasks);
                StringAssert.DoesNotContain("access port is incomplete.", tasks);
                StringAssert.DoesNotContain("trunk is incomplete.", tasks);
            }
        }

        panel.Find("WP1Button").GetComponent<Button>().onClick.Invoke();
        var scroll = panel.GetComponentInChildren<ScrollRect>();
        var body = scroll.content.GetComponent<TMP_Text>();
        const string heading = "<b>Place all required rack and endpoint equipment</b>";
        StringAssert.Contains(heading, body.text);
        StringAssert.DoesNotContain("[x]", body.text);
        StringAssert.Contains("[ ] <b>Install all required player cable runs", body.text);
        StringAssert.Contains("[ ] <b>Terminate all required", body.text);
        StringAssert.DoesNotContain("is not connected with the required", body.text);
        StringAssert.DoesNotContain("InterCloset uses one crossover", body.text);
        StringAssert.DoesNotContain("Infrastructure001:", body.text);
        scroll.viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 240);
        Canvas.ForceUpdateCanvases();
        Assert.Greater(scroll.content.rect.height, scroll.viewport.rect.height);
        scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0, -4) });
        Assert.Greater(scroll.content.anchoredPosition.y, 0f);

        var placement = new TssScenarioAutomation(session).PlaceAllEquipment();
        Assert.AreEqual(0, placement.failedPlacements, placement.ToString());
        StringAssert.DoesNotContain(heading, body.text);

        panel.Find("CompletedButton").GetComponent<Button>().onClick.Invoke();
        StringAssert.Contains(heading, body.text);
        StringAssert.Contains("[x]", body.text);
        StringAssert.DoesNotContain("[ ]", body.text);
        Assert.AreEqual(0f, scroll.content.anchoredPosition.y);

        panel.Find("IncompleteButton").GetComponent<Button>().onClick.Invoke();
        StringAssert.Contains("<b>Terminate all required", body.text);
        StringAssert.DoesNotContain("[x]", body.text);
    }

    [UnityTest]
    public IEnumerator CapstoneAutomationPlacesRouterConnectsAndTerminates()
    {
        SceneManager.LoadScene("TSS");
        yield return new WaitUntil(() => SceneManager.GetActiveScene().name == "TSS");
        yield return new WaitUntil(() => TssTrainingSession.Instance);

        var data = JsonUtility.FromJson<TssExternalScenarioData>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Scenarios", "capstone.json")));
        Assert.IsTrue(TssExternalScenarioLoader.TryCreate(
            data,
            Resources.Load<TssScenarioCatalog>(TssScenarioCatalog.ResourcePath),
            out var scenario,
            out var errors),
            string.Join("\n", errors));

        var session = TssTrainingSession.Instance;
        var hud = GameObject.Find("TSS Runtime UGUI (Prefab)").transform.Find("HUD/WorkPackageStatusPanel");
        Assert.IsFalse(hud.gameObject.activeSelf, "Hide counts until a scenario begins.");
        session.BeginScenario(scenario, "AUTOMATION-1");
        Assert.IsTrue(hud.gameObject.activeInHierarchy);
        Assert.IsFalse(hud.GetComponentsInChildren<Graphic>().Any(graphic => graphic.raycastTarget));
        var wp1Fill = hud.Find("WP1Status/Track/Fill").GetComponent<Image>();
        var inProgressColor = wp1Fill.color;
        var capstoneTotals = new[] { 46, 20, 8, 9 };
        AssertStatusMatchesAssessment();
        for (var workPackage = 1; workPackage <= capstoneTotals.Length; workPackage++)
            AssertCompletedCount(workPackage, 0);
        var setup = new TssCapstoneSetup(session);
        var preview = setup.Preview(out var canApply);
        Assert.IsTrue(canApply, preview);
        Assert.AreEqual(0, session.Installed.Count, "Preview must not change the session.");
        var partial = new TssScenarioAutomation(session).PlaceAllEquipment();
        Assert.AreEqual(0, partial.failedPlacements, partial.ToString());
        AssertStatusMatchesAssessment();
        Assert.That(wp1Fill.rectTransform.anchorMax.x, Is.GreaterThan(0f).And.LessThan(1f));
        preview = setup.Preview(out canApply);
        Assert.IsTrue(canApply, preview);
        var result = setup.Apply();
        Assert.IsFalse(result.StartsWith("Stopped"), result);
        AssertStatusMatchesAssessment();
        Assert.AreEqual(1f, wp1Fill.rectTransform.anchorMax.x, result);
        Assert.AreNotEqual(inProgressColor, wp1Fill.color, "A completed package uses the completed accent.");
        Assert.IsTrue(HasInstalled(session, "CN-1", EquipmentCategory.Router), result);
        Assert.AreEqual(6, session.Installed.Count);
        Assert.AreEqual(8, session.EndpointPlacements.Count);
        Assert.IsTrue(result.Contains("Placed 0") && result.Contains("connected 18"), result);
        foreach (var status in session.GetCableTypeStatuses())
            Assert.IsTrue(status.IsConnected && status.IsCorrect, $"Incorrect cable: {status.ConnectionId}");
        Assert.AreEqual(session.Scenario.permanentConnections.Count(x => x.requiresPunchDownTermination) * 2,
            session.GetTerminationModuleStates().Count);
        Assert.AreEqual(42, CountPermanent(session));
        Assert.AreEqual(60, session.PhysicalConnections.Count);
        Assert.AreNotEqual(RoleKey(session, "PDU1"), RoleKey(session, "AN-1"));
        Assert.AreNotEqual(RoleKey(session, "PDU2"), RoleKey(session, "AN-2"));
        Assert.IsTrue(session.PhysicalConnections.Any(x => !x.IsPermanent
            && (x.EndpointAId.Contains(":Fa07") || x.EndpointBId.Contains(":Fa07"))));
        Assert.IsFalse(session.PhysicalConnections.Any(x => !x.IsPermanent
            && (x.EndpointAId.StartsWith("Endpoint:LobbyTable01:") && x.EndpointBId.EndsWith(":Fa07")
                || x.EndpointBId.StartsWith("Endpoint:LobbyTable01:") && x.EndpointAId.EndsWith(":Fa07"))));
        foreach (var required in session.Scenario.expectedEffectivePaths)
        {
            var a = ResolveRequired(session, required.endpointAId);
            var b = ResolveRequired(session, required.endpointBId);
            Assert.IsTrue(session.GetEffectivePhysicalPaths().Any(x => x.EndpointAId == a && x.EndpointBId == b
                || x.EndpointAId == b && x.EndpointBId == a), required.requirementId + ": " + a + " <> " + b);
        }
        Assert.AreEqual(0, System.Linq.Enumerable.Count(session.NetworkState.Devices), "Tool must not configure router or switch CLI.");
        foreach (var role in new[] { "IT1", "IT2", "Reception1", "Reception2", "Data1", "Data2", "Data3", "AP-1" })
        {
            var key = RoleKey(session, role);
            Assert.IsTrue(session.NetworkState.TryGetEndpoint(key, out var endpoint), role);
            Assert.AreEqual(session.NetworkProfile.EndpointAddresses[role], endpoint.Address, role);
            Assert.AreEqual(session.NetworkProfile.WanProviderAddress, endpoint.Dns, role);
        }
        Assert.IsFalse(session.NetworkState.AccessPoint.Configured, "AP settings must wait for normal reachability.");
        var it1 = RoleKey(session, "IT1");
        Assert.IsFalse(new TssNetworkReachabilityEvaluator(session.NetworkState).Evaluate(it1, session.NetworkProfile.ManagementNetwork + ".1").Success);
        var rerun = setup.Apply();
        Assert.IsTrue(rerun.Contains("connected 0"), rerun);
        Assert.AreEqual(6, session.Installed.Count);
        Assert.AreEqual(8, session.EndpointPlacements.Count);
        Assert.AreEqual(60, session.PhysicalConnections.Count);
        session.NetworkState.TryGetEndpoint(it1, out var conflictingEndpoint);
        conflictingEndpoint.Dns = "1.1.1.1";
        preview = setup.Preview(out canApply);
        Assert.IsFalse(canApply);
        StringAssert.Contains("BLOCKED address conflict: IT1", preview);

        var apSwitchPort = session.ResolveScenarioEndpointId("Rack:Rack01:U35:Fa07");
        var switchState = session.NetworkState.GetOrCreateDevice(RoleKey(session, "AN-1"), EquipmentCategory.Switch, "AN-1", "AN-1");
        switchState.Interfaces["Fa0/7"] = new NetworkInterfaceState
        {
            Name = "Fa0/7", EndpointId = apSwitchPort, AdminUp = true, AccessVlan = session.NetworkProfile.ReceptionVlan
        };
        var router = session.NetworkState.GetOrCreateDevice(RoleKey(session, "CN-1"), EquipmentCategory.Router, "CN-1", "CN-1");
        session.NotifyNetworkStateChanged();
        AssertStatusMatchesAssessment();
        AssertCompletedCount(4, 2);

        AssertSaveProgress(2, switchState);
        AssertSaveProgress(3, router);

        var port = Object.FindObjectsByType<TssPortEndpoint>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .First(endpoint => endpoint.EndpointId == apSwitchPort);
        Assert.IsTrue(session.TryUsePort(port, out var message), message);
        AssertStatusMatchesAssessment();
        Assert.Less(wp1Fill.rectTransform.anchorMax.x, 1f);
        Assert.AreEqual(inProgressColor, wp1Fill.color);
        AssertCompletedCount(4, 0);

        void AssertSaveProgress(int workPackage, NetworkDeviceState device)
        {
            var cli = new TssCliCommandProcessor(session, device.Key, device.Category, device.Hostname);
            AssertCompletedCount(workPackage, 0);
            foreach (var command in new[] { "enable", "write memory" })
                Assert.IsTrue(cli.Execute(command).Accepted, command);
            AssertCompletedCount(workPackage, 1);
            foreach (var command in new[] { "configure terminal", "hostname TrackerTest" })
                Assert.IsTrue(cli.Execute(command).Accepted, command);
            AssertCompletedCount(workPackage, 0);
        }

        void AssertCompletedCount(int workPackage, int completed)
        {
            var count = hud.Find($"WP{workPackage}Status/Count").GetComponent<Text>();
            Assert.AreEqual($"{completed} / {capstoneTotals[workPackage - 1]}", count.text, count.transform.parent.name);
        }

        void AssertStatusMatchesAssessment()
        {
            foreach (var package in TssScenarioAssessmentCoordinator.Assess(session).WorkPackages)
            {
                var card = hud.Find($"WP{package.WorkPackage}Status");
                var passed = package.CompletedCriteria.Count;
                var total = capstoneTotals[package.WorkPackage - 1];
                Assert.AreEqual(total, passed + package.UnmetCriteria.Count, card.name);
                AssertCompletedCount(package.WorkPackage, passed);
                Assert.AreEqual((float)passed / total,
                    card.Find("Track/Fill").GetComponent<RectTransform>().anchorMax.x, 0.001f, card.name);
            }
        }
    }

    private static bool HasInstalled(TssTrainingSession session, string name, EquipmentCategory category)
    {
        foreach (var item in session.Installed)
            if (item.DeviceName == name && item.Equipment && item.Equipment.category == category)
                return true;
        return false;
    }

    private static int CountPermanent(TssTrainingSession session)
    {
        var count = 0;
        foreach (var connection in session.PhysicalConnections)
            if (connection.IsPermanent) count++;
        return count;
    }

    private static string RoleKey(TssTrainingSession session, string role)
    {
        foreach (var item in session.EndpointPlacements)
            if (item.DeviceName == role) return TssTrainingSession.GetEndpointOwnerPrefix(item.PlacementId);
        foreach (var item in session.Installed)
            if (item.DeviceName == role) return TssTrainingSession.GetRackOwnerPrefix(item.RackId, item.StartingU, item.Equipment);
        return string.Empty;
    }

    private static string ResolveRequired(TssTrainingSession session, string authored)
    {
        if (authored.StartsWith("Rack:")) return session.ResolveScenarioEndpointId(authored);
        var key = RoleKey(session, authored);
        if (string.IsNullOrEmpty(key)) return authored;
        return key + (authored == "IT2" ? ":GE01" : ":Eth01");
    }
}
