using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Disposable local-physics checks. Never saves scenes, prefabs or campaign data.</summary>
public static class BirdLayerChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Birding/Run Layer and Detection Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run these checks outside Play Mode.");
        Scene scene = EditorSceneManager.NewPreviewScene();
        var cleanup = new List<Action>();
        try
        {
            Require(scene.GetPhysicsScene2D() != Physics2D.defaultPhysicsScene, "Checks require isolated preview physics.");
            CheckMatrix();
            var config = ScriptableObject.CreateInstance<BirdBehaviourConfig>();
            var species = ScriptableObject.CreateInstance<BirdSpeciesData>();
            species.BehaviourConfig = config;
            species.FlockableSpecies.Add(species);
            cleanup.Add(() => Object.DestroyImmediate(config));
            cleanup.Add(() => Object.DestroyImmediate(species));
            BirdBrain bird = null;
            foreach (string name in new[] { "Songbird", "Waterfowl", "Raptor" })
            {
                var candidate = PrepareBird(scene, name, species, cleanup);
                CheckPrefab(candidate);
                if (bird == null) bird = candidate;
                else candidate.transform.position = new Vector2(100f, 100f);
            }
            CheckProfiles(bird, config, scene);
            CheckSolidContacts(scene);
            CheckRegistry(bird, species, scene, cleanup);
            CheckObservationAndHits(bird, scene, cleanup);
            CheckAvoidance(scene);
            Debug.Log("Bird layer checks passed: fixed slots/matrix, three terrain tiers, state profiles and cleanup, destination-only shelter exclusion, prefab body/observation/hurtbox wiring, registry range/disable, binocular queries/outlines/lock, independent hit eligibility, trigger-safe steering.");
        }
        finally
        {
            for (int i = cleanup.Count - 1; i >= 0; i--) cleanup[i]();
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void CheckMatrix()
    {
        var names = new Dictionary<int, string>
        {
            [8] = "WorldSensors", [9] = "GroundedBird", [10] = "Tilemap", [11] = "BirdObservation",
            [12] = "Hurtbox", [13] = "Hitbox", [14] = "LowFlyingBird", [15] = "SoaringBird",
            [16] = "GroundBlocker", [17] = "LowFlightBlocker", [18] = "FlightAndShotBlocker",
            [19] = "Characters", [20] = "FlyingEnemy", [21] = "GroundEnemy"
        };
        foreach (var pair in names) Require(LayerMask.LayerToName(pair.Key) == pair.Value, $"Layer slot {pair.Key} moved.");
        foreach (int retired in new[] { 3, 6, 7, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31 })
        {
            Require(string.IsNullOrEmpty(LayerMask.LayerToName(retired)), "Retired slot was reused.");
            for (int i = 0; i < 32; i++) Require(Physics2D.GetIgnoreLayerCollision(retired, i), "Retired contact returned.");
        }
        for (int i = 0; i < 32; i++)
        {
            Require(Physics2D.GetIgnoreLayerCollision(11, i), "Observation must be query-only.");
            for (int j = 0; j < 32; j++)
                Require(Physics2D.GetIgnoreLayerCollision(i, j) == Physics2D.GetIgnoreLayerCollision(j, i), "Asymmetric matrix.");
        }
        foreach (int body in new[] { 9, 14, 15 })
        {
            Require(!Physics2D.GetIgnoreLayerCollision(body, 18), "Every altitude meets tall blockers.");
            Require(Physics2D.GetIgnoreLayerCollision(body, 16) == (body != 9), "Ground blocker tier changed.");
            Require(Physics2D.GetIgnoreLayerCollision(body, 17) == (body == 15), "Low-flight blocker tier changed.");
            Require(Physics2D.GetIgnoreLayerCollision(body, 19) == (body == 15), "Player/body altitude mismatch.");
            Require(Physics2D.GetIgnoreLayerCollision(body, 20) && Physics2D.GetIgnoreLayerCollision(body, 21),
                "Bird/enemy body contacts must retain their existing disabled policy.");
        }
        Require(!Physics2D.GetIgnoreLayerCollision(9, 9), "Grounded birds must contact one another.");
        Require(Physics2D.GetIgnoreLayerCollision(9, 14) && Physics2D.GetIgnoreLayerCollision(9, 15), "Flying birds must pass grounded bodies.");
        Require(!Physics2D.GetIgnoreLayerCollision(12, 13), "Damage channels were disconnected.");
        Require(ObstacleQuery.DefaultObstacleLayers.value == (1 << 18), "Ordinary shots must meet tall blockers, including arena walls.");
    }

    private static BirdBrain PrepareBird(Scene scene, string name, BirdSpeciesData species, List<Action> cleanup)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/Birds/{name}.prefab");
        Require(prefab != null, $"Missing bird prefab: {name}");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        var bird = go.GetComponent<BirdBrain>();
        bird.SpeciesData = species;
        bird.InstanceData = new BirdBrain.BirdInstanceData();
        Invoke(bird, "Awake");
        Invoke(go.GetComponent<BirdContactProfile>(), "Awake");
        var tracker = go.GetComponentInChildren<NearbyBirdTracker>();
        Invoke(tracker, "Awake");
        Set(bird, "_nearbyBirdsTracker", tracker);
        Invoke(go.GetComponentInChildren<BirdObservation>(), "Awake");
        Invoke(go.GetComponent<EnemyHealth>(), "OnEnable");
        Invoke(go.GetComponent<BirdHitEligibility>(), "Awake");
        Invoke(go.GetComponentInChildren<Hurtbox>(), "Awake");
        Invoke(bird, "OnEnable");
        cleanup.Add(() => { Set(bird, "_birdState", null); Invoke(bird, "OnDisable"); });
        return bird;
    }

    private static void CheckPrefab(BirdBrain bird)
    {
        var root = bird.gameObject;
        var body = root.GetComponent<CircleCollider2D>();
        var observation = root.GetComponentInChildren<BirdObservation>();
        var hurtbox = root.GetComponentInChildren<Hurtbox>();
        Require(root.GetComponent<BirdContactProfile>() != null && root.GetComponent<EnemyHealth>() != null
            && root.GetComponent<BirdHitEligibility>() != null, "Missing bird profile/health/policy.");
        Require(root.GetComponentInChildren<FactionMember>() == null, "Birds must not enter hostile acquisition registry.");
        Require(body != null && !body.isTrigger && root.layer == 14, "Bird needs one low-flight solid root.");
        Require(observation != null && observation.gameObject.layer == 11 && observation.GetComponent<Collider2D>().isTrigger,
            "Missing independent observation shape.");
        Require(hurtbox != null && hurtbox.gameObject.layer == 12 && hurtbox.GetComponent<Collider2D>().isTrigger,
            "Missing independent hurtbox shape.");
        Physics2D.SyncTransforms();
        Require(Vector3.Distance(body.bounds.center, observation.GetComponent<Collider2D>().bounds.center) < 0.001f
            && Vector3.Distance(body.bounds.size, observation.GetComponent<Collider2D>().bounds.size) < 0.001f,
            "Observation geometry must match the authored bird body.");
        Require(Vector3.Distance(body.bounds.size, hurtbox.GetComponent<Collider2D>().bounds.size) < 0.001f, "Hurtbox geometry drifted.");
        Require(!root.GetComponentInChildren<NearbyBirdTracker>().Range.enabled, "Flock range must not create trigger contacts.");
        var rb = root.GetComponent<Rigidbody2D>();
        Require(rb.includeLayers == 0 && rb.excludeLayers == 0, "Rigidbody overrides would leak to observation/damage.");
    }

    private static void CheckProfiles(BirdBrain bird, BirdBehaviourConfig config, Scene scene)
    {
        var contacts = bird.GetComponent<BirdContactProfile>();
        var observation = bird.GetComponentInChildren<BirdObservation>().GetComponent<Collider2D>();
        var hurtbox = bird.GetComponentInChildren<Hurtbox>().GetComponent<Collider2D>();
        var states = new (BirdBrain.IBirdState state, BirdContactProfile.Bands band, int layer, bool solid)[]
        {
            (new BirdBrain.GroundedState(), BirdContactProfile.Bands.Grounded, 9, true),
            (new BirdBrain.LowFlyingState(), BirdContactProfile.Bands.LowFlight, 14, true),
            (new BirdBrain.HighFlyingState(), BirdContactProfile.Bands.Soaring, 15, true),
            (new BirdBrain.HighLandingState(), BirdContactProfile.Bands.Soaring, 15, true),
            (new BirdBrain.LandingState(), BirdContactProfile.Bands.LowFlight, 14, true),
            (new BirdBrain.PerchedState(), BirdContactProfile.Bands.Perched, 14, false),
            (new BirdBrain.ShelteredState(), BirdContactProfile.Bands.Sheltered, 14, false),
            (new BirdBrain.FleeingState(), BirdContactProfile.Bands.LowFlight, 14, true)
        };
        for (int cycle = 0; cycle < 3; cycle++)
            foreach (var entry in states)
            {
                Set(bird, "_birdState", entry.state);
                Invoke(bird, "ApplyContactProfile");
                Require(contacts.Band == entry.band && bird.gameObject.layer == entry.layer && contacts.Solid.enabled == entry.solid,
                    $"Incomplete profile for {entry.state.GetType().Name}.");
                Require(observation.enabled && observation.gameObject.layer == 11 && hurtbox.enabled && hurtbox.gameObject.layer == 12,
                    "Body transition touched observation/damage.");
                Require(contacts.Solid.includeLayers == 0 && contacts.Solid.excludeLayers == 0, "State mask leaked across transitions.");
            }
        config.Grounded.CanSwim = true;
        Set(bird, "_birdState", new BirdBrain.GroundedState());
        Invoke(bird, "ApplyContactProfile");
        Require(contacts.Solid.excludeLayers == LayerMask.GetMask("Water"), "Swimmer still contacts water.");
        config.Grounded.CanSwim = false;
        Set(bird, "_birdState", null);
        bool notified = false;
        Action<BirdBrain, Vector2, BirdBrain.IBirdState> listener = (who, position, state) =>
        {
            if (who != bird) return;
            notified = true;
            Require(contacts.Band == BirdContactProfile.Bands.LowFlight && contacts.Solid.excludeLayers == 0,
                "State event published before complete profile.");
        };
        var changeEvent = typeof(BirdBrain).GetEvent("BirdStateChanged", BindingFlags.Static | BindingFlags.NonPublic);
        var handler = Delegate.CreateDelegate(changeEvent.EventHandlerType, listener.Target, listener.Method);
        changeEvent.GetAddMethod(true).Invoke(null, new object[] { handler });
        try { Invoke(bird, "TransitionToState", new ProbeState()); }
        finally { changeEvent.GetRemoveMethod(true).Invoke(null, new object[] { handler }); }
        Require(notified, "Transition notification was lost.");
        var shelter = Create(scene, "Destination shelter", new Vector2(30f, 0f)).AddComponent<BoxCollider2D>();
        shelter.gameObject.layer = 18;
        var other = Create(scene, "Other tall blocker", new Vector2(35f, 0f)).AddComponent<BoxCollider2D>();
        other.gameObject.layer = 18;
        contacts.Apply(BirdContactProfile.Bands.LowFlight, false, shelter.transform);
        Require(Physics2D.GetIgnoreCollision(contacts.Solid, shelter) && !Physics2D.GetIgnoreCollision(contacts.Solid, other),
            "Landing must ignore only its destination shelter.");
        contacts.Apply(BirdContactProfile.Bands.Soaring, false);
        Require(!Physics2D.GetIgnoreCollision(contacts.Solid, shelter) && contacts.ShelterRoot == null, "Shelter exclusion leaked.");
        Require((contacts.AvoidanceLayers.value & (1 << 18)) != 0 && (contacts.AvoidanceLayers.value & (1 << 17)) == 0,
            "Soaring steering disagrees with its terrain tier.");
    }

    private static void CheckSolidContacts(Scene scene)
    {
        var proxy = Create(scene, "Contact profile probe", new Vector2(-200f, 0f));
        var solid = proxy.AddComponent<CircleCollider2D>();
        solid.radius = 0.25f;
        var body = proxy.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        var profile = proxy.AddComponent<BirdContactProfile>();
        var wall = Create(scene, "Contact probe obstacle", new Vector2(-199.65f, 0f)).AddComponent<BoxCollider2D>();
        wall.size = Vector2.one * 0.5f;
        void Check(int layer, BirdContactProfile.Bands band, bool swim, bool touching)
        {
            wall.gameObject.layer = layer;
            body.position = new Vector2(-200f, 0f);
            body.linearVelocity = Vector2.zero;
            profile.Apply(band, swim);
            Physics2D.SyncTransforms();
            Require(scene.GetPhysicsScene2D().Simulate(0.02f), "Local physics simulation failed.");
            Require(solid.IsTouching(wall) == touching, $"Unexpected contact: {band}, layer {layer}, swimmer {swim}.");
        }
        Check(16, BirdContactProfile.Bands.Grounded, false, true);
        Check(16, BirdContactProfile.Bands.LowFlight, false, false);
        Check(17, BirdContactProfile.Bands.LowFlight, false, true);
        Check(17, BirdContactProfile.Bands.Soaring, false, false);
        Check(18, BirdContactProfile.Bands.Soaring, false, true);
        Check(19, BirdContactProfile.Bands.LowFlight, false, true);
        Check(19, BirdContactProfile.Bands.Soaring, false, false);
        Check(9, BirdContactProfile.Bands.Grounded, false, true);
        Check(9, BirdContactProfile.Bands.LowFlight, false, false);
        Check(4, BirdContactProfile.Bands.Grounded, false, true);
        Check(4, BirdContactProfile.Bands.Grounded, true, false);
        Object.DestroyImmediate(proxy);
        Object.DestroyImmediate(wall.gameObject);
    }

    private static void CheckRegistry(BirdBrain bird, BirdSpeciesData species, Scene scene, List<Action> cleanup)
    {
        var neighbour = PrepareBird(scene, "Songbird", species, cleanup);
        var tracker = bird.GetComponentInChildren<NearbyBirdTracker>();
        neighbour.transform.position = bird.transform.position + Vector3.right;
        tracker.Refresh();
        Require(Contains(tracker.NearbyBirds, neighbour) && !Contains(tracker.NearbyBirds, bird), "Registry range/self filtering failed.");
        neighbour.transform.position += Vector3.right * 20f;
        tracker.Refresh();
        Require(!Contains(tracker.NearbyBirds, neighbour), "Out-of-range bird remained cached.");
        neighbour.transform.position = bird.transform.position;
        neighbour.enabled = false;
        Invoke(neighbour, "OnDisable");
        tracker.Refresh();
        Require(!Contains(tracker.NearbyBirds, neighbour) && !Contains(BirdBrain.ActiveBirds, neighbour), "Disabled bird remained a flock mate.");
        neighbour.transform.position = new Vector2(100f, 100f);
        Vector2 force = SteeringForces.CalculateBoidForce(Vector2.zero, Vector2.zero,
            new IFlockMate[] { new CoincidentMate() }, 1f, 1f, 1f, 1f, 1f);
        Require(!float.IsNaN(force.x) && !float.IsNaN(force.y), "Coincident flock mates produce NaN steering.");
    }

    private static void CheckObservationAndHits(BirdBrain bird, Scene scene, List<Action> cleanup)
    {
        var observation = bird.GetComponentInChildren<BirdObservation>();
        var second = PrepareBird(scene, "Songbird", bird.SpeciesData, cleanup);
        second.transform.position = bird.transform.position + Vector3.right * 1.2f;
        var contacts = bird.GetComponent<BirdContactProfile>();
        var hurtbox = bird.GetComponentInChildren<Hurtbox>();
        var frame = Create(scene, "Query frame", bird.transform.position).AddComponent<BoxCollider2D>();
        frame.isTrigger = true;
        frame.size = Vector2.one * 4f;
        var hits = new List<Collider2D>();
        var found = new HashSet<BirdObservation>();
        foreach (var band in new[] { BirdContactProfile.Bands.Grounded, BirdContactProfile.Bands.LowFlight,
            BirdContactProfile.Bands.Soaring, BirdContactProfile.Bands.Perched, BirdContactProfile.Bands.Sheltered })
        {
            Set(bird, "_birdState", band == BirdContactProfile.Bands.Sheltered ? new BirdBrain.ShelteredState() : null);
            contacts.Apply(band, false);
            BirdObservation.Query(frame, hits, found);
            Require(found.Contains(observation) == (band != BirdContactProfile.Bands.Sheltered), "Observation incorrectly follows body contacts.");
            Require(hurtbox.IsVulnerable == (band == BirdContactProfile.Bands.Grounded || band == BirdContactProfile.Bands.LowFlight),
                "Default bird hit-state policy changed.");
            Require(hurtbox.Faction == Faction.Neutral, "Bird must remain neutral without faction registration.");
        }
        Set(bird, "_birdState", null);
        contacts.Apply(BirdContactProfile.Bands.Perched, false);
        BirdObservation.Query(frame, hits, found);
        var selector = typeof(BirdingGame).GetMethod("SelectTagTarget", BindingFlags.Static | BindingFlags.NonPublic);
        BirdBrain Select() => (BirdBrain)selector.Invoke(null, new object[] { found, frame.transform.position });
        Require(Select() == bird, "Tag query must select the closest bird even when its solid body is disabled.");
        bird.InstanceData.IsTagged.Value = true;
        Require(Select() == second, "An already-tagged bird must not hide another candidate.");
        second.InstanceData.IsTagged.Value = true;
        Require(Select() == null, "No untagged candidate must count as a miss.");
        bird.InstanceData.IsTagged.Value = false;
        second.InstanceData.IsTagged.Value = false;
        var materialOwner = bird.GetComponentInChildren<BirdMaterialController>();
        var material = new Material(materialOwner.GetComponent<SpriteRenderer>().sharedMaterial);
        cleanup.Add(() => Object.DestroyImmediate(material));
        Set(materialOwner, "_mat", material);
        var mask = Create(scene, "Mask boundary", bird.transform.position + Vector3.left);
        var outliner = frame.gameObject.AddComponent<BirdOutliner>();
        Set(outliner, "_frameMask", mask.transform);
        Invoke(outliner, "Awake");
        outliner.Refresh();
        Require(Get<BirdMaterialController.OutlineColor>(materialOwner, "_currentState") == BirdMaterialController.OutlineColor.Base,
            "Perched bird did not outline through its independent observation shape.");
        materialOwner.TryChangeOutlineColor(BirdMaterialController.OutlineColor.Highlight, false);
        Set(materialOwner, "_isStateLocked", true);
        outliner.Refresh();
        Require(Get<BirdMaterialController.OutlineColor>(materialOwner, "_currentState") == BirdMaterialController.OutlineColor.Highlight,
            "Observation overwrote the tagged highlight lock.");
        Set(materialOwner, "_isStateLocked", false);
        frame.transform.position += Vector3.right * 20f;
        outliner.Refresh();
        Require(Get<BirdMaterialController.OutlineColor>(materialOwner, "_currentState") == BirdMaterialController.OutlineColor.Mask,
            "Outline remained after leaving the frame.");
        frame.transform.position -= Vector3.right * 20f;
        outliner.Refresh();
        Invoke(outliner, "OnDisable");
        Require(Get<BirdMaterialController.OutlineColor>(materialOwner, "_currentState") == BirdMaterialController.OutlineColor.Mask,
            "Closing binoculars left a stale outline.");
        Set(materialOwner, "_isStateLocked", true);
        Invoke(materialOwner, "OnDisable");
        Require(!Get<bool>(materialOwner, "_isStateLocked"), "Disabling a bird stranded its tag/wipe lock.");
        Object.DestroyImmediate(frame.gameObject);
    }

    private static void CheckAvoidance(Scene scene)
    {
        var sensor = Create(scene, "Near trigger", new Vector2(201f, 0f)).AddComponent<BoxCollider2D>();
        sensor.gameObject.layer = 18;
        sensor.isTrigger = true;
        var wall = Create(scene, "Far solid", new Vector2(202f, 0f)).AddComponent<BoxCollider2D>();
        wall.gameObject.layer = 18;
        Physics2D.SyncTransforms();
        var force = SteeringForces.CalculateAvoidanceForce(new Vector2(200f, 0f), Vector2.right, 0.1f, 4f, 1f,
            LayerMask.GetMask("FlightAndShotBlocker"), out var point, null, scene.GetPhysicsScene2D());
        Require(force.x < 0f && point.x > 201f, "A nearer trigger hid the solid avoidance obstacle.");
    }

    private sealed class ProbeState : BirdBrain.IBirdState
    {
        public void Enter(BirdBrain bird) { }
        public void FixedUpdate(BirdBrain bird) { }
        public void Exit(BirdBrain bird) { }
        public void DrawGizmos(BirdBrain bird) { }
    }
    private sealed class CoincidentMate : IFlockMate
    {
        public Vector2 Position => Vector2.zero;
        public Vector2 Velocity => Vector2.zero;
    }
    private static bool Contains(IEnumerable<BirdBrain> birds, BirdBrain target)
    {
        foreach (var bird in birds) if (bird == target) return true;
        return false;
    }
    private static GameObject Create(Scene scene, string name, Vector3 position)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, scene);
        go.transform.position = position;
        return go;
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Private).SetValue(owner, value);
    private static T Get<T>(object owner, string field) => (T)owner.GetType().GetField(field, Private).GetValue(owner);
    private static void Invoke(object owner, string method, params object[] args) => owner.GetType().GetMethod(method, Private).Invoke(owner, args);
}
