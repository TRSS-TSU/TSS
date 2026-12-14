using UnityEngine;

public sealed class TssPortEndpoint : MonoBehaviour
{
    [SerializeField] private string endpointId;
    [SerializeField] private string displayLabel;
    [SerializeField] private string deviceName;
    [SerializeField] private string connectorType = "RJ45";
    [SerializeField] private TssCableType[] supportedCableTypes;
    [SerializeField] private EquipmentInterfaceFace interfaceFace;
    [SerializeField] private Color selectableTint = new(0.1f, 0.9f, 0.45f, 1f);
    [SerializeField] private Color hoverTint = new(0.2f, 0.65f, 1f, 1f);
    [SerializeField] private Color selectedTint = new(1f, 0.85f, 0.15f, 1f);
    [SerializeField] private Renderer[] highlightRenderers;
    [SerializeField, Range(0f, 1f)] private float highlightBlend = 0.55f;
    [SerializeField, Min(0f)] private float highlightTransitionSpeed = 12f;

    private Renderer[] _renderers;
    private Material[][] _materials;
    private Color[][] _baseColors;
    private Color[][] _targetColors;
    private bool _selected;
    private bool _selectable;
    private bool _hovered;

    public string EndpointId => string.IsNullOrWhiteSpace(endpointId) ? name : endpointId;
    public string DisplayLabel => string.IsNullOrWhiteSpace(displayLabel) ? EndpointId : displayLabel;
    public string DeviceName => string.IsNullOrWhiteSpace(deviceName) ? string.Empty : deviceName.Trim();
    public string FullLabel => string.IsNullOrWhiteSpace(DeviceName) ? DisplayLabel : $"{DeviceName} {DisplayLabel}".Trim();
    public string ConnectorType => string.IsNullOrWhiteSpace(connectorType) ? "RJ45" : connectorType.Trim();
    public EquipmentInterfaceFace InterfaceFace => interfaceFace;
    public Vector3 CableAnchorPosition => GetCableAnchorPosition();

    public Quaternion CableConnectorRotation(Vector3 routeDirection)
    {
        var forward = routeDirection;
        if (forward.sqrMagnitude <= 0.000001f)
            forward = transform.forward;
        if (forward.sqrMagnitude <= 0.000001f)
            forward = Vector3.forward;
        forward.Normalize();

        var up = transform.up;
        if (up.sqrMagnitude <= 0.000001f || Mathf.Abs(Vector3.Dot(forward, up.normalized)) > 0.999f)
            up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;

        return Quaternion.LookRotation(forward, up);
    }

    public Vector3 CableConnectorScale(float cableRadius)
    {
        var cableScale = Mathf.Max(0.001f, cableRadius * 2f);
        if (!EndpointId.StartsWith("WallPort:", System.StringComparison.Ordinal))
            return Vector3.one * cableScale;

        var wallportScale = transform.lossyScale;
        return wallportScale.sqrMagnitude > 0.000001f
            ? wallportScale
            : Vector3.one * cableScale;
    }

    public void SetDeviceName(string name)
    {
        deviceName = string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim();
    }

    private void Awake()
    {
        CacheMaterials();
    }

    private void OnDisable()
    {
        _selected = false;
        _selectable = false;
        _hovered = false;
        ApplyHighlight(true);
    }

    private void Update()
    {
        if (_materials == null || _targetColors == null)
            return;

        var blend = highlightTransitionSpeed <= 0f ? 1f : 1f - Mathf.Exp(-highlightTransitionSpeed * Time.deltaTime);
        for (var rendererIndex = 0; rendererIndex < _materials.Length; rendererIndex++)
        {
            var materials = _materials[rendererIndex];
            for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                var material = materials[materialIndex];
                if (!material)
                    continue;

                var current = GetMaterialColor(material);
                SetMaterialColor(material, Color.Lerp(current, _targetColors[rendererIndex][materialIndex], blend));
            }
        }
    }

    public void Configure(string id, EquipmentInterface definition, string device = null)
    {
        endpointId = id;
        if (!string.IsNullOrWhiteSpace(device))
            deviceName = device.Trim();

        if (definition == null)
            return;

        displayLabel = string.IsNullOrWhiteSpace(definition.label) ? definition.name : definition.label;
        connectorType = string.IsNullOrWhiteSpace(definition.connectorType) || definition.connectorType == "TBD" ? "RJ45" : definition.connectorType.Trim();
        supportedCableTypes = definition.supportedCableTypes;
        interfaceFace = definition.interfaceFace;
    }

    public bool Supports(TssCableType cableType)
    {
        if (supportedCableTypes == null || supportedCableTypes.Length == 0)
            return true;

        foreach (var supported in supportedCableTypes)
        {
            if (supported == cableType)
                return true;
        }

        return false;
    }

    public void SetSelectable(bool selectable)
    {
        _selectable = selectable;
        ApplyHighlight();
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        ApplyHighlight();
    }

    public void SetHovered(bool hovered)
    {
        _hovered = hovered;
        ApplyHighlight();
    }

    private void CacheMaterials()
    {
        var configuredRenderers = highlightRenderers == null
            ? System.Array.Empty<Renderer>()
            : System.Array.FindAll(highlightRenderers, renderer => renderer);
        _renderers = configuredRenderers.Length > 0 ? configuredRenderers : GetComponentsInChildren<Renderer>(true);

        _materials = new Material[_renderers.Length][];
        _baseColors = new Color[_renderers.Length][];
        _targetColors = new Color[_renderers.Length][];

        for (var rendererIndex = 0; rendererIndex < _renderers.Length; rendererIndex++)
        {
            var materials = _renderers[rendererIndex].materials;
            _materials[rendererIndex] = materials;
            _baseColors[rendererIndex] = new Color[materials.Length];
            _targetColors[rendererIndex] = new Color[materials.Length];

            for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                _baseColors[rendererIndex][materialIndex] = GetMaterialColor(materials[materialIndex]);
                _targetColors[rendererIndex][materialIndex] = _baseColors[rendererIndex][materialIndex];
            }
        }
    }

    private void ApplyHighlight(bool immediate = false)
    {
        if (_materials == null)
            CacheMaterials();

        var color = _selected ? selectedTint : _hovered ? hoverTint : selectableTint;
        var highlighted = _selected || _hovered || _selectable;

        for (var rendererIndex = 0; rendererIndex < _materials.Length; rendererIndex++)
        {
            var materials = _materials[rendererIndex];
            for (var materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                var material = materials[materialIndex];
                if (!material)
                    continue;

                var baseColor = _baseColors[rendererIndex][materialIndex];
                _targetColors[rendererIndex][materialIndex] = highlighted ? Color.Lerp(baseColor, color, highlightBlend) : baseColor;
                if (immediate)
                    SetMaterialColor(material, _targetColors[rendererIndex][materialIndex]);
            }
        }
    }

    private Vector3 GetCableAnchorPosition()
    {
        // ponytail: imported patch-port children can sit away from the socket; anchor to the port mesh itself.
        if (EndpointId.StartsWith("PatchPanel:", System.StringComparison.Ordinal)
            && TryGetComponent<Renderer>(out var portRenderer))
            return portRenderer.bounds.center;

        var renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            var bounds = renderers[0].bounds;
            for (var i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);

            return bounds.center;
        }

        var colliders = GetComponentsInChildren<Collider>(true);
        if (colliders.Length > 0)
        {
            var bounds = colliders[0].bounds;
            for (var i = 1; i < colliders.Length; i++)
                bounds.Encapsulate(colliders[i].bounds);

            return bounds.center;
        }

        return transform.position;
    }

    private static Color GetMaterialColor(Material material)
    {
        if (!material)
            return Color.white;

        if (material.HasProperty("_BaseColor"))
            return material.GetColor("_BaseColor");

        return material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
    }

    private static void SetMaterialColor(Material material, Color color)
    {
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        else if (material.HasProperty("_Color"))
            material.SetColor("_Color", color);
    }
}
