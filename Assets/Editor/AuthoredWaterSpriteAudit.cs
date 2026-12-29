using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only asset inspection. Writes contact sheets to the OS temp directory, never Assets.</summary>
public static class AuthoredWaterSpriteAudit
{
    private const string Water = "Assets/Art/World/Tilemaps/Water/FullWater.aseprite";
    private const string Banks = "Assets/Art/World/Tilemaps/Transitions/GrassToWater/Banks.aseprite";

    [InitializeOnLoadMethod]
    private static void InspectOnce()
    {
        const string key = "AuthoredWaterSpriteAudit.v1";
        if (SessionState.GetBool(key, false)) return;
        SessionState.SetBool(key, true);
        EditorApplication.delayCall += Export;
    }

    [MenuItem("Tools/Tiles/Inspect Authored Water Sprites")]
    public static void Export()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        ExportSheet(Water, "fishblitz-authored-water");
        ExportSheet(Banks, "fishblitz-authored-banks");
    }

    private static void ExportSheet(string path, string filename)
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>()
            .Where(s => s.rect.size == new Vector2(32, 32))
            .OrderBy(s => int.TryParse(s.name.Substring(s.name.LastIndexOf('_') + 1), out int index) ? index : -1)
            .ToArray();
        if (sprites.Length == 0) throw new InvalidOperationException("No authored 32x32 sprites at " + path);
        var sheet = new Texture2D(256, ((sprites.Length + 7) / 8) * 32, TextureFormat.RGBA32, false);
        sheet.SetPixels32(new Color32[sheet.width * sheet.height]);
        try
        {
            for (int i = 0; i < sprites.Length; i++)
            {
                var sprite = sprites[i];
                var texture = sprite.texture;
                var rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
                var previous = RenderTexture.active;
                var readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
                try
                {
                    Graphics.Blit(texture, rt);
                    RenderTexture.active = rt;
                    readable.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                    readable.Apply();
                    // textureRect is trimmed to the tight mesh, even for unpacked sprites.
                    // Read the original full rect so transparent margins and sprite alignment survive inspection.
                    if (sprite.packed) throw new InvalidOperationException("Inspect unpacked source sprites, not a packed atlas: " + sprite.name);
                    var rect = sprite.rect;
                    sheet.SetPixels(i % 8 * 32, sheet.height - (i / 8 + 1) * 32, 32, 32,
                        readable.GetPixels((int)rect.x, (int)rect.y, 32, 32));
                }
                finally
                {
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(rt);
                    UnityEngine.Object.DestroyImmediate(readable);
                }
            }
            sheet.Apply();
            string destination = Path.Combine(Path.GetTempPath(), filename);
            File.WriteAllBytes(destination + ".png", sheet.EncodeToPNG());
            File.WriteAllLines(destination + ".txt", sprites.Select(s => s.name + " " + s.rect));
            Debug.Log("Authored sprite inspection: " + destination + ".png. Source assets and scenes unchanged.");
        }
        finally { UnityEngine.Object.DestroyImmediate(sheet); }
    }
}
