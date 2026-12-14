using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class TssDeviceSessionTests
{
    [Test]
    public void TuesdayCliTasksShareConsistentStateAndDisplay()
    {
        var sessionObject = new GameObject("TuesdayCliSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        try
        {
            typeof(TssTrainingSession).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
            session.BeginScenario(scenario);
            var sw = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "AN-1");
            Assert.IsTrue(sw.Execute("enable").Accepted);
            Assert.IsTrue(sw.Execute("configure terminal").Accepted);
            Assert.IsTrue(sw.Execute("interface range Fa0/2 - Fa0/3").Accepted);
            Assert.AreEqual(TssNetworkCliMode.InterfaceRangeConfig, sw.Device.Mode);
            Assert.IsTrue(sw.Execute("interface range fa0/1 - 24").Accepted);
            CollectionAssert.AreEqual(Enumerable.Range(1, 24).Select(i => "Fa0/" + i), sw.Device.SelectedInterfaces);
            Assert.IsTrue(sw.Execute("switchport mode trunk").Accepted);
            Assert.IsTrue(sw.Execute("exit").Accepted);
            Assert.AreEqual(TssNetworkCliMode.GlobalConfig, sw.Device.Mode);
            Assert.IsTrue(sw.Execute("vlan 1").Accepted);
            Assert.IsFalse(sw.Execute("state suspend").Accepted);
            Assert.IsTrue(sw.Execute("name Management").Accepted);
            Assert.IsTrue(sw.Execute("vlan 10").Accepted);
            Assert.IsTrue(sw.Execute("name Data").Accepted);
            Assert.IsTrue(sw.Execute("state suspend").Accepted);
            Assert.IsTrue(sw.Execute("name Sales").Accepted);
            Assert.IsTrue(sw.Execute("vlan 20").Accepted);
            Assert.IsTrue(sw.Execute("name Engineering").Accepted);
            Assert.IsTrue(sw.Execute("vlan 10").Accepted);
            Assert.AreEqual(TssNetworkCliMode.VlanConfig, sw.Device.Mode);
            Assert.AreEqual(10, sw.Device.SelectedVlan);
            Assert.AreEqual("Sales", sw.Device.Vlans[10]);
            Assert.IsTrue(sw.Execute("end").Accepted);
            var vlanOutput = sw.Execute("show vlan brief").Output;
            StringAssert.Contains("1    Management", vlanOutput);
            StringAssert.Contains("active", vlanOutput);
            StringAssert.Contains("10   Sales", vlanOutput);
            StringAssert.Contains("suspend", vlanOutput);
            StringAssert.Contains("20   Engineering", vlanOutput);
            Assert.IsTrue(sw.Execute("copy run start").Accepted);
            var savedConfig = TssCliCommandProcessor.BuildRunningConfig(sw.Device.StartupSnapshot);
            StringAssert.Contains("vlan 1" + Environment.NewLine + " name Management", savedConfig);
            StringAssert.Contains("name Sales", savedConfig);
            StringAssert.Contains("state suspend", savedConfig);
            StringAssert.Contains("name Management", TssCliCommandProcessor.BuildRunningConfig(sw.Device));
            Assert.IsTrue(sw.Execute("configure terminal").Accepted);
            Assert.IsTrue(sw.Execute("vlan 10").Accepted);
            Assert.IsTrue(sw.Execute("state active").Accepted);
            Assert.AreEqual("Sales", sw.Device.Vlans[10]);
            StringAssert.DoesNotContain("state suspend", TssCliCommandProcessor.BuildRunningConfig(sw.Device));

            sw.Device.Interfaces["Gi0/1"] = new NetworkInterfaceState { Name = "Gi0/1", AdminUp = true };
            sw.Device.Interfaces["GigabitEthernet0/2"] = new NetworkInterfaceState { Name = "GigabitEthernet0/2", AdminUp = true };
            StringAssert.DoesNotContain("GigabitEthernet", TssCliCommandProcessor.BuildRunningConfig(sw.Device));
            StringAssert.DoesNotContain("Gi0/1", TssCliCommandProcessor.BuildResultsShowOutput(sw.Device, "show interfaces"));
            StringAssert.DoesNotContain("GigabitEthernet0/2", TssCliCommandProcessor.BuildResultsShowOutput(sw.Device, "show vlan brief"));

            var router = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "CN-1");
            var routerConfig = TssCliCommandProcessor.BuildRunningConfig(router.Device);
            StringAssert.Contains("interface FastEthernet0/0", routerConfig);
            StringAssert.DoesNotContain("interface GigabitEthernet0/", routerConfig);
            StringAssert.DoesNotContain("GigabitEthernet", TssCliCommandProcessor.BuildResultsShowOutput(router.Device, "show interfaces"));
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void ConsoleLineLoginGuardsTerminalOpenAndReturnToUserExec()
    {
        var sessionObject = new GameObject("ConsoleLoginSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };

        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "AN-1");
            Assert.IsTrue(processor.Execute("enable").Accepted);
            Assert.IsTrue(processor.Execute("configure terminal").Accepted);
            Assert.IsTrue(processor.Execute("line con 0").Accepted);
            Assert.IsTrue(processor.Execute("password consolepw").Accepted);
            Assert.IsTrue(processor.Execute("login").Accepted);
            Assert.IsTrue(processor.Execute("end").Accepted);

            processor.BeginConsoleLogin();
            Assert.IsTrue(processor.Device.AwaitingConsolePassword);
            Assert.AreEqual(TssNetworkCliMode.UserExec, processor.Device.Mode);
            Assert.IsFalse(processor.Execute("wrong").Accepted);
            Assert.IsTrue(processor.Device.AwaitingConsolePassword);
            Assert.IsTrue(processor.Execute("consolepw").Accepted);

            Assert.IsTrue(processor.Execute("disable").Accepted);
            Assert.IsFalse(processor.Device.AwaitingConsolePassword);

            Assert.IsTrue(processor.Execute("enable").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsFalse(processor.Device.AwaitingConsolePassword);

            processor.BeginConsoleLogin();
            Assert.IsTrue(processor.Device.AwaitingConsolePassword);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void ConsolePasswordWithoutLoginDoesNotGateEnable()
    {
        var sessionObject = new GameObject("ConsolePasswordOnlySession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };

        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "AN-1");
            processor.Device.ConsolePassword = "consolepw";
            processor.Device.ConsoleLoginRequired = false;
            processor.BeginConsoleLogin();

            Assert.IsFalse(processor.Device.AwaitingConsolePassword);
            Assert.IsTrue(processor.Execute("enable").Accepted);
            Assert.AreEqual(TssNetworkCliMode.PrivilegedExec, processor.Device.Mode);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void AuxiliaryLineUsesSeparateStateAndRunningConfigBlocks()
    {
        var sessionObject = new GameObject("Session");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        try
        {
            typeof(TssTrainingSession).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
            var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");
            Assert.IsTrue(processor.Execute("enable").Accepted);
            Assert.IsTrue(processor.Execute("configure terminal").Accepted);
            processor.Device.Interfaces["Console"] = new NetworkInterfaceState { Name = "Console", AdminUp = true };
            processor.Device.Interfaces["Aux"] = new NetworkInterfaceState { Name = "Aux", AdminUp = true };
            Assert.IsTrue(processor.Execute("line console 0").Accepted);
            Assert.IsTrue(processor.Execute("logging synchronous").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsTrue(processor.Execute("line aux 0").Accepted);
            Assert.IsTrue(processor.Execute("password auxpw").Accepted);
            Assert.IsTrue(processor.Execute("login").Accepted);
            var config = TssCliCommandProcessor.BuildRunningConfig(processor.Device);
            StringAssert.Contains("line con 0" + Environment.NewLine + " logging synchronous", config);
            StringAssert.Contains("line aux 0" + Environment.NewLine + " password auxpw" + Environment.NewLine + " login", config);
            StringAssert.DoesNotContain("interface Console", config);
            StringAssert.DoesNotContain("interface Aux", config);
            Assert.AreEqual("auxpw", processor.Device.AuxPassword);
            Assert.IsTrue(processor.Device.AuxLoginRequired);
        }
        finally { Object.DestroyImmediate(sessionObject); }
    }

    [Test]
    public void ServicePasswordEncryptionCoversPlainPasswordsAndSecretTakesPrecedence()
    {
        var sessionObject = new GameObject("EnablePasswordSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "CN-1");
            processor.Execute("enable");
            processor.Execute("configure terminal");
            Assert.IsTrue(processor.Execute("enable password plainpw").Accepted);
            Assert.IsTrue(processor.Execute("ser pass").Accepted);
            Assert.IsTrue(processor.Execute("username student password userpw").Accepted);
            var config = TssCliCommandProcessor.BuildRunningConfig(processor.Device);
            StringAssert.Contains("enable password <encrypted>", config);
            StringAssert.Contains("username student password <encrypted>", config);
            StringAssert.Contains("service password-encryption", config);

            processor.Execute("end");
            processor.Execute("disable");
            processor.Execute("enable");
            Assert.IsTrue(processor.Execute("plainpw").Accepted);

            processor.Execute("configure terminal");
            Assert.IsTrue(processor.Execute("enable secret secretpw").Accepted);
            processor.Execute("end");
            processor.Execute("disable");
            processor.Execute("enable");
            Assert.IsFalse(processor.Execute("plainpw").Accepted);
            Assert.IsTrue(processor.Execute("secretpw").Accepted);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void RunningConfigIncludesDefaultServiceLinesAndDelimitedBannerAfterInterfaces()
    {
        var sessionObject = new GameObject("RunningConfigDefaultsSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "CN-1");
            processor.Execute("enable");
            processor.Execute("configure terminal");
            Assert.IsTrue(processor.Execute("banner motd #AUTHORIZED ACCESS#").Accepted);
            processor.Execute("end");

            var defaults = processor.Execute("show running-config").Output;
            StringAssert.Contains("version 15.0" + Environment.NewLine + "!" + Environment.NewLine + "service timestamps debug datetime msec" + Environment.NewLine + "service timestamps log datetime msec" + Environment.NewLine + "no service password-encryption", defaults);
            StringAssert.Contains("no aaa new-model" + Environment.NewLine + "ip cef", defaults);
            StringAssert.Contains("interface FastEthernet0/0" + Environment.NewLine + " no ip address" + Environment.NewLine + " shutdown", defaults);
            StringAssert.Contains("interface FastEthernet0/1" + Environment.NewLine + " no ip address" + Environment.NewLine + " shutdown", defaults);
            StringAssert.Contains("ip forward-protocol nd", defaults);
            StringAssert.Contains("line con 0" + Environment.NewLine + "!" + Environment.NewLine + "line aux 0", defaults);
            StringAssert.Contains("line vty 0 4" + Environment.NewLine + " login" + Environment.NewLine + "!" + Environment.NewLine + "line vty 5 15" + Environment.NewLine + " login", defaults);
            StringAssert.Contains("banner motd #AUTHORIZED ACCESS#", defaults);
            Assert.Less(defaults.IndexOf("interface FastEthernet0/0", System.StringComparison.Ordinal), defaults.IndexOf("banner motd #", System.StringComparison.Ordinal));

            Assert.IsTrue(processor.Execute("configure terminal").Accepted);
            Assert.IsTrue(processor.Execute("service password-encryption").Accepted);
            processor.Execute("end");
            var encrypted = processor.Execute("show running-config").Output;
            StringAssert.Contains("service timestamps debug datetime msec" + Environment.NewLine + "service timestamps log datetime msec" + Environment.NewLine + "service password-encryption", encrypted);
            StringAssert.DoesNotContain("no service password-encryption", encrypted);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void CliCanSwitchBetweenLinesAndInterfacesFromConfigurationModes()
    {
        var sessionObject = new GameObject("CliConfigSwitchSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "Router");
            processor.Execute("enable");
            processor.Execute("configure terminal");

            Assert.IsTrue(processor.Execute("line con 0").Accepted);
            Assert.IsTrue(processor.Execute("line aux 0").Accepted);
            Assert.AreEqual(TssNetworkCliMode.LineConfig, processor.Device.Mode);
            Assert.AreEqual("aux", processor.Device.SelectedLine);
            Assert.IsTrue(processor.Execute("interface Fa0/0").Accepted);
            Assert.AreEqual(TssNetworkCliMode.InterfaceConfig, processor.Device.Mode);
            Assert.IsTrue(processor.Execute("interface Fa0/0.10").Accepted);
            Assert.AreEqual(TssNetworkCliMode.SubinterfaceConfig, processor.Device.Mode);
            Assert.IsTrue(processor.Execute("line console 0").Accepted);
            Assert.AreEqual(TssNetworkCliMode.LineConfig, processor.Device.Mode);
            Assert.AreEqual("console", processor.Device.SelectedLine);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void LinkIndicatorResubscribesAfterBeingReenabled()
    {
        var sessionObject = new GameObject("Session");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        var indicatorObject = new GameObject("Indicator");
        var indicator = indicatorObject.AddComponent<TssDeviceLinkIndicator>();

        try
        {
            typeof(TssTrainingSession).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(session, null);
            var onEnable = typeof(TssDeviceLinkIndicator).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic);
            onEnable.Invoke(indicator, null);
            typeof(TssDeviceLinkIndicator).GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(indicator, null);
            onEnable.Invoke(indicator, null);

            var stateChanged = (Action)typeof(TssTrainingSession)
                .GetField("StateChanged", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(session);
            var listeners = 0;
            foreach (var callback in stateChanged?.GetInvocationList() ?? Array.Empty<Delegate>())
                if (ReferenceEquals(callback.Target, indicator))
                    listeners++;

            Assert.AreEqual(1, listeners);
        }
        finally
        {
            Object.DestroyImmediate(indicatorObject);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void SwitchLayer2AvailabilityFollowsActiveVlanAndAdminState()
    {
        var profile = TssNetworkRunProfile.Create(42, null);
        var network = new TssNetworkSessionState(profile);
        var device = network.GetOrCreateDevice("SW", EquipmentCategory.Switch, "Switch");
        var iface = new NetworkInterfaceState
        {
            Name = "Fa0/1",
            EndpointId = "SW:Fa01",
            AdminUp = true,
            CarrierUp = true,
            AccessVlan = profile.ReceptionVlan
        };
        device.Interfaces[iface.Name] = iface;

        Assert.IsFalse(network.IsEndpointLayer2Available(iface.EndpointId));
        device.Vlans[profile.ReceptionVlan] = "Reception";
        Assert.IsTrue(network.IsEndpointLayer2Available(iface.EndpointId));

        iface.AdminUp = false;
        Assert.IsFalse(network.IsEndpointLayer2Available(iface.EndpointId));
    }

    [Test]
    public void RouterLayer2DoesNotRequireIpAddressButRoutingDoes()
    {
        var network = new TssNetworkSessionState(TssNetworkRunProfile.Create(42, null));
        var device = network.GetOrCreateDevice("R1", EquipmentCategory.Router, "Router");
        var iface = new NetworkInterfaceState
        {
            Name = "Fa0/1",
            EndpointId = "R1:Fa01",
            AdminUp = true,
            CarrierUp = true
        };
        device.Interfaces[iface.Name] = iface;

        Assert.IsTrue(network.IsEndpointLayer2Available(iface.EndpointId));
        Assert.IsFalse(network.IsEndpointIpRoutingAvailable(iface.EndpointId));

        iface.Address = "192.0.2.1";
        iface.Mask = "255.255.255.252";
        Assert.IsTrue(network.IsEndpointIpRoutingAvailable(iface.EndpointId));
        Assert.IsFalse(network.IsEndpointLayer3Operational(iface.EndpointId));

        iface.Address = network.Profile.WanCustomerAddress;
        Assert.IsTrue(network.IsEndpointLayer3Operational(iface.EndpointId));
        Assert.AreEqual(30, TssNetworkAddress.PrefixLength(iface.Mask));
    }

    [Test]
    public void UnregisteredPortDefaultsUpUntilItIsConfigured()
    {
        var network = new TssNetworkSessionState(TssNetworkRunProfile.Create(42, null));

        Assert.IsTrue(network.IsEndpointLayer1Available("Switch:Fa02"));
        Assert.IsTrue(network.IsEndpointLayer2Available("Switch:Fa02"));
    }

    [Test]
    public void SwitchPortBindingUsesTheCliInterfaceName()
    {
        var endpoint = new GameObject("Fa02").AddComponent<TssPortEndpoint>();
        endpoint.Configure("Rack:Rack01:U36:Fa02", new EquipmentInterface { name = "Fa02", label = "FastEthernet 0/2" });

        try
        {
            var method = typeof(TssDeviceSessionController).GetMethod("SessionInterfaceName", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.AreEqual("Fa0/2", method.Invoke(null, new object[] { endpoint, EquipmentCategory.Switch }));
        }
        finally
        {
            Object.DestroyImmediate(endpoint.gameObject);
        }
    }

    [Test]
    public void SwitchCliAcceptsShortFaAlias()
    {
        var sessionObject = new GameObject("CliTestSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");

        processor.Execute("enable");
        processor.Execute("configure terminal");
        Assert.IsTrue(processor.Execute("int f0/2").Accepted);
        Assert.IsTrue(processor.Execute("shutdown").Accepted);
        Assert.IsFalse(processor.Device.Interfaces["Fa0/2"].AdminUp);

        Object.DestroyImmediate(scenario);
        Object.DestroyImmediate(sessionObject);
    }

    [Test]
    public void SwitchCliResetsAccessVlanToDefault()
    {
        var sessionObject = new GameObject("CliTestSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");

        processor.Execute("enable");
        processor.Execute("configure terminal");
        Assert.IsTrue(processor.Execute("interface Fa0/2").Accepted);
        Assert.IsTrue(processor.Execute("switchport access vlan 20").Accepted);
        Assert.AreEqual(20, processor.Device.Interfaces["Fa0/2"].AccessVlan);
        Assert.IsTrue(processor.Execute("no switchport access vlan").Accepted);
        Assert.AreEqual(1, processor.Device.Interfaces["Fa0/2"].AccessVlan);

        Object.DestroyImmediate(scenario);
        Object.DestroyImmediate(sessionObject);
    }

    [Test]
    public void SwitchCliAcceptsAccessPortAliases()
    {
        var sessionObject = new GameObject("CliAliasSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");

        processor.Execute("enable");
        processor.Execute("configure terminal");
        Assert.IsTrue(processor.Execute("interface Fa0/2").Accepted);
        Assert.IsTrue(processor.Execute("swi mo acc").Accepted);
        Assert.IsFalse(processor.Device.Interfaces["Fa0/2"].IsTrunk);
        Assert.IsTrue(processor.Execute("sw acc vl 80").Accepted);
        Assert.AreEqual(80, processor.Device.Interfaces["Fa0/2"].AccessVlan);
        var logical = TssDeviceLogicalState.FromNetwork(processor.Device, session);
        Assert.IsTrue(processor.Execute("sw mode trunk").Accepted);
        Assert.IsTrue(processor.Device.Interfaces["Fa0/2"].IsTrunk);
        logical.SyncFromNetwork(processor.Device);
        Assert.AreEqual("Trunk", logical.Interfaces.Single(item => item.InterfaceName == "Fa0/2").PortMode);
        Assert.IsTrue(processor.Execute("no swi mo tr").Accepted);
        Assert.IsTrue(processor.Execute("switchport mode tr").Accepted);
        Assert.IsTrue(processor.Execute("no sw mo tr").Accepted);
        Assert.IsTrue(processor.Execute("swi mo tr").Accepted);
        Assert.IsTrue(processor.Device.Interfaces["Fa0/2"].IsTrunk);
        Assert.IsTrue(processor.Execute("no sw mo trunk").Accepted);
        Assert.IsFalse(processor.Device.Interfaces["Fa0/2"].IsTrunk);
        Assert.IsTrue(processor.Execute("no sw acc vl").Accepted);
        Assert.AreEqual(1, processor.Device.Interfaces["Fa0/2"].AccessVlan);

        Object.DestroyImmediate(scenario);
        Object.DestroyImmediate(sessionObject);
    }

    [Test]
    public void SwitchCliDisplaysVlanPortsAndInterfaceModesFromState()
    {
        var sessionObject = new GameObject("CliDisplaySession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");
            processor.Execute("enable");
            processor.Execute("configure terminal");
            processor.Execute("interface Fa0/1");
            processor.Execute("interface Fa0/2");
            processor.Execute("switchport mode access");
            processor.Execute("switchport access vlan 80");
            processor.Execute("exit");
            processor.Execute("interface Fa0/10");
            processor.Execute("exit");
            processor.Execute("end");

            var vlanOutput = processor.Execute("show vlan brief").Output;
            StringAssert.Contains("1    default", vlanOutput);
            StringAssert.Contains("80   VLAN80", vlanOutput);
            StringAssert.Contains("Fa0/2", vlanOutput);

            var running = processor.Execute("show running-config").Output;
            StringAssert.Contains(" switchport mode access", running);
            StringAssert.Contains(" switchport access vlan 80", running);
            StringAssert.DoesNotContain(" switchport trunk ", running);
            StringAssert.Contains("\n!\n", running);
            StringAssert.Contains("interface FastEthernet0/2", running);
            Assert.Less(running.IndexOf("interface FastEthernet0/2", StringComparison.Ordinal), running.IndexOf("interface FastEthernet0/10", StringComparison.Ordinal));
            Assert.Less(running.IndexOf("interface FastEthernet0/2", StringComparison.Ordinal), running.IndexOf("interface Vlan1", StringComparison.Ordinal));
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void SwitchRunningConfigIncludesFactoryDefaults()
    {
        var sessionObject = new GameObject("SwitchRunningConfigDefaultsSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "AN-1");
            var defaults = processor.Execute("show running-config").Output;
            StringAssert.Contains("version 15.0" + Environment.NewLine + "!" + Environment.NewLine + "service timestamps debug datetime msec" + Environment.NewLine + "service timestamps log datetime msec" + Environment.NewLine + "no service password-encryption", defaults);
            StringAssert.Contains("spanning-tree mode pvst", defaults);
            StringAssert.Contains("interface FastEthernet0/24" + Environment.NewLine + " switchport mode dynamic auto", defaults);
            StringAssert.DoesNotContain("GigabitEthernet", defaults);
            StringAssert.Contains("interface Vlan1" + Environment.NewLine + " no ip address" + Environment.NewLine + "!", defaults);
            StringAssert.DoesNotContain("ip default-gateway", defaults);
            StringAssert.Contains("ip classless", defaults);
            StringAssert.Contains("line con 0" + Environment.NewLine + "!" + Environment.NewLine + "line vty 0 4" + Environment.NewLine + " login" + Environment.NewLine + "!" + Environment.NewLine + "line vty 5 15" + Environment.NewLine + " login", defaults);
            StringAssert.Contains("vlan 1" + Environment.NewLine + "!", defaults);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void VtyRangesAreIndependentAndInlineHelpReportsSixteenLines()
    {
        foreach (var category in new[] { EquipmentCategory.Router, EquipmentCategory.Switch })
        {
            var sessionObject = new GameObject("VtyRangeSession", typeof(TssTrainingSession));
            var session = sessionObject.GetComponent<TssTrainingSession>();
            var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
            scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
            try
            {
                session.BeginScenario(scenario);
                var processor = new TssCliCommandProcessor(session, "Device", category, "Device");
                processor.Execute("enable");
                processor.Execute("configure terminal");

                var inlineHelp = processor.Execute("line vty 0 ?");
                Assert.IsTrue(inlineHelp.Accepted);
                StringAssert.Contains("16 VTY lines exist", inlineHelp.Output);

                Assert.IsTrue(processor.Execute("line vty 0 4").Accepted);
                Assert.IsTrue(processor.Execute("login local").Accepted);
                Assert.IsTrue(processor.Execute("exec-timeout 10").Accepted);
                Assert.IsTrue(processor.Execute("transport input ssh").Accepted);
                Assert.IsTrue(processor.Execute("logging synchronous").Accepted);
                Assert.IsTrue(processor.Execute("line vty 5 15").Accepted);
                Assert.IsTrue(processor.Execute("no login").Accepted);
                Assert.IsFalse(processor.Device.Vty5To15LoginRequired);

                var runningConfig = TssCliCommandProcessor.BuildRunningConfig(processor.Device);
                StringAssert.Contains("line vty 0 4" + Environment.NewLine + " login local" + Environment.NewLine + " exec-timeout 10" + Environment.NewLine + " transport input ssh" + Environment.NewLine + " logging synchronous", runningConfig);
                StringAssert.Contains("line vty 5 15" + Environment.NewLine + " no login", runningConfig);
            }
            finally
            {
                Object.DestroyImmediate(scenario);
                Object.DestroyImmediate(sessionObject);
            }
        }
    }

    [Test]
    public void SwitchCliCanSelectInterfaceFromVlanConfiguration()
    {
        var sessionObject = new GameObject("CliVlanInterfaceSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");

        processor.Execute("enable");
        processor.Execute("configure terminal");
        Assert.IsTrue(processor.Execute("vlan 80").Accepted);
        Assert.IsTrue(processor.Execute("name Management").Accepted);
        Assert.IsTrue(processor.Execute("int Fa0/2").Accepted);
        Assert.AreEqual(TssNetworkCliMode.InterfaceConfig, processor.Device.Mode);
        Assert.IsTrue(processor.Execute("int Fa0/3").Accepted);
        CollectionAssert.Contains(processor.Device.SelectedInterfaces, "Fa0/3");

        Object.DestroyImmediate(scenario);
        Object.DestroyImmediate(sessionObject);
    }

    [Test]
    public void SwitchCliCanMoveBetweenLineAndVlanConfiguration()
    {
        var sessionObject = new GameObject("CliLineVlanSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        session.BeginScenario(scenario);
        try
        {
            var sw = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");
            sw.Execute("enable");
            sw.Execute("configure terminal");
            Assert.IsTrue(sw.Execute("line vty 0 4").Accepted);
            Assert.IsTrue(sw.Execute("password secret").Accepted);
            Assert.IsFalse(sw.Execute("vlan 4095").Accepted);
            Assert.AreEqual(TssNetworkCliMode.LineConfig, sw.Device.Mode);
            Assert.IsTrue(sw.Execute("vlan 20").Accepted);
            Assert.AreEqual(TssNetworkCliMode.VlanConfig, sw.Device.Mode);
            Assert.IsTrue(sw.Execute("name Data").Accepted);
            Assert.IsTrue(sw.Execute("line vty 5 15").Accepted);
            Assert.AreEqual(TssNetworkCliMode.LineConfig, sw.Device.Mode);
            Assert.IsTrue(sw.Execute("exit").Accepted);
            Assert.AreEqual(TssNetworkCliMode.GlobalConfig, sw.Device.Mode);

            var router = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "Router");
            router.Execute("enable");
            router.Execute("configure terminal");
            router.Execute("line vty 0 4");
            Assert.IsFalse(router.Execute("vlan 20").Accepted);
            Assert.AreEqual(TssNetworkCliMode.LineConfig, router.Device.Mode);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void SwitchCommandReferenceCommandsAreAcceptedAndPersisted()
    {
        var sessionObject = new GameObject("CliReferenceSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };

        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "Switch");
            var switchReference = TssCliCommandProcessor.BuildCommandReference(EquipmentCategory.Switch);
            StringAssert.StartsWith("\n", switchReference);
            StringAssert.DoesNotContain("SWITCH COMMAND REFERENCE", switchReference);
            StringAssert.Contains("interface Fa0/<port>", switchReference);
            StringAssert.Contains("interface range Fa0/<first> - Fa0/<last>", switchReference);
            StringAssert.Contains("switchport mode trunk", switchReference);
            StringAssert.Contains("switchport trunk allowed vlan <list>", switchReference);
            StringAssert.Contains("switchport trunk native vlan <id>", switchReference);
            StringAssert.Contains("interface Vlan1", switchReference);
            StringAssert.Contains("description <text>", switchReference);
            AssertReferenceUsesSinglePositiveCommands(switchReference);
            Assert.IsTrue(processor.Execute("enable").Accepted);
            Assert.IsTrue(processor.Execute("configure terminal").Accepted);
            Assert.IsTrue(processor.Execute("hostname SW-CLI").Accepted);
            Assert.AreEqual("SW-CLI", processor.Device.Hostname);
            Assert.IsTrue(processor.Execute("enable secret secret").Accepted);
            Assert.IsTrue(processor.Execute("no ip domain-lookup").Accepted);
            Assert.IsTrue(processor.Execute("service password-encryption").Accepted);
            Assert.IsTrue(processor.Execute("banner motd #AUTHORIZED#").Accepted);
            Assert.IsTrue(processor.Execute("interface range Fa0/2 - Fa0/3").Accepted);
            Assert.IsTrue(processor.Execute("switchport trunk encapsulation dot1q").Accepted);
            Assert.IsTrue(processor.Execute("switchport mode trunk").Accepted);
            Assert.IsTrue(processor.Execute("switchport trunk allowed vlan 10,20").Accepted);
            Assert.IsTrue(processor.Execute("switchport trunk native vlan 99").Accepted);
            Assert.IsFalse(processor.Execute("ip address 192.0.2.2 255.255.255.0").Accepted);
            Assert.IsTrue(processor.Execute("interface Vlan1").Accepted);
            Assert.IsTrue(processor.Execute("ip address 192.0.2.2 255.255.255.0").Accepted);
            Assert.AreEqual("192.0.2.2", processor.Device.ManagementAddress);
            Assert.AreEqual("255.255.255.0", processor.Device.ManagementMask);
            Assert.IsTrue(processor.Execute("shutdown").Accepted);
            Assert.IsTrue(processor.Execute("do show vlan brief").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsTrue(processor.Execute("line console 0").Accepted);
            Assert.IsTrue(processor.Execute("password consolepw").Accepted);
            Assert.IsTrue(processor.Execute("login").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsTrue(processor.Execute("line vty 0 4").Accepted);
            Assert.IsTrue(processor.Execute("password vtypw").Accepted);
            Assert.IsTrue(processor.Execute("login local").Accepted);
            Assert.IsTrue(processor.Execute("exec-timeout 10").Accepted);
            Assert.IsTrue(processor.Execute("transport input ssh").Accepted);
            Assert.IsTrue(processor.Execute("logging synchronous").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsTrue(processor.Execute("vlan 10").Accepted);
            Assert.IsTrue(processor.Execute("name Data").Accepted);
            Assert.IsTrue(processor.Execute("state suspend").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsFalse(processor.Execute("ip route 10.10.10.0 255.255.255.0 192.0.2.1").Accepted);
            Assert.IsTrue(processor.Execute("end").Accepted);
            var runningConfig = TssCliCommandProcessor.BuildRunningConfig(processor.Device);
            StringAssert.Contains("line vty 0 4" + Environment.NewLine + " password vtypw" + Environment.NewLine + " login local" + Environment.NewLine + " exec-timeout 10" + Environment.NewLine + " transport input ssh" + Environment.NewLine + " logging synchronous", runningConfig);

            foreach (var command in new[]
            {
                "show running-config", "show startup-config", "show ip interface brief",
                "show interfaces", "show interfaces trunk", "show vlan brief",
                "show mac address-table", "ping 192.0.2.1", "clear"
            })
                Assert.IsTrue(processor.Execute(command).Accepted, command);

            Assert.IsTrue(processor.Device.Evidence.Contains("show interfaces trunk"));
            Assert.IsTrue(processor.Device.Evidence.Contains("show vlan brief"));

            Assert.IsTrue(processor.Execute("copy running-config startup-config").Accepted);
            Assert.IsNotNull(processor.Device.StartupSnapshot);
            Assert.IsTrue(processor.Device.Interfaces["Fa0/2"].TrunkEncapsulationDot1q);
            Assert.IsTrue(processor.Device.Interfaces["Fa0/2"].IsTrunk);
            Assert.AreEqual(99, processor.Device.Interfaces["Fa0/2"].NativeVlan);
            Assert.AreEqual(2, processor.Device.Interfaces["Fa0/2"].AllowedVlans.Count);
            Assert.IsTrue(processor.Device.Interfaces["Fa0/2"].AllowedVlans.Contains(10));
            Assert.IsTrue(processor.Device.Interfaces["Fa0/2"].AllowedVlans.Contains(20));
            Assert.IsTrue(processor.Device.ConsoleLoginRequired);
            Assert.IsTrue(processor.Device.VtyLoginRequired);
            Assert.IsTrue(processor.Device.VtyLoginLocal);
            Assert.AreEqual(10, processor.Device.VtyExecTimeoutMinutes);
            Assert.IsTrue(processor.Device.VtyTransportInputSsh);
            Assert.IsTrue(processor.Device.VtyLoggingSynchronous);
            Assert.AreEqual("Data", processor.Device.Vlans[10]);
            Assert.IsTrue(processor.Device.SuspendedVlans.Contains(10));
            Assert.IsTrue(processor.Execute("disable").Accepted);
            Assert.AreEqual(TssNetworkCliMode.UserExec, processor.Device.Mode);
            var enableChallenge = processor.Execute("enable");
            Assert.IsTrue(enableChallenge.Accepted);
            StringAssert.Contains("Password", enableChallenge.Output);
            Assert.AreEqual(TssNetworkCliMode.UserExec, processor.Device.Mode);
            Assert.IsFalse(processor.Execute("wrong-secret").Accepted);
            Assert.IsTrue(processor.Execute("secret").Accepted);
            Assert.AreEqual(TssNetworkCliMode.PrivilegedExec, processor.Device.Mode);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.AreEqual(TssNetworkCliMode.UserExec, processor.Device.Mode);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void RouterCommandReferenceCommandsAreAcceptedAndPersisted()
    {
        var sessionObject = new GameObject("CliRouterReferenceSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };

        try
        {
            session.BeginScenario(scenario);
            var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "Router");
            var routerReference = TssCliCommandProcessor.BuildCommandReference(EquipmentCategory.Router);
            StringAssert.StartsWith("\n", routerReference);
            StringAssert.DoesNotContain("ROUTER COMMAND REFERENCE", routerReference);
            StringAssert.Contains("interface Fa0/0", routerReference);
            StringAssert.Contains("interface Fa0/0.<vlan>", routerReference);
            StringAssert.Contains("encapsulation dot1q <vlan>", routerReference);
            StringAssert.Contains("ip route 0.0.0.0 0.0.0.0 <next-hop>", routerReference);
            StringAssert.Contains("show ip route", routerReference);
            StringAssert.Contains("description <text>", routerReference);
            StringAssert.DoesNotContain("VLAN configuration", routerReference);
            AssertReferenceUsesSinglePositiveCommands(routerReference);
            Assert.IsTrue(processor.Execute("enable").Accepted);
            Assert.IsFalse(processor.Execute("show vlan").Accepted);
            Assert.IsFalse(processor.Execute("show interfaces trunk").Accepted);
            Assert.IsFalse(processor.Execute("show mac").Accepted);
            Assert.IsTrue(processor.Execute("configure terminal").Accepted);
            Assert.IsTrue(processor.Execute("hostname R-CLI").Accepted);
            Assert.IsFalse(processor.Execute("vlan 10").Accepted);
            Assert.IsTrue(processor.Execute("interface Fa0/0").Accepted);
            Assert.IsTrue(processor.Execute("int Fa0/0.10").Accepted);
            Assert.IsTrue(processor.Execute("int Fa0/0.20").Accepted);
            Assert.IsTrue(processor.Execute("int Fa0/0.10").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsTrue(processor.Execute("int Fa0/0.2").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsTrue(processor.Execute("int Fa0/0.10").Accepted);
            Assert.AreEqual(TssNetworkCliMode.InterfaceConfig, processor.Device.Mode);
            var defaultRunning = processor.Execute("do show running-config").Output;
            StringAssert.Contains("interface FastEthernet0/0\r\n no ip address\r\n shutdown\r\n!", defaultRunning);
            StringAssert.Contains("interface FastEthernet0/0.10\r\n no ip address\r\n!", defaultRunning);
            StringAssert.Contains("\r\n!\r\n", defaultRunning);
            Assert.Less(defaultRunning.IndexOf("interface FastEthernet0/0.2", StringComparison.Ordinal), defaultRunning.IndexOf("interface FastEthernet0/0.10", StringComparison.Ordinal));
            Assert.IsFalse(processor.Execute("switchport mode trunk").Accepted);
            Assert.IsTrue(processor.Execute("encapsulation dot1q 10").Accepted);
            Assert.IsTrue(processor.Execute("ip add 192.168.10.1 255.255.255.0").Accepted);
            Assert.IsTrue(processor.Execute("no shutdown").Accepted);
            Assert.IsTrue(processor.Execute("exit").Accepted);
            Assert.IsTrue(processor.Execute("ip route 10.10.10.0 255.255.255.0 192.168.10.254").Accepted);
            Assert.IsTrue(processor.Execute("end").Accepted);

            foreach (var command in new[]
            {
                "show running-config", "show startup-config", "show ip interface brief",
                "show interfaces", "show ip route", "ping 192.168.10.254"
            })
                Assert.IsTrue(processor.Execute(command).Accepted, command);

            Assert.AreEqual("R-CLI", processor.Device.Hostname);
            Assert.AreEqual(10, processor.Device.Interfaces["Fa0/0.10"].Dot1qVlan);
            Assert.AreEqual("192.168.10.1", processor.Device.Interfaces["Fa0/0.10"].Address);
            Assert.AreEqual(1, processor.Device.Routes.Count);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void CommandReferenceGridBuildsSeparateRowsPerDeviceCategory()
    {
        var host = new GameObject("CommandReferenceScrollHost", typeof(RectTransform), typeof(ScrollRect));
        var syntax = new GameObject("Syntax", typeof(RectTransform), typeof(TssCommandReferenceGrid));
        syntax.transform.SetParent(host.transform, false);
        var grid = syntax.GetComponent<TssCommandReferenceGrid>();

        try
        {
            grid.SetReference(EquipmentCategory.Switch);
            var switchText = string.Join("\n", syntax.GetComponentsInChildren<Text>(true).Select(x => x.text));
            StringAssert.Contains("show vlan brief", switchText);
            Assert.IsTrue(syntax.GetComponentsInChildren<Transform>(true).Count(x => x.name == "Generated_CommandRow") > 0);
            foreach (Transform row in syntax.transform)
            {
                if (row.name == "Generated_CommandRow")
                    Assert.AreEqual(2, row.GetComponentsInChildren<Text>(true).Length);
            }

            grid.SetReference(EquipmentCategory.Router);
            var routerText = string.Join("\n", syntax.GetComponentsInChildren<Text>(true).Select(x => x.text));
            StringAssert.Contains("show ip route", routerText);
            StringAssert.DoesNotContain("switchport mode trunk", routerText);
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }

    [Test]
    public void FirstPersonDeviceTitleRefreshesWhenNetworkHostnameChanges()
    {
        var sessionObject = new GameObject("FirstPersonTitleSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        var controlsObject = new GameObject("TssTerminalFirstPersonControls(Clone)");
        var controls = controlsObject.AddComponent<TssDeviceFirstPersonControls>();
        var titleObject = new GameObject("DeviceTitle", typeof(RectTransform), typeof(Text));
        var title = titleObject.GetComponent<Text>();
        title.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        try
        {
            session.BeginScenario(scenario);
            session.NetworkState.GetOrCreateDevice("Rack:Rack01:U01", EquipmentCategory.Switch, "Original").Hostname = "Renamed";
            typeof(TssDeviceFirstPersonControls).GetField("deviceTitleText", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(controls, title);
            typeof(TssDeviceFirstPersonControls).GetField("_cachedContext", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(controls, new TssDeviceSessionController.DeviceContext
                {
                    Key = "Rack:Rack01:U01",
                    DeviceName = "Original",
                    Category = EquipmentCategory.Switch
                });

            session.NetworkState.TryGetDevice("Rack:Rack01:U01", out var device);
            device.Hostname = "ChangedByCli";
            session.NotifyNetworkStateChanged();

            Assert.AreEqual("ChangedByCli (Switch)", title.text);
        }
        finally
        {
            Object.DestroyImmediate(titleObject);
            Object.DestroyImmediate(controlsObject);
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void EndpointBindingUsesExactSuffixOnly()
    {
        var root = new GameObject("Root");
        var exact = new GameObject("Exact").AddComponent<TssPortEndpoint>();
        exact.Configure("Device:GE01", new EquipmentInterface { name = "GE01", label = "GE0/1" });
        var partial = new GameObject("Partial").AddComponent<TssPortEndpoint>();
        partial.Configure("Device:GE010", new EquipmentInterface { name = "GE010", label = "GE0/10" });
        exact.transform.SetParent(root.transform);
        partial.transform.SetParent(root.transform);

        try
        {
            var endpoints = root.GetComponentsInChildren<TssPortEndpoint>(true);
            Assert.AreSame(exact, TssPortEndpointBinder.FindMatchingEndpoint(endpoints, null, "GE01"));
            Assert.IsNull(TssPortEndpointBinder.FindMatchingEndpoint(endpoints, null, "E01"));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void MonitorLayerStatesKeepIncompleteTextureSetsOnLegacyScreens()
    {
        var go = new GameObject("Monitor");
        var renderer = go.AddComponent<MeshRenderer>();
        var rotator = go.AddComponent<MonitorTextureRotator>();
        var serialized = new UnityEditor.SerializedObject(rotator);
        serialized.FindProperty("targetRenderer").objectReferenceValue = renderer;
        serialized.FindProperty("screens").arraySize = 1;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        try
        {
            rotator.SetLayerStates(true, true, true);
            var screens = serialized.FindProperty("screens");
            Assert.AreEqual(1, screens.arraySize);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
    [Test]
    public void NetworkProfileIsDeterministicAndUsesUniqueVlans()
    {
        var config = new NetworkScenarioConfig();
        var first = TssNetworkRunProfile.Create(12345, config);
        var second = TssNetworkRunProfile.Create(12345, config);

        Assert.AreEqual(first.ManagementVlan, second.ManagementVlan);
        Assert.AreEqual(first.WanCustomerAddress, second.WanCustomerAddress);
        Assert.AreEqual(first.EnableSecret, second.EnableSecret);
        Assert.AreEqual(5, new System.Collections.Generic.HashSet<int>
        {
            first.ManagementVlan, first.ReceptionVlan, first.DataVlan, first.NativeVlan, first.DeadVlan
        }.Count);
    }

    [Test]
    public void PlayerSeedNormalizesIdentityAndProducesStableDistinctProfiles()
    {
        Assert.IsTrue(TssScenarioLaunchState.TryCreateStudentId("  Smith ", " 17 ", out var firstId));
        Assert.IsTrue(TssScenarioLaunchState.TryCreateStudentId("smith", "17", out var normalizedId));
        Assert.IsFalse(TssScenarioLaunchState.TryCreateStudentId("Smith", "0", out _));

        var first = TssNetworkRunProfile.Create(TssNetworkRunProfile.DeriveSeed(firstId, "BALANCED_12_PIECE_LAB"), new NetworkScenarioConfig(), firstId);
        var repeat = TssNetworkRunProfile.Create(TssNetworkRunProfile.DeriveSeed(normalizedId, "balanced_12_piece_lab"), new NetworkScenarioConfig(), normalizedId);
        var different = TssNetworkRunProfile.Create(TssNetworkRunProfile.DeriveSeed("JONES-17", "BALANCED_12_PIECE_LAB"), new NetworkScenarioConfig(), "JONES-17");

        Assert.AreEqual("SMITH-17", firstId);
        Assert.AreEqual(first.Seed, repeat.Seed);
        Assert.AreEqual(first.Ssid, repeat.Ssid);
        Assert.AreNotEqual(first.Seed, different.Seed);
        Assert.AreEqual(888, first.DeadVlan);
        CollectionAssert.AllItemsAreUnique(new[] { first.ManagementVlan, first.ReceptionVlan, first.DataVlan, first.NativeVlan });
        foreach (var vlan in new[] { first.ManagementVlan, first.ReceptionVlan, first.DataVlan, first.NativeVlan })
            Assert.IsTrue(vlan >= 10 && vlan <= 390 && vlan % 10 == 0, "VLAN must be a ten from 10 through 390.");
        StringAssert.StartsWith("192.168.", first.ManagementNetwork);
        StringAssert.StartsWith("10.", first.WanNetwork);
        Assert.AreEqual(first.ReceptionNetwork + ".50", first.ApManagementAddress);
    }

    [Test]
    public void BalancedScenarioAuthorsEveryNetworkScenarioList()
    {
        var scenario = UnityEditor.AssetDatabase.LoadAssetAtPath<TssScenarioDefinition>("Assets/Data/TSS/Scenarios/Balanced_12_Piece_Lab.asset");

        Assert.IsNotNull(scenario);
        Assert.IsNotNull(scenario.networkScenario);
        Assert.IsNotEmpty(scenario.networkScenario.endpointAliases);
        Assert.IsNotEmpty(scenario.networkScenario.roleBindings);
        Assert.IsNotEmpty(scenario.networkScenario.requiredPorts);
        Assert.IsNotEmpty(scenario.networkScenario.evidenceRequirements);

        var profile = TssNetworkRunProfile.Create(scenario.networkScenario.profileSeed, scenario.networkScenario);
        Assert.IsNotEmpty(profile.EndpointAliases);
        Assert.IsNotEmpty(profile.RoleBindings);
        Assert.IsNotEmpty(profile.RequiredPorts);
        Assert.IsNotEmpty(profile.EvidenceRequirements);
        Assert.AreEqual(profile.EndpointAddresses["IT1"], new TssNetworkSessionState(profile).GetOrCreateEndpoint("Endpoint:IT1", "IT1").Address);
    }

    [Test]
    // Capstone placement contract.
    public void BalancedScenarioIncludesGuestLoungePlacements()
    {
        var scenario = UnityEditor.AssetDatabase.LoadAssetAtPath<TssScenarioDefinition>("Assets/Data/TSS/Scenarios/Balanced_12_Piece_Lab.asset");

        Assert.IsNotNull(scenario);
        Assert.IsTrue(System.Array.Exists(scenario.expectedEndpointPlacements, x => x.stationId == "LobbyTable01" && x.category == EquipmentCategory.AccessPoint && x.requiredName == "AP-1"));
        Assert.IsTrue(System.Array.Exists(scenario.expectedEndpointPlacements, x => x.stationId == "LobbyTable01" && x.category == EquipmentCategory.Laptop && x.requiredName == "TestLaptop"));
    }

    [Test]
    public void NetworkStateRemovesDeviceByStableKey()
    {
        var state = new TssNetworkSessionState(TssNetworkRunProfile.Create(1, new NetworkScenarioConfig()));
        state.GetOrCreateDevice("Rack:Rack01:U35", EquipmentCategory.Switch, "AN-1");
        state.RemoveDevice("Rack:Rack01:U35");

        Assert.IsFalse(state.TryGetDevice("Rack:Rack01:U35", out _));
    }

    [Test]
    public void NetworkResetClearsEvidenceAndCheckpoints()
    {
        var state = new TssNetworkSessionState(TssNetworkRunProfile.Create(2, new NetworkScenarioConfig()));
        state.Evidence.Add("show vlan brief");
        state.SaveCheckpoint("before");

        state.Clear();

        Assert.IsEmpty(state.Evidence);
        Assert.IsEmpty(state.Checkpoints);
    }

    [Test]
    public void WorkPackageReportsNeutralStructuredCategoryWithoutAnswerData()
    {
        var profile = TssNetworkRunProfile.Create(3, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
        state.GetOrCreateDevice("AN2", EquipmentCategory.Switch, "AN-2");

        var result = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2();

        Assert.IsFalse(result.Complete);
        Assert.IsTrue(result.UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Hardening"));
        StringAssert.DoesNotContain(profile.ManagementVlan.ToString(), string.Join(" ", result.UnmetConditions));
        StringAssert.DoesNotContain(profile.EnableSecret, string.Join(" ", result.UnmetConditions));
    }

    [Test]
    public void SuspendedDeadVlanIsAcceptedAndUnusedPortsAreEvaluated()
    {
        var profile = TssNetworkRunProfile.Create(5, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var an1 = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
        var an2 = state.GetOrCreateDevice("AN2", EquipmentCategory.Switch, "AN-2");
        an1.Vlans[profile.ManagementVlan] = profile.ManagementVlanName;
        an1.Vlans[profile.ReceptionVlan] = profile.ReceptionVlanName;
        an1.Vlans[profile.DataVlan] = profile.DataVlanName;
        an1.Vlans[profile.NativeVlan] = profile.NativeVlanName;
        an1.Vlans[profile.DeadVlan] = profile.DeadVlanName + " (suspended)";

        for (var port = 7; port <= 24; port++)
            an1.Interfaces["Fa0/" + port] = new NetworkInterfaceState { Name = "Fa0/" + port, AccessVlan = profile.DeadVlan, AdminUp = false };
        for (var port = 5; port <= 24; port++)
            an2.Interfaces["Fa0/" + port] = new NetworkInterfaceState { Name = "Fa0/" + port, AccessVlan = profile.DeadVlan, AdminUp = false };

        var result = new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2();

        Assert.IsFalse(result.UnmetCategories.Exists(x => x.Id == "WP2.AN-1.Vlans"));
        Assert.IsFalse(result.UnmetCategories.Exists(x => x.Id == "WP2.UnusedPorts:AN-1"));
        Assert.IsFalse(result.UnmetCategories.Exists(x => x.Id == "WP2.UnusedPorts:AN-2"));
    }

    [Test]
    public void ProviderAliasRecordsEndpointEvidence()
    {
        var config = new NetworkScenarioConfig
        {
            evidenceRequirements = new[]
            {
                new NetworkEvidenceRequirement { evidenceId = "IT1-provider", command = "ping provider" }
            }
        };
        var profile = TssNetworkRunProfile.Create(6, config);
        var state = new TssNetworkSessionState(profile);
        var endpoint = state.GetOrCreateEndpoint("IT1", "IT1");
        endpoint.Layer1Connected = endpoint.Layer2Connected = true;

        var result = new TssEndpointCommandProcessor(state).Execute(endpoint.Key, "ping provider");

        Assert.IsTrue(result.Accepted);
        Assert.IsTrue(endpoint.Evidence.Contains("IT1-provider"));
    }

    [Test]
    public void WirelessStateBackedWorkPackageCompletesAfterLeaseDiagnosticsAndPage()
    {
        var profile = TssNetworkRunProfile.Create(8, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var laptop = state.GetOrCreateEndpoint("laptop", "TestLaptop", EquipmentCategory.Laptop);
        Assert.IsFalse(state.TryLoadRedWolfPage(laptop.Key, out _));
        Assert.IsFalse(laptop.Evidence.Contains(profile.RedWolfEvidenceId));
        state.SetAccessPointUplink(true);
        state.AccessPoint.Configured = true;
        var accessSwitch = state.GetOrCreateDevice("switch", EquipmentCategory.Switch, "AN-1");
        accessSwitch.Vlans[profile.ReceptionVlan] = profile.ReceptionVlanName;
        accessSwitch.Interfaces["Fa0/7"] = new NetworkInterfaceState { Name = "Fa0/7", AdminUp = true, CarrierUp = true, AccessVlan = profile.ReceptionVlan };
        accessSwitch.Interfaces["Fa0/6"] = new NetworkInterfaceState { Name = "Fa0/6", AdminUp = true, CarrierUp = true, IsTrunk = true, NativeVlan = profile.NativeVlan, AllowedVlans = new System.Collections.Generic.HashSet<int> { profile.ManagementVlan, profile.ReceptionVlan, profile.DataVlan } };
        var router = state.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1");
        router.Interfaces["Fa0/1"] = new NetworkInterfaceState { Name = "Fa0/1", AdminUp = true, CarrierUp = true, Address = profile.WanCustomerAddress, Mask = "255.255.255.252" };
        router.Routes.Add(new NetworkRouteState { Network = "0.0.0.0", Mask = "0.0.0.0", NextHop = profile.WanProviderAddress });
        state.SetProviderDemarcConnected(true);

        Assert.IsTrue(state.TryAssociateWirelessClient(laptop.Key, profile.Ssid, profile.WifiPassphrase, out _));
        Assert.IsTrue(new TssEndpointCommandProcessor(state).TryApply(laptop.Key, true, string.Empty, string.Empty, string.Empty, string.Empty, out _));
        var commands = new TssEndpointCommandProcessor(state);
        commands.Execute(laptop.Key, "ipconfig");
        Assert.IsTrue(commands.Execute(laptop.Key, "ping provider").Accepted);
        Assert.IsTrue(state.TryLoadRedWolfPage(laptop.Key, out _));

        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer4().Complete);
    }

    [Test]
    public void EndpointDiagnosticsUseAuthoritativeReachability()
    {
        var profile = TssNetworkRunProfile.Create(7, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var endpoint = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        endpoint.Layer1Connected = true;
        endpoint.Layer2Connected = true;

        var result = new TssNetworkReachabilityEvaluator(state).Evaluate("Endpoint:IT1", profile.ManagementNetwork + ".1");

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, result.FailedLayer);
    }

    [Test]
    public void ReachabilityReturnsLowestBrokenLayerAndNeutralFaults()
    {
        var profile = TssNetworkRunProfile.Create(7, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var endpoint = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        var evaluator = new TssNetworkReachabilityEvaluator(state);

        var physical = evaluator.Evaluate(endpoint.Key, profile.ManagementNetwork + ".1");
        Assert.AreEqual(1, physical.FailedLayer);
        Assert.AreEqual(TssReachabilityFaultCategory.PhysicalPathUnavailable, physical.FaultCategory);

        endpoint.Layer1Connected = true;
        var switching = evaluator.Evaluate(endpoint.Key, profile.ManagementNetwork + ".1");
        Assert.AreEqual(2, switching.FailedLayer);
        Assert.AreEqual(TssReachabilityFaultCategory.VlanNotCarried, switching.FaultCategory);

        endpoint.Layer2Connected = true;
        endpoint.Gateway = "10.255.255.1";
        var routing = evaluator.Evaluate(endpoint.Key, profile.ManagementNetwork + ".1");
        Assert.AreEqual(3, routing.FailedLayer);
        Assert.AreEqual(TssReachabilityFaultCategory.GatewayUnavailable, routing.FaultCategory);
        StringAssert.DoesNotContain(profile.ManagementNetwork, routing.Diagnostic);
    }

    [Test]
    public void UnknownValidDestinationTimesOutAtLayer3()
    {
        var profile = TssNetworkRunProfile.Create(7, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var endpoint = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        endpoint.Layer1Connected = true;
        endpoint.Layer2Connected = true;

        var result = new TssNetworkReachabilityEvaluator(state).Evaluate(endpoint.Key, "192.0.2.10");

        Assert.AreEqual(3, result.FailedLayer);
        Assert.AreEqual(TssReachabilityFaultCategory.DestinationUnavailable, result.FaultCategory);
        Assert.IsFalse(result.Success);
    }

    [Test]
    public void ScenarioEndpointAddressDoesNotReplyWithoutInstalledConfiguredEndpoint()
    {
        var profile = TssNetworkRunProfile.Create(7, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var source = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        source.Address = profile.EndpointAddresses["IT1"];
        source.Mask = "255.255.255.0";
        source.Gateway = profile.ManagementNetwork + ".1";
        source.Layer1Connected = source.Layer2Connected = true;
        var expectedTarget = profile.EndpointAddresses["IT2"];
        var evaluator = new TssNetworkReachabilityEvaluator(state);

        var endpointPing = evaluator.Evaluate(source.Key, expectedTarget);
        Assert.IsFalse(endpointPing.Success);
        Assert.AreEqual(TssReachabilityFaultCategory.DestinationUnavailable, endpointPing.FaultCategory);

        state.GetOrCreateDevice("AN-1", EquipmentCategory.Switch, "AN-1");
        var devicePing = evaluator.EvaluateDevice("AN-1", expectedTarget);
        Assert.IsFalse(devicePing.Success);
        Assert.AreEqual(TssReachabilityFaultCategory.DestinationUnavailable, devicePing.FaultCategory);
    }

    [Test]
    public void DevicePingUsesLayer3StateForRouterAndSwitch()
    {
        var sessionObject = new GameObject("DevicePingSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };

        try
        {
            session.BeginScenario(scenario);
            var network = session.NetworkState;
            var profile = network.Profile;
            var router = network.GetOrCreateDevice("router", EquipmentCategory.Router, "CN-1");
            router.Interfaces["Fa0/0"] = new NetworkInterfaceState { Name = "Fa0/0", AdminUp = true, CarrierUp = true };
            router.Interfaces["Fa0/0." + profile.ManagementVlan] = new NetworkInterfaceState
            {
                Name = "Fa0/0." + profile.ManagementVlan,
                AdminUp = true,
                CarrierUp = true,
                Address = profile.ManagementNetwork + ".1",
                Mask = "255.255.255.0",
                Dot1qVlan = profile.ManagementVlan
            };

            var accessSwitch = network.GetOrCreateDevice("access", EquipmentCategory.Switch, "AN-1");
            accessSwitch.Vlans[profile.ManagementVlan] = profile.ManagementVlanName;
            accessSwitch.Interfaces["Fa0/2"] = new NetworkInterfaceState
            {
                Name = "Fa0/2", AdminUp = true, CarrierUp = true, AccessVlan = profile.ManagementVlan
            };
            var trunk = new NetworkInterfaceState
            {
                Name = "Fa0/6", AdminUp = true, CarrierUp = true, IsTrunk = true, NativeVlan = profile.NativeVlan
            };
            trunk.AllowedVlans.Add(profile.ManagementVlan);
            trunk.AllowedVlans.Add(profile.ReceptionVlan);
            trunk.AllowedVlans.Add(profile.DataVlan);
            accessSwitch.Interfaces["Fa0/6"] = trunk;
            accessSwitch.Svis[1] = new NetworkInterfaceState
            {
                Name = "Vlan1", AdminUp = true, Address = profile.ManagementNetwork + ".2", Mask = "255.255.255.0"
            };

            var endpoint = network.GetOrCreateEndpoint("IT1", "IT1");
            endpoint.Address = profile.ManagementNetwork + ".11";
            endpoint.Mask = "255.255.255.0";
            endpoint.Gateway = profile.ManagementNetwork + ".1";
            endpoint.Layer1Connected = true;
            endpoint.Layer2Connected = true;

            var target = endpoint.Address;
            var routerPing = new TssCliCommandProcessor(session, "router", EquipmentCategory.Router, "CN-1").Execute("ping " + target);
            var switchPing = new TssCliCommandProcessor(session, "access", EquipmentCategory.Switch, "AN-1").Execute("ping " + target);
            StringAssert.Contains("Success rate is 100 percent", routerPing.Output);
            StringAssert.Contains("Success rate is 100 percent", switchPing.Output);

            router.Interfaces["Fa0/0"].AdminUp = false;
            var failedPing = new TssCliCommandProcessor(session, "router", EquipmentCategory.Router, "CN-1").Execute("ping " + target);
            StringAssert.Contains("Success rate is 0 percent", failedPing.Output);
            StringAssert.Contains("operational Layer 3 interface", failedPing.Output);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void SwitchManagementSvisPingDirectlyAcrossTrunk()
    {
        var profile = TssNetworkRunProfile.Create(8, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var an1 = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
        var an2 = state.GetOrCreateDevice("AN2", EquipmentCategory.Switch, "AN-2");
        foreach (var device in new[] { an1, an2 })
        {
            device.Svis[1].AdminUp = false;
            device.DefaultGateway = profile.ManagementNetwork + ".1";
            device.Vlans[profile.ManagementVlan] = profile.ManagementVlanName;
            device.Interfaces["Fa0/1"] = new NetworkInterfaceState
            {
                Name = "Fa0/1", AdminUp = true, CarrierUp = true, IsTrunk = true,
                NativeVlan = profile.NativeVlan,
                AllowedVlans = new System.Collections.Generic.HashSet<int> { profile.ManagementVlan }
            };
        }
        an1.Svis[profile.ManagementVlan] = new NetworkInterfaceState { Name = "Vlan" + profile.ManagementVlan, AdminUp = true, Address = profile.ManagementNetwork + ".2", Mask = "255.255.255.0" };
        an2.Svis[profile.ManagementVlan] = new NetworkInterfaceState { Name = "Vlan" + profile.ManagementVlan, AdminUp = true, Address = profile.ManagementNetwork + ".3", Mask = "255.255.255.0" };

        var evaluator = new TssNetworkReachabilityEvaluator(state);
        Assert.IsTrue(evaluator.EvaluateDevice(an1.Key, an2.Svis[profile.ManagementVlan].Address).Success);
        Assert.IsTrue(evaluator.EvaluateDevice(an2.Key, an1.Svis[profile.ManagementVlan].Address).Success);
        Assert.IsTrue(new TssNetworkWorkPackageEvaluator(state).EvaluateLayer2().IsComplete("WP2.AN-2.ManagementSvi"));

        an2.Interfaces["Fa0/1"].AllowedVlans.Clear();
        Assert.IsFalse(evaluator.EvaluateDevice(an1.Key, an2.Svis[profile.ManagementVlan].Address).Success);
    }

    [Test]
    public void ManagementEndpointsAndSwitchesPingLocallyWithoutRouter()
    {
        var profile = TssNetworkRunProfile.Create(8, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var an1 = state.GetOrCreateDevice("AN1", EquipmentCategory.Switch, "AN-1");
        var an2 = state.GetOrCreateDevice("AN2", EquipmentCategory.Switch, "AN-2");
        foreach (var device in new[] { an1, an2 })
        {
            device.Vlans[profile.ManagementVlan] = profile.ManagementVlanName;
            device.Interfaces["Fa0/1"] = new NetworkInterfaceState
            {
                Name = "Fa0/1", AdminUp = true, CarrierUp = true, IsTrunk = true,
                NativeVlan = profile.NativeVlan,
                AllowedVlans = new System.Collections.Generic.HashSet<int> { profile.ManagementVlan }
            };
        }
        an1.Svis[profile.ManagementVlan] = new NetworkInterfaceState { Name = "Vlan" + profile.ManagementVlan, AdminUp = true, Address = profile.ManagementNetwork + ".2", Mask = "255.255.255.0" };
        an2.Svis[profile.ManagementVlan] = new NetworkInterfaceState { Name = "Vlan" + profile.ManagementVlan, AdminUp = true, Address = profile.ManagementNetwork + ".3", Mask = "255.255.255.0" };
        an1.Interfaces["Fa0/2"] = new NetworkInterfaceState { Name = "Fa0/2", AdminUp = true, CarrierUp = true, AccessVlan = profile.ManagementVlan };
        an1.Interfaces["Fa0/5"] = new NetworkInterfaceState { Name = "Fa0/5", AdminUp = true, CarrierUp = true, AccessVlan = profile.ManagementVlan };
        an1.Interfaces["Fa0/6"] = new NetworkInterfaceState { Name = "Fa0/6", AdminUp = true, CarrierUp = false, IsTrunk = true };
        var it1 = state.GetOrCreateEndpoint("IT1", "IT1");
        var it2 = state.GetOrCreateEndpoint("IT2", "IT2");
        it1.Address = profile.ManagementNetwork + ".11"; it1.Mask = "255.255.255.0"; it1.Layer1Connected = it1.Layer2Connected = true;
        it2.Address = profile.ManagementNetwork + ".12"; it2.Mask = "255.255.255.0"; it2.Layer1Connected = it2.Layer2Connected = true;
        var evaluator = new TssNetworkReachabilityEvaluator(state);

        foreach (var endpoint in new[] { it1, it2 })
        {
            Assert.IsTrue(evaluator.Evaluate(endpoint.Key, endpoint.Address).Success);
            Assert.IsTrue(evaluator.Evaluate(endpoint.Key, an1.Svis[profile.ManagementVlan].Address).Success);
            Assert.IsTrue(evaluator.Evaluate(endpoint.Key, an2.Svis[profile.ManagementVlan].Address).Success);
            Assert.IsTrue(evaluator.EvaluateDevice(an1.Key, endpoint.Address).Success);
            Assert.IsTrue(evaluator.EvaluateDevice(an2.Key, endpoint.Address).Success);
        }
        Assert.IsTrue(evaluator.Evaluate(it1.Key, it2.Address).Success);
        Assert.IsTrue(evaluator.Evaluate(it2.Key, it1.Address).Success);
        it1.Gateway = profile.ManagementNetwork + ".1";
        Assert.AreEqual(3, evaluator.Evaluate(it1.Key, it1.Gateway).FailedLayer);
        Assert.IsFalse(evaluator.Evaluate(it1.Key, profile.WanProviderAddress).Success);
        Assert.AreEqual(TssReachabilityFaultCategory.DestinationUnavailable, evaluator.Evaluate(it1.Key, "192.0.2.10").FaultCategory);

        it2.Layer1Connected = false;
        Assert.AreEqual(1, evaluator.Evaluate(it1.Key, it2.Address).FailedLayer);
        Assert.IsTrue(evaluator.Evaluate(it2.Key, it2.Address).Success);
        it2.Layer1Connected = true;
        an1.Interfaces["Fa0/5"].AccessVlan = profile.DataVlan;
        Assert.AreEqual(2, evaluator.Evaluate(it1.Key, it2.Address).FailedLayer);
        an1.Interfaces["Fa0/5"].AccessVlan = profile.ManagementVlan;
        an2.Interfaces["Fa0/1"].AllowedVlans.Clear();
        Assert.AreEqual(2, evaluator.Evaluate(it1.Key, an2.Svis[profile.ManagementVlan].Address).FailedLayer);
    }

    [Test]
    public void EndpointApplyRejectsInvalidCandidateAtomically()
    {
        var profile = TssNetworkRunProfile.Create(8, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var endpoint = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        var originalAddress = endpoint.Address;
        var originalMask = endpoint.Mask;
        var originalGateway = endpoint.Gateway;
        var originalDns = endpoint.Dns;

        var applied = new TssEndpointCommandProcessor(state).TryApply("Endpoint:IT1", false, "999.1.1.1", "255.255.255.0", endpoint.Gateway, "8.8.8.8", out _);

        Assert.IsFalse(applied);
        Assert.AreEqual(originalAddress, endpoint.Address);
        Assert.AreEqual(originalMask, endpoint.Mask);
        Assert.AreEqual(originalGateway, endpoint.Gateway);
        Assert.AreEqual(originalDns, endpoint.Dns);
        Assert.IsFalse(state.Evidence.Contains("Endpoint:IT1:apply"));
    }

    [Test]
    public void EndpointApplyCommitsValidButWrongGatewayAndReachabilityReportsLayer3()
    {
        var profile = TssNetworkRunProfile.Create(8, new NetworkScenarioConfig());
        var state = new TssNetworkSessionState(profile);
        var endpoint = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        endpoint.Layer1Connected = true;
        endpoint.Layer2Connected = true;

        endpoint.Address = profile.EndpointAddresses["IT1"];
        endpoint.Mask = "255.255.255.0";
        Assert.IsTrue(new TssEndpointCommandProcessor(state).TryApply(endpoint.Key, false, endpoint.Address, endpoint.Mask, "10.255.255.1", endpoint.Dns, out _));
        Assert.AreEqual("10.255.255.1", endpoint.Gateway);
        Assert.AreEqual(3, new TssNetworkReachabilityEvaluator(state).Evaluate(endpoint.Key, profile.ManagementNetwork + ".1").FailedLayer);
    }

    [Test]
    public void EndpointCommandsNormalizeWhitespaceAndDoNotMutateOnUnsupportedInput()
    {
        var state = new TssNetworkSessionState(TssNetworkRunProfile.Create(9, new NetworkScenarioConfig()));
        var endpoint = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        var address = endpoint.Address;

        var result = new TssEndpointCommandProcessor(state).Execute(endpoint.Key, "  unsupported   command ");

        Assert.IsFalse(result.Accepted);
        Assert.AreEqual(address, endpoint.Address);
    }

    [Test]
    public void PrinterTestPageRequiresRecordedWorkstationReachability()
    {
        var state = new TssNetworkSessionState(TssNetworkRunProfile.Create(10, new NetworkScenarioConfig()));
        var workstation = state.GetOrCreateEndpoint("Endpoint:IT1", "IT1");
        var printer = state.GetOrCreateEndpoint("Endpoint:Printer", "Reception2");
        workstation.Layer1Connected = workstation.Layer2Connected = true;
        printer.Layer1Connected = printer.Layer2Connected = true;

        Assert.IsFalse(state.TryPrintTestPage(printer.Key, "Endpoint:Unknown", out _));
        Assert.IsFalse(printer.LastPrintSucceeded);
        Assert.IsTrue(state.TryPrintTestPage(printer.Key, workstation.Key, out _));
        Assert.IsTrue(printer.LastPrintSucceeded);
        Assert.AreEqual(workstation.Key, printer.LastPrintSourceKey);
    }

    [Test]
    public void EquipmentCategoriesClassifyCorrectly()
    {
        var switchState = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "CoreSwitch");
        var routerState = new TssDeviceLogicalState("r1", EquipmentCategory.Router, "EdgeRouter");
        var pcState = new TssDeviceLogicalState("pc1", EquipmentCategory.DesktopPc, "Desktop01");
        var serverState = new TssDeviceLogicalState("srv1", EquipmentCategory.Server, "MainServer");
        var printerState = new TssDeviceLogicalState("prn1", EquipmentCategory.Printer, "FloorPrinter");

        Assert.IsTrue(switchState.IsSwitchOrRouter);
        Assert.IsFalse(switchState.IsDesktopSessionType);

        Assert.IsTrue(routerState.IsSwitchOrRouter);
        Assert.IsFalse(routerState.IsDesktopSessionType);

        Assert.IsTrue(pcState.IsDesktopSessionType);
        Assert.IsFalse(pcState.IsSwitchOrRouter);

        Assert.IsTrue(serverState.IsDesktopSessionType);
        Assert.IsFalse(serverState.IsSwitchOrRouter);

        Assert.IsTrue(printerState.IsDesktopSessionType);
        Assert.IsFalse(printerState.IsSwitchOrRouter);
    }

    [Test]
    public void DefaultLogicalLayerSettingsAssignedProperly()
    {
        var routerState = new TssDeviceLogicalState("r1", EquipmentCategory.Router, "Router01");
        Assert.AreEqual(string.Empty, routerState.IpAddress);
        Assert.AreEqual(string.Empty, routerState.DefaultGateway);
        Assert.IsFalse(routerState.UseDhcp);

        var switchState = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "Switch01");
        Assert.AreEqual(string.Empty, switchState.IpAddress);
        Assert.AreEqual(string.Empty, switchState.SubnetMask);
        Assert.AreEqual(string.Empty, switchState.DefaultGateway);
        Assert.IsFalse(switchState.UseDhcp);

        var pcState = new TssDeviceLogicalState("pc1", EquipmentCategory.DesktopPc, "PC01");
        Assert.AreEqual(string.Empty, pcState.IpAddress);
        Assert.IsFalse(pcState.UseDhcp);

        var serverState = new TssDeviceLogicalState("srv1", EquipmentCategory.Server, "SRV01");
        Assert.AreEqual(string.Empty, serverState.IpAddress);
        Assert.IsFalse(serverState.UseDhcp);

        var printerState = new TssDeviceLogicalState("prn1", EquipmentCategory.Printer, "PRN01");
        Assert.AreEqual(string.Empty, printerState.IpAddress);
        Assert.IsFalse(printerState.UseDhcp);
    }

    [Test]
    public void PhysicalConnectivityPopulatesLogicalInterfaces()
    {
        var state = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "Switch01");

        var root = new GameObject("DeviceRoot");
        var p1 = new GameObject("Port1").AddComponent<TssPortEndpoint>();
        p1.Configure("Switch01:Fa01", new EquipmentInterface { name = "Fa01", label = "Fa0/1" });
        var p2 = new GameObject("Port2").AddComponent<TssPortEndpoint>();
        p2.Configure("Switch01:Fa02", new EquipmentInterface { name = "Fa02", label = "Fa0/2" });

        try
        {
            state.RefreshPhysicalConnectivity(new[] { p1, p2 }, null);
            Assert.AreEqual(2, state.Interfaces.Count);
            Assert.AreEqual("Fa0/1", state.Interfaces[0].InterfaceName);
            Assert.AreEqual("Switch01:Fa01", state.Interfaces[0].EndpointId);
            Assert.IsFalse(state.Interfaces[0].IsPhysicalLinkUp);
            Assert.AreEqual(1, state.Interfaces[0].VlanId);
            Assert.AreEqual("Access", state.Interfaces[0].PortMode);
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(p1.gameObject);
            Object.DestroyImmediate(p2.gameObject);
        }
    }

    [Test]
    public void TerminalSessionPresenterExecutesCommands()
    {
        var go = new GameObject("TerminalPresenter", typeof(RectTransform), typeof(TssTerminalSessionPresenter));
        var pres = go.GetComponent<TssTerminalSessionPresenter>();

        var textGo = new GameObject("Output", typeof(RectTransform), typeof(Text));
        textGo.transform.SetParent(go.transform);
        var outputText = textGo.GetComponent<Text>();
        outputText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var promptGo = new GameObject("Prompt", typeof(RectTransform), typeof(Text));
        promptGo.transform.SetParent(go.transform);
        var promptText = promptGo.GetComponent<Text>();

        var inputGo = new GameObject("Input", typeof(RectTransform), typeof(InputField));
        inputGo.transform.SetParent(go.transform);
        var input = inputGo.GetComponent<InputField>();

        var ser = new UnityEditor.SerializedObject(pres);
        ser.FindProperty("consoleOutputText").objectReferenceValue = outputText;
        ser.FindProperty("promptText").objectReferenceValue = promptText;
        ser.FindProperty("commandInput").objectReferenceValue = input;
        ser.ApplyModifiedPropertiesWithoutUndo();

        var state = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "TestSwitch");
        pres.Initialize(state, null, null);

        Assert.IsTrue(outputText.text.Contains("TestSwitch"));
        Assert.AreEqual("TestSwitch> ", promptText.text);
        Assert.IsFalse(input.gameObject.activeSelf);
        typeof(TssTerminalSessionPresenter).GetMethod("StartTerminalSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pres, null);
        Assert.IsTrue(input.gameObject.activeSelf);

        // enable -> PrivilegedExec
        pres.ExecuteCommand("enable");
        Assert.AreEqual(CiscoCliMode.PrivilegedExec, pres.CliMode);
        Assert.AreEqual("TestSwitch# ", promptText.text);

        // conf t -> GlobalConfig
        pres.ExecuteCommand("configure terminal");
        Assert.AreEqual(CiscoCliMode.GlobalConfig, pres.CliMode);
        Assert.AreEqual("TestSwitch(config)# ", promptText.text);

        // interface -> InterfaceConfig
        pres.ExecuteCommand("interface FastEthernet0/1");
        Assert.AreEqual(CiscoCliMode.InterfaceConfig, pres.CliMode);
        Assert.AreEqual("TestSwitch(config-if)# ", promptText.text);

        // exit -> back to GlobalConfig
        pres.ExecuteCommand("exit");
        Assert.AreEqual(CiscoCliMode.GlobalConfig, pres.CliMode);
        Assert.AreEqual("TestSwitch(config)# ", promptText.text);

        // exit -> back to PrivilegedExec
        pres.ExecuteCommand("exit");
        Assert.AreEqual(CiscoCliMode.PrivilegedExec, pres.CliMode);
        Assert.AreEqual("TestSwitch# ", promptText.text);

        // Commands output test
        pres.ExecuteCommand("show ip interface brief");
        Assert.IsTrue(outputText.text.Contains("show ip interface brief"));

        pres.ExecuteCommand("show mac address-table");
        Assert.IsTrue(outputText.text.Contains("Mac Address Table"));

        pres.ExecuteCommand("show vlan brief");
        Assert.IsTrue(outputText.text.Contains("default"));

        Object.DestroyImmediate(go);
    }

    [Test]
    public void TerminalSessionShowsMotdBeforeActivatingCliInput()
    {
        var sessionObject = new GameObject("TerminalStartupSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        var go = new GameObject("TerminalMotdPresenter", typeof(RectTransform), typeof(TssTerminalSessionPresenter));
        try
        {
            typeof(TssTrainingSession).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
            session.BeginScenario(scenario);
            var cli = new TssCliCommandProcessor(session, "sw1", EquipmentCategory.Switch, "TestSwitch");
            cli.Device.Motd = "AUTHORIZED ACCESS";

            var pres = go.GetComponent<TssTerminalSessionPresenter>();
            var outputGo = new GameObject("Output", typeof(RectTransform), typeof(Text));
            outputGo.transform.SetParent(go.transform);
            var output = outputGo.GetComponent<Text>();
            output.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var promptGo = new GameObject("Prompt", typeof(RectTransform), typeof(Text));
            promptGo.transform.SetParent(go.transform);
            var prompt = promptGo.GetComponent<Text>();
            var inputGo = new GameObject("Input", typeof(RectTransform), typeof(InputField));
            inputGo.transform.SetParent(go.transform);
            var input = inputGo.GetComponent<InputField>();

            var serialized = new UnityEditor.SerializedObject(pres);
            serialized.FindProperty("consoleOutputText").objectReferenceValue = output;
            serialized.FindProperty("promptText").objectReferenceValue = prompt;
            serialized.FindProperty("commandInput").objectReferenceValue = input;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var state = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "TestSwitch");
            pres.Initialize(state, null, null, "sw1");
            Assert.IsFalse(input.gameObject.activeSelf);
            StringAssert.Contains("Press RETURN to get started!", output.text);
            StringAssert.DoesNotContain("AUTHORIZED ACCESS", output.text);

            typeof(TssTerminalSessionPresenter).GetMethod("StartTerminalSession", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pres, null);
            Assert.IsTrue(input.gameObject.activeSelf);
            StringAssert.Contains("AUTHORIZED ACCESS", output.text);
            Assert.AreEqual("TestSwitch> ", prompt.text);
        }
        finally
        {
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void TerminalSessionHistorySupportsDraftAndDownToBlank()
    {
        var go = new GameObject("TerminalHistoryPresenter", typeof(RectTransform), typeof(TssTerminalSessionPresenter));
        var pres = go.GetComponent<TssTerminalSessionPresenter>();

        var outputGo = new GameObject("Output", typeof(RectTransform), typeof(Text));
        outputGo.transform.SetParent(go.transform);
        var output = outputGo.GetComponent<Text>();
        output.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var promptGo = new GameObject("Prompt", typeof(RectTransform), typeof(Text));
        promptGo.transform.SetParent(go.transform);
        var prompt = promptGo.GetComponent<Text>();

        var inputGo = new GameObject("Input", typeof(RectTransform), typeof(InputField));
        inputGo.transform.SetParent(go.transform);
        var input = inputGo.GetComponent<InputField>();

        var serialized = new UnityEditor.SerializedObject(pres);
        serialized.FindProperty("consoleOutputText").objectReferenceValue = output;
        serialized.FindProperty("promptText").objectReferenceValue = prompt;
        serialized.FindProperty("commandInput").objectReferenceValue = input;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        var state = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "TestSwitch");
        pres.Initialize(state, null, null);
        pres.ExecuteCommand("enable");
        pres.ExecuteCommand("show interfaces");

        input.text = "draft command";
        pres.BrowseHistoryUp();
        Assert.AreEqual("show interfaces", input.text);
        pres.BrowseHistoryUp();
        Assert.AreEqual("enable", input.text);
        pres.BrowseHistoryDown();
        Assert.AreEqual("show interfaces", input.text);
        pres.BrowseHistoryDown();
        Assert.AreEqual("draft command", input.text);

        Object.DestroyImmediate(go);
    }

    [Test]
    public void LongShowOutputStartsAtTopAndRequiresMorePages()
    {
        var go = new GameObject("TerminalPagingPresenter", typeof(RectTransform), typeof(TssTerminalSessionPresenter));
        var pres = go.GetComponent<TssTerminalSessionPresenter>();
        var outputGo = new GameObject("Output", typeof(RectTransform), typeof(Text));
        outputGo.transform.SetParent(go.transform);
        var output = outputGo.GetComponent<Text>();
        output.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var promptGo = new GameObject("Prompt", typeof(RectTransform), typeof(Text));
        promptGo.transform.SetParent(go.transform);
        var prompt = promptGo.GetComponent<Text>();
        var inputGo = new GameObject("Input", typeof(RectTransform), typeof(InputField));
        inputGo.transform.SetParent(go.transform);
        var input = inputGo.GetComponent<InputField>();

        var state = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "TestSwitch");
        for (var i = 1; i <= 24; i++)
            state.Interfaces.Add(new TssDeviceLogicalState.InterfaceLogicalRecord { InterfaceName = "Fa0/" + i });

        var serialized = new UnityEditor.SerializedObject(pres);
        serialized.FindProperty("consoleOutputText").objectReferenceValue = output;
        serialized.FindProperty("promptText").objectReferenceValue = prompt;
        serialized.FindProperty("commandInput").objectReferenceValue = input;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        pres.Initialize(state, null, null);
        pres.ExecuteCommand("show interfaces");

        Assert.IsTrue(input.readOnly);
        Assert.IsFalse(input.gameObject.activeSelf);
        Assert.IsFalse(prompt.gameObject.activeSelf);
        StringAssert.Contains("Fa0/1", output.text);
        StringAssert.Contains("--More-- Press SPACE for more --", output.text);
        Assert.IsFalse(output.text.Contains("Fa0/24"));

        pres.ShowMoreOutput();
        Assert.IsTrue(input.readOnly);
        Assert.IsFalse(output.text.Contains("Fa0/24"));

        for (var page = 0; page < 10 && input.readOnly; page++)
            pres.ShowMoreOutput();
        Assert.IsFalse(input.readOnly);
        Assert.IsTrue(input.gameObject.activeSelf);
        Assert.IsTrue(prompt.gameObject.activeSelf);
        StringAssert.Contains("Fa0/24", output.text);
        StringAssert.DoesNotContain("--More-- Press SPACE for more --", output.text);

        Object.DestroyImmediate(go);
    }

    [Test]
    public void ShowCommandHistoryKeepsEachOutputBlockIndependent()
    {
        var go = new GameObject("TerminalShowHistoryPresenter", typeof(RectTransform), typeof(TssTerminalSessionPresenter));
        var pres = go.GetComponent<TssTerminalSessionPresenter>();
        var outputGo = new GameObject("Output", typeof(RectTransform), typeof(Text));
        outputGo.transform.SetParent(go.transform);
        var output = outputGo.GetComponent<Text>();
        output.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var promptGo = new GameObject("Prompt", typeof(RectTransform), typeof(Text));
        promptGo.transform.SetParent(go.transform);
        var prompt = promptGo.GetComponent<Text>();
        var inputGo = new GameObject("Input", typeof(RectTransform), typeof(InputField));
        inputGo.transform.SetParent(go.transform);
        var input = inputGo.GetComponent<InputField>();

        var serialized = new UnityEditor.SerializedObject(pres);
        serialized.FindProperty("consoleOutputText").objectReferenceValue = output;
        serialized.FindProperty("promptText").objectReferenceValue = prompt;
        serialized.FindProperty("commandInput").objectReferenceValue = input;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        var state = new TssDeviceLogicalState("sw1", EquipmentCategory.Switch, "TestSwitch");
        pres.Initialize(state, null, null);
        pres.ExecuteCommand("show running-config");
        pres.ExecuteCommand("show vlan brief");

        var history = output.text;
        var latestCommand = history.LastIndexOf("show vlan brief", StringComparison.Ordinal);
        Assert.GreaterOrEqual(latestCommand, 0);
        var latestOutput = history.Substring(latestCommand);
        StringAssert.Contains("VLAN Name", latestOutput);
        Assert.IsFalse(latestOutput.Contains("version 15.0"));
        StringAssert.Contains("show running-config", history);

        Object.DestroyImmediate(go);
    }

    [Test]
    public void RouterCliAcceptsDocumentedFaAliasesAndSubinterfaces()
    {
        var sessionObject = new GameObject("CliTestSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true, profileSeed = 42 };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "CN-1");
        var refreshes = 0;
        session.StateChanged += () => refreshes++;

        processor.Execute("enable");
        processor.Execute("configure terminal");
        var defaultRoute = processor.Execute("ip route 0.0.0.0 0.0.0.0 10.42.17.2");
        Assert.IsTrue(defaultRoute.Accepted);
        Assert.IsTrue(defaultRoute.StateChanged);
        Assert.AreEqual(1, processor.Device.Routes.Count);
        Assert.IsFalse(processor.Execute("show ip route").Accepted);
        StringAssert.DoesNotContain("S*   0.0.0.0/0 [1/0] via 10.42.17.2", processor.Execute("do show ip route").Output);
        Assert.IsTrue(processor.Execute("end").Accepted);
        var canonicalRoutes = processor.Execute("show ip route");
        var abbreviatedRoutes = processor.Execute("sh ip route");
        var shortRoutes = processor.Execute("show ip ro");
        var shortCiscoRoutes = processor.Execute("sh ip ro");
        Assert.IsTrue(canonicalRoutes.Accepted);
        Assert.AreEqual(canonicalRoutes.Output, abbreviatedRoutes.Output);
        Assert.AreEqual(canonicalRoutes.Output, shortRoutes.Output);
        Assert.AreEqual(canonicalRoutes.Output, shortCiscoRoutes.Output);
        Assert.IsTrue(processor.Device.Evidence.Contains("show ip route"));
        Assert.Greater(refreshes, 0);
        Assert.IsFalse(processor.Execute("show route").Accepted);
        Assert.IsTrue(processor.Execute("interface Fa0/1").Accepted);
        Assert.IsTrue(processor.Execute("no shutdown").Accepted);
        Assert.IsTrue(processor.Execute("ip add 10.42.17.1 255.255.255.252").Accepted);
        processor.Device.Interfaces["Fa0/1"].CarrierUp = true;
        StringAssert.Contains("S*   0.0.0.0/0 [1/0] via 10.42.17.2", processor.Execute("do show ip route").Output);
        Assert.IsTrue(processor.Execute("exit").Accepted);
        Assert.IsFalse(processor.Execute("interface GE00").Accepted);
        Assert.IsFalse(processor.Execute("interface GE01").Accepted);
        Assert.IsFalse(processor.Execute("interface Gi0/0").Accepted);
        Assert.IsFalse(processor.Execute("interface Gi0/1").Accepted);
        Assert.IsFalse(processor.Device.Interfaces.ContainsKey("GE00"));
        Assert.IsFalse(processor.Device.Interfaces.ContainsKey("GE01"));
        Assert.IsFalse(processor.Device.Interfaces.ContainsKey("Fa0/0"));
        Assert.IsTrue(processor.Execute("int f0/0").Accepted);
        Assert.IsTrue(processor.Execute("no shutdown").Accepted);
        Assert.IsTrue(processor.Execute("exit").Accepted);
        Assert.IsTrue(processor.Execute("interface Fa0/0.123").Accepted);
        Assert.AreEqual(TssNetworkCliMode.SubinterfaceConfig, processor.Device.Mode);
        Assert.IsTrue(processor.Execute("encapsulation dot1q 123").Accepted);
        Assert.IsTrue(processor.Execute("ip add 10.20.30.1 255.255.255.0").Accepted);

        Assert.IsTrue(processor.Device.Interfaces.ContainsKey("Fa0/0"));
        Assert.IsTrue(processor.Device.Interfaces.ContainsKey("Fa0/0.123"));
        Assert.AreEqual(123, processor.Device.Interfaces["Fa0/0.123"].Dot1qVlan);
        Assert.AreEqual("10.20.30.1", processor.Device.Interfaces["Fa0/0.123"].Address);

        var before = processor.Device.Interfaces["Fa0/0.123"].Address;
        var invalid = processor.Execute("ip address 999.1.1.1 255.255.255.0");
        Assert.IsFalse(invalid.Accepted);
        Assert.AreEqual(before, processor.Device.Interfaces["Fa0/0.123"].Address);

        Object.DestroyImmediate(scenario);
        Object.DestroyImmediate(sessionObject);
    }

    [Test]
    public void RouterDefaultRouteIsUniqueRemovableAndOmitsLinePorts()
    {
        var sessionObject = new GameObject("RouteConfigSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        try
        {
            session.BeginScenario(scenario);
            var cli = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "CN-1");
            cli.Device.Interfaces["Con01"] = new NetworkInterfaceState { Name = "Con01", EndpointId = "Con01" };
            cli.Device.Interfaces["Aux01"] = new NetworkInterfaceState { Name = "Aux01", EndpointId = "Aux01" };
            Assert.IsTrue(cli.Execute("enable").Accepted);
            Assert.IsTrue(cli.Execute("configure terminal").Accepted);
            const string route = "ip route 0.0.0.0 0.0.0.0 10.173.76.2";
            Assert.IsTrue(cli.Execute(route).Accepted);
            Assert.IsTrue(cli.Execute(route).Accepted);
            Assert.AreEqual(1, cli.Device.Routes.Count);

            var config = cli.Execute("do show running-config").Output;
            Assert.AreEqual(1, config.Split(new[] { route }, StringSplitOptions.None).Length - 1);
            StringAssert.DoesNotContain("interface Con01", config);
            StringAssert.DoesNotContain("interface Aux01", config);
            StringAssert.Contains("line con 0", config);
            StringAssert.Contains("line aux 0", config);
            var brief = cli.Execute("do show ip interface brief").Output;
            StringAssert.DoesNotContain("Con01", brief);
            StringAssert.DoesNotContain("Aux01", brief);

            cli.Device.Routes.Add(new NetworkRouteState { Network = "0.0.0.0", Mask = "0.0.0.0", NextHop = "10.173.76.2" });
            Assert.IsTrue(cli.Execute("no " + route).Accepted);
            Assert.IsEmpty(cli.Device.Routes);
            StringAssert.DoesNotContain(route, cli.Execute("do show running-config").Output);
            Assert.IsTrue(cli.Execute(route).Accepted);
            Assert.IsTrue(cli.Execute("end").Accepted);
            Assert.IsTrue(cli.Execute("copy running-config startup-config").Accepted);
            Assert.AreEqual(1, cli.Execute("show startup-config").Output.Split(new[] { route }, StringSplitOptions.None).Length - 1);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void RouterRouteDisplayIncludesGatewayLocalAndConnectedEntries()
    {
        var sessionObject = new GameObject("RouteTableTestSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true, profileSeed = 42 };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "CN-1");
        processor.Device.Interfaces["Fa0/1"] = new NetworkInterfaceState { Name = "Fa0/1", AdminUp = true, CarrierUp = true, Address = "10.42.17.1", Mask = "255.255.255.252" };
        processor.Device.Routes.Add(new NetworkRouteState { Network = "0.0.0.0", Mask = "0.0.0.0", NextHop = "10.42.17.2" });
        var output = TssCliCommandProcessor.BuildResultsShowOutput(processor.Device, "show ip route");
        StringAssert.Contains("Gateway of last resort is 10.42.17.2", output);
        StringAssert.Contains("C    10.42.17.0/30", output);
        StringAssert.Contains("L    10.42.17.1/32", output);
        StringAssert.Contains("S*   0.0.0.0/0 [1/0] via 10.42.17.2", output);
        Object.DestroyImmediate(sessionObject);
        Object.DestroyImmediate(scenario);
    }

    [Test]
    public void RouterSubinterfaceUsesParentEffectiveStateWithoutInventingShutdownConfig()
    {
        var sessionObject = new GameObject("SubinterfaceStateSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true, profileSeed = 44 };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Router", EquipmentCategory.Router, "CN-1");

        processor.Execute("enable");
        processor.Execute("configure terminal");
        Assert.IsTrue(processor.Execute("interface Fa0/0").Accepted);
        Assert.IsTrue(processor.Execute("no shutdown").Accepted);
        Assert.IsTrue(processor.Device.Interfaces["Fa0/0"].AdminUp);
        Assert.IsTrue(processor.Execute("interface Fa0/0.44").Accepted);
        Assert.IsTrue(processor.Device.Interfaces["Fa0/0"].AdminUp);
        Assert.IsFalse(processor.Execute("shutdown").Accepted);
        Assert.IsFalse(processor.Execute("no shutdown").Accepted);
        processor.Execute("encapsulation dot1q 44");
        processor.Execute("ip address 192.0.2.1 255.255.255.0");
        processor.Device.Interfaces["Fa0/0"].CarrierUp = true;
        processor.Device.Interfaces["Fa0/0.44"].CarrierUp = true;
        processor.Execute("end");

        StringAssert.Contains("Fa0/0.44", processor.Execute("show ip interface brief").Output);
        StringAssert.Contains("up", processor.Execute("show ip interface brief").Output);
        var config = processor.Execute("show running-config").Output;
        StringAssert.DoesNotContain("interface Fa0/0.44\n shutdown", config);

        processor.Execute("configure terminal");
        processor.Execute("interface Fa0/0");
        processor.Execute("shutdown");
        processor.Execute("end");
        var down = processor.Execute("show ip interface brief").Output;
        StringAssert.Contains("Fa0/0.44", down);
        StringAssert.Contains("administratively down", down);
        StringAssert.DoesNotContain("interface Fa0/0.44\n shutdown", processor.Execute("show running-config").Output);

        processor.Execute("configure terminal");
        processor.Execute("interface Fa0/0");
        processor.Execute("no shutdown");
        processor.Execute("end");
        StringAssert.Contains("Fa0/0.44", processor.Execute("show ip interface brief").Output);
        StringAssert.Contains("up", processor.Execute("show ip interface brief").Output);

        processor.Execute("configure terminal");
        Assert.IsTrue(processor.Execute("no interface Fa0/0.44").Accepted);
        Assert.IsFalse(processor.Device.Interfaces.ContainsKey("Fa0/0.44"));
        processor.Execute("end");
        StringAssert.DoesNotContain("interface Fa0/0.44", processor.Execute("show running-config").Output);

        Object.DestroyImmediate(scenario);
        Object.DestroyImmediate(sessionObject);
    }

    [Test]
    public void SwitchCliAcceptsIpAddAlias()
    {
        var sessionObject = new GameObject("SwitchCliTestSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true, profileSeed = 43 };
        session.BeginScenario(scenario);
        var processor = new TssCliCommandProcessor(session, "Switch", EquipmentCategory.Switch, "SW-1");

        processor.Execute("enable");
        processor.Execute("configure terminal");
        Assert.IsTrue(processor.Execute("interface Fa0/1").Accepted);
        Assert.IsTrue(processor.Execute("ip add 192.168.1.2 255.255.255.0").Accepted);
        Assert.AreEqual("192.168.1.2", processor.Device.Interfaces["Fa0/1"].Address);

        Object.DestroyImmediate(scenario);
        Object.DestroyImmediate(sessionObject);
    }

    [Test]
    public void DesktopSessionPresenterInitializesFields()
    {
        var go = new GameObject("DesktopPresenter", typeof(RectTransform), typeof(TssDesktopSessionPresenter));
        var pres = go.GetComponent<TssDesktopSessionPresenter>();

        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
        titleGo.transform.SetParent(go.transform);
        var titleText = titleGo.GetComponent<Text>();
        titleText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var ipGo = new GameObject("IpInput", typeof(RectTransform), typeof(InputField));
        ipGo.transform.SetParent(go.transform);
        var ipInput = ipGo.GetComponent<InputField>();

        var ser = new UnityEditor.SerializedObject(pres);
        ser.FindProperty("topBarTitleText").objectReferenceValue = titleText;
        ser.FindProperty("ipAddressInput").objectReferenceValue = ipInput;
        ser.ApplyModifiedPropertiesWithoutUndo();

        var state = new TssDeviceLogicalState("pc1", EquipmentCategory.DesktopPc, "Workstation01");
        pres.Initialize(state, null, null);

        Assert.AreEqual("Workstation OS Enterprise", titleText.text);
        Assert.AreEqual(string.Empty, ipInput.text);

        Object.DestroyImmediate(go);
    }

    [TestCase(EquipmentCategory.DesktopPc)]
    [TestCase(EquipmentCategory.Laptop)]
    public void EndpointPresenterEnterAndButtonSubmitOnceThroughSharedHistory(EquipmentCategory category)
    {
        var go = new GameObject("CommandPresenter", typeof(RectTransform), typeof(TssDesktopSessionPresenter));
        try
        {
            var presenter = go.GetComponent<TssDesktopSessionPresenter>();
            var inputObject = new GameObject("CommandInput", typeof(RectTransform), typeof(InputField));
            inputObject.transform.SetParent(go.transform, false);
            var input = inputObject.GetComponent<InputField>();
            var outputObject = new GameObject("CommandOutput", typeof(RectTransform), typeof(Text));
            outputObject.transform.SetParent(go.transform, false);
            var output = outputObject.GetComponent<Text>();
            output.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var buttonObject = new GameObject("SubmitCommandButton", typeof(RectTransform), typeof(Button));
            buttonObject.transform.SetParent(go.transform, false);
            var button = buttonObject.GetComponent<Button>();
            SetPrivateField(presenter, "commandInput", input);
            SetPrivateField(presenter, "commandOutputText", output);
            SetPrivateField(presenter, "submitCommandButton", button);
            InvokePrivate(presenter, "Awake");

            var network = new TssNetworkSessionState(TssNetworkRunProfile.Create(12345, new NetworkScenarioConfig()));
            network.GetOrCreateEndpoint("endpoint", "IT1", category);
            presenter.Initialize(new TssDeviceLogicalState("endpoint", category, "Endpoint"), null, null);
            SetPrivateField(presenter, "_commands", new TssEndpointCommandProcessor(network));
            input.text = "  ipconfig  ";
            input.onSubmit.Invoke(input.text);
            StringAssert.StartsWith("> ipconfig\nWindows IP Configuration", output.text);
            Assert.AreEqual(1, output.text.Split(new[] { "> ipconfig" }, StringSplitOptions.None).Length - 1);
            Assert.AreEqual(string.Empty, input.text);
            CollectionAssert.AreEqual(new[] { "ipconfig" }, GetPrivateField<System.Collections.Generic.List<string>>(presenter, "_commandHistory"));

            var firstOutput = output.text;
            input.onSubmit.Invoke(string.Empty);
            Assert.AreEqual(firstOutput, output.text);
            input.text = "ipconfig";
            button.onClick.Invoke();
            Assert.AreEqual(firstOutput + firstOutput, output.text);
            Assert.AreEqual(string.Empty, input.text);
            Assert.AreEqual(1, GetPrivateField<System.Collections.Generic.List<string>>(presenter, "_commandHistory").Count);
        }
        finally { Object.DestroyImmediate(go); }
    }

    [TestCase(EquipmentCategory.Server, "IT2")]
    [TestCase(EquipmentCategory.DesktopPc, "IT1")]
    [TestCase(EquipmentCategory.Printer, "Reception2")]
    [TestCase(EquipmentCategory.AccessPoint, "AP-1")]
    public void EndpointPresenterUsesSameGreenFeedbackForCorrectAndIncorrectStaticSettings(EquipmentCategory category, string role)
    {
        var go = new GameObject("StaticSettingsPresenter", typeof(RectTransform), typeof(TssDesktopSessionPresenter));
        try
        {
            var presenter = go.GetComponent<TssDesktopSessionPresenter>();
            var fields = new[] { "ipAddressInput", "subnetMaskInput", "defaultGatewayInput", "dnsServerInput" };
            var inputs = new InputField[fields.Length];
            for (var i = 0; i < fields.Length; i++)
            {
                var fieldObject = new GameObject(fields[i], typeof(RectTransform), typeof(InputField));
                fieldObject.transform.SetParent(go.transform, false);
                inputs[i] = fieldObject.GetComponent<InputField>();
                SetPrivateField(presenter, fields[i], inputs[i]);
            }
            var feedbackObject = new GameObject("Feedback", typeof(RectTransform), typeof(Text));
            feedbackObject.transform.SetParent(go.transform, false);
            var feedback = feedbackObject.GetComponent<Text>();
            SetPrivateField(presenter, "applyFeedbackText", feedback);
            var profile = TssNetworkRunProfile.Create(12345, new NetworkScenarioConfig());
            var network = new TssNetworkSessionState(profile);
            var endpoint = network.GetOrCreateEndpoint("endpoint", role, category);
            presenter.Initialize(new TssDeviceLogicalState(endpoint.Key, category, "Endpoint"), null, null);
            SetPrivateField(presenter, "_commands", new TssEndpointCommandProcessor(network));

            var expectedAddress = network.ExpectedAddress(endpoint);
            foreach (var address in new[] { expectedAddress, "192.0.2.99" })
            {
                inputs[0].text = address;
                inputs[1].text = "255.255.255.0";
                inputs[2].text = EndpointNetworkState.GatewayFor(expectedAddress, profile);
                inputs[3].text = profile.WanProviderAddress;
                InvokePrivate(presenter, "ApplySettings");
                Assert.AreEqual("Static IP address settings applied.", feedback.text);
                Assert.AreEqual(new Color(0.35f, 1f, 0.5f, 1f), feedback.color);
                Assert.AreEqual(address, endpoint.Address);
            }
        }
        finally { Object.DestroyImmediate(go); }
    }

    [Test]
    public void DisconnectedLaptopCanOpenGuestWifiJoinPanel()
    {
        var sessionObject = new GameObject("LaptopWirelessSession", typeof(TssTrainingSession));
        var session = sessionObject.GetComponent<TssTrainingSession>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true, profileSeed = 47 };
        var presenterObject = new GameObject("LaptopPresenter", typeof(RectTransform), typeof(TssDesktopSessionPresenter));
        var joinCard = new GameObject("GuestWifiJoinCard");
        var feedbackObject = new GameObject("Feedback", typeof(Text));

        try
        {
            typeof(TssTrainingSession).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
            session.BeginScenario(scenario);
            var laptop = session.NetworkState.GetOrCreateEndpoint("laptop", "TestLaptop", EquipmentCategory.Laptop);
            Assert.IsFalse(laptop.Layer1Connected);

            var presenter = presenterObject.GetComponent<TssDesktopSessionPresenter>();
            var serialized = new UnityEditor.SerializedObject(presenter);
            serialized.FindProperty("accessPointBrowserCard").objectReferenceValue = joinCard;
            serialized.FindProperty("applyFeedbackText").objectReferenceValue = feedbackObject.GetComponent<Text>();
            serialized.ApplyModifiedPropertiesWithoutUndo();

            presenter.Initialize(new TssDeviceLogicalState("laptop", EquipmentCategory.Laptop, "Test Laptop"), null, null);
            InvokePrivate(presenter, "OpenAccessPointBrowser");

            Assert.IsTrue(joinCard.activeSelf);
            StringAssert.DoesNotContain("Layer 1:", feedbackObject.GetComponent<Text>().text);
        }
        finally
        {
            Object.DestroyImmediate(feedbackObject);
            Object.DestroyImmediate(joinCard);
            Object.DestroyImmediate(presenterObject);
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void ClickInstalledEntersFirstPersonView()
    {
        var camGo = new GameObject("TestCam");
        var cam = camGo.AddComponent<Camera>();
        cam.tag = "MainCamera";

        var rackGo = new GameObject("TestRack");
        var rack = rackGo.AddComponent<RackMountController>();
        var visualGo = new GameObject("RouterVisual");
        var interactable = visualGo.AddComponent<TssObjectInteractable>();

        var itSer = new UnityEditor.SerializedObject(interactable);
        itSer.FindProperty("mainCamera").objectReferenceValue = cam;
        itSer.ApplyModifiedPropertiesWithoutUndo();

        try
        {
            var eq = ScriptableObject.CreateInstance<EquipmentDefinition>();
            eq.displayName = "TestRouter";
            eq.category = EquipmentCategory.Router;

            var installedItemsField = typeof(RackMountController).GetField("_installedItems", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var installedItems = installedItemsField.GetValue(rack);
            var installedItemType = typeof(RackMountController).GetNestedType("InstalledRackItem", System.Reflection.BindingFlags.NonPublic);
            var itemInstance = System.Activator.CreateInstance(installedItemType, eq, visualGo, null, 1);
            var addMethod = installedItems.GetType().GetMethod("set_Item");
            addMethod.Invoke(installedItems, new object[] { 10, itemInstance });

            Assert.IsFalse(interactable.IsFirstPerson);

            rack.ClickInstalled(10);

            Assert.IsTrue(interactable.IsFirstPerson, "ClickInstalled should immediately enter first-person view on installed device");
        }
        finally
        {
            Object.DestroyImmediate(rackGo);
            Object.DestroyImmediate(visualGo);
            Object.DestroyImmediate(camGo);
        }
    }

    [Test]
    public void RackInstalledTargetUsesCanonicalOwnerKey()
    {
        var rackObject = new GameObject("Rack");
        var targetObject = new GameObject("RackTarget");
        var rack = rackObject.AddComponent<RackMountController>();
        var target = targetObject.AddComponent<RackInstalledEquipmentTarget>();
        var controller = targetObject.AddComponent<TssDeviceSessionController>();
        target.Initialize(rack, 12);

        try
        {
            var context = controller.ResolveContext(targetObject);
            Assert.AreEqual(TssTrainingSession.GetRackOwnerPrefix("Rack01", 12), context.Key);
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(rackObject);
        }
    }

    [Test]
    public void FrontSwitchAndRearPduAtSameUHaveIndependentIdentityAndNames()
    {
        var sessionObject = new GameObject("SharedRackUSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        typeof(TssTrainingSession).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        scenario.networkScenario = new NetworkScenarioConfig { enableLayer23Simulation = true };
        var switchEquipment = ScriptableObject.CreateInstance<EquipmentDefinition>();
        switchEquipment.equipmentId = "EQ_SWITCH";
        switchEquipment.category = EquipmentCategory.Switch;
        var pduEquipment = ScriptableObject.CreateInstance<EquipmentDefinition>();
        pduEquipment.equipmentId = "EQ_PDU";
        pduEquipment.category = EquipmentCategory.Pdu;
        pduEquipment.useRearRackPlacement = true;
        var rackObject = new GameObject("SharedRack");
        var targetObject = new GameObject("AmbiguousRackTarget");

        try
        {
            session.BeginScenario(scenario);
            ((System.Collections.Generic.List<InstalledEquipmentRecord>)session.Installed).Add(
                new InstalledEquipmentRecord("Rack01", pduEquipment, 38, 1, "PDU1"));
            ((System.Collections.Generic.List<InstalledEquipmentRecord>)session.Installed).Add(
                new InstalledEquipmentRecord("Rack01", switchEquipment, 38, 1, "AN-1"));

            var frontKey = TssTrainingSession.GetRackOwnerPrefix("Rack01", 38, switchEquipment);
            var rearKey = TssTrainingSession.GetRackOwnerPrefix("Rack01", 38, pduEquipment);
            Assert.AreEqual("Rack:Rack01:U38", frontKey, "Front switch IDs keep their existing form.");
            Assert.AreEqual("Rack:Rack01:U38:Rear", rearKey);
            Assert.AreNotEqual(frontKey, rearKey);

            var frontDevice = session.NetworkState.GetOrCreateDevice(frontKey, EquipmentCategory.Switch, "AN-1", "AN-1");
            var rearDevice = session.NetworkState.GetOrCreateDevice(rearKey, EquipmentCategory.Pdu, "PDU1");
            Assert.AreNotSame(frontDevice, rearDevice);

            Assert.IsTrue(session.RenameRackInstalled("Rack01", 38, pduEquipment, "PDU1-RENAMED"));
            Assert.IsFalse(session.RenameRackInstalled("Rack01", 38, "AMBIGUOUS"), "Legacy rack/U rename must refuse a shared U.");
            Assert.IsTrue(session.RenameNetworkDevice(frontKey, "AN-1-RENAMED"));

            Assert.AreEqual("PDU1-RENAMED", FindInstalledName(session, pduEquipment));
            Assert.AreEqual("AN-1-RENAMED", FindInstalledName(session, switchEquipment));
            Assert.AreEqual("PDU1-RENAMED", rearDevice.Hostname);
            Assert.AreEqual("AN-1-RENAMED", frontDevice.Hostname);

            var rack = rackObject.AddComponent<RackMountController>();
            var target = targetObject.AddComponent<RackInstalledEquipmentTarget>();
            var controller = targetObject.AddComponent<TssDeviceSessionController>();
            target.Initialize(rack, 38);
            Assert.IsNull(controller.ResolveContext(targetObject), "A rack/U target without its visual must not choose between front and rear equipment.");
        }
        finally
        {
            Object.DestroyImmediate(targetObject);
            Object.DestroyImmediate(rackObject);
            Object.DestroyImmediate(pduEquipment);
            Object.DestroyImmediate(switchEquipment);
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(sessionObject);
        }
    }

    private static string FindInstalledName(TssTrainingSession session, EquipmentDefinition equipment)
    {
        foreach (var record in session.Installed)
            if (record.Equipment == equipment)
                return record.DeviceName;
        return string.Empty;
    }

    [Test]
    public void RackSelectionLocksTheMountedUAndCancelReleasesIt()
    {
        var sessionObject = new GameObject("RackSession");
        var session = sessionObject.AddComponent<TssTrainingSession>();
        var rackObject = new GameObject("Rack");
        var rack = rackObject.AddComponent<RackMountController>();
        var uiObject = new GameObject("RuntimeUi");
        var ui = uiObject.AddComponent<TssRuntimeUi>();
        var namePanel = new GameObject("NamePromptPanel");
        var title = new GameObject("Title").AddComponent<Text>();
        var prefab = new GameObject("Test Router Prefab");
        var port = new GameObject("Fa01");
        port.transform.SetParent(prefab.transform);
        var equipment = ScriptableObject.CreateInstance<EquipmentDefinition>();
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();

        try
        {
            equipment.displayName = "Test Router";
            equipment.category = EquipmentCategory.Router;
            equipment.rackUnits = 2;
            equipment.rackPrefab = prefab;
            equipment.interfaces = new[] { new EquipmentInterface { name = "Fa01", portAnchorPath = "Fa01" } };
            scenario.inventory = new[] { new ScenarioInventoryItem { equipment = equipment, quantity = 2 } };
            session.BeginScenario(scenario);

            SetPrivateField(ui, "_namePromptPanel", namePanel);
            SetPrivateField(ui, "_namePromptTitle", title);

            Assert.IsTrue(session.TryCheckout(equipment, out var checkoutMessage), checkoutMessage);
            rack.ClickU(10);
            Assert.AreEqual(10, GetPrivateField<int>(rack, "_selectedU"));
            Assert.AreEqual("Name Test Router — Rack01 U10", title.text);

            InvokePrivate(ui, "ConfirmNamePrompt");

            Assert.AreEqual(10, session.Installed.Single().StartingU);
            Assert.IsFalse(rack.CanInstall(equipment, 10));
            Assert.IsFalse(rack.CanInstall(equipment, 11));
            var mountedPort = GameObject.Find("Test Router U10").GetComponentInChildren<TssPortEndpoint>();
            Assert.AreEqual("Rack:Rack01:U10:Fa01", mountedPort.EndpointId);

            Assert.IsTrue(session.TryCheckout(equipment, out checkoutMessage), checkoutMessage);
            namePanel.SetActive(false);
            rack.ClickU(12);
            Assert.AreEqual(12, GetPrivateField<int>(rack, "_selectedU"));
            InvokePrivate(ui, "HideNamePrompt");

            Assert.AreEqual(0, GetPrivateField<int>(rack, "_selectedU"));
            Assert.AreEqual(1, session.Installed.Count);
            Assert.AreSame(equipment, session.HeldItem);
        }
        finally
        {
            Object.DestroyImmediate(scenario);
            Object.DestroyImmediate(equipment);
            Object.DestroyImmediate(prefab);
            Object.DestroyImmediate(namePanel);
            Object.DestroyImmediate(title.gameObject);
            Object.DestroyImmediate(uiObject);
            Object.DestroyImmediate(rackObject);
            Object.DestroyImmediate(sessionObject);
        }
    }

    [Test]
    public void PreinstalledCableTraysExistInBothRacks()
    {
        var r1Tray = GameObject.Find("TSS Level/60 Network Devices/Racks/Rack 01/Runtime Installed Equipment/RackCableTray U30-U31");
        var r2Tray = GameObject.Find("TSS Level/60 Network Devices/Racks/Rack 02/Runtime Installed Equipment/RackCableTray U30-U31");

        Assert.IsNotNull(r1Tray, "Rack 01 must have preinstalled cable tray at U30-U31");
        Assert.IsNotNull(r2Tray, "Rack 02 must have preinstalled cable tray at U30-U31");
    }

    private static void AssertReferenceUsesSinglePositiveCommands(string reference)
    {
        foreach (var line in reference.Split('\n'))
        {
            var separator = line.IndexOf(" | ", StringComparison.Ordinal);
            if (separator < 0)
                continue;

            var command = line.Substring(0, separator).Trim();
            Assert.IsFalse(command.Contains("|"), command);
            Assert.IsFalse(command.StartsWith("no ", StringComparison.OrdinalIgnoreCase), command);
        }
    }

    private static void InvokePrivate(object target, string methodName)
    {
        target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }

    private static T GetPrivateField<T>(object target, string fieldName)
    {
        return (T)target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }
}
