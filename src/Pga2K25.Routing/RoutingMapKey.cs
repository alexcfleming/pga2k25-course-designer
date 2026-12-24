using SkiaSharp;

namespace Pga2K25.Routing;

/// <summary>A mark the routing map draws, for its key.</summary>
public enum RoutingMark { Par3, Par4, Par5, OutOfPlay, Walk, Clubhouse, Sun, PlayCrossing, WalkCrossing, Overlap, Tight, WindInto, WindDown, WindAcross }

/// <summary>The routing map's key: which marks can be on the map now, what each means, and each drawn as the map draws it.</summary>
public static class RoutingMapKey
{
    /// <summary>The marks and their meanings, in reading order. A layer that is off, or a routing with every hole in play, leaves its marks out.</summary>
    public static IReadOnlyList<(RoutingMark Mark, string Text)> For(ExposureLayers show, bool anyOutOfPlay)
    {
        List<(RoutingMark, string)> key = [(RoutingMark.Par3, "Par 3"), (RoutingMark.Par4, "Par 4"), (RoutingMark.Par5, "Par 5")];
        if (anyOutOfPlay) key.Add((RoutingMark.OutOfPlay, "Hole out of play"));
        key.Add((RoutingMark.Walk, "Walk to the next tee"));
        key.Add((RoutingMark.Clubhouse, "Clubhouse"));
        if (show.Sun) key.Add((RoutingMark.Sun, "Tee shot into a low sun"));
        if (show.Crossings) key.AddRange([(RoutingMark.PlayCrossing, "Two lines of play cross"), (RoutingMark.WalkCrossing, "A walk crosses a line of play")]);
        if (show.Buffers) key.AddRange([(RoutingMark.Overlap, "Holes under 70 yds apart"), (RoutingMark.Tight, "Holes 70 to 100 yds apart")]);
        if (show.Wind) key.AddRange([(RoutingMark.WindInto, "Into the wind"), (RoutingMark.WindDown, "Downwind"), (RoutingMark.WindAcross, "Across the wind")]);
        return key;
    }

    /// <summary>One mark on a clear ground, as a PNG <paramref name="scale"/> times <see cref="Width"/> × <see cref="Height"/>.</summary>
    public static byte[] RenderPng(RoutingMark mark, float scale = 2)
    {
        using var surface = SKSurface.Create(new SKImageInfo((int)(Width * scale), (int)(Height * scale)));
        surface.Canvas.Scale(scale);
        RoutingMap.DrawMark(surface.Canvas, mark, new SKRect(0, 0, Width, Height));
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public const int Width = 34, Height = 24;
}
