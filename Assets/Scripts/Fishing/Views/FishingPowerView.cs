using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Authored player-relative charge bar. The track defines the full bar's size and centre.</summary>
public sealed class FishingPowerView : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _track;
    [SerializeField] private SpriteRenderer _fill;

    private void Awake()
    {
        Assert.IsNotNull(_track);
        Assert.IsNotNull(_fill);
    }

    public void SetVisible(bool visible) => gameObject.SetActive(visible);

    public void Render(float power)
    {
        power = Mathf.Clamp01(power);
        Vector3 size = _track.transform.localScale;
        float height = _track.sprite.bounds.size.y * size.y;
        _fill.enabled = power > 0f;
        _fill.transform.localScale = new Vector3(
            size.x * _track.sprite.bounds.size.x / _fill.sprite.bounds.size.x,
            height * power / _fill.sprite.bounds.size.y, size.z);
        _fill.transform.localPosition = _track.transform.localPosition + Vector3.down * (height * (1f - power) * 0.5f);
    }
}
