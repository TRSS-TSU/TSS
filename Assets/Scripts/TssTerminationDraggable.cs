using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class TssTerminationDraggable : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
{
    private TssWallportTerminationView _view;
    private RectTransform _board;
    private RectTransform _rect;
    [SerializeField] private Image[] _strand;
    [SerializeField] private Image[] _stripe;
    [SerializeField] private Image _end;
    [SerializeField] private Image _grabFrame;
    [SerializeField] private Image _grabCenter;
    private Vector2 _home;
    private Vector2 _cableEnd;
    private bool _tool;
    private bool _terminated;
    private bool _cut;
    private Color _color;

    public TssConductorColor Conductor { get; private set; }
    public int RotationSteps { get; private set; }
    public bool Flipped { get; private set; }
    public bool Terminated => _terminated;
    public bool CanEnterBank(bool upper) => RotationSteps % 2 == 1 && ((RotationSteps == 3) != Flipped) == upper;

    public void Bind(TssWallportTerminationView view, RectTransform board, Vector2 home, TssConductorColor conductor, bool tool, Color color, Vector2 cableEnd, bool createVisuals = true)
    {
        _view = view;
        _board = board;
        _home = home;
        _cableEnd = cableEnd;
        _color = color;
        Conductor = conductor;
        _tool = tool;
        _rect = GetComponent<RectTransform>();
        if (_tool)
            return;
        if (!createVisuals)
        {
            UpdateStrand();
            return;
        }
        if (_strand != null && _strand.Length == 3 && _end && _grabFrame && _grabCenter)
        {
            UpdateStrand();
            return;
        }

        // Keep a visible, generous grab target at the wire's movable tip. The
        // parent Image remains the raycast target; these marker Images are visual only.
        var grab = new GameObject("Wire grab point", typeof(RectTransform), typeof(Image));
        var grabRect = grab.GetComponent<RectTransform>();
        grabRect.SetParent(transform, false);
        grabRect.anchorMin = grabRect.anchorMax = new Vector2(0.5f, 0.5f);
        grabRect.pivot = new Vector2(0.5f, 0.5f);
        grabRect.sizeDelta = new Vector2(20f, 20f);
        _grabFrame = grab.GetComponent<Image>();
        _grabFrame.color = new Color(0.035f, 0.055f, 0.065f, 0.96f);
        _grabFrame.raycastTarget = false;
        var center = new GameObject("Grip", typeof(RectTransform), typeof(Image));
        var centerRect = center.GetComponent<RectTransform>();
        centerRect.SetParent(grabRect, false);
        centerRect.anchorMin = centerRect.anchorMax = new Vector2(0.5f, 0.5f);
        centerRect.pivot = new Vector2(0.5f, 0.5f);
        centerRect.sizeDelta = new Vector2(12f, 12f);
        _grabCenter = center.GetComponent<Image>();
        _grabCenter.color = color;
        _grabCenter.raycastTarget = false;

        _strand = new Image[3];
        _stripe = new Image[3];
        var striped = (int)conductor % 2 == 1;
        for (var i = 0; i < _strand.Length; i++)
        {
            _strand[i] = Segment("Strand " + i, striped ? new Color(0.95f, 0.96f, 0.93f) : color);
            if (striped)
                _stripe[i] = Segment("Stripe " + i, color);
        }
        _end = Segment("Free end", color);
        UpdateStrand();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_tool)
            _view.ToggleTool();
        else if (!_terminated)
            _view.ClickWire(this);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (_terminated)
            return;
        if (_tool)
            return;
        _view.SelectWire(this);
        transform.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_terminated || _tool)
            return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, eventData.position, eventData.pressEventCamera, out var local))
        {
            _rect.anchoredPosition = local;
            UpdateStrand();
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (_terminated || _tool)
            return;
        _view.FinishWireDrag(this, eventData);
    }

    public void Flip()
    {
        if (_terminated)
            return;
        Flipped = !Flipped;
        UpdateStrand();
    }

    public void SetPlacement(Vector2 position, int rotationSteps, bool flipped, bool terminated, bool cut = false)
    {
        _terminated = terminated;
        _cut = cut;
        RotationSteps = rotationSteps;
        Flipped = flipped;
        _rect.anchoredPosition = position;
        UpdateStrand();
    }

    public void SetSelected(bool selected)
    {
        if (_tool)
            return;
        if (_end) _end.color = selected ? new Color(1f, 0.92f, 0.45f) : _color;
        if (_grabFrame) _grabFrame.color = selected ? new Color(1f, 0.86f, 0.25f, 0.98f) : new Color(0.035f, 0.055f, 0.065f, 0.96f);
        if (_grabCenter) _grabCenter.color = selected ? Color.white : _color;
    }

    public void SetToolSelected(bool selected)
    {
        if (_tool)
            GetComponent<Image>().color = selected ? new Color(0.55f, 1f, 0.73f) : Color.white;
    }

    private Image Segment(string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(_board, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 0.5f);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private void UpdateStrand()
    {
        if (_tool || _strand == null || _strand.Length < 3 || !_strand[0] || !_strand[1] || !_strand[2] || !_end)
            return;

        var hasStripes = _stripe != null && _stripe.Length >= 3;

        var tip = _rect.anchoredPosition;
        var points = new[] { _cableEnd, new Vector2(tip.x, _cableEnd.y), tip };
        if (_cut)
        {
            var cutDirection = (points[2] - points[1]).normalized;
            var cutCenter = Vector2.Lerp(points[1], points[2], 0.72f);
            var gap = cutDirection * 5f;
            _strand[2].gameObject.SetActive(true);
            if (hasStripes && _stripe[2]) _stripe[2].gameObject.SetActive(true);
            Draw(_strand[0], points[0], points[1], 7f);
            Draw(_strand[1], points[1], cutCenter - gap, 7f);
            Draw(_strand[2], cutCenter + gap, points[2], 7f);
            if (hasStripes && _stripe[0]) Draw(_stripe[0], points[0], points[1], 3f);
            if (hasStripes && _stripe[1]) Draw(_stripe[1], points[1], cutCenter - gap, 3f);
            if (hasStripes && _stripe[2]) Draw(_stripe[2], cutCenter + gap, points[2], 3f);
        }
        else
        {
            for (var i = 0; i < 2; i++)
            {
                Draw(_strand[i], points[i], points[i + 1], 7f);
                if (hasStripes && _stripe[i])
                    Draw(_stripe[i], points[i], points[i + 1], 3f);
            }
            _strand[2].gameObject.SetActive(false);
            if (hasStripes && _stripe[2]) _stripe[2].gameObject.SetActive(false);
        }

        // Show the loose trim piece until a correct punch removes it; a reversed cut leaves it behind.
        var rowCenterY = -_board.rect.height * 0.5f;
        var direction = tip.y > rowCenterY ? Vector2.up : Vector2.down;
        var keepExcess = !_terminated || _cut;
        _end.gameObject.SetActive(keepExcess);
        if (keepExcess)
            Draw(_end, tip, tip + direction * 56f, 7f);
    }

    private static void Draw(Image image, Vector2 from, Vector2 to, float thickness)
    {
        var rect = image.rectTransform;
        rect.anchoredPosition = from;
        rect.sizeDelta = new Vector2(Vector2.Distance(from, to), thickness);
        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg);
    }
}
