using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// His power's meter in the top-right corner, hidden until he's beaten a boss and has one:
/// the selected power's name, how much of its meter is left in its color (dimmed until its
/// blade is drawn), and how long until its ultimate can be used again.
/// </summary>
public class PowerMeter : MonoBehaviour
{
    [SerializeField] PlayerPowers powers;
    [SerializeField, Tooltip("Shown once he has a power.")] GameObject root;
    [SerializeField, Tooltip("Stretched to the share of the meter left.")] Image fill;
    [SerializeField] Text label;
    [SerializeField, Tooltip("Each power's color, in PlayerPowers.Power order.")] Color[] colors;
    [SerializeField, Tooltip("All of them with the golden blade.")] Color golden = new Color(1f, 0.82f, 0.25f);

    void Update()
    {
        root.SetActive(powers.HasAny);
        if (!powers.HasAny)
            return;

        fill.rectTransform.anchorMax = new Vector2(powers.Meter / 100f, 1f);
        Color color = powers.Golden ? golden : colors[(int)powers.Active];
        color.a = powers.BladeOut ? 1f : 0.45f;
        fill.color = color;
        float wait = powers.UltimateWait;
        label.text = (powers.Golden ? "GOLDEN " : "") + PlayerPowers.Names[(int)powers.Active] + (powers.Meter <= 0f ? "  SPENT" : wait > 0f ? $"  Q {Mathf.CeilToInt(wait)}" : "");
    }
}
