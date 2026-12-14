using GameOverlay.Settings;

namespace GameOverlay.Overlay;

/// <summary>Where the overlay's top-left corner goes for a 3×3 grid position. Pure, all values in physical pixels.</summary>
public static class OverlayPlacement
{
    /// <param name="offsetX">Distance from the left/right edge; ignored when centred horizontally.</param>
    /// <param name="offsetY">Distance from the top/bottom edge; ignored when centred vertically.</param>
    public static (int X, int Y) Compute(int areaLeft, int areaTop, int areaWidth, int areaHeight,
        int width, int height, Corner position, int offsetX, int offsetY)
    {
        var (col, row) = Cell(position);
        int x = col switch
        {
            0 => areaLeft + offsetX,
            1 => areaLeft + (areaWidth - width) / 2,
            _ => areaLeft + areaWidth - width - offsetX,
        };
        int y = row switch
        {
            0 => areaTop + offsetY,
            1 => areaTop + (areaHeight - height) / 2,
            _ => areaTop + areaHeight - height - offsetY,
        };
        return (x, y);
    }

    /// <summary>(column, row), each 0..2.</summary>
    public static (int Col, int Row) Cell(Corner position) => position switch
    {
        Corner.TopLeft => (0, 0), Corner.TopCenter => (1, 0), Corner.TopRight => (2, 0),
        Corner.MiddleLeft => (0, 1), Corner.Center => (1, 1), Corner.MiddleRight => (2, 1),
        Corner.BottomLeft => (0, 2), Corner.BottomCenter => (1, 2), Corner.BottomRight => (2, 2),
        _ => (0, 0),
    };

    public static Corner FromCell(int col, int row) => (col, row) switch
    {
        (0, 0) => Corner.TopLeft, (1, 0) => Corner.TopCenter, (2, 0) => Corner.TopRight,
        (0, 1) => Corner.MiddleLeft, (1, 1) => Corner.Center, (2, 1) => Corner.MiddleRight,
        (0, 2) => Corner.BottomLeft, (1, 2) => Corner.BottomCenter, _ => Corner.BottomRight,
    };
}
