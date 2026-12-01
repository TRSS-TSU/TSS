using UnityEngine;

// Always-visible chevrons carry a smooth glow toward the scenario doorway.
public sealed class TssDoorwayArrows : MonoBehaviour
{
    public Renderer[] arrows;
    [Min(.1f)] public float stepDuration = .55f;
    public Color baseColor = new Color(.65f, .3f, .015f);
    [ColorUsage(false, true)] public Color glowColor = new Color(3f, 1.8f, .12f);
    MaterialPropertyBlock properties;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    void Update() { ApplyGlow(Time.unscaledTime / Mathf.Max(.1f, stepDuration)); }

    void ApplyGlow(float step)
    {
        if (arrows == null || arrows.Length == 0) return;
        if (properties == null) properties = new MaterialPropertyBlock();
        float phase = Mathf.Repeat(step, arrows.Length);
        for (int i = 0; i < arrows.Length; i++)
        {
            var arrow = arrows[i];
            if (!arrow) continue;
            float distance = Mathf.Abs(phase - i);
            distance = Mathf.Min(distance, arrows.Length - distance);
            float glow = Mathf.SmoothStep(0, 1, Mathf.Clamp01(1 - distance));
            properties.SetColor(BaseColor, Color.Lerp(baseColor, glowColor, glow));
            arrow.SetPropertyBlock(properties);
            arrow.enabled = true;
        }
    }

    void OnDisable()
    {
        if (arrows == null) return;
        foreach (var arrow in arrows)
            if (arrow) { arrow.enabled = true; arrow.SetPropertyBlock(null); }
    }
}
