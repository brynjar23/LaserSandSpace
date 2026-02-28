using UnityEngine;

[ExecuteAlways]
public class LaserRackSlotsAuto : MonoBehaviour
{
    public int columns = 3; // Left, Mid, Right
    public int rows = 3;    // Top, Mid, Bottom

    public float colSpacing = 1.6f;
    public float rowSpacing = 1.4f;

    public string topName = "TopSlots";
    public string midName = "MidSlots";
    public string botName = "BotSlots";

    public Transform topParent { get; private set; }
    public Transform midParent { get; private set; }
    public Transform botParent { get; private set; }

    [ContextMenu("Rebuild Slots")]
    public void RebuildSlots()
    {
        topParent = GetOrCreate(topName);
        midParent = GetOrCreate(midName);
        botParent = GetOrCreate(botName);

        BuildRow(topParent, +rowSpacing);
        BuildRow(midParent, 0f);
        BuildRow(botParent, -rowSpacing);
    }

    void OnEnable() => RebuildSlots();

    Transform GetOrCreate(string name)
    {
        var t = transform.Find(name);
        if (t != null) return t;

        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        return go.transform;
    }

    void BuildRow(Transform rowParent, float y)
    {
        // Ensure exactly columns children named Slot0..Slot2
        for (int i = rowParent.childCount - 1; i >= 0; i--)
        {
            // keep existing, but we’ll reposition/rename if needed
        }

        for (int i = 0; i < columns; i++)
        {
            Transform s = rowParent.Find("Slot" + i);
            if (s == null)
            {
                var go = new GameObject("Slot" + i);
                s = go.transform;
                s.SetParent(rowParent, false);
            }

            float x = (i - (columns - 1) / 2f) * colSpacing; // -1,0,+1 spacing
            s.localPosition = new Vector3(x, y, 0f);
            s.localRotation = Quaternion.identity;
        }
    }
}
