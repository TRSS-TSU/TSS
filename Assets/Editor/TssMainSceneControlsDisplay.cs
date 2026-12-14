using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class TssMainSceneControlsDisplay
{
    static readonly Color Ink = new Color(.88f, .95f, 1f);
    static readonly Color Cyan = new Color(.25f, .9f, 1f, .48f);

    [MenuItem("TSS/Scene Tools/MainScene/Update Controls Display")]
    public static void Build()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (EditorApplication.isPlaying || scene.path != "Assets/Scenes/MainScene.unity")
            throw new InvalidOperationException("Open MainScene outside Play Mode first.");
        var menu = UnityEngine.Object.FindFirstObjectByType<TssMenuRoom>();
        var board = GameObject.Find("Control Display").transform;
        Undo.RecordObject(board, "Resize Controls display");
        var wallCenter = board.parent.Find("Architecture/End Wall").GetComponent<Renderer>().bounds.center;
        board.position = new Vector3(board.position.x, wallCenter.y, wallCenter.z);
        board.localScale = new Vector3(3.4f, 2.23f, .065f);
        foreach (string name in new[] { "Control Display Title", "Control Display Notes", "Interactive Controls Wall" })
        {
            var old = GameObject.Find(name);
            if (old) Undo.DestroyObjectImmediate(old);
        }
        var oldGuide = menu.informationPanel.Find("Interactive Controls Guide");
        if (oldGuide) Undo.DestroyObjectImmediate(oldGuide.gameObject);

        var keyboard = ImportSprite("Assets/Images/kb.jpg");
        var mouse = ImportSprite("Assets/Images/mouse.jpg");
        var left = MouseMask("ControlsMouseLeft", new[] {
            new Vector2(234,78), new Vector2(208,85), new Vector2(184,100), new Vector2(171,117),
            new Vector2(163,146), new Vector2(161,189), new Vector2(167,231), new Vector2(174,264),
            new Vector2(211,272), new Vector2(225,271), new Vector2(232,259) });
        var right = MouseMask("ControlsMouseRight", new[] {
            new Vector2(283,78), new Vector2(309,87), new Vector2(330,101), new Vector2(346,121),
            new Vector2(353,150), new Vector2(355,190), new Vector2(352,229), new Vector2(349,263),
            new Vector2(303,274), new Vector2(289,272), new Vector2(284,261) });

        var wall = Guide(board.parent, "Interactive Controls Wall", keyboard, mouse, left, right);
        wall.transform.SetPositionAndRotation(board.position + board.rotation * new Vector3(0, 0, -.045f), board.rotation);
        wall.transform.localScale = Vector3.one * (3.4f / 1300f);
        var canvas = wall.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = menu.roomCamera;
        var raycaster = wall.gameObject.AddComponent<GraphicRaycaster>();
        raycaster.blockingObjects = GraphicRaycaster.BlockingObjects.ThreeD;
        Undo.RecordObject(menu, "Use wall Controls display only");
        menu.stations[11].target = null;
        menu.stations[11].title = "Room Controls";
        menu.stations[11].pages = new string[0];
        menu.stations[11].pageTitles = new string[0];
        menu.stations[11].views = new Transform[0];
        EditorUtility.SetDirty(menu);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    static TssControlsGuide Guide(Transform parent, string name, Sprite keyboard, Sprite mouse, Sprite left, Sprite right)
    {
        var root = Rect(parent, name, Vector2.zero, new Vector2(1300, 850));
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Create interactive Controls display");
        var background = root.gameObject.AddComponent<Image>();
        background.color = new Color(.025f, .045f, .06f);
        var guide = root.gameObject.AddComponent<TssControlsGuide>();
        Label(root, "Hover Hint", "ROOM CONTROLS  /  HOVER A COMMAND", new Vector2(0, 382), new Vector2(1200, 45), 27, TextAnchor.MiddleCenter);
        Label(root, "Keyboard Label", "KEYBOARD", new Vector2(-525, 325), new Vector2(180, 35), 21, TextAnchor.MiddleLeft);
        Label(root, "Mouse Label", "MOUSE", new Vector2(525, 325), new Vector2(160, 35), 21, TextAnchor.MiddleCenter);
        var kb = Picture(root, "Keyboard", keyboard, new Vector2(-105, 145), new Vector2(1010, 338));
        var ms = Picture(root, "Mouse", mouse, new Vector2(510, 158), new Vector2(190, 244));
        var w = Key(kb.transform, "W Highlight", new Rect(127, 148, 39, 39));
        var a = Key(kb.transform, "A Highlight", new Rect(93, 191, 37, 37));
        var s = Key(kb.transform, "S Highlight", new Rect(136, 191, 37, 37));
        var d = Key(kb.transform, "D Highlight", new Rect(180, 191, 37, 37));
        var shift = Key(kb.transform, "Shift Highlight", new Rect(19, 233, 90, 37));
        var esc = Key(kb.transform, "Escape Highlight", new Rect(19, 40, 37, 37));
        var leftButton = Picture(ms.transform, "Left Button Highlight", left, Vector2.zero, new Vector2(190, 244));
        var rightButton = Picture(ms.transform, "Right Button Highlight", right, Vector2.zero, new Vector2(190, 244));
        leftButton.color = rightButton.color = Cyan;
        guide.commands = new[] {
            Row(root, "WASD  /  Walk", "Move through the rooms", new Vector2(-310, -102), w, a, s, d),
            Row(root, "SHIFT  /  Move faster", "Hold while walking", new Vector2(-310, -200), shift),
            Row(root, "ESC  /  Back to room", "Close the current information view", new Vector2(-310, -298), esc),
            Row(root, "RIGHT MOUSE  /  Look", "Hold and move the mouse", new Vector2(310, -102), rightButton),
            Row(root, "LEFT MOUSE  /  Information", "Click an equipment model", new Vector2(310, -200), leftButton),
            Row(root, "LEFT MOUSE + DRAG  /  Rotate", "Drag to turn; hold Shift to roll", new Vector2(310, -298), leftButton, shift)
        };
        Label(root, "Footer", "INSPECTING EQUIPMENT  /  SCROLL WHEEL TO ZOOM", new Vector2(0, -390), new Vector2(1200, 35), 21, TextAnchor.MiddleCenter);
        guide.HighlightCommand(-1);
        return guide;
    }

    static TssControlsGuide.Command Row(Transform parent, string title, string note, Vector2 position, params Graphic[] highlights)
    {
        var rect = Rect(parent, title, position, new Vector2(590, 86));
        var image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        Label(rect, "Command", title, new Vector2(0, 17), new Vector2(552, 32), 24, TextAnchor.MiddleLeft);
        var hint = Label(rect, "Description", note, new Vector2(0, -18), new Vector2(552, 30), 21, TextAnchor.MiddleLeft);
        hint.color = new Color(.64f, .76f, .81f);
        return new TssControlsGuide.Command { row = image, highlights = highlights };
    }

    static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    static Text Label(Transform parent, string name, string value, Vector2 position, Vector2 size, int fontSize, TextAnchor alignment)
    {
        var label = Rect(parent, name, position, size).gameObject.AddComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = fontSize;
        label.text = value;
        label.color = Ink;
        label.alignment = alignment;
        label.raycastTarget = false;
        return label;
    }

    static Image Picture(Transform parent, string name, Sprite sprite, Vector2 position, Vector2 size)
    {
        var image = Rect(parent, name, position, size).gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }

    static Image Key(Transform keyboard, string name, Rect pixels)
    {
        var image = Picture(keyboard, name, null, new Vector2(pixels.center.x - 505, 169 - pixels.center.y), pixels.size);
        image.color = Cyan;
        return image;
    }

    static Sprite ImportSprite(string path)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static Sprite MouseMask(string name, Vector2[] polygon)
    {
        const int width = 458, height = 588;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                bool inside = false;
                for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
                    if ((polygon[i].y > y) != (polygon[j].y > y) && x < (polygon[j].x - polygon[i].x) * (y - polygon[i].y) / (polygon[j].y - polygon[i].y) + polygon[i].x)
                        inside = !inside;
                if (inside) pixels[(height - 1 - y) * width + x] = new Color32(255, 255, 255, 255);
            }
        texture.SetPixels32(pixels);
        texture.Apply();
        string path = "Assets/Images/" + name + ".png";
        File.WriteAllBytes(path, texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        return ImportSprite(path);
    }
}
