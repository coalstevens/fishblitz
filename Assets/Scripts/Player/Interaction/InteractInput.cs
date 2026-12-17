using UnityEngine;

[RequireComponent(typeof(PlayerEnergyManager))]
[RequireComponent(typeof(PlayerCarry))]
[RequireComponent(typeof(PlayerCursor))]
public class InteractInput : MonoBehaviour
{
    public interface IInteractable
    {
        /// <summary>
        /// Returns false if the object ignores the command.
        /// </summary>
        public bool CursorInteract(Vector3 cursorLocation);
    }

    [SerializeField] private Inventory _inventory;
    [SerializeField] private Logger _logger = new();
    private PlayerCursor _playerCursor;
    private PlayerCarry _playerCarry;
    public event System.Action<string> InteractAttempted;

    private void OnEnable()
    {
        _playerCarry = GetComponent<PlayerCarry>();
        _playerCursor = GetComponent<PlayerCursor>();
    }

    private void OnInteract()
    {
        // returns if player is not idle or walking
        if (!PlayerState.Instance.CanInteract())
        {
            InteractAttempted?.Invoke("player_state_blocked");
            _logger.Info("Attempted to interact but player state does not allow.");
            return;
        }

        // Check for an interactable object
        IInteractable interactable = _playerCursor.FindTarget<IInteractable>();
        if (interactable == null)
        {
            InteractAttempted?.Invoke("no_target");
            _logger.Info("Attempted to interact but there is no item under cursor.");
            return;
        }
        string name = interactable is MonoBehaviour mb ? mb.gameObject.name : "";

        // Hand-carrying permits heavy-object interactions and doors; the state gate above still blocks barrowing.
        if (_playerCarry.IsCarrying.Value && interactable is not IWeighty
            && interactable is not IWeightyObjectReceiver && interactable is not IWeightyObjectSource
            && interactable is not SceneTransition)
        {
            InteractAttempted?.Invoke("carrying_restriction");
            _logger.Info($"Can't interact with {name} while carrying.");
            return;
        }

        if (interactable?.CursorInteract(_playerCursor.ResolvePoint) == true)
        {
            InteractAttempted?.Invoke("accepted");
            _logger.Info($"Interacting with {name}");
            return;
        }
        InteractAttempted?.Invoke("target_rejected");
    }
}