using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>Where the Hodge Map's names, numbers, compass and sea lettering stand.</summary>
public sealed partial class HodgeMapRenderer
{
    const float NameSize = 33, NumberSize = 25, ClubSize = 23, ShelterSize = 22;
    const string ClubText = "CLUB HOUSE", ShelterText = "Shelter";

    readonly Dictionary<int, SKRect> _names = [], _numbers = [];
    readonly List<SKRect> _shelterNames = [], _taken = [];
    SKRect? _clubName;
    SKPoint _compass; float _compassSize;
    (SKPoint At, float Angle, float Long)? _seaName;

    /// <summary>What lettering should keep off, as points along lines: the lines of play, paths, coast and edge of the ground.</summary>
    readonly List<(SKPoint[] Points, float Step, float Cost)> _inTheWay = [];

    static float Wide(string text, SKTypeface face, float size, float track = 0) => LayeredWoodRenderer.Width(text, LayeredWoodRenderer.FaceFor(face, text), size, track / size, 2000);

    void PlaceLettering()
    {
        _taken.Add(ScrollBox); if (!TableBox.IsEmpty) _taken.Add(TableBox);
        const float step = 4;
        static IEnumerable<SKPoint> Along(IReadOnlyList<SKPoint> line)
        {
            for (int i = 1; i < line.Count; i++)
            {
                int n = Math.Max(1, (int)(SKPoint.Distance(line[i - 1], line[i]) / step));
                for (int k = 0; k < n; k++) yield return new SKPoint(line[i - 1].X + (line[i].X - line[i - 1].X) * k / n, line[i - 1].Y + (line[i].Y - line[i - 1].Y) * k / n);
            }
        }
        _inTheWay.Add((_play.SelectMany(p => Along(p.Line)).ToArray(), step, 3.2f));
        if (_o.ShowPaths) _inTheWay.Add((_layers.Paths.Concat(_layers.Roads).SelectMany(r => Along(r.Points.Select(Projection.Map).ToList())).ToArray(), step, 1.2f));
        _inTheWay.Add((Walk(_sea, step).SelectMany(l => l).ToArray(), step, 3));
        _inTheWay.Add((Walk(_ground, step).SelectMany(l => l).ToArray(), step, 0.45f));

        SKPoint? club = null;
        if (_clubhouse is { } house)
        {
            club = new SKPoint(house.Average(p => p.X), house.Average(p => p.Y));
            _taken.Add(new SKRect(house.Min(p => p.X) - 3, house.Min(p => p.Y) - 3, house.Max(p => p.X) + 3, house.Max(p => p.Y) + 3));
        }
        foreach (var s in _shelters) { var p = Projection.Map(s.At); _taken.Add(new SKRect(p.X - 7, p.Y - 7, p.X + 7, p.Y + 7)); }

        foreach (var (number, line) in _play)
            _numbers[number] = Seat(line[0], Wide(number.ToString(CultureInfo.InvariantCulture), _bold, NumberSize), 19, [9, 14, 20, 28, 40, 56]);
        // A clubhouse off the map, or under the lettering, goes unnamed.
        if (club is { } c && Within(NeatLine, c, -20) && !Under(c, 10)) _clubName = Seat(c, Wide(ClubText, _bold, ClubSize, 2.2f), 19, [16, 24, 34, 48, 64]);
        foreach (var (number, line) in _play.OrderByDescending(p => NameOf(p.Number).Length).ThenBy(p => p.Number))
        {
            var green = _greenOf.First(g => g.Number == number).Ring; var at = line[^1];
            float round = green.Average(p => SKPoint.Distance(p, at));
            _names[number] = Seat(at, Wide(NameOf(number), _serif, NameSize, 0.9f), 26, [round + 5, round + 12, round + 20, round + 32, round + 46, round + 64, round + 90], number);
        }
        // One shelter in a group is named, and none beside the clubhouse.
        var done = new List<SKPoint>(); if (club is { } k) done.Add(k);
        foreach (var s in _shelters.Select(s => Projection.Map(s.At)))
        {
            if (done.Any(d => SKPoint.Distance(d, s) < U(110))) continue;
            done.Add(s); _shelterNames.Add(Seat(s, Wide(ShelterText, _italic, ShelterSize), 17, [10, 15, 22]));
        }
        if (HasSea) NameSea();
        PlaceCompass();
        // A tree under a word is left out, as an engraver would.
        var words = _names.Values.Concat(_numbers.Values).Concat(_shelterNames).ToList(); if (_clubName is { } said) words.Add(said);
        _trees.RemoveAll(t => words.Any(w => To(w, t) < 3));
    }

    /// <summary>The clearest seat for a word near a spot, and it is then taken. A hole's name also stays nearer its own green than any other.</summary>
    SKRect Seat(SKPoint near, float wide, float tall, float[] out_, int? hole = null)
    {
        float least = float.MaxValue; SKRect best = default; var map = NeatLine; map.Inflate(-12, -12);
        foreach (float far in out_)
            for (int turn = 0; turn < 360; turn += 10)
            {
                float a = turn * MathF.PI / 180, cos = MathF.Cos(a), sin = MathF.Sin(a);
                float x = near.X + cos * (far + wide / 2 * MathF.Pow(Math.Abs(cos), 0.6f)), y = near.Y + sin * (far + tall / 2);
                var box = new SKRect(x - wide / 2 - 5, y - tall / 2 - 4, x + wide / 2 + 5, y + tall / 2 + 4);
                float cost = far * 0.55f + (Math.Abs(cos) > 0.8f ? 0 : 5);
                if (!map.Contains(box)) cost += 6000;
                foreach (var t in _taken) if (t.IntersectsWith(box)) cost += 9000;
                if (cost >= least) continue;
                foreach (var (points, step, each) in _inTheWay) { int n = 0; foreach (var p in points) if (box.Contains(p.X, p.Y)) n++; cost += n * step * each; }
                int green = 0, sand = 0, tree = 0, hill = 0; const int across = 12, down = 4;
                for (int i = 0; i <= across; i++)
                    for (int j = 0; j <= down; j++)
                    {
                        var p = new SKPoint(box.Left + box.Width * i / across, box.Top + box.Height * j / down);
                        if (_greenMask.Has(p)) green++;
                        if (_sandMask.Has(p)) sand++;
                        if (_treeMask.Has(p)) tree++;
                        if (_hillMask.Has(p)) hill++;
                    }
                const float cells = (across + 1) * (down + 1);
                cost += 900 * green / cells + (green > 0 ? 120 : 0) + 700 * sand / cells + (sand > 0 ? 90 : 0) + 250 * tree / cells + 160 * hill / cells;
                if (hole is { } own)
                {
                    float mine = _greenOf.First(g => g.Number == own).Ring.Min(p => To(box, p));
                    cost += mine * 1.5f;
                    foreach (var (number, ring) in _greenOf) if (number != own && ring.Min(p => To(box, p)) is var other && other < mine + 9) cost += 260 + 4 * Math.Max(0, mine - other);
                }
                if (cost < least) (least, best) = (cost, box);
            }
        _taken.Add(best);
        return best;
    }

    /// <summary>S, E and A spread as wide as the open water allows.</summary>
    void NameSea()
    {
        using var all = new SKPath(); using var b = new SKPathBuilder(); b.AddRect(NeatLine); using var map = b.Detach();
        var dry = PageMask.Of(Page, map).Without(PageMask.Of(Page, _sea)); float most = 0;
        float Room(SKPoint p) => Math.Min(dry.DistanceTo(p), Math.Min(Edge(p), _taken.Min(t => To(t, p))));
        foreach (float wide in new[] { 900f, 700, 520, 380, 260 })
        {
            if (wide + 300 <= most) break;
            for (int turn = -75; turn <= 75; turn += 15)
            {
                float a = turn * MathF.PI / 180, dx = MathF.Cos(a) * wide, dy = MathF.Sin(a) * wide;
                for (float y = NeatLine.Top + 60; y < NeatLine.Bottom - 60; y += 24)
                    for (float x = NeatLine.Left + 60; x < NeatLine.Right - 60; x += 24)
                    {
                        float room = Room(new SKPoint(x, y)); if (wide + room * 1.5f <= most) continue;
                        foreach (float t in new[] { -0.5f, 0.5f, -0.25f, 0.25f }) { if (room <= 34) break; room = Math.Min(room, Room(new SKPoint(x + dx * t, y + dy * t))); }
                        if (room > 34 && wide + Math.Min(room, 200) * 1.5f > most) { most = wide + Math.Min(room, 200) * 1.5f; _seaName = (new SKPoint(x, y), turn, wide); }
                    }
            }
        }
        if (_seaName is { } s)
            foreach (float t in new[] { -0.5f, 0, 0.5f })
            {
                float a = s.Angle * MathF.PI / 180, x = s.At.X + MathF.Cos(a) * s.Long * t, y = s.At.Y + MathF.Sin(a) * s.Long * t;
                _taken.Add(new SKRect(x - 40, y - 40, x + 40, y + 40));
            }
    }

    float Edge(SKPoint p) => Math.Min(Math.Min(p.X - NeatLine.Left, NeatLine.Right - p.X), Math.Min(p.Y - NeatLine.Top, NeatLine.Bottom - p.Y));

    /// <summary>The compass takes the emptiest part of the map, and is drawn smaller when there is little room.</summary>
    void PlaceCompass()
    {
        var north = Projection.MapDirection(MapProjection.North); var coast = _inTheWay[_o.ShowPaths ? 2 : 1].Points.Where((_, i) => i % 4 == 0).ToArray();
        float best = float.MinValue;
        foreach (float size in new[] { 1f, 0.75f, 0.5f })
        {
            best = float.MinValue;
            for (float y = NeatLine.Top + 60; y < NeatLine.Bottom - Foot; y += 20)
                for (float x = NeatLine.Left + 60; x < NeatLine.Right - 60; x += 20)
                {
                    float room = float.MaxValue;
                    foreach (float up in new[] { -165f, -75, 0, 90, 190 })
                    {
                        var p = new SKPoint(x + north.X * up * size, y + north.Y * up * size);
                        room = Math.Min(room, Math.Min(Edge(p), _groundMask.DistanceTo(p))); if (room <= best) break;
                        foreach (var t in _taken) room = Math.Min(room, To(t, p));
                        foreach (var q in coast) room = Math.Min(room, SKPoint.Distance(p, q));
                        if (room <= best) break;
                    }
                    if (room > best) { best = room; _compass = new SKPoint(x, y); _compassSize = size; }
                }
            if (best >= 100 * size) return;
        }
    }

    /// <summary>Evenly spaced points round every outline of a path.</summary>
    static IEnumerable<List<SKPoint>> Walk(SKPath path, float step)
    {
        if (path.IsEmpty) yield break;
        using var measure = new SKPathMeasure(path, false);
        do
        {
            float length = measure.Length; if (length < 1) continue;
            int n = Math.Max(3, (int)(length / step)); var ring = new List<SKPoint>(n);
            for (int i = 0; i < n; i++) ring.Add(measure.GetPosition(length * i / n));
            yield return ring;
        } while (measure.NextContour());
    }
}
