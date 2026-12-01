namespace HalfLifeModelViewer_Next.Controls;

/// <summary>一帧的统计快照，供状态栏与控制条显示。</summary>
public readonly record struct SceneStatistics(
    float FramesPerSecond,
    int TriangleCount,
    float CameraDistance,
    int SequenceIndex,
    string SequenceName,
    float Frame,
    int FrameCount,
    int PixelWidth,
    int PixelHeight);
