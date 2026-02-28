using UnityEngine;

public class ParticleColor : MonoBehaviour
{
    public LaserColor colorId = LaserColor.Red;
    public bool autoTintSprite = true;

    SpriteRenderer sr;

    void Awake()
    {
        // Works even if the SpriteRenderer is on a child
        sr = GetComponentInChildren<SpriteRenderer>();
    }

    void Start()
    {
        ApplyTint();
    }

    public void SetColor(LaserColor newColor)
    {
        colorId = newColor;
        ApplyTint();
    }

    void ApplyTint()
    {
        if (!autoTintSprite || sr == null) return;

        sr.color = colorId switch
        {
            LaserColor.Red => Color.red,
            LaserColor.Green => Color.green,
            LaserColor.Blue => Color.blue,
            _ => Color.white
        };
    }
}
