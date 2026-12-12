using UnityEngine;

[RequireComponent(typeof(DialogueController))]
public class PlayerDialogue : MonoBehaviour
{
    public static PlayerDialogue Instance;
    private DialogueController _characterDialogueController;
    
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Awake()
    {
        Instance = this;
        _characterDialogueController = GetComponent<DialogueController>();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public void PostMessage(string message) 
    {
        if (_characterDialogueController == null)
        {
            Debug.LogError("CharacterDialogueController is not assigned!");
            return;
        }
        _characterDialogueController.PostMessage(message);
    }
}

