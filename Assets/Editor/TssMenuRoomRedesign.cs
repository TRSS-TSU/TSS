using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// In-place presentation upgrade. Keeps the existing player rig, exhibits and launch menu.
public static class TssMenuRoomRedesign
{
    const string ScenePath = "Assets/Scenes/MainMenuRoom.unity";
    const string MaterialFolder = "Assets/Materials/MenuRoom";
    static readonly Color Ink = new Color(.035f, .055f, .075f);
    static readonly Color Slate = new Color(.095f, .14f, .18f);
    static readonly Color White = new Color(.88f, .94f, .97f);
    static readonly Color[] Accents = { new Color(.91f, .64f, .29f), new Color(.25f, .77f, .79f), new Color(.42f, .66f, .97f), new Color(.65f, .58f, .94f) };
    static Transform design;

    [MenuItem("TSS/Scene Tools/Main Menu Room/Redesign")]
    public static void Apply()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before redesigning the room.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var room = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<TssMenuRoom>(true)).FirstOrDefault();
        if (!room || scene.path != ScenePath) throw new InvalidOperationException("Open MainMenuRoom first.");
        if (GameObject.Find("04 Capstone Briefing Design")) throw new InvalidOperationException("The redesign is already applied. Edit its scene objects directly.");
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Redesign MainMenuRoom");
        int group = Undo.GetCurrentGroup();
        Undo.RegisterFullObjectHierarchyUndo(room.gameObject, "Update briefings");
        design = new GameObject("04 Capstone Briefing Design").transform;
        Undo.RegisterCreatedObjectUndo(design.gameObject, "Create briefing design");
        EnsureMaterials();

        // Replace sparse labels and suspended shelves with a coherent display system.
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponent<TextMesh>() || root.name.EndsWith(" Plinth"))
            { Undo.RecordObject(root, "Hide superseded presentation"); root.SetActive(false); }
        var controls = GameObject.Find("Controls Display");
        if (controls) { Undo.RecordObject(controls, "Replace controls board"); controls.SetActive(false); }
        foreach (var name in new[] { "North Wall", "West Wall", "East Wall", "South Wall Left", "South Wall Right", "Ceiling" })
            Paint(GameObject.Find(name), "Wall");
        Paint(GameObject.Find("Floor"), "Floor");

        // North wall: distinct Layer 2, Layer 3 and wireless bays.
        Board("Layer 2 Header", new Vector3(-4.8f, 2.65f, 4.77f), "02  /  LAYER 2", "HARDEN  /  SEGMENT  /  SWITCH", Accents[1], 3.85f);
        Board("Layer 3 Header", new Vector3(0, 2.65f, 4.77f), "03  /  LAYER 3", "ROUTE  /  CONNECT  /  VERIFY", Accents[2], 3.85f);
        Board("Wireless Header", new Vector3(4.8f, 2.65f, 4.77f), "04  /  WIRELESS", "INSTALL  /  SECURE  /  PROVE", Accents[3], 3.85f);
        MoveExhibit("Switch Display", new Vector3(-4.8f, 1.17f, 3.4f), "SWITCH / LAYER 2", Accents[1]);
        MoveExhibit("Router Display", new Vector3(0, 1.17f, 3.4f), "ROUTER / LAYER 3", Accents[2]);
        MoveExhibit("Access Point Display", new Vector3(4.8f, 1.17f, 3.4f), "GUEST ACCESS POINT", Accents[3]);

        // Rack remains accessible from both sides; a central briefing desk anchors the route.
        Move("Empty Rack", new Vector3(-5.4f, 0, -.1f));
        Move("Pre-installed Patch Panel", new Vector3(-5.4f, 2.29f, -.32f));
        Board("Physical Header", new Vector3(-7.32f, 2.8f, -.1f), "01  /  PHYSICAL", "PLACE  /  NAME  /  CABLE", Accents[0], 3.2f, -90);
        Move("Workstation Briefing", new Vector3(0, 0, -.25f));
        WorldText("Mission Desk Label", "MISSION BRIEFING", new Vector3(0, 1.7f, -.2f), .029f, White);
        WorldText("Mission Desk Subtitle", "BUILDING 1042 / START HERE", new Vector3(0, 1.5f, -.2f), .017f, Accents[1]);
        MoveExhibit("Printer Display", new Vector3(-5.7f, .86f, -2.8f), "PRINTER / USER EQUIPMENT", Accents[0], false);
        MoveExhibit("Workstation Display", new Vector3(-3.7f, .86f, -2.8f), "PC / ENDPOINT VERIFICATION", Accents[0], false);
        MoveExhibit("Server Display", new Vector3(6.1f, 1.15f, .7f), "SERVER", Accents[0], true, 90);
        MoveExhibit("PDU Display", new Vector3(6.1f, 1.15f, -1.1f), "POWER DISTRIBUTION", Accents[0], true, 90);
        MoveExhibit("Cable Tray Display", new Vector3(6.1f, 1.15f, -2.9f), "CABLE MANAGEMENT", Accents[0], true, 90);
        MoveExhibit("Patch Panel Display", new Vector3(2.7f, .95f, -.8f), "STRUCTURED CABLING", Accents[0]);
        Board("Controls Header", new Vector3(-1.3f, 2f, -4.8f), "ROOM CONTROLS", "WASD  Move\nHold right mouse  Look\nHover  Highlight / Left click  Inspect\nEsc  Return to room", White, 3.8f, 180);
        var controlsTarget = design.Find("Controls Header").GetComponent<Collider>();
        var door = GameObject.Find("Exit Door - Scenario Selection");
        Paint(door, "Panel");
        Board("Launch Header", new Vector3(4.5f, 2.9f, -4.7f), "BEGIN INSTALLATION", "ENTER NAME / NUMBER / SCENARIO", Accents[1], 3.5f, 180);
        Cube("Launch Threshold", new Vector3(4.5f, .015f, -3.9f), new Vector3(2f, .025f, .12f), "Teal");
        for (int i = 0; i < 3; i++)
        {
            float x = -4.8f + i * 4.8f;
            Cube("Bay Floor Marker " + i, new Vector3(x, .012f, 2.25f), new Vector3(3.4f, .02f, .055f), "Accent" + (i + 1));
        }
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? -3.75f : 3.75f;
            float z = i < 2 ? 2.5f : -2.5f;
            Cube("Ceiling Fixture " + i, new Vector3(x, 3.52f, z), new Vector3(2f, .07f, .38f), "Fixture");
        }
        var lights = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Light>(true)).ToArray();
        foreach (var light in lights)
        {
            Undo.RecordObject(light, "Set room light"); Undo.RecordObject(light.transform, "Aim room light");
            light.intensity = 40f; light.range = 9f; light.color = new Color(.86f, .93f, 1f);
            light.type = LightType.Spot; light.spotAngle = 120f; light.innerSpotAngle = 70f;
            light.transform.rotation = Quaternion.Euler(90, 0, 0);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.16f, .20f, .25f);

        var stations = room.stations;
        Set(stations[0], "Building 1042 / Mission", Accents[1], new[] { "TASK ORDER", "YOUR SOP", "TURNOVER STANDARD" }, new[] {
            "Stand up the network in a renovated, two-floor administrative facility.\n\nThe structured cabling and carrier handoff are in place. Your team must install, configure, secure and turn over the network.\n\nExplore the four work-package stations, then use BEGIN INSTALLATION to enter your student details and select a scenario.",
            "Your SOP contains your addressing plan, VLAN assignments, rack elevation, cable schedule, circuit handoff, wireless settings and credential standard.\n\nValues are issued individually. Use your own SOP; another student's numbers are not your answers.\n\nDuring the capstone, Tab opens and closes the SOP.",
            "Use exact device names. Apply the full hardening baseline. Secure unused ports. Select the correct cable type. Save every configuration.\n\nVerify from a user endpoint and be ready to explain your decisions.\n\nThe task order calls for instructor sign-off after each work package and a completion report after WP4." });
        Set(stations[1], "WP1 / Physical Installation", Accents[0], new[] { "MISSION", "DELIVERABLES", "ACCEPTANCE" }, new[] {
            "Populate both communications racks, place the user equipment and complete the cable plant.\n\nUse your SOP rack elevation, device names and cable schedule.\n\nInspect the rack from the front and rear before deciding where each device and connection belongs.",
            "Both racks populated and every device named.\n\nUser equipment at its assigned work area.\n\nCorrect inter-switch cable and router uplink.\n\nComplete structured path: endpoint > wall mount > punch-down > patch panel > switch.\n\nCarrier circuit landed at the demarcation point.",
            "The task order describes physical acceptance only at this stage. A silent cable is not proof that a run is correct.\n\nCheck endpoints, ports and cable type against your SOP. Connectivity verification in WP3 reveals physical faults.\n\nPrepare your installation for instructor review before continuing." });
        Set(stations[3], "WP2 / Layer 2", Accents[1], new[] { "MISSION", "DELIVERABLES", "ACCEPTANCE" }, new[] {
            "Harden both switches, build the VLAN database and assign the switched infrastructure.\n\nA trunk carries tagged frames. It does not create VLANs or configure the far end.\n\nUse your SOP for VLAN IDs, names, port assignments and credentials.",
            "Apply the complete hardening baseline to both switches.\n\nCreate and name every required VLAN on each switch. Assign access ports by device function.\n\nConfigure trunks, allowed user VLANs and the native VLAN.\n\nPark unused ports in the dead VLAN and shut them down. Save both configurations.",
            "On both switches, inspect:\n\nshow vlan brief\nshow interfaces trunk\nshow running-config\nshow startup-config\n\nCompare VLANs, ports, trunks and saved settings with your SOP. Have your verification output ready for instructor review." });
        Set(stations[4], "WP3 / Layer 3", Accents[2], new[] { "MISSION", "DELIVERABLES", "ACCEPTANCE" }, new[] {
            "Harden the router, enable inter-VLAN routing and bring up the carrier circuit.\n\nEach user VLAN needs a gateway over the single trunked uplink using 802.1Q subinterfaces.\n\nSubinterfaces depend on their physical interface. If that interface is down, all of them are down.",
            "Apply the router hardening baseline.\n\nBuild the user-VLAN gateway subinterfaces. Address and enable the WAN interface from the circuit handoff letter.\n\nInstall the default route toward the provider.\n\nVerify end-to-end connectivity and routing. Save the configuration.",
            "From a workstation, reach:\n\n1. Its own gateway.\n2. A host in a different VLAN on the other floor.\n3. The provider side of the circuit.\n\nOn the router, show ip route must include every connected user subnet and a static default route. Be ready to demonstrate your results." });
        Set(stations[2], "WP4 / Wireless", Accents[3], new[] { "MISSION", "DELIVERABLES", "ACCEPTANCE" }, new[] {
            "Install and secure the guest access point in the lounge, then prove the connection from the test laptop.\n\nThe AP switchport was secured during WP2. Bringing it into service now is a deliberate configuration change.\n\nUse the wireless sheet in your SOP.",
            "Install the AP at its designated ceiling mount and give it its SOP name.\n\nRun the uplink through the patch panel. Enable its switchport in the correct VLAN.\n\nSet administrative credentials, SSID, encryption, WPS and channel as specified.\n\nConnect the test laptop and verify guest service.",
            "The test laptop must associate to your SSID, receive addressing, reach the provider and load a web page.\n\nThe page load proves the layers beneath the wireless connection.\n\nPresent your evidence for final sign-off. The task order calls for a completion report with package times, instructor initials and a verification code." });
        Set(stations[5], "Server / Equipment", Accents[0], new[] { "ROLE & PLACEMENT" }, new[] { "Place and name this equipment according to the SOP rack elevation and device schedule.\n\nCheck its power and network connections against the installation requirements.\n\nPhysical placement belongs to WP1. Functional connectivity is verified from the endpoint during WP3." });
        Set(stations[6], "PDU / Rack Power", Accents[0], new[] { "ROLE & PLACEMENT" }, new[] { "A power distribution unit supplies rack-mounted equipment.\n\nUse the SOP rack elevation for its assigned position. Keep power and network connections identifiable while installing equipment.\n\nThis display is an orientation aid; the selected scenario defines the required installation." });
        Set(stations[7], "Cable Management", Accents[0], new[] { "ROLE & ROUTING" }, new[] { "The cable tray organizes cable paths around rack equipment.\n\nInspect front and rear access before installing cables. Follow the SOP connection schedule and preserve access to ports and termination points.\n\nA neat route still needs the correct endpoints and cable type." });
        Set(stations[8], "Structured Cabling", Accents[0], new[] { "THE COMPLETE PATH", "CABLE TYPES" }, new[] {
            "Follow each user drop through the whole path:\n\nEndpoint > wall mount > punch-down > patch panel > switch.\n\nThe front patch-panel port and rear termination are different parts of the same run. Use the SOP cable schedule to identify each termination.",
            "Select cable type before connecting the two ports. The task order identifies:\n\nBlue / straight-through\nOrange / crossover\nViolet / permanent punch-down\n\nChoose by the connection requirement. Jacket color helps you audit the run; it does not prove connectivity." });
        Set(stations[9], "Workstation / Verification", Accents[0], new[] { "TEST FROM THE ENDPOINT" }, new[] { "Place and name the workstation in WP1.\n\nIn WP3, verify its addressing and test its gateway, a host across VLANs and floors, and the provider side of the circuit.\n\nipconfig / inspect addressing\nping <address> / test reachability\ntracert <address> / inspect the path\n\nOn failure, isolate the layer, change one thing and test again." });
        Set(stations[10], "Printer / User Equipment", Accents[0], new[] { "PLACE & CONNECT" }, new[] { "Place the printer at its assigned work area and use its exact SOP name.\n\nTrace its network connection through the structured cabling to the assigned switchport.\n\nUse your SOP for the required addressing and VLAN. This exhibit remains stationary on its display stand." });
        Set(stations[11], "Controls / Getting Started", White, new[] { "IN THIS ROOM", "DURING THE CAPSTONE" }, new[] {
            "WASD / walk\nHold right mouse / look around\nHover equipment / highlight it\nLeft click / inspect\nPrevious and Next / change briefing page\nWP1-4 / jump between package briefings\nEsc or Back to room / resume walking\n\nUse the BEGIN INSTALLATION door when ready.",
            "The student task order describes these training controls:\n\nWASD or floor click / move\nE / interact with equipment\nTab / open or close your SOP\nRack panel > Console / device terminal\nWorkstation / command prompt and browser\n\nThe menu room uses its own hover-and-click inspection controls." });
        stations[11].target = controlsTarget;
        stations[12].opensScenarioMenu = true;
        stations[12].title = "Begin Installation";
        stations[12].accent = Accents[1];
        room.packageStations = new[] { 1, 3, 4, 2 };
        room.reach = 8f;
        SetViews(stations[0], new Vector3(-.6f, 1.9f, -2.4f), new Vector3(0, 1.1f, -.25f));
        SetViews(stations[1], new Vector3(-6.3f, 1.8f, -2.2f), new Vector3(-5.4f, 1.35f, -.1f));
        // Deliverables page doubles as the rack's rear inspection view.
        var rackRear = new Vector3(-6.3f, 1.8f, 2f);
        stations[1].views[1].SetPositionAndRotation(rackRear, InspectionRotation(rackRear, new Vector3(-5.4f, 1.35f, -.1f)));
        SetViews(stations[11], new Vector3(-1.3f, 1.7f, -2.8f), new Vector3(-1.3f, 1.8f, -4.8f));
        Physics.SyncTransforms();
        for (int i = 2; i <= 10; i++)
        {
            var target = stations[i].target.bounds.center;
            var offset = i >= 5 && i <= 7 ? new Vector3(-2.1f, .6f, -.6f) : new Vector3(-.6f, .65f, -2.1f);
            SetViews(stations[i], target + offset, target);
        }
        BuildUi(room);
        EditorUtility.SetDirty(room);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Undo.CollapseUndoOperations(group);
        AssetDatabase.SaveAssets();
        Debug.Log("MainMenuRoom redesigned: mission desk, four correct capstone packages, equipment exhibits and responsive briefing panels.");
    }

    static void Set(TssMenuRoom.Station station, string title, Color color, string[] headings, string[] pages)
    { station.title = title; station.accent = color; station.pageTitles = headings; station.pages = pages; station.opensScenarioMenu = false; }

    static void SetViews(TssMenuRoom.Station station, Vector3 position, Vector3 target)
    {
        position.x = Mathf.Clamp(position.x, -6.6f, 6.6f);
        position.z = Mathf.Clamp(position.z, -4.15f, 4.15f);
        station.views = new Transform[Mathf.Max(1, station.pages.Length)];
        for (int i = 0; i < station.views.Length; i++)
        {
            var view = new GameObject(station.title.Replace('/', '-') + " View " + (i + 1)).transform;
            view.SetParent(design); view.SetPositionAndRotation(position, InspectionRotation(position, target));
            station.views[i] = view;
        }
    }

    static Quaternion InspectionRotation(Vector3 position, Vector3 target)
    {
        // Keep the equipment in the left portion of the frame beside the briefing panel.
        var facing = Quaternion.LookRotation(target - position);
        return Quaternion.LookRotation(target + facing * Vector3.right * .65f - position);
    }

    static void Move(string name, Vector3 position)
    { var go = GameObject.Find(name); if (!go) throw new InvalidOperationException("Missing " + name); Undo.RecordObject(go.transform, "Move exhibit"); go.transform.position = position; }

    static void MoveExhibit(string name, Vector3 position, string label, Color accent, bool floating = true, float yaw = 0)
    {
        Move(name, position);
        var go = GameObject.Find(name);
        var motion = go.GetComponent<TssMenuExhibitFloat>();
        if (!floating && motion) Undo.DestroyObjectImmediate(motion);
        else if (motion) { Undo.RecordObject(motion, "Refine exhibit animation"); motion.height = .025f; motion.turnDegreesPerSecond = 5f; }
        // Align the visible model with the stand, independent of the imported model's pivot.
        var renderers = go.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        var standY = floating ? bounds.min.y - .08f : bounds.min.y;
        Cube(label + " Stand", new Vector3(bounds.center.x, standY / 2, bounds.center.z), new Vector3(1.45f, standY, 1.25f), "Panel");
        var rotation = Quaternion.Euler(0, yaw, 0);
        var face = new Vector3(bounds.center.x, standY - .18f, bounds.center.z) + rotation * new Vector3(0, 0, -.635f);
        FitText(WorldText(label + " Label", label, face, .024f, accent, yaw), 1.25f, .23f);
        // The parent may have a hand-adjusted transform; rebuild the interaction bounds around the actual model.
        var hit = go.GetComponentInChildren<BoxCollider>();
        if (hit)
        {
            Undo.RecordObject(hit.transform, "Align inspection hit area"); Undo.RecordObject(hit, "Align inspection hit area");
            hit.transform.position = bounds.center;
            hit.size = new Vector3(Mathf.Max(bounds.size.x, .55f), Mathf.Max(bounds.size.y, .4f), Mathf.Max(bounds.size.z, .55f));
        }
    }

    static void EnsureMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/Materials", "MenuRoom");
        Material("Wall", Slate); Material("Floor", new Color(.14f, .18f, .21f)); Material("Panel", Ink);
        Material("Fixture", new Color(.65f, .78f, .86f), true); Material("Teal", Accents[1], true);
        for (int i = 0; i < 4; i++) Material("Accent" + i, Accents[i], true);
    }
    static Material Material(string name, Color color, bool unlit = false)
    {
        var path = MaterialFolder + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material) { material = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
        material.color = color;
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .18f);
        EditorUtility.SetDirty(material); return material;
    }
    static void Paint(GameObject go, string material)
    { if (!go) return; var renderer = go.GetComponent<Renderer>(); Undo.RecordObject(renderer, "Set room finish"); renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/" + material + ".mat"); }
    static GameObject Cube(string name, Vector3 position, Vector3 size, string material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(design);
        go.transform.position = position; go.transform.localScale = size; Paint(go, material); return go;
    }
    static void Board(string name, Vector3 position, string heading, string subtitle, Color accent, float width, float yaw = 0)
    {
        var rotation = Quaternion.Euler(0, yaw, 0);
        var board = Cube(name, position, new Vector3(width, 1.28f, .07f), "Panel"); board.transform.rotation = rotation;
        FitText(WorldText(name + " Title", heading, position + rotation * new Vector3(0, .3f, -.05f), .068f, accent, yaw), width - .35f, .48f);
        FitText(WorldText(name + " Subtitle", subtitle, position + rotation * new Vector3(0, -.15f, -.05f), .029f, White, yaw), width - .35f, .65f);
    }
    static TextMesh WorldText(string name, string value, Vector3 position, float size, Color color, float yaw = 0)
    {
        var text = new GameObject(name).AddComponent<TextMesh>(); text.transform.SetParent(design);
        text.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0)); text.text = value;
        text.fontSize = 80; text.characterSize = size; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center; text.color = color; return text;
    }
    static void FitText(TextMesh text, float width, float height)
    {
        var size = text.GetComponent<Renderer>().bounds.size;
        text.characterSize *= Mathf.Min(1f, width / Mathf.Max(.001f, Mathf.Max(size.x, size.z)), height / Mathf.Max(.001f, size.y));
    }

    static void BuildUi(TssMenuRoom room)
    {
        var oldCanvas = room.information.GetComponentInParent<Canvas>();
        Undo.RecordObject(oldCanvas.gameObject, "Replace briefing HUD"); oldCanvas.gameObject.SetActive(false);
        var canvas = new GameObject("05 Capstone Briefing HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        Undo.RegisterCreatedObjectUndo(canvas.gameObject, "Create briefing HUD"); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30;
        var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
        var title = Text("Room Identity", canvas.transform, "BUILDING 1042   /   NETWORK INSTALLATION", 23, new Vector2(35, -35), new Vector2(900, 42));
        title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0, 1); title.rectTransform.pivot = new Vector2(0, 1); title.alignment = TextAnchor.MiddleLeft;
        var footer = Image("Controls Footer", canvas.transform, new Vector2(0, 34), new Vector2(1420, 58), new Color(.025f, .045f, .065f, .94f));
        footer.rectTransform.anchorMin = footer.rectTransform.anchorMax = new Vector2(.5f, 0); footer.raycastTarget = false;
        room.promptText = Text("Interaction Prompt", footer.transform, "WASD  MOVE     HOLD RIGHT CLICK  LOOK     HOVER + LEFT CLICK  INSPECT", 22, Vector2.zero, new Vector2(1390, 48));
        var panel = Image("Briefing Panel", canvas.transform, Vector2.zero, new Vector2(700, 820), new Color(.025f, .045f, .065f, .98f));
        room.informationPanel = panel.rectTransform; room.informationPanel.anchorMin = room.informationPanel.anchorMax = new Vector2(1, .5f); room.informationPanel.pivot = new Vector2(1, .5f); room.informationPanel.anchoredPosition = new Vector2(740, 0);
        room.information = panel.gameObject.AddComponent<CanvasGroup>(); room.information.alpha = 0; room.information.blocksRaycasts = false; room.information.interactable = false;
        room.accentBar = Image("Package Accent", panel.transform, new Vector2(0, 407), new Vector2(700, 6), Accents[1]);
        room.packageButtons = new Button[4];
        for (int i = 0; i < 4; i++)
        {
            var button = Button("WP" + (i + 1), panel.transform, new Vector2(-237 + i * 158, 355), new Vector2(146, 46), null);
            UnityEventTools.AddIntPersistentListener(button.onClick, room.OpenPackage, i); room.packageButtons[i] = button;
        }
        room.titleText = Text("Station Title", panel.transform, "CAPSTONE BRIEFING", 32, new Vector2(0, 270), new Vector2(620, 84)); room.titleText.alignment = TextAnchor.MiddleLeft;
        room.sectionText = Text("Page Section", panel.transform, "MISSION", 20, new Vector2(0, 201), new Vector2(620, 36)); room.sectionText.alignment = TextAnchor.MiddleLeft; room.sectionText.color = new Color(.58f, .73f, .81f);
        room.bodyText = Text("Briefing Body", panel.transform, "", 26, new Vector2(0, -25), new Vector2(620, 400)); room.bodyText.alignment = TextAnchor.UpperLeft; room.bodyText.lineSpacing = 1.12f;
        room.previousButton = Button("Previous", panel.transform, new Vector2(-220, -290), new Vector2(180, 54), room.Previous);
        room.nextButton = Button("Next", panel.transform, new Vector2(220, -290), new Vector2(180, 54), room.Next);
        room.pageText = Text("Page Count", panel.transform, "1 / 3", 22, new Vector2(0, -290), new Vector2(130, 54));
        Button("Back to room", panel.transform, new Vector2(0, -365), new Vector2(620, 54), room.Close);
        var back = Button("Back to room", canvas.transform, new Vector2(35, -100), new Vector2(225, 55), room.Close);
        var rect = (RectTransform)back.transform; rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1); room.returnButton = back.gameObject; back.gameObject.SetActive(false);
    }
    static Image Image(string name, Transform parent, Vector2 position, Vector2 size, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>(); image.transform.SetParent(parent, false);
        image.rectTransform.sizeDelta = size; image.rectTransform.anchoredPosition = position; image.color = color; return image;
    }
    static Text Text(string name, Transform parent, string value, int fontSize, Vector2 position, Vector2 size)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>(); text.transform.SetParent(parent, false);
        text.rectTransform.sizeDelta = size; text.rectTransform.anchoredPosition = position; text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = fontSize;
        text.text = value; text.color = White; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate; return text;
    }
    static Button Button(string name, Transform parent, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction action)
    {
        var image = Image(name, parent, position, size, new Color(.10f, .17f, .23f)); var button = image.gameObject.AddComponent<Button>();
        var colors = button.colors; colors.highlightedColor = new Color(.55f, .85f, .95f); colors.pressedColor = new Color(.3f, .6f, .7f); colors.disabledColor = new Color(.4f, .45f, .5f, .45f); button.colors = colors;
        if (action != null) UnityEventTools.AddPersistentListener(button.onClick, action);
        Text("Label", image.transform, name, 22, Vector2.zero, size); return button;
    }
}
