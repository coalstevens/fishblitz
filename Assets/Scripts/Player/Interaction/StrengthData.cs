using UnityEngine;
using UnityEngine.Assertions;

[CreateAssetMenu(fileName = "NewStrengthData", menuName = "Player/StrengthData")]
public class StrengthData : ScriptableObject
{
    [System.Serializable]
    public struct LevelConfig
    {
        public int PickupsRequired;
        public int CarryCapacity;
        public string LevelUpMessage;
    }

    [SerializeField] private LevelConfig[] _levels = { new LevelConfig { CarryCapacity = 1 } };
    [Tooltip("X: zero-based strength level. Y: carrying penalty scale (1 = full penalty, 0 = none).")]
    [SerializeField] private AnimationCurve _carryingPenaltyScaleByLevel = AnimationCurve.Linear(0f, 1f, 5f, 0.5f);

    public int LevelCount => _levels.Length;

    public int GetLevel(int totalPickups)
    {
        for (int i = _levels.Length - 1; i >= 0; i--)
        {
            if (totalPickups >= _levels[i].PickupsRequired)
                return i;
        }
        return 0;
    }

    public LevelConfig GetLevelConfig(int level)
    {
        Assert.IsTrue(_levels != null && _levels.Length > 0);
        return _levels[Mathf.Clamp(level, 0, _levels.Length - 1)];
    }

    public float GetCarryingPenaltyScale(int level)
    {
        Assert.IsTrue(level >= 0 && level < LevelCount);
        Assert.IsNotNull(_carryingPenaltyScaleByLevel);
        float scale = _carryingPenaltyScaleByLevel.Evaluate(level);
        Assert.IsTrue(scale >= 0f && scale <= 1f, "Strength penalty scale must be between zero and one.");
        return scale;
    }

    public void ValidateConfiguration()
    {
        Assert.IsTrue(_levels != null && _levels.Length > 0);
        float previousScale = 1f;
        for (int i = 0; i < _levels.Length; i++)
        {
            Assert.IsTrue(_levels[i].CarryCapacity > 0);
            Assert.IsTrue(i == 0 || _levels[i].CarryCapacity >= _levels[i - 1].CarryCapacity);
            Assert.IsTrue(i == 0 ? _levels[i].PickupsRequired == 0
                : _levels[i].PickupsRequired > _levels[i - 1].PickupsRequired);
            float scale = GetCarryingPenaltyScale(i);
            Assert.IsTrue(scale <= previousScale, "Higher strength must not increase the carrying penalty.");
            previousScale = scale;
        }
    }

    private void OnValidate() => ValidateConfiguration();
}
