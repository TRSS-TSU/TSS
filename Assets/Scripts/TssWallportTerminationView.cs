using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public sealed class TssWallportTerminationView : MonoBehaviour
{
    [SerializeField] private bool isPatchPanel;
    [SerializeField] private Sprite wallportSprite;
    [SerializeField] private Sprite patchPanelSprite;
    [SerializeField] private Sprite rearModuleSprite;
    [SerializeField] private Sprite punchToolSprite;
    [SerializeField] private Sprite punchToolCursorSprite;
    [SerializeField] private Sprite punchToolCursorBlueSprite;
    [SerializeField] private Sprite punchToolCursorReverseSprite;
    [SerializeField] private Sprite punchToolCursorYellowSprite;

    private static readonly TssConductorColor[] Order =
    {
        TssConductorColor.WhiteOrange, TssConductorColor.Orange,
        TssConductorColor.WhiteGreen, TssConductorColor.Blue,
        TssConductorColor.WhiteBlue, TssConductorColor.Green,
        TssConductorColor.WhiteBrown, TssConductorColor.Brown
    };

    private static readonly string[] Names =
    {
        "W/O", "Orange", "W/G", "Blue", "W/Bl", "Green", "W/Br", "Brown"
    };

    private static readonly Color[] Colors =
    {
        new(0.95f, 0.65f, 0.29f), new(0.96f, 0.38f, 0.10f),
        new(0.49f, 0.83f, 0.44f), new(0.19f, 0.43f, 0.85f),
        new(0.48f, 0.71f, 0.94f), new(0.13f, 0.60f, 0.28f),
        new(0.78f, 0.62f, 0.48f), new(0.47f, 0.29f, 0.18f)
    };

    private readonly List<TssPortEndpoint> _ports = new();
    private readonly Dictionary<int, TssTerminationTerminalState> _pins = new();
    private readonly TssTerminationDraggable[] _wires = new TssTerminationDraggable[8];
    private readonly RectTransform[] _slots = new RectTransform[8];
    private readonly Image[] _slotImages = new Image[8];
    private readonly Text[] _trackerPins = new Text[8];
    private readonly Text[] _trackerStates = new Text[8];
    private readonly Vector2[] _bankPositions = new Vector2[8];
    private readonly Vector2[] _prefabStagingPositions = new Vector2[8];
    private Button[] _portButtons;
    private bool _hasPrefabStagingPositions;

    private Action _close;
    private TssPortEndpoint _endpoint;
    private ScenarioPermanentCableConnection _link;
    private RectTransform _board;
    private Text _title;
    private Text _connection;
    private Text _progress;
    private Text _status;
    private Text _modulePortLabel;
    private TssTerminationDraggable _selected;
    private TssTerminationDraggable _tool;
    private RectTransform _toolCursor;
    private Image _toolCursorImage;
    private Button _rotateToolButton;
    private Text _toolLabel;
    private bool _toolSelected;
    private bool _cursorWasVisible;
    private int _toolRotationSteps;
    private int _nextOrder;

    private void Awake()
    {
        _cursorWasVisible = Cursor.visible;
        if (!BindPrefabUi())
            enabled = false;
    }

#if UNITY_EDITOR
    // Produces an editable prefab preview without starting a training session.
    public void BakePrefabPreview()
    {
        if (transform.childCount != 0)
            throw new InvalidOperationException("Termination preview already exists.");
        BuildUi();
    }
#endif

    private void OnDisable()
    {
        Cursor.visible = _cursorWasVisible;
    }

    private void Update()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.escapeKey.wasPressedThisFrame)
                _close?.Invoke();
            if (_toolSelected && Keyboard.current.rKey.wasPressedThisFrame)
                RotateTool();
        }
#else
        if (Input.GetKeyDown(KeyCode.Escape))
            _close?.Invoke();
        if (_toolSelected && Input.GetKeyDown(KeyCode.R))
            RotateTool();
#endif

#if ENABLE_INPUT_SYSTEM
        if (_toolSelected && Pointer.current != null)
        {
            var pointerPosition = Pointer.current.position.ReadValue();
            if (pointerPosition.x >= 0f && pointerPosition.y >= 0f && pointerPosition.x <= Screen.width && pointerPosition.y <= Screen.height)
                UpdateToolCursor(pointerPosition);
        }
#else
        if (_toolSelected)
            UpdateToolCursor(Input.mousePosition);
#endif
    }

    private void UpdateToolCursor(Vector2 screenPosition)
    {
        if (_toolCursor
            && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screenPosition, null, out var local))
            _toolCursor.anchoredPosition = local;
    }

    public bool Bind(TssPortEndpoint source, TssPortEndpoint[] availablePorts, Action close)
    {
        if (_portButtons == null || _portButtons.Length == 0)
        {
            if (!BindPrefabUi())
                return false;
        }

        _close = close;
        _ports.Clear();
        if (availablePorts != null)
        {
            foreach (var port in availablePorts)
            {
                if (port && (isPatchPanel && port.EndpointId.StartsWith("PatchPanel:", StringComparison.Ordinal)
                    || !isPatchPanel && TssTrainingSession.Instance.TryGetTerminationLinks(port.EndpointId, out _)))
                    _ports.Add(port);
            }
        }

        if (_ports.Count == 0 && source)
            _ports.Add(source);
        if (isPatchPanel)
            _ports.Sort((a, b) => string.CompareOrdinal(a.EndpointId, b.EndpointId));
        if (_ports.Count > _portButtons.Length)
            _ports.RemoveRange(_portButtons.Length, _ports.Count - _portButtons.Length);

        for (var i = 0; i < _portButtons.Length; i++)
        {
            if (!_portButtons[i])
                continue;
            _portButtons[i].gameObject.SetActive(i < _ports.Count);
            if (i < _ports.Count)
            {
                _portButtons[i].interactable = TssTrainingSession.Instance.TryGetTerminationLinks(_ports[i].EndpointId, out _);
                var label = _portButtons[i].GetComponentInChildren<Text>();
                if (label) label.text = isPatchPanel ? (i + 1).ToString("00") : (i + 1).ToString();
            }
        }

        SelectPort(Mathf.Max(0, _ports.IndexOf(source)));
        return true;
    }

    private void SelectPort(int index)
    {
        if (index < 0 || index >= _ports.Count)
            return;

        _endpoint = _ports[index];
        _link = null;
        _toolSelected = false;
        if (_toolCursor)
            _toolCursor.gameObject.SetActive(false);
        Cursor.visible = _cursorWasVisible;
        if (TssTrainingSession.Instance.TryGetTerminationLinks(_endpoint.EndpointId, out var links) && links.Count > 0)
            _link = links[0];

        _pins.Clear();
        _nextOrder = 0;
        if (_link != null && TssTrainingSession.Instance.TryGetTerminationModuleState(_link.connectionId, _endpoint.EndpointId, out var saved))
        {
            foreach (var pin in saved.terminals)
            {
                if (pin != null && pin.pin >= 1 && pin.pin <= 8)
                {
                    _pins[pin.pin] = pin.Clone();
                    _nextOrder = Mathf.Max(_nextOrder, pin.operationOrder);
                }
            }
        }

        for (var pin = 1; pin <= 8; pin++)
        {
            if (!_pins.ContainsKey(pin))
                _pins[pin] = new TssTerminationTerminalState { pin = pin };
        }

        _selected = null;
        _toolSelected = false;
        ScrambleBankPositions();
        for (var i = 0; i < _wires.Length; i++)
            if (_wires[i])
                _wires[i].SetPlacement(GetStagingPosition(i), WireOrientation(i), false, false);
        if (_title) _title.text = EndpointLabel(_endpoint.EndpointId);
        var otherEndpoint = _link == null ? null : string.Equals(_endpoint.EndpointId, _link.patchPanelEndpointId, StringComparison.Ordinal)
            ? _link.wallportEndpointId : _link.patchPanelEndpointId;
        if (_connection) _connection.text = otherEndpoint == null ? "No permanent run"
            : $"Distant end: {EndpointLabel(otherEndpoint)}";
        if (_modulePortLabel)
            _modulePortLabel.text = _endpoint.DisplayLabel;
        for (var i = 0; i < _portButtons.Length; i++)
        {
            if (!_portButtons[i])
                continue;
            var wired = _portButtons[i].interactable;
            var buttonImage = _portButtons[i].GetComponent<Image>();
            if (buttonImage) buttonImage.color = i == index ? new Color(0.10f, 0.70f, 0.39f, 0.57f)
                : isPatchPanel && wired ? new Color(0.15f, 0.31f, 0.32f, 0.90f)
                : isPatchPanel ? new Color(0.08f, 0.11f, 0.12f, 0.25f)
                : new Color(0.04f, 0.08f, 0.10f, 0.32f);
            if (isPatchPanel)
            {
                var label = _portButtons[i].GetComponentInChildren<Text>();
                if (label) label.color = wired ? Color.white : new Color(0.48f, 0.58f, 0.59f);
            }
        }
        Refresh();
    }

    public void SelectWire(TssTerminationDraggable wire)
    {
        _toolSelected = false;
        _selected = wire;
        Refresh();
    }

    public void ClickWire(TssTerminationDraggable wire)
    {
        if (!_toolSelected)
            SelectWire(wire);
    }

    public void ToggleTool()
    {
        if (!_tool || !_toolCursor)
            return;
        _toolSelected = !_toolSelected;
        _selected = null;
        _toolCursor.gameObject.SetActive(_toolSelected);
        if (_toolSelected)
        {
            Cursor.visible = false;
            _toolCursor.SetAsLastSibling();
        }
        else
            Cursor.visible = _cursorWasVisible;
        Refresh();
    }

    private void RotateTool()
    {
        if (!_toolSelected)
            return;
        _toolRotationSteps = (_toolRotationSteps + 1) % 4;
        if (_toolCursorImage) _toolCursorImage.sprite = ToolCursorSprite(_toolRotationSteps);
    }

    private Sprite ToolCursorSprite(int orientation)
    {
        switch (orientation)
        {
            case 1: return punchToolCursorBlueSprite;
            case 2: return punchToolCursorReverseSprite;
            case 3: return punchToolCursorYellowSprite;
            default: return punchToolCursorSprite;
        }
    }

    public void FinishWireDrag(TssTerminationDraggable wire, PointerEventData eventData)
    {
        var pin = FindSlot(eventData);
        if (pin > 0 && !wire.Terminated && !_pins[pin].isPunched && _link != null)
        {
            for (var i = 1; i <= 8; i++)
            {
                if (i != pin && _pins[i].hasConductor && _pins[i].conductor == wire.Conductor && !_pins[i].isPunched)
                    ClearPin(i);
            }

            var occupant = _pins[pin];
            if (occupant.hasConductor && occupant.conductor != wire.Conductor)
                ClearPin(pin);
            occupant.conductor = wire.Conductor;
            occupant.hasConductor = true;
            occupant.isPunched = false;
            occupant.isCut = false;
            occupant.rotationSteps = wire.RotationSteps;
            occupant.flipped = wire.Flipped;
            occupant.operationOrder = ++_nextOrder;
            Save();
        }
        Refresh();
    }

    private void PunchPin(int pin)
    {
        if (!_toolSelected || _link == null || pin < 1 || pin > 8)
            return;
        if (_toolRotationSteps == 1 || _toolRotationSteps == 3)
            return;

        var state = _pins[pin];
        if (!state.hasConductor || state.isPunched)
        {
            if (_status) _status.text = state.isPunched ? "Pin already punched" : "Slot a conductor first";
            return;
        }

        // The sprite starts blue-left/yellow-right; the bottom row uses the 180-degree flipped view.
        var correctOrientation = _toolRotationSteps == (IsUpperPin(pin) ? 0 : 2);
        state.toolRotationSteps = _toolRotationSteps;
        state.isPunched = true;
        state.isCut = !correctOrientation;
        Save();
        Refresh();
        if (_status) _status.text = correctOrientation ? "Correct: wire seated, excess cut" : "Incorrect: conductor cut";
    }

    private void ClickSlot(int pin)
    {
        if (_toolSelected)
            PunchPin(pin);
    }

    private static string EndpointLabel(string endpointId)
    {
        if (string.IsNullOrEmpty(endpointId))
            return "Unknown port";

        var patchPanel = endpointId.StartsWith("PatchPanel:", StringComparison.Ordinal);
        foreach (var endpoint in FindObjectsByType<TssPortEndpoint>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (endpoint.EndpointId != endpointId)
                continue;

            var label = endpoint.DisplayLabel;
            if (patchPanel)
            {
                var parts = endpointId.Split(':');
                var rack = parts.Length > 1 ? parts[1].Replace("Rack", "Rack ") : "Rack";
                if (label.StartsWith("PP ", StringComparison.Ordinal))
                    label = "Patch Panel " + label.Substring(3);
                return $"{rack} • {label}";
            }

            return $"Wallport • {label}";
        }

        return "Port unavailable";
    }

    private void ClearPin(int pin)
    {
        _pins[pin] = new TssTerminationTerminalState { pin = pin };
    }

    private int FindSlot(PointerEventData eventData)
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] && RectTransformUtility.RectangleContainsScreenPoint(_slots[i], eventData.position, eventData.pressEventCamera))
                return i + 1;
        }
        return 0;
    }

    private void Save()
    {
        if (_link == null || !_endpoint || !TssTrainingSession.Instance)
            return;

        var terminals = new TssTerminationTerminalState[8];
        for (var i = 0; i < 8; i++)
            terminals[i] = _pins[i + 1].Clone();

        var patch = string.Equals(_endpoint.EndpointId, _link.patchPanelEndpointId, StringComparison.Ordinal);
        var moduleId = patch ? _link.endpointATerminationModuleId : _link.endpointBTerminationModuleId;
        if (string.IsNullOrWhiteSpace(moduleId))
            moduleId = _link.connectionId + (patch ? ":A" : ":B");
        var state = new TssTerminationModuleState
        {
            connectionId = _link.connectionId,
            endpointId = _endpoint.EndpointId,
            moduleId = moduleId,
            terminals = terminals
        };
        if (!TssTrainingSession.Instance.SetTerminationModuleState(state, TssT568BValidator.IsElectricallyCorrect(state), out var message))
            if (_status) _status.text = message;
    }

    private void ResetPort()
    {
        for (var i = 1; i <= 8; i++)
            ClearPin(i);
        _nextOrder = 0;
        _selected = null;
        _toolSelected = false;
        if (_toolCursor) _toolCursor.gameObject.SetActive(false);
        Cursor.visible = _cursorWasVisible;
        ScrambleBankPositions();
        for (var i = 0; i < _wires.Length; i++)
            if (_wires[i]) _wires[i].SetPlacement(GetStagingPosition(i), WireOrientation(i), false, false);
        Save();
        Refresh();
    }

    private void ScrambleBankPositions()
    {
        var slots = new int[8];
        for (var i = 0; i < 8; i++)
            slots[i] = i;

        // Fisher-Yates shuffle; guarantee at least one upper/lower row swap.
        for (var i = slots.Length - 1; i > 0; i--)
        {
            var j = UnityEngine.Random.Range(0, i + 1);
            (slots[i], slots[j]) = (slots[j], slots[i]);
        }
        if (slots[0] < 4 && slots[1] < 4 && slots[2] < 4 && slots[3] < 4)
            (slots[0], slots[4]) = (slots[4], slots[0]);

        for (var i = 0; i < 8; i++)
        {
            var slotIndex = slots[i];
            _bankPositions[i] = _hasPrefabStagingPositions
                ? _prefabStagingPositions[slotIndex]
                : new Vector2(370f + (slotIndex % 4) * 70f, slotIndex < 4 ? -105f : -305f);
        }
    }

    private Vector2 GetStagingPosition(int wireIndex)
    {
        return _bankPositions[wireIndex];
    }

    private int WireOrientation(int wireIndex)
    {
        return IsUpperPin(wireIndex + 1) ? 3 : 1;
    }

    private void Refresh()
    {
        var terminated = 0;
        for (var i = 0; i < 8; i++)
        {
            var pin = _pins[i + 1];
            if (pin.isPunched && !pin.isCut)
                terminated++;

            if (_slotImages[i]) _slotImages[i].color = pin.isCut ? new Color(0.90f, 0.18f, 0.16f, 0.65f)
                : pin.isPunched ? new Color(0.10f, 0.85f, 0.42f, 0.55f)
                : pin.hasConductor ? new Color(1f, 0.75f, 0.24f, 0.42f)
                : isPatchPanel ? new Color(0.12f, 0.19f, 0.20f, 0.68f) : new Color(0.6f, 0.9f, 1f, 0.12f);
            if (_trackerPins[i]) _trackerPins[i].text = (i + 1).ToString();
            if (_trackerStates[i]) _trackerStates[i].text = pin.isCut ? "CUT" : pin.isPunched ? "TERMINATED" : pin.hasConductor ? "SLOTTED" : "OPEN";
        }

        for (var i = 0; i < 8; i++)
        {
            var wire = _wires[i];
            if (!wire)
                continue;
            var found = false;
            for (var pin = 1; pin <= 8; pin++)
            {
                var state = _pins[pin];
                if (!state.hasConductor || state.conductor != wire.Conductor)
                    continue;
                var slot = _slots[pin - 1];
                if (slot) wire.SetPlacement(GetPinWirePosition(slot, pin), state.rotationSteps, state.flipped, state.isPunched, state.isCut);
                found = true;
                break;
            }
            if (!found)
            {
                wire.SetPlacement(_bankPositions[i], wire.RotationSteps, wire.Flipped, false);
            }
            wire.SetSelected(wire == _selected);
        }

        if (_tool) _tool.SetToolSelected(_toolSelected);
        if (_toolLabel) _toolLabel.text = _toolSelected ? "TOOL SELECTED" : "PUNCH TOOL";
        if (_rotateToolButton) _rotateToolButton.interactable = _toolSelected;
        if (_progress) _progress.text = $"{terminated}/8 terminated";
        if (_status) _status.text = terminated == 8 ? "All pins terminated"
            : _toolSelected ? "Punch tool selected" : "Port in progress";
    }

    private bool BindPrefabUi()
    {
        // The prefab owns the visible hierarchy. Runtime binding never creates a replacement
        // for a deleted element or writes its RectTransform layout.
        var root = GetComponent<RectTransform>();
        var page = FindDirectChild(root, "Termination Procedure") as RectTransform;
        var selection = page ? FindDirectChild(page, isPatchPanel ? "Patch panel selection" : "Wallport selection") as RectTransform : null;
        _board = page ? FindDirectChild(page, "Conductor placement") as RectTransform : null;
        if (!GetComponent<Canvas>() || !page || !selection || !_board)
        {
            Debug.LogError($"{name}: termination prefab is missing its canvas, procedure page, selection, or conductor board.", this);
            return false;
        }

        var tracker = FindDirectChild(page, "Tracker") as RectTransform;
        _title = FindDirectChild(selection, "Port label")?.GetComponent<Text>();
        _connection = FindDirectChild(selection, "Connection")?.GetComponent<Text>();
        _progress = FindDirectChild(selection, "Progress")?.GetComponent<Text>();
        _modulePortLabel = FindDirectChild(_board, "Module port")?.GetComponent<Text>();
        _toolLabel = FindDirectChild(selection, "Tool label")?.GetComponent<Text>();
        _status = tracker ? FindDirectChild(tracker, "Status")?.GetComponent<Text>() : null;
        _toolCursor = FindDirectChild(root, "Punch tool cursor") as RectTransform;
        _toolCursorImage = _toolCursor ? _toolCursor.GetComponent<Image>() : null;

        var quit = FindDirectChild(page, "Quit")?.GetComponent<Button>();
        if (quit) quit.onClick.AddListener(() => _close?.Invoke());
        var reset = tracker ? FindDirectChild(tracker, "Reset port")?.GetComponent<Button>() : null;
        if (reset) reset.onClick.AddListener(ResetPort);
        _rotateToolButton = FindDirectChild(selection, "ROTATE 90° (R)")?.GetComponent<Button>();
        if (_rotateToolButton) _rotateToolButton.onClick.AddListener(RotateTool);

        _portButtons = new Button[isPatchPanel ? 48 : 4];
        for (var i = 0; i < _portButtons.Length; i++)
        {
            var index = i;
            _portButtons[i] = FindDirectChild(selection, "Port " + (i + 1))?.GetComponent<Button>();
            if (_portButtons[i]) _portButtons[i].onClick.AddListener(() => SelectPort(index));
        }

        for (var pin = 1; pin <= 8; pin++)
        {
            var capturedPin = pin;
            _slots[pin - 1] = FindDirectChild(_board, "Pin " + pin) as RectTransform;
            _slotImages[pin - 1] = _slots[pin - 1] ? _slots[pin - 1].GetComponent<Image>() : null;
            var slotButton = _slots[pin - 1] ? _slots[pin - 1].GetComponent<Button>() : null;
            if (slotButton) slotButton.onClick.AddListener(() => ClickSlot(capturedPin));
            if (tracker)
            {
                _trackerPins[pin - 1] = FindDirectChild(tracker, "Pin " + pin)?.GetComponent<Text>();
                _trackerStates[pin - 1] = FindDirectChild(tracker, "Pin state " + pin)?.GetComponent<Text>();
            }
        }

        var tool = FindDirectChild(selection, "Punch tool");
        _tool = tool ? tool.GetComponent<TssTerminationDraggable>() : null;
        if (_tool) _tool.Bind(this, _board, ((RectTransform)tool).anchoredPosition,
            TssConductorColor.None, true, Color.white, Vector2.zero, false);

        var sheath = FindDirectChild(_board, "Cable sheath") as RectTransform;
        for (var i = 0; i < _wires.Length; i++)
        {
            var wire = FindDirectChild(_board, Names[i]);
            _wires[i] = wire ? wire.GetComponent<TssTerminationDraggable>() : null;
            _prefabStagingPositions[i] = wire ? ((RectTransform)wire).anchoredPosition
                : new Vector2(370f + i % 4 * 70f, i < 4 ? -105f : -305f);
            if (!_wires[i]) continue;
            var lane = i < 2 ? i : i < 6 ? i - 2 : i - 4;
            var cableEnd = sheath
                ? sheath.anchoredPosition + new Vector2(0f, (IsUpperPin(i + 1) ? -10f : -60f) - lane * 10f)
                : new Vector2(586f, (IsUpperPin(i + 1) ? -155f : -205f) - lane * 10f);
            _wires[i].Bind(this, _board, _prefabStagingPositions[i], Order[i], false, Colors[i], cableEnd, false);
        }
        _hasPrefabStagingPositions = true;
        return true;
    }

    private void BuildUi()
    {
        var canvas = GetComponent<Canvas>() ? GetComponent<Canvas>() : gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 500;
        var scaler = GetComponent<CanvasScaler>() ? GetComponent<CanvasScaler>() : gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 800f);
        scaler.matchWidthOrHeight = 0.5f;
        if (!GetComponent<GraphicRaycaster>())
            gameObject.AddComponent<GraphicRaycaster>();

        var root = GetComponent<RectTransform>();
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        var backdrop = Panel(root, "Backdrop", Vector2.zero, Vector2.zero, new Color(0.01f, 0.02f, 0.025f, 0.65f), true);
        backdrop.GetComponent<Image>().raycastTarget = false;
        var page = Panel(root, "Termination Procedure", new Vector2(0f, 0f), new Vector2(1200f, 760f), new Color(0.075f, 0.10f, 0.12f), false, true);
        Label(page, "Header", isPatchPanel ? "PATCH PANEL TERMINATION" : "WALLPORT TERMINATION", new Vector2(24f, -13f), new Vector2(700f, 38f), 26, FontStyle.Bold);
        Button(page, "Quit", new Vector2(1055f, -16f), new Vector2(115f, 34f), () => _close?.Invoke());

        var selection = Panel(page, isPatchPanel ? "Patch panel selection" : "Wallport selection", new Vector2(24f, -64f), new Vector2(1152f, 272f), new Color(0.12f, 0.16f, 0.18f));
        var photo = Panel(selection, "Rear reference", new Vector2(13f, -12f), isPatchPanel ? new Vector2(330f, 248f) : new Vector2(175f, 248f), Color.white);
        var photoImage = photo.GetComponent<Image>();
        photoImage.sprite = isPatchPanel ? patchPanelSprite : wallportSprite;
        photoImage.preserveAspect = true;
        _portButtons = new Button[isPatchPanel ? 48 : 4];
        for (var i = 0; i < _portButtons.Length; i++)
        {
            var captured = i;
            var position = isPatchPanel
                ? new Vector2(360f + (23 - i % 24) * 31.5f, i < 24 ? -210f : -244f)
                : new Vector2(49f + i % 2 * 52f, i < 2 ? -87f : -170f);
            _portButtons[i] = Button(selection, "Port " + (i + 1), position, isPatchPanel ? new Vector2(27f, 30f) : new Vector2(36f, 37f), () => SelectPort(captured));
            if (isPatchPanel)
                _portButtons[i].GetComponentInChildren<Text>().fontSize = 12;
        }
        var infoX = isPatchPanel ? 360f : 250f;
        var infoWidth = isPatchPanel ? 550f : 660f;
        Label(selection, "Selected", "SELECTED PORT", new Vector2(infoX, isPatchPanel ? -14f : -22f), new Vector2(infoWidth, 28f), 14, FontStyle.Bold, new Color(0.55f, 0.81f, 0.71f));
        _title = Label(selection, "Port label", isPatchPanel ? "Rack 01 • Patch Panel 01" : "Wallport • Reception 01", new Vector2(infoX, isPatchPanel ? -43f : -54f), new Vector2(infoWidth, 48f), isPatchPanel ? 24 : 27, FontStyle.Bold);
        _connection = Label(selection, "Connection", "Distant end: Reception wallport", new Vector2(infoX, isPatchPanel ? -83f : -113f), new Vector2(infoWidth, isPatchPanel ? 39f : 64f), 17);
        _progress = Label(selection, "Progress", "0/8 terminated", new Vector2(infoX, isPatchPanel ? -126f : -201f), new Vector2(infoWidth, 34f), 19, FontStyle.Bold);

        _board = Panel(page, "Conductor placement", new Vector2(24f, -354f), new Vector2(790f, 378f), new Color(0.12f, 0.16f, 0.18f));
        Label(_board, "Board title", isPatchPanel ? "PATCH PANEL PUNCH-DOWN" : "WALLPORT PUNCH-DOWN", new Vector2(19f, -12f), new Vector2(400f, 28f), 18, FontStyle.Bold);
        Panel(selection, "Tool dock", new Vector2(932f, 0f), new Vector2(208f, 194f), new Color(0.28f, 0.37f, 0.39f));
        _tool = Draggable(selection, "Punch tool", new Vector2(1036f, -28f), new Vector2(56f, 140f), Color.white, string.Empty, TssConductorColor.None, true);
        var toolRect = _tool.GetComponent<RectTransform>();
        toolRect.pivot = new Vector2(0.5f, 0.5f);
        toolRect.localRotation = Quaternion.Euler(0f, 0f, 90f);
        if (punchToolSprite)
        {
            _tool.GetComponent<Image>().sprite = punchToolSprite;
            _tool.GetComponent<Image>().preserveAspect = true;
        }
        _toolLabel = Label(selection, "Tool label", "PUNCH TOOL", new Vector2(946f, -60f), new Vector2(180f, 20f), 12, FontStyle.Bold);
        _toolLabel.alignment = TextAnchor.MiddleCenter;
        _rotateToolButton = Button(selection, "ROTATE 90° (R)", new Vector2(979f, -80f), new Vector2(114f, 114f), RotateTool);
        _rotateToolButton.GetComponentInChildren<Text>().fontSize = 12;
        var pins = isPatchPanel ? new[] { 8, 7, 2, 1, 6, 3, 4, 5 } : new[] { 8, 7, 2, 1, 4, 5, 3, 6 };
        var module = Panel(_board, "Rear module", new Vector2(8f, -65f), new Vector2(350f, 273f), isPatchPanel ? new Color(0.91f, 0.93f, 0.92f) : Color.white);
        if (isPatchPanel)
        {
            Panel(_board, "Upper IDC rail", new Vector2(32f, -87f), new Vector2(294f, 71f), new Color(0.70f, 0.76f, 0.76f));
            Panel(_board, "Lower IDC rail", new Vector2(32f, -245f), new Vector2(294f, 71f), new Color(0.70f, 0.76f, 0.76f));
            _modulePortLabel = Label(_board, "Module port", "PP 01", new Vector2(38f, -175f), new Vector2(280f, 31f), 20, FontStyle.Bold, new Color(0.10f, 0.17f, 0.19f));
            _modulePortLabel.alignment = TextAnchor.MiddleCenter;
            var wiringKey = Label(_board, "Wiring key", "T568B", new Vector2(117f, -211f), new Vector2(120f, 21f), 13, FontStyle.Bold, new Color(0.18f, 0.28f, 0.29f));
            wiringKey.alignment = TextAnchor.MiddleCenter;
        }
        else
            module.GetComponent<Image>().sprite = rearModuleSprite;
        module.GetComponent<Image>().raycastTarget = false;
        var notchX = isPatchPanel ? new[] { 55f, 105f, 205f, 255f } : new[] { 94f, 129f, 208f, 241f };
        for (var i = 0; i < 8; i++)
        {
            var pin = pins[i];
            var x = notchX[i % 4];
            var y = isPatchPanel ? i < 4 ? -95f : -250f : i < 4 ? -106f : -245f;
            _slots[pin - 1] = Panel(_board, "Pin " + pin, new Vector2(x, y), new Vector2(29f, 46f), new Color(0.6f, 0.9f, 1f, 0.12f));
            _slotImages[pin - 1] = _slots[pin - 1].GetComponent<Image>();
            var slotButton = _slots[pin - 1].GetComponent<Button>() ? _slots[pin - 1].GetComponent<Button>() : _slots[pin - 1].gameObject.AddComponent<Button>();
            slotButton.targetGraphic = _slotImages[pin - 1];
            _slotImages[pin - 1].raycastTarget = true;
            slotButton.onClick.RemoveAllListeners();
            slotButton.onClick.AddListener(() => ClickSlot(pin));
            var labelY = i >= 4 ? -26f : -2f;
            var pinLabel = Label(_slots[pin - 1], "Pin label", pin.ToString(), new Vector2(0f, labelY), new Vector2(29f, 20f), 15, FontStyle.Bold, new Color(0.95f, 1f, 0.77f));
            pinLabel.alignment = TextAnchor.MiddleCenter;
        }
        Panel(_board, "Cable sheath", new Vector2(586f, -145f), new Vector2(185f, 112f), new Color(0.42f, 0.20f, 0.55f));
        Label(_board, "Cable label", "CABLE", new Vector2(625f, -180f), new Vector2(120f, 36f), 18, FontStyle.Bold, new Color(0.73f, 0.87f, 0.90f));
        ScrambleBankPositions();
        for (var i = 0; i < 8; i++)
        {
            // The visible grab marker and its hit target stay centered on the shuffled wire tip.
            _wires[i] = Draggable(_board, Names[i], _bankPositions[i], new Vector2(64f, 42f), Colors[i], string.Empty, Order[i], false);
            _wires[i].SetPlacement(GetStagingPosition(i), WireOrientation(i), false, false);
        }

        var tracker = Panel(page, "Tracker", new Vector2(830f, -354f), new Vector2(346f, 378f), new Color(0.12f, 0.16f, 0.18f));
        Label(tracker, "Tracker title", "PIN TRACKER  ·  T568B", new Vector2(19f, -12f), new Vector2(320f, 28f), 18, FontStyle.Bold);
        for (var i = 0; i < 8; i++)
        {
            var y = -55f - i * 30f;
            _trackerPins[i] = Label(tracker, "Pin " + (i + 1), (i + 1).ToString(), new Vector2(20f, y), new Vector2(24f, 28f), 15, FontStyle.Bold);
            _trackerStates[i] = Label(tracker, "Pin state " + (i + 1), "OPEN", new Vector2(53f, y), new Vector2(270f, 28f), 15);
        }
        Button(tracker, "Reset port", new Vector2(19f, -326f), new Vector2(138f, 34f), ResetPort);
        _status = Label(tracker, "Status", "Port in progress", new Vector2(20f, -293f), new Vector2(307f, 31f), 13);

        var cursor = root.Find("Punch tool cursor") ? root.Find("Punch tool cursor").gameObject : new GameObject("Punch tool cursor", typeof(RectTransform), typeof(Image));
        _toolCursor = cursor.GetComponent<RectTransform>();
        _toolCursor.SetParent(root, false);
        _toolCursor.anchorMin = _toolCursor.anchorMax = new Vector2(0.5f, 0.5f);
        _toolCursor.pivot = new Vector2(0.5f, 0f);
        _toolCursor.sizeDelta = new Vector2(62f, 112f);
        _toolCursorImage = cursor.GetComponent<Image>();
        _toolCursorImage.sprite = ToolCursorSprite(_toolRotationSteps);
        _toolCursorImage.preserveAspect = true;
        _toolCursorImage.raycastTarget = false;
        cursor.SetActive(false);
    }

    private TssTerminationDraggable Draggable(RectTransform parent, string name, Vector2 pos, Vector2 size, Color color, string label, TssConductorColor conductor, bool tool)
    {
        var rect = Panel(parent, name, pos, size, tool ? color : new Color(0f, 0f, 0f, 0f));
        if (!tool)
            rect.pivot = new Vector2(0.5f, 0.5f);
        var drag = rect.GetComponent<TssTerminationDraggable>() ? rect.GetComponent<TssTerminationDraggable>() : rect.gameObject.AddComponent<TssTerminationDraggable>();
        rect.GetComponent<Image>().raycastTarget = true;
        var wireIndex = (int)conductor - 1;
        var lane = wireIndex < 2 ? wireIndex : wireIndex < 6 ? wireIndex - 2 : wireIndex - 4;
        var cableY = IsUpperPin(wireIndex + 1) ? -155f - lane * 10f : -205f - lane * 10f;
        drag.Bind(this, _board, pos, conductor, tool, color, new Vector2(586f, cableY));
        if (tool && !punchToolSprite)
        {
            var text = Label(rect, "Label", label, new Vector2(3f, -2f), size - new Vector2(6f, 4f), 14, FontStyle.Bold, new Color(0.06f, 0.08f, 0.09f));
            text.raycastTarget = false;
        }
        return drag;
    }

    private void RememberSelectedOrientation()
    {
        for (var pin = 1; pin <= 8; pin++)
        {
            var state = _pins[pin];
            if (!state.hasConductor || state.conductor != _selected.Conductor || state.isPunched)
                continue;
            if (!_selected.CanEnterBank(IsUpperPin(pin)))
                ClearPin(pin);
            else
            {
                state.rotationSteps = _selected.RotationSteps;
                state.flipped = _selected.Flipped;
            }
            Save();
            break;
        }
    }

    private bool IsUpperPin(int pin)
    {
        return pin <= 2 || pin >= 7;
    }

    private static Vector2 GetPinWirePosition(RectTransform slot, int pin)
    {
        // Upper row numbers sit above the drop point; lower row numbers sit below it.
        return slot.anchoredPosition + new Vector2(14f, pin <= 2 || pin >= 7 ? -36f : -10f);
    }

    private static RectTransform Panel(RectTransform parent, string name, Vector2 pos, Vector2 size, Color color, bool stretch = false, bool center = false)
    {
        var existing = FindDirectChild(parent, name) as RectTransform;
        if (existing && existing.parent == parent)
        {
            existing.GetComponent<Image>().raycastTarget = false;
            return existing;
        }
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = stretch ? Vector2.zero : center ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 1f);
        rect.anchorMax = stretch ? Vector2.one : center ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 1f);
        rect.pivot = center ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 1f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = stretch ? Vector2.zero : size;
        go.GetComponent<Image>().color = color;
        go.GetComponent<Image>().raycastTarget = false;
        return rect;
    }

    private static Text Label(RectTransform parent, string name, string value, Vector2 pos, Vector2 size, int fontSize, FontStyle style = FontStyle.Normal, Color? color = null)
    {
        var existing = FindDirectChild(parent, name);
        if (existing && existing.parent == parent)
        {
            existing.GetComponent<Text>().raycastTarget = false;
            return existing.GetComponent<Text>();
        }
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        var text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = TextAnchor.MiddleLeft;
        text.color = color ?? Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.raycastTarget = false;
        return text;
    }

    private static Button Button(RectTransform parent, string title, Vector2 pos, Vector2 size, Action click)
    {
        var existing = FindDirectChild(parent, title);
        if (existing && existing.parent == parent)
        {
            var bound = existing.GetComponent<Button>();
            existing.GetComponent<Image>().raycastTarget = true;
            bound.onClick.RemoveAllListeners();
            bound.onClick.AddListener(() => click());
            return bound;
        }
        var rect = Panel(parent, title, pos, size, new Color(0.28f, 0.36f, 0.39f));
        var button = rect.gameObject.AddComponent<Button>();
        rect.GetComponent<Image>().raycastTarget = true;
        button.targetGraphic = rect.GetComponent<Image>();
        button.onClick.AddListener(() => click());
        var text = Label(rect, "Text", title, Vector2.zero, size, 16, FontStyle.Bold);
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        return button;
    }

    private static Transform FindDirectChild(Transform parent, string name)
    {
        if (!parent)
            return null;
        for (var i = 0; i < parent.childCount; i++)
        {
            var child = parent.GetChild(i);
            if (child.name == name)
                return child;
        }
        return null;
    }
}
