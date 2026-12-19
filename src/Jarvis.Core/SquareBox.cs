namespace Jarvis.Core;

/// <summary>The part of a box being dragged; None is the middle, which moves it.</summary>
public enum BoxEdge { None, Left, Right, Top, TopLeft, TopRight, Bottom, BottomLeft, BottomRight }

/// <summary>A box on the screen in pixels, laid out as Windows' RECT.</summary>
public readonly record struct Box(int Left, int Top, int Right, int Bottom);

/// <summary>Moves a box by its middle and resizes it by its sides and corners, keeping it square.</summary>
public static class SquareBox
{
    /// <summary>Which side or corner is at a point in a square box, or None in the middle.</summary>
    /// <param name="side">How far from an edge its side can be grabbed.</param>
    /// <param name="corner">How far from both edges a corner can be grabbed.</param>
    public static BoxEdge EdgeAt(double x, double y, double size, double side, double corner)
    {
        double fromRight = size - x, fromBottom = size - y;
        if (Math.Min(x, fromRight) < corner && Math.Min(y, fromBottom) < corner)
            return (x < fromRight, y < fromBottom) switch
            {
                (true, true) => BoxEdge.TopLeft,
                (false, true) => BoxEdge.TopRight,
                (true, false) => BoxEdge.BottomLeft,
                _ => BoxEdge.BottomRight,
            };
        return x < side ? BoxEdge.Left
            : fromRight < side ? BoxEdge.Right
            : y < side ? BoxEdge.Top
            : fromBottom < side ? BoxEdge.Bottom
            : BoxEdge.None;
    }

    /// <summary>
    /// Where a box ends up when the mouse has dragged part of it this far. The corner opposite
    /// a dragged one stays put; for a side, the opposite side does, and the box grows evenly across.
    /// </summary>
    public static Box Drag(Box box, BoxEdge dragged, int right, int down, int min, int max)
    {
        if (dragged == BoxEdge.None) return new Box(box.Left + right, box.Top + down, box.Right + right, box.Bottom + down);
        if (dragged is BoxEdge.Left or BoxEdge.TopLeft or BoxEdge.BottomLeft) box = box with { Left = box.Left + right };
        if (dragged is BoxEdge.Right or BoxEdge.TopRight or BoxEdge.BottomRight) box = box with { Right = box.Right + right };
        if (dragged is BoxEdge.Top or BoxEdge.TopLeft or BoxEdge.TopRight) box = box with { Top = box.Top + down };
        if (dragged is BoxEdge.Bottom or BoxEdge.BottomLeft or BoxEdge.BottomRight) box = box with { Bottom = box.Bottom + down };

        int width = box.Right - box.Left, height = box.Bottom - box.Top;
        int size = Math.Clamp(dragged switch
        {
            BoxEdge.Left or BoxEdge.Right => width,
            BoxEdge.Top or BoxEdge.Bottom => height,
            _ => Math.Max(width, height),
        }, min, max);

        int left = dragged switch
        {
            BoxEdge.Left or BoxEdge.TopLeft or BoxEdge.BottomLeft => box.Right - size,
            BoxEdge.Top or BoxEdge.Bottom => box.Left + width / 2 - size / 2,
            _ => box.Left,
        };
        int top = dragged switch
        {
            BoxEdge.Top or BoxEdge.TopLeft or BoxEdge.TopRight => box.Bottom - size,
            BoxEdge.Left or BoxEdge.Right => box.Top + height / 2 - size / 2,
            _ => box.Top,
        };
        return new Box(left, top, left + size, top + size);
    }
}
