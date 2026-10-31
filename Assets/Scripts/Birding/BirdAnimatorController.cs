using System.Collections;
using System.Collections.Generic;
using UnityEngine.Assertions;
using UnityEngine;

[RequireComponent(typeof(BirdBrain))]
public class BirdAnimatorController : MonoBehaviour
{
    [SerializeField] private Animator _animator;
    [SerializeField] private float _flappingAnimationSpeed;
    [SerializeField, UnityEngine.Range(0, 1f)] private float _glideFrameInNormalizedTime = 0.435f;
    [SerializeField] private Logger _logger = new();
    private BirdBrain _bird;
    private Coroutine _twoHopCoroutine;

    public void Initialize()
    {
        _logger.Info("Bird animator initialized.");
        _bird = GetComponent<BirdBrain>();

        Assert.IsNotNull(_animator);

        OverrideBirdAnimatorClips(_animator, _bird.SpeciesData);
    }

    public void PlayFlying()
    {
        Play(_bird.InstanceData.IsTagged.Value ? "Flying_Tagged" : "Flying", 1f);
    }

    public void PlayIdle()
    {
        Play(_bird.InstanceData.IsTagged.Value ? "Idle_Tagged" : "Idle", 1f);
    }

    public void PlaySwimming()
    {
        Play(_bird.InstanceData.IsTagged.Value ? "Swimming_Tagged" : "Swimming", 1f);
    }

    public void PlayIdleSwimming()
    {
        Play(_bird.InstanceData.IsTagged.Value ? "Idle_Swimming_Tagged" : "Idle_Swimming", 1f);
    }

    public void PlayWalking()
    {
        Play(_bird.InstanceData.IsTagged.Value ? "Walking_Tagged" : "Walking", 1f);
    }

    public void PlayTwoHop()
    {
        _logger.Info("Playing two hop animation");
        _twoHopCoroutine = StartCoroutine(PlayTwoHop(_bird.GetComponent<Rigidbody2D>()));
    }

    public void StopTwoHop()
    {
        if (_twoHopCoroutine != null)
        {
            StopCoroutine(_twoHopCoroutine);
            _twoHopCoroutine = null;
        }
        _animator.Play("Idle", 0, 0f);
        _animator.SetLayerWeight(1, 0f);
    }

    public void PlayFlapping()
    {
        Play(_bird.InstanceData.IsTagged.Value ? "Flying_Tagged" : "Flying", _flappingAnimationSpeed);
    }

    public void PlayGliding()
    {
        _logger.Info("Playing gliding animation");
        string stateName = _bird.InstanceData.IsTagged.Value ? "Flying_Tagged" : "Flying";
        Assert.IsTrue(HasAnimation(stateName), $"Animation '{stateName}' not found on bird {gameObject.name}");
        _animator.Play(stateName, 0, _glideFrameInNormalizedTime);
        _animator.speed = 0f;
    }

    private void Play(string animation, float speed)
    {
        Assert.IsTrue(HasAnimation(animation), $"Animation '{animation}' not found on bird {gameObject.name}");

        _animator.speed = speed;
        var stateInfo = _animator.GetCurrentAnimatorStateInfo(0);

        if (stateInfo.IsName(animation) && !_animator.IsInTransition(0))
        {
            return;
        }

        float randomStart = Random.value;
        _logger.Info($"Playing {animation} animation");
        _animator.Play(animation, 0, randomStart);
    }

    private bool HasAnimation(string animationName)
    {
        return _animator.HasState(0, Animator.StringToHash(animationName));
    }

    private void OverrideBirdAnimatorClips(Animator animator, BirdSpeciesData speciesData)
    {
        if (animator == null || speciesData == null || speciesData.BaseAnimatorController == null)
        {
            Debug.LogError("Animator or species data is null. Cannot create animator for bird.");
            return;
        }

        var overrideController = new AnimatorOverrideController(speciesData.BaseAnimatorController);
        var currentOverrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        overrideController.GetOverrides(currentOverrides);

        // Create a lookup of existing clip names -> original clips (for safety)
        var clipLookup = new Dictionary<string, AnimationClip>();
        foreach (var pair in currentOverrides)
        {
            if (pair.Key != null && !clipLookup.ContainsKey(pair.Key.name))
            {
                clipLookup[pair.Key.name] = pair.Key;
            }
        }

        // Apply overrides based on species data clip names
        foreach (var clipOverride in speciesData.AnimationClips)
        {
            if (string.IsNullOrEmpty(clipOverride.OriginalName) || clipOverride.OverrideClip == null)
                continue;

            if (clipLookup.TryGetValue(clipOverride.OriginalName, out var originalClip))
            {
                overrideController[originalClip] = clipOverride.OverrideClip;
            }
            else
            {
                Debug.LogWarning($"Original animation '{clipOverride.OriginalName}' not found in base animator for {speciesData.SpeciesName}.");
            }
        }

        animator.runtimeAnimatorController = overrideController;
    }

    private IEnumerator PlayTwoHop(Rigidbody2D rb)
    {
        string baseAnimationName = "Two Hop";
        string additiveAnimationName = "Idle";
        Assert.IsTrue(HasAnimation(baseAnimationName), $"Animation '{baseAnimationName}' not found on bird {gameObject.name}");
        Assert.IsTrue(HasAnimation(additiveAnimationName), $"Animation '{additiveAnimationName}' not found on bird {gameObject.name}");
        
        int returnState = _animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
        _animator.Play(baseAnimationName, 0, 0f);
        _animator.Play(additiveAnimationName, 1, 0f);

        bool completed = true;

        // Wait until the animation actually starts playing
        while (!_animator.GetCurrentAnimatorStateInfo(0).IsName(baseAnimationName))
            yield return null;

        // Get the length of the current animation
        float animLength = _animator.GetCurrentAnimatorStateInfo(0).length;
        float timer = 0f;

        while (timer < animLength)
        {
            var stateInfo = _animator.GetCurrentAnimatorStateInfo(0);

            if (!stateInfo.IsName(baseAnimationName))
            {
                _logger.Info("Two hop animation interrupted");
                completed = false;
                break;
            }

            timer += Time.deltaTime;
            yield return null;
        }

        if (completed && _twoHopCoroutine != null)
        {
            _logger.Info("Animation completed. Returning to state");
            _animator.Play(returnState);
        }

        _twoHopCoroutine = null;
        rb.linearVelocity = Vector2.zero; 
    }

    public void MatchAnimationToFacingDirection(CompassDirection direction)
    {
        transform.localScale = new Vector3
        (
            direction == CompassDirection.West ?
                Mathf.Abs(transform.localScale.x) :
                -Mathf.Abs(transform.localScale.x),
            transform.localScale.y,
            transform.localScale.z
        );
    }
}
