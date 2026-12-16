using UnityEditor;

public static class WoodStoveAnchorChecks
{
    [MenuItem("Tools/World Objects/Run WoodStove Anchor Checks")]
    public static void Run() => WorldObjectAnchorChecks.RunFor("WoodStove");
}
