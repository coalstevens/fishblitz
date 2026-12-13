using System.IO;
using UnityEngine;

public static class GameReset
{
    public static void ClearAllSaveFiles()
    {
        string[] files = Directory.GetFiles(Application.persistentDataPath);
        foreach (string file in files)
            File.Delete(file);
    }

    public static void ResetPlayerState(Inventory playerInventory = null)
    {
        var _energyManager = Object.FindAnyObjectByType<PlayerEnergyManager>();
        var _dryingManager = Object.FindAnyObjectByType<PlayerDryingManager>();
        var _temperatureManager = Object.FindAnyObjectByType<PlayerTemperatureManager>();
        var _strengthManager = Object.FindAnyObjectByType<PlayerStrength>();
        var _playerTooltips = Object.FindAnyObjectByType<PlayerTooltips>();

        if (_energyManager != null) _energyManager.ResetState();
        if (_dryingManager != null) _dryingManager.ResetState();
        if (_temperatureManager != null) _temperatureManager.ResetState();
        if (_strengthManager != null) _strengthManager.ResetState();
        if (_playerTooltips != null) _playerTooltips.ResetState();

        if (TheWayNorth.Instance != null)
            TheWayNorth.Instance.ResetState();

        if (playerInventory != null)
            playerInventory.ActiveItemSlot.Value = 0;

        var _playerCarry = Object.FindAnyObjectByType<PlayerCarry>();
        if (_playerCarry != null)
        {
            _playerCarry.IsCarrying.Value = false;
            _playerCarry.CarriedStack.Clear();
        }

        var _playerWheelBarrow = Object.FindAnyObjectByType<PlayerWheelBarrow>();
        if (_playerWheelBarrow != null)
        {
            _playerWheelBarrow.IsHoldingWheelBarrow.Value = false;
            _playerWheelBarrow.WheelBarrowStack.Clear();
        }

        var _playerState = Object.FindAnyObjectByType<PlayerState>();
        if (_playerState != null)
            _playerState.ResetPlayerState();
    }

    public static void ResetClock()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.ResetToStart();
    }
}
