using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[ExecuteAlways]
public class LaserRackLayout : MonoBehaviour
{
    public float spacing = 1.5f;
    public bool onlyLayoutLasersWithIdentity = true;

    void OnEnable() => Layout();
    void Start() => Layout();

    [ContextMenu("Layout Now")]
    public void Layout()
    {
        // If this transform contains row containers (TopSlots/MidSlots/BotSlots),
        // layout each row independently so columns line up vertically.
        bool hasSlotsContainers = false;
        for (int i = 0; i < transform.childCount; i++)
        {
            if (transform.GetChild(i).name.EndsWith("Slots", StringComparison.OrdinalIgnoreCase))
            {
                hasSlotsContainers = true;
                break;
            }
        }

        if (hasSlotsContainers)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                var row = transform.GetChild(i);
                if (!row.name.EndsWith("Slots", StringComparison.OrdinalIgnoreCase)) continue;
                LayoutRow(row);
            }
        }
        else
        {
            // No slot rows found — fall back to laying out direct children (legacy behavior)
            LayoutRow(transform);
        }
    }

    void LayoutRow(Transform rowParent)
    {
        // Collect slot children to layout (respect onlyLayoutLasersWithIdentity).
        var slots = new List<Transform>();
        for (int j = 0; j < rowParent.childCount; j++)
        {
            var child = rowParent.GetChild(j);
            if (onlyLayoutLasersWithIdentity)
            {
                if (child.GetComponentInChildren<LaserIdentity>(true) == null)
                    continue;
            }
            slots.Add(child);
        }

        if (slots.Count == 0) return;

        // Sort by numeric suffix if names are like "Slot0","Slot1", otherwise fall back to name order.
        slots.Sort((a, b) => ExtractTrailingNumber(a.name).CompareTo(ExtractTrailingNumber(b.name)));

        float startX = -spacing * (slots.Count - 1) / 2f;

        for (int k = 0; k < slots.Count; k++)
        {
            var child = slots[k];

            // preserve Y and Z, only set X
            if (child is RectTransform rt)
            {
                var p = rt.anchoredPosition;
                rt.anchoredPosition = new Vector2(startX + k * spacing, p.y);
            }
            else
            {
                var p = child.localPosition;
                child.localPosition = new Vector3(startX + k * spacing, p.y, p.z);
            }
        }
    }

    static int ExtractTrailingNumber(string name)
    {
        // Find last consecutive digits and parse them; returns large value if none to keep stable ordering.
        int i = name.Length - 1;
        while (i >= 0 && char.IsDigit(name[i])) i--;
        int start = i + 1;
        if (start >= name.Length) return int.MaxValue / 2;
        string num = name.Substring(start);
        if (int.TryParse(num, out int v)) return v;
        return int.MaxValue / 2;
    }
}
