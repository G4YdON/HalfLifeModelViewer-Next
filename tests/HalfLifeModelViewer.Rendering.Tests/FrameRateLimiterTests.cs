using Xunit;

namespace HalfLifeModelViewer.Rendering.Tests;

public sealed class FrameRateLimiterTests
{
    [Theory]
    [InlineData(165, 30)]
    [InlineData(165, 60)]
    [InlineData(165, 90)]
    [InlineData(165, 120)]
    [InlineData(165, 144)]
    [InlineData(144, 144)]
    [InlineData(240, 240)]
    [InlineData(60, 30)]
    public void AverageRateReachesLimitWhenRefreshAllows(int refreshRate, int limit)
    {
        double fps = Measure(refreshRate, limit, seconds: 10.0);

        Assert.InRange(fps, limit - 1.0, limit + 1.0);
    }

    [Theory]
    [InlineData(60, 144)]
    [InlineData(60, 240)]
    [InlineData(144, 240)]
    public void RateNeverExceedsRefreshRate(int refreshRate, int limit)
    {
        double fps = Measure(refreshRate, limit, seconds: 10.0);

        Assert.InRange(fps, refreshRate - 1.0, refreshRate + 1.0);
    }

    [Fact]
    public void UnlimitedLimitRendersEveryTick()
    {
        var limiter = new FrameRateLimiter { FrameRateLimit = 0 };
        limiter.Reset(TimeSpan.Zero);

        int frames = 0;
        for (int i = 1; i <= 100; i++)
        {
            if (limiter.ShouldRender(TimeSpan.FromMilliseconds(i * 7.0)))
            {
                frames++;
            }
        }

        Assert.Equal(100, frames);
    }

    [Fact]
    public void JitteredTicksDoNotDropToHalfRate()
    {
        // 165 Hz 节拍相对 144 FPS 的目标间隔（约 6.944 ms）总是略早，
        // 旧实现会在“间隔是否已够”的判断里每隔一帧丢弃一次，实际只有 82 FPS。
        var limiter = new FrameRateLimiter { FrameRateLimit = 144 };
        limiter.Reset(TimeSpan.Zero);

        var now = TimeSpan.Zero;
        int frames = 0;
        for (int i = 0; i < 1650; i++)
        {
            now += TimeSpan.FromMilliseconds(i % 2 == 0 ? 6.36 : 5.76);
            if (limiter.ShouldRender(now))
            {
                frames++;
            }
        }

        double fps = frames / now.TotalSeconds;
        Assert.InRange(fps, 143.0, 145.0);
    }

    private static double Measure(int refreshRate, int limit, double seconds)
    {
        var limiter = new FrameRateLimiter { FrameRateLimit = limit };
        limiter.Reset(TimeSpan.Zero);

        var tick = TimeSpan.FromSeconds(1.0 / refreshRate);
        var now = TimeSpan.Zero;
        int frames = 0;
        int ticks = (int)Math.Round(refreshRate * seconds);
        for (int i = 0; i < ticks; i++)
        {
            now += tick;
            if (limiter.ShouldRender(now))
            {
                frames++;
            }
        }

        return frames / now.TotalSeconds;
    }
}
