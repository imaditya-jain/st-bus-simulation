using System.Diagnostics;

/// <summary>
/// The world streamer's time slice. WorldStreamer starts it each frame with the milliseconds it may spend, and the
/// builders (TileBuilder's loops, CorridorBuilder's steps) yield as soon as it is used up, so building the land ahead never
/// takes a frame of its own (a 512 m terrain tile is 0.3-1 s of work on a PC, more on a phone). Outside a slice (the start
/// area, the editor's preview) it never runs out.
/// </summary>
public static class StreamClock
{
    static readonly Stopwatch sw = new Stopwatch();
    static double budget = double.MaxValue;

    public static void Begin(double ms) { budget = ms; sw.Restart(); }
    public static void End() { budget = double.MaxValue; }
    /// <summary>True once this frame's slice is spent (never outside a slice).</summary>
    public static bool Over => budget < double.MaxValue && sw.Elapsed.TotalMilliseconds >= budget;
    /// <summary>Milliseconds since the slice began.</summary>
    public static double Ms => sw.Elapsed.TotalMilliseconds;
}
