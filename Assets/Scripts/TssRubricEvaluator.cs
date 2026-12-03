using System;
using System.Collections.Generic;
using System.Linq;

[Serializable]
public sealed class TssRubricDefinition
{
    public string id;
    public string version;
    public double passingScore = 70;
    public TssRubricTaskDefinition[] tasks;

    public List<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(version)) errors.Add("Rubric id and version are required.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var task in tasks ?? Array.Empty<TssRubricTaskDefinition>())
        {
            if (task == null) { errors.Add("Rubric contains a null task."); continue; }
            if (string.IsNullOrWhiteSpace(task.id) || !ids.Add(task.id)) errors.Add("Rubric task IDs must be unique and nonempty.");
            if (string.IsNullOrWhiteSpace(task.title) || !TssRubricEvaluator.Kinds.Contains(task.kind)) errors.Add("Invalid rubric task title/kind: " + task.id);
            if (task.workPackage < 1 || task.workPackage > 4 || (double.IsNaN(task.points) || double.IsInfinity(task.points)) || task.points <= 0) errors.Add("Invalid rubric task points/section: " + task.id);
        }
        var total = (tasks ?? Array.Empty<TssRubricTaskDefinition>()).Where(t => t != null).Sum(t => t.points);
        if (Math.Abs(total - 100) > .000001) errors.Add("Rubric task points must total 100.");
        if ((double.IsNaN(passingScore) || double.IsInfinity(passingScore)) || passingScore < 0 || passingScore > 100) errors.Add("Rubric passingScore must be between 0 and 100.");
        return errors;
    }
}

[Serializable]
public sealed class TssRubricTaskDefinition
{
    public string id, title, kind, scope;
    public int workPackage;
    public double points;
    public bool critical;
    public EquipmentCategory[] categories;
}

public sealed class TssRubricEvidence
{
    public readonly string Id, Label;
    public readonly bool Attempted, Provided, Correct;
    public TssRubricEvidence(string id, string label, bool attempted, bool provided, bool correct)
    { Id = id; Label = label; Attempted = attempted; Provided = provided || correct; Correct = correct; }
}

public sealed class TssRubricTaskResult
{
    public readonly string Id, Title;
    public readonly int WorkPackage;
    public readonly double Maximum, Earned;
    public readonly bool Critical;
    public readonly IReadOnlyList<TssRubricEvidence> Evidence;
    public int CorrectCount => Evidence.Count(e => e.Correct);
    public bool IsCorrect => Evidence.Count > 0 && Evidence.All(e => e.Correct);
    public bool WasAttempted => IsCorrect || Evidence.Any(e => e.Attempted);
    public string State => IsCorrect ? "completed_correct" : !WasAttempted ? "not_attempted"
        : Evidence.All(e => e.Provided) ? "completed_incorrect" : "partially_completed_incorrect";
    public string StateLabel => State switch {
        "completed_correct" => "Completed - correct", "completed_incorrect" => "Completed - incorrect",
        "not_attempted" => "Not attempted", _ => "Partially completed - incorrect/incomplete"
    };

    public TssRubricTaskResult(TssRubricTaskDefinition task, IEnumerable<TssRubricEvidence> evidence)
    {
        Id = task.id; Title = task.title; WorkPackage = task.workPackage; Maximum = task.points; Critical = task.critical;
        Evidence = evidence.ToArray();
        Earned = !WasAttempted || Evidence.Count == 0 ? 0 : Critical ? (IsCorrect ? Maximum : 0)
            : Math.Round(Maximum * CorrectCount / Evidence.Count, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed class TssRubricResult
{
    public readonly string Id, Version;
    public readonly double PassingScore, Score;
    public readonly IReadOnlyList<TssRubricTaskResult> Tasks;
    public readonly IReadOnlyList<string> Errors, CriticalFailures;
    public bool IsValid => Errors.Count == 0;
    public bool Passed => IsValid && Score >= PassingScore && CriticalFailures.Count == 0;
    public TssRubricResult(TssRubricDefinition definition, IEnumerable<TssRubricTaskResult> tasks, IEnumerable<string> errors)
    {
        Id = definition.id; Version = definition.version; PassingScore = definition.passingScore;
        Tasks = tasks.ToArray(); Errors = errors.ToArray();
        Score = Math.Round(Tasks.Sum(t => t.Earned), 2, MidpointRounding.AwayFromZero);
        CriticalFailures = Tasks.Where(t => t.Critical && !t.IsCorrect).Select(t => t.Id).ToArray();
    }
}

// Rubric rules consume scenario requirements and factual state. Existing operational diagnostics remain separate.
public sealed class TssRubricEvaluator
{
    public static readonly string[] Kinds = { "rack-placement", "endpoint-placement", "interconnect", "cabling", "hardening-switches", "hardening-router", "vlans", "trunks", "access-ports", "subinterfaces", "wan", "default-route", "wireless", "wireless-security" };
    private readonly TssTrainingSession session;
    private readonly TssScenarioDefinition scenario;
    private readonly TssNetworkRunProfile profile;
    private readonly TssWorkPackageResult physical;
    private readonly IReadOnlyList<TssCableTypeStatus> cables;
    private readonly List<string> errors = new();

    public TssRubricEvaluator(TssTrainingSession session)
    {
        this.session = session; scenario = session ? session.Scenario : null; profile = session ? session.NetworkProfile : null;
        physical = new TssPhysicalWorkPackageEvaluator(session).Evaluate();
        cables = session ? session.GetCableTypeStatuses() : Array.Empty<TssCableTypeStatus>();
    }

    public TssRubricResult Evaluate()
    {
        if (!scenario || scenario.rubric == null) return null;
        var definition = scenario.rubric;
        errors.AddRange(definition.Validate());
        var results = new List<TssRubricTaskResult>();
        var groups = new HashSet<string>((definition.tasks ?? Array.Empty<TssRubricTaskDefinition>()).Where(t => t != null && (t.kind == "cabling" || t.kind == "interconnect")).Select(t => t.scope), StringComparer.OrdinalIgnoreCase);
        if (groups.Count > 0)
        {
            foreach (var cable in scenario.cableTypeRequirements ?? Array.Empty<ScenarioCableTypeRequirement>())
                if (cable != null && (string.IsNullOrWhiteSpace(cable.rubricGroup) || !groups.Contains(cable.rubricGroup))) errors.Add("Required cable is not mapped to a rubric group: " + cable.requirementId);
            foreach (var link in scenario.permanentConnections ?? Array.Empty<ScenarioPermanentCableConnection>())
                if (link != null && link.requiresPunchDownTermination && (string.IsNullOrWhiteSpace(link.rubricGroup) || !groups.Contains(link.rubricGroup))) errors.Add("Required termination is not mapped to a rubric group: " + link.connectionId);
        }
        if (errors.Count == 0)
        foreach (var task in definition.tasks)
        {
            var evidence = EvaluateTask(task);
            if (evidence.Count == 0) errors.Add("Rubric task " + task.id + " matched no scenario requirements.");
            if (evidence.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count() != evidence.Count)
                errors.Add("Rubric task " + task.id + " has duplicate evidence IDs.");
            results.Add(new TssRubricTaskResult(task, evidence));
        }
        return new TssRubricResult(definition, results, errors);
    }

    private List<TssRubricEvidence> EvaluateTask(TssRubricTaskDefinition task)
    {
        var facts = new List<TssRubricEvidence>();
        if (task.kind == "rack-placement") RackPlacements(task, facts);
        else if (task.kind == "endpoint-placement") EndpointPlacements(task, facts);
        else if (task.kind is "cabling" or "interconnect") Cabling(task, facts);
        else if (profile == null) errors.Add("Rubric task " + task.id + " requires the scenario network profile.");
        else switch (task.kind)
        {
            case "hardening-switches": foreach (var role in SwitchRoles()) Hardening(role, facts); break;
            case "hardening-router": Hardening(profile.RouterRole, facts); break;
            case "vlans": Vlans(facts); break;
            case "trunks": Trunks(facts); break;
            case "access-ports": AccessPorts(task.scope, facts); break;
            case "subinterfaces": Subinterfaces(facts); break;
            case "wan": Wan(facts); break;
            case "default-route": DefaultRoute(facts); break;
            case "wireless": Wireless(facts); break;
            case "wireless-security": WirelessSecurity(facts); break;
        }
        return facts;
    }

    private static void Add(List<TssRubricEvidence> facts, string id, string label, bool attempted, bool provided, bool correct)
        => facts.Add(new TssRubricEvidence(id, label, attempted, provided, correct));
    private bool Passed(string id) => physical.IsComplete(id);
    private NetworkDeviceState Device(string role) => session.NetworkState?.Devices.FirstOrDefault(d => Eq(d.ExpectedRole, role) || Eq(d.Key, role));
    private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private IEnumerable<string> SwitchRoles() => profile.RoleBindings.Where(b => b != null && b.category == EquipmentCategory.Switch).Select(b => b.role).Distinct(StringComparer.OrdinalIgnoreCase);
    private static bool Touched(NetworkDeviceState device, string scope) => device != null && device.ConfigurationEdits.Contains(scope);

    private void RackPlacements(TssRubricTaskDefinition task, List<TssRubricEvidence> facts)
    {
        var used = new HashSet<int>();
        foreach (var required in (scenario.expectedRackPlacements ?? Array.Empty<ExpectedRackPlacement>()).Where(r => r != null && Eq(r.rackId, task.scope)))
        {
            var index = Enumerable.Range(0, session.Installed.Count).Where(i => !used.Contains(i) && session.Installed[i].Equipment && session.Installed[i].Equipment.category == required.category && Eq(session.Installed[i].DeviceName, required.requiredName)).DefaultIfEmpty(-1).First();
            if (index < 0) index = Enumerable.Range(0, session.Installed.Count).Where(i => !used.Contains(i) && session.Installed[i].Equipment && session.Installed[i].Equipment.category == required.category && Eq(session.Installed[i].RackId, task.scope)).DefaultIfEmpty(-1).First();
            if (index >= 0) used.Add(index);
            var id = "WP1.Placement.Rack:" + required.rackId + ":" + required.requiredName;
            var attempted = index >= 0 || session.RubricPlacementAttempts.Contains("rack:" + task.scope) || session.RubricPlacementAttempts.Contains("name:" + required.requiredName);
            Add(facts, id, required.requiredName + " in " + required.rackId + " at the assigned U range, with the assigned name", attempted, index >= 0, Passed(id));
        }
    }

    private void EndpointPlacements(TssRubricTaskDefinition task, List<TssRubricEvidence> facts)
    {
        var used = new HashSet<int>();
        foreach (var required in (scenario.expectedEndpointPlacements ?? Array.Empty<ExpectedEndpointPlacement>()).Where(r => r != null && (task.categories ?? Array.Empty<EquipmentCategory>()).Contains(r.category)))
        {
            var index = Enumerable.Range(0, session.EndpointPlacements.Count).Where(i => !used.Contains(i) && session.EndpointPlacements[i].Equipment && session.EndpointPlacements[i].Equipment.category == required.category && Eq(session.EndpointPlacements[i].DeviceName, required.requiredName)).DefaultIfEmpty(-1).First();
            if (index < 0) index = Enumerable.Range(0, session.EndpointPlacements.Count).Where(i => !used.Contains(i) && session.EndpointPlacements[i].Equipment && session.EndpointPlacements[i].Equipment.category == required.category && Eq(session.EndpointPlacements[i].StationId, required.stationId)).DefaultIfEmpty(-1).First();
            if (index >= 0) used.Add(index);
            var id = "WP1.Placement.Endpoint:" + required.stationId + ":" + required.requiredName;
            Add(facts, id, required.requiredName + " at " + required.stationId + " with the assigned name", index >= 0 || session.RubricPlacementAttempts.Contains("category:" + required.category), index >= 0, Passed(id));
        }
    }

    private TssCableTypeStatus CableStatus(ScenarioCableTypeRequirement required)
    {
        var a = session.ResolveScenarioEndpointId(required.endpointAId); var b = session.ResolveScenarioEndpointId(required.endpointBId);
        return cables.FirstOrDefault(c => Eq(c.ConnectionId, required.requirementId) || (Eq(c.EndpointAId, a) && Eq(c.EndpointBId, b)) || (Eq(c.EndpointAId, b) && Eq(c.EndpointBId, a)));
    }
    private bool CableAttempted(ScenarioCableTypeRequirement required)
    {
        var a = session.ResolveScenarioEndpointId(required.endpointAId); var b = session.ResolveScenarioEndpointId(required.endpointBId);
        return session.RubricCableAttempts.Any(c => Eq(c.EndpointAId, a) || Eq(c.EndpointBId, a) || Eq(c.EndpointAId, b) || Eq(c.EndpointBId, b));
    }
    private void Cabling(TssRubricTaskDefinition task, List<TssRubricEvidence> facts)
    {
        var required = (scenario.cableTypeRequirements ?? Array.Empty<ScenarioCableTypeRequirement>()).Where(c => c != null && Eq(c.rubricGroup, task.scope)).ToArray();
        if (task.kind == "interconnect")
        {
            foreach (var group in required.Where(c => !string.IsNullOrWhiteSpace(c.crossoverGroupId)).GroupBy(c => c.crossoverGroupId))
                Add(facts, "crossover:" + group.Key, "Inter-floor patch cords: one crossover and one straight-through", group.Any(c => CableStatus(c).IsConnected || CableAttempted(c)), group.All(c => CableStatus(c).IsConnected), Passed("WP1.CableRuns.CrossoverGroup." + group.Key));
            foreach (var path in (scenario.expectedEffectivePaths ?? Array.Empty<ScenarioEffectivePathRequirement>()).Where(p => p != null && Eq(p.requirementId, task.scope)))
            {
                var connected = session.HasEffectivePhysicalPath(session.ResolveScenarioEndpointId(path.endpointAId), session.ResolveScenarioEndpointId(path.endpointBId));
                Add(facts, "path:" + path.requirementId, "Continuous physical inter-floor path", connected || required.Any(c => CableAttempted(c)), connected, connected);
            }
        }
        else foreach (var cable in required)
        {
            var status = CableStatus(cable);
            Add(facts, cable.requirementId, cable.requirementId + ": required cable and endpoints", status.IsConnected || CableAttempted(cable), status.IsConnected, Passed("WP1.CableRuns." + cable.requirementId));
        }
        foreach (var link in (scenario.permanentConnections ?? Array.Empty<ScenarioPermanentCableConnection>()).Where(l => l != null && l.requiresPunchDownTermination && Eq(l.rubricGroup, task.scope)))
        foreach (var endpoint in new[] { link.patchPanelEndpointId, link.wallportEndpointId })
        {
            session.TryGetTerminationModuleState(link.connectionId, endpoint, out var state);
            var attempted = state?.terminals != null && state.terminals.Any(t => t != null && (t.hasConductor || t.isPunched || t.rotationSteps != 0 || t.flipped));
            var provided = state?.terminals != null && state.terminals.Length == 8 && state.terminals.All(t => t != null && t.isPunched);
            Add(facts, link.connectionId + ":" + endpoint, link.connectionId + " termination at " + endpoint, attempted, provided, session.IsTerminationCorrectForResults(link.connectionId, endpoint));
        }
    }

    private void Hardening(string role, List<TssRubricEvidence> facts)
    {
        var d = Device(role);
        var attempted = Touched(d, "hardening") || d != null && (!string.IsNullOrEmpty(d.EnableSecret) || !string.IsNullOrEmpty(d.EnablePassword) || !string.IsNullOrEmpty(d.ConsolePassword) || !string.IsNullOrEmpty(d.VtyPassword) || !string.IsNullOrEmpty(d.Motd) || d.PasswordEncryption || d.DomainLookupDisabled || d.UserPasswords.Count > 0);
        void Check(string key, bool provided, bool correct) => Add(facts, role + ":" + key, role + " " + key, attempted, provided, correct);
        Check("hostname", d != null, d != null && Eq(d.Hostname, profile.ExpectedHostname(role)));
        if (profile.RequirePasswordEncryption) Check("password encryption", Touched(d, "hardening") || d?.PasswordEncryption == true, d?.PasswordEncryption == true);
        if (profile.RequireDomainLookupDisabled) Check("domain lookup disabled", Touched(d, "hardening") || d?.DomainLookupDisabled == true, d?.DomainLookupDisabled == true);
        if (profile.RequireNoEnablePassword) Check("no enable password", d != null, d != null && string.IsNullOrWhiteSpace(d.EnablePassword));
        Check("enable secret", !string.IsNullOrWhiteSpace(d?.EnableSecret), d != null && d.EnableSecret == profile.EnableSecret);
        if (profile.RequireConsoleLogin)
        {
            Check("console password", !string.IsNullOrWhiteSpace(d?.ConsolePassword), d != null && d.ConsolePassword == profile.ConsolePassword);
            Check("console login", !string.IsNullOrWhiteSpace(d?.ConsolePassword) || Touched(d, "hardening"), d?.ConsoleLoginRequired == true);
        }
        if (profile.RequireVtyLogin)
        {
            Check("VTY password", !string.IsNullOrWhiteSpace(d?.VtyPassword), d != null && d.VtyPassword == profile.VtyPassword);
            Check("VTY local login", !string.IsNullOrWhiteSpace(d?.VtyPassword) || Touched(d, "hardening"), d?.VtyLoginRequired == true && d.VtyLoginLocal);
        }
        if (!string.IsNullOrWhiteSpace(profile.LocalUsername))
            Check("local user", d != null && d.UserPasswords.ContainsKey(profile.LocalUsername), d != null && d.UserPasswords.TryGetValue(profile.LocalUsername, out var password) && password == profile.LocalPassword);
        Check("login banner", !string.IsNullOrWhiteSpace(d?.Motd), d != null && TssNetworkWorkPackageEvaluator.BannerMatches(d.Motd, profile.Motd));
    }

    private void Vlans(List<TssRubricEvidence> facts)
    {
        foreach (var role in SwitchRoles())
        foreach (var name in new[] { profile.ManagementVlanName, profile.ReceptionVlanName, profile.DataVlanName, profile.NativeVlanName, profile.DeadVlanName })
        {
            var d = Device(role); var vlan = profile.VlanId(name); var exists = d != null && d.Vlans.ContainsKey(vlan);
            Add(facts, role + ":vlan:" + vlan, role + " VLAN " + vlan + " (" + name + ")", exists || Touched(d, "vlan:" + vlan), exists,
                exists && Eq(d.GetVlanName(vlan), name) && d.IsVlanSuspended(vlan) == (vlan == profile.DeadVlan));
        }
    }
    private void Trunks(List<TssRubricEvidence> facts)
    {
        var roles = new HashSet<string>(SwitchRoles(), StringComparer.OrdinalIgnoreCase);
        foreach (var r in profile.TrunkRequirements.Where(r => r != null && roles.Contains(r.deviceRole) && roles.Contains(r.peerDeviceRole)))
        {
            var d = Device(r.deviceRole); NetworkInterfaceState port = null; d?.Interfaces.TryGetValue(r.interfaceName, out port);
            var expected = new HashSet<int>((r.allowedVlanNames ?? Array.Empty<string>()).Select(profile.VlanId));
            var attempted = Touched(d, "interface:" + r.interfaceName) || port != null && (port.SwitchportModeConfigured || port.IsTrunk || port.AllowedVlans.Count > 0 || port.NativeVlan != 1);
            Add(facts, r.deviceRole + ":" + r.interfaceName, r.deviceRole + " " + r.interfaceName + " trunk mode, native/allowed VLANs and enabled state", attempted, port?.SwitchportModeConfigured == true,
                port != null && port.IsTrunk && port.AdminUp && port.NativeVlan == profile.VlanId(r.nativeVlanName) && port.AllowedVlans.SetEquals(expected));
        }
    }
    private void AccessPorts(string role, List<TssRubricEvidence> facts)
    {
        foreach (var r in profile.RequiredPorts.Where(r => r != null && Eq(r.deviceRole, role)))
        {
            var d = Device(role); NetworkInterfaceState port = null; d?.Interfaces.TryGetValue(r.interfaceName, out port);
            var vlan = new TssNetworkWorkPackageEvaluator(session.NetworkState).VlanFor(r);
            var provided = port?.SwitchportAccessVlanConfigured == true || port != null && port.AccessVlan != 1;
            Add(facts, role + ":" + r.interfaceName, role + " " + r.interfaceName + " access VLAN " + vlan, provided || Touched(d, "interface:" + r.interfaceName), provided, port != null && !port.IsTrunk && port.AccessVlan == vlan);
        }
    }
    private void Subinterfaces(List<TssRubricEvidence> facts)
    {
        var d = Device(profile.RouterRole); NetworkInterfaceState parent = null; d?.Interfaces.TryGetValue(profile.RouterParentInterface, out parent);
        Add(facts, "router-parent", profile.RouterParentInterface + " enabled without an IP address", parent?.AdminUp == true || Touched(d, "interface:" + profile.RouterParentInterface), parent?.AdminUp == true || Touched(d, "interface:" + profile.RouterParentInterface), parent != null && parent.AdminUp && string.IsNullOrWhiteSpace(parent.Address));
        foreach (var r in profile.RouterSubinterfaceRequirements)
        {
            var vlan = profile.VlanId(r.vlanName); var address = profile.NetworkAddress(r.networkName, r.addressSuffix);
            var iface = d?.Interfaces.Values.FirstOrDefault(i => i.Name.StartsWith(profile.RouterParentInterface + ".", StringComparison.OrdinalIgnoreCase) && i.Dot1qVlan == vlan)
                ?? d?.Interfaces.Values.FirstOrDefault(i => Eq(i.Name, profile.RouterParentInterface + "." + vlan));
            var provided = iface != null && iface.Dot1qVlan > 0 && !string.IsNullOrWhiteSpace(iface.Address);
            Add(facts, "subinterface:" + vlan, profile.RouterParentInterface + " subinterface for " + r.vlanName + ": assigned encapsulation, address and mask", iface != null, provided, provided && iface.Dot1qVlan == vlan && iface.Address == address && iface.Mask == r.mask);
        }
    }
    private void Wan(List<TssRubricEvidence> facts)
    {
        var d = Device(profile.RouterRole); NetworkInterfaceState iface = null; d?.Interfaces.TryGetValue(profile.RouterWanInterface, out iface);
        var attempted = !string.IsNullOrWhiteSpace(iface?.Address) || Touched(d, "interface:" + profile.RouterWanInterface);
        Add(facts, "wan-address", profile.RouterWanInterface + " customer IP address", attempted, !string.IsNullOrWhiteSpace(iface?.Address), iface != null && iface.Address == profile.WanCustomerAddress);
        Add(facts, "wan-mask", profile.RouterWanInterface + " /30 mask", attempted, !string.IsNullOrWhiteSpace(iface?.Mask), iface != null && iface.Mask == "255.255.255.252");
    }
    private void DefaultRoute(List<TssRubricEvidence> facts)
    {
        var d = Device(profile.RouterRole);
        var routes = d?.Routes.Where(r => r.Network == "0.0.0.0" && r.Mask == "0.0.0.0").ToArray() ?? Array.Empty<NetworkRouteState>();
        Add(facts, "default-route", "Default route to the assigned provider address", d?.Routes.Count > 0 || Touched(d, "routing"), routes.Length > 0, routes.Any(r => r.NextHop == profile.WanProviderAddress));
    }
    private void Wireless(List<TssRubricEvidence> facts)
    {
        var ap = session.NetworkState.AccessPoint;
        var attempted = ap.SettingsAttempted || ap.WirelessSettingsConfigured;
        Add(facts, "ssid", "Assigned SSID", attempted, !string.IsNullOrWhiteSpace(ap.SubmittedSsid), ap.WirelessSettingsConfigured || ap.SubmittedSsid == profile.Ssid);
        Add(facts, "psk", "Assigned WPA2-PSK passphrase", attempted, !string.IsNullOrWhiteSpace(ap.SubmittedPassphrase), ap.WirelessSettingsConfigured || ap.SubmittedPassphrase == profile.WifiPassphrase);
        Add(facts, "channel", "Assigned wireless channel", attempted, !string.IsNullOrWhiteSpace(ap.SubmittedChannel), ap.WirelessSettingsConfigured || int.TryParse(ap.SubmittedChannel, out var channel) && channel == profile.WirelessChannel);
    }
    private void WirelessSecurity(List<TssRubricEvidence> facts)
    {
        var ap = session.NetworkState.AccessPoint;
        var attempted = ap.SettingsAttempted || ap.AdminPasswordChanged || ap.WpsDisabled;
        Add(facts, "wps", "WPS disabled", attempted, ap.SettingsAttempted || ap.WpsDisabled, ap.WpsDisabled);
        Add(facts, "ap-admin", "Administrator password changed to the assigned value", attempted, !string.IsNullOrWhiteSpace(ap.SubmittedAdminPassword), ap.AdminPasswordChanged);
    }
}
