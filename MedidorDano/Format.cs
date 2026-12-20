using System.Globalization;

namespace MedidorDano;

/// <summary>Números en formato español: 12.345 · 12,3 k · 1,23 M.</summary>
public static class Format
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static string Number(double v, bool shortForm)
    {
        if (shortForm)
        {
            if (v >= 1_000_000) return (v / 1_000_000).ToString("0.00", Es) + " M";
            if (v >= 10_000) return (v / 1_000).ToString("0.0", Es) + " k";
        }
        return v.ToString("#,0", Es);
    }

    public static string Pct(double v) => v.ToString("0", Es) + " %";

    public static string Time(double seconds)
    {
        var s = (int)seconds;
        return $"{s / 60}:{s % 60:00}";
    }
}
