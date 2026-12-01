using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Highlights keyboard keys and mouse buttons on the wall Controls display.
public sealed class TssControlsGuide : MonoBehaviour, IPointerEnterHandler, IPointerMoveHandler, IPointerExitHandler
{
    [System.Serializable]
    public sealed class Command
    {
        public Image row;
        public Graphic[] highlights;
    }

    public Command[] commands;
    public Color idleColor = new Color(.075f, .12f, .16f);
    public Color hoverColor = new Color(.12f, .32f, .39f);

    public void OnPointerEnter(PointerEventData data) { Hover(data); }
    public void OnPointerMove(PointerEventData data) { Hover(data); }
    public void OnPointerExit(PointerEventData data) { HighlightCommand(-1); }
    void OnEnable() { HighlightCommand(-1); }
    void OnDisable() { HighlightCommand(-1); }

    void Hover(PointerEventData data)
    {
        int selected = -1;
        for (int i = 0; commands != null && i < commands.Length; i++)
            if (commands[i].row && RectTransformUtility.RectangleContainsScreenPoint(
                commands[i].row.rectTransform, data.position, data.enterEventCamera))
            { selected = i; break; }
        HighlightCommand(selected);
    }

    public void HighlightCommand(int selected)
    {
        // Clear first: several commands share the left mouse button.
        for (int i = 0; commands != null && i < commands.Length; i++)
        {
            if (commands[i].row) commands[i].row.color = i == selected ? hoverColor : idleColor;
            foreach (var graphic in commands[i].highlights)
                if (graphic) graphic.enabled = false;
        }
        if (commands != null && selected >= 0 && selected < commands.Length)
            foreach (var graphic in commands[selected].highlights)
                if (graphic) graphic.enabled = true;
    }
}
