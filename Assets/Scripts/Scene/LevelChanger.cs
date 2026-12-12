using OysterUtils;
using UnityEngine;

public class LevelChanger : MonoBehaviour
{
    [SerializeField, RequireSceneInBuild] private SceneReference _toScene;
    [Tooltip("Required SceneSpawn ID in the destination scene.")]
    [SerializeField] private string _destinationSpawnId;
    [Tooltip("Region boundary only: saves this world, clears wilderness and ends the TWN run.")]
    [SerializeField] private bool _endsTwnRun;
    [SerializeField] private SoundData _sound;
    [SerializeField] private AudioSource _audioSource;

    public string DestinationScene => _toScene.SceneName;
    public string DestinationSpawnId => _destinationSpawnId;
    public bool EndsTwnRun => _endsTwnRun;

    public bool TryTravel()
    {
        if (Bootstrapper.IsStandaloneScene || SmoothSceneManager.IsLoading || !_toScene.IsValid)
            return false;
        if (_endsTwnRun && TheWayNorth.Instance == null)
        {
            Debug.LogError("Cannot end TWN run: TheWayNorth manager is missing.", this);
            return false;
        }

        if (string.IsNullOrWhiteSpace(_destinationSpawnId))
        {
            Debug.LogError($"Connection to {DestinationScene} needs a destination spawn ID.", this);
            return false;
        }
        SceneArrival.Request(DestinationScene, _destinationSpawnId);

        if (!SmoothSceneManager.TryLoadScene(DestinationScene,
                afterSourceSaved: _endsTwnRun ? () => TheWayNorth.Instance.EndRun() : null))
        {
            SceneArrival.Clear();
            PlayerSceneData.HasPendingSpawn = false;
            return false;
        }
        if (_sound != null) AudioManager.PlaySFX(_audioSource, _sound);
        return true;
    }

    public static void ChangeLevel(string sceneName) => SmoothSceneManager.LoadScene(sceneName);
    public static void ChangeLevel(SceneReference scene) => ChangeLevel(scene.SceneName);

    private void OnDrawGizmos()
    {
#if UNITY_EDITOR
        string spawn = string.IsNullOrWhiteSpace(_destinationSpawnId) ? "MISSING SPAWN ID" : _destinationSpawnId;
        UnityEditor.Handles.Label(transform.position + Vector3.up * 0.5f,
            $"→ {DestinationScene} / {spawn}" + (_endsTwnRun ? " · ENDS TWN RUN" : ""),
            UnityEditor.EditorStyles.whiteBoldLabel);
#endif
    }
}
