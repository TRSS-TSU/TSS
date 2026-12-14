using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class TssCapstoneCompletionPreview
{
    [MenuItem("TSS/Developer/CAPSTONE Test/Show Completion Button", true)]
    [MenuItem("TSS/Developer/CAPSTONE Test/Hide Completion Button", true)]
    private static bool CanPreview() => EditorApplication.isPlaying && TssRuntimeUi.Instance;

    [MenuItem("TSS/Developer/CAPSTONE Test/Show Completion Button")]
    public static void Show()
    {
        var hud = TssRuntimeUi.Instance;
        var button = FindButton("EndScenarioButton");
        if (hud && button)
            TssCapstoneCompletionTest.Install(hud, button);
    }

    [MenuItem("TSS/Developer/CAPSTONE Test/Hide Completion Button")]
    public static void Hide()
    {
        var button = FindButton("CapstoneCompletionTestButton");
        if (button) Object.Destroy(button.gameObject);
    }

    private static Button FindButton(string name)
        => Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(button => button.name == name && TssRuntimeUi.Instance
                && button.gameObject.scene == TssRuntimeUi.Instance.gameObject.scene);
}
