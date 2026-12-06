namespace HalfLifeModelViewer.Rendering;

/// <summary>
/// 稳定的帧率上限。按真实经过时间累计“额度”，够一个目标间隔才允许绘制一帧；
/// 用累计额度而不是“据上次绘制是否够一个间隔”判断，可以避免合成节拍与目标间隔
/// 不同频时整帧被丢弃（例如 165 Hz 显示器上 144 上限退化成 82、30 上限退化成 27）。
/// </summary>
public sealed class FrameRateLimiter
{
    /// <summary>允许节拍比目标间隔早到的最大时间，抵消高精度计时与合成节拍的抖动。</summary>
    private const double MaximumToleranceSeconds = 0.001;

    private double _budget;
    private TimeSpan _lastTick;

    /// <summary>目标帧率上限，0 表示不限帧。负值按 0 处理。</summary>
    public int FrameRateLimit { get; set; }

    /// <summary>重新对齐时间基准并清空累计额度；初始化、切换上限或恢复渲染后调用。</summary>
    public void Reset(TimeSpan now)
    {
        _lastTick = now;
        _budget = 0;
    }

    /// <summary>
    /// 判断当前节拍是否应绘制一帧，并推进内部时间基准。
    /// 不限帧时总是返回 true；达到上限时只丢弃当前节拍，不改变时间基准。
    /// </summary>
    public bool ShouldRender(TimeSpan now)
    {
        int limit = FrameRateLimit;
        if (limit <= 0)
        {
            _lastTick = now;
            return true;
        }

        double interval = 1.0 / limit;
        double tolerance = Math.Min(MaximumToleranceSeconds, interval * 0.1);
        _budget += (now - _lastTick).TotalSeconds;
        _lastTick = now;

        if (_budget + tolerance < interval)
        {
            return false;
        }

        // 保留跨过多个合成节拍的额度，但最多多留一个间隔，避免恢复渲染后连续补帧。
        _budget = Math.Min(_budget - interval, interval);
        return true;
    }
}
