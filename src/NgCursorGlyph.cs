using System;

namespace RDA
{
    // Shared opaque bracket geometry. One-unit hairlines can drop between texels
    // when a cockpit page is downsampled; broad strokes and short caps retain coverage.
    // Coordinates stay centered on the actual hit-test point, including at scope edges.
    internal readonly struct CursorStroke
    {
        internal readonly float X, Y, Width, Height;
        internal CursorStroke(float x, float y, float width, float height)
        { X = x; Y = y; Width = width; Height = height; }
        internal CursorStroke Expand(float amount) =>
            new CursorStroke(X - amount, Y - amount, Width + 2 * amount, Height + 2 * amount);
    }

    internal static class NgCursorGlyph
    {
        internal const int StrokeCount = 6;
        internal const float Outline = .75f;
        internal static CursorStroke Stroke(int index) => index switch
        {
            0 => new CursorStroke(-6f, -5f, 2.5f, 10f),
            1 => new CursorStroke(3.5f, -5f, 2.5f, 10f),
            2 => new CursorStroke(-6f, -5f, 3.5f, 2.5f),
            3 => new CursorStroke(-6f, 2.5f, 3.5f, 2.5f),
            4 => new CursorStroke(2.5f, -5f, 3.5f, 2.5f),
            5 => new CursorStroke(2.5f, 2.5f, 3.5f, 2.5f),
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
    }
}
