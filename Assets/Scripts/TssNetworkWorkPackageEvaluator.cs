using System;
using System.Collections.Generic;
using System.Linq;

public sealed class TssWorkPackageResult
{
    public readonly List<TssWorkPackageCondition> UnmetCategories = new();
    public readonly List<TssWorkPackageCondition> Conditions = new();
    // Property selectors travel with assessment; the view never interprets warning prose.
    public readonly Dictionary<string, HashSet<string>> ConfigurationErrors = new(StringComparer.OrdinalIgnoreCase);
    public bool Invalid(bool invalid, NetworkDeviceState device, string scope, string command)
    {
        if (invalid && device != null)
        {
            if (!ConfigurationErrors.TryGetValue(device.Key, out var errors))
                ConfigurationErrors[device.Key] = errors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            errors.Add(scope + "|" + command);
        }
        return invalid;
    }
    public readonly HashSet<string> AttemptedCategories = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> UnmetConditions => UnmetCategories.ConvertAll(x => x.Label);
    public bool Complete => UnmetCategories.Count == 0;
    public void Add(string id, string label)
    {
        var condition = new TssWorkPackageCondition(id, label, false);
        Conditions.Add(condition);
        UnmetCategories.Add(condition);
    }
    public void Pass(string id, string label) => Conditions.Add(new TssWorkPackageCondition(id, label, true));
    public void Attempt(string id) => AttemptedCategories.Add(id);
    public bool WasAttempted(string id, bool prefix = false)
    {
        foreach (var attempt in AttemptedCategories)
            if (prefix ? attempt.StartsWith(id, StringComparison.OrdinalIgnoreCase) : attempt.Equals(id, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
    public bool IsComplete(string id, bool prefix = false)
    {
        var found = false;
        foreach (var condition in Conditions)
        {
            var matches = prefix
                ? condition.Id.StartsWith(id, StringComparison.OrdinalIgnoreCase)
                : condition.Id.Equals(id, StringComparison.OrdinalIgnoreCase);
            if (!matches)
                continue;

            found = true;
            if (!condition.IsComplete)
                return false;
        }

        return found;
    }
}

public sealed class TssWorkPackageCondition
{
    public readonly string Id;
    public readonly string Label;
    public readonly bool IsComplete;
    public TssWorkPackageCondition(string id, string label, bool isComplete = false) { Id = id; Label = label; IsComplete = isComplete; }
}

public sealed class TssNetworkWorkPackageEvaluator
{
    private readonly TssNetworkSessionState _state;
    public TssNetworkWorkPackageEvaluator(TssNetworkSessionState state) => _state = state;

    public TssWorkPackageResult EvaluateLayer2()
    {
        if (_state == null) return new TssWorkPackageResult();
        var result = new TssWorkPackageResult();
        foreach (var role in SwitchRoles())
        {
            var device = Find(role);
            CheckSwitch(device, role, result);
            CheckVlans(device, role, result);
        }
        CheckAccessPorts(result);
        CheckTrunks(result);
        CheckUnusedPorts(result);
        return result;
    }

    public TssWorkPackageResult EvaluateLayer3()
    {
        if (_state == null) return new TssWorkPackageResult();
        var result = new TssWorkPackageResult();
        var router = Find(_state.Profile?.RouterRole);
        if (router == null) { result.Add("WP3.Router", "Router configuration is unavailable."); return result; }
        CheckHardening(router, "WP3.Hardening", result, _state.Profile?.ExpectedHostname(_state.Profile.RouterRole));
        CheckRouterInterfaces(router, result);
        CheckSaved(router, "WP3.Save", _state.Profile.RouterRole, result);
        var hasDefault = false;
        foreach (var route in router.Routes)
            result.Invalid(route.Network == "0.0.0.0" && route.Mask == "0.0.0.0" && route.NextHop != _state.Profile.WanProviderAddress && _state.Profile.RequireDefaultRoute,
                router, "", "ip route " + route.Network + " " + route.Mask + " " + route.NextHop);
        foreach (var route in router.Routes)
            if (route.Network == "0.0.0.0" && route.Mask == "0.0.0.0" && route.NextHop == _state.Profile.WanProviderAddress) { hasDefault = true; break; }
        if (_state.Profile.RequireDefaultRoute)
        {
            if (router.Routes.Count > 0) result.Attempt("WP3.DefaultRoute");
            if (hasDefault) result.Pass("WP3.DefaultRoute", "Default route points to the provider.");
            else result.Add("WP3.DefaultRoute", "Provider routing is incomplete.");
        }
        return result;
    }

    public TssWorkPackageResult EvaluateLayer4()
    {
        if (_state == null) return new TssWorkPackageResult();

        var result = new TssWorkPackageResult();
        if (_state.Profile.RequireAccessPointUplink)
            CheckWp4Condition(_state.AccessPoint.UplinkConnected, "WP4.APUplink", "AP uplink is not connected.", result);
        if (_state.Profile.RequireAccessPointSwitchPort)
            CheckWp4Condition(_state.IsAccessPointSwitchPortReady(), "WP4.SwitchPort", "AP switchport is not ready.", result);
        if (_state.Profile.RequireAccessPointConfiguration)
            CheckWp4Condition(_state.AccessPoint.WirelessSettingsConfigured, "WP4.APConfig", "AP wireless settings are incomplete.", result);
        if (_state.Profile.RequireAccessPointManagementAddress)
            CheckWp4Condition(_state.AccessPoint.ManagementAddressConfigured, "WP4.APManagementAddress", "AP management IP address is incorrect.", result);
        if (_state.Profile.RequireAccessPointAdminPasswordChange)
            CheckWp4Condition(_state.AccessPoint.AdminPasswordChanged, "WP4.APAdminPassword", "AP administrator password has not been changed to the assigned value.", result);
        if (_state.Profile.RequireAccessPointWpsDisabled)
            CheckWp4Condition(_state.AccessPoint.WpsDisabled, "WP4.APWpsDisabled", "WPS must be disabled on the AP.", result);

        var laptop = FindLaptop();
        if (laptop == null)
        {
            if (_state.Profile.RequireLaptopAssociation) result.Add("WP4.LaptopAssociation", "Test laptop is unavailable.");
            if (_state.Profile.RequireDhcpLease) result.Add("WP4.Dhcp", "Test laptop DHCP lease is unavailable.");
            if (_state.Profile.RequireRedWolfEvidence) result.Add("WP4.RedWolf", "RedWolf page evidence is incomplete.");
        }
        else
        {
            if (_state.Profile.RequireLaptopAssociation)
                CheckWp4Condition(_state.IsWirelessAssociated(laptop.Key) && laptop.Layer1Connected && laptop.Layer2Connected,
                    "WP4.LaptopAssociation", "Test laptop is not associated to the guest AP.", result);
            if (_state.Profile.RequireDhcpLease)
                CheckWp4Condition(laptop.UseDhcp && laptop.Address == _state.Profile.TestLaptopAddress,
                    "WP4.Dhcp", "Test laptop has not obtained the expected DHCP lease.", result);
            if (_state.Profile.RequireRedWolfEvidence)
                CheckWp4Condition(laptop.Evidence.Contains(_state.Profile.RedWolfEvidenceId),
                    "WP4.RedWolf", "RedWolf page evidence is incomplete.", result);
        }

        return result;
    }

    private void CheckSwitch(NetworkDeviceState device, string name, TssWorkPackageResult result)
    {
        if (device == null)
        {
            CheckHardening(null, "WP2." + name + ".Hardening", result, _state.Profile?.ExpectedHostname(name));
            CheckManagementSvi(null, name, result);
            return;
        }

        CheckHardening(device, "WP2." + name + ".Hardening", result, _state.Profile?.ExpectedHostname(name));
        CheckManagementSvi(device, name, result);
        CheckSaved(device, "WP2." + name + ".Save", name, result);
    }

    private void CheckManagementSvi(NetworkDeviceState device, string name, TssWorkPackageResult result)
    {
        var id = "WP2." + name + ".ManagementSvi";
        var binding = _state.Profile?.RoleBindings.FirstOrDefault(x => x != null && string.Equals(x.role, name, StringComparison.OrdinalIgnoreCase));
        var expectedAddress = binding != null && binding.managementAddressSuffix > 0
            ? _state.Profile.ManagementNetwork + "." + binding.managementAddressSuffix
            : string.Empty;
        var gatewayRequirement = _state.Profile?.RouterSubinterfaceRequirements.FirstOrDefault(x => x != null && _state.Profile.VlanId(x.vlanName) == _state.Profile.ManagementVlan);
        var expectedGateway = gatewayRequirement != null
            ? _state.Profile.NetworkAddress(gatewayRequirement.networkName, gatewayRequirement.addressSuffix)
            : string.Empty;
        var missing = new List<string>();
        NetworkInterfaceState vlan1 = null;
        if (device != null)
        {
            device.Svis.TryGetValue(1, out var defaultSvi);
            device.Svis.TryGetValue(_state.Profile.ManagementVlan, out var managementSvi);
            result.Invalid(defaultSvi == null || defaultSvi.AdminUp, device, "Vlan1", "shutdown");
            result.Invalid(!string.IsNullOrWhiteSpace(defaultSvi?.Address), device, "Vlan1", "ip address");
            result.Invalid(!string.Equals(device.DefaultGateway, expectedGateway, StringComparison.OrdinalIgnoreCase), device, "", "ip default-gateway");
            var scope = "Vlan" + _state.Profile.ManagementVlan;
            result.Invalid(managementSvi == null || !managementSvi.AdminUp, device, scope, "shutdown");
            result.Invalid(managementSvi == null || managementSvi.Address != expectedAddress || managementSvi.Mask != gatewayRequirement?.mask, device, scope, "ip address");
        }
        if (device == null || !device.Svis.TryGetValue(1, out vlan1) || vlan1.AdminUp)
            missing.Add("shut down VLAN 1");
        if (vlan1 != null && !string.IsNullOrWhiteSpace(vlan1.Address))
            missing.Add("remove VLAN 1 IP address");
        if (device == null || !string.Equals(device.DefaultGateway, expectedGateway, StringComparison.OrdinalIgnoreCase))
            missing.Add("set the management default gateway");
        if (device == null || !device.Svis.TryGetValue(_state.Profile.ManagementVlan, out var svi) || !svi.AdminUp ||
            !string.Equals(svi.Address, expectedAddress, StringComparison.OrdinalIgnoreCase) || gatewayRequirement == null ||
            !string.Equals(svi.Mask, gatewayRequirement.mask, StringComparison.OrdinalIgnoreCase))
            missing.Add("configure the management VLAN SVI address, mask, and enabled state");
        if (device == null || !ActiveVlan(device, _state.Profile.ManagementVlan, _state.Profile.ManagementVlanName))
            missing.Add("activate the management VLAN");
        if (device == null || !device.Interfaces.Values.Any(port => device.IsInterfaceOperational(port) &&
            (port.IsTrunk ? port.AllowedVlans.Contains(_state.Profile.ManagementVlan) : port.AccessVlan == _state.Profile.ManagementVlan)))
            missing.Add("provide an operational management VLAN port");

        if (missing.Count == 0) result.Pass(id, name + " management interface is correct.");
        else result.Add(id, name + " management interface needs: " + string.Join(", ", missing) + ".");
    }

    private void CheckHardening(NetworkDeviceState device, string id, TssWorkPackageResult result, string expectedHostname = null)
    {
        if (device != null && (!string.IsNullOrWhiteSpace(device.EnablePassword) || !string.IsNullOrWhiteSpace(device.EnableSecret) || !string.IsNullOrWhiteSpace(device.ConsolePassword) || !string.IsNullOrWhiteSpace(device.VtyPassword) || !string.IsNullOrWhiteSpace(device.Motd) || device.PasswordEncryption || device.DomainLookupDisabled || device.VtyLoginLocal || device.UserPasswords.Count > 0))
            result.Attempt(id);
        var p = _state.Profile;
        var name = string.IsNullOrWhiteSpace(expectedHostname) ? device?.ExpectedRole ?? "Device" : expectedHostname;
        if (p == null || device == null) { result.Add(id, name + " hardening configuration is unavailable."); return; }
        var missing = new List<string>();
        if (!string.IsNullOrWhiteSpace(expectedHostname) && !string.Equals(device.Hostname, expectedHostname, StringComparison.OrdinalIgnoreCase)) { missing.Add("hostname"); result.Invalid(true, device, "", "hostname"); }
        if (p.RequirePasswordEncryption && !device.PasswordEncryption) { missing.Add("password encryption"); result.Invalid(true, device, "", "service password-encryption"); }
        if (p.RequireDomainLookupDisabled && !device.DomainLookupDisabled) { missing.Add("domain lookup disabled"); result.Invalid(true, device, "", "no ip domain-lookup"); }
        if (p.RequireNoEnablePassword && !string.IsNullOrWhiteSpace(device.EnablePassword)) { missing.Add("no enable password"); result.Invalid(true, device, "", "enable password"); }
        if (device.EnableSecret != p.EnableSecret) { missing.Add("enable secret"); result.Invalid(true, device, "", "enable secret"); }
        if (p.RequireConsoleLogin && !device.ConsoleLoginRequired) { missing.Add("console login"); result.Invalid(true, device, "line con 0", "login"); }
        if (p.RequireConsoleLogin && device.ConsolePassword != p.ConsolePassword) { missing.Add("console password"); result.Invalid(true, device, "line con 0", "password"); }
        if (p.RequireVtyLogin && (!device.VtyLoginRequired || !device.VtyLoginLocal)) { missing.Add("VTY local login"); result.Invalid(true, device, "line vty 0 4", "login"); }
        if (p.RequireVtyLogin && device.VtyPassword != p.VtyPassword) { missing.Add("VTY password"); result.Invalid(true, device, "line vty 0 4", "password"); }
        if (!string.IsNullOrWhiteSpace(p.LocalUsername) && (!device.UserPasswords.TryGetValue(p.LocalUsername, out var password) || password != p.LocalPassword)) { missing.Add("local user " + p.LocalUsername); result.Invalid(true, device, "", "username " + p.LocalUsername + " "); }
        if (!BannerMatches(device.Motd, p.Motd)) { missing.Add("login banner"); result.Invalid(true, device, "", "banner motd"); }
        if (missing.Count > 0) result.Add(id, name + " hardening needs: " + string.Join(", ", missing) + ".");
        else result.Pass(id, name + " hardening is complete.");
    }

    private static bool BannerMatches(string actual, string expected)
    {
        actual = (actual ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        expected = (expected ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        if (actual.StartsWith("\n", StringComparison.Ordinal))
            actual = actual.Substring(1);
        const string commandPrefix = "banner motd #";
        if (actual.StartsWith(commandPrefix, StringComparison.OrdinalIgnoreCase))
            actual = actual.Substring(commandPrefix.Length);
        if (actual.EndsWith("#", StringComparison.Ordinal))
            actual = actual.Substring(0, actual.Length - 1);
        return actual == expected;
    }

    private void CheckVlans(NetworkDeviceState device, string name, TssWorkPackageResult result)
    {
        if (device != null && device.Vlans.Count > 1)
            result.Attempt("WP2." + name + ".Vlans");
        var p = _state.Profile;
        var expected = new HashSet<int> { p.ManagementVlan, p.ReceptionVlan, p.DataVlan, p.NativeVlan, p.DeadVlan };
        if (device != null)
        {
            foreach (var vlanName in new[] { p.ManagementVlanName, p.ReceptionVlanName, p.DataVlanName, p.NativeVlanName, p.DeadVlanName })
            {
                var vlan = p.VlanId(vlanName);
                var scope = "vlan " + vlan;
                result.Invalid(!device.Vlans.ContainsKey(vlan) || !string.Equals(device.GetVlanName(vlan), vlanName, StringComparison.OrdinalIgnoreCase), device, scope, "name");
                result.Invalid(device.IsVlanSuspended(vlan) != (vlan == p.DeadVlan), device, scope, "state suspend");
            }
            foreach (var vlan in device.Vlans.Keys.Where(v => v != 1 && !expected.Contains(v)))
                result.Invalid(true, device, "vlan " + vlan, "@extra");
        }
        if (device == null || !ActiveVlan(device, p.ManagementVlan, p.ManagementVlanName) || !ActiveVlan(device, p.ReceptionVlan, p.ReceptionVlanName) || !ActiveVlan(device, p.DataVlan, p.DataVlanName) || !ActiveVlan(device, p.NativeVlan, p.NativeVlanName) || !SuspendedVlan(device, p.DeadVlan, p.DeadVlanName) || device.Vlans.Keys.Any(vlan => vlan != 1 && !expected.Contains(vlan)))
            result.Add("WP2." + name + ".Vlans", name + " VLAN database is incomplete.");
        else result.Pass("WP2." + name + ".Vlans", name + " VLAN database is complete.");
    }

    private void CheckAccessPorts(TssWorkPackageResult result)
    {
        foreach (var required in _state.Profile?.RequiredPorts ?? Array.Empty<NetworkRequiredPort>())
        {
            var device = Find(required.deviceRole);
            var id = "WP2.Access:" + required.deviceRole + ":" + required.interfaceName;
            if (device != null && device.Interfaces.ContainsKey(required.interfaceName))
                result.Attempt(id);
            if (device == null || !device.Interfaces.TryGetValue(required.interfaceName, out var port) || (result.Invalid(port.IsTrunk, device, port.Name, "switchport mode")
                    | result.Invalid(!device.IsInterfaceOperational(port), device, port.Name, "@status")
                    | result.Invalid(!port.AdminUp, device, port.Name, "shutdown")
                    | result.Invalid(port.AccessVlan != VlanFor(required), device, port.Name, "switchport access vlan")
                    | result.Invalid(!port.SpanningTreePortFast, device, port.Name, "spanning-tree portfast")))
                result.Add(id, required.deviceRole + " " + required.interfaceName + " access port is incomplete.");
            else result.Pass(id, required.deviceRole + " " + required.interfaceName + " access port is correct.");
        }
    }

    private void CheckTrunks(TssWorkPackageResult result)
    {
        foreach (var requirement in _state.Profile?.TrunkRequirements ?? Array.Empty<NetworkTrunkRequirement>())
        {
            var device = Find(requirement.deviceRole);
            var id = "WP2.Trunk:" + requirement.deviceRole + ":" + requirement.interfaceName;
            if (device != null && device.Interfaces.ContainsKey(requirement.interfaceName))
                result.Attempt(id);
            var expected = new HashSet<int>((requirement.allowedVlanNames ?? Array.Empty<string>()).Select(_state.Profile.VlanId));
            var nativeVlan = _state.Profile.VlanId(requirement.nativeVlanName);
            if (device == null || !device.Interfaces.TryGetValue(requirement.interfaceName, out var port) || (result.Invalid(!port.IsTrunk, device, port.Name, "switchport mode")
                    | result.Invalid(!device.IsInterfaceOperational(port), device, port.Name, "@status")
                    | result.Invalid(!port.AdminUp, device, port.Name, "shutdown")
                    | result.Invalid(port.NativeVlan != nativeVlan, device, port.Name, "switchport trunk native vlan")
                    | result.Invalid(!port.AllowedVlans.SetEquals(expected), device, port.Name, "switchport trunk allowed vlan")))
                result.Add(id, requirement.deviceRole + " " + requirement.interfaceName + " trunk is incomplete.");
            else result.Pass(id, requirement.deviceRole + " " + requirement.interfaceName + " trunk is correct.");
        }
    }

    private void CheckUnusedPorts(TssWorkPackageResult result)
    {
        foreach (var requirement in _state.Profile?.UnusedPortRequirements ?? Array.Empty<NetworkUnusedPortRequirement>())
            CheckUnusedPorts(Find(requirement.deviceRole), requirement, result);
    }

    private void CheckUnusedPorts(NetworkDeviceState device, NetworkUnusedPortRequirement requirement, TssWorkPackageResult result)
    {
        var complete = device != null;
        var deadVlan = _state.Profile.VlanId(requirement.deadVlanName);
        for (var portNumber = requirement.firstPort; device != null && portNumber <= requirement.lastPort; portNumber++)
        {
            if (!device.Interfaces.TryGetValue(requirement.interfacePrefix + portNumber, out var port)) { complete = false; continue; }
            var invalid = result.Invalid(port.IsTrunk, device, port.Name, "switchport mode")
                | result.Invalid(port.AdminUp, device, port.Name, "shutdown")
                | result.Invalid(port.AccessVlan != deadVlan, device, port.Name, "switchport access vlan");
            complete &= !invalid;
        }

        var id = "WP2.UnusedPorts:" + requirement.deviceRole;
        if (complete) result.Pass(id, requirement.deviceRole + " unused ports are parked and shut.");
        else result.Add(id, requirement.deviceRole + " unused ports must use the dead VLAN and be shut down.");
    }

    private void CheckRouterInterfaces(NetworkDeviceState router, TssWorkPackageResult result)
    {
        if (router.Interfaces.ContainsKey(_state.Profile.RouterParentInterface))
            result.Attempt("WP3.Subinterfaces");
        if (router.Interfaces.ContainsKey(_state.Profile.RouterWanInterface))
            result.Attempt("WP3.Wan");
        if (!HasInterface(router, _state.Profile.RouterParentInterface, false, null, null) || !string.IsNullOrWhiteSpace(router.Interfaces[_state.Profile.RouterParentInterface].Address)) result.Add("WP3.ParentInterface", "Router parent interface is incomplete.");
        else result.Pass("WP3.ParentInterface", "Router parent interface is correct.");
        foreach (var requirement in _state.Profile.RouterSubinterfaceRequirements)
        {
            var vlan = _state.Profile.VlanId(requirement.vlanName);
            var address = _state.Profile.NetworkAddress(requirement.networkName, requirement.addressSuffix);
            var found = false;
            foreach (var iface in router.Interfaces.Values) if (iface.Name.StartsWith(_state.Profile.RouterParentInterface + ".", StringComparison.OrdinalIgnoreCase) && iface.Dot1qVlan == vlan && iface.Address == address && iface.Mask == requirement.mask && router.IsInterfaceOperational(iface)) { found = true; break; }
            if (!found) result.Add("WP3.Subinterfaces", "Router subinterfaces are incomplete.");
            else result.Pass("WP3.Subinterfaces", "Router subinterface is correct.");
        }
        foreach (var iface in router.Interfaces.Values)
        {
            var isParent = string.Equals(iface.Name, _state.Profile.RouterParentInterface, StringComparison.OrdinalIgnoreCase);
            var isWan = string.Equals(iface.Name, _state.Profile.RouterWanInterface, StringComparison.OrdinalIgnoreCase);
            var subinterface = iface.Name.StartsWith(_state.Profile.RouterParentInterface + ".", StringComparison.OrdinalIgnoreCase);
            if (!isParent && !isWan && !subinterface) continue;
            result.Invalid(!router.IsInterfaceOperational(iface), router, iface.Name, "@status");
            result.Invalid(!router.IsInterfaceAdminUp(iface), router, iface.Name, "shutdown");
            if (isParent) result.Invalid(!string.IsNullOrWhiteSpace(iface.Address), router, iface.Name, "ip address");
            if (isWan) result.Invalid(iface.Address != _state.Profile.WanCustomerAddress || iface.Mask != "255.255.255.252", router, iface.Name, "ip address");
            if (subinterface)
            {
                var requirement = _state.Profile.RouterSubinterfaceRequirements.FirstOrDefault(r => _state.Profile.VlanId(r.vlanName) == iface.Dot1qVlan);
                result.Invalid(requirement == null, router, iface.Name, "encapsulation dot1q");
                result.Invalid(requirement != null && (iface.Address != _state.Profile.NetworkAddress(requirement.networkName, requirement.addressSuffix) || iface.Mask != requirement.mask), router, iface.Name, "ip address");
            }
        }
        if (!HasInterface(router, _state.Profile.RouterWanInterface, false, _state.Profile.WanCustomerAddress, "255.255.255.252")) result.Add("WP3.Wan", "Provider-facing WAN configuration is incomplete.");
        else result.Pass("WP3.Wan", "Provider-facing WAN configuration is correct.");
    }

    private void CheckSaved(NetworkDeviceState device, string id, string name, TssWorkPackageResult result)
    {
        if (!_state.Profile.RequireSave) return;
        if (device.StartupSnapshot == null) result.Add(id, name + " has not been saved.");
        else if (TssCliCommandProcessor.BuildRunningConfig(device, false) != TssCliCommandProcessor.BuildRunningConfig(device.StartupSnapshot, false))
            result.Add(id, name + " running configuration has changes that have not been saved.");
        else result.Pass(id, name + " current configuration is saved.");
    }

    private bool HasInterface(NetworkDeviceState device, string name, bool trunk, string address, string mask)
    {
        if (!device.Interfaces.TryGetValue(name, out var iface) || !device.IsInterfaceOperational(iface) || iface.IsTrunk != trunk) return false;
        return address == null || (iface.Address == address && iface.Mask == mask);
    }

    private bool ActiveVlan(NetworkDeviceState device, int vlan, string name)
    {
        if (device == null || !device.Vlans.TryGetValue(vlan, out var value))
            return false;

        var suspended = device.IsVlanSuspended(vlan);
        var actualName = device.GetVlanName(vlan);
        return string.Equals(actualName, name, StringComparison.OrdinalIgnoreCase)
            && (!suspended || vlan == _state.Profile.DeadVlan);
    }

    private static bool SuspendedVlan(NetworkDeviceState device, int vlan, string name)
    {
        if (device == null || !device.Vlans.TryGetValue(vlan, out var value))
            return false;

        return device.IsVlanSuspended(vlan)
            && string.Equals(device.GetVlanName(vlan), name, StringComparison.OrdinalIgnoreCase);
    }

    private void CheckWp4Condition(bool condition, string id, string label, TssWorkPackageResult result)
    {
        if (condition)
            result.Attempt(id);
        if (condition)
            result.Pass(id, id switch
            {
                "WP4.APUplink" => "AP uplink is connected.",
                "WP4.SwitchPort" => "AP switchport is ready.",
                "WP4.APConfig" => "AP wireless settings are complete.",
                "WP4.APManagementAddress" => "AP management IP address is correct.",
                "WP4.APAdminPassword" => "AP administrator password was changed.",
                "WP4.APWpsDisabled" => "WPS is disabled.",
                "WP4.LaptopAssociation" => "TestLaptop is associated to the guest AP.",
                "WP4.Dhcp" => "TestLaptop has a DHCP lease.",
                "WP4.RedWolf" => "RedWolf page was opened.",
                _ => label
            });
        else
            result.Add(id, label);
    }

    private EndpointNetworkState FindLaptop()
    {
        foreach (var endpoint in _state.Endpoints)
            if (endpoint.Category == EquipmentCategory.Laptop)
                return endpoint;
        return null;
    }
    private int VlanFor(NetworkRequiredPort requirement)
    {
        if (!string.IsNullOrWhiteSpace(requirement.vlanName))
            return _state.Profile.VlanId(requirement.vlanName);
        if (_state.Profile.EndpointAddresses.TryGetValue(requirement.endpointId ?? string.Empty, out var address))
        {
            if (address.StartsWith(_state.Profile.ReceptionNetwork + ".", StringComparison.Ordinal)) return _state.Profile.ReceptionVlan;
            if (address.StartsWith(_state.Profile.DataNetwork + ".", StringComparison.Ordinal)) return _state.Profile.DataVlan;
        }
        return _state.Profile.ManagementVlan;
    }

    private IEnumerable<string> SwitchRoles()
    {
        var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var binding in _state.Profile?.RoleBindings ?? Array.Empty<NetworkRoleBinding>())
            if (binding != null && binding.category == EquipmentCategory.Switch && !string.IsNullOrWhiteSpace(binding.role))
                roles.Add(binding.role);
        foreach (var required in _state.Profile?.RequiredPorts ?? Array.Empty<NetworkRequiredPort>())
            if (required != null && !string.IsNullOrWhiteSpace(required.deviceRole))
                roles.Add(required.deviceRole);
        if (roles.Count == 0)
            foreach (var device in _state.Devices)
                if (device.Category == EquipmentCategory.Switch)
                    roles.Add(string.IsNullOrWhiteSpace(device.ExpectedRole) ? device.Key : device.ExpectedRole);
        return roles;
    }

    private NetworkDeviceState Find(string role)
    {
        if (string.IsNullOrWhiteSpace(role)) return null;
        if (_state.TryGetDevice(role, out var keyed)) return keyed;
        foreach (var device in _state.Devices)
            if (string.Equals(device.ExpectedRole, role, StringComparison.OrdinalIgnoreCase)) return device;
        return null;
    }
}
