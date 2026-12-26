// Coleccionables de FFXIV: guarda el progreso en D1 (variable DB) y sirve la web.
const TIPOS = new Set(['mount','minion','orch','emote','hair','barding','fashion','face','card','frame','blu','ach','tit','rel']);
const json = (d, s = 200) => new Response(JSON.stringify(d), { status: s, headers: { 'content-type': 'application/json', 'cache-control': 'no-store' } });
const hash = async t => [...new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(t)))].map(b => b.toString(16).padStart(2, '0')).join('');
const limpia = c => (c || '').toUpperCase().replace(/[^A-Z0-9]/g, '');
let lista = false;
async function preparar(db) {
  if (lista) return;
  await db.batch([
    db.prepare('CREATE TABLE IF NOT EXISTS conf(k TEXT PRIMARY KEY, v TEXT) WITHOUT ROWID'),
    db.prepare("CREATE TABLE IF NOT EXISTS marca(t TEXT, i INTEGER, v INTEGER, o TEXT, rev INTEGER, f INTEGER, PRIMARY KEY(t,i)) WITHOUT ROWID"),
    db.prepare('CREATE INDEX IF NOT EXISTS marca_rev ON marca(rev)'),
    db.prepare("INSERT OR IGNORE INTO conf VALUES('rev','0')"),
  ]);
  // Bases creadas antes de guardar la fecha
  try { await db.prepare('SELECT f FROM marca LIMIT 1').first(); }
  catch { try { await db.prepare('ALTER TABLE marca ADD COLUMN f INTEGER').run(); } catch (e) { if (!/duplicate/i.test(String(e))) throw e; } }
  lista = true;
}
function filas(m, soloAnadir) {
  const r = [];
  if (!m || typeof m !== 'object') return null;
  for (const [t, l] of Object.entries(m)) {
    if (!TIPOS.has(t)) continue;
    for (const [i, v] of soloAnadir ? (Array.isArray(l) ? l.map(i => [i, 2]) : []) : Object.entries(l || {})) {
      const n = Number(i);
      if (!Number.isInteger(n) || n < 0 || ![0, 1, 2].includes(v)) return null;
      r.push([t, n, v]);
    }
  }
  return r.length > 20000 ? null : r;
}
async function api(req, env, ruta) {
  const db = env.DB;
  if (!db) return json({ e: 'sin_db' }, 503);
  await preparar(db);
  const guardada = await db.prepare("SELECT v FROM conf WHERE k='clave'").first('v');
  if (ruta === 'crear' && req.method === 'POST') {
    // Solo la primera vez: después hay que tener la clave.
    if (guardada) return json({ e: 'ya_hay_clave' }, 409);
    const abc = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789', b = crypto.getRandomValues(new Uint8Array(64));
    const c = [...b].filter(x => x < 248).slice(0, 20).map(x => abc[x % 31]).join('');
    const r = await db.prepare("INSERT OR IGNORE INTO conf VALUES('clave',?)").bind(await hash(c)).run();
    return r.meta.changes ? json({ clave: c }) : json({ e: 'ya_hay_clave' }, 409);
  }
  if (!guardada) return json({ e: 'sin_clave' }, 401);
  if (await hash(limpia((req.headers.get('authorization') || '').replace(/^Bearer /i, ''))) !== guardada) return json({ e: 'clave_mala' }, 401);
  if (ruta === 'marcas' && req.method === 'GET') {
    const desde = Number(new URL(req.url).searchParams.get('desde')) || 0;
    const [a, b] = await db.batch([
      db.prepare("SELECT v FROM conf WHERE k='rev'"),
      db.prepare('SELECT t,i,v,o,f,rev FROM marca WHERE rev>?').bind(desde),
    ]);
    return json({ rev: Number(a.results[0].v), m: b.results.map(x => [x.t, x.i, x.v, x.o, x.f, x.rev]) });
  }
  if ((ruta === 'marcas' || ruta === 'plugin') && req.method === 'POST') {
    const p = ruta === 'plugin';
    let f = null;
    try { f = filas((await req.json()).m, p); } catch {}
    if (!f) return json({ e: 'datos_malos' }, 400);
    if (!f.length) return json({ ok: 1, nuevas: 0 });
    // Los envíos grandes (primera vez, copias) no dicen cuándo se consiguió cada cosa
    const ahora = f.length > 30 ? null : Math.floor(Date.now() / 1000);
    const s = [db.prepare("UPDATE conf SET v=v+1 WHERE k='rev'")];
    for (let k = 0; k < f.length; k += 2000) s.push(db.prepare(
      `INSERT INTO marca(t,i,v,o,rev,f) SELECT json_extract(value,'$[0]'),json_extract(value,'$[1]'),json_extract(value,'$[2]'),?2,(SELECT CAST(v AS INTEGER) FROM conf WHERE k='rev'),?3 FROM json_each(?1) WHERE true
       ON CONFLICT(t,i) DO UPDATE SET v=excluded.v,o=excluded.o,rev=excluded.rev,f=excluded.f WHERE marca.v<>excluded.v`).bind(JSON.stringify(f.slice(k, k + 2000)), p ? 'p' : 'w', ahora));
    await db.batch(s);
    return json({ ok: 1, nuevas: f.length });
  }
  return json({ e: 'no_existe' }, 404);
}
export default {
  async fetch(req, env) {
    const u = new URL(req.url);
    if (!u.pathname.startsWith('/api/')) return env.ASSETS.fetch(req);
    try { return await api(req, env, u.pathname.slice(5)); }
    catch (e) { console.error(e); return json({ e: 'error' }, 500); }
  },
};
