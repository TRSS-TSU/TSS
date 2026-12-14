using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Author fixed wall examples through the same JSON content and presenter used by the student Binder.
public static class TssMainSceneBinderDisplays
{
    [MenuItem("TSS/Scene Tools/MainScene/Update Binder Reference Displays")]
    public static void Bake()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (Application.isPlaying || scene.path != "Assets/Scenes/MainScene.unity")
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        string[] pages = { "Circuit Letter Wall Page", "Wireless Wall Page", "Credentials Wall Page" };
        for (int i = 0; i < pages.Length; i++)
        {
            var page = GameObject.Find(pages[i]);
            Undo.RegisterFullObjectHierarchyUndo(page, "Author Binder reference example");
            BakePage(page, i);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    public static void BakePage(GameObject page, int kind)
    {
        var json = System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Scenarios/capstone.json"));
        var data = JsonUtility.FromJson<TssExternalScenarioData>(json);
        var scenario = ScriptableObject.CreateInstance<TssScenarioDefinition>();
        try
        {
            scenario.scenarioId = "DEMO-1042";
            scenario.binderReference = data.binderReference;
            var config = data.networkScenario;
            // Match the fixed example addresses/VLANs on the other four wall displays.
            config.profileSeed = 1042; config.vlanMinimum = 100;
            config.circuitId = "EX-1042-01";
            config.ssid = "TSS-DEMO-GUEST"; config.wifiPassphrase = "Demo-WiFi-882!";
            config.apAdminPassword = "DemoAP-482!";
            config.enableSecret = "DemoEnable-731!";
            config.consolePassword = "DemoConsole-526!";
            config.vtyPassword = "DemoVTY-394!";
            var profile = TssNetworkRunProfile.Create(1042, config, "DEMO-STUDENT");
            var presenter = page.GetComponentInChildren<TssBinderReferenceTabPresenter>(true);
            var serialized = new SerializedObject(presenter);
            var content = (Transform)serialized.FindProperty("tableContent").objectReferenceValue;
            var template = (GameObject)serialized.FindProperty("rowTemplate").objectReferenceValue;
            foreach (var child in content.Cast<Transform>().Where(t => t.name != "Header" && t.gameObject != template).ToArray())
                UnityEngine.Object.DestroyImmediate(child.gameObject);

            var tab = presenter.GetComponent<RectTransform>();
            var binderContent = tab.parent.GetComponent<RectTransform>();
            binderContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 2500);
            var stack = tab.GetComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset(24, 24, 12, 12);
            stack.spacing = 18; stack.childControlWidth = true; stack.childForceExpandWidth = true;
            SetHeight(tab.Find("SectionTitle"), 80);
            SetHeight(tab.Find("ScenarioHeading"), 70);
            SetHeight(tab.Find("IntroParagraph"), kind == 1 ? 260 : 150);
            SetHeight(tab.Find("Note"), kind == 1 ? 190 : 150);
            var table = tab.Find("Table").GetComponent<RectTransform>();
            SetHeight(table, kind == 2 ? 1800 : kind == 1 ? 1250 : 620);
            var scroll = table.GetComponent<ScrollRect>();
            scroll.enabled = false;
            var viewport = table.Find("Viewport");
            foreach (var mask in viewport.GetComponents<Mask>()) mask.enabled = false;
            foreach (var mask in viewport.GetComponents<RectMask2D>()) mask.enabled = false;
            LayoutRebuilder.ForceRebuildLayoutImmediate(tab);

            presenter.SetValues(scenario, profile);
            var configured = kind == 0 ? data.binderReference.circuitLetter : kind == 1 ? data.binderReference.wireless : data.binderReference.credentials;
            tab.Find("SectionTitle").GetComponent<Text>().text = configured.sectionTitle;
            page.transform.Find("PanelTitle").GetComponent<Text>().text = "SAMPLE BINDER  /  " + configured.sectionTitle.ToUpperInvariant();
            foreach (var text in tab.GetComponentsInChildren<Text>(true))
            {
                text.raycastTarget = false;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 26;
                text.resizeTextMaxSize = Math.Max(32, text.fontSize);
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Truncate;
            }
            var banner = content.Cast<Transform>().FirstOrDefault(row => row.GetComponentsInChildren<Text>(true)
                .Any(text => text.text == "Login banner"));
            if (banner) FormatBanner(banner);
            foreach (var button in page.GetComponentsInChildren<Button>(true)) button.gameObject.SetActive(false);
            var sample = page.GetComponent<TssMenuRoomSampleBinder>();
            sample.bakedContent = true;
            EditorUtility.SetDirty(sample);
            LayoutRebuilder.ForceRebuildLayoutImmediate(tab);
            Canvas.ForceUpdateCanvases();
        }
        finally { UnityEngine.Object.DestroyImmediate(scenario); }
    }

    static void FormatBanner(Transform row)
    {
        var horizontal = row.GetComponent<HorizontalLayoutGroup>();
        if (horizontal) UnityEngine.Object.DestroyImmediate(horizontal);
        var cells = row.Cast<Transform>().ToArray();
        var label = cells[0].GetComponentInChildren<Text>(true);
        var value = cells[1].GetComponentInChildren<Text>(true);
        foreach (var extra in cells[0].Cast<Transform>().Where(t => t != label.transform).ToArray())
            UnityEngine.Object.DestroyImmediate(extra.gameObject);
        var labelGroup = cells[0].GetComponent<VerticalLayoutGroup>();
        if (labelGroup) UnityEngine.Object.DestroyImmediate(labelGroup);
        var stack = row.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.childControlWidth = true; stack.childForceExpandWidth = true;
        stack.childControlHeight = true; stack.childForceExpandHeight = false;
        SetHeight(cells[0], 65);
        label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(12, 6); label.rectTransform.offsetMax = new Vector2(-12, -6);
        value.fontSize = 32; value.resizeTextForBestFit = false; value.lineSpacing = 1.1f;
        LayoutRebuilder.ForceRebuildLayoutImmediate(row.GetComponent<RectTransform>());
        float height = Mathf.Ceil(value.preferredHeight + 28);
        SetHeight(cells[1], height);
        SetHeight(row, height + 65);
    }

    static void SetHeight(Transform transform, float height)
    {
        var size = transform.GetComponent<LayoutElement>() ?? transform.gameObject.AddComponent<LayoutElement>();
        size.minHeight = size.preferredHeight = height; size.flexibleHeight = 0;
    }
}
