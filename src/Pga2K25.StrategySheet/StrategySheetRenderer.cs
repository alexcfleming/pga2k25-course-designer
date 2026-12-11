using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.StrategySheet;

/// <summary>Where the sheet put things, for the collision test: each box with what it is.</summary>
public sealed record SheetLayout(IReadOnlyList<(string Kind, SKRect Box)> Boxes);

/// <summary>
/// The strategy sheet (5.3, stage 2): Letter landscape at 100 units/in. A header with the warnings, the yardage map
/// turned so play runs left to right with both players' lines, aim-cost arcs, side zones and numbered decisions on it,
/// a card per pin, and a footer with the keys. Every mark is read from <see cref="StrategySheetData"/> or the
/// <see cref="HoleAnalysis"/>; nothing is drawn from free text.
/// </summary>
public static class StrategySheetRenderer
{
    public const float PageWidth = 1100, PageHeight = 850;   // 11 × 8.5 in at 100 units/in
    const float Margin = 40, PointsPerUnit = 0.72f;
    public static readonly SKRect MapRect = new(Margin, 102, PageWidth - Margin, 448);
    static readonly SKRect CardsRect = new(Margin, 458, PageWidth - Margin, 730);
    const float FooterTop = 740;
    /// <summary>The page aspect to analyse the hole with (play right: the map's height over its width).</summary>
    public static double MapAspect => MapRect.Height / MapRect.Width;

    static readonly SKColor Paper = SKColor.Parse("#ffffff"), Ink = SKColor.Parse("#23302a"), Muted = SKColor.Parse("#6b6f68");
    static readonly SKColor Gold = SKColor.Parse("#b07d2b"), DeepGreen = SKColor.Parse("#23402f"), CardEdge = SKColor.Parse("#d9d4c7");
    static readonly SKColor GreenFill = SKColor.Parse("#86b46e"), GreenEdge = SKColor.Parse("#5d8a49"), BunkerFill = SKColor.Parse("#f3ead3"),
        BunkerEdge = SKColor.Parse("#d9c79b"), WaterFill = SKColor.Parse("#d5e6ee"), ZoneTint = SKColor.Parse("#3c7d6a"), Warn = SKColor.Parse("#9a3b1c");

    /// <summary>Band colours step in lightness as well as hue, so the arc reads in grayscale too.</summary>
    public static SKColor BandColour(LineBand b) => b switch
    {
        LineBand.Best => SKColor.Parse("#23402f"), LineBand.Good => SKColor.Parse("#6f9a5a"), LineBand.Questionable => SKColor.Parse("#d4a640"),
        LineBand.Costly => SKColor.Parse("#c06a32"), _ => SKColor.Parse("#7a3a1c"),
    };

    // 9 pt is 12.5 units at 100 units/in: nothing on the sheet is smaller.
    const float Small = 12.5f, Body = 13.5f;

    sealed class Faces : IDisposable
    {
        public readonly SKTypeface Regular, Bold, Heavy;
        public Faces()
        {
            string fonts = Path.Combine(AppContext.BaseDirectory, "fonts", "archivo");
            SKTypeface? Bundled(string file) => File.Exists(Path.Combine(fonts, file)) ? SKTypeface.FromFile(Path.Combine(fonts, file)) : null;
            string family = new[] { "Archivo", "Segoe UI", "Arial" }
                .FirstOrDefault(f => string.Equals(SKTypeface.FromFamilyName(f)?.FamilyName, f, StringComparison.OrdinalIgnoreCase)) ?? SKTypeface.Default.FamilyName;
            Regular = Bundled("Archivo-Regular.ttf") ?? SKTypeface.FromFamilyName(family, SKFontStyle.Normal);
            Bold = Bundled("Archivo-Bold.ttf") ?? SKTypeface.FromFamilyName(family, SKFontStyle.Bold);
            Heavy = Bundled("Archivo-ExtraBold.ttf") ?? SKTypeface.FromFamilyName(family, new SKFontStyle(SKFontStyleWeight.ExtraBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright));
        }
        public void Dispose() { Regular.Dispose(); Bold.Dispose(); Heavy.Dispose(); }
    }

    public static void WritePdf(string path, StrategySheetData d, HoleAnalysis a, YardageOptions o, DateTime when)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{d.CourseName} — Hole {d.Hole} strategy sheet", Creator = "PGA 2K25 Course Designer", Subject = $"Hole {d.Hole}, {d.WindLabel}",
            RasterDpi = 300, EncodingQuality = 100, Creation = when, Modified = when,
        });
        var canvas = doc.BeginPage(PageWidth * PointsPerUnit, PageHeight * PointsPerUnit);
        canvas.Scale(PointsPerUnit);
        Draw(canvas, d, a, o);
        doc.EndPage();
        doc.Close();
    }

    public static byte[] RenderPng(StrategySheetData d, HoleAnalysis a, YardageOptions o, float scale = 3)
    {
        using var surface = SKSurface.Create(new SKImageInfo((int)(PageWidth * scale), (int)(PageHeight * scale)));
        surface.Canvas.Scale(scale);
        Draw(surface.Canvas, d, a, o);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static SheetLayout Draw(SKCanvas canvas, StrategySheetData d, HoleAnalysis a, YardageOptions o)
    {
        using var f = new Faces();
        var boxes = new List<(string, SKRect)>();
        canvas.Clear(Paper);
        boxes.Add(("header", Header(canvas, f, d)));
        var proj = YardageMapLayer.Draw(canvas, a, MapRect, MapOrientation.PlayRight, o,
            new MapLayerOptions { SpotHeights = false, TeeArcs = false, NorthArrow = true, Padding = 1.04 });
        boxes.Add(("map", MapRect));
        boxes.AddRange(Overlays(canvas, f, d, a, proj));
        boxes.AddRange(Cards(canvas, f, d, a, proj));
        boxes.Add(("footer", Footer(canvas, f, d)));
        return new SheetLayout(boxes);
    }

    // ---------- header ----------

    static SKRect Header(SKCanvas canvas, Faces f, StrategySheetData d)
    {
        using (var rule = Stroke(Gold, 2.2f)) canvas.DrawLine(Margin, 40, PageWidth - Margin, 40, rule);
        string name = string.Join(" ", d.CourseName.ToUpperInvariant().Select(c => c.ToString())).Replace("   ", "  ");
        Text(canvas, name, Margin, 64, 19, f.Heavy, DeepGreen);
        Text(canvas, $"Hole {d.Hole} · Par {d.Par} · {d.Yards} yds · Strategy sheet", Margin, 84, 15, f.Bold, Ink);
        Text(canvas, d.PlayersLine + (d.Calm ? " · calm" : ""), Margin, 99, Small, f.Regular, Muted);

        // Badges, right-aligned rows: the wind (large, its own badge) first, then the warnings.
        float right = PageWidth - Margin, y = 50, x = right, rowLeft = 520;
        void Badge(string text, float size, SKColor fg, SKColor bg, SKTypeface face)
        {
            float w = Measure(text, size, face) + 16, h = size + 8;
            if (x - w < rowLeft) { x = right; y += h + 4; }
            var r = new SKRect(x - w, y, x, y + h);
            using (var fill = Fill(bg)) canvas.DrawRoundRect(r, h / 2, h / 2, fill);
            using (var s = Stroke(fg.WithAlpha(120), 1)) canvas.DrawRoundRect(r, h / 2, h / 2, s);
            Text(canvas, text, r.Left + 8, r.Bottom - 5 - size * 0.08f, size, face, fg);
            x -= w + 6;
        }
        if (!d.Calm) Badge($"Wind: {d.WindLabel}", 19, DeepGreen, SKColor.Parse("#e6efe2"), f.Heavy);
        foreach (var w in d.Warnings) Badge(w, Small, Warn, SKColor.Parse("#fbeee6"), f.Bold);
        return new SKRect(Margin, 38, PageWidth - Margin, Math.Max(100, y + Small + 8));
    }

    // ---------- the map strip ----------

    static IEnumerable<(string, SKRect)> Overlays(SKCanvas canvas, Faces f, StrategySheetData d, HoleAnalysis a, MapProjection proj)
    {
        var power = d.Power; var m = power.Model;
        float k = proj.PointsPerMetre * (float)HoleFrame.Yard;
        SKPoint PW(Vec2 w) => proj.Map(w);
        canvas.Save();
        canvas.ClipRect(MapRect);

        // Side zones: the heat map's spots as squares, one fill so overlaps don't darken.
        var zoneLabels = new List<SKPoint>();
        foreach (var z in d.SideZones)
        {
            using var b = new SKPathBuilder();
            double h = z.Spacing / 2;
            foreach (var s in z.Spots)
            {
                var c = new[] { new FramePoint(s.Lat - h, s.Along - h), new FramePoint(s.Lat + h, s.Along - h), new FramePoint(s.Lat + h, s.Along + h), new FramePoint(s.Lat - h, s.Along + h) }
                    .Select(q => PW(m.Frame.ToWorld(q))).ToArray();
                b.MoveTo(c[0]); b.LineTo(c[1]); b.LineTo(c[2]); b.LineTo(c[3]); b.Close();
            }
            using var path = b.Detach();
            path.FillType = SKPathFillType.Winding;
            using (var fill = Fill(ZoneTint.WithAlpha(52))) canvas.DrawPath(path, fill);
            var at = PW(m.Frame.ToWorld(z.Centroid));
            var lab = new SKPoint(at.X, at.Y + 26);   // below where a decision disc may sit
            while (zoneLabels.Any(o => Math.Abs(o.Y - lab.Y) < 16 && Math.Abs(o.X - lab.X) < 110)) lab = new SKPoint(lab.X, lab.Y + 16);
            zoneLabels.Add(lab);
            Halo(canvas, z.Label, lab.X, lab.Y, Small, f.Bold, ZoneTint, SKTextAlign.Center);
        }

        // Landing zones, then the aim-cost arcs, sticks and approach legs, Power solid and Normal dashed.
        foreach (var p in d.Players)
        {
            if (p.Zone is not { } z || z.Ring.Count < 3) continue;
            using var b = new SKPathBuilder();
            b.MoveTo(PW(p.World(z.Ring[0])));
            foreach (var q in z.Ring.Skip(1)) b.LineTo(PW(p.World(q)));
            b.Close();
            using var path = b.Detach();
            using (var fill = Fill(Ink.WithAlpha(22))) canvas.DrawPath(path, fill);
            using var s = Stroke(Ink.WithAlpha(150), 1.2f);
            if (p.Id != "power" || z.Ellipse) s.PathEffect = SKPathEffect.CreateDash([5f, 3f], 0);
            canvas.DrawPath(path, s);
        }
        foreach (var p in d.Players)
        {
            var tee = PW(p.World(new FramePoint(0, 0)));
            if (p.Arc.Count > 1)
            {
                // One segment per aim, at that aim's direction from the tee and the player's median distance.
                double R = p.LandingYards;
                var ang = p.Arc.Select(x => Math.Atan2(x.At.Lat, x.At.Along)).ToList();
                for (int i = 0; i < p.Arc.Count; i++)
                {
                    double a0 = i == 0 ? ang[0] - (ang[1] - ang[0]) / 2 : (ang[i - 1] + ang[i]) / 2;
                    double a1 = i == p.Arc.Count - 1 ? ang[i] + (ang[i] - ang[i - 1]) / 2 : (ang[i] + ang[i + 1]) / 2;
                    using var b = new SKPathBuilder();
                    for (int j = 0; j <= 6; j++)
                    {
                        double t = a0 + (a1 - a0) * j / 6;
                        var pt = PW(p.World(new FramePoint(R * Math.Sin(t), R * Math.Cos(t))));
                        if (j == 0) b.MoveTo(pt); else b.LineTo(pt);
                    }
                    using var path = b.Detach();
                    using var s = Stroke(BandColour(p.Arc[i].Band), p.Id == "power" ? 6f : 4.5f);
                    s.StrokeCap = SKStrokeCap.Butt;
                    if (p.Id != "power") s.PathEffect = SKPathEffect.CreateDash([4f, 1.5f], 0);
                    canvas.DrawPath(path, s);
                }
            }
            var land = PW(p.World(p.Landing));
            using (var stick = Stroke(Ink, p.Id == "power" ? 2.6f : 2.2f))
            {
                stick.StrokeCap = SKStrokeCap.Round;
                if (p.Id != "power") stick.PathEffect = SKPathEffect.CreateDash([8f, 5f], 0);
                canvas.DrawLine(tee, land, stick);
            }
            using (var leg = Stroke(Ink.WithAlpha(150), 1f))
            {
                leg.PathEffect = SKPathEffect.CreateDash(p.Id == "power" ? [3f, 3f] : [1.5f, 3f], 0);
                foreach (var pin in d.Pins) canvas.DrawLine(land, PW(pin.World), leg);
            }
            using (var dot = Fill(Ink)) canvas.DrawCircle(land, 3.4f, dot);
            using (var teeDot = Fill(Paper)) canvas.DrawCircle(tee, 4.2f, teeDot);
            using (var teeRing = Stroke(Ink, 1.6f)) canvas.DrawCircle(tee, 4.2f, teeRing);
            // Each tee's label on the side away from the other tee, so close tees don't print over each other.
            var other = PW(d.Players.First(o => o != p).World(new FramePoint(0, 0)));
            float dy = tee.Y < other.Y || (Math.Abs(tee.Y - other.Y) < 1 && p.Id == "power") ? -10 : 19;
            Halo(canvas, $"{p.Name} · {p.TeeName}", tee.X + 7, tee.Y + dy, Small, f.Bold, Ink, SKTextAlign.Left);
            if (p.GoMark is { } go) Halo(canvas, go, land.X - 8, land.Y + (p.Id == "power" ? -12 : 22), Small, f.Bold, DeepGreen, SKTextAlign.Right);
        }
        foreach (var pin in d.Pins)
        {
            var at = PW(pin.World);
            using (var dot = Fill(DeepGreen)) canvas.DrawCircle(at, 3.6f, dot);
        }

        // Decisions: numbered deep green discs (D13) and callout boxes where they hide least.
        var marks = Marks(d, a, proj);
        var placed = new List<SKRect>();
        var result = new List<(string, SKRect)>();
        var discs = new List<SKPoint>();
        for (int i = 0; i < d.Decisions.Count; i++)
        {
            var dec = d.Decisions[i];
            var at = PW(dec.Anchor);
            // Keep discs apart: nudge along the map's short side until clear.
            while (discs.Any(o => SKPoint.Distance(o, at) < 20)) at = new SKPoint(at.X, at.Y + 20);
            discs.Add(at);
            Disc(canvas, f, at, i + 1);
            if (dec.Callout is { } num) Halo(canvas, num, at.X + 12, at.Y + 4.5f, Body, f.Heavy, Ink, SKTextAlign.Left);
        }
        canvas.Restore();
        var texts = d.Decisions.Select((x, i) => (Number: (int?)(i + 1), x.Text)).ToList();
        if (d.NoDecision is { } none) texts.Add((null, none + "."));
        foreach (var (num, text) in texts)
        {
            var lines = Wrap(text, Small, f.Regular, 236);
            var size = new SKSize(262, 10 + lines.Count * 15.5f + 4);
            var box = Place(size, marks, discs, placed);
            placed.Add(box);
            using (var shadow = Fill(Ink.WithAlpha(24))) canvas.DrawRoundRect(SKRect.Create(box.Left + 1, box.Top + 1.5f, box.Width, box.Height), 6, 6, shadow);
            using (var fill = Fill(Paper.WithAlpha(245))) canvas.DrawRoundRect(box, 6, 6, fill);
            using (var s = Stroke(num is null ? Muted : DeepGreen, 1)) canvas.DrawRoundRect(box, 6, 6, s);
            if (num is { } n) Text(canvas, n.ToString(), box.Left + 8, box.Top + 19, 15, f.Heavy, DeepGreen);
            float ty = box.Top + 18;
            foreach (var line in lines) { Text(canvas, line, box.Left + 24, ty, Small, f.Regular, Ink); ty += 15.5f; }
            result.Add(("decision", box));
        }
        return result;
    }

    static void Disc(SKCanvas canvas, Faces f, SKPoint at, int n)
    {
        using (var fill = Fill(DeepGreen)) canvas.DrawCircle(at, 9, fill);
        using (var ring = Stroke(Paper, 1.4f)) canvas.DrawCircle(at, 9, ring);
        Text(canvas, n.ToString(), at.X, at.Y + 4.6f, Small, f.Heavy, Paper, SKTextAlign.Center);
    }

    /// <summary>What a callout must not hide, in page units: the numbers, lines, landing clouds, pins and tees.</summary>
    static List<SKPoint> Marks(StrategySheetData d, HoleAnalysis a, MapProjection proj)
    {
        var marks = new List<SKPoint>();
        marks.AddRange(a.BunkerLabels.Select(l => proj.Map(l.Point)));
        marks.AddRange(a.Widths.Select(w => proj.Map(w.Centre)));
        marks.AddRange(a.AimPoints.Select(x => proj.Map(x.Point)));
        marks.AddRange(d.Pins.Select(p => proj.Map(p.World)));
        foreach (var p in d.Players)
        {
            var tee = proj.Map(p.World(new FramePoint(0, 0))); var land = proj.Map(p.World(p.Landing));
            for (int i = 0; i <= 20; i++) marks.Add(new SKPoint(tee.X + (land.X - tee.X) * i / 20, tee.Y + (land.Y - tee.Y) * i / 20));
            if (p.Zone is { } z) marks.AddRange(z.Ring.Where((_, i) => i % 3 == 0).Select(q => proj.Map(p.World(q))));
            foreach (var pin in d.Pins)
            {
                var pp = proj.Map(pin.World);
                for (int i = 0; i <= 10; i++) marks.Add(new SKPoint(land.X + (pp.X - land.X) * i / 10, land.Y + (pp.Y - land.Y) * i / 10));
            }
        }
        foreach (var z in d.SideZones) marks.Add(proj.Map(d.Power.Model.Frame.ToWorld(z.Centroid)));
        return marks;
    }

    /// <summary>The least-cover spot for a callout, as the yardage page places its green card: fewest marks hidden, clear of the north arrow and of other callouts.</summary>
    static SKRect Place(SKSize size, List<SKPoint> marks, List<SKPoint> discs, List<SKRect> placed)
    {
        var north = new SKRect(MapRect.Left, MapRect.Top, MapRect.Left + 46, MapRect.Top + 60);
        SKRect best = default; double bestScore = double.MaxValue;
        for (float y = MapRect.Top + 6; y + size.Height <= MapRect.Bottom - 6; y += 12)
            for (float x = MapRect.Left + 6; x + size.Width <= MapRect.Right - 6; x += 16)
            {
                var r = new SKRect(x, y, x + size.Width, y + size.Height);
                if (r.IntersectsWith(north) || placed.Any(p => SKRect.Inflate(p, 4, 4).IntersectsWith(r))) continue;
                var near = SKRect.Inflate(r, 6, 6);
                double score = marks.Count(near.Contains) * 10 + discs.Count(near.Contains) * 40
                    + (y - MapRect.Top < MapRect.Bottom - y - size.Height ? y - MapRect.Top : MapRect.Bottom - y - size.Height) * 0.02;   // edges a little better
                if (score < bestScore) { bestScore = score; best = r; }
            }
        return bestScore == double.MaxValue ? new SKRect(MapRect.Left + 50, MapRect.Bottom - size.Height - 6, MapRect.Left + 50 + size.Width, MapRect.Bottom - 6) : best;
    }

    // ---------- pin cards ----------

    static IEnumerable<(string, SKRect)> Cards(SKCanvas canvas, Faces f, StrategySheetData d, HoleAnalysis a, MapProjection mapProj)
    {
        int n = d.Pins.Count; const float gap = 12;
        float w = Math.Min(350, (CardsRect.Width - (n - 1) * gap) / Math.Max(1, n));
        float x = CardsRect.Left + (CardsRect.Width - (n * w + (n - 1) * gap)) / 2;
        var list = new List<(string, SKRect)>();
        foreach (var pin in d.Pins)
        {
            var card = new SKRect(x, CardsRect.Top, x + w, CardsRect.Bottom);
            Card(canvas, f, pin, a, mapProj.RotationDegrees, d.Power.Model.Frame, card);
            list.Add(("card", card));
            x += w + gap;
        }
        return list;
    }

    /// <summary>
    /// One pin's card on its own, as the sheet draws it (play left to right): the simulator's Approach map columns show
    /// these above each pin's heat map. <paramref name="width"/> and <paramref name="height"/> are sheet units (100/in).
    /// </summary>
    public static byte[] RenderPinCardPng(SheetPin pin, HoleAnalysis a, HoleFrame frame, float width = 246, float height = 272, float scale = 2)
    {
        using var f = new Faces();
        using var surface = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale)));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(scale);
        Card(canvas, f, pin, a, PlayRightRotation(a), frame, new SKRect(0.5f, 0.5f, width - 0.5f, height - 0.5f));
        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>The map's turn with play running left to right, as the sheet's yardage map is drawn.</summary>
    public static double PlayRightRotation(HoleAnalysis a) => a.RotationDegrees - 90;

    static void Card(SKCanvas canvas, Faces f, SheetPin pin, HoleAnalysis a, double rotation, HoleFrame frame, SKRect card)
    {
        using (var fill = Fill(Paper)) canvas.DrawRoundRect(card, 6, 6, fill);
        using (var s = Stroke(CardEdge, 1)) canvas.DrawRoundRect(card, 6, 6, s);
        float x = card.Left + 10, tw = card.Width - 20, y = card.Top + 20;
        Text(canvas, $"PIN {pin.Number}", x, y, 16, f.Heavy, DeepGreen);
        Text(canvas, pin.Name, x + Measure($"PIN {pin.Number}  ", 16, f.Heavy), y, Body, f.Bold, Ink);
        y += 16;
        if (pin.Types.Length > 0) foreach (var line in Wrap(pin.Types, Small, f.Regular, tw)) { Text(canvas, line, x, y, Small, f.Regular, Muted); y += 14.5f; }
        if (pin.NormalTypes is { } nt) foreach (var line in Wrap("Normal: " + nt, Small, f.Regular, tw)) { Text(canvas, line, x, y, Small, f.Regular, Muted); y += 14.5f; }

        // The green, drawn larger, play left to right, with its spokes.
        var textLines = new List<(string Text, SKTypeface Face, SKColor Colour)>();
        foreach (var l in Wrap(pin.Direction, Small, f.Bold, tw)) textLines.Add((l, f.Bold, Ink));
        if (pin.WrongSide.Length > 0) foreach (var l in Wrap(pin.WrongSide, Small, f.Regular, tw)) textLines.Add((l, f.Regular, Ink));
        foreach (var l in Wrap(pin.Players, Small, f.Regular, tw)) textLines.Add((l, f.Regular, DeepGreen));
        float textTop = card.Bottom - 10 - textLines.Count * 15f;
        var panel = new SKRect(card.Left + 6, y - 4, card.Right - 6, textTop - 6);
        DrawGreen(canvas, f, pin, a, rotation, panel, frame);
        float ty = textTop + 11;
        foreach (var (t, face, c) in textLines) { Text(canvas, t, x, ty, Small, face, c); ty += 15f; }
    }

    static void DrawGreen(SKCanvas canvas, Faces f, SheetPin pin, HoleAnalysis a, double rotation, SKRect panel, HoleFrame frame)
    {
        if (panel.Height < 30) return;
        var outline = a.GreenOutline ?? a.Greens.FirstOrDefault() ?? [pin.World];
        // The green fills about the middle third of the panel; spokes run out from the pin to near its edge.
        var proj = MapProjection.Fit(outline, SKRect.Inflate(panel, -panel.Width * 0.3f, -panel.Height * 0.3f), rotation, 1.05);
        canvas.Save();
        canvas.ClipRect(panel);
        float reach = 40 / (float)HoleFrame.Yard;   // metres: hazards within 40 yds of the green's middle
        foreach (var (shapes, fillC, edgeC) in new[] { (a.Water, WaterFill, WaterFill), (a.Bunkers, BunkerFill, BunkerEdge) })
            foreach (var s in shapes.Where(s => s.Count >= 3 && s.Any(q => (q - a.Green).Length <= reach)))
            {
                using var b = new SKPathBuilder(); proj.AddPolyline(b, s, true); using var path = b.Detach();
                using (var fl = Fill(fillC)) canvas.DrawPath(path, fl);
                using (var st = Stroke(edgeC, 1)) canvas.DrawPath(path, st);
            }
        using (var b = new SKPathBuilder())
        {
            proj.AddPolyline(b, outline, true); using var path = b.Detach();
            using (var fl = Fill(GreenFill.WithAlpha(170))) canvas.DrawPath(path, fl);
            using (var st = Stroke(GreenEdge, 1)) canvas.DrawPath(path, st);
        }
        var at = proj.Map(pin.World);
        float len = Math.Min(panel.Width, panel.Height) / 2 - 16;
        // A spoke's on-page direction: a world point a little way along it, through the same projection.
        foreach (var s in pin.Spokes.OrderBy(s => s.Ideal))
        {
            var end = proj.Map(frame.ToWorld(pin.Frame + s.Toward * 5));
            var v = new SKPoint(end.X - at.X, end.Y - at.Y); float l = v.Length; if (l < 1e-3) continue;
            var tip = new SKPoint(at.X + v.X / l * len, at.Y + v.Y / l * len);
            var colour = s.Ideal ? Ink : BandColour(LineBands.Of(s.Cost));
            using (var st = Stroke(colour, s.Ideal ? 2.4f : 1.5f)) { st.StrokeCap = SKStrokeCap.Round; canvas.DrawLine(at, tip, st); }
            // Labels on the best spoke and the dearest each side, so they stay readable at 9 pt.
            bool labelled = s.Ideal || (pin.AngleMatters && (s == pin.Spokes.Where(o => o.Degrees > 0).MaxBy(o => o.Cost) || s == pin.Spokes.Where(o => o.Degrees < 0).MaxBy(o => o.Cost)));
            if (labelled)
            {
                var lab = new SKPoint(at.X + v.X / l * (len + 9), at.Y + v.Y / l * (len + 9) + 4);
                // Kept inside the panel: a pin near the panel's edge would clip its label.
                lab = new SKPoint(Math.Clamp(lab.X, panel.Left + 22, panel.Right - 22), Math.Clamp(lab.Y, panel.Top + 11, panel.Bottom - 3));
                Halo(canvas, s.Label, lab.X, lab.Y, Small, s.Ideal ? f.Bold : f.Regular, s.Ideal ? Ink : colour, SKTextAlign.Center);
            }
        }
        using (var dot = Fill(Ink)) canvas.DrawCircle(at, 2.8f, dot);
        canvas.Restore();
    }

    // ---------- footer ----------

    static SKRect Footer(SKCanvas canvas, Faces f, StrategySheetData d)
    {
        float y = FooterTop;
        using (var rule = Stroke(Gold, 1.2f)) canvas.DrawLine(Margin, y, PageWidth - Margin, y, rule);
        // Par disc.
        var disc = new SKPoint(Margin + 24, y + 34);
        using (var fill = Fill(DeepGreen)) canvas.DrawCircle(disc, 23, fill);
        Text(canvas, "PAR", disc.X, disc.Y - 3, Small, f.Bold, Paper, SKTextAlign.Center);
        Text(canvas, d.Par.ToString(), disc.X, disc.Y + 14, 17, f.Heavy, Paper, SKTextAlign.Center);
        // Player key.
        float x = Margin + 62, ky = y + 22;
        foreach (var p in d.Players)
        {
            using var s = Stroke(Ink, p.Id == "power" ? 2.6f : 2.2f);
            if (p.Id != "power") s.PathEffect = SKPathEffect.CreateDash([8f, 5f], 0);
            canvas.DrawLine(x, ky - 4, x + 34, ky - 4, s);
            Text(canvas, $"{(p.Id == "power" ? "Power Drive" : "Normal")} · {p.TeeName} · best {p.BestText}", x + 42, ky, Small, f.Regular, Ink);
            ky += 17;
        }
        // Band key.
        float bx = Margin + 62; ky += 2;
        foreach (var b in Enum.GetValues<LineBand>())
        {
            using (var sw = Fill(BandColour(b))) canvas.DrawRect(bx, ky - 10, 18, 10, sw);
            Text(canvas, LineBands.Name(b), bx + 22, ky, Small, f.Regular, Ink);
            bx += 30 + Measure(LineBands.Name(b), Small, f.Regular);
        }
        // How to read, the wind-shift note, the credit.
        float rx = Margin + 470, rw = PageWidth - Margin - 70 - rx, ry = y + 17;
        var read = "How to read: each stick runs from a tee to the middle of its landing zone (80% of drives). The arc colours every aim by its cost against the best, over every pin. Tinted fairway is where the approach to those pins plays best. Numbered discs are the decisions worth most.";
        foreach (var line in Wrap(read, Small, f.Regular, rw)) { Text(canvas, line, rx, ry, Small, f.Regular, Muted); ry += 14.5f; }
        if (d.WindShift is { } ws) foreach (var line in Wrap(ws, Small, f.Bold, rw)) { Text(canvas, line, rx, ry, Small, f.Bold, Ink); ry += 14.5f; }
        Text(canvas, $"Course Designer Studio · hole simulator · seed {d.Seed} · strategy rows PLACEHOLDER until confirmed", rx, Math.Max(ry, PageHeight - 46), Small, f.Regular, Muted);
        // Hole number ring.
        var ring = new SKPoint(PageWidth - Margin - 26, y + 34);
        using (var s = Stroke(Gold, 2.4f)) canvas.DrawCircle(ring, 23, s);
        Text(canvas, d.Hole.ToString(), ring.X, ring.Y + 7, 21, f.Heavy, DeepGreen, SKTextAlign.Center);
        return new SKRect(Margin, y, PageWidth - Margin, PageHeight - 30);
    }

    // ---------- drawing helpers ----------

    static SKPaint Fill(SKColor c) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Fill };
    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w };

    static float Measure(string text, float size, SKTypeface face) { using var font = new SKFont(face, size); return font.MeasureText(text); }

    static void Text(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align = SKTextAlign.Left)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        using var p = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, p);
    }

    /// <summary>Text with a white halo, so it reads over the map.</summary>
    static void Halo(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        using (var halo = new SKPaint { Color = Paper.WithAlpha(230), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.2f, StrokeJoin = SKStrokeJoin.Round })
            canvas.DrawText(text, x, y, align, font, halo);
        using var p = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, p);
    }

    /// <summary>Word wrap to a width.</summary>
    internal static List<string> Wrap(string text, float size, SKTypeface face, float width)
    {
        using var font = new SKFont(face, size);
        var lines = new List<string>(); var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var test = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && font.MeasureText(test) > width) { lines.Add(line); line = word; }
            else line = test;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }
}
