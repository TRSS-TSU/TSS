using UnityEngine;
using UnityEngine.UI;

/// <summary>Populates the MainMenuRoom binder prefab with fixed, fictional example values.</summary>
public sealed class TssMenuRoomSampleBinder : MonoBehaviour
{
    public int initialTab;
    public bool wallDisplay;
    public bool bakedContent;
    private TssScenarioDefinition _scenario;
    private ScrollRect _binderScroll;

    private void Awake()
    {
        if (!bakedContent) BuildExampleData();
        WireTabs();
        _binderScroll = transform.Find("BinderViewport")?.GetComponent<ScrollRect>();
        if (!wallDisplay) EnsureCloseButton();
        ShowTab(initialTab);

        var title = transform.Find("PanelTitle")?.GetComponent<Text>();
        if (title && !wallDisplay)
            title.text = "SAMPLE TRAINING BINDER";
    }

    private void BuildExampleData()
    {
        var config = new NetworkScenarioConfig
        {
            profileSeed = 1042,
            circuitId = "EX-1042-01",
            ssid = "TSS-DEMO-GUEST",
            wifiPassphrase = "Demo-WiFi-882!",
            wirelessChannel = 11,
            apAdminPassword = "DemoAP-482!",
            enableSecret = "DemoEnable-731!",
            consolePassword = "DemoConsole-526!",
            vtyPassword = "DemoVTY-394!",
            localUsername = "netadmin",
            localPassword = "DemoLocal-615!",
            motd = "AUTHORIZED TRAINING ACCESS ONLY",
            managementVlanName = "Management",
            receptionVlanName = "Reception",
            dataVlanName = "Data",
            nativeVlanName = "Native",
            deadVlanName = "Dead_Vlan",
            dhcpNetworkNames = new[] { "Reception" },
            vlanMinimum = 100,
            vlanMaximum = 390
        };

        var profile = TssNetworkRunProfile.Create(config.profileSeed, config, "DEMO-STUDENT");
        _scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        _scenario.scenarioId = "DEMO-1042";
        _scenario.displayName = "Fictional Training Example";
        _scenario.networkScenario = config;
        _scenario.namingRows = new[]
        {
            new ScenarioNamingEntry { rackId = "Rack01", slot = "Rear U38", device = "Rack PDU", assignedName = "PDU1", rationale = "Power equipment at the upper rear." },
            new ScenarioNamingEntry { rackId = "Rack01", slot = "Front U40", device = "Patch Panel", assignedName = "Patch1", rationale = "Above the access switch it feeds." },
            new ScenarioNamingEntry { rackId = "Rack01", slot = "Front U38-U35", device = "Access Switch", assignedName = "AN-1", rationale = "Ground-floor access node." },
            new ScenarioNamingEntry { rackId = "Rack01", slot = "Front U34-U31", device = "Router", assignedName = "CN-1", rationale = "Routes VLANs and connects to the provider." },
            new ScenarioNamingEntry { rackId = "Rack02", slot = "Rear U38", device = "Rack PDU", assignedName = "PDU2", rationale = "Power equipment at the upper rear." },
            new ScenarioNamingEntry { rackId = "Rack02", slot = "Front U38-U35", device = "Access Switch", assignedName = "AN-2", rationale = "Second-floor access node." }
        };
        _scenario.cableSchedule = new[]
        {
            new ScenarioCableScheduleEntry { fromEndpoint = "AN-1", fromPort = "Fa0/1", toEndpoint = "AN-2", toPort = "Fa0/1", cableType = "Crossover" },
            new ScenarioCableScheduleEntry { fromEndpoint = "IT1", fromPort = "NIC", toEndpoint = "AN-1", toPort = "Fa0/2", cableType = "Straight" },
            new ScenarioCableScheduleEntry { fromEndpoint = "WAP-DEMO", fromPort = "Ethernet", toEndpoint = "AN-1", toPort = "Fa0/6", cableType = "Straight" }
        };
        _scenario.binderReference = new TssBinderReferenceContent
        {
            namingAndRacks = new TssBinderNamingContent
            {
                scenarioHeading = "EXAMPLE INSTALLATION  /  {ScenarioId}",
                intro = "Fictional rack and device labels for demonstrating the binder layout."
            },
            vlans = new TssBinderVlanContent
            {
                scenarioHeading = "VLAN ASSIGNMENT  /  {ScenarioId}",
                intro = "Example VLAN plan. Native VLAN is used only on trunks; unused switch ports are placed in the dead VLAN and shut down.",
                endingParagraph = "Example trunk: allow {ManagementVlan}, {ReceptionVlan}, and {DataVlan}; native VLAN {NativeVlan}. Unused ports: access VLAN {DeadVlan} and shutdown."
            },
            ipPlan = new TssBinderIpPlanContent
            {
                scenarioHeading = "ADDRESSING PLAN  /  {ScenarioId}",
                hostAddressesHeading = "DEMO HOST ADDRESSES",
                paragraph = "All values on this page are fictional and fixed for this demonstration."
            },
            cableSchedule = new TssBinderCableScheduleContent
            {
                scenarioHeading = "SAMPLE CABLE SCHEDULE  /  {ScenarioId}",
                introParagraph = "A short example schedule. Match both endpoints and cable types before connecting."
            },
            circuitLetter = new TssBinderTabContent
            {
                scenarioHeading = "CARRIER HANDOFF  /  {ScenarioId}",
                intro = "Fictional point-to-point addressing for the demonstration router.",
                note = "Configure the customer address on the router. Use the provider address as the next hop.",
                rows = new[]
                {
                    new TssBinderReferenceRow { label = "Circuit ID", value = "{CircuitId}" },
                    new TssBinderReferenceRow { label = "Customer WAN address", value = "{WanCustomerAddress}/30" },
                    new TssBinderReferenceRow { label = "Provider next hop", value = "{WanProviderAddress}" },
                    new TssBinderReferenceRow { label = "Subnet mask", value = "255.255.255.252" }
                }
            },
            wireless = new TssBinderTabContent
            {
                scenarioHeading = "WIRELESS SETTINGS  /  {ScenarioId}",
                intro = "Fictional guest wireless settings for a demonstration access point.",
                note = "Use the assigned channel, disable WPS, and change the default administrator password.",
                rows = new[]
                {
                    new TssBinderReferenceRow { label = "AP name", value = "WAP-DEMO" },
                    new TssBinderReferenceRow { label = "SSID", value = "{Ssid}" },
                    new TssBinderReferenceRow { label = "Security", value = "WPA2-PSK (AES)" },
                    new TssBinderReferenceRow { label = "Passphrase", value = "{WifiPassphrase}" },
                    new TssBinderReferenceRow { label = "Channel", value = "{WirelessChannel}  /  2.4 GHz" },
                    new TssBinderReferenceRow { label = "WPS", value = "DISABLED" },
                    new TssBinderReferenceRow { label = "Admin username", value = "netadmin" },
                    new TssBinderReferenceRow { label = "New admin password", value = "{ApAdminPassword}" },
                    new TssBinderReferenceRow { label = "Management address", value = "{ApManagementAddress}" }
                }
            },
            credentials = new TssBinderTabContent
            {
                scenarioHeading = "DEVICE CREDENTIALS  /  {ScenarioId}",
                intro = "Fictional credentials for this example only. Do not reuse these values in a real system.",
                note = "Apply the device credentials consistently, encrypt stored passwords, and save the running configuration.",
                rows = new[]
                {
                    new TssBinderReferenceRow { label = "Enable secret", value = "{EnableSecret}" },
                    new TssBinderReferenceRow { label = "Console password", value = "{ConsolePassword}" },
                    new TssBinderReferenceRow { label = "VTY password", value = "{VtyPassword}" },
                    new TssBinderReferenceRow { label = "Local username", value = "netadmin" },
                    new TssBinderReferenceRow { label = "Local password", value = "DemoLocal-615!" },
                    new TssBinderReferenceRow { label = "MOTD banner", value = "{Motd}" },
                    new TssBinderReferenceRow { label = "Password storage", value = "service password-encryption" },
                    new TssBinderReferenceRow { label = "DNS lookup", value = "no ip domain-lookup" }
                }
            }
        };

        foreach (var presenter in GetComponentsInChildren<TssNamingTabPresenter>(true)) presenter.SetValues(_scenario);
        foreach (var presenter in GetComponentsInChildren<TssVlanTabPresenter>(true))
            presenter.SetValues(_scenario.scenarioId, profile.ManagementVlan, profile.ReceptionVlan, profile.DataVlan, profile.NativeVlan, profile.DeadVlan, _scenario.binderReference.vlans, profile);
        foreach (var presenter in GetComponentsInChildren<TssIpPlanTabPresenter>(true)) presenter.SetValues(_scenario.scenarioId, profile, _scenario.binderReference.ipPlan);
        foreach (var presenter in GetComponentsInChildren<TssCableScheduleTabPresenter>(true)) presenter.SetValues(_scenario.scenarioId, profile, _scenario.cableSchedule, _scenario.binderReference.cableSchedule);
        foreach (var presenter in GetComponentsInChildren<TssBinderReferenceTabPresenter>(true)) presenter.SetValues(_scenario, profile);
    }

    private void WireTabs()
    {
        var tabs = transform.Find("BinderTabs");
        if (!tabs) return;
        for (var i = 0; i < tabs.childCount; i++)
        {
            var index = i;
            var button = tabs.GetChild(i).GetComponent<Button>();
            if (!button) continue;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => ShowTab(index));
        }
    }

    public void ShowTab(int index)
    {
        var content = transform.Find("BinderViewport/BinderContent");
        var tabs = transform.Find("BinderTabs");
        if (!content) return;
        for (var i = 0; i < content.childCount; i++)
            content.GetChild(i).gameObject.SetActive(i == index);
        if (!tabs) return;
        for (var i = 0; i < tabs.childCount; i++)
        {
            var image = tabs.GetChild(i).GetComponent<Image>();
            if (image) image.color = i == index ? new Color(.12f, .48f, .56f) : new Color(.08f, .15f, .20f);
        }
        if (_binderScroll) _binderScroll.verticalNormalizedPosition = 1f;
    }

    private void EnsureCloseButton()
    {
        var existing = transform.Find("Close Sample Binder");
        if (existing)
        {
            var existingButton = existing.GetComponent<Button>();
            if (existingButton) existingButton.onClick.AddListener(() => gameObject.SetActive(false));
            return;
        }

        var close = new GameObject("Close Sample Binder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        close.transform.SetParent(transform, false);
        var rect = close.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-26f, -26f);
        rect.sizeDelta = new Vector2(210f, 56f);
        var image = close.GetComponent<Image>();
        image.color = new Color(.12f, .31f, .39f, .98f);
        var button = close.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => gameObject.SetActive(false));
        var label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
        label.transform.SetParent(close.transform, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(8f, 4f);
        label.rectTransform.offsetMax = new Vector2(-8f, -4f);
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 22;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleCenter;
        label.text = "CLOSE BINDER  /  ESC";
        label.raycastTarget = false;
    }

    private void OnDestroy()
    {
        if (_scenario) Destroy(_scenario);
    }
}
