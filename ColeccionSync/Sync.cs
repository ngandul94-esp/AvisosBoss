using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;
using Lumina.Excel;

namespace ColeccionSync;

/// <summary>Repasa la colección poco a poco (sin tirones) y envía lo que falte en la web.</summary>
public sealed class Sync : IDisposable
{
    private const int ChecksPerFrame = 200;
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    private readonly Web web = new();
    private readonly CancellationTokenSource stop = new();
    private Dictionary<string, Dictionary<uint, string>>? names;
    private List<(string Type, uint Id)>? pending;
    private Dictionary<string, List<uint>> found = new();
    private int position;
    private DateTime next = DateTime.MinValue;
    private Task? task;
    private int failures;

    public string Status { get; private set; } = "Sin conectar.";
    public bool Error { get; private set; }
    public DateTime? LastOk { get; private set; }
    public bool Busy => task is { IsCompleted: false };

    public Sync() => Plugin.UnlockState.Unlock += OnUnlock;

    public void Dispose()
    {
        Plugin.UnlockState.Unlock -= OnUnlock;
        stop.Cancel();
        web.Dispose();
        stop.Dispose();
    }

    // Al desbloquear algo, se repasa enseguida (con un pequeño margen para que el juego lo apunte)
    private void OnUnlock(RowRef row) => Soon(1.5);

    public void Soon(double seconds = 0)
    {
        var t = DateTime.UtcNow.AddSeconds(seconds);
        if (pending != null) again = true;
        if (t < next) next = t;
    }

    private bool again;

    public void OnLogin()
    {
        pending = null;
        next = DateTime.UtcNow.AddSeconds(8);
    }

    public void Connect(string link)
    {
        if (!Web.TryParseLink(link, out var url, out var key))
        {
            Set("Ese enlace no vale. En la web, pulsa «Conexión» y luego «Copiar enlace».", true);
            return;
        }

        if (Busy) { Set("Espera un momento: hay un envío en marcha.", true); return; }
        Set("Comprobando el enlace...", false);
        Run(async ct =>
        {
            await web.CheckAsync(url, key, ct).ConfigureAwait(false);
            var list = await web.NamesAsync(url, ct).ConfigureAwait(false);
            await Plugin.Framework.RunOnFrameworkThread(() =>
            {
                var c = Plugin.Config;
                if (c.Url != url || c.Key != key) c.Sent.Clear();
                (c.Url, c.Key, c.CharacterId, c.CharacterName) = (url, key, 0, string.Empty);
                c.Save();
                names = list;
                pending = null;
                next = DateTime.UtcNow;
                Set("Conectado.", false);
            }).ConfigureAwait(false);
        });
    }

    public void Disconnect()
    {
        var c = Plugin.Config;
        (c.Url, c.Key, c.CharacterId, c.CharacterName) = (string.Empty, string.Empty, 0, string.Empty);
        c.Sent.Clear();
        c.Save();
        pending = null;
        names = null;
        LastOk = null;
        Set("Sin conectar.", false);
    }

    /// <summary>Olvida lo enviado y vuelve a mandar toda la colección.</summary>
    public void SendAll()
    {
        Plugin.Config.Sent.Clear();
        pending = null;
        next = DateTime.UtcNow;
    }

    public void Tick(IFramework framework)
    {
        var c = Plugin.Config;
        if (!c.Enabled || !c.Connected || Busy) return;
        if (!Plugin.ClientState.IsLoggedIn || !Plugin.PlayerState.IsLoaded || Plugin.PlayerState.ContentId == 0) { pending = null; return; }

        if (c.CharacterId == 0)
        {
            c.CharacterId = Plugin.PlayerState.ContentId;
            c.CharacterName = Plugin.PlayerState.CharacterName;
            c.Save();
        }

        if (c.CharacterId != Plugin.PlayerState.ContentId)
        {
            Set($"En pausa: la web está conectada a {c.CharacterName}.", false);
            return;
        }

        if (pending == null)
        {
            if (DateTime.UtcNow < next) return;
            if (names == null)
            {
                Run(async ct =>
                {
                    var list = await web.NamesAsync(c.Url, ct).ConfigureAwait(false);
                    await Plugin.Framework.RunOnFrameworkThread(() => names = list).ConfigureAwait(false);
                });
                return;
            }

            pending = [.. names.SelectMany(t => t.Value.Keys.Where(i => !WasSent(t.Key, i)).Select(i => (t.Key, i)))];
            found = new();
            position = 0;
            again = false;
        }

        var end = Math.Min(position + ChecksPerFrame, pending.Count);
        for (; position < end; position++)
        {
            var (type, id) = pending[position];
            if (!Collection.Has(type, id)) continue;
            if (!found.TryGetValue(type, out var l)) found[type] = l = [];
            l.Add(id);
        }

        if (position < pending.Count) return;
        pending = null;
        next = DateTime.UtcNow + (again ? TimeSpan.FromSeconds(1.5) : Every);
        var total = found.Sum(x => x.Value.Count);
        if (total == 0)
        {
            Set("Al día.", false);
            LastOk = DateTime.Now;
            return;
        }

        var send = found;
        var first = c.Sent.Count == 0;
        Set($"Enviando {total}...", false);
        Run(async ct =>
        {
            await web.AddAsync(c.Url, c.Key, send, ct).ConfigureAwait(false);
            await Plugin.Framework.RunOnFrameworkThread(() => Done(send, total, first)).ConfigureAwait(false);
        });
    }

    private void Done(Dictionary<string, List<uint>> send, int total, bool first)
    {
        var c = Plugin.Config;
        foreach (var (type, ids) in send)
        {
            if (!c.Sent.TryGetValue(type, out var s)) c.Sent[type] = s = [];
            s.UnionWith(ids);
        }

        c.Save();
        LastOk = DateTime.Now;
        Set("Al día.", false);
        if (!c.ChatNotice) return;
        if (first || total > 5) Plugin.ChatGui.Print($"[Coleccionables] {total} enviados a tu web.");
        else
        {
            var list = send.SelectMany(t => t.Value.Select(i => names != null && names.TryGetValue(t.Key, out var n) && n.TryGetValue(i, out var s) ? s : i.ToString()));
            Plugin.ChatGui.Print($"[Coleccionables] Apuntado en tu web: {string.Join(", ", list)}.");
        }
    }

    private static bool WasSent(string type, uint id) => Plugin.Config.Sent.TryGetValue(type, out var s) && s.Contains(id);

    private void Set(string text, bool error) => (Status, Error) = (text, error);

    private void Run(Func<CancellationToken, Task> work)
    {
        var ct = stop.Token;
        task = Task.Run(async () =>
        {
            try
            {
                await work(ct).ConfigureAwait(false);
                failures = 0;
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                // Reintenta solo, cada vez con más espera (hasta 10 minutos)
                failures++;
                next = DateTime.UtcNow.AddSeconds(Math.Min(600, 20 * Math.Pow(2, failures - 1)));
                Set(e is WebException ? e.Message : "Algo ha fallado. Mira /xllog para más detalles.", true);
                if (e is not WebException) Plugin.Log.Error(e, "Error al sincronizar");
            }
        }, ct);
    }
}
