using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using StarterAssets;
using Unity.Cinemachine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Scene-specific orientation interactions. All text and viewpoints remain editable in the scene.
public sealed class TssMenuRoom : MonoBehaviour
{
    [System.Serializable]
    public sealed class Station
    {
        public string title;
        [TextArea(3, 8)] public string[] pages;
        public Collider target;
        public Transform[] views;
        public Transform hoverModel;
        public bool simpleInformation;
        public bool headOnLeftInspection;
        public bool showNamingPreview;
        public EquipmentCategory equipmentCategory;
        public bool opensScenarioMenu;
        public bool showPackageTabs;
        public int sampleBinderTab;
        public Color accent = new Color(.35f, .85f, 1f);
        public string[] pageTitles;
    }

    public Station[] stations;
    public Camera roomCamera;
    public ThirdPersonController player;
    public StarterAssetsInputs playerInput;
    public CinemachineBrain brain;
    public CanvasGroup information;
    public RectTransform informationPanel;
    public Text titleText;
    public Text bodyText;
    public Text pageText;
    public Text promptText;
    public GameObject scenarioCanvas;
    public GameObject returnButton;
    public float reach = 5.5f;
    public Image accentBar;
    public Button previousButton;
    public Button nextButton;
    public Text sectionText;
    public Button[] packageButtons;
    public int[] packageStations;
    public GameObject sampleBinderCanvas;
    public Button openSampleBinderButton;
    public float modelDragThreshold = 6f;
    public float modelRotationSpeed = .3f;
    public float inspectionZoomSensitivity = .35f;

    int active = -1, page;
    float panelAmount;
    Vector3 previousPosition;
    Quaternion previousRotation;
    float previousFieldOfView;
    Collider hovered;
    TssMenuExhibitFloat focusedExhibit;
    LineRenderer hoverOutline;
    int outlinedStation = -1;
    Material outlineMaterial;
    bool previousBrainEnabled, previousPlayerEnabled;
    int pressedModel = -1;
    Vector2 modelPressPosition, previousPointerPosition;
    bool modelDragging;
    bool pointerWasHeld, pointerPressed, pointerReleased;
    bool checkedInitialScenarioMenu;
    Vector3[] modelAnchors;
    Transform[] exhibitPivots;
    TssMenuExhibitFloat[] exhibitSpins;
    float inspectionZoom = 1f;
    Vector2 fullPanelSize, fullTitlePosition, fullBodyPosition, fullBodySize, fullBackPosition, fullAccentPosition;
    RectTransform panelBackButton;
    bool IsLaunch => active >= 0 && stations[active].opensScenarioMenu;
    public bool IsInspecting => active >= 0;
    public bool IsManipulatingExhibit => pressedModel >= 0;

    void Start()
    {
        modelAnchors = new Vector3[stations?.Length ?? 0];
        exhibitPivots = new Transform[modelAnchors.Length];
        exhibitSpins = new TssMenuExhibitFloat[modelAnchors.Length];
        for (int i = 0; i < modelAnchors.Length; i++)
        {
            var model = stations[i].hoverModel;
            if (!model) continue;
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) continue;
            var bounds = renderers[0].bounds;
            for (int j = 1; j < renderers.Length; j++) bounds.Encapsulate(renderers[j].bounds);
            var pivot = new GameObject(model.name + " Spin Pivot").transform;
            pivot.SetParent(model.parent, true);
            pivot.SetPositionAndRotation(bounds.center, model.rotation);
            model.SetParent(pivot, true);
            exhibitPivots[i] = pivot;
            modelAnchors[i] = pivot.position;
            var spin = exhibitSpins[i] = pivot.gameObject.AddComponent<TssMenuExhibitFloat>();
            spin.height = 0f;
        }
        if (informationPanel)
        {
            fullPanelSize = informationPanel.sizeDelta;
            fullTitlePosition = titleText.rectTransform.anchoredPosition;
            fullBodyPosition = bodyText.rectTransform.anchoredPosition;
            fullBodySize = bodyText.rectTransform.sizeDelta;
            panelBackButton = (informationPanel.Find("Back to room") ?? informationPanel.Find("Back to Room")) as RectTransform;
            if (panelBackButton) fullBackPosition = panelBackButton.anchoredPosition;
            if (accentBar) fullAccentPosition = accentBar.rectTransform.anchoredPosition;
        }
        if (scenarioCanvas) scenarioCanvas.SetActive(false);
        if (sampleBinderCanvas) sampleBinderCanvas.SetActive(false);
        if (returnButton) returnButton.SetActive(false);
        if (openSampleBinderButton)
        {
            openSampleBinderButton.gameObject.SetActive(false);
            openSampleBinderButton.onClick.RemoveListener(OpenSampleBinder);
            openSampleBinderButton.onClick.AddListener(OpenSampleBinder);
        }
        if (information) { information.alpha = 0; information.blocksRaycasts = false; information.interactable = false; }
        if (!playerInput && player) playerInput = player.GetComponent<StarterAssetsInputs>();
        if (playerInput) { playerInput.cursorLocked = false; playerInput.cursorInputForLook = false; playerInput.LookInput(Vector2.zero); }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var outline = new GameObject("Hovered Station Outline");
        hoverOutline = outline.AddComponent<LineRenderer>();
        hoverOutline.positionCount = 5;
        hoverOutline.widthMultiplier = .025f;
        hoverOutline.loop = false;
        hoverOutline.useWorldSpace = true;
        outlineMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
        hoverOutline.sharedMaterial = outlineMaterial;
        hoverOutline.startColor = hoverOutline.endColor = new Color(.35f, .85f, 1f);
        hoverOutline.enabled = false;
    }

    void Update()
    {
        if (!roomCamera) return;
        ShowSavedScenarioOnEntry();
        bool pointerHeld = HeldInteract();
        pointerPressed = pointerHeld && !pointerWasHeld;
        pointerReleased = !pointerHeld && pointerWasHeld;
        pointerWasHeld = pointerHeld;
        if (returnButton) returnButton.SetActive(active >= 0);
        if (active < 0)
        {
            bool overUi = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            bool objectInspection = TssObjectInteractable.ActiveInteractable;
            bool looking = !objectInspection && !overUi && !IsManipulatingExhibit && LookingAround();
#if UNITY_WEBGL && !UNITY_EDITOR
            looking = WebGLMouseLook.Filter(looking, !IsManipulatingExhibit);
#endif
            if (playerInput)
            {
                playerInput.cursorInputForLook = looking;
                if (!looking) playerInput.LookInput(Vector2.zero);
            }
#if !UNITY_WEBGL || UNITY_EDITOR
            Cursor.lockState = looking ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !looking;
#endif
            hovered = RaycastPointer(looking || overUi);
            int selected = FindStation(hovered);
            UpdateOutline(IsManipulatingExhibit ? pressedModel : selected);
            var exhibit = selected >= 0 ? exhibitSpins[selected] : null;
            if (exhibit != focusedExhibit)
            {
                if (focusedExhibit) focusedExhibit.SetFocus(false);
                focusedExhibit = exhibit;
                if (focusedExhibit) focusedExhibit.SetFocus(true);
            }
            if (promptText) promptText.text = IsManipulatingExhibit ? "DRAG  TURN MODEL     SHIFT + DRAG  ROLL     RELEASE  STOP"
                : selected >= 0 ? "LEFT CLICK  INSPECT  " + stations[selected].title.ToUpperInvariant()
                : "WASD  MOVE     HOLD RIGHT CLICK  LOOK     LEFT CLICK  INSPECT";
            if (active < 0)
            {
                if (selected >= 0 && PressedInteract()) Open(selected);
            }
            else if (selected == active && stations[selected].hoverModel)
                HandleModelPointer(selected, looking || overUi);
        }
        else
        {
            if (PressedExit())
            {
                if (sampleBinderCanvas && sampleBinderCanvas.activeSelf) sampleBinderCanvas.SetActive(false);
                else Close();
            }
            if (!IsManipulatingExhibit && active >= 0 && active < stations.Length && stations[active].views != null && stations[active].views.Length > 0)
            {
                var views = stations[active].views;
                var view = views[Mathf.Min(page, views.Length - 1)];
                if (view)
                {
                    var station = stations[active];
                    bool equipment = station.simpleInformation || station.hoverModel;
                    bool binderDisplay = IsBinderDisplay(station);
                    if (equipment && !(EventSystem.current && EventSystem.current.IsPointerOverGameObject())
                        && !(sampleBinderCanvas && sampleBinderCanvas.activeSelf))
                        inspectionZoom = Mathf.Clamp(inspectionZoom * Mathf.Exp(-ScrollSteps() * inspectionZoomSensitivity), .08f, 3f);
                    float fieldOfView = previousFieldOfView;
                    var position = equipment ? InspectionCameraPosition(station, view, out fieldOfView)
                        : binderDisplay ? BinderInspectionCameraPosition(station, view) : view.position;
                    float blend = Time.unscaledDeltaTime * (equipment ? 20f : 10f);
                    roomCamera.transform.position = Vector3.Lerp(roomCamera.transform.position, position, blend);
                    roomCamera.fieldOfView = Mathf.Lerp(roomCamera.fieldOfView, fieldOfView, blend);
                    var rotation = equipment || binderDisplay ? InspectionCameraRotation(station, view) : view.rotation;
                    roomCamera.transform.rotation = Quaternion.Slerp(roomCamera.transform.rotation, rotation, blend);
                }
            }
            if (active >= 0)
            {
                bool overUi = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
                HandleModelPointer(FindStation(RaycastPointer(overUi)), overUi);
            }
        }
        panelAmount = Mathf.MoveTowards(panelAmount, active >= 0 && !IsLaunch ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        if (information)
        {
            information.alpha = panelAmount;
            information.blocksRaycasts = active >= 0 && !IsLaunch;
            information.interactable = information.blocksRaycasts;
        }
        if (informationPanel) informationPanel.anchoredPosition = new Vector2(Mathf.Lerp(informationPanel.rect.width + 40f, -28f, Mathf.SmoothStep(0f, 1f, panelAmount)), 0f);
    }

    private void ShowSavedScenarioOnEntry()
    {
        if (checkedInitialScenarioMenu || !scenarioCanvas) return;
        var workflow = TssCorrectionSession.GetState();
        if (workflow.busy) return;
        checkedInitialScenarioMenu = true;
        if (!workflow.hasCheckpoint && !workflow.blocked && !workflow.Done) return;
        if (active >= 0 || stations == null) return;
        var launch = System.Array.FindIndex(stations, station => station != null && station.opensScenarioMenu);
        if (launch >= 0) Open(launch);
    }

    void LateUpdate()
    {
        // Keep each exhibit's center fixed, including after releasing the mouse.
        for (int i = 0; exhibitPivots != null && i < exhibitPivots.Length; i++)
            if (exhibitPivots[i]) exhibitPivots[i].position = modelAnchors[i];
    }

    Vector3 InspectionCameraPosition(Station station, Transform view, out float fieldOfView)
    {
        fieldOfView = previousFieldOfView;
        if (!station.target) return view.position;
        var focus = InspectionFocus(station);
        var offset = view.position - focus;
        float originalDistance = offset.magnitude;
        if (originalDistance < .001f) return view.position;
        var extents = station.target.bounds.extents;
        float radius = station.hoverModel ? Mathf.Max(extents.x, Mathf.Max(extents.y, extents.z)) : extents.magnitude;
        float minimum = Mathf.Min(originalDistance, Mathf.Max(.35f, radius + roomCamera.nearClipPlane + .15f));
        float desiredDistance = originalDistance * inspectionZoom;
        float distance = Mathf.Clamp(desiredDistance, minimum, originalDistance * 3f);
        var direction = offset / originalDistance;
        // Stop before walls, pedestals or other exhibits; ignore this equipment and the player rig.
        foreach (var hit in Physics.SphereCastAll(focus, .12f, direction, distance, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(station.target.transform.parent)
                || hit.transform.IsChildOf(roomCamera.transform.root)) continue;
            distance = Mathf.Min(distance, Mathf.Max(.1f, hit.distance - .05f));
        }
        // Continue magnifying through the lens once the camera reaches its safe distance.
        float originalLens = Mathf.Tan(previousFieldOfView * Mathf.Deg2Rad * .5f);
        fieldOfView = Mathf.Clamp(2f * Mathf.Atan(originalLens * desiredDistance / distance) * Mathf.Rad2Deg, 10f, 100f);
        inspectionZoom = distance / originalDistance * Mathf.Tan(fieldOfView * Mathf.Deg2Rad * .5f) / originalLens;
        return focus + direction * distance;
    }

    Quaternion InspectionCameraRotation(Station station, Transform view)
    {
        if (!station.target) return view.rotation;
        if (IsBinderDisplay(station))
            return Quaternion.LookRotation(station.target.transform.forward, Vector3.up);
        var focus = InspectionFocus(station);
        var direction = Quaternion.Inverse(view.rotation) * (focus - view.position);
        // Keep the model at its authored screen position beside the information panel.
        float lensRatio = Mathf.Tan(roomCamera.fieldOfView * Mathf.Deg2Rad * .5f)
            / Mathf.Tan(previousFieldOfView * Mathf.Deg2Rad * .5f);
        var zoomRay = new Vector3(direction.x * lensRatio, direction.y * lensRatio, direction.z);
        return view.rotation * Quaternion.FromToRotation(zoomRay, direction);
    }

    Vector3 BinderInspectionCameraPosition(Station station, Transform view)
    {
        var focus = station.target.bounds.center;
        var rotation = InspectionCameraRotation(station, view);
        float distance = Vector3.Distance(view.position, focus);
        float halfWidth = distance * Mathf.Tan(roomCamera.fieldOfView * Mathf.Deg2Rad * .5f) * roomCamera.aspect;
        return focus - rotation * Vector3.forward * distance + rotation * Vector3.right * (halfWidth * .54f);
    }

    static bool IsBinderDisplay(Station station)
    {
        return station != null && station.headOnLeftInspection;
    }

    Vector3 InspectionFocus(Station station)
    {
        return station.hoverModel && active >= 0 && active < exhibitPivots.Length && exhibitPivots[active]
            ? exhibitPivots[active].position
            : station.hoverModel ? station.hoverModel.position : station.target.bounds.center;
    }

    int FindStation(Collider hit)
    {
        if (!hit || stations == null) return -1;
        for (int i = 0; i < stations.Length; i++)
            if (stations[i].target && (hit == stations[i].target || hit.transform.IsChildOf(stations[i].target.transform)
                || stations[i].hoverModel && hit.transform.IsChildOf(stations[i].hoverModel))) return i;
        return -1;
    }

    Collider RaycastPointer(bool blocked)
    {
        if (blocked) return null;
        var hits = Physics.RaycastAll(roomCamera.ScreenPointToRay(MousePosition()), reach, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            if (player && (hit.transform == player.transform || hit.transform.IsChildOf(player.transform))) continue;
            return hit.collider;
        }
        return null;
    }

    void HandleModelPointer(int selected, bool blocked)
    {
        Vector2 pointer = MousePosition();
        if (pressedModel < 0 && !blocked && pointerPressed && selected >= 0
            && stations[selected].hoverModel && (active < 0 || selected == active))
        {
            pressedModel = selected;
            modelPressPosition = previousPointerPosition = pointer;
            modelDragging = false;
        }
        if (pressedModel < 0) return;
        if (PressedExit()) { CancelModelPointer(); return; }
        if ((pointer - modelPressPosition).sqrMagnitude >= modelDragThreshold * modelDragThreshold)
            modelDragging = true;
        if (modelDragging && HeldInteract())
        {
            var delta = pointer - previousPointerPosition;
            var model = exhibitPivots[pressedModel];
            if (model)
            {
                if (RollingModel())
                    model.Rotate(roomCamera.transform.forward, -delta.x * modelRotationSpeed, Space.World);
                else
                {
                    model.Rotate(roomCamera.transform.up, -delta.x * modelRotationSpeed, Space.World);
                    model.Rotate(roomCamera.transform.right, delta.y * modelRotationSpeed, Space.World);
                }
            }
        }
        previousPointerPosition = pointer;
        if (pointerReleased)
        {
            int clicked = pressedModel;
            bool open = !modelDragging && !blocked && selected == clicked && active < 0;
            CancelModelPointer();
            if (open) Open(clicked);
        }
        else if (!HeldInteract()) CancelModelPointer();
    }

    void CancelModelPointer() { pressedModel = -1; modelDragging = false; }
    void OnApplicationFocus(bool focused) { if (!focused) CancelModelPointer(); }
    void OnDisable() { CancelModelPointer(); WebGLMouseLook.Release(); }

    void Open(int index)
    {
        if (stations == null || index < 0 || index >= stations.Length) return;
        WebGLMouseLook.Release();
        CancelModelPointer();
        if (active < 0)
        {
            previousPosition = roomCamera.transform.position;
            previousRotation = roomCamera.transform.rotation;
            previousFieldOfView = roomCamera.fieldOfView;
            previousBrainEnabled = brain && brain.enabled;
            previousPlayerEnabled = player && player.enabled;
        }
        active = index;
        SetExhibitSpinning(false);
        inspectionZoom = 1f;
        roomCamera.fieldOfView = previousFieldOfView;
        UpdateOutline(-1);
        page = 0;
        if (focusedExhibit) focusedExhibit.SetFocus(false);
        focusedExhibit = null;
        if (brain) brain.enabled = false;
        if (player) player.enabled = false;
        if (playerInput) { playerInput.cursorInputForLook = false; playerInput.LookInput(Vector2.zero); }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (promptText) promptText.text = stations[index].hoverModel ? "DRAG  TURN     SHIFT + DRAG  ROLL     SCROLL  ZOOM     ESC  RETURN"
            : stations[index].simpleInformation ? "SCROLL  ZOOM     ESC  RETURN TO ROOM" : "ESC  RETURN TO ROOM";
        if (scenarioCanvas) scenarioCanvas.SetActive(IsLaunch);
        if (!IsLaunch) ShowPage();
    }

    public void Close()
    {
        CancelModelPointer();
        if (active < 0) return;
        if (sampleBinderCanvas) sampleBinderCanvas.SetActive(false);
        if (openSampleBinderButton) openSampleBinderButton.gameObject.SetActive(false);
        active = -1;
        SetExhibitSpinning(true);
        inspectionZoom = 1f;
        if (scenarioCanvas) scenarioCanvas.SetActive(false);
        roomCamera.transform.SetPositionAndRotation(previousPosition, previousRotation);
        roomCamera.fieldOfView = previousFieldOfView;
        if (brain) brain.enabled = previousBrainEnabled;
        if (player) player.enabled = previousPlayerEnabled;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Next() { if (active < 0 || IsLaunch) return; page = Mathf.Min(page + 1, Mathf.Max(0, (stations[active].pages?.Length ?? 0) - 1)); ShowPage(); }
    public void Previous() { if (active < 0 || IsLaunch) return; page = Mathf.Max(0, page - 1); ShowPage(); }
    public void OpenPackage(int package) { if (packageStations != null && package >= 0 && package < packageStations.Length) Open(packageStations[package]); }

    public void OpenSampleBinder()
    {
        if (active >= 0 && stations[active].showPackageTabs && sampleBinderCanvas)
        {
            sampleBinderCanvas.SetActive(true);
            var binder = sampleBinderCanvas.GetComponent<TssMenuRoomSampleBinder>();
            if (binder) binder.ShowTab(stations[active].sampleBinderTab);
        }
    }

    void ShowPage()
    {
        var station = stations[active];
        SetInformationLayout(station.simpleInformation, station.showNamingPreview);
        if (titleText) titleText.text = station.title.ToUpperInvariant();
        if (bodyText)
        {
            bodyText.text = station.pages != null && station.pages.Length > 0 ? station.pages[page] : "Content forthcoming.";
            if (station.showNamingPreview)
                bodyText.text += "\n\nNAMING PREVIEW\n" + GetNamingGuidance(station.equipmentCategory);
        }
        if (pageText) pageText.text = (page + 1) + " / " + Mathf.Max(1, station.pages?.Length ?? 0);
        if (sectionText) sectionText.text = station.pageTitles != null && page < station.pageTitles.Length ? station.pageTitles[page] : "FIELD NOTES";
        if (accentBar) accentBar.color = station.accent;
        if (previousButton) previousButton.interactable = page > 0;
        if (nextButton) nextButton.interactable = page + 1 < (station.pages?.Length ?? 0);
        if (previousButton) previousButton.gameObject.SetActive(!station.simpleInformation);
        if (nextButton) nextButton.gameObject.SetActive(!station.simpleInformation);
        if (pageText) pageText.gameObject.SetActive(!station.simpleInformation);
        if (sectionText) sectionText.gameObject.SetActive(!station.simpleInformation);
        bool showPackageTabs = !station.simpleInformation && active >= 0 && active < stations.Length
            && !stations[active].opensScenarioMenu;
        if (openSampleBinderButton)
            openSampleBinderButton.gameObject.SetActive(active >= 0 && active < stations.Length
                && stations[active].showPackageTabs);
        for (int i = 0; packageButtons != null && i < packageButtons.Length; i++)
        {
            if (!packageButtons[i]) continue;
            packageButtons[i].gameObject.SetActive(showPackageTabs);
            if (showPackageTabs)
                packageButtons[i].GetComponent<Image>().color = packageStations != null && i < packageStations.Length && packageStations[i] == active ? station.accent * .65f : new Color(.10f, .17f, .23f);
        }
    }

    static string GetNamingGuidance(EquipmentCategory category)
    {
        return category switch
        {
            EquipmentCategory.Router => "Local code: CN-# (Core Node / router), e.g. CN-1",
            EquipmentCategory.Switch => "Local code: AN-# (Access Node / switch), e.g. AN-1",
            EquipmentCategory.Printer => "Location + number, e.g. Reception2",
            EquipmentCategory.DesktopPc => "Location + number, e.g. IT1 or Reception1",
            EquipmentCategory.Server => "IT# - e.g. IT2",
            EquipmentCategory.Pdu => "PDU# - e.g. PDU1",
            EquipmentCategory.PatchPanel => "Patch# - e.g. Patch1",
            EquipmentCategory.AccessPoint => "AP-# - e.g. AP-1",
            EquipmentCategory.Laptop => "TestLaptop",
            _ => "Use the name assigned in the scenario Binder."
        };
    }

    void SetExhibitSpinning(bool spinning)
    {
        for (int i = 0; exhibitSpins != null && i < exhibitSpins.Length; i++)
            if (exhibitSpins[i]) exhibitSpins[i].enabled = spinning;
    }

    void SetInformationLayout(bool simple, bool namingPreview)
    {
        if (!informationPanel) return;
        informationPanel.sizeDelta = namingPreview ? new Vector2(fullPanelSize.x, 480f)
            : simple ? new Vector2(fullPanelSize.x, 420f) : fullPanelSize;
        titleText.rectTransform.anchoredPosition = simple ? new Vector2(fullTitlePosition.x, 130f) : fullTitlePosition;
        bodyText.rectTransform.anchoredPosition = namingPreview ? new Vector2(fullBodyPosition.x, -20f)
            : simple ? new Vector2(fullBodyPosition.x, -5f) : fullBodyPosition;
        bodyText.rectTransform.sizeDelta = namingPreview ? new Vector2(fullBodySize.x, 260f)
            : simple ? new Vector2(fullBodySize.x, 180f) : fullBodySize;
        if (panelBackButton) panelBackButton.anchoredPosition = namingPreview ? new Vector2(fullBackPosition.x, -205f)
            : simple ? new Vector2(fullBackPosition.x, -160f) : fullBackPosition;
        if (accentBar) accentBar.rectTransform.anchoredPosition = simple ? new Vector2(fullAccentPosition.x, 207f) : fullAccentPosition;
    }

    static float ScrollSteps()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current == null) return 0f;
        float scroll = Mouse.current.scroll.ReadValue().y;
        // Current Input System settings already normalize a wheel notch to 1.
        // Only legacy native Windows input uses 120 units per notch.
        if (InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange
            && (Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.WindowsPlayer))
            scroll /= 120f;
        return scroll;
#else
        return Input.mouseScrollDelta.y;
#endif
    }

    static bool PressedInteract()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
        return Input.GetMouseButtonDown(0);
#endif
    }
    static bool LookingAround()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.rightButton.isPressed;
#else
        return Input.GetMouseButton(1);
#endif
    }
    static bool HeldInteract()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.isPressed;
#else
        return Input.GetMouseButton(0);
#endif
    }
    static bool RollingModel()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
#else
        return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
    }
    static Vector3 MousePosition()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? (Vector3)Mouse.current.position.ReadValue() : Vector3.zero;
#else
        return Input.mousePosition;
#endif
    }

    void UpdateOutline(int index)
    {
        if (!hoverOutline) return;
        outlinedStation = index;
        hoverOutline.enabled = index >= 0;
        if (index < 0) return;
        hoverOutline.startColor = hoverOutline.endColor = stations[index].accent;
        if (outlineMaterial) outlineMaterial.color = stations[index].accent;
        var bounds = stations[index].target.bounds;
        float y = bounds.min.y + .06f;
        var min = bounds.min - new Vector3(.08f, 0, .08f);
        var max = bounds.max + new Vector3(.08f, 0, .08f);
        hoverOutline.SetPosition(0, new Vector3(min.x, y, min.z));
        hoverOutline.SetPosition(1, new Vector3(max.x, y, min.z));
        hoverOutline.SetPosition(2, new Vector3(max.x, y, max.z));
        hoverOutline.SetPosition(3, new Vector3(min.x, y, max.z));
        hoverOutline.SetPosition(4, new Vector3(min.x, y, min.z));
    }
    void OnDestroy()
    {
        if (!Application.isPlaying) return;
        if (hoverOutline) Destroy(hoverOutline.gameObject);
        if (outlineMaterial) Destroy(outlineMaterial);
#if UNITY_WEBGL && !UNITY_EDITOR
        WebGLMouseLook.Release();
#else
        if (playerInput) { playerInput.cursorLocked = true; playerInput.cursorInputForLook = true; }
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
#endif
    }
    static bool PressedExit()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Escape);
#endif
    }
}
