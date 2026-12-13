using UnityEngine;

public class WedgeBowView : MonoBehaviour
{
    [Tooltip("Draw the aim cone only as an editor selection gizmo; never create in-game renderers.")]
    [SerializeField] private bool _gizmoOnly;
    [SerializeField] private Transform _rotationPivot;
    [SerializeField] private float _wedgeRadius = 2.0f;
    [SerializeField] private float _edgeWidth = 0.05f;
    [SerializeField] private Color _wedgeColor = new Color(1f, 1f, 1f, 0.25f);
    [SerializeField] private Color _edgeColor = new Color(1f, 1f, 0.6f, 0.8f);

    private bool _wedgeVisible;
    private float _aimAngle;
    private float _currentAngleDegrees;
    private GameObject _wedgeRoot;
    private LineRenderer _edgeLeft;
    private LineRenderer _edgeRight;
    private MeshFilter _meshFilter;
    private MeshRenderer _meshRenderer;
    private Mesh _wedgeMesh;
    private readonly System.Collections.Generic.List<Material> _materials = new();

    private void Awake()
    {
        CreateWedgeUI();
        HideWedge();
    }

    private void CreateWedgeUI()
    {
        if (_gizmoOnly || _wedgeRoot != null) return;

        _wedgeRoot = new GameObject("WedgeUI");
        _wedgeRoot.transform.SetParent(transform, false);

        // Create mesh for fill
        GameObject meshObj = new GameObject("WedgeFill");
        meshObj.transform.SetParent(_wedgeRoot.transform, false);
        _meshFilter = meshObj.AddComponent<MeshFilter>();
        _meshRenderer = meshObj.AddComponent<MeshRenderer>();
        _wedgeMesh = new Mesh();
        _meshFilter.mesh = _wedgeMesh;
        _meshRenderer.sortingLayerName = "UI";
        _meshRenderer.sortingOrder = 1000;

        // Temp unlit material
        Material mat = new Material(Shader.Find("Sprites/Default"));
        mat.color = _wedgeColor;
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.renderQueue = 3000;
        _meshRenderer.sharedMaterial = mat;
        _materials.Add(mat);

        // Create edge lines
        GameObject leftEdge = new GameObject("EdgeLeft");
        leftEdge.transform.SetParent(_wedgeRoot.transform, false);
        _edgeLeft = leftEdge.AddComponent<LineRenderer>();
        SetupLineRenderer(_edgeLeft);

        GameObject rightEdge = new GameObject("EdgeRight");
        rightEdge.transform.SetParent(_wedgeRoot.transform, false);
        _edgeRight = rightEdge.AddComponent<LineRenderer>();
        SetupLineRenderer(_edgeRight);
    }

    private void SetupLineRenderer(LineRenderer lr)
    {
        lr.useWorldSpace = false;
        lr.startWidth = _edgeWidth;
        lr.endWidth = _edgeWidth;
        lr.positionCount = 2;
        lr.sortingLayerName = "UI";
        lr.sortingOrder = 1001;
        Material mat = new Material(Shader.Find("Sprites/Default"));
        mat.color = _edgeColor;
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.renderQueue = 3000;
        lr.sharedMaterial = mat;
        _materials.Add(mat);
    }

    public void ShowWedge()
    {
        _wedgeVisible = true;
        if (_gizmoOnly) return;
        if (_wedgeRoot == null) CreateWedgeUI();
        _wedgeRoot.SetActive(true);
    }

    public void HideWedge()
    {
        _wedgeVisible = false;
        if (_wedgeRoot != null)
            _wedgeRoot.SetActive(false);
    }

    private void OnDisable() => HideWedge();

    public void SetAim(Vector2 worldPoint)
    {
        Vector2 origin = _rotationPivot != null ? (Vector2)_rotationPivot.position : (Vector2)transform.position;
        Vector2 direction = worldPoint - origin;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        _aimAngle = angle;
        if (_rotationPivot != null)
            _rotationPivot.rotation = Quaternion.Euler(0f, 0f, angle);
        if (_wedgeRoot != null)
            _wedgeRoot.transform.rotation = Quaternion.Euler(0f, 0f, angle);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!_gizmoOnly || !_wedgeVisible || !isActiveAndEnabled) return;
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color previousColor = Gizmos.color;
        Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, 0f, _aimAngle), transform.lossyScale);
        Gizmos.color = _edgeColor;
        float halfAngle = _currentAngleDegrees * 0.5f;
        int segments = Mathf.Max(8, Mathf.RoundToInt(_currentAngleDegrees / 5f));
        Vector3 previous = Quaternion.Euler(0f, 0f, -halfAngle) * Vector3.right * _wedgeRadius;
        Gizmos.DrawLine(Vector3.zero, previous);
        for (int i = 1; i <= segments; i++)
        {
            float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments);
            Vector3 point = Quaternion.Euler(0f, 0f, angle) * Vector3.right * _wedgeRadius;
            Gizmos.DrawLine(previous, point);
            previous = point;
        }
        Gizmos.DrawLine(Vector3.zero, previous);
        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }
#endif

    private void OnDestroy()
    {
        if (_wedgeMesh != null)
            Destroy(_wedgeMesh);
        foreach (Material material in _materials)
            Destroy(material);
    }

    public void UpdateWedge(float currentAngleDegrees)
    {
        _currentAngleDegrees = currentAngleDegrees;
        if (_wedgeRoot == null || !_wedgeRoot.activeSelf) return;
        if (_wedgeMesh == null) return;

        float halfAngle = currentAngleDegrees * 0.5f;
        int segments = Mathf.Max(8, Mathf.RoundToInt(currentAngleDegrees / 5f));
        Vector3[] vertices = new Vector3[segments + 2];
        int[] triangles = new int[segments * 3];
        vertices[0] = Vector3.zero;

        for (int i = 0; i <= segments; i++)
        {
            float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments) * Mathf.Deg2Rad;
            float x = Mathf.Cos(angle) * _wedgeRadius;
            float y = Mathf.Sin(angle) * _wedgeRadius;
            vertices[i + 1] = new Vector3(x, y, 0f);
        }

        for (int i = 0; i < segments; i++)
        {
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = i + 1;
            triangles[i * 3 + 2] = i + 2;
        }

        _wedgeMesh.Clear();
        _wedgeMesh.vertices = vertices;
        _wedgeMesh.triangles = triangles;
        _wedgeMesh.RecalculateBounds();

        Vector3 leftDir = Quaternion.Euler(0, 0, -halfAngle) * Vector3.right;
        Vector3 rightDir = Quaternion.Euler(0, 0, halfAngle) * Vector3.right;
        _edgeLeft.SetPosition(0, Vector3.zero);
        _edgeLeft.SetPosition(1, leftDir * _wedgeRadius);
        _edgeRight.SetPosition(0, Vector3.zero);
        _edgeRight.SetPosition(1, rightDir * _wedgeRadius);
    }
}
