using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Configuration;

namespace AvisosBoss;

/// <summary>Cuándo se ve el marco de avisos una vez fijado.</summary>
public enum LockedVisibility
{
    InCombat = 0,          // solo en combate
    InDuty = 1,            // solo dentro de contenido (mazmorras, trials, raids...)
    InDutyInCombat = 2,    // solo en combate dentro de contenido
    OnlyWithCallouts = 3,  // solo cuando hay un aviso que mostrar
    Always = 4,            // siempre
}

/// <summary>Cómo se muestran los tankbusters según tu rol.</summary>
public enum TankbusterMode
{
    Everyone = 0,     // igual para todos
    BigForTanks = 1,  // grandes si eres tanque, pequeños si no
    OnlyTanks = 2,    // solo si eres tanque
}

/// <summary>Cómo se muestran los debuffs de bosses sobre ti.</summary>
public enum DebuffStyle
{
    Icons = 0,   // como en el juego: icono con el tiempo dentro, al lado de los avisos
    Text = 1,    // como un aviso más, con texto y barra
}

/// <summary>Dónde van los iconos de debuffs dentro del marco.</summary>
public enum DebuffPlacement
{
    Right = 0,   // a la derecha de los avisos
    Below = 1,   // debajo de los avisos
}

/// <summary>A quién se le recuerda la mitigación.</summary>
public enum MitigationWho
{
    TanksAndHealers = 0, // raidwides: tanques y healers; tankbusters: tanques
    OnlyTanks = 1,
    Everyone = 2,
}

/// <summary>Qué hacer al acabar un combate con el resumen.</summary>
public enum SummaryMode
{
    Window = 0,
    Chat = 1,
    Off = 2,
}

/// <summary>Un perfil: una copia guardada de los ajustes.</summary>
[Serializable]
public class Profile
{
    public string Name { get; set; } = "";
    public string Json { get; set; } = "";
}

[Serializable]
public class CategoryStyle
{
    public bool Enabled { get; set; } = true;
    public Vector4 Color { get; set; } = Vector4.One;
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // Interruptor general (la barra de arriba del minimapa y /avisos on|off)
    public bool Enabled { get; set; } = true;
    public bool ShowInServerBar { get; set; } = true;
    public bool ShowActionIcons { get; set; } = true;      // icono de la habilidad delante del aviso
    public bool ShortTexts { get; set; } = false;
    public bool UseCactbotTimelines { get; set; } = true;

    // Ayuda para resolver: «si tienes tal debuff, haz esto»
    public bool SolutionsEnabled { get; set; } = true;

    // Plan de mitigación (por combate y job) y avisos de cambio de fase
    public bool PlanEnabled { get; set; } = true;
    public float PlanLead { get; set; } = 5f;                   // segundos de antelación
    public Dictionary<string, uint> MitigationPlan { get; set; } = new();
    public bool PhaseWarnings { get; set; } = true;
    public float PhaseLeadPct { get; set; } = 5f;               // avisar cuando falte menos de este % para el cambio
    public List<string> DisabledSolutions { get; set; } = new(); // soluciones del plugin que has apagado
    public List<Solution> MySolutions { get; set; } = new();

    // Punto en los pies: el centro del personaje, que es lo que el juego mira para saber si un AoE te da
    public bool HitboxDot { get; set; } = false;
    public bool HitboxOnlyInCombat { get; set; } = false;
    public bool HitboxOnlyInDuty { get; set; } = false;
    public float HitboxSize { get; set; } = 4f;                 // radio en píxeles
    public System.Numerics.Vector4 HitboxColor { get; set; } = new(1f, 1f, 1f, 1f);
    public bool HitboxOutline { get; set; } = true;
    public System.Numerics.Vector4 HitboxOutlineColor { get; set; } = new(0f, 0f, 0f, 1f);
    public bool HitboxDangerColor { get; set; } = true;          // cambiar de color si estás dentro de un AoE
    public System.Numerics.Vector4 HitboxDangerColorValue { get; set; } = new(1f, 0.2f, 0.2f, 1f);
    public bool HitboxRing { get; set; } = false;                // anillo del tamaño de tu modelo (orientativo)  // líneas de tiempo de cactbot donde BossMod no tiene

    // Barras de próximas habilidades (como las de cactbot)
    public bool BarsEnabled { get; set; } = true;
    public bool BarsOnlyInCombat { get; set; } = true;
    public float BarsSeconds { get; set; } = 30f;          // cuánto por adelantado
    public int BarsMax { get; set; } = 5;                   // cuántas barras a la vez
    public float BarsWidth { get; set; } = 320f;
    public float BarsHeight { get; set; } = 22f;
    public float BarsTextScale { get; set; } = 1.0f;
    public bool BarsLocked { get; set; } = false;
    public bool BarsUseCategoryColor { get; set; } = true;
    public System.Numerics.Vector4 BarsColor { get; set; } = new(0.25f, 0.55f, 0.95f, 0.9f);
    public System.Numerics.Vector4 BarsBackground { get; set; } = new(0f, 0f, 0f, 0.55f);
    public float BarsSoonSeconds { get; set; } = 5f;        // por debajo de esto, la barra se resalta
    public bool GroupSimultaneous { get; set; } = true;   // avisos que caen a la vez, en una sola línea
    public float GroupSeconds { get; set; } = 1.0f;          // solo la palabra clave («CONO», «JUNTA»...)
    public bool TrackDeaths { get; set; } = true;
    public bool CheatSheetIfNotes { get; set; } = true;    // abrir la chuleta sola si tengo notas de ese combate          // apuntar con qué mueres

    // Steam Deck: se aplica solo allí, encima de los ajustes y perfiles
    public bool DeckAdjust { get; set; } = true;
    public DeckMode DeckMode { get; set; } = DeckMode.Auto;
    public float DeckScale { get; set; } = 1.6f;
    public bool DeckShortTexts { get; set; } = true;
    public int DeckMaxLines { get; set; } = 3;

    // Cuándo avisar
    public bool OnlyInDuty { get; set; } = true;
    public float MinCastTime { get; set; } = 2.0f;      // no avisar de casteos más cortos (no da tiempo a reaccionar)
    public bool UseGameDataFallback { get; set; } = false; // describir habilidades que no están en la base de datos

    // A quién apunta, marcadores, tethers, rol
    public bool ShowCastTarget { get; set; } = true;       // "¡SOBRE TI!" / "sobre Fulano"
    public TankbusterMode TankbusterMode { get; set; } = TankbusterMode.BigForTanks;
    public bool MarkersForParty { get; set; } = false;     // marcadores y tethers también sobre otros del grupo
    public bool ShowUnknownMarkers { get; set; } = false;  // marcadores sin nombre conocido ("Marcador 123")
    public float MarkerSeconds { get; set; } = 5f;         // cuánto se ve un aviso de marcador
    public bool UseLearnedTimelines { get; set; } = true;  // "Siguiente" con lo aprendido en combates sin línea de tiempo
    [System.Text.Json.Serialization.JsonIgnore] // no se copia en los perfiles
    public HashSet<string> DisabledEncounters { get; set; } = new();

    // Peligro: estás dentro de un AoE que va a caer
    public bool DangerEnabled { get; set; } = true;
    public bool DangerSound { get; set; } = true;
    public int DangerSoundId { get; set; } = 6;            // como <se.6> en el chat
    public bool DangerVoice { get; set; } = false;         // decir "¡Sal!" con la voz
    public bool DangerShowText { get; set; } = true;       // "¡ESTÁS DENTRO DEL AoE!" en el marco
    public float DangerMinCastTime { get; set; } = 1.0f;   // casteos más cortos no dan tiempo a reaccionar
    public bool DangerRepeat { get; set; } = true;         // volver a sonar si sales y vuelves a entrar
    public bool GazeEnabled { get; set; } = true;          // alarma si miras hacia una mirada (gaze)

    // Debuffs de bosses sobre ti
    public DebuffStyle DebuffStyle { get; set; } = DebuffStyle.Icons;
    public DebuffPlacement DebuffPlacement { get; set; } = DebuffPlacement.Right;
    public float DebuffIconSize { get; set; } = 44f;

    // Recordatorio de mitigación (se desactiva desmarcando su tipo en "Tipos y colores")
    public float MitigationLead { get; set; } = 5f;        // segundos de antelación
    public MitigationWho MitigationWho { get; set; } = MitigationWho.TanksAndHealers;

    // Chuleta del combate y resumen
    public bool CheatSheetAuto { get; set; } = true;       // abrir la chuleta al entrar en un combate conocido
    public SummaryMode SummaryMode { get; set; } = SummaryMode.Window;

    // Perfiles
    [System.Text.Json.Serialization.JsonIgnore] // no se copia en los perfiles
    public List<Profile> Profiles { get; set; } = new();
    [System.Text.Json.Serialization.JsonIgnore] // no se copia en los perfiles
    public Dictionary<string, string> ProfileRules { get; set; } = new(); // tipo de contenido -> perfil
    [System.Text.Json.Serialization.JsonIgnore] // no se copia en los perfiles
    public string ActiveProfile { get; set; } = "";

    // Overlay
    public bool ShowOverlay { get; set; } = true;
    public float OverlayScale { get; set; } = 2.0f;
    public bool OverlayLocked { get; set; } = false;
    public LockedVisibility LockedVisibility { get; set; } = LockedVisibility.InCombat;
    public bool ShowWhenCalloutsOutside { get; set; } = true; // mostrar igualmente si sale un aviso fuera de esos momentos
    public float LingerSeconds { get; set; } = 1.0f;
    public bool ShowCastBar { get; set; } = true;
    public float NextMaxSeconds { get; set; } = 30f; // no anunciar "siguiente" si falta más que esto
    public float NextScale { get; set; } = 0.7f;     // tamaño de la línea "Siguiente" respecto a los avisos

    // Fondo del marco de avisos
    public Vector4 OverlayBackground { get; set; } = DefaultOverlayBackground;
    public float OverlayRounding { get; set; } = 6f;

    // Barra de casteo de cada aviso
    public bool BarUseCalloutColor { get; set; } = true;  // la barra toma el color del aviso
    public Vector4 BarFillColor { get; set; } = DefaultBarFill;
    public Vector4 BarBackground { get; set; } = DefaultBarBackground;
    public Vector4 BarTextColor { get; set; } = DefaultBarText;
    public float BarWidth { get; set; } = 260f;
    public float BarHeight { get; set; } = 0f;              // 0 = automático

    public static readonly Vector4 DefaultOverlayBackground = new(0.05f, 0.05f, 0.08f, 0.55f);
    public static readonly Vector4 DefaultBarFill = new(0.95f, 0.6f, 0.15f, 1f);
    public static readonly Vector4 DefaultBarBackground = new(0.12f, 0.12f, 0.14f, 0.75f);
    public static readonly Vector4 DefaultBarText = new(1f, 1f, 1f, 1f);

    public void ResetFrameStyle()
    {
        OverlayBackground = DefaultOverlayBackground;
        OverlayRounding = 6f;
        BarUseCalloutColor = true;
        BarFillColor = DefaultBarFill;
        BarBackground = DefaultBarBackground;
        BarTextColor = DefaultBarText;
        BarWidth = 260f;
        BarHeight = 0f;
    }

    // Otros canales
    public bool ShowToast { get; set; } = false;
    public bool EchoToChat { get; set; } = false;
    public bool UseTts { get; set; } = false;
    public int TtsRate { get; set; } = 1;
    public int TtsVolume { get; set; } = 100;

    public Dictionary<string, CategoryStyle> Categories { get; set; } = new();

    public static readonly (LockedVisibility Mode, string Label)[] LockedVisibilityOptions =
    [
        (LockedVisibility.InCombat, "Solo en combate"),
        (LockedVisibility.InDuty, "Solo dentro de contenido (mazmorras, trials, raids...)"),
        (LockedVisibility.InDutyInCombat, "Solo en combate dentro de contenido"),
        (LockedVisibility.OnlyWithCallouts, "Solo cuando hay un aviso"),
        (LockedVisibility.Always, "Siempre"),
    ];

    public static readonly (string Id, string Label, Vector4 Color)[] CategoryDefaults =
    [
        ("variant", "Lo que elige el boss (izquierda/derecha, elementos...)", new(1f, 0.56f, 0.13f, 1f)),
        ("raidwide", "Daño a toda la sala", new(1f, 0.82f, 0.25f, 1f)),
        ("tank", "Tankbusters", new(1f, 0.45f, 0.3f, 1f)),
        ("group", "Juntarse / separarse / torres", new(0.45f, 0.8f, 1f, 1f)),
        ("enrage", "Enrage", new(1f, 0.25f, 0.25f, 1f)),
        ("aoe", "Zonas de daño (conos, líneas, círculos, donuts...)", new(1f, 1f, 1f, 1f)),
        ("auto", "Deducidos de los datos del juego", new(0.8f, 0.8f, 0.8f, 1f)),
        ("custom", "Mis avisos (habilidades añadidas por mí)", new(0.6f, 1f, 0.6f, 1f)),
        ("marker", "Marcadores sobre la cabeza (stack, spread...)", new(1f, 0.5f, 0.85f, 1f)),
        ("tether", "Tethers (uniones)", new(0.55f, 1f, 0.85f, 1f)),
        ("debuff", "Debuffs de bosses sobre ti (Doom...)", new(1f, 0.35f, 0.55f, 1f)),
        ("next", "Siguiente mecánica (según la línea de tiempo del combate)", new(0.65f, 0.8f, 1f, 1f)),
        ("mitigation", "Recordatorio de mitigación (antes de raidwides y tankbusters)", new(0.5f, 0.9f, 1f, 1f)),
        ("solution", "Ayuda para resolver (dónde ponerte según tu debuff)", new(0.4f, 1f, 0.55f, 1f)),
        ("plan", "Mi plan de mitigación («¡Usa Reprisal!»)", new(0.55f, 0.8f, 1f, 1f)),
        ("phase", "Cambio de fase por vida del boss", new(0.8f, 0.6f, 1f, 1f)),
    ];

    public CategoryStyle Category(string id)
    {
        if (!Categories.TryGetValue(id, out var style))
        {
            style = new CategoryStyle();
            foreach (var (cid, _, color) in CategoryDefaults)
            {
                if (cid == id) style.Color = color;
            }
            Categories[id] = style;
        }
        return style;
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
