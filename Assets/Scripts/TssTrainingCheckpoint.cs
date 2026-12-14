using System;
using System.Collections;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;

// This data contains stable scene/catalog IDs and logical state. Unity objects are rebuilt by the existing gameplay APIs.
[Preserve]
public sealed class TssTrainingCheckpoint
{
    public const int Version = 1;
    public int version = Version;
    public string run, scenario, revision, student, heldItem, heldCable;
    public int seed, nextCable;
    public float elapsed;
    public Placement[] racks, stations;
    public Cable[] cables, cableAttempts;
    public string[] placementAttempts, evidence;
    public TssTerminationModuleState[] terminations;
    public bool[] terminationCorrect;
    public NetworkDeviceState[] devices;
    public EndpointNetworkState[] endpoints;
    public TssWirelessAccessPointState accessPoint;
    public bool providerConnected;

    [Preserve]
    public sealed class Placement
    {
        public string location, equipment, name, id;
        public int unit, anchor = -1;
    }

    [Preserve]
    public sealed class Cable
    {
        public string id, asset, a, b;
        public TssCableType type;
        public static Cable From(TssPhysicalConnectionRecord record) => new()
        {
            id = record.ConnectionId, asset = record.Cable ? record.Cable.cableId : null,
            a = record.EndpointAId, b = record.EndpointBId, type = record.CableType
        };
    }

    public static TssTrainingCheckpoint Decode(string json) =>
        JsonConvert.DeserializeObject<TssTrainingCheckpoint>(json, new JsonSerializerSettings { MaxDepth = 32 });

    public string Encode() => JsonConvert.SerializeObject(this);
}

public sealed partial class TssTrainingSession
{
    internal static TssTrainingCheckpoint PendingCheckpoint;
    internal static string RestoreError;
    public string RunId { get; private set; }
    private Coroutine _checkpointDelay;

    public TssTrainingCheckpoint CaptureCheckpoint()
    {
        var stations = FindObjectsByType<EndpointPlacementStation>(FindObjectsSortMode.None).ToLookup(s => s.StationId);
        var terminations = GetTerminationModuleStates().ToArray();
        return new TssTrainingCheckpoint
        {
            run = RunId, scenario = Scenario.scenarioId, revision = Scenario.CheckpointRevision,
            student = StudentId, seed = NetworkProfile?.Seed ?? 0, elapsed = ElapsedScenarioSeconds,
            nextCable = _nextConnectionNumber, heldItem = HeldItem ? HeldItem.equipmentId : null,
            heldCable = HeldCable ? HeldCable.cableId : null,
            racks = Installed.Select(r => new TssTrainingCheckpoint.Placement
                { location = r.RackId, equipment = r.Equipment.equipmentId, unit = r.StartingU, name = r.DeviceName }).ToArray(),
            stations = EndpointPlacements.Select(r => new TssTrainingCheckpoint.Placement
                { location = r.StationId, equipment = r.Equipment.equipmentId, id = r.PlacementId, name = r.DeviceName,
                    anchor = stations[r.StationId].FirstOrDefault()?.CaptureAnchor(r.PlacementId, r.Equipment) ?? -1 }).ToArray(),
            cables = PhysicalConnections.Where(c => !c.IsPermanent).Select(TssTrainingCheckpoint.Cable.From).ToArray(),
            cableAttempts = RubricCableAttempts.Select(TssTrainingCheckpoint.Cable.From).ToArray(),
            placementAttempts = RubricPlacementAttempts.ToArray(),
            terminations = terminations,
            terminationCorrect = terminations.Select(state =>
                _terminationResults.TryGetValue(TerminationKey(state.connectionId, state.endpointId), out var correct) && correct).ToArray(),
            devices = NetworkState?.Devices.ToArray(), endpoints = NetworkState?.Endpoints.ToArray(),
            evidence = NetworkState?.Evidence.ToArray(), accessPoint = NetworkState?.AccessPoint,
            providerConnected = NetworkState?.ProviderDemarcConnected ?? false
        };
    }

    private bool ResumeCheckpoint()
    {
        var saved = PendingCheckpoint;
        PendingCheckpoint = null;
        if (saved == null) return true;
        try
        {
            RestoreCheckpoint(saved);
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("[TSS checkpoint] " + error.Message);
            RestoreError = "This checkpoint could not be restored with the current scenario.";
            SceneManager.LoadScene("MainScene");
            return false;
        }
    }

    public void RestoreCheckpoint(TssTrainingCheckpoint saved)
    {
        Require(saved.version == TssTrainingCheckpoint.Version && saved.scenario == Scenario.scenarioId &&
            saved.revision == Scenario.CheckpointRevision && StudentId == saved.student &&
            saved.seed == (NetworkProfile?.Seed ?? 0) && Guid.TryParseExact(saved.run, "N", out _) &&
            saved.elapsed >= 0 && float.IsFinite(saved.elapsed), "Checkpoint identity is incompatible.");
        var equipment = GetScenarioInventory().ToDictionary(e => e.equipment.equipmentId, e => e.equipment);
        var cableAssets = GetScenarioCableInventory().ToDictionary(c => c.cable.cableId, c => c.cable);
        var racks = FindObjectsByType<RackMountController>(FindObjectsSortMode.None).ToLookup(r => r.RackId);
        var stations = FindObjectsByType<EndpointPlacementStation>(FindObjectsSortMode.None).ToLookup(s => s.StationId);
        foreach (var placement in saved.racks)
        {
            var rack = racks[placement.location].Single();
            Require(TryCheckout(equipment[placement.equipment], out _) &&
                TryInstallHeld(rack, placement.unit, placement.name, out _), "Rack placement could not be restored.");
        }
        foreach (var placement in saved.stations)
        {
            var station = stations[placement.location].Single();
            Require(placement.id != null && placement.id.StartsWith(placement.location + ":" + placement.equipment + ":", StringComparison.Ordinal) &&
                TryCheckout(equipment[placement.equipment], out _) &&
                station.TryPlaceHeldForDeveloper(placement.name, out _, out _, placement.id, placement.anchor), "Station placement could not be restored.");
        }
        for (var i = 0; i < saved.terminations.Length; i++)
            Require(SetTerminationModuleState(saved.terminations[i], saved.terminationCorrect[i], out _, false), "Termination could not be restored.");
        var endpoints = FindObjectsByType<TssPortEndpoint>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(e => e.gameObject.activeInHierarchy).ToLookup(e => e.EndpointId);
        foreach (var cable in saved.cables)
        {
            var a = endpoints[cable.a].Single();
            var b = endpoints[cable.b].Single();
            Require(TryCheckoutCable(cableAssets[cable.asset], out _, false) &&
                TryUsePort(a, out _, false) && TryUsePort(b, out _, false, cable.id), "Cable could not be restored.");
        }
        if (!string.IsNullOrEmpty(saved.heldItem)) Require(TryCheckout(equipment[saved.heldItem], out _), "Carried equipment could not be restored.");
        if (!string.IsNullOrEmpty(saved.heldCable)) Require(TryCheckoutCable(cableAssets[saved.heldCable], out _, false), "Carried cable could not be restored.");
        RubricPlacementAttempts.Clear();
        RubricPlacementAttempts.UnionWith(saved.placementAttempts);
        RubricCableAttempts.Clear();
        foreach (var cable in saved.cableAttempts)
            RubricCableAttempts.Add(new TssPhysicalConnectionRecord(cable.id,
                string.IsNullOrEmpty(cable.asset) ? null : cableAssets[cable.asset], cable.type, cable.a, cable.b, null));
        if (NetworkState != null)
        {
            NetworkState.RestoreCheckpoint(saved.devices, saved.endpoints, saved.evidence, saved.accessPoint);
            NetworkState.SetProviderDemarcConnected(saved.providerConnected);
            foreach (var device in NetworkState.Devices)
            {
                device.Mode = TssNetworkCliMode.UserExec;
                device.AwaitingConsolePassword = device.AwaitingEnablePassword = false;
                device.SelectedInterfaces.Clear();
                device.SelectedLine = null;
                device.SelectedVlan = 0;
            }
        }
        _nextConnectionNumber = Mathf.Max(1, saved.nextCable);
        _scenarioStartedAt = Time.time - saved.elapsed;
        RunId = saved.run;
        NotifyNetworkStateChanged();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal void QueueCheckpoint()
    {
        if (!TssCorrectionSession.GetState().canSave || _checkpointDelay != null) return;
        _checkpointDelay = StartCoroutine(SaveAfterChanges());
    }

    private IEnumerator SaveAfterChanges()
    {
        yield return new WaitForSecondsRealtime(.6f);
        while (TssCorrectionSession.GetState().busy) yield return null;
        _checkpointDelay = null;
        SaveCheckpoint(false);
    }

    public void SaveCheckpoint(bool manual)
    {
        if (!Scenario || !TssCorrectionSession.GetState().CanSave) return;
        var saved = CaptureCheckpoint();
        TssCorrectionSession.Save(saved.Encode(), manual);
    }
}
