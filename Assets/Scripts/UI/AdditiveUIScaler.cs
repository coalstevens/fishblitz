using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(1000)]
[RequireComponent(typeof(Canvas), typeof(CanvasScaler))]
public class AdditiveUIScaler : MonoBehaviour
{
    private Canvas _canvas;
    private CanvasScaler _canvasScaler;
    private DynamicPixelPerfectCamera _pixelCamera;
    private Camera _camera;
    private float _nextDisplayCheck;
    private int _fallbackScale = 2;

    protected virtual void Awake()
    {
        _canvas = GetComponent<Canvas>();
        _canvasScaler = GetComponent<CanvasScaler>();
    }

    protected virtual void LateUpdate()
    {
        // Nested canvases inherit their root scale. World-space canvases already
        // inherit the world's pixel scale through the game camera.
        if (!_canvas.isRootCanvas || _canvas.renderMode == RenderMode.WorldSpace)
            return;

        if (Time.unscaledTime >= _nextDisplayCheck)
        {
            _nextDisplayCheck = Time.unscaledTime + 0.5f;
            if (_pixelCamera == null)
            {
                _camera = Camera.main;
                if (_camera != null)
                    _camera.TryGetComponent(out _pixelCamera);
            }

            // Standalone menus may not have a gameplay camera yet.
            if (_pixelCamera == null)
                _fallbackScale = DisplayPixelScale.ResolveCurrentDisplay();
        }

        if (_canvas.renderMode == RenderMode.ScreenSpaceCamera && _pixelCamera != null)
            _canvas.worldCamera = _camera;

        int scale = _pixelCamera != null ? _pixelCamera.ScaleFactor : _fallbackScale;
        _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        _canvasScaler.scaleFactor = scale;
        // Apply immediately, regardless of CanvasScaler's own update order.
        _canvas.scaleFactor = scale;
    }
}
