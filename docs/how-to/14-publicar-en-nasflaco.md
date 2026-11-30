# H-02-14 — Publicar SGV.Api y SGV.Web en el NASFLACO

Publicar la API y el shell web de SGV en el NASFLACO (`192.168.0.216`), servidas por HTTPS público detrás del Cloudflare Tunnel del propietario.

Los artefactos de despliegue (compose, Dockerfiles, scripts) viven en el repo **NASFLACO**, carpeta `SGV/`. Este how-to es el runbook desde la máquina de desarrollo.

---

## Prerrequisitos

- **NASFLACO** con Docker 29.10.1 y Compose v5 (verificado en el host).
- **MySQL 8.4** con la base `sgv` creada y migrada (22 migraciones aplicadas). El contenedor es de CasaOS: este despliegue sólo lo consume, no lo gestiona.
- **WSL** con `sshpass` y el helper `NASFLACO/scripts/nas.sh` configurado (password en `/root/.config/nasflaco/env`).
- **.NET SDK 10.0.404** en la máquina de desarrollo.

---

## Paso 0 — Qué hay que definir antes de publicar

| Dato | Dónde vive | Quién lo define |
|---|---|---|
| Hostname público de la Web | `/opt/sgv/.env` → `SGV_WEB_ORIGIN` | El propietario (al crear el public hostname) |
| Hostname público de la API | Sólo en el dashboard de Cloudflare | El propietario |
| Origen del túnel | `http://192.168.0.216:8081` (API) y `:8082` (Web) | El propietario |
| Clave de firma JWT | `/opt/sgv/.env` → `SGV_JWT_SIGNING_KEY` | La genera el deploy en el NAS. **Nunca se regenera**: cambiarla invalida todas las sesiones |
| Password de MySQL | `/opt/sgv/.env` → `SGV_DB_CONNECTION_STRING` | La del usuario `mysqlUser` del contenedor MySQL |

---

## Paso 1 — Publicar y subir el artefacto (Windows)

```powershell
.\NASFLACO\SGV\scripts\publish.ps1
```

Qué hace: `dotnet publish` de la API y del shell web (Release), borra `appsettings.Development.json` del artefacto (viaja la clave JWT local de desarrollo), empaqueta cada output en un `.tar.gz` y sube todo a `/opt/sgv` en el NAS.

**Verificación:** en el NAS, `ls /opt/sgv/api/publish/appsettings*` debe mostrar **sólo** `appsettings.json`. Si aparece `appsettings.Development.json`, el script está mal y hay que corregirlo antes de seguir.

---

## Paso 2 — Construir y levantar (NAS)

Desde WSL:

```bash
nas.sh run NASFLACO/SGV/scripts/deploy.sh
```

El script extrae los artefactos, construye las imágenes `sgv-api:latest` y `sgv-web:latest` (la imagen base va anclada por digest), levanta los contenedores y verifica los health checks.

**El primer despliegue se detiene a propósito** (código de salida 2): crea `/opt/sgv/.env` con una clave JWT nueva y pide completar la password de MySQL, el origen web y el remitente del correo. Después hay que correrlo otra vez.

---

## Paso 3 — Completar los secretos (NAS)

```bash
# Leer la password del usuario de SGV del contenedor MySQL (no está en el repo).
docker inspect mysql --format '{{range .Config.Env}}{{println .}}{{end}}' | grep -E '^MYSQL_(USER|PASSWORD)='

# Editar /opt/sgv/.env (modo 600) y completar:
#   SGV_DB_CONNECTION_STRING=Server=192.168.0.216;Port=3306;Database=sgv;User=mysqlUser;Password=<la de arriba>;
#   SGV_WEB_ORIGIN=https://app-sgv.elflacoseba.online
#   SGV_SMTP_FROM_ADDRESS=no-reply@elflacoseba.online
```

Luego volver a correr el deploy (Paso 2), que esta vez sí levanta.

---

## Paso 4 — Verificar

```bash
nas.sh run NASFLACO/SGV/scripts/preflight.sh
```

Comprobaciones que tienen que dar bien:

| Comprobación | Resultado esperado |
|---|---|
| `http://192.168.0.216:8081/health/live` | 200 |
| `http://192.168.0.216:8081/health/ready` | 200 (API ↔ MySQL) |
| `http://192.168.0.216:8082/health/live` | 200 |
| `http://192.168.0.216:8082/health/ready` | 200 (Web ↔ API: cadena completa) |
| `docker compose ps` | ambos `healthy` |
| `ls /DATA/AppData/SGV/{api,web}/DataProtection-Keys` | hay archivos `key-*.xml` |
| `docker logs sgv-web \| grep "key repository"` | `/home/app/.aspnet/DataProtection-Keys` (no `/root/.aspnet`) |
| `docker logs sgv-api \| grep "Reverse proxy"` | `HABILITADO` |

---

## Paso 5 — Publicar los hostnames (Cloudflare, manual)

El propietario crea en el dashboard de Cloudflare los *public hostnames* del túnel:

| Hostname | Servicio | Origen |
|---|---|---|
| `api-sgv.elflacoseba.online` | API | `http://192.168.0.216:8081` |
| `app-sgv.elflacoseba.online` | Shell web | `http://192.168.0.216:8082` |

Los túneles están gestionados en remoto (por token): la configuración del ingress **no** se modifica desde el NAS.

> **El hostname debe tener un solo label antes de la zona.** La zona
> `elflacoseba.online` es un *full setup* y su Universal SSL cubre sólo el
> apex y los subdominios de primer nivel. Un hostname de segundo nivel
> (`app.sgv.elflacoseba.online`) no recibe certificado y Cloudflare rechaza
> el handshake con *TLS alert 40* antes de llegar al túnel: la app queda
> inalcanzable aunque esté `healthy`. Diagnóstico completo en
> `NASFLACO/SGV/docs/superpowers/evidence/task-6-diagnostico-tls-app-sgv.md`.

El origen público del shell web se declara en **una sola variable** del `.env`
del NAS (`SGV_WEB_ORIGIN`), que gobierna a la vez el CORS de la API
(`AllowedOrigins__0`) y los links de recuperación de contraseña
(`Smtp:WebBaseUrl`). Al cambiar de hostname hay que actualizarla y recrear
los contenedores (`docker compose up -d`): un `restart` no alcanza, porque
las variables de entorno no se releen.

> **El valor tiene que ser el hostname que realmente existe en el ingress del
> túnel**, no el que se propone al escribir la documentación. Si no coinciden,
> la API acepta CORS de un host inexistente y rechaza el real, y los links de
> recuperación de contraseña salen con una URL muerta. El login sigue
> funcionando (el shell web consume la API server-side, sin CORS), así que el
> desajuste es silencioso. Verificá contra el ingress real:
>
> ```bash
> docker logs big-bear-cloudflared-web 2>&1 | grep "Updated to new configuration" | tail -1
> ```

---

## Migraciones de base de datos

La API **no** corre `Database.Migrate()` al arrancar: el esquema se migra por fuera, antes de desplegar. Para una migración nueva:

```bash
# 1. Obtener la connection string del .env del NAS (sin imprimirla):
ssh elflacoseba@192.168.0.216 "sudo grep SGV_DB_CONNECTION_STRING /opt/sgv/.env"

# 2. Aplicar la migración desde la máquina de desarrollo:
$env:ConnectionStrings__SgvDatabase = "<la connection string>"
$env:MySql__ServerVersion = "8.4.11"
dotnet ef database update --project src/SGV.Infraestructura/SGV.Infraestructura.csproj `
  --startup-project src/SGV.Infraestructura/SGV.Infraestructura.csproj
```

Verificar contra la base real (no contra un número hardcodeado):

```bash
docker exec mysql sh -c 'mysql -uroot -p"$MYSQL_ROOT_PASSWORD" -N -e "use sgv; select count(*) from __EFMigrationsHistory;"'
```

---

## Trampas (leer antes de tocar nada)

1. **La imagen base corre como root y no define `HOME`.** Sin `USER 1654:1654` y `HOME=/home/app` en el Dockerfile, las claves de DataProtection caen en `/root/.aspnet` y el volumen montado no se usa.
2. **Un directorio de DataProtection no escribible por el uid 1654 no hace fallar la app**: loguea `UnauthorizedAccessException` y sigue con un key ring efímero. Hay que verificar que aparecen archivos `key-*.xml`.
3. **La imagen base no trae `curl`**: sin instalarlo, el healthcheck queda permanentemente `unhealthy`.
4. **Sin reverse proxy configurado el login falla**: la Web emite `Location: http://…` y las cookies `Secure` (sesión y antiforgery) no viajan en ese salto. Además, el rate limiting por IP de la API colapsa a un bucket global. Ver `docs/decisiones-implementacion.md` § Reverse proxy.
5. **El `.env` no se regenera** en los despliegues: cambiar la clave JWT invalidaría todas las sesiones.
6. **Docker en el NAS usa DNAT**: el contenedor ve la IP real del cliente, por eso la lista de confianza del reverse proxy puede ser exacta.
7. **Un hostname de segundo nivel no tiene certificado**: si el public hostname del túnel tiene tres labels (`app.sgv.elflacoseba.online`), el Universal SSL de la zona no lo cubre y el error aparece como un fallo de TLS en el navegador, no como un 502 del túnel. Lo decisivo: el túnel no registra ninguna petición de ese hostname (el TLS muere en el edge).

---

## Documentos relacionados

- Diseño: `NASFLACO/SGV/docs/superpowers/specs/2026-11-29-sgv-en-nasflaco-design.md`
- Plan: `NASFLACO/SGV/docs/superpowers/plans/2026-11-29-sgv-en-nasflaco.md`
- Decisiones: [`docs/decisiones-implementacion.md`](../decisiones-implementacion.md)
