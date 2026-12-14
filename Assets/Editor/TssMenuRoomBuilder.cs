using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.Cinemachine;
using StarterAssets;

public static class TssMenuRoomBuilder
{
    const string ScenePath = "Assets/Scenes/MainMenuRoom.unity";
    static readonly Color Navy = new Color(.055f, .105f, .16f);
    static readonly Color Blue = new Color(.12f, .40f, .56f);

    [MenuItem("TSS/Scene Tools/Main Menu Room/Build")]
    public static void Build()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before building the room.");
        var original = SceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(original.path)) original = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        if (original.isDirty) throw new InvalidOperationException("Save the open scene before rebuilding the orientation room.");
        var source = EditorSceneManager.OpenScene("Assets/TSS.unity", OpenSceneMode.Additive);
        var sourcePlayer = source.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ThirdPersonController>(true)).First();
        var playerGroup = UnityEngine.Object.Instantiate(sourcePlayer.transform.parent.gameObject);
        playerGroup.name = "01 Player and Cameras";
        SceneManager.MoveGameObjectToScene(playerGroup, original);
        EditorSceneManager.CloseScene(source, true);

        source = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Additive);
        var menuHost = UnityEngine.Object.Instantiate(source.GetRootGameObjects().First(r => r.name == "TSS Main Menu"));
        menuHost.name = "Scenario Selection (Exit Door)";
        SceneManager.MoveGameObjectToScene(menuHost, original);
        EditorSceneManager.CloseScene(source, true);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.MoveGameObjectToScene(playerGroup, scene);
        SceneManager.MoveGameObjectToScene(menuHost, scene);
        SceneManager.SetActiveScene(scene);
        if (original.path == ScenePath) EditorSceneManager.CloseScene(original, true);
        var player = playerGroup.GetComponentInChildren<ThirdPersonController>(true);
        player.transform.position = new Vector3(0, .08f, -3.1f);
        player.transform.rotation = Quaternion.identity;
        var camera = playerGroup.GetComponentInChildren<Camera>(true);
        camera.tag = "MainCamera";
        var brain = camera.GetComponent<CinemachineBrain>();
        var room = new GameObject("02 Orientation Room");
        Cube("Floor", room.transform, new Vector3(0, -.14f, 0), new Vector3(15, .25f, 10), new Color(.17f, .22f, .27f));
        Cube("North Wall", room.transform, new Vector3(0, 1.8f, 5), new Vector3(15, 3.6f, .2f), Navy);
        Cube("West Wall", room.transform, new Vector3(-7.5f, 1.8f, 0), new Vector3(.2f, 3.6f, 10), Navy);
        Cube("East Wall", room.transform, new Vector3(7.5f, 1.8f, 0), new Vector3(.2f, 3.6f, 10), Navy);
        Cube("South Wall Left", room.transform, new Vector3(-2.5f, 1.8f, -5), new Vector3(10, 3.6f, .2f), Navy);
        Cube("South Wall Right", room.transform, new Vector3(6.5f, 1.8f, -5), new Vector3(2, 3.6f, .2f), Navy);
        Cube("Ceiling", room.transform, new Vector3(0, 3.65f, 0), new Vector3(15, .12f, 10), new Color(.10f, .15f, .19f));

        string[] lightNames = { "Room Light Northwest", "Room Light Northeast", "Room Light Southwest", "Room Light Southeast" };
        Vector3[] lightPositions = { new Vector3(-3.75f, 3.1f, 2.5f), new Vector3(3.75f, 3.1f, 2.5f), new Vector3(-3.75f, 3.1f, -2.5f), new Vector3(3.75f, 3.1f, -2.5f) };
        for (int i = 0; i < lightNames.Length; i++)
        {
            var light = new GameObject(lightNames[i]).AddComponent<Light>();
            light.type = LightType.Point; light.range = 12; light.intensity = 40;
            light.transform.position = lightPositions[i];
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.18f, .22f, .27f);

        var table = Place("Assets/Prefabs/Table_Computer_01_Setup.prefab", "Workstation Briefing", new Vector3(-4.7f, 0, 3.1f), 2.5f, Quaternion.Euler(0, 180, 0));
        var workstationHit = HitTarget(table, new Vector3(-4.7f, 1.1f, 3.1f), new Vector3(2.5f, 2f, 1.7f));
        var rack = Place("Assets/Prefabs/TSSLevel/Rack_42U_A.prefab", "Empty Rack", new Vector3(-2f, 0, -.1f), 2.5f, Quaternion.identity);
        Place("Assets/Prefabs/TSSLevel/TSS_PatchPanel_1U.prefab", "Pre-installed Patch Panel", new Vector3(-2f, 2.15f, -.35f), 1.1f, Quaternion.identity);
        var rackHit = HitTarget(rack, new Vector3(-2f, 1.25f, -.1f), new Vector3(1.6f, 2.5f, 1.5f));
        var ap = Exhibit("Assets/Prefabs/AccessPoint_UAP_nanoHD.prefab", "Access Point", new Vector3(0, 2.3f, 4.25f));
        string[] paths = { "Assets/Prefabs/2960_Cisco_Switch_Prefab.prefab", "Assets/Prefabs/RackRouter_1U_RearFourLED_19in.prefab", "Assets/Prefabs/Server_Prefab.prefab", "Assets/Prefabs/TSSLevel/RackDevices/PDU_1U_Rack.prefab", "Assets/Prefabs/RackCableTray_2U_Front_FingerDuct_19in.prefab", "Assets/Prefabs/TSSLevel/TSS_PatchPanel_1U.prefab" };
        string[] names = { "Switch", "Router", "Server", "PDU", "Cable Tray", "Patch Panel" };
        var exhibits = new GameObject[6];
        for (int i = 0; i < 6; i++) exhibits[i] = Exhibit(paths[i], names[i], new Vector3(5.7f, 1.5f, 3.65f - 1.3f * i));
        var desktop = Exhibit("Assets/Prefabs/(Prb)PCCase.prefab", "Workstation", new Vector3(-5.7f, 1.35f, 3.5f));
        var printer = Exhibit("Assets/Prefabs/TSSLevel/TSS_Printer_Placement.prefab", "Printer", new Vector3(-3.7f, .8f, 3.5f), false);
        var door = Cube("Exit Door - Scenario Selection", room.transform, new Vector3(4.5f, 1.15f, -4.85f), new Vector3(1.8f, 2.3f, .16f), Blue);
        Label("START SCENARIO", new Vector3(4.5f, 2.45f, -4.7f), 0.12f);

        var manager = new GameObject("03 Orientation Interactions").AddComponent<TssMenuRoom>();
        manager.roomCamera = camera; manager.player = player; manager.playerInput = player.GetComponent<StarterAssetsInputs>(); manager.brain = brain;
        manager.stations = new TssMenuRoom.Station[13];
        Station(manager, 0, "Work Package Briefing", workstationHit, new[] {
            "WP1  |  Set up the physical network. Place equipment in its intended locations and identify it correctly. Placement and naming are evaluated separately.",
            "WP2  |  Build the required connections. Consult the scenario cable schedule and verify endpoints, ports, and cable types.",
            "WP3  |  Configure network devices. Use the provided addressing and configuration requirements, then verify interfaces and connectivity.",
            "WP4  |  Complete the remaining scenario tasks and review the evaluated results before submitting. The exact checklist comes from the selected scenario." },
            View("Workstation Camera", new Vector3(-4.7f, 1.75f, 1.5f), new Vector3(-4.7f, 1.45f, 3.2f)));
        Station(manager, 1, "Rack Orientation", rackHit, new[] {
            "FRONT  |  This rack begins without student-installed network devices. Inspect the rack layout before deciding where equipment belongs.",
            "REAR  |  Walk around the rack to inspect the rear side, cable paths, and termination points.",
            "PATCH PANEL  |  The patch panel is pre-installed infrastructure. Inspect its front and rear before connecting the scenario equipment." },
            View("Rack Front Camera", new Vector3(-2f, 1.45f, -2.25f), new Vector3(-2f, 1.4f, -.1f)),
            View("Rack Rear Camera", new Vector3(-2f, 1.45f, 2.25f), new Vector3(-2f, 1.4f, -.1f)),
            View("Rack Top Camera", new Vector3(-2f, 2.85f, -1.55f), new Vector3(-2f, 2.2f, -.1f)));
        Station(manager, 2, "Access Point", HitTarget(ap, ap.transform.position, Vector3.one), new[] { "Wireless access point  |  Provides a wireless connection to the network. Inspect its placement and required network connection in the scenario." }, View("AP Camera", new Vector3(0, 2.1f, 2.4f), ap.transform.position));
        for (int i = 0; i < 6; i++)
        {
            var item = exhibits[i];
            Station(manager, i + 3, names[i], HitTarget(item, item.transform.position, new Vector3(1.2f, 1f, 1.1f)),
                new[] { names[i] + "  |  Inspect this device, its physical connections, and where it belongs in the scenario. The selected scenario supplies the graded requirements." },
                View(names[i] + " Camera", item.transform.position + new Vector3(-1.8f, .1f, -.25f), item.transform.position));
        }
        Station(manager, 9, "Workstation", HitTarget(desktop, desktop.transform.position, Vector3.one), new[] { "Workstation  |  An endpoint used to access network services. Check its physical connection and configuration requirements." }, View("Desktop Camera", desktop.transform.position + new Vector3(0, .2f, -1.5f), desktop.transform.position));
        Station(manager, 10, "Printer", HitTarget(printer, printer.transform.position, Vector3.one), new[] { "Printer  |  A shared endpoint. Check its assigned location, network connection, and addressing requirements." }, View("Printer Camera", printer.transform.position + new Vector3(0, .2f, -1.5f), printer.transform.position));
        var controls = Cube("Controls Display", room.transform, new Vector3(-5.5f, 1.5f, -2.7f), new Vector3(.12f, 1.6f, 1.7f), Blue);
        Label("CONTROLS", new Vector3(-5.35f, 2.35f, -2.7f), .08f);
        var controlsText = new GameObject("Controls Board Text").AddComponent<TextMesh>();
        controlsText.transform.SetParent(controls.transform, true);
        controlsText.transform.SetPositionAndRotation(new Vector3(-5.42f, 1.5f, -2.7f), Quaternion.Euler(0, -90, 0));
        controlsText.transform.localScale = new Vector3(1f / 1.7f, 1f / 1.6f, 1f / .12f);
        controlsText.text = "WASD  MOVE\nHOLD RIGHT MOUSE  LOOK\nHOVER  HIGHLIGHT\nLEFT CLICK  INSPECT\nESC  RETURN";
        controlsText.fontSize = 64;
        controlsText.characterSize = .017f;
        controlsText.anchor = TextAnchor.MiddleCenter;
        controlsText.alignment = TextAlignment.Center;
        controlsText.color = new Color(.9f, .95f, .98f);
        Station(manager, 11, "Controls", controls.GetComponent<Collider>(), new[] { "WASD to move, hold right mouse to look, and hover an exhibit to highlight it. Left click to inspect. Use the panel buttons to change pages or rack views. Press Esc or Back to Room to resume walking." }, View("Controls Camera", new Vector3(-3.8f, 1.55f, -2.7f), controls.transform.position));
        Station(manager, 12, "Exit Door", door.GetComponent<Collider>(), Array.Empty<string>(), View("Door Camera", new Vector3(4.5f, 1.7f, -2.8f), door.transform.position));

        var host = menuHost.GetComponentInChildren<TssScenarioStartupMenu>(true);
        var so = new SerializedObject(host);
        manager.scenarioCanvas = so.FindProperty("scenarioMenuCanvasInstance").objectReferenceValue as GameObject;
        BuildUi(manager);
        if (manager.scenarioCanvas) manager.scenarioCanvas.SetActive(false);
        EditorSceneManager.SaveScene(scene, ScenePath);
        TssMenuRoomRedesign.Apply();
        if (original.IsValid() && original.path != ScenePath && !string.IsNullOrEmpty(original.path)) EditorSceneManager.OpenScene(original.path, OpenSceneMode.Single);
        Debug.Log("Built " + ScenePath + " with 13 capstone stations, player rig, and scenario selection.");
    }

    static void Station(TssMenuRoom room, int i, string title, Collider hit, string[] pages, params Transform[] views)
    { room.stations[i] = new TssMenuRoom.Station { title = title, target = hit, pages = pages, views = views, opensScenarioMenu = title == "Exit Door" }; }

    static GameObject Cube(string name, Transform parent, Vector3 position, Vector3 size, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
        if (parent) go.transform.SetParent(parent);
        go.transform.position = position; go.transform.localScale = size;
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); material.color = color;
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    static GameObject Place(string path, string name, Vector3 position, float maxSize, Quaternion rotation)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!prefab) throw new InvalidOperationException("Missing exhibit prefab: " + path);
        var root = new GameObject(name); root.transform.position = position;
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.transform.SetParent(root.transform); instance.transform.localPosition = Vector3.zero; instance.transform.localRotation = rotation;
        foreach (var component in instance.GetComponentsInChildren<MonoBehaviour>(true)) if (component) UnityEngine.Object.DestroyImmediate(component);
        foreach (var nestedCamera in instance.GetComponentsInChildren<Camera>(true)) UnityEngine.Object.DestroyImmediate(nestedCamera);
        foreach (var listener in instance.GetComponentsInChildren<AudioListener>(true)) UnityEngine.Object.DestroyImmediate(listener);
        foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
        var renderers = instance.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            float factor = maxSize / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            instance.transform.localScale *= factor;
            bounds = instance.GetComponentsInChildren<Renderer>(true)[0].bounds;
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true)) bounds.Encapsulate(renderer.bounds);
            instance.transform.position += new Vector3(position.x - bounds.center.x, position.y - bounds.min.y, position.z - bounds.center.z);
        }
        return root;
    }

    static GameObject Exhibit(string path, string name, Vector3 position, bool floating = true)
    {
        Cube(name + " Plinth", null, new Vector3(position.x, position.y - .62f, position.z), new Vector3(1.4f, .1f, 1.2f), Blue);
        var item = Place(path, name + " Display", position, .85f, Quaternion.identity);
        if (floating) item.AddComponent<TssMenuExhibitFloat>();
        Label(name.ToUpperInvariant(), position + new Vector3(0, -.48f, -.58f), .08f);
        return item;
    }

    static Collider HitTarget(GameObject parent, Vector3 center, Vector3 size)
    {
        var hit = new GameObject("Inspect Target"); hit.transform.SetParent(parent.transform);
        hit.transform.position = center;
        var box = hit.AddComponent<BoxCollider>(); box.size = size;
        return box;
    }

    static Transform View(string name, Vector3 position, Vector3 lookAt)
    {
        var view = new GameObject(name).transform; view.position = position;
        view.rotation = Quaternion.LookRotation(lookAt - position);
        return view;
    }

    static void Label(string value, Vector3 position, float size)
    {
        var text = new GameObject(value).AddComponent<TextMesh>();
        text.text = value; text.characterSize = size * .13f; text.fontSize = 80; text.anchor = TextAnchor.MiddleCenter; text.color = new Color(.66f, .83f, .88f);
        text.transform.position = position;
        text.transform.rotation = Quaternion.Euler(0, position.z < -4.5f ? 180 : position.x > 4.5f ? 90 : position.x < -5f && position.z < 0 ? -90 : 0, 0);
    }

    static void BuildUi(TssMenuRoom room)
    {
        var canvas = new GameObject("Orientation HUD", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
        var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
        room.promptText = Text("Interaction Prompt", canvas.transform, "WASD  MOVE     HOLD RIGHT CLICK  LOOK     LEFT CLICK  INSPECT", 22, new Vector2(0, -460), new Vector2(1400, 50));
        var panel = new GameObject("Information Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        panel.transform.SetParent(canvas.transform, false);
        room.informationPanel = (RectTransform)panel.transform;
        room.informationPanel.anchorMin = room.informationPanel.anchorMax = new Vector2(1, .5f);
        room.informationPanel.pivot = new Vector2(1, .5f);
        room.informationPanel.sizeDelta = new Vector2(630, 700);
        room.informationPanel.anchoredPosition = new Vector2(700, 0);
        panel.GetComponent<Image>().color = new Color(.04f, .09f, .14f, .96f);
        room.information = panel.GetComponent<CanvasGroup>();
        room.titleText = Text("Heading", panel.transform, "", 32, new Vector2(0, 275), new Vector2(550, 80));
        room.bodyText = Text("Information", panel.transform, "", 24, new Vector2(0, 0), new Vector2(550, 430));
        room.bodyText.alignment = TextAnchor.UpperLeft;
        room.pageText = Text("Page Number", panel.transform, "", 21, new Vector2(0, -270), new Vector2(120, 50));
        Button("Previous", panel.transform, new Vector2(-180, -285), room.Previous);
        Button("Next", panel.transform, new Vector2(180, -285), room.Next);
        Button("Back to Room", panel.transform, new Vector2(0, -330), room.Close);
        room.returnButton = Button("Back to Room", canvas.transform, new Vector2(-800, 455), room.Close);
        room.returnButton.SetActive(false);
    }

    static Text Text(string name, Transform parent, string value, int size, Vector2 position, Vector2 dimensions)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)); go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform; rect.sizeDelta = dimensions; rect.anchoredPosition = position;
        var label = go.GetComponent<Text>(); label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.text = value; label.fontSize = size; label.color = Color.white; label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
        return label;
    }

    static GameObject Button(string name, Transform parent, Vector2 position, UnityEngine.Events.UnityAction action)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform; rect.sizeDelta = new Vector2(name == "Back to Room" ? 230 : 145, 48); rect.anchoredPosition = position;
        go.GetComponent<Image>().color = Blue; UnityEventTools.AddPersistentListener(go.GetComponent<Button>().onClick, action);
        Text("Label", go.transform, name, 19, Vector2.zero, rect.sizeDelta);
        return go;
    }
}
