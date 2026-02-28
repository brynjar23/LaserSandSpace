using UnityEngine;

public class LaserController : MonoBehaviour
{
    public LineRenderer laser;
    public Transform origin;

    public float maxDistance = 10f;
    public LayerMask wallMask;

    [Header("Damage rate")]
    public float destroyCooldown = 0.001f;
    private float nextDestroyTime = 0f;

    [Header("Piercing")]
    [Min(1)] public int pierceSandLayers = 3; // can melt through this many sand layers to reach a match

    public bool isOnConveyor = false;

    private LaserIdentity laserId;
    private SandGridSim grid;
    private LaserEntryActive mover;

    void Awake()
    {
        laserId = GetComponentInParent<LaserIdentity>();
        grid = FindObjectOfType<SandGridSim>();
        mover = GetComponentInParent<LaserEntryActive>();

        // Ensure the line renderer uses a color slightly brighter than the emitter
        ApplyLaserColor();
    }

    void Update()
    {
        if (laser == null || origin == null) return;

        // Keep color synced in case identity/color changed after Awake
        if (laserId != null)
            ApplyLaserColor();

        if (!isOnConveyor)
        {
            laser.enabled = false;
            return;
        }

        if (laserId != null && !laserId.HasAmmo)
        {
            laser.enabled = false;
            if (mover != null) mover.DespawnFromConveyor();
            return;
        }

        laser.enabled = true;

        Vector2 start = origin.position;
        Vector2 dir = origin.up.normalized;

        // 1) Wall distance
        float wallDist = maxDistance;
        RaycastHit2D wallHit = Physics2D.Raycast(start, dir, maxDistance, wallMask);
        if (wallHit.collider != null) wallDist = wallHit.distance;

        Vector2 end = start + dir * wallDist;

        // 2) Piercing sand query
        bool hitSand = false;
        bool matchFound = false;

        int firstX = -1;
        int firstY = -1;
        int matchX = -1;
        int matchY = -1;

        Vector2 firstCenter = Vector2.zero;
        Vector2 matchCenter = Vector2.zero;


        if (grid != null && laserId != null)
        {
            hitSand = grid.TryGetPiercingHitAlongRay(
                start, dir, wallDist, laserId.colorId, pierceSandLayers,
                out firstX, out firstY, out firstCenter,
                out matchFound, out matchX, out matchY, out matchCenter
            );

            if (hitSand)
            {
                // Visual: if we found a match within piercing depth, draw to that.
                // Otherwise draw to first sand hit.
                Vector2 target = matchFound ? matchCenter : firstCenter;

                float backOff = grid.CellStepWorld * 0.35f;
                end = target - dir * backOff;
            }
        }

        laser.SetPosition(0, start);
        laser.SetPosition(1, end);

        // 3) Destroy: only if we found a match within piercing depth
        if (hitSand && matchFound && laserId != null && laserId.HasAmmo && Time.time >= nextDestroyTime)
        {
            bool cleared = grid.TryClearCellIfMatches(matchX, matchY, laserId.colorId);
            if (cleared)
            {
                laserId.ammoRemaining--;

                if (!laserId.HasAmmo)
                {
                    laser.enabled = false;
                    if (mover != null) mover.DespawnFromConveyor();
                }
            }

            nextDestroyTime = Time.time + destroyCooldown;
        }
        else if (hitSand && Time.time >= nextDestroyTime)
        {
            // Still throttle checks so we don't spam the scan every frame when blocked
            nextDestroyTime = Time.time + destroyCooldown;
        }
    }

    // Apply a slightly brighter beam color based on the identity's base color.
    void ApplyLaserColor()
    {
        if (laser == null || laserId == null) return;

        Color baseColor = LaserIdentity.BaseColorFor(laserId.colorId);

        // Beam should be slightly brighter than emitter; clamp components to [0,1]
        Color beam = ClampColor(baseColor * 1.25f);
        laser.startColor = beam;
        laser.endColor = beam;

        // Optionally ensure material tint matches if shader uses color property:
        if (laser.material != null)
        {
            // some materials may use _Color
            if (laser.material.HasProperty("_Color")) laser.material.SetColor("_Color", beam);
        }
    }

    static Color ClampColor(Color c) => new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), Mathf.Clamp01(c.a));
}
