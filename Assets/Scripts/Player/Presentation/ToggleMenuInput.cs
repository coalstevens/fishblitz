using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInput))]
public class ToggleMenuInput : MonoBehaviour
{
    private GameObject _gameMenu;
    private PlayerInput _playerInput;
    private bool _isMenuOpen = false;

    private void Awake()
    {
        _playerInput = GetComponent<PlayerInput>();
    }

    public void BindMenu(GameObject menu)
    {
        CloseMenu();
        _gameMenu = menu;
        _gameMenu.SetActive(false);
    }

    public void UnbindMenu(GameObject menu)
    {
        if (_gameMenu != menu) return;
        CloseMenu();
        _gameMenu = null;
    }

    private void OnDisable() => CloseMenu();

    private void OnToggleMenu()
    {
        if (_gameMenu == null)
            return;

        if (!_isMenuOpen)
        {
            _isMenuOpen = true;
            _gameMenu.SetActive(true);
            SwitchToMenuMap();
        }
        else
        {
            CloseMenu();
        }
    }

    public void CloseMenu()
    {
        if (!_isMenuOpen)
            return;

        _isMenuOpen = false;
        if (_gameMenu != null) _gameMenu.SetActive(false);
        SwitchToPlayerMap();
    }

    private void SwitchToMenuMap() => SwitchToMap("Menu");

    private void SwitchToPlayerMap() => SwitchToMap("Player");

    private void SwitchToMap(string map)
    {
        if (_playerInput == null || !_playerInput.isActiveAndEnabled || _playerInput.currentActionMap?.name == map)
            return;

        bool wasActive = _playerInput.inputIsActive;
        _playerInput.SwitchCurrentActionMap(map);
        if (!wasActive) _playerInput.DeactivateInput();
    }
}