# Web de coleccionables de FFXIV

Lista de coleccionables con tu progreso guardado en una base de datos D1 de Cloudflare. El plugin **Coleccionables a la web** ([ColeccionSync](../ColeccionSync/README.md)) la rellena solo.

## Ponerla en marcha (una vez)
1. Cloudflare → **Workers & Pages** → **Create application** → **GitHub** → este repositorio.
2. Nombre del proyecto: `coleccionables-ffxiv`. Directorio raíz (*root directory*): `web-coleccionables`. Comando de despliegue: `npx wrangler deploy`. Comando de compilación: vacío.
3. **Save and Deploy**. La base de datos se crea sola.
4. Abre la web **enseguida** y pulsa **Crear clave**: la crea el primero que entra.

Cada cambio que se suba a `main` se despliega solo (en **Settings → Builds** se ve cada despliegue); el progreso no se toca.

¿Has perdido la clave? En la consola de la base de datos D1, ejecuta `DELETE FROM conf WHERE k='clave'` y vuelve a abrir la web.

La clave y el progreso están solo en tu base de datos, no en este repositorio.

## Actualizar la lista con cada parche
El flujo **Actualizar coleccionables** (`.github/workflows/coleccionables.yml`) mira los miércoles y sábados si hay datos nuevos del juego, regenera la lista y la guarda; Cloudflare la despliega solo. También se puede lanzar a mano desde la pestaña Actions.

- `datos/actualizar.sh` descarga las fuentes y ejecuta los pasos; `datos/fusionar.py` une el resultado con la lista publicada sin borrar nada, y se detiene si algo no cuadra.
- Las **series de reliquias** son fijas (`datos/series.json`): las nuevas se añaden a mano.
