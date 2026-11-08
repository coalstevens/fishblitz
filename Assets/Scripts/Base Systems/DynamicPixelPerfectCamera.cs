using UnityEngine;

[RequireComponent(typeof(Camera))]
public class DynamicPixelPerfectCamera : MonoBehaviour
{
    [Header("Pixel Perfect")]
    [SerializeField, Min(1f)] private float pixelsPerUnit = 32f;
    [SerializeField, Min(1)] private int scaleFactor = 2;

    [Header("Automatic Display Scaling")]
    [Tooltip("Artwork scale at the reference display density/resolution.")]
    [SerializeField, Min(1)] private int referenceScale = 2;
    [SerializeField, Min(1f)] private float referenceDpi = 122f;
    [Tooltip("Full display height used only when DPI is unavailable. Never the window height.")]
    [SerializeField, Min(1)] private int referenceDisplayHeight = 1440;
    [SerializeField, Min(1)] private int maximumScale = 8;

    private Transform _tracked;
    public float PixelsPerUnit => pixelsPerUnit;
    public int ScaleFactor => scaleFactor;

    private Camera _camera;
    private Collider2D _worldCollider;
    private float _nextDisplayCheck;

    private void Awake()
    {
        _camera = GetComponent<Camera>();
        UpdateDisplayScale();
        UpdateOrthoSize();
    }

    private void Start()
    {
        _tracked = GameObject.FindGameObjectWithTag("Player")?.transform;

        GameObject worldObj = GameObject.FindGameObjectWithTag("World");
        if (worldObj != null)
            _worldCollider = worldObj.GetComponent<Collider2D>();
    }

    private void LateUpdate()
    {
        // Bootstrap/scene loading may create or replace the player after Start.
        if (_tracked == null)
            _tracked = GameObject.FindGameObjectWithTag("Player")?.transform;

        if (_tracked != null)
        {
            Vector3 targetPos = new Vector3(_tracked.position.x, _tracked.position.y, transform.position.z);

            if (_worldCollider != null)
            {
                Bounds b = _worldCollider.bounds;
                float vertExtent = _camera.orthographicSize;
                float horzExtent = vertExtent * _camera.aspect;

                // A large browser canvas can show more than the entire world on an axis.
                // Center that axis rather than passing inverted limits to Mathf.Clamp.
                targetPos.x = b.size.x <= horzExtent * 2f ? b.center.x
                    : Mathf.Clamp(targetPos.x, b.min.x + horzExtent, b.max.x - horzExtent);
                targetPos.y = b.size.y <= vertExtent * 2f ? b.center.y
                    : Mathf.Clamp(targetPos.y, b.min.y + vertExtent, b.max.y - vertExtent);
            }

            transform.position = targetPos;
        }
    }

    private void Update()
    {
        // Poll infrequently to handle monitor moves, hot-plugging, and display mode changes.
        // Only display properties select the scale; ordinary window resizing cannot change it.
        if (Time.unscaledTime >= _nextDisplayCheck)
        {
            _nextDisplayCheck = Time.unscaledTime + 0.5f;
            UpdateDisplayScale();
        }

        UpdateOrthoSize();
    }

    private void UpdateDisplayScale()
    {
        scaleFactor = DisplayPixelScale.ResolveCurrentDisplay(referenceDpi,
            referenceDisplayHeight, referenceScale, maximumScale);
    }

    private void UpdateOrthoSize()
    {
        // Do not clamp to a minimum window height: that changes artwork size in small windows.
        _camera.orthographicSize = Mathf.Max(1, Screen.height) /
            (2f * Mathf.Max(1f, pixelsPerUnit) * scaleFactor);
    }
}
