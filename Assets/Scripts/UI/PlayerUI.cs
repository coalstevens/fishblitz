using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Scene-local screen UI, explicitly connected to one spawned player before activation.</summary>
public class PlayerUI : MonoBehaviour
{
    [SerializeField] private GameObject _gameMenu;
    [SerializeField] private DevMenu _devMenu;
    [SerializeField] private EnergyBar _energyBar;
    [SerializeField] private Journal _journal;

    private ToggleMenuInput _player;

    public void Bind(ToggleMenuInput player)
    {
        Assert.IsNotNull(player);
        Assert.IsNotNull(_gameMenu);
        Assert.IsNotNull(_devMenu);
        Assert.IsNotNull(_energyBar);
        Assert.IsNotNull(_journal);
        var health = player.GetComponent<PlayerHealth>();
        var energy = player.GetComponent<PlayerEnergyManager>();
        var logs = player.GetComponent<PlayerCaptureLogs>();
        Assert.IsNotNull(health);
        Assert.IsNotNull(energy);
        Assert.IsNotNull(logs);

        Unbind();
        _player = player;
        _player.BindMenu(_gameMenu);
        _devMenu.Bind(_player, health);
        _energyBar.Bind(energy);
        _journal.Bind(logs);
    }

    public void Unbind()
    {
        if (_player != null) _player.UnbindMenu(_gameMenu);
        _player = null;
        if (_gameMenu != null) _gameMenu.SetActive(false);
        if (_devMenu != null) _devMenu.Bind(null, null);
        if (_energyBar != null) _energyBar.Bind(null);
        if (_journal != null) _journal.Bind(null);
    }

    // Disabling/unloading the UI must not leave its player stuck in the Menu action map.
    private void OnDisable() => Unbind();
}
