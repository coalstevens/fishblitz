using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Assertions;
using DG.Tweening;

[RequireComponent(typeof(BoxAnimator))]
public class Box : MonoBehaviour, IWeightyObjectContainer, UseItemInput.IUsableTarget, ISceneSaveable
{
    [Header("References")]
    [SerializeField] private BoxRequestView _requests;
    [SerializeField] private float _fadeDelaySeconds = 3f;
    [Header("Shake Properties")]
    [SerializeField] private float _shakeDuration = 0.2f;
    [SerializeField] private float _shakeStrength = 0.05f;
    [SerializeField] private int _shakeVibrato = 5;
    [SerializeField] private float _shakeRandomness = 90f;
    [Header("Quest Data")]
    [SerializeField] private BoxData _boxData;
    [Header("Sound Effects")]
    [SerializeField] private SoundData _winChimeSound;
    [SerializeField] private AudioSource _audioSource;
    [SerializeField] private WeightyObjectStack _weightyContainer = new();
    [SerializeField] private WeightyObjectStackConfig _stackConfig;
    private BoxAnimator _boxAnimator;
    private bool _hasInteracted, _isComplete, _winInProgress, _started;
    private Coroutine _fadeRoutine;
    private Transform _shakeAnchor;
    private Vector3 _shakeRestPosition;

    // Preserve existing save fields and object ownership, including single-requirement saves.
    private class BoxSaveData
    {
        public string BoxDataName;
        public bool HasInteracted;
        public bool IsComplete;
        public List<StoredWeightyObjectSaveData> ContainedItems = new();
    }

    private string _persistentID;
    public string PrefabId => "Box";
    public string PersistentID { get => _persistentID; set => _persistentID = value; }
    public WeightyObjectStack WeightyStack => _weightyContainer;
    private bool IsAlreadyCompleted => _isComplete || (_boxData.CompletesSawmillRepair
        && SawmillRepairProgress.Instance != null && SawmillRepairProgress.Instance.IsRepaired);

    public string CaptureState() => JsonConvert.SerializeObject(new BoxSaveData {
        BoxDataName = _boxData.name, HasInteracted = _hasInteracted, IsComplete = _isComplete,
        ContainedItems = StoredWeightyObjectSaveData.CaptureAll(_weightyContainer.StoredObjects)
    });

    public void RestoreState(string json)
    {
        var data = JsonConvert.DeserializeObject<BoxSaveData>(json);
        _boxData = Resources.Load<BoxData>("BoxPrizes/" + data.BoxDataName);
        _hasInteracted = data.HasInteracted;
        _isComplete = data.IsComplete;
        _weightyContainer.Clear();
        foreach (var saved in data.ContainedItems)
        {
            var item = saved.Restore();
            if (item != null) _weightyContainer.Push(item);
        }
        UpdateUI(true); // Completed entries restore hidden; never replay a completion flourish.
    }

    public void ResetState() { }

    private void Awake()
    {
        _boxAnimator = GetComponent<BoxAnimator>();
        _shakeAnchor = WorldObjectVisual.AnchorFor(this);
        _shakeRestPosition = _shakeAnchor.localPosition;
        Assert.IsNotNull(_requests);
        Assert.IsNotNull(_boxData);
        Assert.IsTrue(_boxData.IsValid(out string error), error);
    }

    private void OnEnable()
    {
        if (_started && _isComplete && !_winInProgress) ResumePrizeDelivery();
    }

    private void ResumePrizeDelivery()
    {
        _winInProgress = true;
        _boxAnimator.PlayWin();
        _boxAnimator.SetComplete();
        StartCoroutine(DeliverPrize());
    }

    private IEnumerator Start()
    {
        _started = true;
        _requests.gameObject.SetActive(false);
        _boxAnimator.SetAlertVisible(!_hasInteracted);
        _boxAnimator.ResetToClosed();
        UpdateUI(true);
        if (!_boxData.CompletesSawmillRepair)
        {
            if (_isComplete) ResumePrizeDelivery();
            yield break;
        }
        yield return null; // Global progression restoration runs in Start.
        var progress = SawmillRepairProgress.Instance;
        Assert.IsNotNull(progress);
        if (_isComplete) progress.CompleteRepair();
        if (progress.IsRepaired && !_winInProgress) Destroy(gameObject);
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (IsAlreadyCompleted || !_boxData.IsValid(out _)) return false;
        _boxAnimator.ClearAlert();
        UpdateUI();
        ShowBlurb();
        return true;
    }

    private void ShowBlurb()
    {
        _requests.gameObject.SetActive(true);
        _requests.Show(PlayerDialogue.Instance != null ? PlayerDialogue.Instance.transform.root : null);
        if (!_hasInteracted) { _hasInteracted = true; _boxAnimator.ClearAlert(); }
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(FadeOutBlurb());
    }

    public bool TryAddItem(StoredWeightyObject item)
    {
        if (IsAlreadyCompleted || !_boxData.IsValid(out _)) return false;
        UpdateUI();
        ShowBlurb();
        if (!BoxRequirements.CanAccept(_boxData, _weightyContainer, item)) return false;
        _weightyContainer.Push(item);
        if (_stackConfig != null && _stackConfig.InsertSound != null)
            PlayerAudioManager.Instance.PlayOneShot(_stackConfig.InsertSound);
        UpdateUI();
        if (_shakeDuration > 0f)
        {
            _shakeAnchor.DOKill();
            _shakeAnchor.localPosition = _shakeRestPosition;
            _shakeAnchor.DOShakePosition(_shakeDuration, _shakeStrength, _shakeVibrato, _shakeRandomness);
        }
        if (BoxRequirements.IsComplete(_boxData, _weightyContainer)) Win();
        return true;
    }

    private void UpdateUI(bool reset = false)
    {
        if (_requests != null && _boxData != null && _boxData.IsValid(out _))
            _requests.Sync(_boxData, _weightyContainer, reset);
    }

    private IEnumerator FadeOutBlurb()
    {
        yield return new WaitForSeconds(_fadeDelaySeconds);
        yield return FadeToZero();
    }

    private IEnumerator FadeToZero()
    {
        // Every newly fulfilled entry gets its complete flourish, including the last one.
        while (_requests.HasCompletionAnimations) yield return null;
        float elapsed = 0f;
        while (elapsed < 0.5f)
        {
            elapsed += Time.deltaTime;
            _requests.SetAlpha(1f - elapsed / 0.5f);
            yield return null;
        }
        _requests.SetAlpha(0f);
        _requests.gameObject.SetActive(false);
        _fadeRoutine = null;
    }

    private void Win()
    {
        _isComplete = true;
        _winInProgress = true;
        if (_boxData.CompletesSawmillRepair)
        {
            Assert.IsNotNull(SawmillRepairProgress.Instance);
            SawmillRepairProgress.Instance.CompleteRepair();
        }
        if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
        _fadeRoutine = StartCoroutine(FadeToZero());
        AudioManager.PlaySFX(_audioSource, _winChimeSound);
        _boxAnimator.PlayWin();
        _boxAnimator.SetComplete();
        StartCoroutine(DeliverPrize());
    }

    private IEnumerator DeliverPrize()
    {
        yield return new WaitForSeconds(_boxAnimator.GetClipLength("Win"));
        while (_requests.HasCompletionAnimations) yield return null;
        if (_boxData.CompletesSawmillRepair) { Destroy(gameObject); yield break; }
        if (_boxData.PrizePrefab != null)
        {
            GameObject prize = Instantiate(_boxData.PrizePrefab, transform.position + _boxData.PrizeSpawnOffset, Quaternion.identity);
            if (prize.TryGetComponent<BoxData.IBoxPrize>(out var component)) component.AwardPrize();
        }
        else if (_boxData.PrizeItem != null && _boxData.PrizePlaceholderPrefab != null)
        {
            GameObject prize = Instantiate(_boxData.PrizePlaceholderPrefab, transform.position + _boxData.PrizeSpawnOffset, Quaternion.identity);
            if (prize.TryGetComponent<PrizePlaceholder>(out var placeholder)) placeholder.SetItem(_boxData.PrizeItem);
            if (prize.TryGetComponent<BoxData.IBoxPrize>(out var component)) component.AwardPrize();
        }
        else Debug.LogWarning("BoxData has no prize configured");
        Destroy(gameObject);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        _fadeRoutine = null;
        _winInProgress = false;
        if (_requests != null) _requests.gameObject.SetActive(false);
        if (_shakeAnchor != null)
        {
            _shakeAnchor.DOKill();
            _shakeAnchor.localPosition = _shakeRestPosition;
        }
    }
}
