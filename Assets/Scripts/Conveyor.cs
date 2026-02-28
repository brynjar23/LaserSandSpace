using UnityEngine;

public class Conveyor : MonoBehaviour
{
    [Header("Belt bounds (world X)")]
    public float leftX = -2.5f;
    public float rightX = 2.5f;

    [Header("Movement (world units/sec)")]
    public float speed = 1.5f;

    [Header("Belt segments (Transforms that move)")]
    public Transform[] slots; // Slot0..Slot4 (these MOVE)

    [Header("Auto layout")]
    public bool autoLayoutSlotsOnStart = true;

    private LaserEntryActive[] slotOwners;
    private bool[] slotReserved;

    void Awake()
    {
        slotOwners = new LaserEntryActive[slots.Length];
        slotReserved = new bool[slots.Length];
    }

    void Start()
    {
        if (autoLayoutSlotsOnStart)
            LayoutSlotsEvenly();
    }

    void LayoutSlotsEvenly()
    {
        if (slots == null || slots.Length == 0) return;

        // Compute left/right in the conveyor's local space so we set slot.localPosition.
        // This avoids mixing world/local placement and prevents overlap when the conveyor (parent)
        // has transforms applied or when slots are children of this GameObject.
        Vector3 worldLeft = new Vector3(leftX, transform.position.y, transform.position.z);
        Vector3 worldRight = new Vector3(rightX, transform.position.y, transform.position.z);

        float leftLocalX = transform.InverseTransformPoint(worldLeft).x;
        float rightLocalX = transform.InverseTransformPoint(worldRight).x;

        float segLenLocal = (rightLocalX - leftLocalX) / slots.Length;

        for (int i = 0; i < slots.Length; i++)
        {
            // Keep each slot's local Y/Z, only set local X
            var s = slots[i];
            if (s == null) continue;

            Vector3 lp = s.localPosition;
            lp.x = leftLocalX + (i + 0.5f) * segLenLocal; // center of segment i in local space
            s.localPosition = lp;
        }
    }

    public int Capacity => slots.Length;

    public int OccupiedOrReservedCount
    {
        get
        {
            int c = 0;
            for (int i = 0; i < slots.Length; i++)
                if (slotOwners[i] != null || slotReserved[i]) c++;
            return c;
        }
    }

    public bool TryReserveSlot(out int slotIndex)
    {
        slotIndex = -1;

        for (int i = 0; i < slots.Length; i++)
        {
            if (slotOwners[i] == null && !slotReserved[i])
            {
                slotReserved[i] = true;
                slotIndex = i;
                return true;
            }
        }

        return false;
    }

    public Vector3 GetSlotWorldPos(int slotIndex)
    {
        return slots[slotIndex].position;
    }

    public void AttachRiderToSlot(int slotIndex, LaserEntryActive rider)
    {
        if (slotIndex < 0 || slotIndex >= slots.Length) return;
        if (!slotReserved[slotIndex]) return;
        if (slotOwners[slotIndex] != null) return;

        slotReserved[slotIndex] = false;
        slotOwners[slotIndex] = rider;

        rider.transform.SetParent(slots[slotIndex], worldPositionStays: true);
        rider.transform.localPosition = Vector3.zero;
        rider.transform.localRotation = Quaternion.identity;
    }

    public void ReleaseSlot(int slotIndex, LaserEntryActive rider)
    {
        if (slotIndex < 0 || slotIndex >= slots.Length) return;

        if (slotOwners[slotIndex] == rider)
            slotOwners[slotIndex] = null;

        slotReserved[slotIndex] = false;
    }

    void Update()
    {
        float dx = speed * Time.deltaTime;

        for (int i = 0; i < slots.Length; i++)
        {
            Transform s = slots[i];

            // Move slots in world space for consistent wrapping against world left/right bounds.
            Vector3 p = s.position;
            p.x += dx;

            if (p.x > rightX)
                p.x = leftX;

            s.position = p;
        }
    }
}
