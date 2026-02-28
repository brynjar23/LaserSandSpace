using UnityEngine;

public class LaserEntryActive : MonoBehaviour
{
    private Conveyor conveyor;
    private float speed;

    private bool movingToTarget = false;
    private bool onConveyor = false;

    private int mySlotIndex = -1;
    private Vector3 targetWorldPos;

    public bool IsOnConveyorOrEntering => onConveyor || movingToTarget;

    public void Begin(Conveyor conveyor, Transform entryPointUnused, float moveSpeed)
    {
        this.conveyor = conveyor;
        this.speed = moveSpeed;

        onConveyor = false;
        movingToTarget = false;
        mySlotIndex = -1;

        // Reserve a slot first
        if (conveyor == null || !conveyor.TryReserveSlot(out mySlotIndex))
            return;

        // Target is the reserved slot's current world position
        targetWorldPos = conveyor.GetSlotWorldPos(mySlotIndex);

        // Detach while moving so rack parenting doesn't affect movement
        transform.SetParent(null, worldPositionStays: true);

        SetLaserOnConveyor(false);
        movingToTarget = true;
    }

    void Update()
    {
        if (!movingToTarget) return;

        // IMPORTANT: slots move, so keep updating the target each frame
        if (conveyor != null && mySlotIndex != -1)
            targetWorldPos = conveyor.GetSlotWorldPos(mySlotIndex);

        transform.position = Vector3.MoveTowards(
            transform.position,
            targetWorldPos,
            speed * Time.deltaTime
        );

        if (Vector3.Distance(transform.position, targetWorldPos) < 0.001f)
        {
            movingToTarget = false;
            onConveyor = true;

            conveyor.AttachRiderToSlot(mySlotIndex, this);
            SetLaserOnConveyor(true);
        }
    }

    /// <summary>
    /// Called when the laser is spent (ammo 0). Frees slot and removes the laser.
    /// </summary>
    public void DespawnFromConveyor()
    {
        movingToTarget = false;

        if (conveyor != null && mySlotIndex != -1)
            conveyor.ReleaseSlot(mySlotIndex, this);

        onConveyor = false;

        var lc = GetComponentInChildren<LaserController>(true);
        if (lc != null && lc.laser != null) lc.laser.enabled = false;

        // detach from slot so we don't affect conveyor hierarchy
        transform.SetParent(null, true);

        mySlotIndex = -1;

        Destroy(gameObject);
    }



    void SetLaserOnConveyor(bool value)
    {
        var lc = GetComponentInChildren<LaserController>(true);
        if (lc != null) lc.isOnConveyor = value;
    }
}
