using UnityEngine;

/// <summary>Shared pixel-space frame geometry for dialogue, requests and tooltip content.</summary>
public static class ChatBubbleGeometry
{
    public const float Ppu = 32f;

    public static Vector2 Measure(Vector2 contentPixels, Vector2Int padding, SpriteRenderer[] pieces, SpriteRenderer tail)
    {
        return new Vector2(
            Mathf.Max(Mathf.Ceil(contentPixels.x + 2f * padding.x), 2f * pieces[0].sprite.rect.width + tail.sprite.rect.width),
            Mathf.Max(Mathf.Ceil(contentPixels.y + 2f * padding.y), pieces[0].sprite.rect.height + pieces[6].sprite.rect.height + 1f));
    }

    public static Rect Position(Vector2 sizePixels, SpriteRenderer[] pieces, SpriteRenderer tail,
        bool flipped, float tipPixels, float anchorX, float bottom, out float tailInset)
    {
        float side = pieces[0].sprite.rect.width;
        float tailWidth = tail.sprite.rect.width;
        float infill = sizePixels.x - 2f * side;
        float normal = Mathf.Clamp(Mathf.Round(infill / 3f - tailWidth * 0.5f), 0f, infill - tailWidth);
        tailInset = flipped ? infill - tailWidth - normal : normal;
        float tip = Mathf.Clamp(tipPixels, 0f, tailWidth);
        float left = anchorX - side - tailInset - (flipped ? tailWidth - tip : tip);
        tail.flipX = flipped;
        return new Rect(left / Ppu, bottom / Ppu, sizePixels.x / Ppu, sizePixels.y / Ppu);
    }

    public static void Draw(SpriteRenderer[] pieces, SpriteRenderer tail, SpriteRenderer afterTail,
        Rect rect, float tailInset, float overlapPixels)
    {
        float left = rect.xMin * Ppu, bottom = rect.yMin * Ppu;
        float width = rect.width * Ppu, height = rect.height * Ppu;
        float side = pieces[0].sprite.rect.width;
        float bottomHeight = pieces[0].sprite.rect.height, topHeight = pieces[6].sprite.rect.height;
        float y = bottom;
        for (int row = 0; row < 3; row++)
        {
            float h = row == 0 ? bottomHeight : row == 2 ? topHeight : height - bottomHeight - topHeight;
            Place(pieces[row * 3], left, y, side, h);
            Place(pieces[row * 3 + 2], left + width - side, y, side, h);
            y += h;
        }
        float infillLeft = left + side, infill = width - 2f * side;
        float tailLeft = infillLeft + tailInset, tailWidth = tail.sprite.rect.width;
        float lower = pieces[1].sprite.rect.height, upper = pieces[7].sprite.rect.height;
        Place(pieces[4], infillLeft, bottom + lower, infill, height - lower - upper);
        Place(pieces[7], infillLeft, bottom + height - upper, infill, upper);
        Place(pieces[1], infillLeft, bottom, tailInset, lower);
        float after = infill - tailInset - tailWidth;
        Place(afterTail, tailLeft + tailWidth, bottom, after, lower);
        pieces[1].enabled = tailInset > 0f;
        afterTail.enabled = after > 0f;
        Place(tail, tailLeft, bottom + overlapPixels - tail.sprite.rect.height, tailWidth, tail.sprite.rect.height);
    }

    private static void Place(SpriteRenderer renderer, float x, float y, float width, float height)
    {
        Sprite sprite = renderer.sprite;
        Vector3 scale = new Vector3(width / sprite.rect.width, height / sprite.rect.height, 1f);
        Vector3 pivot = Vector3.Scale(sprite.bounds.center, scale);
        if (renderer.flipX) pivot.x = -pivot.x;
        if (renderer.flipY) pivot.y = -pivot.y;
        renderer.transform.localScale = scale;
        renderer.transform.localPosition = new Vector3((x + width * 0.5f) / Ppu, (y + height * 0.5f) / Ppu, 0f) - pivot;
    }
}

public interface IPlayerOcclusionVisual
{
    void SetOcclusionOpacity(float opacity);
}
