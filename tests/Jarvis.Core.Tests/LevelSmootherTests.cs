using Jarvis.Core;
using Xunit;

namespace Jarvis.Core.Tests;

public class LevelSmootherTests
{
    [Theory]
    [InlineData(0f, 0)]
    [InlineData(float.NaN, 0)]
    [InlineData(0.001f, 0)]
    [InlineData(1f, 1)]
    public void Normalizes_the_ends(float peak, double expected) =>
        Assert.Equal(expected, LevelSmoother.Normalize(peak));

    [Fact]
    public void Rises_faster_than_it_falls()
    {
        var smoother = new LevelSmoother();
        double risen = smoother.Update(1f, 0.05);
        for (int i = 0; i < 100; i++) smoother.Update(1f, 0.05);
        double fallen = 1 - smoother.Update(0f, 0.05);
        Assert.True(risen > fallen);
    }
}
