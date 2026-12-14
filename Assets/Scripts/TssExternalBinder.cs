using System;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;

public static class TssExternalBinder
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern int TssBinder_Open();
    [DllImport("__Internal")] private static extern void TssBinder_Update(string json);
#endif

    public static bool PopupBlocked { get; private set; }

    public static bool Open()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        PopupBlocked = TssBinder_Open() == 0;
        return !PopupBlocked;
#else
        return true;
#endif
    }

    public static void Update(TssScenarioDefinition scenario, TssNetworkRunProfile profile)
    {
        if (!scenario) return;
        var data = new BinderData
        {
            type = "TSS_BINDER_DATA", schema = "tss-binder-v1",
            scenarioId = scenario.scenarioId, title = scenario.displayName,
            binder = scenario.binderReference,
            namingRows = scenario.namingRows ?? Array.Empty<ScenarioNamingEntry>(),
            cableSchedule = (scenario.cableSchedule ?? Array.Empty<ScenarioCableScheduleEntry>())
                .Where(x => x != null).Select(x => new BinderCableRow
                {
                    fromEndpoint = DisplayName(x.fromEndpoint),
                    fromPort = DisplayPortFor(x.fromEndpoint, x.fromPort, x.toEndpoint, profile),
                    toEndpoint = DisplayName(x.toEndpoint),
                    toPort = DisplayPortFor(x.toEndpoint, x.toPort, x.fromEndpoint, profile),
                    cableType = x.cableType
                }).ToArray(),
            network = profile == null ? null : new BinderNetwork
            {
                managementVlan = profile.ManagementVlan, receptionVlan = profile.ReceptionVlan,
                dataVlan = profile.DataVlan, nativeVlan = profile.NativeVlan, deadVlan = profile.DeadVlan,
                managementVlanName = profile.ManagementVlanName, receptionVlanName = profile.ReceptionVlanName,
                dataVlanName = profile.DataVlanName, nativeVlanName = profile.NativeVlanName,
                deadVlanName = profile.DeadVlanName,
                managementNetwork = profile.ManagementNetwork, receptionNetwork = profile.ReceptionNetwork,
                dataNetwork = profile.DataNetwork, wanCustomerAddress = profile.WanCustomerAddress,
                wanProviderAddress = profile.WanProviderAddress, circuitId = profile.CircuitId,
                enableSecret = profile.EnableSecret, consolePassword = profile.ConsolePassword,
                vtyPassword = profile.VtyPassword, localUsername = profile.LocalUsername,
                localPassword = profile.LocalPassword, motd = profile.Motd, ssid = profile.Ssid,
                wifiPassphrase = profile.WifiPassphrase, apAdminPassword = profile.ApAdminPassword,
                wirelessChannel = profile.WirelessChannel, apManagementAddress = profile.ApManagementAddress,
                testLaptopAddress = profile.TestLaptopAddress,
                hostAddresses = profile.EndpointAddresses
                    .Where(x => !string.Equals(x.Key, "AP-1", StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(x.Key, "TestLaptop", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => HostOrder(x.Key)).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(x => new BinderAddress
                    {
                        name = x.Key, address = x.Value, vlan = VlanForAddress(x.Value, profile),
                        mask = "255.255.255.0", gateway = EndpointNetworkState.GatewayFor(x.Value, profile),
                        switchport = SwitchportFor(x.Key, profile)
                    }).ToArray()
            }
        };
#if UNITY_WEBGL && !UNITY_EDITOR
        TssBinder_Update(JsonUtility.ToJson(data));
#endif
    }

    [Serializable] private sealed class BinderData
    {
        public string type, schema, scenarioId, title;
        public TssBinderReferenceContent binder;
        public ScenarioNamingEntry[] namingRows;
        public BinderCableRow[] cableSchedule;
        public BinderNetwork network;
    }

    [Serializable] private sealed class BinderNetwork
    {
        public int managementVlan, receptionVlan, dataVlan, nativeVlan, deadVlan, wirelessChannel;
        public string managementVlanName, receptionVlanName, dataVlanName, nativeVlanName, deadVlanName;
        public string managementNetwork, receptionNetwork, dataNetwork, wanCustomerAddress, wanProviderAddress;
        public string circuitId, enableSecret, consolePassword, vtyPassword, localUsername, localPassword;
        public string motd, ssid, wifiPassphrase, apAdminPassword, apManagementAddress, testLaptopAddress;
        public BinderAddress[] hostAddresses;
    }

    [Serializable] private sealed class BinderAddress
    {
        public string name, address, mask, gateway, switchport;
        public int vlan;
    }

    [Serializable] private sealed class BinderCableRow
    {
        public string fromEndpoint, fromPort, toEndpoint, toPort, cableType;
    }

    private static string DisplayName(string value) => (value ?? string.Empty)
        .Replace("Mount", "Wallport").Replace("Patch1", "Patch Panel 1").Replace("Patch2", "Patch Panel 2");

    private static string DisplayPortFor(string endpoint, string fallback, string connectedEndpoint, TssNetworkRunProfile profile)
    {
        foreach (var required in profile?.RequiredPorts ?? Array.Empty<NetworkRequiredPort>())
            if (string.Equals(required.deviceRole, endpoint, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(required.endpointId, connectedEndpoint, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(required.interfaceName))
                return required.interfaceName;
        return (fallback ?? string.Empty).Replace("Punch", "Port");
    }

    private static int HostOrder(string host)
    {
        var index = Array.FindIndex(new[] { "IT1", "IT2", "Reception1", "Reception2", "Data1", "Data2", "Data3" },
            value => string.Equals(value, host, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? 7 : index;
    }

    private static int VlanForAddress(string address, TssNetworkRunProfile profile)
    {
        if (address.StartsWith(profile.ManagementNetwork + ".", StringComparison.Ordinal)) return profile.ManagementVlan;
        if (address.StartsWith(profile.ReceptionNetwork + ".", StringComparison.Ordinal)) return profile.ReceptionVlan;
        if (address.StartsWith(profile.DataNetwork + ".", StringComparison.Ordinal)) return profile.DataVlan;
        return 0;
    }

    private static string SwitchportFor(string endpointId, TssNetworkRunProfile profile)
    {
        foreach (var port in profile.RequiredPorts ?? Array.Empty<NetworkRequiredPort>())
            if (string.Equals(port.endpointId, endpointId, StringComparison.OrdinalIgnoreCase))
            {
                var name = port.interfaceName ?? string.Empty;
                var number = name.StartsWith("Fa0/", StringComparison.OrdinalIgnoreCase) ? name.Substring(4) : name;
                return port.deviceRole + " Port " + number + " (" + name + ")";
            }
        return string.Empty;
    }
}
