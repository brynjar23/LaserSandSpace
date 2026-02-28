using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class LaserRack : MonoBehaviour
{
    [Header("References")]
    public Conveyor conveyor;
    public Transform entryPoint;
    public SandGridSim grid;
    public GameObject laserPrefab;

    [Header("Ammo / difficulty")]
    [Min(1)] public int ammoPerLaser = 80;

    [Header("Rack behavior")]
    public float moveToEntrySpeed = 6f;
    public float shiftUpDuration = 0.18f;
    [Range(0f, 0.5f)] public float mixChance = 0.18f;

    private const int COLS = 3;
    private const int ROWS = 3;

    private Transform[,] slot = new Transform[ROWS, COLS];
    private GameObject[,] laserInSlot = new GameObject[ROWS, COLS];

    private bool slotsCached = false;


    [Serializable]
    private struct LaserStack
    {
        public LaserColor color;
        public int ammo;
        public LaserStack(LaserColor c, int a) { color = c; ammo = a; }
    }

    private List<LaserStack>[] regionBag = new List<LaserStack>[COLS];

    private bool[] columnBusy = new bool[COLS];
    private System.Random rng = new System.Random();

    private bool initializedRack = false;

    void Awake()
    {
        if (grid == null) grid = FindObjectOfType<SandGridSim>();

        CacheSlotsByName();     // ✅ ensure slots exist before OnGenerated can run
        slotsCached = true;
    }

    void OnEnable()
    {
        if (grid != null)
            grid.OnGenerated += HandleGridGenerated;
    }

    void OnDisable()
    {
        if (grid != null)
            grid.OnGenerated -= HandleGridGenerated;
    }

    void Start()
    {
        // If grid already generated before we subscribed, initialize immediately.
        if (grid != null && grid.IsGenerated)
        {
            InitializeFromGrid();
        }
        // Otherwise we wait for OnGenerated event.
    }

    void HandleGridGenerated(SandGridSim g)
    {
        if (!slotsCached)
        {
            CacheSlotsByName();
            slotsCached = true;
        }

        InitializeFromGrid();
    }

    void InitializeFromGrid()
    {
        if (initializedRack) return; // prevent double init
        initializedRack = true;

        BuildFiniteBagsFromSand();
        FillInitial3x3();
    }

    void Update()
    {
        if (!initializedRack) return;

        if (!WasPressedThisFrame(out Vector2 screenPos)) return;

        Vector2 worldPoint = Camera.main.ScreenToWorldPoint(screenPos);
        RaycastHit2D hit = Physics2D.Raycast(worldPoint, Vector2.zero);
        if (hit.collider == null) return;

        var clicked = hit.collider.GetComponentInParent<LaserIdentity>();
        if (clicked == null) return;

        if (!TryFindTopRowColumn(clicked.gameObject, out int col)) return;
        if (columnBusy[col]) return;

        DeployTopLaser(col);
    }

    // ---------------- SLOT CACHING ----------------

    void CacheSlotsByName()
    {
        Transform top = transform.Find("TopSlots");
        Transform mid = transform.Find("MidSlots");
        Transform bot = transform.Find("BotSlots");

        if (top == null || mid == null || bot == null)
        {
            Debug.LogError("LaserRack: Missing TopSlots/MidSlots/BotSlots under LaserRack.");
            enabled = false;
            return;
        }

        for (int c = 0; c < COLS; c++)
        {
            var t0 = top.Find("Slot" + c);
            var t1 = mid.Find("Slot" + c);
            var t2 = bot.Find("Slot" + c);

            if (t0 == null || t1 == null || t2 == null)
            {
                Debug.LogError($"LaserRack: Missing Slot{c} in one of the rows.");
                enabled = false;
                return;
            }

            slot[0, c] = t0;
            slot[1, c] = t1;
            slot[2, c] = t2;
        }
    }

    // ---------------- FINITE BAGS FROM SAND ----------------

    void BuildFiniteBagsFromSand()
    {
        for (int i = 0; i < COLS; i++) regionBag[i] = new List<LaserStack>();

        if (grid == null || !grid.IsGenerated)
        {
            Debug.LogWarning("LaserRack: grid missing or not generated; building fallback stacks.");
            for (int c = 0; c < COLS; c++)
            {
                for (int i = 0; i < 12; i++)
                {
                    var color = (LaserColor)UnityEngine.Random.Range(0, 4);
                    int ammo = ammoPerLaser;
                    regionBag[c].Add(new LaserStack(color, ammo));
                }
                Shuffle(regionBag[c]);
            }
            return;
        }

        // Build global stacks per color so totals exactly match sand counts
        var redStacks = MakeStacksForColor(LaserColor.Red, grid.RedCount);
        var greenStacks = MakeStacksForColor(LaserColor.Green, grid.GreenCount);
        var blueStacks = MakeStacksForColor(LaserColor.Blue, grid.BlueCount);
        var yellowStacks = MakeStacksForColor(LaserColor.Yellow, grid.YellowCount);

        // 1) For each region: ensure the top laser (initial top slot) matches the bottom-dominant color in that region.
        for (int region = 0; region < COLS; region++)
        {
            var bag = regionBag[region];

            // Determine desired top color from the bottom of the sand grid (scan a few rows from bottom)
            LaserColor desiredTop = grid.GetDominantBottomColorInXRegion(region, COLS, 6);

            // Build the first three stacks (they will be consumed into slots bottom->mid->top,
            // so we add them in bottom, mid, top order. The third added becomes the initial top.)
            if (TryPopAnyStack(out LaserStack bottom)) bag.Add(bottom);
            if (TryPopAnyStack(out LaserStack mid)) bag.Add(mid);

            // Try to ensure the top-most initial stack is of the desired color
            if (TryPopStackOfColor(desiredTop, out LaserStack top))
            {
                bag.Add(top);
            }
            else if (TryPopAnyStack(out LaserStack fallbackTop))
            {
                bag.Add(fallbackTop);
            }
            // if still none, bag remains smaller — FillInitial3x3 handles missing stacks
        }

        // 2) Gather any remaining stacks and distribute them across the three region bags.
        var remaining = new List<LaserStack>();
        remaining.AddRange(redStacks);
        remaining.AddRange(greenStacks);
        remaining.AddRange(blueStacks);
        remaining.AddRange(yellowStacks);

        // Shuffle so distribution across columns isn't completely predictable
        Shuffle(remaining);

        for (int i = 0; i < remaining.Count; i++)
        {
            int c = i % COLS;
            regionBag[c].Add(remaining[i]);
        }

        // Local helper functions (closures use the lists above).
        bool TryPopAnyStack(out LaserStack s)
        {
            if (TryPopStackFromList(redStacks, out s)) return true;
            if (TryPopStackFromList(greenStacks, out s)) return true;
            if (TryPopStackFromList(blueStacks, out s)) return true;
            if (TryPopStackFromList(yellowStacks, out s)) return true;
            s = default;
            return false;
        }

        bool TryPopStackOfColor(LaserColor color, out LaserStack s)
        {
            switch (color)
            {
                case LaserColor.Red: return TryPopStackFromList(redStacks, out s);
                case LaserColor.Green: return TryPopStackFromList(greenStacks, out s);
                case LaserColor.Blue: return TryPopStackFromList(blueStacks, out s);
                case LaserColor.Yellow: return TryPopStackFromList(yellowStacks, out s);
                default: s = default; return false;
            }
        }

        bool TryPopStackFromList(List<LaserStack> list, out LaserStack s)
        {
            if (list != null && list.Count > 0)
            {
                s = list[0];
                list.RemoveAt(0);
                return true;
            }
            s = default;
            return false;
        }

        List<LaserStack> MakeStacksForColor(LaserColor color, int totalCount)
        {
            var list = new List<LaserStack>();
            int remaining = Mathf.Max(0, totalCount);
            int chunk = Mathf.Max(1, ammoPerLaser);
            while (remaining > 0)
            {
                int a = Mathf.Min(chunk, remaining);
                list.Add(new LaserStack(color, a));
                remaining -= a;
            }
            return list;
        }
    }

    // ---------------- INITIAL FILL ----------------

    void FillInitial3x3()
    {
        for (int r = 0; r < ROWS; r++)
            for (int c = 0; c < COLS; c++)
                DestroySlotLaser(r, c);

        for (int c = 0; c < COLS; c++)
        {
            for (int r = 2; r >= 0; r--)
            {
                if (TryTakeNextStack(c, out LaserStack stack))
                    SpawnLaserAtSlot(r, c, stack);
                else
                    laserInSlot[r, c] = null;
            }
        }
    }

    bool TryTakeNextStack(int col, out LaserStack stack)
    {
        stack = default;
        if (regionBag[col] == null || regionBag[col].Count == 0) return false;

        stack = regionBag[col][0];
        regionBag[col].RemoveAt(0);
        return true;
    }

    // ---------------- CLICK / DEPLOY ----------------

    bool TryFindTopRowColumn(GameObject clickedAnyObj, out int col)
    {
        col = -1;

        for (int c = 0; c < COLS; c++)
        {
            var go = laserInSlot[0, c];
            if (go == null) continue;

            if (clickedAnyObj == go ||
                clickedAnyObj.transform.IsChildOf(go.transform) ||
                go.transform.IsChildOf(clickedAnyObj.transform))
            {
                col = c;
                return true;
            }
        }

        return false;
    }

    void DeployTopLaser(int col)
    {
        if (conveyor != null && conveyor.OccupiedOrReservedCount >= conveyor.Capacity)
        {
            Debug.Log("Conveyor is full.");
            return;
        }

        var topLaser = laserInSlot[0, col];
        if (topLaser == null) return;

        laserInSlot[0, col] = null;

        var mover = topLaser.GetComponent<LaserEntryActive>();
        if (mover == null) mover = topLaser.AddComponent<LaserEntryActive>();
        mover.Begin(conveyor, entryPoint, moveToEntrySpeed);

        StartCoroutine(ShiftColumnUpSmooth(col));
    }

    IEnumerator ShiftColumnUpSmooth(int col)
    {
        columnBusy[col] = true;

        GameObject mid = laserInSlot[1, col];
        GameObject bot = laserInSlot[2, col];

        Vector3 midStart = mid ? mid.transform.position : Vector3.zero;
        Vector3 botStart = bot ? bot.transform.position : Vector3.zero;

        Vector3 topTarget = slot[0, col].position;
        Vector3 midTarget = slot[1, col].position;

        if (mid) mid.transform.SetParent(null, true);
        if (bot) bot.transform.SetParent(null, true);

        float t = 0f;
        float dur = Mathf.Max(0.01f, shiftUpDuration);

        while (t < 1f)
        {
            t += Time.deltaTime / dur;
            float s = Mathf.SmoothStep(0f, 1f, t);

            // ONLY animate Y so X stays locked to the column (prevents horizontal drifting)
            if (mid)
            {
                Vector3 p = mid.transform.position;
                p.y = Mathf.Lerp(midStart.y, topTarget.y, s);
                mid.transform.position = p;
            }
            if (bot)
            {
                Vector3 p = bot.transform.position;
                p.y = Mathf.Lerp(botStart.y, midTarget.y, s);
                bot.transform.position = p;
            }

            yield return null;
        }

        if (mid)
        {
            laserInSlot[0, col] = mid;
            laserInSlot[1, col] = null;

            mid.transform.SetParent(slot[0, col], false);
            mid.transform.localPosition = Vector3.zero;
            mid.transform.localRotation = Quaternion.identity;
        }
        else
        {
            laserInSlot[0, col] = null;
        }

        if (bot)
        {
            laserInSlot[1, col] = bot;
            laserInSlot[2, col] = null;

            bot.transform.SetParent(slot[1, col], false);
            bot.transform.localPosition = Vector3.zero;
            bot.transform.localRotation = Quaternion.identity;
        }

        if (TryTakeNextStack(col, out LaserStack next))
        {
            SpawnLaserAtSlot(2, col, next);
        }
        else
        {
            laserInSlot[2, col] = null;
        }

        columnBusy[col] = false;
    }

    // ---------------- SPAWN / DESTROY ----------------

    void SpawnLaserAtSlot(int row, int col, LaserStack stack)
    {
        if (laserPrefab == null)
        {
            Debug.LogError("LaserRack: Assign laserPrefab in Inspector.");
            return;
        }

        DestroySlotLaser(row, col);

        // ✅ Instantiate directly under the correct slot (TopSlots/MidSlots/BotSlots -> SlotX)
        Transform parent = slot[row, col];
        if (parent == null)
        {
            Debug.LogError($"LaserRack: slot[{row},{col}] is null. Check TopSlots/MidSlots/BotSlots and Slot0/1/2 names.");
            return;
        }
        GameObject go = Instantiate(laserPrefab, parent, false);

        go.name = $"RackLaser_{row}_{col}_{stack.color}_Ammo{stack.ammo}";
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        var id = go.GetComponentInChildren<LaserIdentity>(true);
        if (id != null)
        {
            id.colorId = stack.color;
            id.ammoRemaining = Mathf.Max(0, stack.ammo);

            // Prefer your LaserIdentity.ApplyTint() if it exists.
            // id.ApplyTint();

            var sr = id.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.color = id.colorId switch
                {
                    LaserColor.Red => Color.red,
                    LaserColor.Green => Color.green,
                    LaserColor.Blue => Color.blue,
                    LaserColor.Yellow => Color.yellow,
                    _ => sr.color
                };
            }
        }

        laserInSlot[row, col] = go;
    }


    void DestroySlotLaser(int row, int col)
    {
        if (laserInSlot[row, col] != null)
        {
            Destroy(laserInSlot[row, col]);
            laserInSlot[row, col] = null;
        }
    }

    // ---------------- UTIL ----------------

    void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    bool WasPressedThisFrame(out Vector2 screenPos)
    {
        screenPos = default;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            screenPos = Mouse.current.position.ReadValue();
            return true;
        }

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            screenPos = Touchscreen.current.primaryTouch.position.ReadValue();
            return true;
        }

        return false;
    }
}
