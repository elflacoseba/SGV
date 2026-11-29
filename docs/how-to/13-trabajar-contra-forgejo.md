# H-02-13 — Trabajar contra Forgejo (remotes, réplica a GitHub y restauración)

El repositorio SGV vive en **Forgejo** (`https://forgejo.elflacoseba.online/elflacoseba/SGV`) como lugar de trabajo principal: ahí se abren issues, PRs, releases y se corre el CI. **GitHub** (`https://github.com/elflacoseba/SGV`) queda como **réplica de respaldo**, mantenida por un *push mirror* configurado en Forgejo.

Este how-to explica cómo trabajar con ese esquema, cómo verificar que la réplica está sana y cómo restaurar el repositorio si Forgejo se pierde.

---

## Prerrequisitos

- Acceso a la instancia Forgejo (`elflacoseba` es admin) y a los repos del owner.
- Un **PAT de GitHub** con scope `repo` (el mirror necesita credenciales para poder pushear).
- Las credenciales de `forgejo.elflacoseba.online` ya cargadas en el Credential Manager de Windows (git las resuelve solo en HTTPS).

---

## Paso 1 — Verificar los remotes del working copy

```bash
git remote -v
```

Salida esperada:

```
github   https://github.com/elflacoseba/SGV (fetch)
github   https://github.com/elflacoseba/SGV (push)
origin   https://forgejo.elflacoseba.online/elflacoseba/SGV.git (fetch)
origin   https://forgejo.elflacoseba.online/elflacoseba/SGV.git (push)
```

- `origin` → **Forgejo** (origen canónico).
- `github` → respaldo. No se trabaja contra él.

Si `origin` apunta a GitHub, corregilo:

```bash
git remote rename origin github
git remote add origin https://forgejo.elflacoseba.online/elflacoseba/SGV.git
git fetch origin --prune
git branch --set-upstream-to=origin/develop develop
```

---

## Paso 2 — Push normal (solo a Forgejo)

```bash
git push origin develop          # o el nombre de tu rama de trabajo
git push origin mi-rama
```

**No hace falta pushear a GitHub.** El push mirror de Forgejo propaga el commit al repo de GitHub en segundos (`sync_on_commit: true`), y además hay una sincronización periódica cada 1 h que repara cualquier divergencia.

**Verificación (en Forgejo):** el commit aparece en <https://forgejo.elflacoseba.online/elflacoseba/SGV/commits/branch/develop> y en la pestaña *Mirroring* del repo figura el mirror sin `last_error`.

---

## Paso 3 — Verificar la salud de la réplica

```bash
# Comparar los refs de ambos remotes
git ls-remote origin  > /tmp/origin.refs
git ls-remote github  > /tmp/github.refs
diff /tmp/origin.refs /tmp/github.refs
```

Sin salida = réplicas idénticas.

Del lado del servidor, el estado del push mirror:

```bash
curl -s -H "Authorization: token $FORGEJO_TOKEN" \
  https://forgejo.elflacoseba.online/api/v1/repos/elflacoseba/SGV/push_mirrors
```

Campos a mirar: `last_error` (vacío = OK), `last_update` (debe ser reciente) e `interval`.

> Si `last_error` no está vacío, el mirror no pudo autenticar contra GitHub: revisá que el PAT siga vigente y tenga scope `repo`.

---

## Paso 4 — Push manual de emergencia a GitHub

Solo para forzar la réplica sin esperar al mirror (por ejemplo, después de una ventana de pérdida de conectividad):

```bash
git push github develop
```

También podés forzar la sincronización desde la UI de Forgejo: **Repositorio → Mirroring → (mirror de push) → Sync now**.

---

## Paso 5 — Restaurar el repositorio desde el respaldo de GitHub

Escenario: Forgejo se perdió o quedó corrupto y hay que reconstruir el repo desde la réplica de GitHub.

```bash
# 1. Clonar el respaldo
git clone https://github.com/elflacoseba/SGV.git ../SGV-restaurado
cd ../SGV-restaurado

# 2. Reconstruir el repo en Forgejo (API)
curl -X POST -H "Authorization: token $FORGEJO_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{
        "name": "SGV",
        "private": false,
        "auto_init": false,
        "default_branch": "develop",
        "has_issues": true,
        "has_wiki": true,
        "has_projects": true,
        "has_actions": true,
        "has_pull_requests": true
      }' \
  https://forgejo.elflacoseba.online/api/v1/user/repos

# 3. Subir todos los refs al repo restaurado
git push https://forgejo.elflacoseba.online/elflacoseba/SGV.git --all
git push https://forgejo.elflacoseba.online/elflacoseba/SGV.git --tags

# 4. Volver a apuntar origin y github como en el Paso 1
```

**Lo que NO se recupera desde GitHub:** issues, PRs, milestones, releases, wiki, comentarios y adjuntos. Esos datos viven únicamente en Forgejo. Si Forgejo se pierde, hay que migrarlos desde GitHub (o desde un backup de la base de datos de Forgejo).

---

## Paso 6 — Habilitar el CI en Forgejo

El workflow `.forgejo/workflows/ci.yml` es el pipeline principal, pero **la instancia todavía no tiene un runner registrado**, así que no se ejecuta. Para habilitarlo:

1. Registrar el secret de repositorio `JWT_SIGNING_KEY` en Forgejo
   (**Repositorio → Settings → Actions → Secrets**, o por API
   `POST /api/v1/repos/elflacoseba/SGV/actions/secrets/JWT_SIGNING_KEY`).
2. Levantar un `act_runner` en el NAS y registrarlo contra la instancia:

   ```bash
   act_runner register \
     --instance https://forgejo.elflacoseba.online \
     --token <token-del-repo-de-runner> \
     --name sgv-runner \
     --labels "ubuntu-latest:docker://node:20-bookworm"
   ```

   > ⚠️ A verificar: la sintaxis exacta de `act_runner register` y el juego de labels disponibles dependen de la versión de `act_runner` desplegada en el NAS (el repo `NASFLACO` documenta la infraestructura). Confirmá contra la instancia antes de ejecutar.

3. Verificar que el workflow corra en <https://forgejo.elflacoseba.online/elflacoseba/SGV/actions>.

Mientras no haya runner, el pipeline se sigue ejecutando en `.github/workflows/ci.yml` sobre la réplica de GitHub (mismo contenido, mismo secret).

---

## Referencias

- [`H-02-07` — Levantar MySQL local con Docker para tests](./07-levantar-mysql-docker-para-tests.md)
- [`R-03-05` — Configuración: opciones y secretos](../reference/05-configuracion-opciones-secretos.md)
- [`docs/decisiones-implementacion.md`](../decisiones-implementacion.md) — sección *Alojamiento del repositorio: Forgejo principal con réplica a GitHub*
- `AGENTS.md` — sección *Entorno de trabajo: Forgejo principal, GitHub backup*
