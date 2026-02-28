using UnityEngine;

public class ImageParticleSpawner : MonoBehaviour
{
    public Texture2D sourceImage;
    public GameObject particlePrefab;

    [Header("Walls (BoxCollider2D on each wall)")]
    public BoxCollider2D wallLeft;
    public BoxCollider2D wallRight;
    public BoxCollider2D wallTop;
    public BoxCollider2D wallBottom;

    [Header("Auto-find walls by name under this container")]
    public bool autoFindWallsByName = true;

    [Header("Spawn settings")]
    [Range(0f, 1f)]
    public float alphaThreshold = 0.25f;
    [Min(1)]
    public int pixelStep = 4;
    public float jitter = 0.0f;

    [Header("Color mapping")]
    public bool mapTo3LaserColors = true;
    public bool tintSpriteToPixelColor = true;

    [Header("Performance safety")]
    public int maxParticles = 2000;

    [Header("Debug")]
    public bool drawBoundsGizmo = true;

    Vector2 lastInnerMin, lastInnerMax;
    bool hasLastBounds = false;

    void Awake()
    {
        if (autoFindWallsByName)
            AutoFindWalls();
    }

    void Start()
    {
        SpawnFromImage();
    }

    void AutoFindWalls()
    {
        // Finds by exact names under this container (you can rename here if needed)
        wallLeft = wallLeft ?? FindWallCollider("WallLeft");
        wallRight = wallRight ?? FindWallCollider("WallRight");
        wallTop = wallTop ?? FindWallCollider("WallTop");
        wallBottom = wallBottom ?? FindWallCollider("WallBottom");
    }

    BoxCollider2D FindWallCollider(string name)
    {
        Transform t = transform.Find(name);
        if (t == null) return null;
        return t.GetComponent<BoxCollider2D>();
    }

    public void SpawnFromImage()
    {
        if (sourceImage == null || particlePrefab == null)
        {
            Debug.LogError("Assign sourceImage and particlePrefab in the Inspector.");
            return;
        }

        if (!TryGetInnerBoundsFromExplicitWalls(out Vector2 containerMin, out Vector2 containerMax))
        {
            Debug.LogError("Could not compute container bounds. Assign WallLeft/WallRight/WallTop/WallBottom colliders (or enable AutoFindWallsByName and ensure names match).");
            return;
        }

        hasLastBounds = true;
        lastInnerMin = containerMin;
        lastInnerMax = containerMax;

        Color32[] pixels = sourceImage.GetPixels32();
        int w = sourceImage.width;
        int h = sourceImage.height;

        float worldW = containerMax.x - containerMin.x;
        float worldH = containerMax.y - containerMin.y;

        float imgAspect = (float)w / h;
        float boxAspect = worldW / worldH;

        float fitW = worldW;
        float fitH = worldH;

        if (imgAspect > boxAspect) fitH = worldW / imgAspect;
        else fitW = worldH * imgAspect;

        Vector2 boxCenter = (containerMin + containerMax) * 0.5f;
        Vector2 fitMin = boxCenter - new Vector2(fitW, fitH) * 0.5f;

        int spawned = 0;
        int step = Mathf.Max(1, pixelStep);

        for (int y = 0; y < h; y += step)
        {
            for (int x = 0; x < w; x += step)
            {
                Color32 c = pixels[y * w + x];
                if ((c.a / 255f) < alphaThreshold) continue;

                float u = (x + 0.5f) / w;
                float v = (y + 0.5f) / h;

                Vector2 pos = new Vector2(
                    fitMin.x + u * fitW,
                    fitMin.y + v * fitH
                );

                if (jitter > 0f)
                    pos += Random.insideUnitCircle * jitter;

                GameObject go = Instantiate(particlePrefab, pos, Quaternion.identity);

                var pc = go.GetComponent<ParticleColor>();
                if (pc != null && mapTo3LaserColors)
                    pc.SetColor(NearestLaserColor(c));

                if (tintSpriteToPixelColor)
                {
                    var sr = go.GetComponentInChildren<SpriteRenderer>();
                    if (sr != null)
                        sr.color = new Color32(c.r, c.g, c.b, 255);
                }

                spawned++;
                if (spawned >= maxParticles)
                {
                    Debug.LogWarning($"Max particles reached ({maxParticles}). Increase pixelStep or maxParticles.");
                    return;
                }
            }
        }
    }

    bool TryGetInnerBoundsFromExplicitWalls(out Vector2 innerMin, out Vector2 innerMax)
    {
        innerMin = Vector2.zero;
        innerMax = Vector2.zero;

        if (wallLeft == null || wallRight == null || wallTop == null || wallBottom == null)
            return false;

        // Inner playable bounds are the "inside faces" of the walls:
        // Left wall inside face is its max.x
        // Right wall inside face is its min.x
        // Bottom wall inside face is its max.y
        // Top wall inside face is its min.y
        Bounds L = wallLeft.bounds;
        Bounds R = wallRight.bounds;
        Bounds B = wallBottom.bounds;
        Bounds T = wallTop.bounds;

        float leftInner = L.max.x;
        float rightInner = R.min.x;
        float bottomInner = B.max.y;
        float topInner = T.min.y;

        if (!(leftInner < rightInner && bottomInner < topInner))
            return false;

        innerMin = new Vector2(leftInner, bottomInner);
        innerMax = new Vector2(rightInner, topInner);
        return true;
    }

    LaserColor NearestLaserColor(Color32 c)
    {
        int r = c.r, g = c.g, b = c.b;
        if (r >= g && r >= b) return LaserColor.Red;
        if (g >= r && g >= b) return LaserColor.Green;
        return LaserColor.Blue;
    }

    void OnDrawGizmos()
    {
        if (!drawBoundsGizmo) return;

        // Try to show bounds in edit mode too
        if (!Application.isPlaying)
        {
            if (autoFindWallsByName) AutoFindWalls();
            if (TryGetInnerBoundsFromExplicitWalls(out var min, out var max))
            {
                DrawBounds(min, max);
            }
        }
        else if (hasLastBounds)
        {
            DrawBounds(lastInnerMin, lastInnerMax);
        }
    }

    void DrawBounds(Vector2 min, Vector2 max)
    {
        Gizmos.color = Color.yellow;
        Vector3 center = (min + max) * 0.5f;
        Vector3 size = new Vector3(max.x - min.x, max.y - min.y, 0f);
        Gizmos.DrawWireCube(center, size);
    }
}
