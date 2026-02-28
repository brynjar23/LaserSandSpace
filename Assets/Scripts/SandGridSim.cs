using System;
using UnityEngine;

public class SandGridSim : MonoBehaviour
{
    [Header("Walls (auto-found by name if empty)")]
    public BoxCollider2D wallLeft;
    public BoxCollider2D wallRight;
    public BoxCollider2D wallTop;
    public BoxCollider2D wallBottom;
    public bool autoFindWallsByName = true;

    [Header("Image -> grid")]
    public Texture2D sourceImage;
    [Range(0f, 1f)] public float alphaThreshold = 0.2f;

    [Header("Transparent Fill (fills holes / background)")]
    public bool fillTransparent = true;

    public bool randomFillType = true;
    public LaserColor fillType = LaserColor.Red;

    [Tooltip("Visual colors used for the LaserColors")]
    public Color32 fillRed = new Color32(220, 80, 80, 255);
    public Color32 fillGreen = new Color32(80, 220, 80, 255);
    public Color32 fillBlue = new Color32(80, 80, 220, 255);
    public Color32 fillYellow = new Color32(235, 235, 80, 255);

    public Color32 fillFallback = new Color32(180, 180, 180, 255);

    [Header("Chunk Fill (region-based random fill)")]
    public bool regionFill = true;
    [Min(1)] public int chunkSize = 8;
    public int chunkSeed = 12345;

    [Header("Grid resolution (portrait-friendly)")]
    public int gridW = 120;
    public int gridH = 200;

    [Header("Simulation")]
    [Range(1, 10)] public int stepsPerFrame = 2;
    public bool randomizeXEachStep = true;

    public bool allowSidewaysFlow = false;
    [Range(0f, 1f)] public float diagonalSlideChance = 1f;

    [Header("Rendering (simple sprite pool)")]
    public GameObject cellPrefab;
    public int renderStride = 2;
    public bool renderEveryFrame = true;

    [Header("Debug")]
    public bool drawBoundsGizmo = true;

    public Vector2 containerMin { get; private set; }
    public Vector2 containerMax { get; private set; }
    public float CellStepWorld => Mathf.Min(cellSizeX, cellSizeY);

    private bool[,] occ;
    private Color32[,] col;
    private LaserColor[,] type;

    private float cellSizeX, cellSizeY;
    private SpriteRenderer[,] renderers;

    // --- COUNTS ---
    public int RedCount { get; private set; }
    public int GreenCount { get; private set; }
    public int BlueCount { get; private set; }
    public int YellowCount { get; private set; }

    public int TotalSandCount => RedCount + GreenCount + BlueCount + YellowCount;

    public int GetCount(LaserColor c) => c switch
    {
        LaserColor.Red => RedCount,
        LaserColor.Green => GreenCount,
        LaserColor.Blue => BlueCount,
        LaserColor.Yellow => YellowCount,
        _ => 0
    };

    // ✅ NEW: generation lifecycle
    public bool IsGenerated { get; private set; } = false;

    /// <summary>
    /// Fired AFTER the level/grid has been generated and counts are correct.
    /// LaserRack should wait for this.
    /// </summary>
    public event Action<SandGridSim> OnGenerated;

    void Awake()
    {
        if (autoFindWallsByName) AutoFindWalls();
    }

    void Start()
    {
        GenerateLevel();
    }

    /// <summary>
    /// Generates the sand grid, builds renderer pool, renders once, recounts,
    /// then signals IsGenerated + OnGenerated.
    /// </summary>
    public void GenerateLevel()
    {
        IsGenerated = false;

        if (!TryComputeInnerBounds())
        {
            Debug.LogError("SandGridSim: couldn't compute container inner bounds. Assign Wall colliders or ensure children are named WallLeft/WallRight/WallTop/WallBottom.");
            enabled = false;
            return;
        }

        occ = new bool[gridW, gridH];
        col = new Color32[gridW, gridH];
        type = new LaserColor[gridW, gridH];

        cellSizeX = (containerMax.x - containerMin.x) / gridW;
        cellSizeY = (containerMax.y - containerMin.y) / gridH;

        LoadFromImage();
        BuildRendererPool();
        RenderGrid();

        // ✅ counts are correct at this point because LoadFromImage() calls RecountTypes()
        IsGenerated = true;
        OnGenerated?.Invoke(this);
    }

    void Update()
    {
        // Don’t simulate before we’ve generated
        if (!IsGenerated) return;

        for (int i = 0; i < stepsPerFrame; i++) StepSand();
        if (renderEveryFrame) RenderGrid();
    }

    void AutoFindWalls()
    {
        wallLeft = wallLeft ?? FindWall("WallLeft");
        wallRight = wallRight ?? FindWall("WallRight");
        wallTop = wallTop ?? FindWall("WallTop");
        wallBottom = wallBottom ?? FindWall("WallBottom");
    }

    BoxCollider2D FindWall(string name)
    {
        var t = transform.Find(name);
        return t ? t.GetComponent<BoxCollider2D>() : null;
    }

    bool TryComputeInnerBounds()
    {
        if (wallLeft == null || wallRight == null || wallTop == null || wallBottom == null)
            return false;

        Bounds L = wallLeft.bounds;
        Bounds R = wallRight.bounds;
        Bounds T = wallTop.bounds;
        Bounds B = wallBottom.bounds;

        float leftInner = L.max.x;
        float rightInner = R.min.x;
        float bottomInner = B.max.y;
        float topInner = T.min.y;

        if (!(leftInner < rightInner && bottomInner < topInner))
            return false;

        containerMin = new Vector2(leftInner, bottomInner);
        containerMax = new Vector2(rightInner, topInner);
        return true;
    }

    void LoadFromImage()
    {
        for (int y = 0; y < gridH; y++)
            for (int x = 0; x < gridW; x++)
            {
                occ[x, y] = false;
                col[x, y] = default;
                type[x, y] = default;
            }

        if (sourceImage == null)
        {
            if (fillTransparent) FillWholeGridWithFiller();
            RecountTypes();
            return;
        }

        var pixels = sourceImage.GetPixels32();
        int iw = sourceImage.width;
        int ih = sourceImage.height;

        float imgAspect = (float)iw / ih;
        float gridAspect = (float)gridW / gridH;

        int fitW = gridW;
        int fitH = gridH;

        if (imgAspect > gridAspect) fitH = Mathf.RoundToInt(gridW / imgAspect);
        else fitW = Mathf.RoundToInt(gridH * imgAspect);

        int offX = (gridW - fitW) / 2;
        int offY = (gridH - fitH) / 2;

        for (int gy = 0; gy < fitH; gy++)
        {
            for (int gx = 0; gx < fitW; gx++)
            {
                int ix = Mathf.Clamp(Mathf.FloorToInt((gx + 0.5f) * iw / fitW), 0, iw - 1);
                int iy = Mathf.Clamp(Mathf.FloorToInt((gy + 0.5f) * ih / fitH), 0, ih - 1);

                Color32 c = pixels[iy * iw + ix];
                bool transparent = (c.a / 255f) < alphaThreshold;

                int x = offX + gx;
                int y = offY + gy;

                if (!transparent)
                {
                    LaserColor t = NearestLaserColor(c);
                    occ[x, y] = true;
                    type[x, y] = t;
                    col[x, y] = FillColorForType(t);
                }
                else
                {
                    if (!fillTransparent) continue;

                    LaserColor t = regionFill ? GetChunkColor(x, y)
                                              : (randomFillType ? (LaserColor)UnityEngine.Random.Range(0, 4) : fillType);

                    occ[x, y] = true;
                    type[x, y] = t;
                    col[x, y] = FillColorForType(t);
                }
            }
        }

        if (fillTransparent)
            FillEmptyCellsWithFiller();

        RecountTypes();
    }

    void FillWholeGridWithFiller()
    {
        for (int y = 0; y < gridH; y++)
        {
            for (int x = 0; x < gridW; x++)
            {
                LaserColor t = regionFill ? GetChunkColor(x, y)
                                          : (randomFillType ? (LaserColor)UnityEngine.Random.Range(0, 4) : fillType);

                occ[x, y] = true;
                type[x, y] = t;
                col[x, y] = FillColorForType(t);
            }
        }
    }

    void FillEmptyCellsWithFiller()
    {
        for (int y = 0; y < gridH; y++)
        {
            for (int x = 0; x < gridW; x++)
            {
                if (occ[x, y]) continue;

                LaserColor t = regionFill ? GetChunkColor(x, y)
                                          : (randomFillType ? (LaserColor)UnityEngine.Random.Range(0, 4) : fillType);

                occ[x, y] = true;
                type[x, y] = t;
                col[x, y] = FillColorForType(t);
            }
        }
    }

    Color32 FillColorForType(LaserColor t)
    {
        return t switch
        {
            LaserColor.Red => fillRed,
            LaserColor.Green => fillGreen,
            LaserColor.Blue => fillBlue,
            LaserColor.Yellow => fillYellow,
            _ => fillFallback
        };
    }

    // --- gravity ---
    void StepSand()
    {
        for (int y = 1; y < gridH; y++)
        {
            if (randomizeXEachStep)
            {
                int start = UnityEngine.Random.Range(0, gridW);
                for (int k = 0; k < gridW; k++)
                    TryFall((start + k) % gridW, y);
            }
            else
            {
                for (int x = 0; x < gridW; x++)
                    TryFall(x, y);
            }
        }
    }

    void TryFall(int x, int y)
    {
        if (!occ[x, y]) return;

        int below = y - 1;
        if (below < 0) return;

        if (!occ[x, below])
        {
            MoveCell(x, y, x, below);
            return;
        }

        if (UnityEngine.Random.value > diagonalSlideChance)
            return;

        int xL = x - 1;
        int xR = x + 1;
        bool leftFirst = UnityEngine.Random.value < 0.5f;

        if (leftFirst)
        {
            if (xL >= 0 && !occ[xL, below]) { MoveCell(x, y, xL, below); return; }
            if (xR < gridW && !occ[xR, below]) { MoveCell(x, y, xR, below); return; }
        }
        else
        {
            if (xR < gridW && !occ[xR, below]) { MoveCell(x, y, xR, below); return; }
            if (xL >= 0 && !occ[xL, below]) { MoveCell(x, y, xL, below); return; }
        }

        if (!allowSidewaysFlow) return;

        if (leftFirst)
        {
            if (xL >= 0 && !occ[xL, y]) { MoveCell(x, y, xL, y); return; }
            if (xR < gridW && !occ[xR, y]) { MoveCell(x, y, xR, y); return; }
        }
        else
        {
            if (xR < gridW && !occ[xR, y]) { MoveCell(x, y, xR, y); return; }
            if (xL >= 0 && !occ[xL, y]) { MoveCell(x, y, xL, y); return; }
        }
    }

    void MoveCell(int fx, int fy, int tx, int ty)
    {
        occ[tx, ty] = true;
        col[tx, ty] = col[fx, fy];
        type[tx, ty] = type[fx, fy];

        occ[fx, fy] = false;
        col[fx, fy] = default;
        type[fx, fy] = default;
    }

    // --- Laser ray helpers ---
    public bool TryGetFirstCellAlongRay(Vector2 origin, Vector2 dir, float maxDist,
                                        out int hitX, out int hitY, out Vector2 hitWorldCenter)
    {
        hitX = hitY = -1;
        hitWorldCenter = default;

        float step = Mathf.Min(cellSizeX, cellSizeY) * 0.4f;
        int samples = Mathf.CeilToInt(maxDist / step);

        for (int i = 0; i <= samples; i++)
        {
            Vector2 p = origin + dir * (i * step);

            int x = Mathf.FloorToInt((p.x - containerMin.x) / cellSizeX);
            int y = Mathf.FloorToInt((p.y - containerMin.y) / cellSizeY);

            if (x < 0 || x >= gridW || y < 0 || y >= gridH) continue;

            if (occ[x, y])
            {
                hitX = x;
                hitY = y;
                hitWorldCenter = GridToWorld(x, y);
                return true;
            }
        }

        return false;
    }

    // ✅ Piercing method
    public bool TryGetPiercingHitAlongRay(
        Vector2 origin,
        Vector2 dir,
        float maxDist,
        LaserColor laserColor,
        int pierceSandLayers,
        out int firstX, out int firstY, out Vector2 firstCenter,
        out bool matchFound, out int matchX, out int matchY, out Vector2 matchCenter
    )
    {
        firstX = firstY = -1;
        firstCenter = default;

        matchFound = false;
        matchX = matchY = -1;
        matchCenter = default;

        float step = Mathf.Min(cellSizeX, cellSizeY) * 0.35f;
        int samples = Mathf.CeilToInt(maxDist / step);

        int lastCX = int.MinValue;
        int lastCY = int.MinValue;

        int layersSeen = 0;
        int maxLayers = Mathf.Max(1, pierceSandLayers);

        for (int i = 0; i <= samples; i++)
        {
            Vector2 p = origin + dir * (i * step);

            int cx = Mathf.FloorToInt((p.x - containerMin.x) / cellSizeX);
            int cy = Mathf.FloorToInt((p.y - containerMin.y) / cellSizeY);

            if (cx < 0 || cx >= gridW || cy < 0 || cy >= gridH) continue;

            if (cx == lastCX && cy == lastCY) continue;
            lastCX = cx; lastCY = cy;

            if (!occ[cx, cy]) continue;

            if (firstX == -1)
            {
                firstX = cx;
                firstY = cy;
                firstCenter = GridToWorld(cx, cy);
            }

            layersSeen++;

            if (!matchFound && type[cx, cy] == laserColor)
            {
                matchFound = true;
                matchX = cx;
                matchY = cy;
                matchCenter = GridToWorld(cx, cy);
                return true;
            }

            if (layersSeen >= maxLayers)
                return true;
        }

        return firstX != -1;
    }

    // ✅ decrement counts on clear
    public bool TryClearCellIfMatches(int x, int y, LaserColor laserColor)
    {
        if (x < 0 || x >= gridW || y < 0 || y >= gridH) return false;
        if (!occ[x, y]) return false;
        if (type[x, y] != laserColor) return false;

        DecrementCount(type[x, y]);

        occ[x, y] = false;
        col[x, y] = default;
        type[x, y] = default;
        return true;
    }

    void DecrementCount(LaserColor c)
    {
        switch (c)
        {
            case LaserColor.Red: RedCount--; break;
            case LaserColor.Green: GreenCount--; break;
            case LaserColor.Blue: BlueCount--; break;
            case LaserColor.Yellow: YellowCount--; break;
        }
    }

    Vector2 GridToWorld(int x, int y)
    {
        float wx = containerMin.x + (x + 0.5f) * cellSizeX;
        float wy = containerMin.y + (y + 0.5f) * cellSizeY;
        return new Vector2(wx, wy);
    }

    LaserColor NearestLaserColor(Color32 c)
    {
        int r = c.r, g = c.g, b = c.b;

        int dRed = Dist2(r, g, b, 255, 0, 0);
        int dGreen = Dist2(r, g, b, 0, 255, 0);
        int dBlue = Dist2(r, g, b, 0, 0, 255);
        int dYellow = Dist2(r, g, b, 255, 255, 0);

        int best = dRed;
        LaserColor bestC = LaserColor.Red;

        if (dGreen < best) { best = dGreen; bestC = LaserColor.Green; }
        if (dBlue < best) { best = dBlue; bestC = LaserColor.Blue; }
        if (dYellow < best) { best = dYellow; bestC = LaserColor.Yellow; }

        return bestC;
    }

    int Dist2(int r1, int g1, int b1, int r2, int g2, int b2)
    {
        int dr = r1 - r2;
        int dg = g1 - g2;
        int db = b1 - b2;
        return dr * dr + dg * dg + db * db;
    }

    LaserColor RandomLaserColor4(ref uint state)
    {
        state = 1664525u * state + 1013904223u;
        int v = (int)((state >> 24) & 0xFF);
        return (LaserColor)(v % 4);
    }

    LaserColor GetChunkColor(int x, int y)
    {
        int cs = Mathf.Max(1, chunkSize);
        int cx = x / cs;
        int cy = y / cs;

        uint state = (uint)chunkSeed;
        state ^= (uint)(cx * 73856093);
        state ^= (uint)(cy * 19349663);
        state ^= 0x9E3779B9u;

        return RandomLaserColor4(ref state);
    }

    void RecountTypes()
    {
        RedCount = GreenCount = BlueCount = YellowCount = 0;

        for (int y = 0; y < gridH; y++)
        {
            for (int x = 0; x < gridW; x++)
            {
                if (!occ[x, y]) continue;

                switch (type[x, y])
                {
                    case LaserColor.Red: RedCount++; break;
                    case LaserColor.Green: GreenCount++; break;
                    case LaserColor.Blue: BlueCount++; break;
                    case LaserColor.Yellow: YellowCount++; break;
                }
            }
        }
    }

    public struct ColorCounts { public int red, green, blue, yellow; }

    public ColorCounts[] GetCountsByXRegions(int regions)
    {
        var result = new ColorCounts[regions];
        int regionW = Mathf.Max(1, gridW / regions);

        for (int y = 0; y < gridH; y++)
        {
            for (int x = 0; x < gridW; x++)
            {
                if (!occ[x, y]) continue;

                int r = Mathf.Clamp(x / regionW, 0, regions - 1);

                switch (type[x, y])
                {
                    case LaserColor.Red: result[r].red++; break;
                    case LaserColor.Green: result[r].green++; break;
                    case LaserColor.Blue: result[r].blue++; break;
                    case LaserColor.Yellow: result[r].yellow++; break;
                }
            }
        }

        return result;
    }

    public LaserColor GetDominantBottomColorInXRegion(int regionIndex, int regions = 3, int scanHeight = 6)
    {
        // Defensive
        regionIndex = Mathf.Clamp(regionIndex, 0, Mathf.Max(0, regions - 1));
        regions = Mathf.Max(1, regions);
        scanHeight = Mathf.Max(1, scanHeight);

        int regionW = Mathf.Max(1, gridW / regions);
        int startX = regionIndex * regionW;
        int endX = Mathf.Min(gridW, startX + regionW);

        int maxY = Mathf.Min(gridH, scanHeight);

        int red = 0, green = 0, blue = 0, yellow = 0;

        // Scan up from the bottom (y = 0 is bottom in this grid) for the given number of rows
        for (int y = 0; y < maxY; y++)
        {
            for (int x = startX; x < endX; x++)
            {
                if (!occ[x, y]) continue;
                switch (type[x, y])
                {
                    case LaserColor.Red: red++; break;
                    case LaserColor.Green: green++; break;
                    case LaserColor.Blue: blue++; break;
                    case LaserColor.Yellow: yellow++; break;
                }
            }
        }

        // If we found nothing in the bottom scan, fall back to region totals
        if (red + green + blue + yellow == 0)
        {
            var counts = GetCountsByXRegions(regions);
            var rc = counts[Mathf.Clamp(regionIndex, 0, counts.Length - 1)];
            red = rc.red; green = rc.green; blue = rc.blue; yellow = rc.yellow;
        }

        // Choose the maximum
        if (green > red && green >= blue && green >= yellow) return LaserColor.Green;
        if (blue > red && blue >= green && blue >= yellow) return LaserColor.Blue;
        if (yellow > red && yellow >= green && yellow >= blue) return LaserColor.Yellow;
        return LaserColor.Red;
    }

    void BuildRendererPool()
    {
        if (cellPrefab == null)
        {
            Debug.LogError("SandGridSim: assign cellPrefab.");
            return;
        }

        int stride = Mathf.Max(1, renderStride);
        int rw = (gridW + stride - 1) / stride;
        int rh = (gridH + stride - 1) / stride;

        renderers = new SpriteRenderer[rw, rh];

        for (int ry = 0; ry < rh; ry++)
        {
            for (int rx = 0; rx < rw; rx++)
            {
                var go = Instantiate(cellPrefab, transform);
                var sr = go.GetComponent<SpriteRenderer>();
                renderers[rx, ry] = sr;

                Vector2 world = GridToWorld(rx * stride, ry * stride);
                go.transform.position = world;

                go.transform.localScale = new Vector3(cellSizeX * stride, cellSizeY * stride, 1f);
                sr.enabled = false;
            }
        }
    }

    void RenderGrid()
    {
        if (renderers == null) return;

        int stride = Mathf.Max(1, renderStride);
        int rw = renderers.GetLength(0);
        int rh = renderers.GetLength(1);

        for (int ry = 0; ry < rh; ry++)
        {
            for (int rx = 0; rx < rw; rx++)
            {
                int gx = rx * stride;
                int gy = ry * stride;

                bool any = false;
                Color32 c = default;

                for (int oy = 0; oy < stride && gy + oy < gridH && !any; oy++)
                {
                    for (int ox = 0; ox < stride && gx + ox < gridW; ox++)
                    {
                        if (occ[gx + ox, gy + oy])
                        {
                            any = true;
                            c = col[gx + ox, gy + oy];
                            break;
                        }
                    }
                }

                var sr = renderers[rx, ry];
                sr.enabled = any;
                if (any) sr.color = c;
            }
        }
    }

    void OnDrawGizmos()
    {
        if (!drawBoundsGizmo) return;
        if (autoFindWallsByName) AutoFindWalls();
        if (!TryComputeInnerBounds()) return;

        Gizmos.color = Color.yellow;
        Vector3 center = (containerMin + containerMax) * 0.5f;
        Vector3 size = new Vector3(containerMax.x - containerMin.x, containerMax.y - containerMin.y, 0f);
        Gizmos.DrawWireCube(center, size);
    }
}
