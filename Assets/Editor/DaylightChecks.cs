using UnityEditor;
using UnityEngine;
using UnityEngine.Assertions;

public static class DaylightChecks
{
    [MenuItem("Tools/Weather/Run Daylight Checks")]
    public static void Run()
    {
        var settings = AssetDatabase.LoadAssetAtPath<DaylightSettings>("Assets/Core/Outside/DaylightSettings.asset");
        Assert.IsNotNull(settings);
        var data = new SerializedObject(settings);
        float day = data.FindProperty("_dayLightIntensity").floatValue;
        float night = data.FindProperty("_nightLightIntensity").floatValue;
        Color dayColor = data.FindProperty("_dayTimeLight").colorValue;
        Color nightColor = data.FindProperty("_nightTimeLight").colorValue;
        Color rainTint = data.FindProperty("_rainOverlay").colorValue;
        float dawnStart = data.FindProperty("_sunriseStartHour24h").floatValue;
        float dawnEnd = data.FindProperty("_sunriseEndHour24h").floatValue;
        float duskStart = data.FindProperty("_sunsetStartHour24h").floatValue;
        float duskEnd = data.FindProperty("_sunsetEndHour24h").floatValue;
        Gradient dawn = data.FindProperty("_sunrise").gradientValue;
        Gradient dusk = data.FindProperty("_sunset").gradientValue;
        Assert.IsTrue(settings.UpdateIntervalGameMinutes >= 1);
        Assert.IsTrue(0f <= dawnStart && dawnStart < dawnEnd && dawnEnd <= duskStart && duskStart < duskEnd && duskEnd <= 24f);

        Check(settings, dawnStart / 2f, night, nightColor);
        Check(settings, dawnStart, night, dawn.Evaluate(0f));
        Check(settings, (dawnStart + dawnEnd) / 2f, (night + day) / 2f, dawn.Evaluate(0.5f));
        Check(settings, dawnEnd, day, dayColor);
        Check(settings, (dawnEnd + duskStart) / 2f, day, dayColor);
        Check(settings, duskStart, day, dusk.Evaluate(0f));
        Check(settings, (duskStart + duskEnd) / 2f, (night + day) / 2f, dusk.Evaluate(0.5f));
        if (duskEnd < 24f) Check(settings, duskEnd, night, nightColor);

        // Minute precision, rain changes in every phase, and midnight wrapping.
        for (int minute = 0; minute < 24 * 60; minute++)
        {
            float hour = minute / 60f;
            settings.Evaluate(hour, false, out float clearIntensity, out Color clearColor);
            settings.Evaluate(hour, true, out float wetIntensity, out Color wetColor);
            Assert.IsTrue(!float.IsNaN(clearIntensity) && !float.IsInfinity(clearIntensity));
            Assert.IsTrue(clearIntensity >= Mathf.Min(day, night) - 0.0001f && clearIntensity <= Mathf.Max(day, night) + 0.0001f);
            Assert.AreApproximatelyEqual(clearIntensity, wetIntensity);
            CheckColor(clearColor * rainTint, wetColor);
            settings.Evaluate(hour + 24f, false, out float wrappedIntensity, out Color wrappedColor);
            Assert.IsTrue(Mathf.Abs(clearIntensity - wrappedIntensity) < 0.0001f);
            CheckColor(clearColor, wrappedColor);
        }
        Debug.Log("Daylight checks passed: shared asset, phase boundaries/midpoints, minute precision, rain tint and midnight wrapping. Play-test scene lights, local multipliers, disable/re-enable and interrupted fades.");
    }

    private static void Check(DaylightSettings settings, float hour, float expectedIntensity, Color expectedColor)
    {
        settings.Evaluate(hour, false, out float intensity, out Color color);
        Assert.AreApproximatelyEqual(expectedIntensity, intensity);
        CheckColor(expectedColor, color);
    }

    private static void CheckColor(Color expected, Color actual)
    {
        Assert.IsTrue(Mathf.Abs(expected.r - actual.r) < 0.0001f);
        Assert.IsTrue(Mathf.Abs(expected.g - actual.g) < 0.0001f);
        Assert.IsTrue(Mathf.Abs(expected.b - actual.b) < 0.0001f);
        Assert.IsTrue(Mathf.Abs(expected.a - actual.a) < 0.0001f);
    }
}
