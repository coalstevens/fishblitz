using UnityEngine;

/// <summary>Chooses integer artwork scaling independently of the game window size.</summary>
internal static class DisplayPixelScale
{
    internal static int ResolveCurrentDisplay(float referenceDpi = 122f,
        int referenceHeight = 1440, int referenceScale = 2, int maximumScale = 8)
    {
        float dpi = 0f;
        int height = 0;
#if UNITY_EDITOR || UNITY_STANDALONE
        // This API is only supported in the Editor and desktop standalone players.
        DisplayInfo display = Screen.mainWindowDisplayInfo;
        dpi = display.physicalDpi;
        height = display.height > 0 ? display.height : Screen.currentResolution.height;
#elif !UNITY_WEBGL
        dpi = Screen.dpi;
        height = Screen.currentResolution.height;
#endif
        // WebGL has no reliable physical-display metrics. Keep the reference scale;
        // using canvas height here would make resizing change artwork/UI scale.
        return Resolve(dpi, height, referenceDpi, referenceHeight, referenceScale, maximumScale);
    }

    internal static bool HasUsableDpi(float dpi)
    {
        // Reject missing, non-finite, and implausible reports. Plausible but incorrect
        // OS/driver reports cannot be distinguished from real measurements.
        return !float.IsNaN(dpi) && !float.IsInfinity(dpi) && dpi >= 50f && dpi <= 1000f;
    }

    internal static int Resolve(float dpi, int displayHeight, float referenceDpi,
        int referenceHeight, int referenceScale, int maximumScale)
    {
        float ratio = HasUsableDpi(dpi)
            ? dpi / Mathf.Max(1f, referenceDpi)
            : displayHeight > 0 ? (float)displayHeight / Mathf.Max(1, referenceHeight) : 1f;

        return Mathf.Clamp(Mathf.FloorToInt(referenceScale * ratio + 0.5f), 1,
            Mathf.Max(1, maximumScale));
    }
}
