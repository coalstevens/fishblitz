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
        var _energyManager = Object.FindFirstObjectByType<PlayerEnergyManager>();
        var _dryingManager = Object.FindFirstObjectByType<PlayerDryingManager>();
        var _temperatureManager = Object.FindFirstObjectByType<PlayerTemperatureManager>();
        var _strengthManager = Object.FindFirstObjectByType<PlayerStrength>();
        var _playerTooltips = Object.FindFirstObjectByType<PlayerTooltips>();

        if (_energyManager != null) _energyManager.ResetState();
        if (_dryingManager != null) _dryingManager.ResetState();
        if (_temperatureManager != null) _temperatureManager.ResetState();
        if (_strengthManager != null) _strengthManager.ResetState();
        if (_playerTooltips != null) _playerTooltips.ResetState();

        if (TheWayNorth.Instance != null)
            TheWayNorth.Instance.ResetState();

        if (playerInventory != null)
            playerInventory.ActiveItemSlot.Value = 0;

        var _playerCarry = Object.FindFirstObjectByType<PlayerCarry>();
        if (_playerCarry != null)
        {
            _playerCarry.IsCarrying.Value = false;
            _playerCarry.CarriedStack.Clear();
        }

        var _playerWheelBarrow = Object.FindFirstObjectByType<PlayerWheelBarrow>();
        if (_playerWheelBarrow != null)
        {
            _playerWheelBarrow.IsHoldingWheelBarrow.Value = false;
            _playerWheelBarrow.WheelBarrowStack.Clear();
        }

        var _playerState = Object.FindFirstObjectByType<PlayerStateController>();
        if (_playerState != null)
            _playerState.ResetPlayerState();
    }

    public static void ResetClock()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.ResetToStart();
    }
}
