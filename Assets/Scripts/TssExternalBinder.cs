using System;
using System.Runtime.InteropServices;
using UnityEngine;

public static class TssExternalBinder
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void TssBinder_Open();
    [DllImport("__Internal")] private static extern void TssBinder_Update(string json);
#endif

    public static void Open()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        TssBinder_Open();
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
            network = profile == null ? null : new BinderNetwork
            {
                managementVlan = profile.ManagementVlan, receptionVlan = profile.ReceptionVlan,
                dataVlan = profile.DataVlan, nativeVlan = profile.NativeVlan, deadVlan = profile.DeadVlan,
                managementNetwork = profile.ManagementNetwork, receptionNetwork = profile.ReceptionNetwork,
                dataNetwork = profile.DataNetwork, wanCustomerAddress = profile.WanCustomerAddress,
                wanProviderAddress = profile.WanProviderAddress, circuitId = profile.CircuitId,
                enableSecret = profile.EnableSecret, consolePassword = profile.ConsolePassword,
                vtyPassword = profile.VtyPassword, localUsername = profile.LocalUsername,
                localPassword = profile.LocalPassword, motd = profile.Motd, ssid = profile.Ssid,
                wifiPassphrase = profile.WifiPassphrase, apAdminPassword = profile.ApAdminPassword,
                wirelessChannel = profile.WirelessChannel, apManagementAddress = profile.ApManagementAddress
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
        public BinderNetwork network;
    }

    [Serializable] private sealed class BinderNetwork
    {
        public int managementVlan, receptionVlan, dataVlan, nativeVlan, deadVlan, wirelessChannel;
        public string managementNetwork, receptionNetwork, dataNetwork, wanCustomerAddress, wanProviderAddress;
        public string circuitId, enableSecret, consolePassword, vtyPassword, localUsername, localPassword;
        public string motd, ssid, wifiPassphrase, apAdminPassword, apManagementAddress;
    }
}
