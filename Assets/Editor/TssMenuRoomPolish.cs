using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public static class TssMenuRoomPolish
{
    [MenuItem("TSS/Scene Tools/Main Menu Room/Polish")]
    public static void Apply()
    {
        var room = Object.FindFirstObjectByType<TssMenuRoom>();
        if (!room || room.gameObject.scene.path != "Assets/Scenes/MainMenuRoom.unity")
            throw new System.InvalidOperationException("Open MainMenuRoom before applying its presentation fixes.");

        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.gameObject.scene != room.gameObject.scene) continue;
            Undo.RecordObject(light, "Set room light intensity");
            light.intensity = 40f;
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.18f, .22f, .27f);

        var names = new[] { "ACCESS POINT", "SWITCH", "ROUTER", "SERVER", "PDU", "CABLE TRAY", "PATCH PANEL", "WORKSTATION", "PRINTER", "START SCENARIO", "CONTROLS" };
        foreach (var mesh in Object.FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
        {
            if (!names.Contains(mesh.gameObject.name)) continue;
            Undo.RecordObject(mesh, "Resize label");
            Undo.RecordObject(mesh.transform, "Face label into room");
            mesh.characterSize = (mesh.gameObject.name == "START SCENARIO" ? .12f : .08f) * .13f;
            mesh.color = new Color(.66f, .83f, .88f);
            var p = mesh.transform.position;
            mesh.transform.rotation = Quaternion.Euler(0, p.z < -4.5f ? 180 : p.x > 4.5f ? 90 : p.x < -5f && p.z < 0 ? -90 : 0, 0);
        }

        var printer = GameObject.Find("Printer Display");
        var motion = printer.GetComponent<TssMenuExhibitFloat>();
        if (motion) Undo.DestroyObjectImmediate(motion);
        Undo.RecordObject(printer.transform, "Rest printer on plinth");
        printer.transform.position = new Vector3(printer.transform.position.x, .8f, printer.transform.position.z);

        var panel = room.informationPanel;
        Wire(panel.Find("Previous").GetComponent<Button>(), room.Previous);
        Wire(panel.Find("Next").GetComponent<Button>(), room.Next);
        Wire(panel.Find("Back to Room").GetComponent<Button>(), room.Close);

        if (!room.returnButton)
        {
            var canvas = room.information.GetComponentInParent<Canvas>();
            var back = new GameObject("Return to Room Overlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            Undo.RegisterCreatedObjectUndo(back, "Add return button");
            back.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)back.transform;
            rect.sizeDelta = new Vector2(235, 52);
            rect.anchoredPosition = new Vector2(-800, 455);
            back.GetComponent<Image>().color = new Color(.12f, .40f, .56f);
            var label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            label.transform.SetParent(back.transform, false);
            ((RectTransform)label.transform).sizeDelta = rect.sizeDelta;
            var text = label.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = "Back to Room";
            text.fontSize = 20;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            Undo.RecordObject(room, "Assign return button");
            room.returnButton = back;
            back.SetActive(false);
        }
        Wire(room.returnButton.GetComponent<Button>(), room.Close);
        EditorSceneManager.MarkSceneDirty(room.gameObject.scene);
        EditorSceneManager.SaveScene(room.gameObject.scene);
    }

    static void Wire(Button button, UnityAction action)
    {
        for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
            UnityEventTools.RemovePersistentListener(button.onClick, i);
        UnityEventTools.AddPersistentListener(button.onClick, action);
        EditorUtility.SetDirty(button);
    }
}
