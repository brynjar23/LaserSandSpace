using UnityEngine;

public class LaserIdentity : MonoBehaviour
{
    public LaserColor colorId = LaserColor.Red;

    [Header("Ammo")]
    public int ammoRemaining = 0;
    public bool HasAmmo => ammoRemaining > 0;

    [Tooltip("Optional: tint the triangle sprite automatically")]
    public bool autoTintSprite = true;

    void Awake()
    {
        if (!autoTintSprite) return;

        var sr = GetComponent<SpriteRenderer>();
        if (sr == null) return;

        sr.color = EmitterColor;
    }

    // Public helper: base color mapping for a LaserColor
    public static Color BaseColorFor(LaserColor c)
    {
        return c switch
        {
            LaserColor.Red => Color.red,
            LaserColor.Green => Color.green,
            LaserColor.Blue => Color.blue,
            LaserColor.Yellow => Color.yellow,
            _ => Color.white
        };
    }

    // Slightly dimmer color for emitter sprite
    public Color EmitterColor => ClampColor(BaseColorFor(colorId) * 0.85f);

    static Color ClampColor(Color c) => new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), Mathf.Clamp01(c.a));
}
