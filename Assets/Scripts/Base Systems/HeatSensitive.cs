using System;
using System.Collections.Generic;
using ReactiveUnity;
using UnityEngine;

/// <summary>
/// HeatSensitive classes keep track of heat sources that are in range.
/// The _ambientTemperature field is updated to be the hottest Temperature
/// of all the heat sources.
/// </summary>
[Serializable]
public class HeatSensitive : MonoBehaviour
{
    [SerializeField] private List<MonoBehaviour> _serializedMonoBehaviourHeatSources = new();
    [SerializeField] private List<ScriptableObject> _serializedScriptableObjectHeatSources = new();
    [SerializeField] protected Reactive<Temperature> _ambientTemperature = new Reactive<Temperature>((Temperature)0);
    protected List<IHeatSource> _ambientHeatSources = new(); // Actual working list of heat sources

    public virtual Temperature Temperature
    {
        get
        {
            SetAmbientTemperature();
            return _ambientTemperature.Value;
        }
    }

    private void Awake()
    {
        // Another source's OnEnable may have registered overlaps before our Awake.
        foreach (var source in _serializedMonoBehaviourHeatSources)
            if (source is IHeatSource heatSource && !_ambientHeatSources.Contains(heatSource)) _ambientHeatSources.Add(heatSource);
        foreach (var source in _serializedScriptableObjectHeatSources)
            if (source is IHeatSource heatSource && !_ambientHeatSources.Contains(heatSource)) _ambientHeatSources.Add(heatSource);
        SetAmbientTemperature();
    }

    public void AddHeatSource(IHeatSource heatSource)
    {
        if (!_ambientHeatSources.Contains(heatSource))
            _ambientHeatSources.Add(heatSource);
        SetAmbientTemperature();
    }

    public void RemoveHeatSource(IHeatSource heatSource)
    {
        // Authored links survive a fire going out; disabled local sources are ignored below.
        bool authored = heatSource is MonoBehaviour behaviour && _serializedMonoBehaviourHeatSources.Contains(behaviour)
            || heatSource is ScriptableObject asset && _serializedScriptableObjectHeatSources.Contains(asset);
        if (!authored) _ambientHeatSources.Remove(heatSource);
        SetAmbientTemperature();
    }

    protected virtual void SetAmbientTemperature()
    {
        _ambientTemperature.Value = GetTemperatureOfHottestSource();
    }

    protected Temperature GetTemperatureOfHottestSource()
    {
        Temperature _hottestTemperature = (Temperature)0;
        List<IHeatSource> _toBeRemoved = new();

        foreach (var _source in _ambientHeatSources)
        {
            if (_source == null || _source is UnityEngine.Object unitySource && unitySource == null)
            {
                _toBeRemoved.Add(_source);
                continue;
            }
            if (_source is LocalHeatSource local && !local.isActiveAndEnabled) continue;
            if (_source.Temperature > _hottestTemperature)
                _hottestTemperature = _source.Temperature;
        }

        foreach (var item in _toBeRemoved)
            _ambientHeatSources.Remove(item);

        return _hottestTemperature;
    }
}