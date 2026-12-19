using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class SquareBoxTests
{
    [Theory]
    [InlineData(2, 2, BoxEdge.TopLeft)]
    [InlineData(380, 5, BoxEdge.TopRight)]
    [InlineData(20, 399, BoxEdge.BottomLeft)]
    [InlineData(385, 385, BoxEdge.BottomRight)]
    [InlineData(3, 200, BoxEdge.Left)]
    [InlineData(398, 200, BoxEdge.Right)]
    [InlineData(200, 0, BoxEdge.Top)]
    [InlineData(200, 395, BoxEdge.Bottom)]
    [InlineData(200, 200, BoxEdge.None)]
    [InlineData(15, 200, BoxEdge.None)]
    public void Finds_what_the_mouse_is_on(double x, double y, BoxEdge expected) =>
        Assert.Equal(expected, SquareBox.EdgeAt(x, y, size: 400, side: 10, corner: 24));

    // The box starts at 100..500 both ways.
    [Theory]
    [InlineData(BoxEdge.None, 30, -20, 130, 80, 530, 480)]
    [InlineData(BoxEdge.BottomRight, 100, 50, 100, 100, 600, 600)]
    [InlineData(BoxEdge.TopLeft, -100, -50, 0, 0, 500, 500)]
    [InlineData(BoxEdge.TopRight, -100, 100, 100, 200, 400, 500)]
    [InlineData(BoxEdge.BottomLeft, 100, -150, 200, 100, 500, 400)]
    [InlineData(BoxEdge.Right, 100, 999, 100, 50, 600, 550)]
    [InlineData(BoxEdge.Left, 100, 999, 200, 150, 500, 450)]
    [InlineData(BoxEdge.Top, 999, 100, 150, 200, 450, 500)]
    [InlineData(BoxEdge.Bottom, 999, 100, 50, 100, 550, 600)]
    public void Stays_square_and_anchored(BoxEdge dragged, int right, int down, int l, int t, int r, int b) =>
        Assert.Equal(new Box(l, t, r, b), SquareBox.Drag(new Box(100, 100, 500, 500), dragged, right, down, 160, 900));

    [Fact]
    public void Stops_at_the_smallest_and_largest_size()
    {
        var box = new Box(100, 100, 500, 500);
        // Dragged past the opposite corner, the box must not flip over or move.
        Assert.Equal(new Box(340, 340, 500, 500), SquareBox.Drag(box, BoxEdge.TopLeft, 700, 700, 160, 900));
        Assert.Equal(new Box(100, 100, 1000, 1000), SquareBox.Drag(box, BoxEdge.BottomRight, 3000, 3000, 160, 900));
    }
}
