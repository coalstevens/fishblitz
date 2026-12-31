using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class TargetChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/World Objects/Run Target Checks")]
    public static void Run()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Run outside Play Mode.");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TargetSetup.PrefabPath);
        Require(prefab != null, "Target prefab is missing.");
        Require(prefab.layer == LayerMask.NameToLayer("GroundBlocker"), "Stand must use GroundBlocker.");
        Require(prefab.GetComponent<BreakableTarget>() != null, "Target needs its damage/save owner.");
        Require(prefab.GetComponentsInChildren<Animator>(true).Length == 0, "Hit stages must not auto-animate.");
        var binding = prefab.GetComponent<WorldObjectVisual>();
        Require(binding != null && binding.Anchor.name == "Visual" &&
            binding.Anchor.localPosition == new Vector3(0f, -0.5f, 0f), "Use the standard placement/Visual anchors.");
        Require(prefab.GetComponent<Collider2D>() is BoxCollider2D stand && !stand.isTrigger,
            "Stand needs a solid footprint collider.");
        var prefabFade = prefab.GetComponentInChildren<ReduceOpacityWhenPlayerBehind>(true);
        Require(prefabFade != null && prefabFade.gameObject.layer == LayerMask.NameToLayer("WorldSensors") &&
            prefabFade.GetComponent<Collider2D>().isTrigger, "Fade needs its own WorldSensors trigger.");
        Require(new SerializedObject(prefabFade).FindProperty("_visualTarget").objectReferenceValue == binding.Anchor,
            "Fade must target the entire multipart Visual SortingGroup.");
        Require(new SerializedObject(prefab.GetComponent<BreakableTarget>()).FindProperty("_fadeSensor").objectReferenceValue == prefabFade,
            "Damage owner must explicitly bind its fade sensor.");
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject instance = null;
        GameObject attack = null;
        try
        {
            instance = Object.Instantiate(prefab);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(instance, scene);
            var target = instance.GetComponent<BreakableTarget>();
            var hurtbox = instance.GetComponentInChildren<Hurtbox>();
            var face = hurtbox.GetComponent<Collider2D>();
            Require(face.isTrigger && face.gameObject.layer == LayerMask.NameToLayer("Hurtbox"),
                "Face must be a Hurtbox-layer trigger, separate from the stand.");
            Require(face.transform.parent == instance.transform, "Face geometry must not move with Visual.");
            Invoke(target, "Awake");
            Invoke(target, "OnEnable");
            Invoke(hurtbox, "Awake");
            attack = new GameObject("Target check projectile payload", typeof(BoxCollider2D));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(attack, scene);
            attack.GetComponent<BoxCollider2D>().isTrigger = true;
            var hitbox = attack.AddComponent<ContactHitbox>();
            Invoke(hitbox, "Awake");
            hitbox.Initialize(new Damage(1000f, Faction.Friendly));
            Invoke(hitbox, "OnTriggerEnter2D", instance.GetComponent<Collider2D>());
            Require(target.Stage == BreakableTarget.DamageStage.Intact, "Stand contacts cannot damage the face.");
            target.TakeDamage(new Damage(0f, Faction.Friendly));
            Require(target.Stage == BreakableTarget.DamageStage.Intact, "Invalid damage cannot crack a target.");
            var renderers = instance.GetComponentsInChildren<SpriteRenderer>(true);
            Require(renderers.Single(r => r.name == "Log").enabled && renderers.Single(r => r.name == "Target").enabled,
                "Intact target face must actually render, not just reference sprites.");
            var fade = instance.GetComponentInChildren<ReduceOpacityWhenPlayerBehind>();
            Invoke(fade, "Initialize");
            typeof(ReduceOpacityWhenPlayerBehind).GetField("_blend", Private).SetValue(fade, 1f);
            Invoke(fade, "Apply");
            Require(renderers.All(r => Mathf.Approximately(r.color.a, 0.5f)), "Fade must affect all art layers, including currently hidden cracks.");
            var previous = renderers.Select(r => r.sprite).ToArray();
            for (int stage = 1; stage <= 3; stage++)
            {
                hitbox.Initialize(new Damage(stage == 2 ? 0.001f : 1000f, stage == 2 ? Faction.Enemy : Faction.Friendly));
                Invoke(hitbox, "OnTriggerEnter2D", face);
                Require((int)target.Stage == stage, "Every accepted projectile must advance exactly one stage, regardless of damage/faction.");
                var current = renderers.Select(r => r.sprite).ToArray();
                Require(!previous.SequenceEqual(current), "Every stage must change the artwork.");
                Require(renderers.All(r => r.enabled == (r.sprite != null)), "Renderer visibility must match the sampled frame.");
                Require(renderers.Single(r => r.name == "Cracks").enabled == (stage < 3), "Cracks must render only during the cracked stages.");
                Require(fade.gameObject.activeSelf == (stage < 3), "Only intact/cracked targets may run the fade sensor.");
                // Edit Mode fixtures invoke lifecycle callbacks explicitly, like Awake above.
                if (stage == 3) Invoke(fade, "OnDisable");
                Require(renderers.All(r => Mathf.Approximately(r.color.a, stage < 3 ? 0.5f : 1f)),
                    "Cracks preserve occlusion fade; breaking restores full opacity immediately.");
                previous = current;
                string saved = target.CaptureState();
                target.ResetState();
                Require(fade.gameObject.activeSelf, "Explicit target reset must reactivate its fade sensor.");
                target.RestoreState(saved);
                Require(fade.gameObject.activeSelf == (stage < 3), "Restored broken targets must keep the fade sensor disabled.");
                Require((int)target.Stage == stage && renderers.Select(r => r.sprite).SequenceEqual(current),
                    "Every damage stage and its art must survive save/restore.");
            }
            Require(!face.enabled && !hurtbox.enabled && !target.IsVulnerable, "Broken must disable both face collider and hurtbox.");
            Require(!renderers.Single(r => r.name == "Log").enabled && !renderers.Single(r => r.name == "Target").enabled &&
                renderers.Single(r => r.name == "Stand").enabled, "Broken artwork must show only the stand/shadow, not the old face.");
            Invoke(hitbox, "OnTriggerEnter2D", face);
            target.TakeDamage(new Damage(10f, Faction.Friendly));
            instance.SetActive(false);
            instance.SetActive(true);
            Invoke(target, "OnEnable");
            Require(target.Stage == BreakableTarget.DamageStage.Broken && !face.enabled && !hurtbox.enabled,
                "Extra hits and re-enable cannot repair a broken target.");
            Require(instance.GetComponent<Collider2D>().enabled, "Breaking must leave the stand solid.");
            Require(!fade.gameObject.activeSelf, "Re-enabling a broken target must not reactivate its fade sensor.");
            Require(renderers.All(r => Mathf.Approximately(r.color.a, 1f)), "Disabling the fade must restore every art layer's opacity.");
            Require(target.PrefabId == prefab.name, "Save ID must resolve the Resources prefab.");
            Debug.Log("Target checks passed: prefab geometry/layers, four distinct art stages, stand rejection, friendly/enemy projectile payloads, damage-independent steps, save/restore, permanent broken hurtbox, solid stand, multipart occlusion fade and broken-sensor disable/restore/reset.");
        }
        finally
        {
            if (instance != null) Object.DestroyImmediate(instance);
            if (attack != null) Object.DestroyImmediate(attack);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void Invoke(object owner, string method, params object[] args)
        => owner.GetType().GetMethod(method, Private).Invoke(owner, args);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
