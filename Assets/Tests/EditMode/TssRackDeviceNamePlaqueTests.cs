using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;

public sealed class TssRackDeviceNamePlaqueTests
{
    [Test]
    public void FixedPatchPanelPlaqueFollowsScenarioNameChanges()
    {
        var previousSession = TssTrainingSession.Instance;
        var sessionObject = new GameObject("Session");
        var rackObject = new GameObject("Rack");
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        try
        {
            var session = sessionObject.AddComponent<TssTrainingSession>();
            typeof(TssTrainingSession).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                ?.SetValue(null, session);
            rackObject.AddComponent<RackMountController>();
            var panel = new GameObject("PatchPanel");
            panel.transform.SetParent(rackObject.transform);
            var port = new GameObject("Port").AddComponent<TssPortEndpoint>();
            port.transform.SetParent(panel.transform);
            port.Configure("PatchPanel:Rack01:Port01", null);
            var plaqueObject = new GameObject("Device Name Plaque");
            plaqueObject.transform.SetParent(panel.transform);
            var text = new GameObject("Device Name Text").AddComponent<TextMeshPro>();
            text.transform.SetParent(plaqueObject.transform);
            var plaque = plaqueObject.AddComponent<TssRackDeviceNamePlaque>();

            scenario.namingRows = new[] { new ScenarioNamingEntry
                { rackId = "Rack01", device = "24-port Patch Panel", assignedName = "Patch1" } };
            session.BeginScenario(scenario);
            plaque.Configure(null, null);
            Assert.AreEqual("Patch1", text.text);

            scenario.namingRows[0].assignedName = "Patch1-Renamed";
            session.NotifyStateChanged();
            Assert.AreEqual("Patch1-Renamed", text.text);
        }
        finally
        {
            Object.DestroyImmediate(rackObject);
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
            typeof(TssTrainingSession).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                ?.SetValue(null, previousSession);
        }
    }
}
