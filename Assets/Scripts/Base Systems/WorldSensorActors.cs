using UnityEngine;

/// <summary>Only a player's solid character body activates player-only world sensors.</summary>
public static class WorldSensorActors
{
    public static bool IsPlayerBody(Collider2D collider)
    {
        if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy
            || collider.isTrigger || collider.gameObject.layer != LayerMask.NameToLayer("Characters"))
            return false;
        Transform actor = collider.attachedRigidbody != null
            ? collider.attachedRigidbody.transform : collider.transform.root;
        return actor.CompareTag("Player");
    }
}
