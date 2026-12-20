using System;
using System.Collections.Generic;
using System.Globalization;
using Dalamud.Plugin.Ipc;
using Newtonsoft.Json.Linq;

namespace MedidorDano;

/// <summary>
/// Conexión con IINACT por la comunicación entre plugins de Dalamud (sin navegador ni red): nos suscribimos a
/// CombatData (los totales que calcula IINACT, igual que ACT) y a LogLine (para el desglose por habilidad).
/// </summary>
public sealed class IinactLink : IDisposable
{
    private const string Name = "MedidorDano.Datos";

    private readonly ICallGateProvider<JObject, bool> receiver;
    private ICallGateSubscriber<JObject, bool>? sender;
    private DateTime nextTry = DateTime.MinValue;
    private readonly object sync = new();

    public bool Connected { get; private set; }
    public DateTime LastData { get; private set; } = DateTime.MinValue;
    public string? Problem { get; private set; }

    /// <summary>Combate en curso (o el último) y los anteriores, el más reciente primero.</summary>
    public Fight? Current { get; private set; }
    public List<Fight> History { get; } = new();

    // Para el desglose: id de cada actor → nombre, y mascotas → dueño
    private readonly Dictionary<uint, string> names = new();
    private readonly Dictionary<uint, uint> owners = new();

    public IinactLink()
    {
        receiver = Plugin.PluginInterface.GetIpcProvider<JObject, bool>(Name);
        receiver.RegisterFunc(OnMessage);
    }

    /// <summary>Llamar de vez en cuando: si no estamos suscritos (o IINACT se ha reiniciado), lo intenta de nuevo.</summary>
    public void Tick()
    {
        var now = DateTime.Now;
        if (Connected && (now - LastData).TotalSeconds < 60) return;
        if (now < nextTry) return;
        nextTry = now.AddSeconds(Connected ? 30 : 5);
        try
        {
            var create = Plugin.PluginInterface.GetIpcSubscriber<string, bool>("IINACT.CreateSubscriber");
            if (!create.InvokeFunc(Name))
            {
                Problem = "IINACT está instalado pero todavía no está listo.";
                return;
            }
            sender = Plugin.PluginInterface.GetIpcSubscriber<JObject, bool>($"IINACT.IpcProvider.{Name}");
            sender.InvokeAction(JObject.FromObject(new { call = "subscribe", events = new[] { "CombatData", "LogLine" } }));
            if (!Connected) Plugin.Log.Information("[Medidor] Conectado con IINACT");
            Connected = true;
            Problem = null;
        }
        catch (Exception)
        {
            Connected = false;
            Problem = "No encuentro IINACT. Instálalo (ver la ventana de ajustes) y actívalo.";
        }
    }

    public void Dispose()
    {
        try
        {
            if (Connected) Plugin.PluginInterface.GetIpcSubscriber<string, bool>("IINACT.Unsubscribe").InvokeFunc(Name);
        }
        catch
        {
            // IINACT ya no está
        }
        receiver.UnregisterFunc();
    }

    // ================= Mensajes de IINACT =================

    private bool OnMessage(JObject data)
    {
        try
        {
            LastData = DateTime.Now;
            Connected = true;
            switch (data["type"]?.ToString())
            {
                case "CombatData":
                    OnCombatData(data);
                    break;
                case "LogLine":
                    if (data["line"] is JArray line) OnLogLine(line);
                    break;
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Debug(e, "[Medidor] Mensaje de IINACT no válido");
        }
        return true;
    }

    private void OnCombatData(JObject data)
    {
        if (data["Encounter"] is not JObject enc || data["Combatant"] is not JObject combatants) return;
        var fight = new Fight
        {
            Title = Str(enc, "title"),
            Zone = Str(enc, "CurrentZoneName"),
            Duration = Num(enc, "DURATION"),
            DurationText = Str(enc, "duration"),
            Active = Str(data, "isActive") == "true",
            TotalDps = Num(enc, "encdps"),
            TotalHps = Num(enc, "enchps"),
        };
        foreach (var (name, token) in combatants)
        {
            if (token is not JObject c) continue;
            fight.Rows.Add(new Row
            {
                Name = name,
                Job = Str(c, "Job").ToUpperInvariant(),
                Damage = Int(c, "damage"),
                Dps = Num(c, "encdps"),
                DamagePct = Num(c, "damage%"),
                Healed = Int(c, "healed"),
                Hps = Num(c, "enchps"),
                HealPct = Num(c, "healed%"),
                OverhealPct = Num(c, "OverHealPct"),
                Taken = Int(c, "damagetaken"),
                Deaths = (int)Int(c, "deaths"),
                CritPct = Num(c, "crithit%"),
                DirectPct = Num(c, "DirectHitPct"),
                MaxHit = Str(c, "maxhit"),
            });
        }

        lock (sync)
        {
            // ¿Es un combate nuevo? (cambia el título o vuelve a empezar la duración)
            var cur = Current;
            var isNew = cur == null || (!cur.Active && fight.Active) || fight.Duration + 1 < cur.Duration || (fight.Title != cur.Title && cur.Title.Length > 0 && !cur.Active);
            if (cur != null && isNew && cur.Duration > 5)
            {
                History.Insert(0, cur);
                var max = Math.Clamp(Plugin.Config.HistorySize, 1, 30);
                if (History.Count > max) History.RemoveRange(max, History.Count - max);
            }
            fight.Abilities = isNew || cur == null ? new Breakdowns() : cur.Abilities;
            Current = fight;
        }
    }

    // ================= Registro de combate: desglose por habilidad =================

    private void OnLogLine(JArray line)
    {
        if (line.Count < 2) return;
        switch (line[0]?.ToString())
        {
            case "03": // AddCombatant: id, nombre, ..., dueño (mascotas)
                if (line.Count > 6)
                {
                    var id = Hex(line[2]);
                    names[id] = line[3]?.ToString() ?? "";
                    var owner = Hex(line[6]);
                    if (owner != 0) owners[id] = owner;
                }
                break;
            case "21":
            case "22":
                OnAbility(line);
                break;
            case "24":
                OnTick(line);
                break;
        }
    }

    /// <summary>Quién se lleva el mérito: el dueño si es una mascota; tú apareces como "YOU", como en IINACT.</summary>
    private (string Who, bool Pet) Owner(uint id, string name)
    {
        var pet = false;
        if (owners.TryGetValue(id, out var owner) && owner != 0)
        {
            id = owner;
            pet = true;
            name = names.TryGetValue(owner, out var n) ? n : name;
        }
        var me = Plugin.ObjectTable.LocalPlayer;
        if (me != null && me.EntityId == id) return ("YOU", pet);
        return (name, pet);
    }

    private void OnAbility(JArray l)
    {
        if (l.Count < 24) return;
        var sourceId = Hex(l[2]);
        if (sourceId == 0 || sourceId >= 0x40000000 && !owners.ContainsKey(sourceId)) return; // solo jugadores y sus mascotas
        var (who, pet) = Owner(sourceId, l[3]?.ToString() ?? "");
        var actionId = Hex(l[4]);
        var ability = l[5]?.ToString() ?? "";
        var fight = Current;
        if (fight == null || !fight.Active) return;

        // 8 parejas (flags, valor) a partir del campo 8
        for (var i = 8; i + 1 < 24; i += 2)
        {
            var flags = Hex(l[i]);
            var value = Hex(l[i + 1]);
            var type = flags & 0xFF;
            if (type is 0x03 or 0x05 or 0x06)
            {
                var dmg = Decode(value);
                var sev = (flags >> 8) & 0xFF;
                lock (sync)
                {
                    var s = fight.Abilities.Get(false, who, $"{actionId}{(pet ? "p" : "")}", pet ? $"{ability} (mascota)" : ability, actionId, false, pet);
                    s.Total += dmg;
                    s.Hits++;
                    if ((sev & 0x20) != 0) s.Crits++;
                    if ((sev & 0x40) != 0) s.Directs++;
                    if (dmg > s.Max) s.Max = dmg;
                }
            }
            else if (type == 0x04)
            {
                var heal = Decode(value);
                var sev = (flags >> 16) & 0xFF;
                lock (sync)
                {
                    var s = fight.Abilities.Get(true, who, $"{actionId}{(pet ? "p" : "")}", pet ? $"{ability} (mascota)" : ability, actionId, false, pet);
                    s.Total += heal;
                    s.Hits++;
                    if ((sev & 0x20) != 0) s.Crits++;
                    if (heal > s.Max) s.Max = heal;
                }
            }
        }
    }

    /// <summary>Ticks de DoT/HoT: solo cuando el juego dice de quién son (si no, IINACT los reparte por su cuenta).</summary>
    private void OnTick(JArray l)
    {
        if (l.Count < 19) return;
        var which = l[4]?.ToString();
        var effectId = Hex(l[5]);
        var amount = (long)Hex(l[6]);
        var sourceId = Hex(l[17]);
        if (sourceId == 0 || sourceId == 0xE0000000 || effectId == 0 || amount <= 0) return;
        if (sourceId >= 0x40000000 && !owners.ContainsKey(sourceId)) return;
        var fight = Current;
        if (fight == null || !fight.Active) return;
        var (who, pet) = Owner(sourceId, l[18]?.ToString() ?? "");
        var status = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Status>().GetRowOrDefault(effectId)?.Name.ExtractText() ?? $"#{effectId}";
        var heal = which == "HoT";
        lock (sync)
        {
            var s = fight.Abilities.Get(heal, who, $"t{effectId}", $"{status} ({(heal ? "HoT" : "DoT")})", 0, true, pet);
            s.Total += amount;
            s.Hits++;
            if (amount > s.Max) s.Max = amount;
        }
    }

    /// <summary>Valor del registro → cantidad real (ver la guía de registros de cactbot).</summary>
    private static long Decode(uint v)
    {
        if ((v & 0x00004000) != 0)
        {
            var a = (v >> 24) & 0xFF;
            var b = (v >> 16) & 0xFF;
            var d = v & 0xFF;
            return (d << 16) | (a << 8) | b;
        }
        return v >> 16;
    }

    // ================= Utilidades =================

    public void Reset()
    {
        lock (sync)
        {
            if (Current != null && Current.Duration > 5) History.Insert(0, Current);
            Current = null;
        }
    }

    public T Read<T>(Func<T> f)
    {
        lock (sync) return f();
    }

    private static uint Hex(JToken? t)
    {
        var s = t?.ToString();
        return !string.IsNullOrEmpty(s) && uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    private static string Str(JObject o, string key) => o[key]?.ToString() ?? "";

    /// <summary>Número entero (daño, curación...): los puntos o comas son separadores de miles, salvo que detrás
    /// haya 1 o 2 cifras (entonces son decimales y se quitan).</summary>
    public static double Int(JObject o, string key)
    {
        var s = (o[key]?.ToString() ?? "").Trim();
        var last = s.LastIndexOfAny(new[] { '.', ',' });
        if (last >= 0 && s.Length - last - 1 is 1 or 2) s = s[..last];
        var digits = new System.Text.StringBuilder();
        foreach (var ch in s)
            if (char.IsDigit(ch)) digits.Append(ch);
        return double.TryParse(digits.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    /// <summary>Número decimal de IINACT: puede venir con coma decimal, con %, o como "---".</summary>
    public static double Num(JObject o, string key)
    {
        var s = o[key]?.ToString()?.Trim().TrimEnd('%') ?? "";
        if (s.Length == 0 || s == "---" || s.Contains('∞')) return 0;
        if (s.Contains(',') && !s.Contains('.')) s = s.Replace(',', '.');
        else s = s.Replace(",", "");
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) ? v : 0;
    }
}
