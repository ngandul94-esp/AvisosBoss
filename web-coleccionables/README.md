# Web de coleccionables de FFXIV

Lista de coleccionables con tu progreso guardado en una base de datos D1 de Cloudflare. El plugin **Coleccionables a la web** ([ColeccionSync](../ColeccionSync/README.md)) la rellena solo.

## Ponerla en marcha (una vez)
1. Cloudflare → **Workers & Pages** → **Create application** → **GitHub** → este repositorio.
2. Nombre del proyecto: `coleccionables-ffxiv`. Directorio raíz (*root directory*): `web-coleccionables`. Comando de despliegue: `npx wrangler deploy`. Comando de compilación: vacío.
3. **Save and Deploy**. La base de datos se crea sola.
4. Abre la web **enseguida** y pulsa **Crear clave**: la crea el primero que entra.

Cada cambio que se suba a `main` se despliega solo; el progreso no se toca.

¿Has perdido la clave? En la consola de la base de datos D1, ejecuta `DELETE FROM conf WHERE k='clave'` y vuelve a abrir la web.

La clave y el progreso están solo en tu base de datos, no en este repositorio.
