using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Assertions;

public enum TooltipId
{
    // Persisted in saves. Keep existing values stable when adding hints.
    Pickup = 0,
    Movement = 1,
    Putdown = 2
}

[DisallowMultipleComponent]
public class PlayerTooltips : MonoBehaviour, ISaveable
{
    public string SaveableId => "PlayerTooltips";

    [Serializable]
    private class State
    {
        public List<TooltipId> Seen = new();
    }

    [Tooltip("Registered lessons. Each hint can show independently; order does not set priority.")]
    [SerializeField] private TooltipLesson[] _lessons = Array.Empty<TooltipLesson>();

#if UNITY_EDITOR
    [Header("Debug")]
    [Tooltip("Erase saved tooltip progress each time Play Mode starts. Other player save data is untouched.")]
    [SerializeField] private bool _resetTooltipSaveOnPlay;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ResetTooltipSaveOnPlay()
    {
        PlayerTooltips tooltips = FindFirstObjectByType<PlayerTooltips>();
        if (tooltips == null || !tooltips._resetTooltipSaveOnPlay)
            return;

        SceneSaveLoadManager.ClearPlayerComponentSave(tooltips.SaveableId);
        tooltips.ResetAllTooltips();
    }
#endif

    private void Awake()
    {
        foreach (TooltipLesson lesson in _lessons)
            Assert.IsNotNull(lesson, "PlayerTooltips requires assigned lessons.");
    }

    private void OnEnable()
    {
        HideAll();
    }

    private void OnDisable()
    {
        HideAll();
    }

    private void LateUpdate()
    {
        foreach (TooltipLesson lesson in _lessons)
            if (lesson.isActiveAndEnabled)
                lesson.Tick(Time.deltaTime);

        // Lessons can update position baselines while paused, but cannot consume tutorial time.
        if (Time.deltaTime <= 0f)
            return;

        foreach (TooltipLesson lesson in _lessons)
            lesson.UpdateVisibility();
    }

    public void HideAll()
    {
        foreach (TooltipLesson lesson in _lessons)
            lesson.SetVisible(false);
    }

    public void ResetAllTooltips()
    {
        foreach (TooltipLesson lesson in _lessons)
            lesson.ResetLesson();
    }

    public string CaptureState()
    {
        var state = new State();
        foreach (TooltipLesson lesson in _lessons)
            if (lesson.IsComplete)
                state.Seen.Add(lesson.Id);

        return JsonConvert.SerializeObject(state);
    }

    public void RestoreState(string json)
    {
        var state = JsonConvert.DeserializeObject<State>(json);
        ResetAllTooltips();
        if (state == null)
            return;

        foreach (TooltipLesson lesson in _lessons)
            lesson.RestoreCompletion(state.Seen != null && state.Seen.Contains(lesson.Id));

    }

    public void ResetState()
    {
        ResetAllTooltips();
    }
}
