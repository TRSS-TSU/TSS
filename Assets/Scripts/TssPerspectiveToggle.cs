using System.Collections;
using System.Linq;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public sealed class TssPerspectiveToggle : MonoBehaviour
{
    private static TssPerspectiveToggle _instance;
    [SerializeField] private CinemachineThirdPersonFollow cameraFollow;
    [SerializeField] private float firstPersonCameraDistance = 0.05f;
    [SerializeField] private float firstPersonHeadOffset = 0.34f;

    private Vector3 _thirdPersonShoulderOffset;
    private float _thirdPersonArmLength;
    private float _thirdPersonDistance;
    private bool _firstPerson;
    private Button _button;
    private Text _buttonText;
    private Renderer[] _playerRenderers;
    private bool[] _rendererEnabled;

    public bool IsFirstPerson => _firstPerson;
    public static bool IsFirstPersonActive => _instance && _instance._firstPerson;

    private void Awake()
    {
        _instance = this;
        if (!cameraFollow)
            cameraFollow = FindFirstObjectByType<CinemachineThirdPersonFollow>();
        _playerRenderers = GetComponentsInChildren<Renderer>(true);
        _rendererEnabled = _playerRenderers.Select(r => r && r.enabled).ToArray();
        if (cameraFollow)
        {
            _thirdPersonShoulderOffset = cameraFollow.ShoulderOffset;
            _thirdPersonArmLength = cameraFollow.VerticalArmLength;
            _thirdPersonDistance = cameraFollow.CameraDistance;
        }
        StartCoroutine(BuildToggleWhenHudReady());
    }

    private void Update()
    {
        if (TssObjectInteractable.ActiveInteractable)
        {
            if (_button && _button.gameObject.activeSelf)
                _button.gameObject.SetActive(false);
            return;
        }

        if (_button && !_button.gameObject.activeSelf)
            _button.gameObject.SetActive(true);
        var inputBlocked = TssRuntimeUi.Instance && TssRuntimeUi.Instance.IsGameplayInputBlocked;
        if (_button)
            _button.interactable = !inputBlocked;
        if (inputBlocked)
            return;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
            Toggle();
#endif
    }

    public void Toggle()
    {
        if (!cameraFollow || TssObjectInteractable.ActiveInteractable
            || (TssRuntimeUi.Instance && TssRuntimeUi.Instance.IsGameplayInputBlocked))
            return;

        _firstPerson = !_firstPerson;
        SetPlayerVisible(!_firstPerson);
        cameraFollow.ShoulderOffset = _firstPerson
            ? Vector3.up * firstPersonHeadOffset
            : _thirdPersonShoulderOffset;
        cameraFollow.VerticalArmLength = _firstPerson ? 0f : _thirdPersonArmLength;
        cameraFollow.CameraDistance = _firstPerson ? firstPersonCameraDistance : _thirdPersonDistance;
        RefreshLabel();
    }

    private void OnDestroy()
    {
        if (_instance == this)
            _instance = null;
        SetPlayerVisible(true);
    }

    private void SetPlayerVisible(bool visible)
    {
        if (_playerRenderers == null)
            return;
        for (var i = 0; i < _playerRenderers.Length; i++)
            if (_playerRenderers[i])
                _playerRenderers[i].enabled = visible && _rendererEnabled[i];
    }

    private IEnumerator BuildToggleWhenHudReady()
    {
        Canvas canvas = null;
        while (!canvas)
        {
            canvas = FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .FirstOrDefault(c => c && c.transform.Find("HUD"));
            if (!canvas)
                yield return null;
        }

        var go = new GameObject("PerspectiveToggle", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(canvas.transform.Find("HUD"), false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-32f, -156f);
        rect.sizeDelta = new Vector2(240f, 68f);
        go.GetComponent<Image>().color = new Color(0.12f, 0.22f, 0.34f, 0.96f);
        _button = go.GetComponent<Button>();
        _button.onClick.AddListener(Toggle);

        var label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        label.transform.SetParent(go.transform, false);
        var labelRect = (RectTransform)label.transform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        _buttonText = label.GetComponent<Text>();
        _buttonText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _buttonText.fontSize = 24;
        _buttonText.alignment = TextAnchor.MiddleCenter;
        _buttonText.color = Color.white;
        RefreshLabel();
    }

    private void RefreshLabel()
    {
        if (_buttonText)
            _buttonText.text = _firstPerson ? "View: First Person (V)" : "View: Third Person (V)";
    }
}
