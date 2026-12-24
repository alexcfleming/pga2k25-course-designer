using System.Buffers.Binary;
using System.Text;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>
/// What a hole sheet's printed code says: the hole, the course (a hash of its name) and exactly where the sheet's map
/// sits on the ground, so a scan needs no matching and its drawing goes where it was drawn even if the hole has been
/// moved or renumbered since. Kept in whole steps (1/16 m, 1/32 m for heights), so two sheets printed alike have equal codes.
/// </summary>
public sealed record SheetCode
{
    /// <summary>Cells along each side, and one cell's width in points.</summary>
    public const int Cells = 20;
    public const float CellPoints = 1.4f;

    /// <summary>Where the code is printed, in page points: in the footer, between the scale bar and the north arrow.</summary>
    public static readonly SKRect Points = SKRect.Create(516, 711, Cells * CellPoints, Cells * CellPoints);

    const int Version = 1, DataBytes = 29, CodeBytes = Cells * Cells / 8;
    const double PerMetre = 16, PerHeightMetre = 32, PerDegree = 65536 / 360.0, PerPoint = 100;

    public required int Hole { get; init; }
    public required ushort Course { get; init; }
    public required bool SeaLevel { get; init; }
    public required short TeeX { get; init; }
    public required short TeeZ { get; init; }
    public required ushort Turn { get; init; }
    public required short AlongFrom { get; init; }
    public required short AlongTo { get; init; }
    public required short AcrossFrom { get; init; }
    public required short AcrossTo { get; init; }
    public required ushort StripWidth { get; init; }
    public required byte InsetYards { get; init; }
    public required short GreenX { get; init; }
    public required short GreenZ { get; init; }
    public required short Datum { get; init; }

    public Vec2 BackTee => new(TeeX / PerMetre, TeeZ / PerMetre);
    /// <summary>The middle of the green detail.</summary>
    public Vec2 GreenCentre => new(GreenX / PerMetre, GreenZ / PerMetre);
    public double DatumMetres => Datum / PerHeightMetre;

    /// <summary>The code for a sheet, or null when it has none: the full-width layout, or ground too far out to write down.</summary>
    public static SheetCode? For(HoleSheet sheet, string courseName)
    {
        if (sheet.Kind != HoleSheetLayout.Strip || sheet.Routing.Hole.Number is < 1 or > 255) return null;
        var green = sheet.Green?.Centre ?? sheet.Routing.GreenSiteCentre;
        double[] metres = [sheet.BackTee.X, sheet.BackTee.Z, sheet.Along.From, sheet.Along.To, sheet.Across.From, sheet.Across.To, green.X, green.Z];
        if (metres.Any(m => !(Math.Abs(m) < 2047)) || !(Math.Abs(sheet.Survey.DatumMetres) < 1023)) return null;
        var s = metres.Select(m => (short)Math.Round(m * PerMetre)).ToArray();
        return new SheetCode
        {
            Hole = sheet.Routing.Hole.Number, Course = HashOf(courseName), SeaLevel = sheet.DatumIsSeaLevel,
            TeeX = s[0], TeeZ = s[1], AlongFrom = s[2], AlongTo = s[3], AcrossFrom = s[4], AcrossTo = s[5], GreenX = s[6], GreenZ = s[7],
            Turn = (ushort)((int)Math.Round(sheet.RotationDegrees * PerDegree) & 0xFFFF),
            StripWidth = (ushort)Math.Round(sheet.StripPoints.Width * PerPoint),
            InsetYards = (byte)(sheet.Green is { } g ? Math.Clamp(Math.Round(g.Yards), 0, 255) : 0),
            Datum = (short)Math.Round(sheet.Survey.DatumMetres * PerHeightMetre),
        };
    }

    /// <summary>The sheet's view as it was printed.</summary>
    public HoleSheet.Layout Layout()
    {
        double turn = Turn / PerDegree, a = turn * Math.PI / 180;
        Vec2 back = BackTee, fwd = new(Math.Sin(a), Math.Cos(a)), side = new(fwd.Z, -fwd.X);
        (double From, double To) along = (AlongFrom / PerMetre, AlongTo / PerMetre), across = (AcrossFrom / PerMetre, AcrossTo / PerMetre);
        var frame = HoleSheet.MapRectPoints;
        float w = (float)(StripWidth / PerPoint), h = Math.Min(frame.Height, (float)(w * (along.To - along.From) / (across.To - across.From)));
        if (h > frame.Height - 0.5f) h = frame.Height;
        return new HoleSheet.Layout(back, fwd, side, turn, along, across,
        [
            back + fwd * along.From + side * across.From, back + fwd * along.From + side * across.To,
            back + fwd * along.To + side * across.To, back + fwd * along.To + side * across.From,
        ], new SKRect(frame.Left, frame.MidY - h / 2, frame.Left + w, frame.MidY + h / 2), HoleSheetLayout.Strip);
    }

    /// <summary>A course name's hash: letters and digits only, any case.</summary>
    public static ushort HashOf(string courseName) =>
        Crc(Encoding.UTF8.GetBytes(string.Concat(courseName.Normalize().ToLowerInvariant().Where(char.IsLetterOrDigit))));

    // ───────────────────────────── bits ─────────────────────────────

    /// <summary>The code's cells by row, true for black.</summary>
    public bool[] ToCells()
    {
        var bytes = new byte[CodeBytes];
        bytes[0] = Version << 1;
        if (SeaLevel) bytes[0] |= 1;
        bytes[1] = (byte)Hole;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), Course);
        short[] rest = [TeeX, TeeZ, (short)Turn, AlongFrom, AlongTo, AcrossFrom, AcrossTo, (short)StripWidth, GreenX, GreenZ, Datum];
        for (int i = 0; i < rest.Length; i++) BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(4 + 2 * i), rest[i]);
        bytes[26] = InsetYards;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(27), Crc(bytes.AsSpan(0, 27)));
        ReedSolomon.Encode(bytes, DataBytes);
        var cells = new bool[Cells * Cells];
        for (int i = 0; i < CodeBytes; i++)
            for (int bit = 0; bit < 8; bit++) cells[CellOf(i, bit)] = ((bytes[i] ^ Mask(i)) >> bit & 1) == 1;
        return cells;
    }

    /// <summary>The code in a grid of cells, some of them misread, or null when that isn't one.</summary>
    public static SheetCode? FromCells(bool[] cells)
    {
        var bytes = new byte[CodeBytes];
        for (int i = 0; i < CodeBytes; i++)
        {
            for (int bit = 0; bit < 8; bit++) if (cells[CellOf(i, bit)]) bytes[i] |= (byte)(1 << bit);
            bytes[i] ^= Mask(i);
        }
        if (!ReedSolomon.Correct(bytes, DataBytes) || BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(27)) != Crc(bytes.AsSpan(0, 27)) || bytes[0] >> 1 != Version) return null;
        short At(int i) => BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(4 + 2 * i));
        var code = new SheetCode
        {
            Hole = bytes[1], SeaLevel = (bytes[0] & 1) == 1, Course = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(2)),
            TeeX = At(0), TeeZ = At(1), Turn = (ushort)At(2), AlongFrom = At(3), AlongTo = At(4), AcrossFrom = At(5), AcrossTo = At(6),
            StripWidth = (ushort)At(7), GreenX = At(8), GreenZ = At(9), Datum = At(10), InsetYards = bytes[26],
        };
        return code.AlongTo > code.AlongFrom && code.AcrossTo > code.AcrossFrom && code.StripWidth > 0 ? code : null;
    }

    /// <summary>A byte's cells lie together, two rows of four, so a smudge or a pen stroke spoils few bytes.</summary>
    static int CellOf(int i, int bit) => (i / 5 * 2 + bit / 4) * Cells + i % 5 * 4 + bit % 4;

    /// <summary>Turns over a scattering of cells, so long runs of zeros don't print as blank paper.</summary>
    static byte Mask(int i) => (byte)((i + 1) * 0x9D ^ (i * i * 7 + 0x5A));

    static ushort Crc(ReadOnlySpan<byte> data)
    {
        ushort crc = 0xFFFF;
        foreach (byte b in data)
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++) crc = (ushort)((crc & 0x8000) != 0 ? crc << 1 ^ 0x1021 : crc << 1);
        }
        return crc;
    }

    // ───────────────────────────── reading ─────────────────────────────

    /// <summary>
    /// Reads the code on a scanned page whose map frame has been found, either way up; null when there is none, or it
    /// can't be made out. It sits a little outside the frame, where the paper may not lie as flat, so it is looked for up to
    /// 5 pt round its place: where each cell is all one shade and the paper round the code is clear.
    /// </summary>
    public static (SheetCode Code, bool UpsideDown)? Read(SKBitmap scan, FrameFit fit)
    {
        using var rgba = SheetScan.ToRgba(scan);
        foreach (bool upsideDown in new[] { false, true })
        {
            var c = fit.Corners;
            var r = HoleSheet.MapRectPoints;
            var h = SheetScan.Homography([new(r.Left, r.Top), new(r.Right, r.Top), new(r.Right, r.Bottom), new(r.Left, r.Bottom)],
                upsideDown ? [c[2], c[3], c[0], c[1]] : c);
            var light = new double[Cells * Cells];
            var places = new List<(float X, float Y, double Fit)>();
            for (float dy = -5; dy <= 5; dy += 0.35f)
            for (float dx = -5; dx <= 5; dx += 0.35f)
                places.Add((dx, dy, Sample(rgba, h, dx, dy, 1, 0.28, light)));
            foreach (var (dx, dy, _) in places.OrderByDescending(p => p.Fit).Take(10))
                foreach (float scale in new[] { 1, 0.98f, 1.02f })
                {
                    Sample(rgba, h, dx, dy, scale, 0.12, light);
                    // As scanned, then with each cell's neighbours, which a soft scan mixes into it, taken back out.
                    foreach (var cells in new[] { light, Sharpened(light) })
                    {
                        double at = Between(cells);
                        if (FromCells(cells.Select(v => v < at).ToArray()) is { } code) return (code, upsideDown);
                    }
                }
        }
        return null;
    }

    /// <summary>
    /// How light each cell is on the scan, the code moved by (<paramref name="dx"/>, <paramref name="dy"/>) points and sized by
    /// <paramref name="scale"/>, from four points <paramref name="apart"/> of a cell either side of its middle; and how well that place fits: the share of the shades' spread that is between cells, not
    /// within them, less how much of the paper round the code is dark.
    /// </summary>
    static double Sample(SKBitmap rgba, double[] h, float dx, float dy, float scale, double apart, double[] light)
    {
        var px = rgba.GetPixelSpan();
        int w = rgba.Width, high = rgba.Height, stride = rgba.RowBytes;
        double side = CellPoints * scale, left = Points.MidX + dx - Cells / 2 * side, top = Points.MidY + dy - Cells / 2 * side;
        double sum = 0, squares = 0, within = 0;
        var round = new List<double>(4 * Cells + 4);
        for (int row = -1; row <= Cells; row++)
        for (int col = -1; col <= Cells; col++)
        {
            double mine = 0, mineSquared = 0;
            for (int k = 0; k < 4; k++)
            {
                double x = left + (col + 0.5 + (k % 2 == 0 ? -apart : apart)) * side, y = top + (row + 0.5 + (k < 2 ? -apart : apart)) * side;
                double z = h[6] * x + h[7] * y + h[8];
                int sx = (int)Math.Floor((h[0] * x + h[1] * y + h[2]) / z), sy = (int)Math.Floor((h[3] * x + h[4] * y + h[5]) / z);
                double v = 255;
                if (sx >= 0 && sy >= 0 && sx < w && sy < high)
                {
                    int o = sy * stride + 4 * sx;
                    v = 0.3 * px[o] + 0.59 * px[o + 1] + 0.11 * px[o + 2];
                }
                mine += v;
                mineSquared += v * v;
            }
            if (row < 0 || col < 0 || row == Cells || col == Cells) { round.Add(mine / 4); continue; }
            light[row * Cells + col] = mine / 4;
            within += mineSquared - mine * mine / 4;
            sum += mine;
            squares += mineSquared;
        }
        double n = 4 * Cells * Cells, spread = squares - sum * sum / n;
        if (spread < n * 12 * 12) return 0;   // plain paper
        double at = Between(light);
        return 1 - within / spread - 2.0 * round.Count(v => v < at) / round.Count;
    }

    static double[] Sharpened(double[] light)
    {
        double paper = light.Max();
        double At(int col, int row) => col < 0 || row < 0 || col >= Cells || row >= Cells ? paper : light[row * Cells + col];
        return light.Select((v, i) => (Col: i % Cells, Row: i / Cells, V: v))
            .Select(c => c.V - 0.15 * (At(c.Col - 1, c.Row) + At(c.Col + 1, c.Row) + At(c.Col, c.Row - 1) + At(c.Col, c.Row + 1))).ToArray();
    }

    /// <summary>The level that parts light cells from dark ones.</summary>
    static double Between(double[] light)
    {
        double at = light.Average();
        for (int round = 0; round < 4; round++)
        {
            double mid = at;
            at = (light.Where(v => v < mid).DefaultIfEmpty(mid).Average() + light.Where(v => v >= mid).DefaultIfEmpty(mid).Average()) / 2;
        }
        return at;
    }
}

/// <summary>Reed–Solomon over GF(256): the bytes after the data repair up to half their number of misread bytes, wherever those are.</summary>
static class ReedSolomon
{
    static readonly byte[] Exp = new byte[512];
    static readonly int[] Log = new int[256];

    static ReedSolomon()
    {
        for (int i = 0, x = 1; i < 255; i++)
        {
            Exp[i] = Exp[i + 255] = (byte)x;
            Log[x] = i;
            x <<= 1;
            if (x > 255) x ^= 0x11D;
        }
    }

    static byte Mul(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : Exp[Log[a] + Log[b]];
    static byte Div(byte a, byte b) => a == 0 ? (byte)0 : Exp[Log[a] + 255 - Log[b]];

    /// <summary>Fills <paramref name="code"/> after its first <paramref name="data"/> bytes with their check bytes.</summary>
    public static void Encode(byte[] code, int data)
    {
        int check = code.Length - data;
        byte[] generator = [1];
        for (int i = 0; i < check; i++)
        {
            var next = new byte[generator.Length + 1];
            for (int j = 0; j < generator.Length; j++) { next[j] ^= generator[j]; next[j + 1] ^= Mul(generator[j], Exp[i]); }
            generator = next;
        }
        var rest = new byte[code.Length];
        Array.Copy(code, rest, data);
        for (int i = 0; i < data; i++)
            if (rest[i] is var lead && lead != 0)
                for (int j = 0; j < generator.Length; j++) rest[i + j] ^= Mul(generator[j], lead);
        Array.Copy(rest, data, code, data, check);
    }

    /// <summary>Repairs <paramref name="code"/> in place; false when too much of it is wrong.</summary>
    public static bool Correct(byte[] code, int data)
    {
        int n = code.Length, check = n - data;
        var syndromes = Syndromes(code, check);
        if (syndromes.All(s => s == 0)) return true;

        // Berlekamp–Massey: the polynomial (lowest power first) whose roots say where the errors are.
        var locator = new byte[check + 1]; var before = new byte[check + 1];
        locator[0] = before[0] = 1;
        int errors = 0, since = 1; byte last = 1;
        for (int i = 0; i < check; i++)
        {
            byte off = syndromes[i];
            for (int j = 1; j <= errors; j++) off ^= Mul(locator[j], syndromes[i - j]);
            if (off == 0) { since++; continue; }
            var old = (byte[])locator.Clone();
            byte by = Div(off, last);
            for (int j = 0; j + since <= check; j++) locator[j + since] ^= Mul(by, before[j]);
            if (2 * errors <= i) { errors = i + 1 - errors; before = old; last = off; since = 1; }
            else since++;
        }
        if (errors > check / 2) return false;

        // Where (a byte's power is its distance from the end), then by how much (Forney).
        var wrong = Enumerable.Range(0, n).Where(p => At(locator, (255 - p) % 255) == 0).ToList();
        if (wrong.Count != errors) return false;
        var value = new byte[check];
        for (int i = 0; i < check; i++) for (int j = 0; j <= i; j++) value[i] ^= Mul(syndromes[i - j], locator[j]);
        var slope = new byte[check];
        for (int i = 1; i <= check; i += 2) slope[i - 1] = locator[i];
        foreach (int p in wrong)
        {
            int inverse = (255 - p) % 255;
            byte under = At(slope, inverse);
            if (under == 0) return false;
            code[n - 1 - p] ^= Mul(Exp[p], Div(At(value, inverse), under));
        }
        return Syndromes(code, check).All(s => s == 0);
    }

    static byte[] Syndromes(byte[] code, int check) => Enumerable.Range(0, check).Select(i =>
    {
        byte sum = 0;
        foreach (byte b in code) sum = (byte)(Mul(sum, Exp[i]) ^ b);
        return sum;
    }).ToArray();

    /// <summary>A polynomial, lowest power first, at 2 to the <paramref name="power"/>.</summary>
    static byte At(byte[] poly, int power)
    {
        byte sum = 0;
        for (int i = poly.Length - 1; i >= 0; i--) sum = (byte)(Mul(sum, Exp[power]) ^ poly[i]);
        return sum;
    }
}
