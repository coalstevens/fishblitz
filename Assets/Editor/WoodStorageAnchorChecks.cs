using UnityEditor;

public static class WoodStorageAnchorChecks
{
    [MenuItem("Tools/World Objects/Run Wood Storage Anchor Checks")]
    public static void Run() => WorldObjectAnchorChecks.RunFor("FirewoodPile", "WoodRackSmall", "WoodRackMedium");
}
