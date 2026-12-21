using System;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class EnergyBar : MonoBehaviour
{
    private PlayerEnergyManager _energyManager;
    private Image _energyBar;
    private Action _unsubscribe;
    private float _maxWidth;

    public void Bind(PlayerEnergyManager energyManager)
    {
        Disconnect();
        _energyManager = energyManager;
        if (isActiveAndEnabled) Connect();
    }

    private void OnEnable() => Connect();
    private void OnDisable() => Disconnect();

    private void Connect()
    {
        if (_energyManager == null || _unsubscribe != null) return;
        if (_energyBar == null)
        {
            _energyBar = GetComponent<Image>();
            _maxWidth = _energyBar.rectTransform.rect.width;
        }
        _unsubscribe = _energyManager.CurrentEnergy.OnChange(UpdateEnergyBar);
        UpdateEnergyBar(_energyManager.CurrentEnergy.Value);
    }

    private void Disconnect()
    {
        _unsubscribe?.Invoke();
        _unsubscribe = null;
    }

    private void UpdateEnergyBar(int energy)
    {
        float newWidth = Mathf.Lerp(0, _maxWidth, (float)energy / _energyManager.MaxEnergy);
        var sizeDelta = _energyBar.rectTransform.sizeDelta;
        sizeDelta.x = newWidth;
        _energyBar.rectTransform.sizeDelta = sizeDelta;
    }
}
