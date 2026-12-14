using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem.UI;

// One-time scene authoring. The resulting rooms and exhibits are ordinary editable scene objects.
public static class TssMainSceneBuilder
{
    const string ScenePath = "Assets/Scenes/MainScene.unity";
    const string Materials = "Assets/Materials/MainScene";
    const float Pitch = 18f, Height = 3.6f;
    static readonly Color[] Colors = {
        new Color(.32f, .78f, .88f), new Color(.94f, .65f, .29f),
        new Color(.25f, .78f, .72f), new Color(.42f, .65f, .97f), new Color(.71f, .58f, .94f)
    };
    static readonly string[] Titles = { "BRIEFING & ENDPOINTS", "PHYSICAL INSTALLATION", "LAYER 2 SWITCHING", "LAYER 3 ROUTING", "WIRELESS NETWORKING" };
    static readonly string[] Subtitles = { "MISSION & BINDER", "WP1  /  PLACE, NAME & CABLE", "WP2  /  HARDEN & SEGMENT", "WP3  /  ROUTE & VERIFY", "WP4  /  INSTALL & SECURE" };
    static Transform[] rooms;
    static Transform views;
    static TssMenuRoom menu;
    static Material textMaterial;
    static readonly Dictionary<string, Material> finishes = new Dictionary<string, Material>();

    [MenuItem("TSS/Scene Tools/Build Five Room MainScene")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        if (SceneManager.GetActiveScene().isDirty) throw new InvalidOperationException("Save your open scene first.");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)) throw new InvalidOperationException("MainScene already exists. Edit its hierarchy directly.");
        if (!AssetDatabase.CopyAsset("Assets/Scenes/MainMenuRoom.unity", ScenePath)) throw new InvalidOperationException("Could not copy MainMenuRoom.");
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        menu = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        if (!menu.sampleBinderCanvas.GetComponent<TssMenuRoomSampleBinder>())
            menu.sampleBinderCanvas.AddComponent<TssMenuRoomSampleBinder>();
        var existingStations = menu.stations.ToList();
        // Views and old architecture are discarded; preserve each actual model and the working HUD.
        var controls = GameObject.Find("Controls Header");
        if (controls) controls.transform.SetParent(null, true);
        var launch = GameObject.Find("Exit Door - Scenario Selection");
        if (launch) launch.transform.SetParent(null, true);
        var desk = GameObject.Find("Workstation Briefing");
        var modelRoots = new[] { "Empty Rack", "Access Point Display", "Switch Display", "Router Display", "Server Display", "PDU Display", "Cable Tray Display", "Patch Panel Display", "Workstation Display", "Printer Display" };
        var keep = new HashSet<GameObject>(modelRoots.Select(GameObject.Find).Where(g => g));
        keep.Add(desk); keep.Add(menu.gameObject); keep.Add(menu.sampleBinderCanvas);
        keep.Add(GameObject.Find("Scenario Selection (Exit Door)"));
        keep.Add(menu.information.GetComponentInParent<Canvas>().gameObject);
        keep.Add(controls); keep.Add(launch);
        var oldCamera = menu.roomCamera;
        oldCamera.transform.SetParent(null, true);
        keep.Add(oldCamera.gameObject);
        foreach (var root in scene.GetRootGameObjects())
            if (!keep.Contains(root)) UnityEngine.Object.DestroyImmediate(root);
        foreach (var root in keep.Where(g => g))
            foreach (var floatMotion in root.GetComponentsInChildren<TssMenuExhibitFloat>(true)) UnityEngine.Object.DestroyImmediate(floatMotion);
        foreach (var root in keep.Where(g => g && modelRoots.Contains(g.name)))
        {
            foreach (var label in root.GetComponentsInChildren<TextMesh>(true).Where(t => t.transform.parent == root.transform).ToArray())
                UnityEngine.Object.DestroyImmediate(label.gameObject);
        }
        var nestedWallport = GameObject.Find("Patch Panel Display").transform.Find("Wallport Exhibit");
        if (nestedWallport) UnityEngine.Object.DestroyImmediate(nestedWallport.gameObject);
        menu.player = null; menu.playerInput = null; menu.brain = null;
        var brain = oldCamera.GetComponent<Unity.Cinemachine.CinemachineBrain>();
        if (brain) UnityEngine.Object.DestroyImmediate(brain);

        EnsureMaterials();
        textMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MenuRoom/RoomWorldTextDepth.mat");
        var building = new GameObject("01 Building - Five Connected Rooms").transform;
        rooms = new Transform[5];
        views = new GameObject("03 Inspection Viewpoints").transform;
        for (int i = 0; i < 5; i++)
        {
            rooms[i] = new GameObject((i + 1).ToString("00") + " " + Titles[i]).transform;
            rooms[i].SetParent(building); rooms[i].position = new Vector3(Pitch * i, 0, 0);
            BuildRoom(i);
            if (i < 4) BuildHallway(building, i);
        }
        var rig = new GameObject("02 First Person Player", typeof(CharacterController), typeof(TssMainSceneFirstPerson));
        rig.transform.SetPositionAndRotation(new Vector3(-5.6f, .04f, -.6f), Quaternion.Euler(0, 55, 0));
        var cc = rig.GetComponent<CharacterController>(); cc.height = 1.9f; cc.radius = .28f; cc.center = new Vector3(0, .95f, 0); cc.stepOffset = .25f;
        oldCamera.transform.SetParent(rig.transform, false); oldCamera.transform.localPosition = new Vector3(0, 1.8f, 0); oldCamera.transform.localRotation = Quaternion.identity;
        oldCamera.fieldOfView = 65; oldCamera.nearClipPlane = .05f; oldCamera.farClipPlane = 150;
        var walk = rig.GetComponent<TssMainSceneFirstPerson>(); walk.room = menu; walk.eye = oldCamera.transform;
        if (!UnityEngine.Object.FindFirstObjectByType<EventSystem>())
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        // Room 1: briefing, endpoint equipment, controls and seven separate Binder pages.
        MoveDesk(desk, new Vector3(-3.4f, 0, 2.2f));
        desk.transform.localScale *= .9f;
        ConfigureStation(0, desk.GetComponentInChildren<Collider>(), rooms[0], new Vector3(-3.4f, 1.08f, 2.2f));
        Exhibit("Workstation Display", 0, new Vector3(-3.6f, .88f, -2.9f), 9, "DESKTOP / ENDPOINT");
        Exhibit("Printer Display", 0, new Vector3(-.3f, .88f, -2.9f), 10, "PRINTER");
        Exhibit("Server Display", 0, new Vector3(3f, .88f, -2.9f), 5, "SERVER / ENDPOINT");
        UnityEngine.Object.DestroyImmediate(controls);
        var controlBoard = Board("Control Display", rooms[0], new Vector3(-7.33f, 1.8f, 0f),
            "ROOM CONTROLS", "WASD   Walk  /  SHIFT   Move faster\nHold right mouse   Look around\nHover + left click   Inspect\nESC / Back to room   Resume walking", 3.4f, 1.55f, -90, Colors[0]);
        ConfigureStation(11, controlBoard.GetComponent<Collider>(), rooms[0], controlBoard.transform.position, new Vector3(2.1f, 0, 0));
        launch.transform.SetParent(rooms[4], true); launch.transform.SetPositionAndRotation(new Vector3(Pitch * 4 + 7.32f, 1.15f, 0), Quaternion.Euler(0, -90, 0));
        Board("Begin Installation Header", rooms[4], new Vector3(Pitch * 4 + 7.28f, 2.95f, 0), "BEGIN INSTALLATION", "NAME / NUMBER / SCENARIO", 2.6f, .8f, 90, Colors[4]);
        ConfigureStation(12, launch.GetComponent<Collider>(), rooms[4], launch.transform.position, new Vector3(-2.5f, .5f, 0));
        UseTssEntryDoors();
        AddDoorwayArrows();

        // Room 2: keep front/rear rack access and a clear route through the middle.
        var rack = GameObject.Find("Empty Rack"); MoveDesk(rack, new Vector3(Pitch - 4.2f, 0, 2.65f));
        ConfigureStation(1, rack.GetComponentInChildren<Collider>(), rooms[1], MeshBounds(rack).center);
        SetViews(menu.stations[1], MeshBounds(rack).center, new Vector3(0, .35f, -2.7f), new Vector3(0, .35f, 1.75f), new Vector3(1.9f, 1.2f, -.8f));
        Exhibit("Patch Panel Display", 1, new Vector3(Pitch - .7f, 1f, 2.8f), 8, "PATCH PANEL / FRONT & REAR");
        Exhibit("Cable Tray Display", 1, new Vector3(Pitch + 2.1f, 1f, 2.8f), 7, "CABLE TRAY");
        Exhibit("PDU Display", 1, new Vector3(Pitch + 4.8f, 1f, 2.8f), 6, "RACK POWER");
        var wallport = PlacePrefab("Assets/Prefabs/TSSLevel/TSS_WallPort_4Ethernet.prefab", "Wallport Display", rooms[1], new Vector3(Pitch - 3.8f, 1.15f, -4.62f), .65f);
        OrientWallport(wallport);
        Board("Wallport Header", rooms[1], new Vector3(Pitch - 3.8f, 2.3f, -4.78f), "WALLPORT", "ENDPOINT / FIXED RUN / PATCH PANEL", 3.6f, 1f, 180, Colors[1]);
        AddStation(existingStations, "Wallport / Structured Cabling", MakeHit(wallport), rooms[1],
            "Trace the endpoint patch cord to the wallport, through the fixed horizontal cable to the patch-panel rear termination, then from its front port to the switch.\n\nUse your scenario's Binder for the assigned ports and cable types.", new Vector3(0, .1f, 1.7f));
        var tool = BuildPunchTool(rooms[1], new Vector3(Pitch + .5f, .98f, -3.05f));
        AddStation(existingStations, "Punch-down Tool", MakeHit(tool), rooms[1],
            "Use the punch-down tool at the rear IDC termination. Follow the pinout and termination requirements in your scenario's Binder.\n\nThis display is a simplified tool model; the capstone termination interface supplies the working controls.", new Vector3(0, .6f, 1.5f));

        Exhibit("Switch Display", 2, new Vector3(Pitch * 2, 1.05f, 2.65f), 3, "LAYER 2 DATA SWITCH");
        Exhibit("Router Display", 3, new Vector3(Pitch * 3, 1.05f, 2.65f), 4, "ROUTER / LAYER 3");
        Exhibit("Access Point Display", 4, new Vector3(Pitch * 4, 1.05f, 2.65f), 2, "WIRELESS ACCESS POINT");
        Board("Layer 2 Focus", rooms[2], new Vector3(Pitch * 2 - 4.3f, 1.9f, 4.8f), "SWITCHING", "Device hardening\nVLANs & access ports\nTrunks & unused-port security\nSave & verify", 3.4f, 1.6f, 0, Colors[2]);
        Board("Layer 3 Focus", rooms[3], new Vector3(Pitch * 3 - 4.3f, 1.9f, 4.8f), "ROUTING", "Device hardening\nVLAN gateways & subinterfaces\nWAN handoff & default route\nEnd-to-end verification", 3.4f, 1.6f, 0, Colors[3]);
        Board("Wireless Focus", rooms[4], new Vector3(Pitch * 4 - 4.3f, 1.9f, 4.8f), "WIRELESS", "AP placement & uplink\nSSID & wireless security\nChannel & administrator settings\nClient connection & verification", 3.4f, 1.6f, 0, Colors[4]);

        BuildBinderWalls(existingStations);
        menu.stations = existingStations.ToArray();
        RemoveBinderOverlay();
        RemovePackageShortcuts();
        menu.reach = 7f;
        UpdateMissionBriefing();
        SetMissionBriefingView();
        menu.stations[11].pages[0] = "WASD / walk\nShift / move faster\nHold right mouse / look\nHover + left click / inspect\nPrevious and Next / change page\nEsc or Back to room / return\n\nWalk through the short hallways to explore WP1 through WP4.";
        PreparePedestalModels();
        SimplifyEquipmentInformation();
        TssMainSceneControlsDisplay.Build();
        foreach (var text in menu.information.GetComponentInParent<Canvas>().GetComponentsInChildren<Text>(true))
            if (text.name == "Room Identity") text.text = "BUILDING 1042   /   CAPSTONE LEARNING ROOMS";
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.19f, .23f, .28f);
        RenderSettings.fog = false;
        EditorUtility.SetDirty(menu);
        Physics.SyncTransforms();
        EditorSceneManager.SaveScene(scene);
        // Append the prototype without changing the existing startup scene or scene order.
        if (!EditorBuildSettings.scenes.Any(s => s.path == ScenePath))
            EditorBuildSettings.scenes = EditorBuildSettings.scenes.Concat(new[] { new EditorBuildSettingsScene(ScenePath, true) }).ToArray();
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = building.gameObject;
        if (SceneView.lastActiveSceneView) SceneView.lastActiveSceneView.LookAt(new Vector3(36, 0, 0), Quaternion.Euler(65, -90, 0), 48);
        Debug.Log("MainScene built: five 15 x 10 m rooms, four 3 m hallways, first-person movement, equipment inspection and seven Binder wall displays.");
    }

    public static void RemoveBinderOverlay()
    {
        var scene = SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != ScenePath)
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        var room = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TssMenuRoom>(true)).First();
        foreach (var station in room.stations)
        {
            station.showPackageTabs = false;
            if (station.title.StartsWith("Binder / "))
                station.pages = new[] { "This wall displays the " + station.title.Substring("Binder / ".Length)
                    + " tab using fictional sample training values.\n\nReview the reference on the wall. Your selected scenario's Binder supplies the assigned requirements." };
        }
        if (room.openSampleBinderButton) UnityEngine.Object.DestroyImmediate(room.openSampleBinderButton.gameObject);
        if (room.sampleBinderCanvas) UnityEngine.Object.DestroyImmediate(room.sampleBinderCanvas);
        room.openSampleBinderButton = null;
        room.sampleBinderCanvas = null;
        var desk = GameObject.Find("Workstation Briefing");
        if (desk)
            foreach (var label in desk.GetComponentsInChildren<TextMesh>(true)
                .Where(text => text.name.StartsWith("Sample Binder Screen")).ToArray())
                UnityEngine.Object.DestroyImmediate(label.gameObject);
        EditorUtility.SetDirty(room);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    public static void RemovePackageShortcuts()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != ScenePath)
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        var room = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        Undo.RecordObject(room, "Remove briefing work-package shortcuts");
        foreach (var button in room.packageButtons ?? new Button[0])
            if (button) Undo.DestroyObjectImmediate(button.gameObject);
        room.packageButtons = new Button[0];
        room.packageStations = new int[0];
        EditorUtility.SetDirty(room);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    [MenuItem("TSS/Scene Tools/MainScene/Use TSS EntryDoors")]
    public static void UseTssEntryDoors()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != ScenePath)
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        var room = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        var station = room.stations.First(s => s.opensScenarioMenu);
        if (station.target.name == "EntryDoors") return;
        var oldDoor = station.target;
        var position = oldDoor.bounds.center;
        var rotation = oldDoor.transform.rotation;
        float height = oldDoor.bounds.size.y;
        GameObject model;
        var preview = EditorSceneManager.OpenPreviewScene("Assets/TSS.unity");
        try
        {
            var source = preview.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Single(t => t.name == "EntryDoors");
            model = UnityEngine.Object.Instantiate(source.gameObject);
            SceneManager.MoveGameObjectToScene(model, scene);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
        model.name = "EntryDoors";
        Undo.RegisterCreatedObjectUndo(model, "Use TSS double doors for scenario entry");
        model.transform.SetParent(oldDoor.transform.parent, true);
        foreach (var child in model.GetComponentsInChildren<Transform>(true).Where(t => PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)).ToArray())
            if (PrefabUtility.IsPartOfPrefabInstance(child.gameObject))
                PrefabUtility.UnpackPrefabInstance(child.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        // MainScene owns the entry action; the source scene's ending/open-door actions must not also run.
        foreach (var script in model.GetComponentsInChildren<MonoBehaviour>(true)) UnityEngine.Object.DestroyImmediate(script);
        foreach (var animator in model.GetComponentsInChildren<Animator>(true)) UnityEngine.Object.DestroyImmediate(animator);
        model.transform.rotation = rotation;
        model.transform.localScale *= height / MeshBounds(model).size.y;
        var bounds = MeshBounds(model);
        model.transform.position += position - bounds.center;
        bounds = MeshBounds(model);
        var target = model.GetComponent<BoxCollider>();
        foreach (var collider in model.GetComponentsInChildren<Collider>(true))
            if (collider != target) UnityEngine.Object.DestroyImmediate(collider);
        target.center = model.transform.InverseTransformPoint(bounds.center);
        var size = target.size;
        size.y = bounds.size.y / model.transform.lossyScale.y;
        target.size = size;
        var doorLight = new GameObject("Entry Door Light", typeof(Light)).GetComponent<Light>();
        doorLight.transform.SetParent(model.transform, false);
        doorLight.transform.position = bounds.center + model.transform.forward * 1.8f + Vector3.up * 1.3f;
        doorLight.transform.rotation = Quaternion.LookRotation(bounds.center - doorLight.transform.position);
        doorLight.type = LightType.Spot;
        doorLight.range = 5f;
        doorLight.spotAngle = 80f;
        doorLight.intensity = 18f;
        doorLight.color = new Color(.85f, .93f, 1f);
        doorLight.shadows = LightShadows.None;
        Undo.RecordObject(room, "Assign double-door scenario interaction");
        station.target = target;
        Undo.DestroyObjectImmediate(oldDoor.gameObject);
        EditorUtility.SetDirty(room);
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
    }

    [MenuItem("TSS/Scene Tools/MainScene/Update Doorway Chevrons")]
    public static void AddDoorwayArrows()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != ScenePath)
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        var room = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        var entry = room.stations.First(station => station.opensScenarioMenu).target;
        var door = entry.transform;
        var entryCenter = entry.bounds.center;
        foreach (string name in new[] { "Begin Scenario Floor Arrows", "Begin Scenario Floor Chevrons" })
        {
            var old = door.parent.Find(name);
            if (old) Undo.DestroyObjectImmediate(old.gameObject);
        }
        const string art = "Assets/Art/MainScene";
        if (!AssetDatabase.IsValidFolder(art)) AssetDatabase.CreateFolder("Assets/Art", "MainScene");
        const string meshPath = art + "/FloorDirectionChevron.asset";
        const string oldMeshPath = art + "/FloorDirectionArrow.asset";
        if (!AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) && AssetDatabase.LoadAssetAtPath<Mesh>(oldMeshPath))
        {
            string error = AssetDatabase.MoveAsset(oldMeshPath, meshPath);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
        }
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        bool newMesh = !mesh;
        if (newMesh) mesh = new Mesh();
        else Undo.RecordObject(mesh, "Change floor arrows to chevrons");
        mesh.Clear();
        mesh.name = "FloorDirectionChevron";
        mesh.vertices = new[] {
            new Vector3(-.5f, 0, -.1f), new Vector3(0, 0, .4f),
            new Vector3(.5f, 0, -.1f), new Vector3(.5f, 0, -.4f),
            new Vector3(0, 0, .1f), new Vector3(-.5f, 0, -.4f)
        };
        mesh.triangles = new[] { 0, 1, 4, 0, 4, 5, 1, 2, 3, 1, 3, 4 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        if (newMesh) AssetDatabase.CreateAsset(mesh, meshPath);
        else EditorUtility.SetDirty(mesh);
        const string materialPath = Materials + "/BeginScenarioArrow.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (!material)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        Undo.RecordObject(material, "Set chevron base glow");
        material.color = new Color(.65f, .3f, .015f);
        EditorUtility.SetDirty(material);
        var group = new GameObject("Begin Scenario Floor Chevrons");
        Undo.RegisterCreatedObjectUndo(group, "Add glowing doorway chevrons");
        group.transform.SetParent(door.parent, false);
        var blink = group.AddComponent<TssDoorwayArrows>();
        blink.arrows = new Renderer[3];
        var inward = Vector3.ProjectOnPlane(door.forward, Vector3.up).normalized;
        for (int i = 0; i < blink.arrows.Length; i++)
        {
            var arrow = new GameObject("Doorway Chevron " + (i + 1), typeof(MeshFilter), typeof(MeshRenderer));
            arrow.transform.SetParent(group.transform, false);
            // Array order follows the player's approach: farthest first, doorway last.
            arrow.transform.SetPositionAndRotation(new Vector3(entryCenter.x, .018f, entryCenter.z) + inward * (4.1f - i * 1.5f), Quaternion.LookRotation(-inward));
            arrow.transform.localScale = new Vector3(1.5f, 1, 1.5f);
            arrow.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = arrow.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            blink.arrows[i] = renderer;
        }
        EditorSceneManager.MarkSceneDirty(scene);
    }

    public static void SetMissionBriefingView()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != ScenePath)
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        var room = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        var station = room.stations[0];
        var desk = station.target.transform.parent;
        var renderers = desk.GetComponentsInChildren<Renderer>(true);
        var chair = renderers.First(r => r.name == "ComputerChair");
        var screens = renderers.Where(r => r.name == "Screen1" || r.name == "Screen2").ToArray();
        var primary = screens.First(r => r.name == "Screen2");
        var outward = -primary.transform.right;
        if (Vector3.Dot(chair.bounds.center - primary.bounds.center, outward) < 0) outward = -outward;
        var position = chair.bounds.center + outward * 1.6f;
        position.y = 1.8f;
        var focus = screens.Aggregate(Vector3.zero, (sum, screen) => sum + screen.bounds.center) / screens.Length;
        var facing = Quaternion.LookRotation(focus - position);
        var rotation = Quaternion.LookRotation(focus + facing * Vector3.right * .65f - position);
        foreach (var view in station.views.Distinct())
        {
            Undo.RecordObject(view, "Face briefing monitors from chair side");
            view.SetPositionAndRotation(position, rotation);
        }
        EditorSceneManager.MarkSceneDirty(scene);
    }

    public static void UpdateMissionBriefing()
    {
        var room = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        var mission = room.stations[0];
        mission.pageTitles = new[] { "ORIENTATION & MISSION", "YOUR SCENARIO GUIDANCE", "WP1 & WP2", "WP3 & WP4" };
        mission.pages = new[]
        {
            "This initial location is an orientation scene, built to familiarize you with the equipment and the mission awaiting you when you begin.\n\nYour overall mission is to install, configure, secure, and verify a network for a two-floor facility.\n\nWalk through all five rooms, then select BEGIN INSTALLATION in the fifth room when you are ready.",
            "The wall to your left shows EXAMPLE guidance.\n\nYour real guidance is individualized when the game starts, using your last name and computer number. No two scenarios have the same information.\n\nUse your in-game Binder for your assigned names, cable connections, addresses, VLANs, and credentials.",
            "WP1 / PHYSICAL INSTALLATION\nPlace and name the rack and endpoint equipment. Install the required cables and complete the terminations.\n\nWP2 / LAYER 2 SWITCHING\nSecure the switches. Configure VLANs, access ports, and trunks. Secure unused ports and save the configurations.",
            "WP3 / LAYER 3 ROUTING\nSecure the router. Configure VLAN gateways, the WAN connection, and the default route. Verify connectivity and save.\n\nWP4 / WIRELESS\nInstall and secure the access point. Connect the test laptop and verify guest network service. Review your work before submitting."
        };
        if (mission.views != null && mission.views.Length > 0)
            mission.views = Enumerable.Repeat(mission.views[0], mission.pages.Length).ToArray();
        EditorUtility.SetDirty(room);
        EditorSceneManager.MarkSceneDirty(room.gameObject.scene);
    }

    public static void SimplifyEquipmentInformation()
    {
        var room = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        var equipment = new[]
        {
            (1, "Equipment Rack", "Supports and organizes rack-mounted network equipment. Leave access to front ports, rear connections, and cable paths."),
            (2, "Wireless Access Point", "Connects wireless devices to the wired network. Its Ethernet uplink, SSID, and security settings control how clients access the network."),
            (3, "Layer 2 Switch", "Connects devices on a local network and forwards Ethernet frames using MAC addresses. VLANs separate traffic; trunks carry multiple VLANs between devices."),
            (4, "Router", "Connects IP networks and forwards packets using a routing table. Provides VLAN gateways and a path to the service provider."),
            (5, "Server", "Provides shared network services or resources to clients. Needs power, a network connection, and the required addressing."),
            (6, "Power Distribution Unit", "Supplies power to rack equipment from a single feed. Keep power connections accessible and identifiable."),
            (7, "Cable Tray", "Supports and organizes cables around rack equipment. Keeps cable runs tidy and ports accessible."),
            (8, "Patch Panel", "Provides a central termination point for fixed cabling. Rear terminations connect to wallports; front patch cords connect those runs to switchports."),
            (9, "Desktop Computer", "An endpoint used to access services and verify connectivity. Its network interface connects it to the wired network."),
            (10, "Network Printer", "An endpoint that provides shared printing over the network. Needs the correct network connection and addressing."),
            (13, "Wallport", "Provides the room-side network jack for an endpoint. Fixed cabling links the jack to a patch-panel termination."),
            (14, "Punch-down Tool", "Seats and trims conductors in IDC terminals at wallports and patch panels. Use the required wiring standard for each termination.")
        };
        foreach (var item in equipment)
        {
            var station = room.stations[item.Item1];
            station.title = item.Item2;
            station.pages = new[] { item.Item3 };
            station.pageTitles = new[] { "EQUIPMENT" };
            station.simpleInformation = true;
            if (station.views != null && station.views.Length > 0) station.views = new[] { station.views[0] };
        }
        EditorUtility.SetDirty(room);
        EditorSceneManager.MarkSceneDirty(room.gameObject.scene);
    }

    public static void PreparePedestalModels()
    {
        var scene = SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != ScenePath)
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        var room = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TssMenuRoom>(true)).First();
        var pedestals = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Renderer>(true))
            .Where(renderer => renderer.name.EndsWith("Pedestal")).ToArray();
        foreach (var station in room.stations)
        {
            if (!station.target) continue;
            var root = station.target.transform.parent;
            if (!root || !(root.name.EndsWith("Display") || root.name.StartsWith("Punch-down Tool"))) continue;
            var pivot = root.Find("Rotation Pivot");
            if (pivot) { station.hoverModel = pivot; FrameModelViews(station); continue; }
            var bounds = MeshBounds(root.gameObject);
            var pedestal = pedestals.FirstOrDefault(p => Vector2.Distance(new Vector2(p.bounds.center.x, p.bounds.center.z),
                new Vector2(bounds.center.x, bounds.center.z)) < .8f);
            if (!pedestal) continue;
            foreach (var motion in root.GetComponentsInChildren<TssMenuExhibitFloat>(true)) UnityEngine.Object.DestroyImmediate(motion);
            pivot = new GameObject("Rotation Pivot").transform;
            pivot.position = bounds.center; pivot.SetParent(root, true);
            foreach (var child in root.Cast<Transform>().Where(t => t != pivot && t != station.target.transform).ToArray())
                child.SetParent(pivot, true);
            float radius = bounds.extents.magnitude;
            var shift = Vector3.up * (pedestal.bounds.max.y + radius + .16f - pivot.position.y);
            pivot.position += shift;
            var hit = station.target as BoxCollider;
            if (hit)
            {
                hit.transform.position = pivot.position;
                hit.center = Vector3.zero;
                hit.size = Vector3.one * (radius * 2 + .08f);
            }
            foreach (var view in station.views) if (view) view.position += shift;
            station.hoverModel = pivot;
            FrameModelViews(station);
        }
        room.stations[11].pages[0] = "WASD / walk\nShift / move faster\nHold right mouse / look\nClick equipment / information\nHold left mouse + drag model / rotate\nDrag the model beside its information panel to keep inspecting it.\nEsc or Back to room / return";
        var controls = GameObject.Find("Control Display Notes");
        if (controls) controls.GetComponent<TextMesh>().text = "WASD   Walk / SHIFT   Move faster\nHold right mouse   Look around\nClick equipment   Information\nHold left mouse + drag   Rotate display\nESC / Back to room   Resume walking";
        EditorUtility.SetDirty(room);
        Physics.SyncTransforms();
        EditorSceneManager.MarkSceneDirty(scene);
    }

    static void FrameModelViews(TssMenuRoom.Station station)
    {
        foreach (var view in station.views)
        {
            if (!view) continue;
            var focus = station.hoverModel.position;
            var facing = Quaternion.LookRotation(focus - view.position);
            view.rotation = Quaternion.LookRotation(focus + facing * Vector3.right * .65f - view.position);
        }
    }

    static void BuildRoom(int index)
    {
        var parent = rooms[index]; float x = index * Pitch;
        var shell = new GameObject("Architecture").transform; shell.SetParent(parent, false);
        Box("Floor", shell, new Vector3(x, -.125f, 0), new Vector3(15.2f, .25f, 10.2f), "Floor");
        Box("Ceiling", shell, new Vector3(x, Height + .08f, 0), new Vector3(15.2f, .16f, 10.2f), "Wall");
        foreach (float z in new[] { -5f, 5f })
        {
            Box(z > 0 ? "North Wall" : "South Wall", shell, new Vector3(x, Height / 2, z), new Vector3(15.2f, Height, .2f), "Wall");
            Box("Skirting", shell, new Vector3(x, .1f, z > 0 ? 4.88f : -4.88f), new Vector3(15, .2f, .045f), "Panel");
            Box("Room Accent", shell, new Vector3(x, 3.38f, z > 0 ? 4.88f : -4.88f), new Vector3(15, .045f, .035f), "Accent" + index, false);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float edge = x + side * 7.5f;
            bool opening = side < 0 ? index > 0 : index < 4;
            if (!opening) Box("End Wall", shell, new Vector3(edge, 1.8f, 0), new Vector3(.2f, Height, 10), "Wall");
            else
            {
                foreach (float z in new[] { -3.2f, 3.2f }) Box("Doorway Wall", shell, new Vector3(edge, 1.8f, z), new Vector3(.2f, Height, 3.6f), "Wall");
                Box("Doorway Lintel", shell, new Vector3(edge, 3.15f, 0), new Vector3(.2f, .9f, 2.8f), "Wall");
                foreach (float z in new[] { -1.4f, 1.4f }) Box("Door Jamb", shell, new Vector3(edge - side * .13f, 1.35f, z), new Vector3(.12f, 2.7f, .075f), "Accent" + index);
                Box("Door Header", shell, new Vector3(edge - side * .13f, 2.72f, 0), new Vector3(.12f, .075f, 2.9f), "Accent" + index);
                float yaw = side > 0 ? 90 : -90;
                var target = side > 0 ? index + 1 : index - 1;
                Label("Next Room Sign", parent, (target + 1).ToString("00") + " / " + Titles[target], new Vector3(edge - side * .16f, 3.13f, 0), 2.65f, .26f, yaw, Colors[target]);
            }
        }
        Board("Room Identity", parent, new Vector3(x, index == 0 ? 3.13f : 2.88f, 4.78f), (index + 1).ToString("00") + "  /  " + Titles[index], Subtitles[index], 7.6f, index == 0 ? .44f : .72f, 0, Colors[index]);
        var lighting = new GameObject("Lighting").transform; lighting.SetParent(parent, false);
        foreach (float dx in new[] { -3.75f, 3.75f }) foreach (float z in new[] { -2.5f, 2.5f })
        {
            Box("Ceiling Luminaire", lighting, new Vector3(x + dx, 3.51f, z), new Vector3(2, .075f, .4f), "Fixture", false);
            LightAt(lighting, new Vector3(x + dx, 3.35f, z), 40f, 9f);
        }
        // Edge markings keep the central circulation route visually open.
        foreach (float z in new[] { -1.15f, 1.15f }) Box("Walkway Edge", shell, new Vector3(x, .003f, z), new Vector3(14.7f, .006f, .028f), "Accent" + index, false);
    }

    static void BuildHallway(Transform building, int index)
    {
        float x = index * Pitch + 9f;
        var hall = new GameObject("Hallway " + (index + 1) + " to " + (index + 2)).transform; hall.SetParent(building);
        Box("Floor", hall, new Vector3(x, -.125f, 0), new Vector3(3.05f, .25f, 2.8f), "Floor");
        Box("Ceiling", hall, new Vector3(x, 2.82f, 0), new Vector3(3.05f, .2f, 3), "Wall");
        foreach (float z in new[] { -1.5f, 1.5f })
        {
            Box("Hallway Wall", hall, new Vector3(x, 1.4f, z), new Vector3(3.05f, 2.8f, .2f), "Wall");
            Box("Guide Strip", hall, new Vector3(x, .22f, z > 0 ? 1.388f : -1.388f), new Vector3(3.05f, .045f, .015f), "Accent" + (index + 1), false);
        }
        Box("Ceiling Light", hall, new Vector3(x, 2.69f, 0), new Vector3(1.3f, .06f, .24f), "Fixture", false);
        LightAt(hall, new Vector3(x, 2.6f, 0), 18, 5);
    }

    static void Exhibit(string name, int roomIndex, Vector3 position, int station, string label)
    {
        var go = GameObject.Find(name); go.transform.SetParent(rooms[roomIndex], true);
        var bounds = MeshBounds(go);
        go.transform.position += position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        bounds = MeshBounds(go);
        float width = Mathf.Max(1.5f, bounds.size.x + .2f), depth = Mathf.Max(1.15f, bounds.size.z + .2f);
        float yaw = position.z < 0 ? 180f : 0f;
        var facing = Quaternion.Euler(0, yaw, 0);
        var pedestal = Box(label + " Pedestal", rooms[roomIndex], new Vector3(bounds.center.x, position.y / 2, bounds.center.z), new Vector3(width, position.y, depth), "Panel");
        pedestal.transform.rotation = facing;
        Label(label + " Label", rooms[roomIndex], label, new Vector3(bounds.center.x, position.y - .18f, bounds.center.z) + facing * new Vector3(0, 0, -depth / 2 - .012f), width - .12f, .19f, yaw, Colors[roomIndex]);
        var hit = go.GetComponentInChildren<BoxCollider>();
        hit.transform.position = bounds.center;
        hit.size = new Vector3(Mathf.Max(.5f, bounds.size.x), Mathf.Max(.35f, bounds.size.y), Mathf.Max(.5f, bounds.size.z));
        ConfigureStation(station, hit, rooms[roomIndex], bounds.center, new Vector3(-.5f, .6f, position.z < 0 ? 2.2f : -2.2f));
        if (station == 9 || station == 8) SetViews(menu.stations[station], bounds.center, new Vector3(0, .5f, -1.8f), new Vector3(0, .5f, 1.8f));
    }

    static void MoveDesk(GameObject go, Vector3 floorCenter)
    {
        var bounds = MeshBounds(go);
        go.transform.position += floorCenter - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        go.transform.SetParent(rooms[floorCenter.x > 7.5f ? 1 : 0], true);
    }

    static Bounds MeshBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => !(r is LineRenderer) && !r.GetComponent<TextMesh>()).ToArray();
        if (rs.Length == 0) throw new InvalidOperationException("No model renderers on " + go.name);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }

    static void ConfigureStation(int index, Collider target, Transform parent, Vector3 focus, Vector3? offset = null)
    {
        menu.stations[index].target = target;
        SetViews(menu.stations[index], focus, offset ?? new Vector3(-.5f, .6f, -2.2f));
    }

    static void SetViews(TssMenuRoom.Station station, Vector3 focus, params Vector3[] offsets)
    {
        station.views = offsets.Select((offset, i) =>
        {
            var t = new GameObject(station.title.Replace('/', '-') + " View " + (i + 1)).transform;
            t.SetParent(views); t.position = focus + offset;
            var direction = Quaternion.LookRotation(focus - t.position);
            t.rotation = Quaternion.LookRotation(focus + direction * Vector3.right * .55f - t.position);
            return t;
        }).ToArray();
    }

    static void AddStation(List<TssMenuRoom.Station> list, string title, Collider hit, Transform parent, string page, Vector3 offset)
    {
        var station = new TssMenuRoom.Station { title = title, target = hit, pages = new[] { page }, pageTitles = new[] { "ORIENTATION" }, accent = Colors[1] };
        SetViews(station, hit.bounds.center, offset); list.Add(station);
    }

    static void BuildBinderWalls(List<TssMenuRoom.Station> stations)
    {
        string[] titles = { "Naming & Racks", "VLANs", "IP Plan", "Cable Schedule", "Circuit Letter", "Wireless", "Credentials" };
        var group = new GameObject("Binder Wall Displays - Seven Tabs").transform; group.SetParent(rooms[0]);
        var template = menu.sampleBinderCanvas;
        for (int i = 0; i < titles.Length; i++)
        {
            var position = new Vector3(-5.85f + i * 1.95f, 1.65f, 4.82f);
            float yaw = 0;
            var frame = Box("Binder " + (i + 1) + " - " + titles[i], group, position, new Vector3(1.725f, 2.4f, .075f), "Panel"); frame.transform.rotation = Quaternion.Euler(0, yaw, 0);
            var page = UnityEngine.Object.Instantiate(template, group); page.name = titles[i] + " Wall Page";
            var canvas = page.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = menu.roomCamera; canvas.sortingOrder = 0;
            var scaler = page.GetComponent<CanvasScaler>(); if (scaler) UnityEngine.Object.DestroyImmediate(scaler);
            var raycaster = page.GetComponent<GraphicRaycaster>(); if (raycaster) UnityEngine.Object.DestroyImmediate(raycaster);
            var rect = page.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f); rect.sizeDelta = new Vector2(3840, 2700);
            page.transform.SetPositionAndRotation(position + Quaternion.Euler(0, yaw, 0) * new Vector3(0, 0, -.045f), Quaternion.Euler(0, yaw, 0)); page.transform.localScale = Vector3.one * .00087f;
            var binder = page.GetComponent<TssMenuRoomSampleBinder>(); binder.initialTab = i; binder.wallDisplay = true;
            var tabs = page.transform.Find("BinderTabs"); if (tabs) tabs.gameObject.SetActive(false);
            var close = page.transform.Find("Close Sample Binder"); if (close) close.gameObject.SetActive(false);
            var heading = page.transform.Find("PanelTitle").GetComponent<Text>(); heading.text = "SAMPLE BINDER  /  " + titles[i].ToUpperInvariant();
            var content = page.transform.Find("BinderViewport/BinderContent");
            for (int p = 0; p < content.childCount; p++)
            {
                var tab = content.GetChild(p);
                if (p != i)
                {
                    // Retain tab indices without duplicating six invisible tables per wall display.
                    var placeholder = new GameObject(tab.name, typeof(RectTransform));
                    placeholder.transform.SetParent(content, false); placeholder.transform.SetSiblingIndex(p);
                    UnityEngine.Object.DestroyImmediate(tab.gameObject); placeholder.SetActive(false);
                }
                else tab.gameObject.SetActive(true);
            }
            var viewport = page.transform.Find("BinderViewport").GetComponent<RectTransform>(); viewport.offsetMin = new Vector2(40, 40); viewport.offsetMax = new Vector2(-40, -120);
            NarrowBinderPage(page);
            if (i == 3) FitCableSchedule(page);
            if (i >= 4) TssMainSceneBinderDisplays.BakePage(page, i - 4);
            foreach (var graphic in page.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            page.SetActive(true);
            var station = new TssMenuRoom.Station { title = "Binder / " + titles[i], target = frame.GetComponent<Collider>(), pages = new[] { "This wall displays the " + titles[i] + " tab using fictional sample training values.\n\nSelect OPEN SAMPLE BINDER to read the complete page and scroll through its contents. Your selected scenario's Binder supplies the assigned requirements." }, pageTitles = new[] { "BINDER REFERENCE" }, accent = Colors[0], showPackageTabs = true, sampleBinderTab = i };
            SetViews(station, position, new Vector3(0, 0, -2.4f)); stations.Add(station);
        }
    }

    public static void NarrowBinderPage(GameObject page)
    {
        if (page.GetComponent<RectTransform>().sizeDelta.x <= 1920f) return;
        foreach (var rect in page.GetComponentsInChildren<RectTransform>(true))
        {
            rect.sizeDelta = new Vector2(rect.sizeDelta.x * .5f, rect.sizeDelta.y);
            if (rect.transform != page.transform)
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x * .5f, rect.anchoredPosition.y);
        }
        foreach (var layout in page.GetComponentsInChildren<LayoutElement>(true))
        {
            if (layout.minWidth > 0) layout.minWidth *= .5f;
            if (layout.preferredWidth > 0) layout.preferredWidth *= .5f;
        }
        foreach (var group in page.GetComponentsInChildren<LayoutGroup>(true))
        {
            group.padding.left /= 2; group.padding.right /= 2;
            if (group is HorizontalLayoutGroup horizontal) horizontal.spacing *= .5f;
        }
        foreach (var text in page.GetComponentsInChildren<Text>(true))
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMaxSize = text.fontSize;
            text.resizeTextMinSize = Mathf.Max(12, Mathf.RoundToInt(text.fontSize * .5f));
        }
    }

    public static void FitCableSchedule(GameObject page)
    {
        var tab = page.GetComponentInChildren<TssCableScheduleTabPresenter>(true).GetComponent<RectTransform>();
        var stack = tab.GetComponent<VerticalLayoutGroup>();
        stack.childControlWidth = true; stack.childForceExpandWidth = true;
        stack.padding.left = stack.padding.right = 24;
        foreach (RectTransform child in tab)
        {
            var size = child.GetComponent<LayoutElement>() ?? child.gameObject.AddComponent<LayoutElement>();
            size.minWidth = 0; size.preferredWidth = 0; size.flexibleWidth = 1;
        }
        var scroll = tab.Find("ScheduleScrollRect");
        var content = scroll.Find("Viewport/Content");
        StretchWidth(scroll.Find("Viewport").GetComponent<RectTransform>(), 0);
        StretchWidth(content.GetComponent<RectTransform>(), 0);
        var rows = content.Cast<Transform>().Where(row => row.name.StartsWith("Row"))
            .Concat(new[] { tab.Find("Row00") });
        float[] columns = { .22f, .16f, .25f, .16f, .21f };
        foreach (var row in rows)
        {
            if (row.parent == content) StretchWidth(row.GetComponent<RectTransform>(), 0);
            var layout = row.GetComponent<HorizontalLayoutGroup>() ?? row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = true; layout.childForceExpandWidth = true; layout.spacing = 2f;
            for (int i = 0; i < row.childCount && i < columns.Length; i++)
            {
                var cell = row.GetChild(i);
                var size = cell.GetComponent<LayoutElement>() ?? cell.gameObject.AddComponent<LayoutElement>();
                size.minWidth = 0; size.preferredWidth = 0; size.flexibleWidth = columns[i];
            }
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(tab);
    }

    static void StretchWidth(RectTransform rect, float margin)
    {
        rect.anchorMin = new Vector2(0, rect.anchorMin.y);
        rect.anchorMax = new Vector2(1, rect.anchorMax.y);
        rect.offsetMin = new Vector2(margin, rect.offsetMin.y);
        rect.offsetMax = new Vector2(-margin, rect.offsetMax.y);
    }

    public static void OrientWallport(GameObject display)
    {
        display.transform.rotation = Quaternion.Euler(0, 180, -90);
        foreach (var child in display.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Port Number ")).ToArray())
            UnityEngine.Object.DestroyImmediate(child.gameObject);
        textMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/MenuRoom/RoomWorldTextDepth.mat");
        var bounds = MeshBounds(display);
        for (int i = 1; i <= 4; i++)
        {
            var port = display.GetComponentsInChildren<Transform>(true).First(t => t.name == "Ethernet Port " + i);
            var position = new Vector3(port.position.x, port.position.y + .075f, bounds.max.z + .008f);
            int number = i == 2 ? 3 : i == 3 ? 2 : i;
            Label("Port Number " + number, display.transform, number.ToString(), position, .075f, .05f, 180, Color.black);
        }
    }

    static GameObject PlacePrefab(string path, string name, Transform parent, Vector3 position, float maxSize)
    {
        var go = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path)); go.name = name; go.transform.SetParent(parent, true);
        foreach (var script in go.GetComponentsInChildren<MonoBehaviour>(true))
            if (script && !(script is TMPro.TMP_Text)) UnityEngine.Object.DestroyImmediate(script);
        foreach (var collider in go.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
        var b = MeshBounds(go); go.transform.localScale *= maxSize / Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        b = MeshBounds(go); go.transform.position += position - b.center; return go;
    }

    static Collider MakeHit(GameObject go)
    {
        var b = MeshBounds(go); var root = new GameObject("Inspect Target"); root.transform.SetParent(go.transform, true); root.transform.position = b.center;
        var box = root.AddComponent<BoxCollider>(); box.size = Vector3.Max(b.size, Vector3.one * .2f);
        // Imported models can have scaled parents; keep the authored hit volume in world metres.
        root.transform.localScale = new Vector3(1 / go.transform.lossyScale.x, 1 / go.transform.lossyScale.y, 1 / go.transform.lossyScale.z);
        return box;
    }

    static GameObject BuildPunchTool(Transform parent, Vector3 position)
    {
        Box("Punch-down Tool Pedestal", parent, new Vector3(position.x, .44f, position.z), new Vector3(1.5f, .88f, 1.15f), "Panel");
        Label("Tool Label", parent, "PUNCH-DOWN TOOL", new Vector3(position.x, .69f, position.z + .59f), 1.3f, .2f, 180, Colors[1]);
        var go = new GameObject("Punch-down Tool (Blockout)"); go.transform.SetParent(parent); go.transform.position = position;
        Box("Handle", go.transform, position, new Vector3(.15f, .13f, .42f), "Accent1", false);
        Box("Grip", go.transform, position + new Vector3(0, .015f, -.02f), new Vector3(.156f, .11f, .22f), "Panel", false);
        Box("Blade", go.transform, position + new Vector3(0, 0, .28f), new Vector3(.035f, .025f, .16f), "Metal", false);
        foreach (float x in new[] { -.017f, .017f }) Box("IDC Fork", go.transform, position + new Vector3(x, 0, .37f), new Vector3(.012f, .025f, .045f), "Metal", false);
        go.transform.rotation = Quaternion.Euler(0, -25, 0); return go;
    }

    static void EnsureMaterials()
    {
        if (!AssetDatabase.IsValidFolder(Materials)) AssetDatabase.CreateFolder("Assets/Materials", "MainScene");
        finishes.Clear();
        Finish("Wall", new Color(.10f, .145f, .185f)); Finish("Floor", new Color(.17f, .20f, .23f)); Finish("Panel", new Color(.035f, .06f, .085f)); Finish("Metal", new Color(.65f, .70f, .74f));
        Finish("Fixture", new Color(.68f, .82f, .9f), true);
        for (int i = 0; i < 5; i++) Finish("Accent" + i, Colors[i], true);
    }

    static void Finish(string name, Color color, bool unlit = false)
    {
        string path = Materials + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat) { mat = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.color = color; if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", .16f); finishes[name] = mat;
    }

    static GameObject Box(string name, Transform parent, Vector3 position, Vector3 size, string material, bool collides = true)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, true); go.transform.position = position; go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = finishes[material]; if (!collides) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>()); return go;
    }

    static GameObject Board(string name, Transform parent, Vector3 position, string title, string subtitle, float width, float height, float yaw, Color accent)
    {
        var rotation = Quaternion.Euler(0, yaw, 0); var go = Box(name, parent, position, new Vector3(width, height, .065f), "Panel"); go.transform.rotation = rotation;
        Label(name + " Title", parent, title, position + rotation * new Vector3(0, height * .28f, -.045f), width - .2f, height * .28f, yaw, accent);
        Label(name + " Notes", parent, subtitle, position + rotation * new Vector3(0, -height * .12f, -.045f), width - .25f, height * .5f, yaw, new Color(.87f, .93f, .97f)); return go;
    }

    static void Label(string name, Transform parent, string value, Vector3 position, float width, float height, float yaw, Color color)
    {
        var text = new GameObject(name, typeof(TextMesh)).GetComponent<TextMesh>(); text.transform.SetParent(parent, true); text.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
        text.text = value; text.fontSize = 80; text.characterSize = .035f; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center; text.color = color;
        if (textMaterial) text.GetComponent<Renderer>().sharedMaterial = textMaterial;
        var size = text.GetComponent<Renderer>().bounds.size; text.characterSize *= Mathf.Min(1, width / Mathf.Max(.001f, Mathf.Max(size.x, size.z)), height / Mathf.Max(.001f, size.y));
    }

    static void LightAt(Transform parent, Vector3 position, float intensity, float range)
    {
        var light = new GameObject("Ceiling Spotlight", typeof(Light)).GetComponent<Light>(); light.transform.SetParent(parent, true); light.transform.SetPositionAndRotation(position, Quaternion.Euler(90, 0, 0));
        light.type = LightType.Spot; light.intensity = intensity; light.range = range; light.spotAngle = 120; light.innerSpotAngle = 70; light.color = new Color(.86f, .93f, 1); light.shadows = LightShadows.None;
    }
}
