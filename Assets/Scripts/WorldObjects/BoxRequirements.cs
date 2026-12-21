using UnityEngine;

/// <summary>Recipe accounting derives entirely from existing deposited records; no separate saved counters.</summary>
public static class BoxRequirements
{
    public static int Count(WeightyObjectStack contents, WeightyObjectType type)
    {
        int count = 0;
        foreach (var item in contents.StoredObjects) if (item.Type == type) count++;
        return count;
    }

    public static bool CanAccept(BoxData data, WeightyObjectStack contents, StoredWeightyObject item)
    {
        if (data == null || !data.IsValid(out _) || item == null || item.Type == null
            || item.Record == null || string.IsNullOrEmpty(item.Record.PersistentID)) return false;
        foreach (var stored in contents.StoredObjects)
            if (stored.Record != null && stored.Record.PersistentID == item.Record.PersistentID) return false;
        foreach (var request in data.RequiredObjects)
            if (request.Type == item.Type) return Count(contents, item.Type) < request.Quantity;
        return false;
    }

    public static bool IsComplete(BoxData data, WeightyObjectStack contents)
    {
        if (data == null || !data.IsValid(out _)) return false;
        foreach (var request in data.RequiredObjects)
            if (Count(contents, request.Type) < request.Quantity) return false;
        return true;
    }
}
