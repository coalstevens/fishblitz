using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Small bounded visibility graph: optional authored links plus local stepping points.
/// Every segment is swept with the actor footprint; this is not general world pathfinding.
/// </summary>
public sealed class EnemyTacticalNavigation
{
    private readonly List<Vector2> _points = new();
    private readonly List<EnemyFiringPosition> _authored = new();
    private readonly List<RaycastHit2D> _hits = new();
    private readonly List<float> _distance = new();
    private readonly List<int> _previous = new();
    private readonly List<bool> _visited = new();
    private readonly PhysicsScene2D _scene;
    private readonly Vector2 _bodySize;
    private readonly Vector2 _bodyOffset;
    private readonly ContactFilter2D _filter;

    public EnemyTacticalNavigation(BoxCollider2D body, LayerMask obstacles)
    {
        _scene = body.gameObject.scene.GetPhysicsScene2D();
        // Don't inflate: a padded footprint can start inside cover while the real body is merely touching it.
        _bodySize = body.bounds.size;
        _bodyOffset = (Vector2)body.bounds.center - (Vector2)body.attachedRigidbody.position;
        _filter = new ContactFilter2D();
        _filter.SetLayerMask(obstacles);
        _filter.useTriggers = false;
    }

    public bool CanTravel(Vector2 from, Vector2 to)
    {
        Vector2 delta = to - from;
        if (delta.sqrMagnitude < 0.0001f)
            return true;
        _hits.Clear();
        _scene.BoxCast(from + _bodyOffset, _bodySize, 0f, delta.normalized, delta.magnitude, _filter, _hits);
        return _hits.Count == 0;
    }

    public bool TryPlan(Vector2 origin, Vector2 home, float leash, System.Func<Vector2, float, float> score,
        List<Vector2> route)
    {
        route.Clear();
        _points.Clear();
        _authored.Clear();
        Add(origin, null);
        // Local samples enable immediate use in existing scenes without authoring a route graph.
        for (int ring = 1; ring <= 3; ring++)
            for (int i = 0; i < 12; i++)
            {
                float angle = i * Mathf.PI / 6f;
                Vector2 point = origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (ring * 2f);
                if (Vector2.Distance(point, home) <= leash)
                    Add(point, null);
            }
        foreach (EnemyFiringPosition point in EnemyFiringPosition.All)
            if (point != null && point.gameObject.scene.GetPhysicsScene2D() == _scene
                && Vector2.Distance(point.Position, home) <= leash)
                Add(point.Position, point);

        _distance.Clear();
        _previous.Clear();
        _visited.Clear();
        for (int i = 0; i < _points.Count; i++)
        {
            _distance.Add(i == 0 ? 0f : float.PositiveInfinity);
            _previous.Add(-1);
            _visited.Add(false);
        }

        for (int pass = 0; pass < _points.Count; pass++)
        {
            int current = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < _points.Count; i++)
                if (!_visited[i] && _distance[i] < nearest)
                {
                    nearest = _distance[i];
                    current = i;
                }
            if (current < 0)
                break;
            _visited[current] = true;
            for (int next = 1; next < _points.Count; next++)
            {
                if (_visited[next])
                    continue;
                float length = Vector2.Distance(_points[current], _points[next]);
                if (_distance[current] + length >= _distance[next] || !Connected(current, next, length)
                    || !CanTravel(_points[current], _points[next]))
                    continue;
                _distance[next] = _distance[current] + length;
                _previous[next] = current;
            }
        }

        int best = 0;
        float bestScore = score(origin, 0f) + 0.8f; // Hysteresis: staying put is a valid decision.
        for (int i = 1; i < _points.Count; i++)
        {
            if (float.IsPositiveInfinity(_distance[i]))
                continue;
            float value = score(_points[i], _distance[i]);
            if (value > bestScore)
            {
                bestScore = value;
                best = i;
            }
        }
        if (best == 0)
            return false;
        for (int i = best; i > 0; i = _previous[i])
            route.Add(_points[i]);
        route.Reverse();
        return true;
    }

    /// <summary>Bounded A* across the encounter, not just the six-unit local firing samples.</summary>
    public bool TryPlanFlank(Vector2 origin, Vector2 home, float leash, Vector2 target, Vector2 goal,
        float clearance, float detour, List<Vector2> route)
    {
        route.Clear();
        if (Vector2.Distance(origin, goal) < 0.5f || Vector2.Distance(home, goal) > leash)
            return false;
        const float step = 2f;
        Vector2 min = Vector2.Min(origin, goal) - Vector2.one * detour;
        Vector2 max = Vector2.Max(origin, goal) + Vector2.one * detour;
        var open = new List<Vector2Int> { Vector2Int.zero };
        var closed = new HashSet<Vector2Int>();
        var costs = new Dictionary<Vector2Int, float> { [Vector2Int.zero] = 0f };
        var parents = new Dictionary<Vector2Int, Vector2Int>();
        // Bound query work even in an unreachable or enormous encounter.
        for (int expanded = 0; open.Count > 0 && expanded < 2048; expanded++)
        {
            int best = 0;
            float bestCost = float.PositiveInfinity;
            for (int i = 0; i < open.Count; i++)
            {
                float estimate = costs[open[i]] + Vector2.Distance(origin + (Vector2)open[i] * step, goal);
                if (estimate < bestCost) { bestCost = estimate; best = i; }
            }
            Vector2Int current = open[best];
            open.RemoveAt(best);
            closed.Add(current);
            Vector2 position = origin + (Vector2)current * step;
            bool nearGoal = Vector2.Distance(position, goal) <= step * 1.5f;
            bool exactGoal = nearGoal && ClearsTarget(position, goal, target, clearance) && CanTravel(position, goal);
            // A wall/cover may occupy the ideal point. A nearby reachable far-side point is still useful.
            bool farSide = nearGoal && current != Vector2Int.zero
                && Vector2.Dot(position - target, (goal - target).normalized) >= Vector2.Distance(goal, target) * 0.8f;
            if (exactGoal || farSide)
            {
                if (exactGoal) route.Add(goal);
                for (Vector2Int node = current; node != Vector2Int.zero; node = parents[node])
                    route.Add(origin + (Vector2)node * step);
                route.Reverse();
                return true;
            }
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    if (x == 0 && y == 0) continue;
                    Vector2Int next = current + new Vector2Int(x, y);
                    if (closed.Contains(next)) continue;
                    Vector2 point = origin + (Vector2)next * step;
                    if (point.x < min.x || point.x > max.x || point.y < min.y || point.y > max.y
                        || Vector2.Distance(point, home) > leash)
                        continue;
                    float cost = costs[current] + Vector2.Distance(position, point);
                    if (costs.TryGetValue(next, out float previous) && cost >= previous) continue;
                    if (!ClearsTarget(position, point, target, clearance) || !CanTravel(position, point)) continue;
                    parents[next] = current;
                    costs[next] = cost;
                    if (!open.Contains(next)) open.Add(next);
                }
        }
        return false;
    }

    private static bool ClearsTarget(Vector2 from, Vector2 to, Vector2 target, float clearance)
    {
        Vector2 segment = to - from;
        float t = segment.sqrMagnitude > 0.0001f
            ? Mathf.Clamp01(Vector2.Dot(target - from, segment) / segment.sqrMagnitude) : 0f;
        // If already crowded, allow escape, but never route through the player to get behind them.
        float radius = Mathf.Min(clearance, Vector2.Distance(from, target));
        return Vector2.Distance(from + segment * t, target) >= radius - 0.001f;
    }

    private void Add(Vector2 point, EnemyFiringPosition authored)
    {
        _points.Add(point);
        _authored.Add(authored);
    }

    private bool Connected(int from, int to, float length)
    {
        if (_authored[from] == null || _authored[to] == null)
            return length <= 4.1f;
        foreach (EnemyFiringPosition connection in _authored[from].Connections)
            if (connection == _authored[to])
                return true;
        return false;
    }
}
