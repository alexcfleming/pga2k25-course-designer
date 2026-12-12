using SkiaSharp;

namespace Pga2K25.YardageBook;

/// <summary>
/// Distance arcs from the pin, drawn only across the hole: every 50 yds from 100 out to 300, each sweeping as far as
/// <see cref="HalfWidthYards"/> either side of the line back to the tee, and labelled at its end on the player's right.
/// Shared by the Field Guide hole plates and the yardage book's "Distance arcs from the pin" choice.
/// </summary>
public static class PinArcs
{
    public const int FirstYards = 100, StepYards = 50, LastYards = 300;

    /// <summary>How far either side of the line an arc reaches, in yards (about the reference's look).</summary>
    public const double HalfWidthYards = 62;

    /// <summary>The arcs' radii in yards for a hole whose pin is <paramref name="pinToTeeYards"/> from the back tee: none within 30 yds of the tee.</summary>
    public static IEnumerable<int> Radii(double pinToTeeYards)
    {
        for (int y = FirstYards; y <= LastYards && y < pinToTeeYards - 30; y += StepYards) yield return y;
    }

    /// <summary>Half an arc's sweep, in degrees: out to <see cref="HalfWidthYards"/> either side of the line.</summary>
    public static float HalfSweep(int yards) => (float)(Math.Asin(Math.Min(1, HalfWidthYards / yards)) * 180 / Math.PI);

    static float Angle(SKPoint pin, SKPoint tee) => (float)(Math.Atan2(tee.Y - pin.Y, tee.X - pin.X) * 180 / Math.PI);

    /// <summary>Strokes the arc of <paramref name="yards"/> round <paramref name="pin"/>, centred on the line to <paramref name="tee"/>.</summary>
    public static void Draw(SKCanvas canvas, SKPoint pin, SKPoint tee, float unitsPerYard, int yards, SKPaint paint)
    {
        float r = yards * unitsPerYard, half = HalfSweep(yards);
        canvas.DrawArc(new SKRect(pin.X - r, pin.Y - r, pin.X + r, pin.Y + r), Angle(pin, tee) - half, 2 * half, false, paint);
    }

    /// <summary>The arc's end on the player's right, and the way along the arc out past that end (unit), for its label.</summary>
    public static (SKPoint End, SKPoint Out) LabelEnd(SKPoint pin, SKPoint tee, float unitsPerYard, int yards)
    {
        double t = (Angle(pin, tee) - HalfSweep(yards)) * Math.PI / 180;
        float r = yards * unitsPerYard;
        return (new SKPoint(pin.X + r * (float)Math.Cos(t), pin.Y + r * (float)Math.Sin(t)), new SKPoint((float)Math.Sin(t), -(float)Math.Cos(t)));
    }
}
