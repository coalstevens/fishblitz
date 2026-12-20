using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Reusable visual-only fish. Never creates or transfers a carried record.</summary>
public sealed class FishingCatchView : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _fish;

    private void Awake() => Assert.IsNotNull(_fish);

    public void Show(Sprite sprite, Vector3 position)
    {
        _fish.sprite = sprite;
        _fish.transform.SetPositionAndRotation(position, Quaternion.identity);
        _fish.transform.localScale = Vector3.one;
        gameObject.SetActive(true);
    }

    public void Render(Vector3 position, Transform destination)
    {
        _fish.transform.SetPositionAndRotation(position, destination.rotation);
        // Fishing is a unit-scale sibling of the mirrored character art, not a child of it.
        _fish.transform.localScale = destination.lossyScale;
    }

    public void Hide()
    {
        gameObject.SetActive(false);
        _fish.sprite = null;
    }
}
