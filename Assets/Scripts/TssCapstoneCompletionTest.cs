#if UNITY_EDITOR || TSS_CAPSTONE_COMPLETION_TEST
using System;
using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public static class TssCapstoneCompletionTest
{
    private const string ButtonName = "CapstoneCompletionTestButton";

    public static void Install(TssRuntimeUi hud, Button endButton)
    {
        if (!hud || !endButton || endButton.transform.parent.Find(ButtonName))
            return;

        var button = UnityEngine.Object.Instantiate(endButton, endButton.transform.parent);
        button.name = ButtonName;
        button.onClick = new Button.ButtonClickedEvent();
        var rect = (RectTransform)button.transform;
        rect.anchoredPosition += Vector2.right * (rect.rect.width + 12);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 260);
        var label = button.GetComponentInChildren<TMP_Text>(true);
        var legacyLabel = button.GetComponentInChildren<Text>(true);
        void SetLabel(string message)
        {
            if (label) label.text = message;
            if (legacyLabel) legacyLabel.text = message;
        }

        SetLabel("Complete CAPSTONE (Test)");
        button.onClick.AddListener(() => hud.StartCoroutine(Run(hud, button, SetLabel)));
    }

    private static IEnumerator Run(TssRuntimeUi hud, Button button, Action<string> setLabel)
    {
        button.interactable = false;
        setLabel("Preparing CAPSTONE…");
        yield return null;
        if (!button || !hud) yield break;
        var session = TssTrainingSession.Instance;
        var hudWasEnabled = hud.enabled;
        try
        {
            Require(session && session.Scenario && session.Scenario.scenarioId == "CAPSTONE"
                && session.NetworkState != null, "Start CAPSTONE first.");
            hud.enabled = false;
            var assessment = TssScenarioAssessmentCoordinator.Assess(session);
            if (!assessment.IsComplete || new TssRubricEvaluator(session).Evaluate()?.Score != 100)
                Complete(session);
            var report = Verify(session);
            setLabel("CAPSTONE ready (100/100)");
            hud.ShowHudMessage(report);
            Debug.Log("[TSS CAPSTONE Test] " + report);
        }
        catch (Exception error)
        {
            setLabel("Retry CAPSTONE setup");
            hud.ShowHudMessage(error.Message.Split('\n')[0]);
            Debug.LogWarning("[TSS CAPSTONE Test] " + error.Message);
            button.interactable = true;
        }
        finally
        {
            hud.enabled = hudWasEnabled;
            if (session) session.NotifyStateChanged();
        }
    }

    private static void Complete(TssTrainingSession session)
    {
        var setup = new TssCapstoneSetup(session);
        var report = setup.Apply();
        Require(report.StartsWith("Placed ", StringComparison.Ordinal), report);
        Require(new TssPhysicalWorkPackageEvaluator(session).Evaluate().Complete, "Physical setup is incomplete.");

        var network = session.NetworkState;
        var profile = session.NetworkProfile;
        var evaluator = new TssNetworkWorkPackageEvaluator(network);
        var scene = session.gameObject.scene;
        var portIds = UnityEngine.Object.FindObjectsByType<TssPortEndpoint>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(port => port.gameObject.scene == scene).Select(port => port.EndpointId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var management = profile.RouterSubinterfaceRequirements.Single(row => profile.VlanId(row.vlanName) == profile.ManagementVlan);

        // ponytail: set the real configuration in one batch to avoid rebuilding the scene HUD for every CLI line.
        foreach (var binding in profile.RoleBindings)
        {
            var installed = session.Installed.Single(item => item.Equipment.category == binding.category
                && session.NetworkRoleForDevice(TssTrainingSession.GetRackOwnerPrefix(item.RackId, item.StartingU, item.Equipment),
                    null, item.Equipment.category, item.Equipment) == binding.role);
            var key = TssTrainingSession.GetRackOwnerPrefix(installed.RackId, installed.StartingU, installed.Equipment);
            var device = network.GetOrCreateDevice(key, binding.category, installed.DeviceName, binding.role);
            device.Hostname = profile.ExpectedHostname(binding.role);
            device.EnablePassword = string.Empty;
            device.EnableSecret = profile.EnableSecret;
            device.ConsolePassword = profile.ConsolePassword;
            device.VtyPassword = profile.VtyPassword;
            device.Motd = profile.Motd;
            device.PasswordEncryption = true;
            device.DomainLookupDisabled = true;
            device.ConsoleLoginRequired = true;
            device.ConsoleLoggingSynchronous = true;
            device.VtyLoginRequired = true;
            device.VtyLoginLocal = true;
            device.VtyExecTimeoutMinutes = 10;
            device.VtyTransportInputSsh = true;
            device.VtyLoggingSynchronous = true;
            device.Vty5To15LoginRequired = false;
            device.Vty5To15ExecDisabled = true;
            if (!string.IsNullOrWhiteSpace(profile.LocalUsername))
                device.UserPasswords[profile.LocalUsername] = profile.LocalPassword;

            NetworkInterfaceState Port(string name)
            {
                if (!device.Interfaces.TryGetValue(name, out var port))
                    device.Interfaces[name] = port = new NetworkInterfaceState { Name = name };
                if (name.StartsWith("Fa0/", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.Substring(4), out var number))
                {
                    var id = key + ":Fa" + number.ToString("00");
                    if (portIds.Contains(id))
                        port.EndpointId = id;
                }
                return port;
            }

            void Access(string name, int vlan, bool enabled)
            {
                var port = Port(name);
                port.IsTrunk = false;
                port.SwitchportModeConfigured = true;
                port.SwitchportAccessVlanConfigured = true;
                port.AccessVlan = vlan;
                port.AdminUp = enabled;
                port.SpanningTreePortFast = enabled;
            }

            if (binding.category == EquipmentCategory.Switch)
            {
                foreach (var name in new[] { profile.ManagementVlanName, profile.ReceptionVlanName, profile.DataVlanName, profile.NativeVlanName, profile.DeadVlanName })
                {
                    var id = profile.VlanId(name);
                    device.Vlans[id] = name;
                    device.SuspendedVlans.Remove(id);
                }
                device.SuspendedVlans.Add(profile.DeadVlan);
                device.ManagementAddress = $"{profile.ManagementNetwork}.{binding.managementAddressSuffix}";
                device.ManagementMask = management.mask;
                device.DefaultGateway = profile.NetworkAddress(management.networkName, management.addressSuffix);
                device.Svis[1] = new NetworkInterfaceState { Name = "Vlan1" };
                device.Svis[profile.ManagementVlan] = new NetworkInterfaceState { Name = "Vlan" + profile.ManagementVlan,
                    Address = device.ManagementAddress, Mask = device.ManagementMask, AdminUp = true };

                foreach (var row in profile.RequiredPorts.Where(row => row.deviceRole == binding.role))
                    Access(row.interfaceName, evaluator.VlanFor(row), true);
                if (binding.role == profile.AccessPointSwitchRole)
                    Access(profile.AccessPointSwitchPort, profile.ReceptionVlan, true);

                foreach (var row in profile.TrunkRequirements.Where(row => row.deviceRole == binding.role))
                {
                    var port = Port(row.interfaceName);
                    port.AdminUp = true;
                    port.IsTrunk = true;
                    port.TrunkEncapsulationDot1q = true;
                    port.SwitchportModeConfigured = true;
                    port.NativeVlan = profile.VlanId(row.nativeVlanName);
                    port.AllowedVlans = row.allowedVlanNames.Select(profile.VlanId).ToHashSet();
                }
                foreach (var row in profile.UnusedPortRequirements.Where(row => row.deviceRole == binding.role))
                    for (var number = row.firstPort; number <= row.lastPort; number++)
                        Access(row.interfacePrefix + number, profile.VlanId(row.deadVlanName), false);
            }
            else
            {
                var parent = Port(profile.RouterParentInterface);
                parent.Address = string.Empty;
                parent.Mask = string.Empty;
                parent.AdminUp = true;
                foreach (var row in profile.RouterSubinterfaceRequirements)
                {
                    var vlan = profile.VlanId(row.vlanName);
                    var port = Port($"{profile.RouterParentInterface}.{vlan}");
                    port.Dot1qVlan = vlan;
                    port.AdminUp = true;
                    port.Address = profile.NetworkAddress(row.networkName, row.addressSuffix);
                    port.Mask = row.mask;
                }
                var wan = Port(profile.RouterWanInterface);
                wan.AdminUp = true;
                wan.Address = profile.WanCustomerAddress;
                wan.Mask = "255.255.255.252";
                network.SetProviderDemarcConnected(session.IsProviderDemarcConnected(wan.EndpointId));
                device.Routes.RemoveAll(route => route.Network == "0.0.0.0" && route.Mask == "0.0.0.0");
                device.Routes.Add(new NetworkRouteState { Network = "0.0.0.0", Mask = "0.0.0.0", NextHop = profile.WanProviderAddress });
            }
        }

        session.NotifyNetworkStateChanged();
        foreach (var device in network.Devices.Where(device => profile.RoleBindings.Any(binding => binding.role == device.ExpectedRole)))
        {
            var cli = new TssCliCommandProcessor(session, device.Key, device.Category, device.Hostname);
            cli.BeginConsoleLogin();
            device.AwaitingConsolePassword = false;
            device.Mode = TssNetworkCliMode.PrivilegedExec;
            if (device.Category == EquipmentCategory.Switch)
                Require(cli.Execute("show vlan brief").Accepted && cli.Execute("show interfaces trunk").Accepted, "Switch review failed.");
            else
                Require(cli.Execute(profile.RouteEvidenceCommand).Accepted, "Route review failed.");
            Require(cli.Execute("copy running-config startup-config").Accepted, "Startup configuration was not saved.");
            cli.Execute("disable");
        }

        var apSource = network.Endpoints.First(endpoint => endpoint.Category == EquipmentCategory.DesktopPc && endpoint.Role == "IT1");
        network.SetAccessPointUplink(session.IsAccessPointUplinkConnected());
        Require(network.TryConfigureAccessPoint(apSource.Key, profile.ApManagementAddress, profile.Ssid, profile.ApAdminPassword,
            profile.WifiPassphrase, profile.WirelessChannel.ToString(), true, out var error), error);

        var laptop = session.EndpointPlacements.Single(item => item.Equipment.category == EquipmentCategory.Laptop);
        var laptopKey = TssTrainingSession.GetEndpointOwnerPrefix(laptop.PlacementId);
        network.GetOrCreateEndpoint(laptopKey, profile.TestLaptopRole, EquipmentCategory.Laptop);
        var endpoints = new TssEndpointCommandProcessor(network);
        Require(network.TryAssociateWirelessClient(laptopKey, profile.Ssid, profile.WifiPassphrase, out error), error);
        Require(endpoints.TryApply(laptopKey, true, null, null, null, null, out error), error);
        endpoints.Execute(laptopKey, "ipconfig");
        endpoints.Execute(laptopKey, "ping provider");
        endpoints.Execute(apSource.Key, "ping provider");
        Require(network.TryLoadRedWolfPage(laptopKey, out error), error);
        session.NotifyNetworkStateChanged();
    }

    private static string Verify(TssTrainingSession session)
    {
        var assessment = TssScenarioAssessmentCoordinator.Assess(session);
        var rubric = new TssRubricEvaluator(session).Evaluate();
        var unmet = assessment.WorkPackages.SelectMany(row => row.UnmetCriteria).ToArray();
        Require(assessment.IsComplete && assessment.WorkPackages.Count == 4, string.Join("\n", unmet));
        Require(rubric != null && rubric.Passed && rubric.Score == 100,
            rubric == null ? "No grading rubric." :
            string.Join("\n", rubric.Errors.Concat(rubric.Tasks.Where(task => !task.IsCorrect)
                .SelectMany(task => task.Evidence.Where(item => !item.Correct).Select(item => task.Id + " " + item.Label)))));
        return "CAPSTONE complete (100/100). Choose End Scenario to continue.";
    }

    private static void Require(bool condition, string error)
    {
        if (!condition)
            throw new InvalidOperationException(error);
    }
}
#endif

