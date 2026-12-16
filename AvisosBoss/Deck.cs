using System;

namespace AvisosBoss;

public enum DeckMode
{
    Auto,    // detectar la Steam Deck
    Always,  // usar siempre los ajustes de la Deck (para probarlos en el PC)
    Never,
}

/// <summary>
/// Ajustes propios de la Steam Deck: se aplican solos cuando el plugin está en la Deck, encima de tus ajustes y perfiles
/// (tamaño del texto, textos cortos, avisos a la vez). En el PC no cambia nada.
/// </summary>
public static class Deck
{
    private static bool? detected;

    /// <summary>¿Se está ejecutando en una Steam Deck? (Steam lo indica con la variable SteamDeck=1, que llega a través de Proton/Wine).</summary>
    public static bool Detected
    {
        get
        {
            detected ??= Detect();
            return detected.Value;
        }
    }

    private static bool Detect()
    {
        try
        {
            return Environment.GetEnvironmentVariable("SteamDeck") == "1"
                || Environment.GetEnvironmentVariable("SteamOS") == "1"
                || string.Equals(Environment.GetEnvironmentVariable("SteamDeviceType"), "steamdeck", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool Active(Configuration cfg) => cfg.DeckAdjust && cfg.DeckMode switch
    {
        DeckMode.Always => true,
        DeckMode.Never => false,
        _ => Detected,
    };

    public static float Scale(Configuration cfg) => Active(cfg) ? cfg.DeckScale : cfg.OverlayScale;
    public static bool ShortTexts(Configuration cfg) => Active(cfg) ? cfg.DeckShortTexts : cfg.ShortTexts;
    public static int MaxLines(Configuration cfg) => Active(cfg) ? cfg.DeckMaxLines : 0;
}
