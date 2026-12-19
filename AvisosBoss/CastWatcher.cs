using System.Linq;
using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using LuminaAction = Lumina.Excel.Sheets.Action;
using LuminaStatus = Lumina.Excel.Sheets.Status;

namespace AvisosBoss;

/// <summary>Qué hay que avisar para una habilidad, ya con tus cambios aplicados.</summary>
public sealed record Resolved(string Text, string? Group, string? Label, string Cat, Vector4 Color, float Scale, string? Encounter = null);

/// <summary>Un aviso que se está mostrando ahora.</summary>
public sealed class ActiveCallout
{
    public ulong Caster;
    public uint ActionId;
    public Resolved Info = null!;
    public string ActionName = "";
    public float CastTime;
    public DateTime Start;
    public string? Target;      // "¡SOBRE TI!" o el nombre del jugador al que apunta
    public bool TargetIsMe;
    public string? Key;         // avisos que duran mientras exista algo (tethers, debuffs)
    public bool SeenThisFrame;
}

/// <summary>Una habilidad en el resumen del combate.</summary>
public sealed class FightStat
{
    public string Name = "";
    public int Inside;  // estabas dentro cuando cayó
    public int Dodged;  // estabas fuera cuando cayó
}

/// <summary>Resumen de un combate (o wipe).</summary>
public sealed record FightSummary(string? Encounter, TimeSpan Duration, List<FightStat> Stats, List<string> Deaths);

/// <summary>Un debuff de boss que tienes encima ahora (para dibujarlo como icono).</summary>
public readonly record struct DebuffNow(uint StatusId, uint IconId, string Name, float Remaining, int Stacks, Vector4 Color);

/// <summary>Un casteo enemigo visto (pestaña Registro).</summary>
public sealed record SeenCast(DateTime Time, string Caster, uint ActionId, string ActionName, float CastTime);

/// <summary>
/// Cada frame mira los enemigos cercanos. Cuando uno empieza a castear, busca la habilidad en la base de datos
/// (y en tus cambios) y la anuncia. También avisa de marcadores, tethers y debuffs de bosses sobre ti.
/// Solo lee información del juego, no actúa por ti.
/// </summary>
public sealed class CastWatcher : IDisposable
{
    private const int MaxRecent = 300;
    public const string OnYou = "¡SOBRE TI!";

    private readonly Plugin plugin;
    private readonly HashSet<(ulong, uint)> announced = new();
    private readonly HashSet<(ulong, uint)> castingNow = new();
    private readonly Dictionary<string, DateTime> lastSpoken = new();
    private readonly List<TetherNow> tethers = new();
    private readonly Dictionary<string, float> maxRemaining = new();

    public List<ActiveCallout> Active { get; } = new();

    /// <summary>Debuffs de bosses sobre ti, cuando se muestran como iconos.</summary>
    public List<DebuffNow> Debuffs { get; } = new();
    public List<SeenCast> Recent { get; } = new();
    public Events Events { get; } = new();
    public LearnedTimelines Learned { get; }

    /// <summary>Lo siguiente que va a hacer el boss según la línea de tiempo del combate (o null).</summary>
    public NextInfo? Next { get; private set; }
    public Timelines Timelines { get; } = new();

    // Peligro: AoEs que te van a dar
    private readonly Dictionary<(ulong, uint), bool> insideBefore = new();
    private readonly HashSet<(ulong, uint)> dangerSeen = new();
    private DateTime lastDangerSound;

    // Mitigación
    private readonly HashSet<string> mitigationAnnounced = new();

    // Miradas
    private readonly HashSet<(ulong, uint)> gazeSeen = new();
    public bool GazeNow { get; private set; }

    // Resumen del combate: por habilidad, veces que estabas dentro al caer y veces que la esquivaste
    private readonly Dictionary<(ulong, uint), (uint Aid, string Name)> evaluated = new();
    public readonly Dictionary<uint, FightStat> FightStats = new();
    private bool fightActive;
    private DateTime fightStart;
    private DateTime lastInCombat;
    public FightSummary? LastSummary { get; private set; }
    private readonly Dictionary<(ulong, uint), (uint Aid, string Name)> castingInfo = new();
    private readonly List<(DateTime Time, string Name, bool Inside)> recentEnds = new();
    private readonly List<string> fightDeaths = new();
    private bool wasDead;

    /// <summary>Clave del combate para el registro de muertes.</summary>
    public string FightKey => CurrentEncounter ?? $"zona:{ZoneKey}";
    public event Action<FightSummary>? FightEnded;

    /// <summary>¿Estás ahora dentro de un AoE que se está casteando? Y cuánto le falta al más próximo.</summary>
    public bool DangerNow { get; private set; }

    /// <summary>Estás dentro de un AoE que se está casteando (se calcula aunque la alarma esté apagada, para el punto de los pies).</summary>
    public bool InsideAoE { get; private set; }
    public float DangerRemaining { get; private set; }

    /// <summary>Combate en el que estamos, deducido de lo que lanza el boss (o null si no se sabe).</summary>
    public string? CurrentEncounter { get; private set; }

    public CastWatcher(Plugin plugin)
    {
        this.plugin = plugin;
        Learned = new LearnedTimelines(Plugin.PluginInterface.ConfigDirectory.FullName);
        Events.MarkerAppeared += OnMarker;
        Plugin.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Plugin.Framework.Update -= OnUpdate;
        Events.MarkerAppeared -= OnMarker;
        Events.Dispose();
    }

    public static bool InCombat => Plugin.Condition[ConditionFlag.InCombat];

    public static bool InDuty =>
        Plugin.Condition[ConditionFlag.BoundByDuty] ||
        Plugin.Condition[ConditionFlag.BoundByDuty56] ||
        Plugin.Condition[ConditionFlag.BoundByDuty95];

    public static string ZoneKey => Plugin.ClientState.TerritoryType.ToString();

    /// <summary>Rol del personaje según el juego: 1 tanque, 2 DPS cuerpo a cuerpo, 3 DPS a distancia, 4 healer.</summary>
    public static byte Role => (byte)(Plugin.ObjectTable.LocalPlayer?.ClassJob.ValueNullable?.Role ?? 0);

    public static bool IsTank => Role == 1;

    private void OnUpdate(IFramework framework)
    {
        try
        {
            var cfg = plugin.Configuration;
            var now = DateTime.Now;
            Active.RemoveAll(a => a.Key == null && (now - a.Start).TotalSeconds > a.CastTime + cfg.LingerSeconds);
            if (Next != null && (now - Next.At).TotalSeconds > 3) Next = null;
            plugin.Overrides.Update();
            Learned.Update(InCombat);

            if (!cfg.Enabled || !Plugin.ClientState.IsLoggedIn || (cfg.OnlyInDuty && !InDuty))
            {
                announced.Clear();
                Timelines.Reset();
                Next = null;
                CurrentEncounter = null;
                DangerNow = false;
                InsideAoE = false;
                GazeNow = false;
                Debuffs.Clear();
                mitigationAnnounced.Clear();
                if (!cfg.Enabled) Active.Clear();
                Active.RemoveAll(a => a.Key != null);
                return;
            }

            TrackFight();
            castingNow.Clear();
            DangerNow = false;
            InsideAoE = false;
            GazeNow = false;
            DangerRemaining = float.MaxValue;
            var me = Plugin.ObjectTable.LocalPlayer;
            foreach (var obj in Plugin.ObjectTable)
            {
                if (obj is not IBattleNpc npc || npc.BattleNpcKind != BattleNpcSubKind.Combatant) continue;
                if (!npc.IsCasting || npc.CastActionId == 0) continue;

                var key = (npc.GameObjectId, npc.CastActionId);
                castingNow.Add(key);
                if (!castingInfo.ContainsKey(key)) castingInfo[key] = (npc.CastActionId, GetActionName(npc.CastActionId));
                if (announced.Add(key)) OnCastStarted(npc);
                if ((cfg.DangerEnabled || (cfg.HitboxDot && cfg.HitboxDangerColor)) && me != null) CheckDanger(npc, key, me.Position);
                if (cfg.GazeEnabled && me != null) CheckGaze(npc, key, me);
            }
            // Casteos que acaban de terminar (todos): para saber con qué mueres
            foreach (var (k, v) in castingInfo)
                if (!castingNow.Contains(k))
                    recentEnds.Add((DateTime.Now, v.Name, insideBefore.TryGetValue(k, out var inside) && inside));
            foreach (var k in new List<(ulong, uint)>(castingInfo.Keys)) if (!castingNow.Contains(k)) castingInfo.Remove(k);
            recentEnds.RemoveAll(e => (DateTime.Now - e.Time).TotalSeconds > 6);
            CheckDeath(me);

            announced.IntersectWith(castingNow);
            dangerSeen.IntersectWith(castingNow);
            gazeSeen.IntersectWith(castingNow);
            // Casteos que acaban de terminar: ¿estabas dentro cuando cayó?
            foreach (var k in new List<(ulong, uint)>(insideBefore.Keys))
            {
                if (castingNow.Contains(k)) continue;
                if (fightActive && evaluated.TryGetValue(k, out var ev))
                {
                    if (!FightStats.TryGetValue(ev.Aid, out var st)) FightStats[ev.Aid] = st = new FightStat { Name = ev.Name };
                    if (insideBefore[k]) st.Inside++; else st.Dodged++;
                }
                if (evaluated.TryGetValue(k, out var evd)) Diagnostics.Add($"FIN {evd.Aid} «{evd.Name}»: estabas {(insideBefore[k] ? "DENTRO" : "fuera")} al acabar el casteo");
                insideBefore.Remove(k);
                evaluated.Remove(k);
            }

            if (cfg.Category("mitigation").Enabled) CheckMitigation();

            // Avisos que duran mientras exista algo: tethers y debuffs sobre ti
            foreach (var a in Active) a.SeenThisFrame = false;
            Debuffs.Clear();
            if (cfg.Category("tether").Enabled) CheckTethers();
            if (cfg.Category("debuff").Enabled) CheckDebuffs();
            if (cfg.SolutionsEnabled && cfg.Category("solution").Enabled) CheckSolutions();
            if (cfg.PlanEnabled && cfg.Category("plan").Enabled) CheckPlan();
            if (cfg.PhaseWarnings && cfg.Category("phase").Enabled) CheckPhase();
            Active.RemoveAll(a => a.Key != null && !a.SeenThisFrame);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "[Avisos] Error vigilando casteos");
        }
    }

    // ================= Casteos =================

    private void OnCastStarted(IBattleNpc npc)
    {
        var id = npc.CastActionId;
        var castTime = npc.TotalCastTime;
        var name = GetActionName(id);

        Recent.Insert(0, new SeenCast(DateTime.Now, npc.Name.TextValue, id, name, castTime));
        if (Recent.Count > MaxRecent) Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);

        var info = Resolve(id);
        if (info?.Encounter != null) CurrentEncounter = info.Encounter;
        Diagnostics.Add($"CASTEO {id} «{name}» de {npc.Name.TextValue} ({castTime:0.0} s) → {(info == null ? "sin aviso" : info.Label != null ? $"► {info.Label}: {info.Text}" : info.Text)}{(info != null && castTime < plugin.Configuration.MinCastTime ? " (no se avisa: casteo corto)" : "")}");
        UpdateNext(id, npc);

        if (info == null) return;
        // Los avisos que has escrito tú salen siempre; el resto respeta el tiempo mínimo de casteo
        if (castTime < plugin.Configuration.MinCastTime && plugin.Overrides.Get(id)?.Text == null) return;

        var (target, isMe) = TargetOf(npc);
        Announce(info, npc.GameObjectId, id, name, castTime, target, isMe);
    }

    /// <summary>¿A quién apunta el casteo? Solo cuenta si es un jugador (no el propio enemigo ni el suelo).</summary>
    private (string? Name, bool IsMe) TargetOf(IBattleNpc npc)
    {
        if (!plugin.Configuration.ShowCastTarget) return (null, false);
        var targetId = npc.CastTargetObjectId;
        if (targetId == 0 || targetId == npc.GameObjectId) return (null, false);
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me != null && targetId == me.GameObjectId) return (OnYou, true);
        var target = Plugin.ObjectTable.SearchById(targetId);
        if (target is IPlayerCharacter pc) return ($"sobre {pc.Name.TextValue}", false);
        return (null, false);
    }

    private void UpdateNext(uint id, IBattleNpc npc)
    {
        var cfg = plugin.Configuration;
        if (!cfg.Category("next").Enabled) return;

        var remaining = Math.Max(0f, npc.TotalCastTime - npc.CurrentCastTime);
        var r = Timelines.OnCast(id, Plugin.ClientState.TerritoryType, cfg.UseCactbotTimelines, remaining);
        if (r != null)
        {
            var (ev, seconds, encounter) = r.Value;
            var fromCactbot = encounter.StartsWith("cactbot:", StringComparison.Ordinal);
            if (!fromCactbot) CurrentEncounter ??= Database.EncounterFromNamespace(encounter);
            if (seconds > cfg.NextMaxSeconds) { Next = null; return; }
            var text = DescribeEvent(ev);
            if (!string.IsNullOrWhiteSpace(text))
            {
                Next = new NextInfo(text, DateTime.Now.AddSeconds(seconds), encounter);
                Diagnostics.Add($"SIGUIENTE ({(fromCactbot ? "cactbot" : "BossMod")}): {text} en {seconds:0.0} s");
            }
            Learned.OnCast(ZoneKey, npc, id, InCombat); // seguimos grabando, por si acaso
            return;
        }

        // Sin línea de tiempo de BossMod: la aprendida en intentos anteriores
        var learned = Learned.OnCast(ZoneKey, npc, id, InCombat);
        if (learned == null || !cfg.UseLearnedTimelines) return;
        var p = learned.Value;
        var inSecs = p.In;
        if (inSecs > cfg.NextMaxSeconds) { Next = null; return; }
        string Describe(uint aid)
        {
            var info = Resolve(aid, ignoreFilters: true);
            return info != null ? (info.Label != null ? $"► {info.Label}: {info.Text}" : info.Text) : GetActionName(aid);
        }
        var t = p.Aids.Count == 1 ? Describe(p.Aids[0]) : string.Join(" o ", p.Aids.Select(Describe));
        Next = new NextInfo(t, DateTime.Now.AddSeconds(inSecs), "aprendida");
        Diagnostics.Add($"SIGUIENTE (aprendida, {p.Agree}/{p.Seen} intentos coinciden): {t} en {inSecs:0.0} s");
    }

    /// <summary>Texto para un paso futuro: tu aviso o el de la base de datos; si el boss elige, las opciones posibles.</summary>
    public string DescribeEvent(TimelineEvent ev)
    {
        if (ev.Aids.Count == 1)
        {
            var info = Resolve(ev.Aids[0], ignoreFilters: true);
            if (info != null) return info.Label != null ? $"► {info.Label}: {info.Text}" : info.Text;
            return ev.Name.Length > 0 ? ev.Name : GetActionName(ev.Aids[0]);
        }

        // Varias posibilidades: si son variantes de la misma mecánica, se muestran las opciones
        string? label = null;
        var values = new List<string>();
        foreach (var aid in ev.Aids)
        {
            if (Database.Variants.TryGetValue(aid, out var v))
            {
                label ??= Database.GameLabel(v);
                var val = (plugin.Overrides.Get(aid)?.Text ?? v.Value).ToUpperInvariant();
                if (!values.Contains(val)) values.Add(val);
            }
        }
        if (label != null && values.Count > 1) return $"► {label}: ¿{string.Join(" o ", values)}?";
        if (ev.Name.Length > 0) return ev.Name;
        var first = Resolve(ev.Aids[0], ignoreFilters: true);
        return first?.Text ?? GetActionName(ev.Aids[0]);
    }

    /// <summary>Busca qué avisar para una habilidad. Devuelve null si no hay nada (o está oculto/desactivado).</summary>
    public Resolved? Resolve(uint id, bool ignoreFilters = false)
    {
        var cfg = plugin.Configuration;
        var ov = plugin.Overrides.Get(id);
        if (ov?.Hide == true && !ignoreFilters) return null;

        string? text = null, group = null, label = null, encounter = null;
        string cat;

        if (Database.Variants.TryGetValue(id, out var v))
        {
            cat = "variant";
            group = v.Group;
            label = Database.GameLabel(v);
            text = ov?.Text ?? v.Value.ToUpperInvariant();
            encounter = Database.EncounterFromGroup(v.Group);
        }
        else if (Database.Shapes.TryGetValue(id, out var s))
        {
            cat = s.Cat;
            text = ov?.Text ?? s.Text;
            encounter = s.Note;
        }
        else if (ov?.Text != null)
        {
            cat = "custom";
            text = ov.Text;
        }
        else if (cfg.UseGameDataFallback || ignoreFilters)
        {
            cat = "auto";
            text = GameShapes.Describe(id);
        }
        else
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!ignoreFilters && encounter != null && cfg.DisabledEncounters.Contains(encounter) && ov?.Text == null) return null;

        var style = cfg.Category(cat);
        if (!style.Enabled && !ignoreFilters && ov?.Text == null) return null;

        var scale = ov?.Scale ?? 1f;
        if (cat == "tank" && !ignoreFilters)
        {
            switch (cfg.TankbusterMode)
            {
                case TankbusterMode.OnlyTanks when !IsTank: return null;
                case TankbusterMode.BigForTanks: scale *= IsTank ? 1.35f : 0.75f; break;
            }
        }

        return new Resolved(text, group, label, cat, ov?.Color ?? style.Color, scale, encounter);
    }

    // ================= Peligro: AoE que te va a dar =================

    private void CheckDanger(IBattleNpc npc, (ulong, uint) key, Vector3 me)
    {
        var cfg = plugin.Configuration;
        if (npc.TotalCastTime < cfg.DangerMinCastTime) return;
        var remaining = npc.TotalCastTime - npc.CurrentCastTime;
        if (remaining < 0.2f) return;
        if (Database.Shapes.TryGetValue(npc.CastActionId, out var s) && cfg.DisabledEncounters.Contains(s.Note)) return;
        if (plugin.Overrides.Get(npc.CastActionId)?.Hide == true) return;

        var hit = DangerZones.Hits(npc, me);
        if (hit == null) return;
        var inside = hit.Value;
        evaluated[key] = (npc.CastActionId, GetActionName(npc.CastActionId));
        var wasInside = insideBefore.TryGetValue(key, out var w) && w;
        insideBefore[key] = inside;
        if (!inside) return;

        InsideAoE = true;
        if (!cfg.DangerEnabled) return;
        DangerNow = true;
        DangerRemaining = Math.Min(DangerRemaining, remaining);

        // Sonar al empezar el casteo estando dentro, o al volver a entrar (si está activado)
        var first = dangerSeen.Add(key);
        if (!first && (wasInside || !cfg.DangerRepeat)) return;
        var now = DateTime.Now;
        if ((now - lastDangerSound).TotalSeconds < 1.0) return; // varios AoE a la vez: un solo aviso
        lastDangerSound = now;
        Diagnostics.Add($"ALARMA AoE: {npc.CastActionId} «{GetActionName(npc.CastActionId)}» (quedaban {remaining:0.0} s)");
        PlayDanger();
    }

    // ================= Miradas =================

    private void CheckGaze(IBattleNpc npc, (ulong, uint) key, IGameObject me)
    {
        if (!Database.Shapes.TryGetValue(npc.CastActionId, out var s) || !s.Text.StartsWith("Mirada", StringComparison.Ordinal)) return;
        if (plugin.Configuration.DisabledEncounters.Contains(s.Note)) return;
        if (npc.TotalCastTime - npc.CurrentCastTime < 0.2f) return;
        if (!DangerZones.IsLookingAt(npc, me)) return;
        GazeNow = true;
        if (gazeSeen.Add(key) && (DateTime.Now - lastDangerSound).TotalSeconds >= 1.0)
        {
            lastDangerSound = DateTime.Now;
            Diagnostics.Add($"ALARMA MIRADA: {npc.CastActionId} «{GetActionName(npc.CastActionId)}»");
            PlayDanger();
        }
    }

    // ================= Mitigación =================

    private void CheckMitigation()
    {
        var cfg = plugin.Configuration;
        var role = Role;
        foreach (var (ev, index, inSecs) in Timelines.Upcoming(cfg.MitigationLead))
        {
            if (inSecs <= 0.3f) continue;
            string? kind = null;
            foreach (var aid in ev.Aids)
            {
                if (!Database.Shapes.TryGetValue(aid, out var sh)) continue;
                if (sh.Cat == "raidwide") kind ??= "daño a toda la sala";
                if (sh.Cat == "tank") kind = "tankbuster";
            }
            if (kind == null && ev.Name.Contains("daño a toda la sala", StringComparison.OrdinalIgnoreCase)) kind = "daño a toda la sala";
            if (kind == null && ev.Name.Contains("tankbuster", StringComparison.OrdinalIgnoreCase)) kind = "tankbuster";
            if (kind == null) continue;

            var forMe = cfg.MitigationWho switch
            {
                MitigationWho.Everyone => true,
                MitigationWho.OnlyTanks => role == 1,
                _ => role == 1 || (role == 4 && kind != "tankbuster"),
            };
            if (!forMe) continue;

            var key = Timelines.StepKey(index);
            if (key.Length == 0 || !mitigationAnnounced.Add(key)) continue;
            var style = cfg.Category("mitigation");
            Announce(new Resolved($"Mitigación: {kind}", null, null, "mitigation", style.Color, 1f, CurrentEncounter), 0, 0, "Mitigación", inSecs);
        }
    }

    // ================= Resumen del combate =================

    private void CheckDeath(IGameObject? me)
    {
        if (me is not ICharacter ch) return;
        var dead = ch.IsDead || ch.CurrentHp == 0;
        if (dead && !wasDead && (fightActive || InCombat) && plugin.Configuration.TrackDeaths)
        {
            var now = DateTime.Now;
            string? cause = null;
            for (var i = recentEnds.Count - 1; i >= 0 && cause == null; --i)
                if (recentEnds[i].Inside && (now - recentEnds[i].Time).TotalSeconds <= 3) cause = recentEnds[i].Name;
            for (var i = recentEnds.Count - 1; i >= 0 && cause == null; --i)
                if ((now - recentEnds[i].Time).TotalSeconds <= 3) cause = recentEnds[i].Name;
            cause ??= "Causa desconocida";
            fightDeaths.Add(cause);
            Deaths.Add(FightKey, cause);
            Diagnostics.Add($"MUERTE: probablemente por «{cause}»");
        }
        wasDead = dead;
    }

    private void TrackFight()
    {
        var now = DateTime.Now;
        if (InCombat)
        {
            lastInCombat = now;
            if (!fightActive)
            {
                fightActive = true;
                fightStart = now;
                FightStats.Clear();
                fightDeaths.Clear();
            }
            return;
        }
        if (fightActive && (now - lastInCombat).TotalSeconds > 3)
        {
            fightActive = false;
            if (FightStats.Count == 0 && fightDeaths.Count == 0) return;
            var summary = new FightSummary(CurrentEncounter, now - fightStart, new List<FightStat>(FightStats.Values), new List<string>(fightDeaths));
            summary.Stats.Sort((a, b) => b.Inside != a.Inside ? b.Inside.CompareTo(a.Inside) : b.Dodged.CompareTo(a.Dodged));
            LastSummary = summary;
            FightEnded?.Invoke(summary);
        }
    }

    public unsafe void PlayDanger()
    {
        var cfg = plugin.Configuration;
        try
        {
            if (cfg.DangerSound)
                FFXIVClientStructs.FFXIV.Client.UI.UIGlobals.PlayChatSoundEffect((uint)Math.Clamp(cfg.DangerSoundId, 1, 16));
            if (cfg.DangerVoice)
                plugin.Speech.Speak("¡Sal!", Math.Max(cfg.TtsRate, 3), cfg.TtsVolume);
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, "[Avisos] No se pudo reproducir el sonido de peligro");
        }
    }

    // ================= Marcadores =================

    private void OnMarker(uint actorId, uint markerId)
    {
        var cfg = plugin.Configuration;
        // Para la ayuda para resolver: marcadores sobre ti y contadores de gente dentro del círculo
        if (Events.IsMe(actorId))
        {
            myMarkerTimes[markerId] = DateTime.Now;
            RecentMyMarkers.Remove(markerId);
            RecentMyMarkers.Insert(0, markerId);
            if (RecentMyMarkers.Count > 10) RecentMyMarkers.RemoveAt(RecentMyMarkers.Count - 1);
        }
        if (cfg.SolutionsEnabled)
        {
            var zone = Plugin.ClientState.TerritoryType;
            foreach (var r in Solutions.CountRules)
                if (r.Marker == markerId && !cfg.DisabledSolutions.Contains(r.Id) && Solutions.ZoneOf(r.Encounter) == zone)
                    activeCounts.Add((r, actorId, DateTime.Now.AddSeconds(r.Seconds)));
        }

        if (!cfg.Category("marker").Enabled) return;
        if (cfg.OnlyInDuty && !InDuty) return;
        if (CurrentEncounter != null && cfg.DisabledEncounters.Contains(CurrentEncounter)) return;

        var isMe = Events.IsMe(actorId);
        Diagnostics.Add($"MARCADOR {markerId} sobre {Plugin.ObjectTable.SearchByEntityId(actorId)?.Name.TextValue ?? actorId.ToString()}{(isMe ? " (TÚ)" : "")} → {Extras.IconText(markerId, CurrentEncounter) ?? "sin nombre conocido"}");
        if (!isMe && !(cfg.MarkersForParty && Events.IsPartyMember(actorId))) return;

        var text = Extras.IconText(markerId, CurrentEncounter);
        if (text == null && !cfg.ShowUnknownMarkers) return;
        text ??= $"Marcador {markerId}";

        var cat = text.StartsWith("Tankbuster", StringComparison.Ordinal) ? "tank" : "marker";
        var style = cfg.Category(cat);
        var scale = 1f;
        if (cat == "tank" && cfg.TankbusterMode == TankbusterMode.BigForTanks) scale = IsTank ? 1.35f : 0.75f;

        var who = Plugin.ObjectTable.SearchByEntityId(actorId)?.Name.TextValue ?? "";
        var info = new Resolved(text, null, null, cat, style.Color, scale, CurrentEncounter);
        Announce(info, 0x1_0000_0000UL + actorId, markerId, $"Marcador {markerId}", cfg.MarkerSeconds, isMe ? OnYou : $"sobre {who}", isMe);
    }

    // ================= Tethers =================

    private void CheckTethers()
    {
        var cfg = plugin.Configuration;
        if (CurrentEncounter != null && cfg.DisabledEncounters.Contains(CurrentEncounter)) return;
        Events.ReadTethers(tethers);
        foreach (var t in tethers)
        {
            var meInvolved = Events.IsMe(t.SourceId) || Events.IsMe(t.TargetId);
            var partyInvolved = Events.IsPartyMember(t.SourceId) || Events.IsPartyMember(t.TargetId);
            if (!meInvolved && !(cfg.MarkersForParty && partyInvolved)) continue;

            var text = Extras.TetherText(t.TetherId, CurrentEncounter);
            if (text == null && !cfg.ShowUnknownMarkers) continue;
            text ??= $"Tether {t.TetherId}";

            var other = Events.IsMe(t.SourceId) ? t.Target : t.Source;
            var target = meInvolved ? OnYou : $"sobre {(Events.IsPartyMember(t.SourceId) ? t.Source : t.Target)}";
            var style = cfg.Category("tether");
            UpsertPersistent($"tether:{t.SourceId}:{t.TargetId}:{t.TetherId}",
                new Resolved(text, null, null, "tether", style.Color, 1f, CurrentEncounter),
                other.Length > 0 ? $"con {other}" : "", 0, target, meInvolved);
        }
    }

    // ================= Debuffs de bosses sobre ti =================

    private void CheckDebuffs()
    {
        var cfg = plugin.Configuration;
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null) return;
        foreach (var st in me.StatusList)
        {
            if (st.StatusId == 0 || !Extras.IsBossStatus(st.StatusId, out var enc)) continue;
            if (cfg.DisabledEncounters.Contains(enc)) continue;
            var row = Plugin.DataManager.GetExcelSheet<LuminaStatus>().GetRowOrDefault(st.StatusId);
            if (row == null || row.Value.StatusCategory != 2) continue; // solo perjudiciales
            var ov = plugin.Overrides.Get(0x8000_0000 + st.StatusId);
            if (ov?.Hide == true) continue;

            var name = row.Value.Name.ExtractText();
            var style = cfg.Category("debuff");
            if (cfg.DebuffStyle == DebuffStyle.Icons)
            {
                // Como en el juego: los estados con acumulaciones tienen un icono distinto por cada nivel
                var stacks = row.Value.MaxStacks > 1 ? (int)st.Param : 0;
                var icon = row.Value.Icon + (uint)(stacks > 1 ? stacks - 1 : 0);
                Debuffs.Add(new DebuffNow(st.StatusId, icon, ov?.Text ?? name, st.RemainingTime, stacks, ov?.Color ?? style.Color));
                continue;
            }
            var text = ov?.Text ?? (st.Param > 1 && row.Value.MaxStacks > 1 ? $"{name} ×{st.Param}" : name);
            UpsertPersistent($"status:{st.StatusId}", new Resolved(text, null, null, "debuff", ov?.Color ?? style.Color, ov?.Scale ?? 1f, enc),
                "Debuff en ti", st.RemainingTime, OnYou, true);
        }
    }

    /// <summary>Crea o actualiza un aviso que dura mientras exista algo (un tether, un debuff).</summary>
    // ================= Plan de mitigación y fases =================

    private void CheckPlan()
    {
        var cfg = plugin.Configuration;
        var enc = Timelines.CurrentEncounterKey;
        if (enc == null || cfg.MitigationPlan.Count == 0) return;
        var job = MitigationPlan.CurrentJob;
        if (job.Length == 0) return;
        var style = cfg.Category("plan");
        foreach (var (ev, idx, inSecs) in Timelines.Upcoming(cfg.PlanLead))
        {
            if (!cfg.MitigationPlan.TryGetValue(MitigationPlan.Key(enc, idx, job), out var aid) || aid == 0) continue;
            var name = GetActionName(aid);
            var recast = MitigationPlan.Recast(aid);
            var text = recast > 0.5f ? $"¡Usa {name}! (en recarga: {recast:0} s)" : $"¡Usa {name}!";
            var key = $"plan:{enc}:{idx}";
            var first = !Active.Exists(a => a.Key == key);
            UpsertPersistent(key, new Resolved(text, null, null, "plan", style.Color, 1.2f, CurrentEncounter), name, Math.Max(0f, inSecs), null, false);
            if (first) Diagnostics.Add($"PLAN: {text} para «{DescribeEvent(ev)}» en {inSecs:0.0} s");
        }
    }

    private void CheckPhase()
    {
        var cfg = plugin.Configuration;
        var r = Phases.Update(InCombat, cfg.PhaseLeadPct);
        if (r == null) return;
        var style = cfg.Category("phase");
        UpsertPersistent("phase", new Resolved(r.Value.Text, null, null, "phase", style.Color, r.Value.Crossed ? 1.3f : 1.1f, CurrentEncounter),
            "Fase", r.Value.Remaining, null, false);
    }

    // ================= Ayuda para resolver =================

    private readonly Dictionary<uint, DateTime> myMarkerTimes = new();
    private readonly List<TetherNow> solutionTethers = new();
    private readonly List<(CountRule Rule, uint Target, DateTime Until)> activeCounts = new();

    /// <summary>Últimos marcadores que te han puesto (para el editor de soluciones).</summary>
    public List<uint> RecentMyMarkers { get; } = new();
    private readonly HashSet<string> solutionsShown = new();


    private readonly Solutions.Now solNow = new();

    private void CheckSolutions()
    {
        var cfg = plugin.Configuration;
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me == null) return;
        var sn = solNow;
        sn.Zone = Plugin.ClientState.TerritoryType;
        sn.Role = Solutions.CurrentRole();
        sn.MyStatuses.Clear();
        foreach (var st in me.StatusList)
            if (st.StatusId != 0) sn.MyStatuses[st.StatusId] = (int)st.Param;
        sn.EnemyStatuses.Clear();
        foreach (var o in Plugin.ObjectTable)
            if (o is IBattleNpc npc && npc.BattleNpcKind == BattleNpcSubKind.Combatant && !npc.IsDead)
                foreach (var st in npc.StatusList)
                    if (st.StatusId != 0) sn.EnemyStatuses[st.StatusId] = Math.Max(sn.EnemyStatuses.GetValueOrDefault(st.StatusId), (int)st.Param);
        sn.TargetStatuses.Clear();
        if (Plugin.TargetManager.Target is IBattleChara tgt)
            foreach (var st in tgt.StatusList)
                if (st.StatusId != 0) sn.TargetStatuses[st.StatusId] = (int)st.Param;
        sn.Casts.Clear();
        foreach (var c in castingInfo.Values) sn.Casts.Add(c.Aid);
        var now = DateTime.Now;
        foreach (var k in new List<uint>(myMarkerTimes.Keys))
            if ((now - myMarkerTimes[k]).TotalSeconds > 60) myMarkerTimes.Remove(k);
        sn.Markers.Clear();
        foreach (var (m, t) in myMarkerTimes)
            if ((now - t).TotalSeconds <= Math.Max(3f, cfg.MarkerSeconds)) sn.Markers.Add(m);
        sn.Tethers.Clear();
        Events.ReadTethers(solutionTethers);
        foreach (var t in solutionTethers)
            if (Events.IsMe(t.SourceId) || Events.IsMe(t.TargetId)) sn.Tethers.Add(t.TetherId);

        var style = cfg.Category("solution");
        var shownNow = new HashSet<string>();
        void Show(Solution s)
        {
            var key = $"sol:{s.Id}";
            if (!shownNow.Add(key)) return;
            var duration = 0f;
            if (s.Status != 0)
                foreach (var st in me.StatusList)
                    if (st.StatusId == s.Status) duration = st.RemainingTime;
            var first = !solutionsShown.Contains(key);
            UpsertPersistent(key, new Resolved(s.Text, null, null, "solution", style.Color, 1.15f, CurrentEncounter),
                "Ayuda", duration, null, false);
            if (first) Diagnostics.Add($"AYUDA: {s.Text} ({s.Source}, estado {s.Status}, casteo {s.Cast}, marcador {s.Marker}, tether {s.Tether})");
        }
        foreach (var s in Solutions.BuiltIn)
            if (!cfg.DisabledSolutions.Contains(s.Id) && Solutions.Applies(s, sn)) Show(s);
        foreach (var s in cfg.MySolutions)
            if (s.Enabled && Solutions.Applies(s, sn)) Show(s);

        // Contadores: cuántos jugadores hay dentro del círculo del marcado
        activeCounts.RemoveAll(c => now > c.Until);
        foreach (var (rule, targetId, until) in activeCounts)
        {
            var target = Plugin.ObjectTable.SearchByEntityId(targetId);
            if (target == null) continue;
            var count = 0;
            foreach (var o in Plugin.ObjectTable)
                if (o is Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter pc && !pc.IsDead
                    && Vector2.Distance(new Vector2(pc.Position.X, pc.Position.Z), new Vector2(target.Position.X, target.Position.Z)) <= rule.Radius)
                    count++;
            var inside = Vector2.Distance(new Vector2(me.Position.X, me.Position.Z), new Vector2(target.Position.X, target.Position.Z)) <= rule.Radius;
            var safe = count % rule.Multiple != 0;
            var verdict = safe ? "bien" : rule.Multiple == 2 ? "par: ¡que salga o entre uno!" : "múltiplo de 3: ¡que salga o entre uno!";
            var text = $"{rule.Name}: dentro {count} · {verdict}{(inside ? "" : " (estás fuera)")}";
            var key = $"sol:{rule.Id}:{targetId}";
            if (!shownNow.Add(key)) continue;
            var color = safe ? style.Color : new Vector4(1f, 0.35f, 0.35f, 1f);
            UpsertPersistent(key, new Resolved(text, null, null, "solution", color, 1.15f, CurrentEncounter),
                rule.Name, (float)(until - now).TotalSeconds, null, false);
            if (!solutionsShown.Contains(key)) Diagnostics.Add($"AYUDA (contador): {text}");
        }
        solutionsShown.Clear();
        solutionsShown.UnionWith(shownNow);
    }

    private void UpsertPersistent(string key, Resolved info, string actionName, float remaining, string? target, bool isMe)
    {
        var now = DateTime.Now;
        if (!maxRemaining.TryGetValue(key, out var max) || remaining > max) maxRemaining[key] = max = remaining;
        var total = max > 0 ? max : 3600f; // sin duración: barra llena
        foreach (var a in Active)
        {
            if (a.Key != key) continue;
            a.SeenThisFrame = true;
            a.Info = info;
            a.CastTime = total;
            a.Start = max > 0 ? now.AddSeconds(-(total - remaining)) : now;
            return;
        }
        maxRemaining[key] = remaining;
        Announce(info, 0, 0, actionName, total, target, isMe, key);
    }

    // ================= Mostrar y anunciar =================

    public void Announce(Resolved info, ulong caster, uint actionId, string actionName, float castTime, string? target = null, bool targetIsMe = false, string? key = null)
    {
        var cfg = plugin.Configuration;
        if (cfg.ShowOverlay)
        {
            if (key == null) Active.RemoveAll(a => a.Caster == caster && caster != 0);
            Active.Add(new ActiveCallout
            {
                Caster = caster,
                ActionId = actionId,
                Info = info,
                ActionName = actionName,
                CastTime = Math.Max(castTime, 0.5f),
                Start = DateTime.Now,
                Target = target,
                TargetIsMe = targetIsMe,
                Key = key,
                SeenThisFrame = true,
            });
        }

        var spoken = info.Label != null ? $"{info.Label}: {info.Text}" : info.Text;
        if (key == null || !key.StartsWith("status:", StringComparison.Ordinal))
            Diagnostics.Add($"AVISO [{info.Cat}]: {spoken}{(target != null ? $" · {target}" : "")}");
        if (targetIsMe) spoken += ", sobre ti";
        // Si varios enemigos lanzan lo mismo a la vez, solo se avisa una vez por chat, mensaje o voz
        var now = DateTime.Now;
        if (lastSpoken.TryGetValue(spoken, out var last) && (now - last).TotalSeconds < 1.5) return;
        lastSpoken[spoken] = now;

        if (cfg.ShowToast) Plugin.ToastGui.ShowQuest(spoken);
        if (cfg.EchoToChat) Plugin.ChatGui.Print($"[Aviso] {spoken}");
        if (cfg.UseTts) plugin.Speech.Speak(spoken, cfg.TtsRate, cfg.TtsVolume);
    }

    /// <summary>Muestra un aviso de prueba de una habilidad (o un texto suelto si id = 0).</summary>
    public void Test(uint id)
    {
        var info = id != 0 ? Resolve(id, ignoreFilters: true) : null;
        info ??= new Resolved("Frontal (media sala)", null, null, "aoe", plugin.Configuration.Category("aoe").Color, 1f);
        Announce(info, 0, id, id != 0 ? GetActionName(id) : "Prueba", 4f, id == 0 ? OnYou : null, id == 0);
    }

    public static string GetActionName(uint actionId)
    {
        var row = Plugin.DataManager.GetExcelSheet<LuminaAction>().GetRowOrDefault(actionId);
        var name = row?.Name.ExtractText();
        return string.IsNullOrWhiteSpace(name) ? $"#{actionId}" : name;
    }
}
