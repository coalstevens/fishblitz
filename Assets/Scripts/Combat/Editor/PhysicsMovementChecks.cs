using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Dependency-free editor checks using an isolated 2D physics scene.</summary>
public static class PhysicsMovementChecks
{
    private static readonly MethodInfo AwakeMotor = typeof(PhysicsMovementMotor2D)
        .GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance);
    private static readonly MethodInfo StepMotor = typeof(PhysicsMovementMotor2D)
        .GetMethod("FixedUpdate", BindingFlags.NonPublic | BindingFlags.Instance);

    [MenuItem("Tools/Combat/Check Physics Movement")]
    public static void Run()
    {
        CheckPrefabs();
        CheckCarryingMovement();
        CheckPlayerFacing();
        Scene scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        try
        {
            PhysicsScene2D physics = scene.GetPhysicsScene2D();
            Require(physics != Physics2D.defaultPhysicsScene, "Checks require an isolated physics scene.");
            Rigidbody2D light = CreateBody(scene, "Light", new Vector2(0, 0), 1f);
            Rigidbody2D heavy = CreateBody(scene, "Heavy", new Vector2(0, 10), 4f);
            PhysicsMovementMotor2D lightMotor = light.GetComponent<PhysicsMovementMotor2D>();
            PhysicsMovementMotor2D heavyMotor = heavy.GetComponent<PhysicsMovementMotor2D>();

            lightMotor.Drive(Vector2.right * 4f, 12f);
            heavyMotor.Drive(Vector2.right * 4f, 12f);
            Step(lightMotor, heavyMotor);
            physics.Simulate(Time.fixedDeltaTime);
            Require(light.linearVelocity.x > heavy.linearVelocity.x * 3.9f, "Mass must affect acceleration under equal motor forces.");

            lightMotor.HardStop();
            heavyMotor.HardStop();
            light.AddForce(Vector2.right * 15f, ForceMode2D.Impulse);
            heavy.AddForce(Vector2.right * 15f, ForceMode2D.Impulse);
            physics.Simulate(Time.fixedDeltaTime);
            Require(Mathf.Abs(light.linearVelocity.x - heavy.linearVelocity.x * 4f) < 0.01f, "Equal impulses must respect mass.");

            lightMotor.Drive(Vector2.right * 4f);
            Step(lightMotor);
            physics.Simulate(Time.fixedDeltaTime);
            Require(light.linearVelocity.x > 10f, "The motor must not clamp an impact to walking speed.");

            float beforeBrake = light.linearVelocity.x;
            Step(lightMotor); // No fresh request: bounded idle braking, not stale driving.
            physics.Simulate(Time.fixedDeltaTime);
            Require(light.linearVelocity.x < beforeBrake && light.linearVelocity.x > 0f, "Idle braking must be gradual.");
            for (int i = 0; i < 300; i++)
            {
                Step(lightMotor);
                physics.Simulate(Time.fixedDeltaTime);
            }
            Require(light.linearVelocity.magnitude < 0.01f, "Idle bodies should come to rest.");

            lightMotor.Drive(Vector2.right * 4f);
            Step(lightMotor);
            physics.Simulate(Time.fixedDeltaTime);
            float drivenSpeed = light.linearVelocity.x;
            Step(lightMotor);
            physics.Simulate(Time.fixedDeltaTime);
            Require(light.linearVelocity.x < drivenSpeed, "A missing fresh request must brake, not keep driving.");

            lightMotor.Drive(Vector2.right * 4f);
            lightMotor.HardStop();
            Step(lightMotor);
            physics.Simulate(Time.fixedDeltaTime);
            Require(light.linearVelocity == Vector2.zero, "HardStop must clear pending movement and velocity.");

            lightMotor.Drive(Vector2.right * 4f);
            typeof(PhysicsMovementMotor2D).GetMethod("OnDisable", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(lightMotor, null);
            Step(lightMotor);
            physics.Simulate(Time.fixedDeltaTime);
            Require(light.linearVelocity == Vector2.zero, "Disable must clear pending movement intent.");

            // A solid collision must transfer momentum without a damage hitbox.
            light.position = new Vector2(0, 0);
            heavy.position = new Vector2(1.1f, 0);
            light.gameObject.AddComponent<CircleCollider2D>().radius = 0.5f;
            heavy.gameObject.AddComponent<CircleCollider2D>().radius = 0.5f;
            light.linearVelocity = Vector2.right * 5f;
            heavy.linearVelocity = Vector2.zero;
            for (int i = 0; i < 10; i++)
                physics.Simulate(Time.fixedDeltaTime);
            Require(heavy.linearVelocity.x > 0f, "Solid creature contact must transfer momentum.");
            Require(Mathf.Abs(light.angularVelocity) < 0.001f && Mathf.Abs(heavy.angularVelocity) < 0.001f, "Rotation must stay frozen.");
            Debug.Log("PhysicsMovementChecks: all checks passed.");
        }
        finally
        {
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static Rigidbody2D CreateBody(Scene scene, string name, Vector2 position, float mass)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, scene);
        var body = go.AddComponent<Rigidbody2D>();
        body.gravityScale = 0f;
        body.mass = mass;
        body.constraints = RigidbodyConstraints2D.FreezeRotation;
        body.position = position;
        var motor = go.AddComponent<PhysicsMovementMotor2D>();
        // Edit-mode components do not automatically receive runtime Awake.
        AwakeMotor.Invoke(motor, null);
        return body;
    }

    private static void Step(params PhysicsMovementMotor2D[] motors)
    {
        foreach (var motor in motors)
            StepMotor.Invoke(motor, null);
    }

    private static void CheckPrefabs()
    {
        string[] paths =
        {
            "Assets/Core/Player/Player.prefab",
            "Assets/Combat/Chaser.prefab",
            "Assets/Combat/SingleShot.prefab",
            "Assets/Combat/SpreadShot.prefab",
            "Assets/Combat/ParallellShot.prefab",
            "Assets/Combat/WedgeBowEnemy.prefab"
        };
        foreach (string path in paths)
        {
            GameObject actor = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Require(actor != null, $"Missing prefab: {path}");
            Rigidbody2D body = actor.GetComponent<Rigidbody2D>();
            Require(body != null && body.bodyType == RigidbodyType2D.Dynamic && body.gravityScale == 0f, $"Dynamic zero-gravity body required: {path}");
            Require((body.constraints & RigidbodyConstraints2D.FreezeRotation) != 0, $"Frozen rotation required: {path}");
            Require(actor.GetComponent<PhysicsMovementMotor2D>() != null, $"Missing motor: {path}");
            Require(actor.GetComponent<IDamageable>() != null, $"Missing health: {path}");
            Require(actor.GetComponentsInChildren<Hurtbox>(true).Length > 0, $"Missing hurtbox: {path}");
            bool hasSolidBody = false;
            foreach (var collider in actor.GetComponentsInChildren<Collider2D>(true))
                if (!collider.isTrigger && collider.attachedRigidbody == body)
                    hasSolidBody = true;
            Require(hasSolidBody, $"Missing solid body collider: {path}");
            Require(body.sharedMaterial != null && body.sharedMaterial.bounciness == 0f, $"Non-bouncy body material required: {path}");
            foreach (var hitbox in actor.GetComponentsInChildren<ContactHitbox>(true))
            {
                var data = new SerializedObject(hitbox);
                Require(data.FindProperty("_knockbackMode").enumValueIndex == (int)KnockbackMode.None, $"Contact must not double-count knockback: {path}");
            }
        }
        int[] layers = { LayerMask.NameToLayer("People"), LayerMask.NameToLayer("FlyingEnemy"), LayerMask.NameToLayer("GroundEnemy") };
        foreach (int a in layers)
            foreach (int b in layers)
                Require(a >= 0 && b >= 0 && !Physics2D.GetIgnoreLayerCollision(a, b), "Actor body layers must collide.");
    }

    private static void CheckPlayerFacing()
    {
        MethodInfo getDirection = typeof(PlayerMovement).GetMethod("GetInputDirection", BindingFlags.NonPublic | BindingFlags.Static);
        var cases = new (Vector2 Input, CompassDirection Expected)[]
        {
            (new Vector2(0, 1), CompassDirection.North),
            (new Vector2(0, -1), CompassDirection.South),
            (new Vector2(-1, 0), CompassDirection.West),
            (new Vector2(1, 0), CompassDirection.East),
            (new Vector2(0.2f, 0.8f), CompassDirection.NorthEast),
            (new Vector2(-0.2f, 0.8f), CompassDirection.NorthWest),
            (new Vector2(0.2f, -0.8f), CompassDirection.SouthEast),
            (new Vector2(-0.2f, -0.8f), CompassDirection.SouthWest)
        };
        foreach (var test in cases)
        {
            var actual = (CompassDirection)getDirection.Invoke(null, new object[] { test.Input, CompassDirection.South });
            Require(actual == test.Expected, $"Incorrect player facing for {test.Input}.");
        }
        foreach (CompassDirection fallback in Enum.GetValues(typeof(CompassDirection)))
            Require((CompassDirection)getDirection.Invoke(null, new object[] { Vector2.zero, fallback }) == fallback, "Idle input must preserve facing.");
    }

    private static void CheckCarryingMovement()
    {
        var movement = AssetDatabase.LoadAssetAtPath<PlayerMovementData>("Assets/Core/Player/PlayerMovementData.asset");
        var strength = AssetDatabase.LoadAssetAtPath<StrengthData>("Assets/Core/Player/StrengthData.asset");
        Require(movement != null && strength != null, "Missing player movement/strength tuning.");
        movement.ValidateConfiguration();
        strength.ValidateConfiguration();

        float previousScale = 1f;
        float previousSameLoadSpeed = 0f;
        int sameWeight = strength.GetLevelConfig(0).CarryCapacity;
        for (int level = 0; level < strength.LevelCount; level++)
        {
            int capacity = strength.GetLevelConfig(level).CarryCapacity;
            float scale = strength.GetCarryingPenaltyScale(level);
            Require(scale >= 0f && scale <= previousScale, "Strength must not worsen carrying penalties.");
            previousScale = scale;
            Require(strength.GetLevel(strength.GetLevelConfig(level).PickupsRequired) == level, "Strength thresholds must resolve correctly.");

            for (int weight = 0; weight <= capacity; weight++)
            {
                float load = PlayerMovementData.GetLoadFraction(weight, capacity);
                float speed = PlayerMovementData.GetLoadMultiplier(load, movement.FullLoadSpeedMultiplier, scale);
                float force = PlayerMovementData.GetLoadMultiplier(load, movement.FullLoadForceMultiplier, scale);
                Require(speed > 0f && speed <= 1f && force > 0f && force <= 1f, "Valid loads must preserve positive speed and driving force.");
                if (weight == 0)
                    Require(speed == 1f && force == 1f, "Strength must not change empty-handed movement.");
            }

            float sameLoad = PlayerMovementData.GetLoadFraction(sameWeight, capacity);
            float sameLoadSpeed = PlayerMovementData.GetLoadMultiplier(sameLoad, movement.FullLoadSpeedMultiplier, scale);
            Require(sameLoadSpeed >= previousSameLoadSpeed, "The same carried weight must not get slower at higher strength.");
            previousSameLoadSpeed = sameLoadSpeed;
        }

        Require(Mathf.Abs(PlayerMovementData.GetLoadMultiplier(1f, 0.7f, 1f) - 0.7f) < 0.0001f, "Full load must use the authored endpoint.");
        Require(Mathf.Abs(PlayerMovementData.GetLoadMultiplier(1f, 0.7f, 0.5f) - 0.85f) < 0.0001f, "Strength must reduce the penalty, not boost base speed.");
        Require(Mathf.Abs(PlayerMovementData.GetLoadMultiplier(0.5f, 0.7f, 1f) - 0.85f) < 0.0001f, "Half load must interpolate linearly.");

        var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/Player/Player.prefab");
        var wheelbarrow = new SerializedObject(player.GetComponent<PlayerWheelBarrow>());
        var config = wheelbarrow.FindProperty("_stackConfig").objectReferenceValue as WeightyObjectStackConfig;
        Require(config != null && config.WeightCapacity > 0, "Held wheelbarrow needs a finite positive load capacity.");
        var staticPrefab = wheelbarrow.FindProperty("_staticWheelBarrowPrefab").objectReferenceValue as GameObject;
        Require(staticPrefab != null, "Missing static wheelbarrow prefab.");
        var staticBarrow = new SerializedObject(staticPrefab.GetComponentInChildren<StaticWheelBarrow>(true));
        Require(staticBarrow.FindProperty("_stackConfig").objectReferenceValue == config, "Held and static wheelbarrows must share capacity tuning.");
        for (int weight = 0; weight <= config.WeightCapacity; weight++)
        {
            float load = PlayerMovementData.GetLoadFraction(weight, config.WeightCapacity);
            Require(PlayerMovementData.GetLoadMultiplier(load, movement.FullWheelbarrowSpeedMultiplier, 1f) > 0f, "Full wheelbarrow must remain movable.");
            Require(PlayerMovementData.GetLoadMultiplier(load, movement.FullWheelbarrowForceMultiplier, 1f) > 0f, "Full wheelbarrow must retain driving force.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
