using UnityEngine;

public class DevMenu : MonoBehaviour
{
    [SerializeField] private Inventory _playerInventory;
    private ToggleMenuInput _toggleMenuInput;
    private PlayerHealth _health;

    public void Bind(ToggleMenuInput menuInput, PlayerHealth health)
    {
        _toggleMenuInput = menuInput;
        _health = health;
    }

    public void Respawn()
    {
        CloseMenu();
        if (_health != null)
            _health.RespawnAtDeathPosition();
    }

    public void ResetGame()
    {
        CloseMenu();
        GameReset.ResetPlayerState(_playerInventory);
        GameReset.ResetClock();

        if (_health == null)
            return;

        PlayerSceneData.PendingSpawnPosition = _health.RespawnPosition;
        PlayerSceneData.HasPendingSpawn = true;
        LevelChanger.ChangeLevel(_health.RespawnScene);
        GameReset.ClearAllSaveFiles();
    }

    private void CloseMenu()
    {
        GameClock.Instance?.ResumeGame();
        if (_toggleMenuInput != null)
            _toggleMenuInput.CloseMenu();
        else
            gameObject.SetActive(false);
    }
}
