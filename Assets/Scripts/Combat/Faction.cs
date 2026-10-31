public enum Faction
{
    Neutral,
    Friendly,
    Enemy
}

public static class Factions
{
    /// <summary>
    /// Any two different factions are hostile. Neutral is therefore hostile to both
    /// Friendly and Enemy, but two Neutral things leave each other alone.
    /// </summary>
    public static bool AreHostile(Faction attacker, Faction defender) => attacker != defender;
}
