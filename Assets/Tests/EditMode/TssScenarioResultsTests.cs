using NUnit.Framework;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TssScenarioResultsTests
{
    private static string AssessedReview(NetworkDeviceState device, TssWorkPackageResult result)
    {
        result.ConfigurationErrors.TryGetValue(device.Key, out var errors);
        return TssCliCommandProcessor.BuildResultsShowReview(device, result.UnmetConditions, errors);
    }

    [TestCase(EquipmentCategory.Switch)]
    [TestCase(EquipmentCategory.Router)]
    public void ResultsShowPasswordsWhileTerminalConfigRemainsMasked(EquipmentCategory category)
    {
        var device = new NetworkDeviceState("device", category, "Training", null) {
            PasswordEncryption = true, EnablePassword = "enable-value", EnableSecret = "secret-value",
            ConsolePassword = "console-value", VtyPassword = "vty-value"
        };
        device.UserPasswords["admin"] = "user<value>";
        device.StartupSnapshot = device.Clone(false);
        foreach (var command in new[] { "show running-config", "show startup-config" })
        {
            var output = TssCliCommandProcessor.BuildResultsShowOutput(device, command);
            foreach (var value in new[] { "enable-value", "secret-value", "console-value", "vty-value", "user<value>" })
                StringAssert.Contains(value, output);
            StringAssert.DoesNotContain("<encrypted>", output);
            StringAssert.DoesNotContain("<configured>", output);
        }
        StringAssert.Contains("user&lt;value&gt;", TssCliCommandProcessor.BuildResultsShowReview(device));
        var terminalOutput = TssCliCommandProcessor.BuildRunningConfig(device);
        StringAssert.Contains("<encrypted>", terminalOutput);
        StringAssert.Contains("<configured>", terminalOutput);
        StringAssert.DoesNotContain("console-value", terminalOutput);
        StringAssert.DoesNotContain("secret-value", terminalOutput);
    }

    [Test]
    public void ResultsSnapshotPreservesDevicePropertyErrors()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig {
            enableLayer23Simulation = true,
            roleBindings = new[] { new NetworkRoleBinding { role = "AN-1", deviceKey = "switch", displayName = "AssignedSwitch", category = EquipmentCategory.Switch } }
        };
        var sessionObject = new GameObject("ResultsPropertyRegression");
        try
        {
            var session = sessionObject.AddComponent<TssTrainingSession>();
            session.BeginScenario(scenario, "RESULTS-TEST");
            var device = session.NetworkState.GetOrCreateDevice("switch", EquipmentCategory.Switch, "AssignedSwitch", "AN-1");
            ConfigureSwitch(device, session.NetworkState.Profile);
            device.ConsolePassword = "wrong";
            var snapshot = TssResultsSnapshot.Create(session, TssScenarioAssessmentCoordinator.Assess(session));
            var tab = snapshot.DeviceConfigurations.Single(d => d.StableKey == "switch");
            Assert.Contains("line con 0|password", tab.ConfigurationErrors.ToList());
            Assert.IsTrue(tab.PossibleIncorrectConfiguration.Any(c => c.Contains("console password")));
            var review = TssCliCommandProcessor.BuildResultsShowReview(tab.Configuration, tab.PossibleIncorrectConfiguration, tab.ConfigurationErrors);
            StringAssert.Contains("<color=#FFFFFF>hostname AssignedSwitch</color>", review);
            StringAssert.Contains("<color=#FF4D4D> password wrong</color>", review);
            device.ConsolePassword = "subsequent edit";
            Assert.AreEqual("wrong", tab.Configuration.ConsolePassword, "The results snapshot must remain frozen.");
        }
        finally
        {
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void ResultsHighlightOnlyTheFailedHardeningProperty()
    {
        var profile = TssNetworkRunProfile.Create(42, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var device = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1", "AN-1");
        ConfigureSwitch(device, profile);
        device.ConsolePassword = "wrong";
        var review = AssessedReview(device, new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2());
        StringAssert.Contains("<color=#FFFFFF>hostname AN-1</color>", review);
        StringAssert.Contains("<color=#FFFFFF>enable secret TrainingEnable</color>", review);
        StringAssert.Contains("<color=#FF4D4D> password wrong</color>", review);
        StringAssert.Contains("<color=#FFFFFF> login local</color>", review);
    }

    [Test]
    public void ResultsUseScenarioUnusedRangeAndPreserveCorrectPorts()
    {
        var config = new NetworkScenarioConfig {
            unusedPortRequirements = new[] { new NetworkUnusedPortRequirement { deviceRole = "AN-1", firstPort = 8, lastPort = 9, deadVlanName = "Dead_Vlan" } }
        };
        var profile = TssNetworkRunProfile.Create(42, config);
        var state = new TssNetworkSessionState(profile);
        var device = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1", "AN-1");
        device.Interfaces["Fa0/7"] = AccessPort("Fa0/7", profile.ReceptionVlan);
        device.Interfaces["Fa0/8"] = AccessPort("Fa0/8", 1);
        device.Interfaces["Fa0/9"] = new NetworkInterfaceState { Name = "Fa0/9", AdminUp = false, AccessVlan = profile.DeadVlan };
        var review = AssessedReview(device, new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2());
        StringAssert.DoesNotContain("<color=#FF4D4D>Fa0/7", review);
        StringAssert.DoesNotContain("<color=#FF4D4D>Fa0/9", review);
        StringAssert.Contains("<color=#FF4D4D>Fa0/8", review);
    }

    [Test]
    public void ResultsHighlightAccessVlanAndGatewayWithoutBlamingCorrectVlan()
    {
        var config = new NetworkScenarioConfig {
            requiredPorts = new[] { new NetworkRequiredPort { deviceRole = "AN-1", interfaceName = "Fa0/1", vlanName = "Management" } }
        };
        var profile = TssNetworkRunProfile.Create(42, config);
        var state = new TssNetworkSessionState(profile);
        var device = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1", "AN-1");
        device.Interfaces["Fa0/1"] = AccessPort("Fa0/1", 1);
        device.Interfaces["Fa0/1"].SwitchportModeConfigured = true;
        device.Interfaces["Fa0/1"].SwitchportAccessVlanConfigured = true;
        device.DefaultGateway = "1.2.3.4";
        device.Vlans[profile.ManagementVlan] = profile.ManagementVlanName;
        var review = AssessedReview(device, new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2());
        StringAssert.Contains("<color=#FF4D4D> switchport access vlan 1</color>", review);
        StringAssert.Contains("<color=#FFFFFF> switchport mode access</color>", review);
        StringAssert.Contains("<color=#FF4D4D>ip default-gateway 1.2.3.4</color>", review);
        StringAssert.Contains("<color=#FFFFFF>vlan " + profile.ManagementVlan + "</color>", review);
        StringAssert.Contains("<color=#FFFFFF> name Management</color>", review);
    }

    [Test]
    public void ResultsHighlightWrongDefaultRouteAndExposeMissingRequirements()
    {
        var profile = TssNetworkRunProfile.Create(42, new NetworkScenarioConfig { routerRole = "CN-1", routerParentInterface = "Fa0/0", routerWanInterface = "Fa0/1" });
        var state = new TssNetworkSessionState(profile);
        var router = state.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1", "CN-1");
        router.Routes.Add(new NetworkRouteState { Network = "0.0.0.0", Mask = "0.0.0.0", NextHop = "1.2.3.4" });
        var review = AssessedReview(router, new TssNetworkWorkPackageEvaluator(state).EvaluateLayer3());
        StringAssert.Contains("<color=#FF4D4D>ip route 0.0.0.0 0.0.0.0 1.2.3.4</color>", review);
        StringAssert.Contains("UNMET REQUIREMENTS", review);
        StringAssert.Contains("Provider routing is incomplete.", review);
        StringAssert.Contains("SHOW STARTUP-CONFIG", review);
    }

    [Test]
    public void RequiredSaveTracksMissingStaleAndCurrentConfiguration()
    {
        var profile = TssNetworkRunProfile.Create(42, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var device = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1", "AN-1");
        var evaluator = new TssNetworkWorkPackageEvaluator(state);
        Assert.IsFalse(evaluator.EvaluateLayer2().IsComplete("WP2.AN-1.Save"));
        device.StartupSnapshot = device.Clone(false);
        Assert.IsTrue(evaluator.EvaluateLayer2().IsComplete("WP2.AN-1.Save"));
        device.Hostname = "changed";
        Assert.IsFalse(evaluator.EvaluateLayer2().IsComplete("WP2.AN-1.Save"));
        device.StartupSnapshot = device.Clone(false);
        Assert.IsTrue(evaluator.EvaluateLayer2().IsComplete("WP2.AN-1.Save"));
        Assert.IsNull(device.StartupSnapshot.StartupSnapshot);
        device.PasswordEncryption = true;
        device.ConsolePassword = "first";
        device.EnableSecret = "first";
        device.StartupSnapshot = device.Clone(false);
        device.ConsolePassword = "second";
        Assert.IsFalse(evaluator.EvaluateLayer2().IsComplete("WP2.AN-1.Save"), "Encrypted password edits must require a save.");
        device.ConsolePassword = "first";
        device.EnableSecret = "second";
        Assert.IsFalse(evaluator.EvaluateLayer2().IsComplete("WP2.AN-1.Save"), "Enable secret edits must require a save.");
        var savedReview = TssCliCommandProcessor.BuildResultsShowReview(device);
        StringAssert.Contains("differs from running configuration", savedReview);
        StringAssert.Contains("enable secret second", savedReview);
        device.Interfaces["Fa0/1"] = new NetworkInterfaceState { Name = "Fa0/1", AdminUp = true };
        device.StartupSnapshot = device.Clone(false);
        device.Interfaces["Fa0/1"].CarrierUp = true;
        Assert.IsTrue(evaluator.EvaluateLayer2().IsComplete("WP2.AN-1.Save"), "Link changes must not invalidate a saved configuration.");
    }

    [Test]
    public void RouterSubinterfacesMustBelongToAssignedParent()
    {
        var config = new NetworkScenarioConfig {
            routerRole = "CN-1", routerParentInterface = "Fa0/0", routerWanInterface = "Fa0/1",
            routerSubinterfaceRequirements = new[] { new NetworkRouterSubinterfaceRequirement { vlanName = "Management", networkName = "Management" } }
        };
        var profile = TssNetworkRunProfile.Create(42, config);
        var state = new TssNetworkSessionState(profile);
        var router = state.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1", "CN-1");
        router.Interfaces["Fa0/0"] = new NetworkInterfaceState { Name = "Fa0/0", AdminUp = true, CarrierUp = true, Address = "1.2.3.4" };
        router.Interfaces["Fa0/1"] = new NetworkInterfaceState { Name = "Fa0/1", AdminUp = true, CarrierUp = true };
        var sub = new NetworkInterfaceState { Name = "Fa0/1.10", Dot1qVlan = profile.ManagementVlan, Address = profile.ManagementNetwork + ".1", Mask = "255.255.255.0" };
        router.Interfaces[sub.Name] = sub;
        var evaluator = new TssNetworkWorkPackageEvaluator(state);
        Assert.IsFalse(evaluator.EvaluateLayer3().IsComplete("WP3.ParentInterface"));
        Assert.IsFalse(evaluator.EvaluateLayer3().IsComplete("WP3.Subinterfaces"));
        router.Interfaces["Fa0/0"].Address = null;
        router.Interfaces.Remove(sub.Name);
        sub.Name = "Fa0/0.10";
        router.Interfaces[sub.Name] = sub;
        Assert.IsTrue(evaluator.EvaluateLayer3().IsComplete("WP3.ParentInterface"));
        Assert.IsTrue(evaluator.EvaluateLayer3().IsComplete("WP3.Subinterfaces"));
    }

    [Test]
    public void SwitchResultsReviewUsesUnconfiguredDefaultsAndNumericPorts()
    {
        var profile = TssNetworkRunProfile.Create(42, null);
        var device = new NetworkDeviceState("AN1", EquipmentCategory.Switch, "AN-1", profile) { ExpectedRole = "AN-1" };
        foreach (var port in new[] { 10, 2, 7, 8, 9 })
            device.Interfaces["Fa0/" + port] = new NetworkInterfaceState { Name = "Fa0/" + port, AdminUp = true };

        Assert.IsEmpty(device.ManagementAddress);
        var vlanOutput = TssCliCommandProcessor.BuildResultsShowOutput(device, "show vlan brief");
        StringAssert.Contains("VLAN | Name", vlanOutput);
        StringAssert.Contains("-----+----------------------------------+-----------+", vlanOutput);
        Assert.Less(vlanOutput.IndexOf("Fa0/2", System.StringComparison.Ordinal), vlanOutput.IndexOf("Fa0/10", System.StringComparison.Ordinal));

        var review = TssCliCommandProcessor.BuildResultsShowReview(device, new[]
        {
            "AN-1 VLAN 1 management interface is incomplete.",
            "AN-1 unused ports must use the dead VLAN and be shut down."
        }, new[] { "Fa0/7|@status" });
        StringAssert.DoesNotContain("SHOW INTERFACES =====", review);
        StringAssert.DoesNotContain("SHOW MAC ADDRESS-TABLE =====", review);
        StringAssert.DoesNotContain("<color=#FF4D4D>!</color>", review);
        StringAssert.Contains("<color=#FF4D4D>Fa0/7", review);
    }

    [Test]
    public void ResultsReviewDoesNotMarkCorrectTrunkOrMissingVlan1AddressRed()
    {
        var profile = TssNetworkRunProfile.Create(42, null);
        var device = new NetworkDeviceState("AN1", EquipmentCategory.Switch, "AN-1", profile) { ExpectedRole = "AN-1" };
        device.Interfaces["Fa0/6"] = new NetworkInterfaceState
        {
            Name = "Fa0/6", AdminUp = true, IsTrunk = true, SwitchportModeConfigured = true
        };
        var review = TssCliCommandProcessor.BuildResultsShowReview(device, new[]
        {
            "AN-1 Fa0/1 trunk is incomplete.",
            "AN-1 management interface needs: shut down VLAN 1."
        });

        StringAssert.Contains("<color=#FFFFFF> switchport mode trunk</color>", review);
        StringAssert.Contains("<color=#FFFFFF> no ip address</color>", review);
        StringAssert.DoesNotContain("<color=#FF4D4D>Fa0/6", review);
    }

    [Test]
    public void VlanPortWrapContinuesUnderPortsColumn()
    {
        var wrapped = TssCliCommandProcessor.FormatVlanPorts(new[] { "Fa0/1", "Fa0/2", "Fa0/3", "Fa0/4", "Fa0/5", "Fa0/6", "Fa0/7" });

        StringAssert.Contains("\n" + new string('\u00A0', 62), wrapped);
    }

    [Test]
    public void Layer2EvaluationUsesCurrentState()
    {
        var state = new TssNetworkSessionState(TssNetworkRunProfile.Create(42, new NetworkScenarioConfig()));

        var result = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2();

        Assert.IsFalse(result.Complete);
        Assert.IsNotEmpty(result.UnmetCategories);
    }

    [Test]
    public void Layer3EvaluatesDefaultRouteWithoutDiagnosticCommandEvidence()
    {
        var profile = TssNetworkRunProfile.Create(42, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var router = state.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1");
        router.Evidence.Add("show ip route");
        router.Routes.Add(new NetworkRouteState
        {
            Network = "0.0.0.0",
            Mask = "0.0.0.0",
            NextHop = profile.WanProviderAddress
        });

        var result = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer3();

        Assert.IsFalse(result.Conditions.Any(condition => condition.Id == "WP3.RouteEvidence"));
        Assert.IsTrue(result.IsComplete("WP3.DefaultRoute"));
    }

    [Test]
    public void AccessPointBrowserEvaluatesAddressWirelessPasswordAndWpsSeparately()
    {
        var config = new NetworkScenarioConfig
        {
            ssid = "GuestTest",
            wifiPassphrase = "GuestPass!",
            wirelessChannel = 11,
            apAdminPassword = "NewAdmin123",
            requireAccessPointUplink = false,
            requireAccessPointSwitchPort = false,
            requireAccessPointManagementAddress = true,
            requireAccessPointAdminPasswordChange = true,
            requireAccessPointWpsDisabled = true,
            requireLaptopAssociation = false,
            requireDhcpLease = false,
            requireRedWolfEvidence = false
        };
        var profile = TssNetworkRunProfile.Create(42, config);
        var state = new TssNetworkSessionState(profile);
        state.AccessPoint.UplinkConnected = true;
        var manager = state.GetOrCreateEndpoint("manager", "Manager", EquipmentCategory.DesktopPc);
        manager.Address = profile.ApManagementAddress;
        manager.Mask = "255.255.255.0";

        var saved = state.TryConfigureAccessPoint("manager", profile.ApManagementAddress, profile.Ssid, "admin",
            profile.WifiPassphrase, profile.WirelessChannel.ToString(), false, out _);
        Assert.IsFalse(saved);
        var incomplete = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer4();
        Assert.IsTrue(incomplete.IsComplete("WP4.APManagementAddress"));
        Assert.IsTrue(incomplete.IsComplete("WP4.APConfig"));
        Assert.IsFalse(incomplete.IsComplete("WP4.APAdminPassword"));
        Assert.IsFalse(incomplete.IsComplete("WP4.APWpsDisabled"));

        saved = state.TryConfigureAccessPoint("manager", profile.ApManagementAddress, profile.Ssid, profile.ApAdminPassword,
            profile.WifiPassphrase, profile.WirelessChannel.ToString(), true, out _);
        Assert.IsTrue(saved);
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer4().Complete);
    }

    [Test]
    public void Layer3HardeningRequiresCn1Hostname()
    {
        var config = new NetworkScenarioConfig
        {
            enableSecret = "EnableSecret",
            consolePassword = "ConsolePassword",
            vtyPassword = "VtyPassword",
            motd = "Authorized users only"
        };
        var profile = TssNetworkRunProfile.Create(42, config);
        var state = new TssNetworkSessionState(profile);
        var router = state.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1");
        router.ExpectedRole = "CN-1";
        router.Hostname = "WRONG-NAME";
        router.PasswordEncryption = true;
        router.DomainLookupDisabled = true;
        router.ConsoleLoginRequired = true;
        router.VtyLoginRequired = true;
        router.Vty5To15LoginRequired = false;
        router.VtyLoginLocal = true;
        router.VtyExecTimeoutMinutes = 10;
        router.VtyTransportInputSsh = true;
        router.VtyLoggingSynchronous = true;
        router.EnableSecret = profile.EnableSecret;
        router.ConsolePassword = profile.ConsolePassword;
        router.VtyPassword = profile.VtyPassword;
        router.Motd = profile.Motd;

        var evaluator = new TssNetworkWorkPackageEvaluator(state);
        Assert.IsFalse(evaluator.EvaluateLayer3().IsComplete("WP3.Hardening"));

        router.Hostname = "CN-1";
        Assert.IsTrue(evaluator.EvaluateLayer3().IsComplete("WP3.Hardening"));
    }

    [Test]
    public void ResultsAssessmentUsesLiveEvaluationForWp2()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig
        {
            enableLayer23Simulation = true,
            requiredPorts = new[]
            {
                new NetworkRequiredPort { deviceRole = "AN-1", interfaceName = "Fa0/2", endpointId = "IT1" },
                new NetworkRequiredPort { deviceRole = "AN-2", interfaceName = "Fa0/2", endpointId = "Data1" }
            }
        };
        var sessionObject = new GameObject("LiveAssessmentSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        session.BeginScenario(scenario, "STUDENT-1");

        try
        {
            ConfigureCompleteLayer2State(session.NetworkState);
            var evaluator = new TssNetworkWorkPackageEvaluator(session.NetworkState);
            foreach (var device in session.NetworkState.Devices)
            {
                device.ManagementAddress = session.NetworkState.Profile.ManagementNetwork + ".2";
                device.ManagementMask = "255.255.255.0";
                device.Svis[1] = new NetworkInterfaceState
                {
                    Name = "Vlan1",
                    AdminUp = true,
                    Address = device.ManagementAddress,
                    Mask = device.ManagementMask
                };
                device.StartupSnapshot = device.Clone();
            }
            var saved = evaluator.EvaluateLayer2();
            Assert.IsTrue(saved.Complete, string.Join("\n", saved.UnmetConditions));

            session.NetworkState.Devices.First().Hostname = "BROKEN";
            var assessment = TssScenarioAssessmentCoordinator.Assess(session);

            Assert.IsFalse(assessment.WorkPackages[1].IsComplete);
            Assert.IsTrue(assessment.WorkPackages[1].UnmetCriteria.Count > 0);
        }
        finally
        {
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void ResultsAssessmentUsesLiveEvaluationForAllNetworkWorkPackages()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        var sessionObject = new GameObject("AllLiveAssessmentSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        session.BeginScenario(scenario, "STUDENT-1");

        try
        {
            var assessment = TssScenarioAssessmentCoordinator.Assess(session);

            Assert.IsFalse(assessment.WorkPackages[1].IsComplete);
            Assert.IsFalse(assessment.WorkPackages[2].IsComplete);
            Assert.IsFalse(assessment.WorkPackages[3].IsComplete);
        }
        finally
        {
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void MissingNetworkStateMakesAssessmentIncomplete()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        var sessionObject = new GameObject("ResultsSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        session.BeginScenario(scenario, "STUDENT-1");

        try
        {
            var assessment = TssScenarioAssessmentCoordinator.Assess(session);

            Assert.IsFalse(assessment.IsComplete);
            Assert.IsFalse(assessment.WorkPackages[1].IsComplete);
            Assert.IsFalse(assessment.WorkPackages[2].IsComplete);
            Assert.IsFalse(assessment.WorkPackages[3].IsComplete);
            StringAssert.Contains("network state", assessment.WorkPackages[1].UnmetCriteria[0]);
        }
        finally
        {
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void PhysicalFailuresStayInWp1WithoutNetworkState()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.cableTypeRequirements = new[]
        {
            new ScenarioCableTypeRequirement { requirementId = "RequiredCable", endpointAId = "A", endpointBId = "B", requiredCableType = TssCableType.Crossover },
            new ScenarioCableTypeRequirement { requirementId = "RequiredEndpointWallport", endpointAId = "Endpoint", endpointBId = "WallPort:Required:Port01" }
        };
        scenario.expectedEndpointPlacements = new[]
        {
            new ExpectedEndpointPlacement { requiredName = "Endpoint" }
        };
        scenario.permanentConnections = new[]
        {
            new ScenarioPermanentCableConnection { connectionId = "Infrastructure", patchPanelEndpointId = "Patch", wallportEndpointId = "WallPort:Required:Port01", requiresPunchDownTermination = true }
        };
        scenario.expectedEffectivePaths = new[]
        {
            new ScenarioEffectivePathRequirement { requirementId = "RequiredPath", endpointAId = "A", endpointBId = "B" }
        };
        var sessionObject = new GameObject("PhysicalResultsSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        session.BeginScenario(scenario, "STUDENT-1");

        try
        {
            var physical = new TssPhysicalWorkPackageEvaluator(session).Evaluate();
            var assessment = TssScenarioAssessmentCoordinator.Assess(session);

            Assert.IsNull(session.NetworkState);
            Assert.IsTrue(physical.UnmetCategories.Exists(x => x.Id == "WP1.CableRuns.RequiredCable"));
            Assert.IsTrue(physical.UnmetCategories.Exists(x => x.Id == "WP1.Terminations.Infrastructure.PatchPanel"));
            Assert.IsTrue(physical.UnmetCategories.Exists(x => x.Id == "WP1.Terminations.Infrastructure.Wallport"));
            Assert.IsFalse(physical.Conditions.Exists(x => x.Id.StartsWith("WP1.EffectivePaths.")));
            Assert.IsFalse(assessment.WorkPackages[0].IsComplete);
            Assert.IsFalse(assessment.WorkPackages[1].UnmetCriteria.Any(x => x.Contains("cable", System.StringComparison.OrdinalIgnoreCase)));
        }
        finally
        {
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void Layer2DoesNotProducePhysicalCriteria()
    {
        var state = new TssNetworkSessionState(TssNetworkRunProfile.Create(9, new NetworkScenarioConfig()));
        var result = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2();

        Assert.IsFalse(result.Conditions.Exists(x => x.Id.StartsWith("WP2.CableTypes.") || x.Id == "WP2.Terminations"));
    }

    [Test]
    public void Layer2ConfigurationDoesNotRequireCarrierUp()
    {
        var config = new NetworkScenarioConfig
        {
            requiredPorts = new[] { new NetworkRequiredPort { deviceRole = "AN-1", interfaceName = "Fa0/2", endpointId = "IT1" } }
        };
        var profile = TssNetworkRunProfile.Create(10, config);
        var state = new TssNetworkSessionState(profile);
        var an1 = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
        var an2 = state.GetOrCreateDevice("AN2", EquipmentCategory.Switch, "AN-2");
        an1.Interfaces["Fa0/2"] = new NetworkInterfaceState { Name = "Fa0/2", AdminUp = true, CarrierUp = false, AccessVlan = profile.ManagementVlan };
        an1.Interfaces["Fa0/1"] = Trunk("Fa0/1", profile);
        an1.Interfaces["Fa0/6"] = Trunk("Fa0/6", profile);
        an2.Interfaces["Fa0/1"] = Trunk("Fa0/1", profile);

        var result = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2();

        Assert.IsFalse(result.UnmetCategories.Exists(x => x.Id == "WP2.Access:AN-1:Fa0/2"));
        Assert.IsFalse(result.UnmetCategories.Exists(x => x.Id.StartsWith("WP2.Trunk:", System.StringComparison.Ordinal)));
    }

    [Test]
    public void Layer2RequiresLineLoginAndExactVlanDatabase()
    {
        var state = CompleteLayer2State(out var an1, out _);
        an1.Hostname = "WRONG-NAME";
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Hardening"));

        an1.Hostname = "AN-1";
        an1.EnablePassword = "legacy-password";
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Hardening"));

        an1.EnablePassword = string.Empty;
        an1.ConsoleLoginRequired = false;
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Hardening"));

        an1.ConsoleLoginRequired = true;
        an1.VtyLoginRequired = false;
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Hardening"));

        an1.VtyLoginRequired = true;
        an1.Vlans[999] = "Unexpected";
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Vlans"));

        an1.Vlans.Remove(999);
        an1.Vlans[state.Profile.ManagementVlan] += " (suspended)";
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Vlans"));
    }

    [Test]
    public void HardeningIgnoresUnlistedVtyDetails()
    {
        var state = CompleteLayer2State(out var an1, out _);

        an1.Vty5To15LoginRequired = true;
        an1.Vty5To15ExecDisabled = false;
        an1.VtyExecTimeoutMinutes = 0;
        an1.VtyTransportInputSsh = false;
        an1.VtyLoggingSynchronous = false;
        Assert.IsFalse(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Hardening"));
    }

    [Test]
    public void HardeningReportsScenarioRequirementsAndHonorsOptionalLineFlags()
    {
        var config = new NetworkScenarioConfig
        {
            enableSecret = "secret", motd = "banner", localUsername = "admin", localPassword = "password",
            requireConsoleLogin = false, requireVtyLogin = false,
            requirePasswordEncryption = false, requireDomainLookupDisabled = false
        };
        var state = new TssNetworkSessionState(TssNetworkRunProfile.Create(42, config));
        var router = state.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1");
        router.Hostname = "CN-1";
        router.EnableSecret = "secret";
        router.Motd = "banner";
        router.UserPasswords["admin"] = "wrong";
        var evaluator = new TssNetworkWorkPackageEvaluator(state);

        var unmet = evaluator.EvaluateLayer3().UnmetCategories.Find(x => x.Id == "WP3.Hardening");
        StringAssert.Contains("CN-1 hardening needs: local user admin", unmet.Label);
        Assert.IsFalse(unmet.Label.Contains("console") || unmet.Label.Contains("VTY") || unmet.Label.Contains("password encryption"));

        router.UserPasswords["admin"] = "password";
        Assert.IsTrue(evaluator.EvaluateLayer3().IsComplete("WP3.Hardening"));

        config.requireConsoleLogin = true;
        config.requireVtyLogin = true;
        var requiredState = new TssNetworkSessionState(TssNetworkRunProfile.Create(42, config));
        var requiredRouter = requiredState.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1");
        requiredRouter.Hostname = "CN-1";
        requiredRouter.EnableSecret = "secret";
        requiredRouter.Motd = "banner";
        requiredRouter.UserPasswords["admin"] = "password";
        var requiredUnmet = new TssNetworkWorkPackageEvaluator(requiredState).EvaluateLayer3().UnmetCategories.Find(x => x.Id == "WP3.Hardening");
        StringAssert.Contains("console login", requiredUnmet.Label);
        StringAssert.Contains("console password", requiredUnmet.Label);
        StringAssert.Contains("VTY local login", requiredUnmet.Label);
        StringAssert.Contains("VTY password", requiredUnmet.Label);
    }

    [Test]
    public void Layer2RequiresExactTrunkListsAndUnusedPortShutdown()
    {
        var state = CompleteLayer2State(out var an1, out _);
        var trunk = an1.Interfaces["Fa0/1"];
        trunk.AllowedVlans.Add(state.Profile.NativeVlan);
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.Trunk:AN-1:Fa0/1"));

        trunk.AllowedVlans.Remove(state.Profile.NativeVlan);
        trunk.AllowedVlans.Add(state.Profile.DeadVlan);
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.Trunk:AN-1:Fa0/1"));

        trunk.AllowedVlans.Remove(state.Profile.DeadVlan);
        an1.Interfaces["Fa0/7"].AdminUp = true;
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories.Exists(x => x.Id == "WP2.UnusedPorts:AN-1"));
    }

    [Test]
    public void Layer2UsesGranularCriteriaWithoutCarrierOrPhysicalCable()
    {
        var state = CompleteLayer2State(out _, out _);
        var evaluator = new TssNetworkWorkPackageEvaluator(state);
        var result = evaluator.EvaluateLayer2();

        Assert.IsTrue(result.Complete, string.Join("\n", result.UnmetConditions));
        Assert.IsTrue(result.Conditions.Any(x => x.Id == "WP2.Access:AN-1:Fa0/2"));
        Assert.IsTrue(result.Conditions.Any(x => x.Id == "WP2.Access:AN-2:Fa0/2"));
        Assert.IsTrue(result.Conditions.Any(x => x.Id == "WP2.Trunk:AN-1:Fa0/1"));
        Assert.IsTrue(result.Conditions.Any(x => x.Id == "WP2.Trunk:AN-1:Fa0/6"));
        Assert.IsTrue(result.Conditions.Any(x => x.Id == "WP2.Trunk:AN-2:Fa0/1"));
        Assert.IsTrue(result.Conditions.Any(x => x.Id == "WP2.UnusedPorts:AN-1"));
        Assert.IsTrue(result.Conditions.Any(x => x.Id == "WP2.UnusedPorts:AN-2"));
        Assert.IsFalse(result.Conditions.Any(x => x.Id.StartsWith("WP2.CableTypes.") || x.Id == "WP2.Terminations"));

        state.Devices.SelectMany(device => device.Interfaces.Values).ToList().ForEach(port => port.CarrierUp = true);
        Assert.IsTrue(evaluator.EvaluateLayer2().Complete, "Live carrier changes must not invalidate Layer 2 configuration.");
    }

    [Test]
    public void Layer2AcceptsMultilineCommandPrefixedBanner()
    {
        var state = CompleteLayer2State(out var an1, out var an2);
        an1.Motd = "\nbanner motd #" + state.Profile.Motd;
        an2.Motd = "\nbanner motd #" + state.Profile.Motd + "#";

        var result = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2();

        Assert.IsTrue(result.IsComplete("WP2.AN-1.Hardening"));
        Assert.IsTrue(result.IsComplete("WP2.AN-2.Hardening"));
        an1.Motd = string.Empty;
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories
            .Exists(x => x.Id == "WP2.AN-1.Hardening" && x.Label.Contains("login banner")));
    }

    [Test]
    public void UnusedPortRangeAllowsActiveApPortImmediatelyBeforeRange()
    {
        var config = new NetworkScenarioConfig
        {
            unusedPortRequirements = new[]
            {
                new NetworkUnusedPortRequirement { deviceRole = "AN-1", interfacePrefix = "Fa0/", firstPort = 8, lastPort = 24, deadVlanName = "Dead_Vlan" }
            }
        };
        var profile = TssNetworkRunProfile.Create(8, config);
        var state = new TssNetworkSessionState(profile);
        var an1 = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
        an1.Interfaces["Fa0/7"] = AccessPort("Fa0/7", profile.ReceptionVlan);
        ParkUnusedPorts(an1, 8, profile);

        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().Conditions
            .Any(x => x.Id == "WP2.UnusedPorts:AN-1" && x.IsComplete));

        an1.Interfaces["Fa0/8"].AdminUp = true;
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().UnmetCategories
            .Exists(x => x.Id == "WP2.UnusedPorts:AN-1"));
    }

    [Test]
    public void SavedWp2CompletionSurvivesApUplinkChangesInResults()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig
        {
            enableLayer23Simulation = true,
            requiredPorts = new[]
            {
                new NetworkRequiredPort { deviceRole = "AN-1", interfaceName = "Fa0/2", endpointId = "IT1" },
                new NetworkRequiredPort { deviceRole = "AN-2", interfaceName = "Fa0/2", endpointId = "Data1" }
            }
        };
        var sessionObject = new GameObject("CapstoneResultsSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        session.BeginScenario(scenario, "STUDENT-1");

        try
        {
            ConfigureCompleteLayer2State(session.NetworkState);
            Assert.IsTrue(new TssNetworkWorkPackageEvaluator(session.NetworkState).EvaluateLayer2().Complete);

            session.NetworkState.SetAccessPointUplink(true);
            var an1 = session.NetworkState.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
            an1.Interfaces["Fa0/7"] = AccessPort("Fa0/7", session.NetworkState.Profile.ReceptionVlan);
            an1.Interfaces["Fa0/7"].CarrierUp = true;
            session.NetworkState.AccessPoint.Configured = true;
            var laptop = session.NetworkState.GetOrCreateEndpoint("TestLaptop", "TestLaptop", EquipmentCategory.Laptop);
            laptop.UseDhcp = true;
            laptop.Address = session.NetworkState.Profile.TestLaptopAddress;
            laptop.Layer1Connected = laptop.Layer2Connected = true;
            laptop.Evidence.UnionWith(new[] { "ipconfig", "TestLaptop-provider", "redwolf" });
            session.NetworkState.AccessPoint.AssociatedEndpointKey = laptop.Key;
            session.NetworkState.AccessPoint.AssociatedSsid = session.NetworkState.Profile.Ssid;

            var assessment = TssScenarioAssessmentCoordinator.Assess(session);
            Assert.IsTrue(assessment.WorkPackages[1].IsComplete);
            Assert.IsTrue(assessment.WorkPackages[3].IsComplete);
        }
        finally
        {
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void ResultsKeepsIncompleteWp2Live()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        var sessionObject = new GameObject("IncompleteResultsSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        session.BeginScenario(scenario, "STUDENT-1");

        try
        {
            var assessment = TssScenarioAssessmentCoordinator.Assess(session);
            Assert.IsFalse(assessment.WorkPackages[1].IsComplete);
        }
        finally
        {
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void HudAndResultsReportCurrentWp3AndWp4State()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        var sessionObject = new GameObject("HudLiveAssessmentSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        var uiObject = new GameObject("HudLiveAssessmentUi");
        var ui = uiObject.AddComponent<TssRuntimeUi>();
        typeof(TssRuntimeUi).GetField("session", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SetValue(ui, session);
        var checklist = typeof(TssRuntimeUi).GetMethod("WorkPackageChecklistText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        try
        {
            session.BeginScenario(scenario, "STUDENT-1");
            var wp3Hud = (string)checklist.Invoke(ui, new object[] { 3 });
            var wp4Hud = (string)checklist.Invoke(ui, new object[] { 4 });
            var assessment = TssScenarioAssessmentCoordinator.Assess(session);

            StringAssert.Contains("Complete: 0/7", wp3Hud);
            StringAssert.Contains("Complete: 0/7", wp4Hud);
            Assert.IsFalse(assessment.WorkPackages[2].IsComplete);
            Assert.IsFalse(assessment.WorkPackages[3].IsComplete);
        }
        finally
        {
            Object.DestroyImmediate(uiObject);
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void ConfiguredChecklistShowsConditionsAndRequiresEveryGroupCondition()
    {
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig
        {
            workPackageObjectives = new[]
            {
                new NetworkWorkPackageObjective
                {
                    workPackage = 3,
                    groups = new[]
                    {
                        new NetworkWorkPackageObjectiveGroup
                        {
                            heading = "Verify and save CN-1",
                            conditionIdPrefixes = new[] { "WP3.RouteEvidence", "WP3.Save" }
                        }
                    }
                }
            }
        };
        var sessionObject = new GameObject("ChecklistSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        var uiObject = new GameObject("ChecklistUi");
        var ui = uiObject.AddComponent<TssRuntimeUi>();
        typeof(TssRuntimeUi).GetField("session", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(ui, session);
        var render = typeof(TssRuntimeUi).GetMethod("ConfiguredWorkPackageChecklistText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        try
        {
            session.BeginScenario(scenario, "STUDENT-1");
            var result = new TssWorkPackageResult();
            result.Pass("WP3.RouteEvidence", "Route table inspected.");
            var missing = (string)render.Invoke(ui, new object[] { 3, result });
            StringAssert.Contains("Complete: 0/1", missing);
            StringAssert.Contains("Route table inspected.", missing);
            StringAssert.Contains("Requirement status unavailable.", missing);

            result.Add("WP3.Save", "CN-1 has not been saved.");
            var incomplete = (string)render.Invoke(ui, new object[] { 3, result });
            StringAssert.Contains("CN-1 has not been saved.", incomplete);
            StringAssert.Contains("Complete: 0/1", incomplete);

            result.Conditions.Clear();
            result.Pass("WP3.RouteEvidence", "Route table inspected.");
            result.Pass("WP3.Save", "CN-1 saved.");
            var complete = (string)render.Invoke(ui, new object[] { 3, result });
            StringAssert.Contains("Complete: 1/1", complete);
        }
        finally
        {
            Object.DestroyImmediate(uiObject);
            Object.DestroyImmediate(sessionObject);
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void Layer2ResultsTitleUsesWp2Prefix()
    {
        Assert.AreEqual("WP2 — Layer 2 Data Link", TssWorkPackageTitles.Get(2));
    }

    private static TssNetworkSessionState CompleteLayer2State(out NetworkDeviceState an1, out NetworkDeviceState an2)
    {
        var config = new NetworkScenarioConfig
        {
            enableSecret = "EnableSecret",
            consolePassword = "ConsolePassword",
            vtyPassword = "VtyPassword",
            motd = "Authorized users only",
            requiredPorts = new[]
            {
                new NetworkRequiredPort { deviceRole = "AN-1", interfaceName = "Fa0/2", endpointId = "IT1" },
                new NetworkRequiredPort { deviceRole = "AN-2", interfaceName = "Fa0/2", endpointId = "Data1" }
            }
        };
        var profile = TssNetworkRunProfile.Create(100, config);
        var state = new TssNetworkSessionState(profile);
        ConfigureCompleteLayer2State(state, out an1, out an2);
        return state;
    }

    private static void ConfigureCompleteLayer2State(TssNetworkSessionState state)
    {
        ConfigureCompleteLayer2State(state, out _, out _);
    }

    private static void ConfigureCompleteLayer2State(TssNetworkSessionState state, out NetworkDeviceState an1, out NetworkDeviceState an2)
    {
        var profile = state.Profile;
        an1 = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
        an2 = state.GetOrCreateDevice("AN2", EquipmentCategory.Switch, "AN-2");
        ConfigureSwitch(an1, profile);
        ConfigureSwitch(an2, profile);

        an1.Interfaces["Fa0/2"] = AccessPort("Fa0/2", profile.ManagementVlan);
        an2.Interfaces["Fa0/2"] = AccessPort("Fa0/2", profile.DataVlan);
        an1.Interfaces["Fa0/1"] = Trunk("Fa0/1", profile);
        an1.Interfaces["Fa0/6"] = Trunk("Fa0/6", profile);
        an2.Interfaces["Fa0/1"] = Trunk("Fa0/1", profile);
        ParkUnusedPorts(an1, 7, profile);
        ParkUnusedPorts(an2, 5, profile);
        an1.StartupSnapshot = an1.Clone();
        an2.StartupSnapshot = an2.Clone();
    }

    private static void ConfigureSwitch(NetworkDeviceState device, TssNetworkRunProfile profile)
    {
        device.EnableSecret = profile.EnableSecret;
        device.ConsolePassword = profile.ConsolePassword;
        device.VtyPassword = profile.VtyPassword;
        device.Motd = profile.Motd;
        device.PasswordEncryption = true;
        device.DomainLookupDisabled = true;
        device.ConsoleLoginRequired = true;
        device.VtyLoginRequired = true;
        device.Vty5To15LoginRequired = false;
        device.VtyLoginLocal = true;
        device.VtyExecTimeoutMinutes = 10;
        device.VtyTransportInputSsh = true;
        device.VtyLoggingSynchronous = true;
        device.Vlans[profile.ManagementVlan] = profile.ManagementVlanName;
        device.Vlans[profile.ReceptionVlan] = profile.ReceptionVlanName;
        device.Vlans[profile.DataVlan] = profile.DataVlanName;
        device.Vlans[profile.NativeVlan] = profile.NativeVlanName;
        device.Vlans[profile.DeadVlan] = profile.DeadVlanName + " (suspended)";
        device.Evidence.Add("show vlan brief");
        device.Evidence.Add("show interfaces trunk");
        device.Evidence.Add("save");
    }

    private static NetworkInterfaceState AccessPort(string name, int vlan) => new() { Name = name, AdminUp = true, CarrierUp = false, AccessVlan = vlan };

    private static void ParkUnusedPorts(NetworkDeviceState device, int firstPort, TssNetworkRunProfile profile)
    {
        for (var port = firstPort; port <= 24; port++)
            device.Interfaces["Fa0/" + port] = new NetworkInterfaceState { Name = "Fa0/" + port, AccessVlan = profile.DeadVlan, AdminUp = false, CarrierUp = false };
    }

    private static NetworkInterfaceState Trunk(string name, TssNetworkRunProfile profile)
    {
        return new NetworkInterfaceState
        {
            Name = name,
            AdminUp = true,
            CarrierUp = false,
            IsTrunk = true,
            NativeVlan = profile.NativeVlan,
            AllowedVlans = new System.Collections.Generic.HashSet<int>
            {
                profile.ManagementVlan, profile.ReceptionVlan, profile.DataVlan
            }
        };
    }

    [Test]
    public void ResultsSnapshotRemainsAvailableAfterSourceSessionIsDestroyed()
    {
        TssResultsHandoff.Clear();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.scenarioId = "SNAPSHOT-1";
        scenario.displayName = "Snapshot scenario";
        var sessionObject = new GameObject("ResultsSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        session.BeginScenario(scenario, "STUDENT-2");

        try
        {
            var snapshot = TssResultsHandoff.Capture(session);
            scenario.displayName = "Changed after exit";
            Object.DestroyImmediate(sessionObject);

            Assert.AreSame(snapshot, TssResultsHandoff.Snapshot);
            Assert.AreEqual("SNAPSHOT-1", snapshot.Scenario.ScenarioId);
            Assert.AreEqual("Snapshot scenario", snapshot.Scenario.DisplayName);
            Assert.AreEqual("STUDENT-2", snapshot.StudentId);
            Assert.IsNotNull(snapshot.Assessment);
        }
        finally
        {
            TssResultsHandoff.Clear();
            Object.DestroyImmediate(scenario);
        }
    }

    [Test]
    public void ResultsHandoffIsOneShotUntilCleared()
    {
        TssResultsHandoff.Clear();
        var first = TssResultsHandoff.Capture(null);
        var second = TssResultsHandoff.Capture(null);

        try
        {
            Assert.AreSame(first, second);
        }
        finally
        {
            TssResultsHandoff.Clear();
        }
    }
}
