# Análisis de seguridad y riesgos — Cantera

**Fecha:** 2026-12-14  
**Código revisado:** rama `master`, commit `01edcca` (árbol limpio)  
**Alcance:** aplicación completa (API, worker, SPA, portal del candidato, esquema/RLS, instaladores, scripts de operación y configuración de Compose/CI).  
**Naturaleza:** revisión de diseño, código, configuración y evidencia de pruebas. No es un pentest externo ni una certificación legal; no se atacaron sistemas reales ni se revisó la infraestructura física del cliente.

---

## 1. Resumen ejecutivo

Cantera tiene una base de seguridad **por encima del promedio para una aplicación de este tamaño**: aislamiento por RLS-forzado en todas las tablas, rol de runtime sin privilegios (`cantera_app`), autorización por rol recargada en cada petición, Argon2id, rotación de refresh tokens con detección de reuso, validación real de archivos, cifrado AES-GCM de secretos e identificadores sensibles, cabeceras/CSP, rate limits en autenticación y portal, pruebas de aislamiento y cobertura de seguridad en CI. La auditoría de dependencias al día de hoy reporta **0 vulnerabilidades conocidas** en NuGet y npm.

Los riesgos más importantes no son de autenticación básica, sino de **protección de datos en reposo y de secretos de operación**:

| Semáforo | Área | Estado |
| :--- | :--- | :--- |
| 🟡 | Autenticación / sesión | Sólida; falta revocación inmediata de access tokens y cambio de contraseña forzado |
| 🟡 | Aislamiento multi-tenant | RLS forzado + rol sin privilegios + pruebas; el riesgo residual está en la credencial de owner en el host |
| 🔴 | Datos en reposo | Archivos (CV, contratos, fotos) y salud/PII se guardan en claro; `SECURITY.md` afirma que los archivos se cifran y no ocurre |
| 🟡 | Secretos de despliegue | Claves de desarrollo/Compose conocidas no se rechazan en Producción; credencial de owner legible por el servicio |
| 🟡 | Portal del candidato | Separación de tokens correcta; hash de CURP sin pepper y tokens sin revocación al reemitir/enlazar |
| 🟡 | MFA | TOTP correcto, pero sin protección contra reuso de código/challenge |
| 🟡 | Disponibilidad | 100 VUs saturan 4 vCPU; sin rate limit en endpoints autenticados; pool de conexiones al límite bajo estrés |
| 🟢 | Integridad de decisiones | Auditoría append-only y contratos con hash; digest diario firmado y encadenado fuera de BD (G4 cerrado) |
| 🟢 | Cadena de suministro | Sin vulnerabilidades conocidas; lockfiles; falta vigilancia automatizada periódica en CI |

**Veredicto rápido:** apto para una instalación on-premise en LAN controlada con los hallazgos P0/P1 corregidos; **no recomendaría exponerlo a Internet en modo hospedado** sin cerrar primero los altos, añadir WAF/proxy y revisar el cumplimiento legal de datos de salud.

---

## 2. Metodología y evidencia

1. Revisión de `docs/SECURITY.md`, `docs/RIESGOS.md`, `docs/OPERATIONS.md`, ADRs 0002/0005/0008 y requisitos IAM/TEN/NFR.
2. Lectura de código de los controles críticos:
   - `Program.cs`, `SecurityHeaders.cs`, `RefreshCookie.cs`, `RoleGuardFilter.cs`, `PortalSecurity.cs`.
   - `JwtSessionTokens.cs`, `LoginHandler.cs`, `RefreshSessionHandler.cs`, `MfaHandlers.cs`, `Totp.cs`, `OidcHandlers.cs`, `OidcProvider.cs`.
   - `EfIdentityDirectory.cs`, `EfCandidatePortalIdentityDirectory.cs`, `SensitiveData.cs`, `AesSecretProtector.cs`.
   - `LocalFileStorage.cs`, `IStorage.cs` (`FileRules`, `PhotoRules`), endpoints de carga/descarga y exportaciones.
   - `scripts/install.ps1`, `scripts/install.sh`, `scripts/rollback.ps1`, `scripts/backup.ps1`, `docker-compose.yml`, `appsettings.Development.json`.
3. Evidencia de pruebas y mediciones ya ejecutadas en esta sesión:
   - Integración: **447/447**; unitarias: **84/84**; contrato: **2/2**; e2e Chromium: **55/55**.
   - Cobertura (ratchet): Application **81.5 %**, Domain **80.4 %** (suelos en `scripts/coverage/thresholds.json`: 81.0 / 80.0).
   - Performance NFR en WSL 4 vCPU / 8 GB: todos los NFR-1.x dentro de objetivo; capacidad 100 VUs: p95 553–593 ms, 0 fallos, 262 req/s (barra adoptada: p95 ≤ 600 ms, 0 fallos, ≥ 250 req/s).
4. Auditoría de dependencias:
   - `dotnet list ... --vulnerable --include-transitive`: sin paquetes vulnerables en los 8 proyectos.
   - `npm audit --omit=dev` en `web/` y `landing/`: 0 vulnerabilidades.
5. Revisión de secretos versionados y configuración de ejemplo.
6. No se realizaron pruebas de penetración ni explotación activa.

---

## 3. Controles verificados como fortalezas

- **Tenant isolation real:** `tenant_id` en todas las tablas, RLS habilitado y forzado, políticas por tabla, prueba `RlsCoverageTests` que falla si una tabla nueva no tiene política. Resolución de tenant por host + slug, y validación token/host en `RoleGuardFilter` y `PortalGuardFilter`.
- **Rol de runtime:** API y worker conectan como `cantera_app` (`NOSUPERUSER`, `NOBYPASSRLS`) en dev, e2e, Compose e instaladores; las migraciones usan `ConnectionStrings:Owner`. El bug que permitía lecturas cruzadas en desarrollo por superusuario quedó corregido y con pruebas de regresión (`HealthQuestionnaireIsolationTests`).
- **Autenticación:** Argon2id (64 MiB, 3 iteraciones, p=4), sal aleatoria, comparación en tiempo constante y ecualizador de tiempo para emails inexistentes; bloqueo de 5 intentos / 15 min; errores uniformes.
- **Sesiones:** access token JWT 8 h en memoria del SPA; refresh token opaco de 32 bytes, hash SHA-256 en BD, cookie HttpOnly + SameSite=Strict + Path acotado + Secure sobre HTTPS; rotación de un solo uso y revocación de toda la familia ante reuso; comprobación de Origin para la cookie.
- **Autorización:** cada endpoint declara guard; el test de inventario falla si una ruta no tiene regla; los roles se leen de BD en cada petición (un rol retirado surte efecto inmediato); `Active` se comprueba en cada petición; tickets de MFA con `scope` separado del token de sesión; tokens de portal con audiencia propia que no sirven como token interno y viceversa.
- **Cabeceras y navegador:** CSP, HSTS (fuera de desarrollo y sobre HTTPS), `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, Permissions-Policy; sin `innerHTML`/`dangerouslySetInnerHTML` en la SPA; sin CORS abierto; compresión con nota de BREACH razonada.
- **Cifrado de secretos e identificadores:** `AesSecretProtector` con AES-256-GCM, nonce aleatorio, tag y rotación dual (`Secrets:Key` + `Secrets:PreviousKeys`); CURP y NSS cifrados en `candidate_profile`; secretos SMTP/IMAP/OIDC y secreto TOTP cifrados; máscaras en respuestas y pruebas de no filtrar CURP a logs.
- **Archivos:** límite 15 MB (5 MB foto), extensión permitida + validación de bytes mágicos, rechazo de ejecutables, archivos cifrados de contraseña, detección de MIME por cabecera en fotos, cuota por tenant, deduplicación por hash, almacenamiento fuera del web root, resolución de rutas con guarda contra path traversal, `Content-Disposition` de descarga, escáner ClamAV opcional fail-closed (G1).
- **Auditoría y salud:** `audit_log` con triggers que rechazan UPDATE/DELETE/TRUNCATE; logs de salud con triggers append-only; exportación y acceso a salud restringidos a Gerente de RH/Administrador con bitácora de accesos; el worker escribe un digest diario firmado y encadenado fuera de la BD (G4).
- **Portal:** acceso por GUID + CURP, comparación en tiempo constante, formato CURP validado, bloqueo tras 5 intentos, error uniforme, sin CURP en respuestas ni en enlaces de correo, token de portal de 12 h sin acceso a la API interna.
- **Operación:** TLS 1.2/1.3 forzado en Kestrel (sin fallback HTTP en Producción), `SCHEMA_AHEAD`, backups con `pg_dump` sin exponer la contraseña en argumentos, rollback probado contra 1.1.0, health probes, logs JSON con correlation ID y sin stack traces en respuestas.
- **Pruebas de seguridad existentes:** `TenantIsolationTests`, `TenantDeploymentIsolationTests`, `PortalSecurityTests`, `PortalSessionTests`, `RequestSecurityTests`, `HealthSecurityTests`, `SecurityHeadersTests`, `SensitiveDataTests`, `MfaTests`, `OidcLoginTests`, `CandidatePortalIdentityTests`, `RlsCoverageTests`, más e2e de login, MFA, OIDC real, portal, axe.

---

## 4. Hallazgos

**Escala de severidad**

- **Crítico:** compromiso sin autenticación o impacto masivo inmediato.
- **Alto:** impacto alto en confidencialidad/integridad/disponibilidad, o bypass de un control primario; requiere una condición plausible.
- **Medio:** requiere combinación de condiciones o debilita defensa en profundidad.
- **Bajo:** endurecimiento, consistencia documental o higiene.

No se identificaron hallazgos críticos.

### Resumen

| ID | Sev. | Área | Hallazgo | Acción |
| :--- | :--- | :--- | :--- | :--- |
| S-01 | 🔴 Alto | Datos en reposo | Archivos sensibles sin cifrado; contradice `SECURITY.md` | P0 — corregido |
| S-02 | 🔴 Alto | Datos en reposo | Salud y PII no identificatoria en claro en BD/backups | P0 — corregido (G7 cerrado en ola 5) |
| S-03 | 🔴 Alto | Secretos / RLS | Credencial de owner en `appsettings.Production.json` legible por el servicio | P0 — corregido |
| S-04 | 🔴 Alto | Secretos / Auth | Claves y credenciales de desarrollo/Compose aceptadas en Producción | P0 — corregido |
| S-05 | 🟠 Medio | Portal | Hash de CURP = SHA-256 sin pepper | P1 — corregido |
| S-06 | 🟠 Medio | Sesión | Access token/portal token sin revocación inmediata; logout/reset revocan refresh pero no el access vigente | P1 — corregido |
| S-07 | 🟠 Medio | MFA | TOTP y challenge reutilizables dentro de su ventana | P1 — corregido |
| S-08 | 🟠 Medio | Cuentas | `MustChangePassword` no se aplica; no hay cambio de contraseña propio; reset revoca refresh pero no access vigente | P1 — corregido |
| S-09 | 🟠 Medio | OIDC | Descubrimiento/JWKS fetch desde issuer configurable sin restricción de red (SSRF del tenant admin) | P1 — corregido |
| S-10 | 🟠 Medio | Salud | Trigger append-only de salud se bypassa con el GUC `app.allow_health_delete` | P1 — corregido |
| S-11 | 🟠 Medio | Disponibilidad | Saturación de CPU a 100 VUs; sin límites en endpoints autenticados; pool de conexiones al límite | P1 — corregido (límites+pool; búsqueda/WAF hosted en PERF/G8) |
| S-12 | 🟠 Medio | Archivos | MIME de documentos confiado al cliente al guardar/descargar | P1 — corregido |
| S-13 | 🟢 Bajo | Web | CSP permite `style-src 'unsafe-inline'` | P2 — corregido |
| S-14 | 🟢 Bajo | Web | Ticket OIDC y enlace de portal viajan en query string | P2 — corregido |
| S-15 | 🟢 Bajo | Operación | Advertencia de DataProtection sin cifrado (no se encontró uso directo) | P2 — corregido |
| S-16 | 🟢 Bajo | Cadena de suministro | Falta vigilancia automatizada periódica de vulnerabilidades en CI | P2 — corregido |
| S-17 | 🟢 Bajo | Documentación | NFR-4.2 (Argon2 19 MiB/2) no coincide con implementación (64 MiB/3) | P2 — corregido |

### Estado de remediación (2026-12-15)

Los P0 y los hallazgos de sesión/contraseña (S-06, S-08) se corrigieron en la primera ola; S-17 se alineó al fijar los parámetros reales. La segunda ola cerró S-05, S-07, S-10 y S-12; la tercera cerró S-09 y S-11; la cuarta cerró los P2 abiertos (S-13, S-15 y S-16); la quinta cerró el residual G7 (teléfono y domicilio/contacto de emergencia cifrados); la sexta cerró G1 (escáner ClamAV opcional fail-closed) y G4 (digest diario firmado y encadenado fuera de la BD) y documentó la guía de proxy/WAF para hosted (G8, que sigue siendo requisito operativo del modo hospedado). S-14 se cerró en la séptima ola (ticket OIDC y acceso del portal en el fragmento, borrados de la barra, con compatibilidad para enlaces legacy); la octava cerró G3 (doble control para desactivar usuarios y borrar candidatos) y la revisión posterior corrigió la carrera de decisión con un reclamo condicional atómico, la detección de digests alterados/huecos antes de encadenar, la respuesta exacta de ClamAV y el secreto de runtime fuera de stdout; G3-R queda documentado como residual de identidad. G5 se evaluó y se mantiene como requisito de volumen/destino cifrado. Cada fila tiene prueba o control automatizado.

| ID | Cambio aplicado | Evidencia |
| :--- | :--- | :--- |
| S-03 | `ConnectionStrings:Owner` fuera de `appsettings.Production.json`; el worker tiene `--migrate`; instaladores y Compose ejecutan un job one-shot con owner antes de arrancar; API/worker solo con `cantera_app`; en Linux el backup lee el owner de `/etc/cantera/backup.env` (600) en vez de la unidad legible | `scripts/install.ps1`, `scripts/install.sh`, `docker-compose.yml`, `src/Cantera.Api/Program.cs`, `src/Cantera.Worker/Program.cs` |
| S-04 | `StartupGuards` rechaza claves de firma conocidas/placeholder y `Password=cantera` fuera de Development; Compose exige `CANTERA_DB_PASSWORD`, `CANTERA_APP_PASSWORD`, `CANTERA_SIGNING_KEY`; `.env.example` y `scripts/docker-up.ps1`; instaladores rechazan la contraseña por defecto | `StartupGuardsTests` (7), Compose `config`, validación de scripts |
| S-01 | `IFileCipher` + `AesFileCipher` (AES-256-GCM por tenant derivada del key ring, AAD con `storage_key`, prefijo `CTF1`, lectura de archivos previos en claro); `LocalFileStorage` cifra al escribir y descifra al leer | `FileEncryptionTests` (4) + `StorageTests` (4) |
| S-02 | `ProtectedText` cifra en reposo texto, número (`num:v1:`) y notas/logs de salud; lectura descifra y tolera filas previas en claro; exportación y dashboard leen el valor descifrado | `Health` (26) + `HealthAtRestTests` + `HealthProcedureTests` (verificación de filas cifradas) |
| S-06 | El guard valida que la familia del refresh token siga activa (`sid`); logout, reset y cambio de contraseña matan el access token en la siguiente petición; el token de portal incluye `access_id` y el guard valida identidad vigente | `PasswordLifecycleTests`, `UserAdministrationTests`, `PortalAccessTests` |
| S-08 | `POST /auth/change-password`, `mustChangePassword` en `/auth/me`, `PASSWORD_CHANGE_REQUIRED` (403) en rutas de negocio, `AllowPasswordChange` en perfil/logout/cambio/MFA, UI forzada de cambio de contraseña, máximo 128 caracteres y validación en login/alta/invitación/cambio | `UserAdministrationTests`, `PasswordLifecycleTests`, `EndpointInventoryTests`, `ContractInventoryTests` |
| S-17 | `NFR-4.2` fijado a Argon2id 64 MiB / 3 iteraciones / p=4 con prueba de parámetros del hasher | `PasswordHasherTests` |
| S-05 | `SensitiveData.Hash` usa HMAC-SHA-256 con la clave del key ring (`h1:` + base64url, rotación con `PreviousKeys`); `VerifyHash` acepta el SHA-256 hexadecimal legacy y `NeedsHashUpgrade` dispara el rehash de perfil e identidad en el siguiente acceso al portal | `SensitiveDataTests` (4), `PortalAccessTests` (upgrade legacy) |
| S-07 | `user_account` guarda `mfa_last_step` y `mfa_challenge_id`; `Totp.VerifyStep` devuelve el paso; confirmar, login con código y verificar challenge rechazan un paso ya aceptado; el challenge es de un solo uso por `jti` | `MfaTests` (código/challenge reutilizados), `OidcLoginTests`, `TotpTests` |
| S-10 | El trigger append-only de salud y el de auditoría ya no consultan GUCs; solo permiten DELETE al dueño de la tabla (conexión de owner del borrado de tenant/reset), nunca a `cantera_app`; el borrado de tenant usa la conexión de owner | `HealthLogImmutabilityTests`, `TenantLifecycleTests` |
| S-12 | `FileRules.Validate` devuelve el MIME detectado por bytes (PDF/DOCX/ODT distinguiendo el ZIP); `LocalFileStorage` ignora el `Content-Type` del cliente y guarda el detectado | `FileRulesTests`, `IntakeEndpointTests` (PDF enviado como `text/html`) |
| S-09 | `OidcEndpointPolicy` valida issuer, discovery, token y JWKS: https obligatorio (http loopback solo con `Auth:Oidc:AllowInsecureLoopback`, para desarrollo), bloqueo de IPs privadas/loopback/link-local/metadata resolviendo DNS, `AllowedPrivateHosts` para IdP internos, sin redirects, respuesta limitada a 1 MB y `issuer` del discovery igual al configurado | `OidcEndpointPolicyTests` (19 casos), `OidcLoginTests` |
| S-11 | Pool Npgsql con tope 40 por defecto (`Database:MaxPoolSize`), `53300`/transitorios responden `DATABASE_UNAVAILABLE` (503 + Retry-After 5 s), límites de cuerpo (20 MB), rate limits por usuario para búsqueda (120/min), reportes (60/min), exportaciones (30/min) y subidas (30/min) configurables en `RateLimit:*`. El plan de proyección de búsqueda a 100 VUs y el WAF del modo hospedado siguen en `PERF.md` y G8 | `AuthenticatedRateLimitTests`, `DatabasePoolTests`, `ErrorCatalogTests`, e2e/performance overrides |
| S-13 | `Content-Security-Policy` queda en `style-src 'self'` sin `'unsafe-inline'`; las dos barras de progreso pasan de `style={{ width }}` a `<progress>` nativo estilado en CSS | `SecurityHeadersTests` (CSP), e2e 55/55 |
| S-15 | Claves de DataProtection persistentes en `<Storage:Root>/.dataprotection` y envueltas con el certificado TLS RSA (`ProtectKeysWithCertificate`); sin warnings de claves efímeras/sin cifrar en el arranque | e2e con certificado (log de API sin advertencias) |
| S-16 | `.github/dependabot.yml` semanal para NuGet, npm (`web`, `landing`) y GitHub Actions; auditoría bloqueante en `build.yml` (`dotnet list --vulnerable --include-transitive`, `npm audit --omit=dev --audit-level=high`) y workflow semanal `dependency-audit.yml` | CI + auditoría local 0 vulnerabilidades |
| G7 | `candidate.phone` y los campos de domicilio/contacto de emergencia de `candidate_profile` se cifran con AES-GCM (`enc:v1:`) en las rutas de escritura; las vistas y la exportación descifran; las filas legacy en claro siguen leyéndose y se reescriben al siguiente guardado; `postal_code` pasa a `text` para el ciphertext; la auditoría ya no copia domicilio/ciudad/estado | `CandidatePiiAtRestTests`, `CandidateProfileTests`, `PortalRecordTests`, `ExportTests` |
| G1 | `IUploadScanner` opcional: `ClamAvUploadScanner` habla `zINSTREAM` por TCP antes de escribir archivos y fotos; `FOUND`, timeout, conexión caída o error de protocolo rechazan con `FILE_REJECTED` sin escribir nada; se activa con `Antivirus:Enabled`, `Antivirus:Host`, `Antivirus:Port` (3310) y `Antivirus:TimeoutSeconds` (10) | `MalwareScanTests` (5), `StorageTests` |
| G4 | `EfAuditDigestJob` escribe un JSON por tenant y día UTC cerrado en `<Storage:Root>/.audit-digests`, encadenado al digest anterior y firmado con HMAC-SHA-256 (`cantera-audit-digest-v1:`); recupera días perdidos en orden, es idempotente y no reescribe archivos; el worker lo ejecuta en cada pasada | `AuditDigestTests` (2), `AuditTests`, `AuditQueryTests` |
| S-14 | El callback OIDC redirige con `#oidc_ticket`/`#oidc_error` y el enlace del portal usa `/portal#acceso=`; la SPA lee el fragmento y lo borra de la barra con `replaceState`; el enlace antiguo `?acceso=` sigue funcionando y también se borra | `OidcLoginTests`, `PortalAccessTests`, e2e `portal.spec.ts` (legacy) y `oidc.spec.ts` |
| G3 | `admin_approval` (RLS, índice único parcial por acción/objetivo pendiente): `PATCH /users/{id}` con `active=false` y `POST /candidates/{id}/erase` crean una solicitud; `POST /admin-approvals/{id}/approve` la reclama con un UPDATE condicional (una sola decisión gana, el solicitante nunca puede reclamarla) y solo entonces ejecuta la acción; si la ejecución falla, la reclama vuelve a `pending`; `reject` cierra con motivo; solicitud, decisión y liberación quedan auditadas; duplicados concurrentes devuelven la solicitud existente; pantalla `Aprobaciones` | `AdminApprovalTests` (3), `UserAdministrationTests`, `RlsCoverageTests`, `ContractInventoryTests` |

**Residual de S-02:** G7 quedó cerrado; los dumps `pg_dump` siguen sin cifrado de producto (G5, evaluado y dejado al volumen/destino cifrado del cliente). El cifrado de archivos, salud y PII depende de respaldar la clave fuera del host.

---

### S-01 · Alto · Archivos sensibles sin cifrado en disco y backups

**Evidencia.**
- `src/Cantera.Infrastructure/Storage/LocalFileStorage.cs` guarda los bytes tal cual (`File.WriteAllBytesAsync(temporary, bytes)`) y la única implementación de `IStorage` es `LocalFileStorage`; no existe capa de cifrado de archivos.
- `docs/SECURITY.md` §3.4 afirma: “file bytes encrypted with a per-tenant key”. No se cumple.
- `docs/SECURITY.md` G5 acepta que los backups dependen del cifrado del disco del cliente; los `pg_dump` y el directorio de storage viajan sin cifrado adicional.
- En la revisión de WSL/Compose se verificó que `stored_file` y el storage contienen CVs, fotos, contratos y documentos del expediente sin cifrado a nivel de archivo.

**Impacto.** Un acceso al disco, a un respaldo o a un backup robado expone CVs, teléfonos, fotos, contratos y documentos del expediente (los identificadores CURP/NSS sí están cifrados dentro de la BD). Incumple la expectativa de cifrado en reposo documentada y puede ser un incidente reportable de datos personales.

**Probabilidad.** Media: requiere acceso al host, disco o backup, pero el vector es realista (backup en USB/red, robo de disco, error de copia).

**Solución recomendada (P0).**
1. Cifrar el contenido de los archivos en `LocalFileStorage` con AES-256-GCM y clave por tenant derivada de un key ring fuera de la BD/backups (mismo patrón de `AesSecretProtector`, con nonce por archivo y AAD con `storage_key`). Mantener el hash SHA-256 solo para deduplicación/integridad.
2. Cifrar los backups o exigir y verificar volumen cifrado; incluir la clave de storage en el mismo resguardo que `Secrets:Key`.
3. Mientras no se implemente: corregir `SECURITY.md` para no afirmar un control inexistente, declarar el gap con severidad y exigir disco/backup cifrado contractualmente.
4. Pruebas: archivo en disco no contiene el texto plano; lectura autorizada descifra; clave rotada con `PreviousKeys`; copia no autorizada no descifra; backup cifrado.

---

### S-02 · Alto · Datos de salud y PII no identificatoria en claro en la base

**Evidencia.**
- `health_answer` guarda `text_value`, `number_value`, `option_id`; `health_procedure` guarda notas; `candidate` teléfono; `candidate_profile` domicilio, contacto de emergencia y datos relacionados (solo CURP y NSS están cifrados con `SensitiveData`/`AesSecretProtector`).
- `docs/SECURITY.md` solo declara G7 para teléfono; no hay gap declarado para datos de salud.
- Los backups (`pg_dump`) y las exportaciones de salud a Excel salen con esos datos en claro.
- El acceso está restringido a `RhManager`/`Administrador` y hay bitácora de acceso, pero el cifrado de disco no está impuesto por el producto.

**Impacto.** Los datos de salud son categoría sensible: una lectura de BD, backup o exportación no cifrada revela alergias, condiciones, peso y notas médicas, con impacto legal y reputacional alto. El teléfono y el domicilio también son PII expuesta.

**Solución recomendada (P0).**
1. Extender el cifrado a respuestas de salud, notas de procedimientos y contacto de emergencia/domicilio (o al menos a los campos de salud) usando `ISecretProtector`/key ring; las búsquedas y reportes de salud deben operar sobre metadatos/estados sin necesitar el texto claro.
2. Aplicar minimización y retención específica a datos de salud; revisar `health_answer` en backups/exportaciones y proteger las exportaciones (cifrado o destrucción controlada).
3. Exigir cifrado de disco/volumen y de backups como requisito de instalación; documentar el gap si el cliente decide no cifrar.
4. Pruebas: la columna no contiene texto legible; respuestas de API siguen enmascarando/limitando; exportación protegida; rotación de clave.

---

### S-03 · Alto · Credencial de owner legible por el servicio

**Evidencia.**
- `scripts/install.ps1` e `install.sh` escriben `ConnectionStrings:Owner` (dueño/superusuario de la base) y `ConnectionStrings:Default` (runtime) en `appsettings.Production.json`, legible por la cuenta que ejecuta el servicio.
- `docs/OPERATIONS.md` lo reconoce (“readable by the service account and the administrators”), remitiendo a G9, pero **G9 habla de secretos SMTP/IMAP y la clave de aplicación**, no de la credencial de dueño de BD.
- La API usa `Owner` solo al arrancar para migrar (`Program.cs`); el worker lo usa para comandos administrativos. El proceso de runtime no necesita esa credencial durante la atención de peticiones.

**Impacto.** Si la API se compromete (RCE, lectura de archivos, inclusión de archivos, error de configuración) o la cuenta del servicio se ve comprometida, el atacante obtiene credenciales que **bypassan RLS**, anulando la segunda capa de aislamiento multi-tenant. El producto pasó de correr como owner a correr como `cantera_app`, pero dejó la llave maestra en el mismo cajón.

**Solución recomendada (P0).**
1. Separar la migración del runtime: que el instalador (o un job one-shot con `Owner`) aplique migraciones y `--provision`/catálogos antes de arrancar la API; que la API no reciba `Owner` en su configuración de servicio (`Database:MigrateOnStart=false`).
2. Guardar la credencial de owner en un almacén raíz (ACL solo administradores; o gestor de secretos en hospedado) y no en el archivo que lee la cuenta del servicio. Si se mantiene el archivo, al menos que `Owner` viva en un archivo aparte con permisos de root/Administradores y que solo lo use el comando administrativo.
3. Rotar la contraseña de owner usada en la instalación; documentar el procedimiento.
4. Pruebas: la configuración del servicio no contiene `Owner`; las migraciones se aplican en el paso de instalación/one-shot; la API arranca con solo `Default`; el comando administrativo usa un archivo/entorno protegido.

---

### S-04 · Alto · Claves y credenciales de desarrollo/Compose aceptadas en Producción

**Evidencia.**
- `src/Cantera.Api/Program.cs` valida `Auth:SigningKey` solo por longitud ≥ 32; no rechaza claves conocidas/placeholder en `Production`.
- `docker-compose.yml` usa una clave de firma fija y pública del repositorio (`container-signing-key-change-me-…`) y credenciales de BD fijas (`cantera` / `cantera`), además de la contraseña demo/administrador `Cantera.2026!`; el comentario dice que el archivo es “development and hosted mode only”.
- `src/Cantera.Api/appsettings.Development.json` contiene una clave de firma de desarrollo y credenciales locales; el publicador la excluye del paquete, pero el archivo está en Git y el guard de arranque aceptaría esa clave si se copia a Producción.
- `scripts/install.ps1` tiene como valor por defecto de `-ConnectionString` una conexión con `cantera/cantera`; `install.sh` también. El instalador sí genera `Auth:SigningKey` y contraseña de runtime, pero un operador puede omitir `-ConnectionString`.
- `deploy/keycloak/realm-cantera.json` contiene un usuario/cliente de prueba con contraseña conocida (perfil de desarrollo).

**Impacto.** Si una instalación hospedada usa Compose tal cual, o alguien copia una configuración de desarrollo, cualquiera con el repositorio puede **forjar tokens JWT** con la clave pública conocida y actuar como administrador de cualquier tenant (incluyendo acceso a todos los datos permitidos por RLS de ese tenant). Las credenciales de BD por defecto agravan el riesgo.

**Solución recomendada (P0).**
1. En `Program.cs`, en entorno distinto de `Development`, rechazar el arranque si `Auth:SigningKey` coincide con las claves conocidas del repositorio o si contiene marcadores como `change-me`, `dev-only`, `container-signing-key`; exigir una clave generada aleatoriamente ≥ 32 bytes.
2. En `docker-compose.yml`, cambiar la clave y contraseñas por interpolación obligatoria (`${CANTERA_SIGNING_KEY:?…}`, etc.) o perfiles explícitamente de desarrollo; añadir un aviso/guard que impida usar Producción con valores por defecto.
3. Quitar el valor por defecto de `-ConnectionString` en `install.ps1`/`install.sh` (hacerlo obligatorio) y exigir contraseña de BD robusta; documentar rotación.
4. Revisar `appsettings.Development.json` y realm de Keycloak: mantenerlos solo para desarrollo, nunca en paquetes; añadir prueba de que el paquete publicado no contiene ninguno.
5. Pruebas: arranque con clave conocida en Production falla con mensaje claro; Compose sin variables falla; el paquete no incluye `appsettings.Development.json`.

---

### S-05 · Medio · Hash de CURP sin pepper

**Evidencia.** `src/Cantera.Infrastructure/Security/SensitiveData.cs` calcula `SHA256(value)` hexadecimal sin sal ni pepper; `EfCandidatePortalIdentityDirectory.VerifyAsync` compara ese hash en tiempo constante. La CURP tiene estructura y entropía limitadas (fecha, sexo, estado y tres consonantes + homoclave), y el `access_id` también está en la misma base.

**Impacto.** Con una lectura de BD/backup, un atacante puede hacer fuerza bruta o diccionario sobre CURPs mucho más rápido que con Argon2/HMAC, obtener el segundo factor del portal y acceder al expediente del candidato usando el `access_id` filtrado. El impacto se limita a candidatos concretos, pero es un dato identificador sensible.

**Solución recomendada (P1).**
- Sustituir el hash por HMAC-SHA-256 con una clave fuera de la BD (`Secrets:Key`/key ring) o Argon2id con sal; migrar los hashes existentes en el siguiente acceso (guardar versión del esquema de hash).
- Mantener la comparación en tiempo constante; añadir prueba de que un dump no permite verificar CURPs sin la clave.

---

### S-06 · Medio · Revocación de sesiones y tokens de portal

**Evidencia.**
- `RoleGuardFilter` valida firma, expiración, usuario activo, tenant y roles en BD en cada petición, pero **no** comprueba que la familia de sesión (`sid`) siga activa. `LogoutHandler` revoca la familia de refresh tokens y `UserAdministrationHandlers.ResetPasswordAsync` revoca todas las sesiones de refresh del usuario, pero un access token ya emitido sigue siendo válido hasta 8 h porque el guard no consulta el estado de la familia. `RefreshSessionHandler` sí revoca la familia ante reuso de refresh.
- `JwtSessionTokens.IssuePortal` emite un token de 12 h con `sub` (candidato), `tenant_id`, `scope=portal`; `PortalGuardFilter` solo valida el JWT, no consulta `candidate_portal_identity`. Reemitir el enlace o bloquear/expirar la identidad no invalida un token de portal ya emitido.
- `docs/SECURITY.md` T3 reconoce que un token robado funciona; G2 dice que no hay token binding/DPoP.

**Impacto.** Tras cerrar sesión o restablecer una contraseña, un token robado sigue funcionando hasta 8 h. Un enlace de portal reemitido o una identidad bloqueada no cortan una sesión de portal ya abierta (hasta 12 h). Es un riesgo de ventana de exposición, no de bypass de autenticación.

**Solución recomendada (P1).**
- Verificar en `RoleGuardFilter` que `sid` corresponde a una familia de refresh vigente (o un `session_version` en `user_account` que se incremente en logout/reset/cambio de contraseña y desactivación), o reducir la vida del access token a 15–30 min con refresh silencioso.
- Incluir el `id` de `candidate_portal_identity`/versión en el token de portal y verificar en `PortalGuardFilter` que la identidad sigue vigente, no bloqueada y no reemplazada; reducir TTL si no se consulta.
- Comprobar en reset/cambio de contraseña que también se invaliden los access tokens vigentes (vía versión/familia); las sesiones de refresh ya se revocan. Documentar el comportamiento de logout.
- Pruebas: logout invalida access token en la siguiente petición; reset invalida refresh y access; reissue de portal invalida el token anterior; bloqueo de identidad corta portal.

---

### S-07 · Medio · MFA: reuso de TOTP y challenge

**Evidencia.**
- `Totp.Verify` acepta `step-1`, `step`, `step+1` (ventana ±30 s) y no registra el último paso/código aceptado.
- `VerifyMfaHandler` valida un ticket JWT de scope `challenge` (5 min) con `ValidateMfaTicketAsync`, sin almacén de consumo; el mismo ticket y un código TOTP válido pueden reutilizarse dentro de su ventana. `ConfirmMfaHandler` tampoco marca el secreto/código como consumido.
- El login con contraseña correcta + TOTP inválido sí incrementa el contador de fallos (protección de fuerza bruta).

**Impacto.** Un código TOTP interceptado (phishing MITM, malware, hombro) puede reutilizarse durante hasta ~90 s; el challenge de 5 min puede repetirse con ese código. No permite saltarse el factor sin un código válido, pero debilita la garantía de “un solo uso” esperada en 2FA.

**Solución recomendada (P1).**
- Guardar por usuario el último `step` aceptado (o un `jti`/código hash consumido) y rechazar `step <= lastStep`; hacer el challenge de un solo uso almacenando su `jti`/hash y consumiéndolo al verificar.
- Añadir pruebas de reuso de código y de challenge; considerar códigos de recuperación de un solo uso si se quiere evitar bloqueo por pérdida del dispositivo.

---

### S-08 · Medio · Ciclo de contraseñas y `MustChangePassword`

**Evidencia.**
- `UserAdministrationHandlers` genera contraseña temporal y marca `MustChangePassword=true` en alta y reset; sin embargo, no hay endpoint de cambio de contraseña propio y el login/guards no leen ni aplican `MustChangePassword` (búsqueda en API/SPA solo lo muestra en la vista de administración).
- `LoginHandler` no impone longitud máxima de contraseña; mínimo 12.
- `ResetPasswordAsync` sí revoca las sesiones de refresh (`RevokeAllForUserAsync`), pero los access tokens ya emitidos siguen vigentes hasta su expiración (ver S-06).
- `docs/NFR.md` NFR-4.2 cita Argon2id 19 MiB/2 iteraciones; la implementación usa 64 MiB/3 (más fuerte, pero desalineada y con mayor consumo por login).

**Impacto.** Un usuario con contraseña temporal puede seguir usándola indefinidamente si el administrador no la cambia manualmente; no hay autoservicio ni forzado. Un atacante con un access token vigente lo conserva hasta su expiración aunque el administrador resetee la contraseña (los refresh sí se revocan). La falta de longitud máxima permite payloads grandes en login (mitigado parcialmente por rate limit).

**Solución recomendada (P1).**
- Añadir `POST /auth/change-password` (contraseña actual + nueva) y exponer `mustChangePassword` en `/auth/me`; bloquear endpoints de negocio hasta cambiarla (permitiendo perfil/logout/MFA) o forzar cambio en la UI.
- En reset/cambio, revocar familias de refresh y versionar sesiones (S-06).
- Fijar máximo razonable (p. ej. 128 caracteres) y validar; alinear NFR-4.2 con los parámetros reales o cambiar los parámetros; prueba de configuración del hasher.
- Considerar política de contraseñas (lista de comunes/breached) si el cliente lo exige.

---

### S-09 · Medio · OIDC: descubrimiento y JWKS sin restricción de red

**Evidencia.** `OidcProvider.cs` crea un `HttpClient` estático y hace `GET` al `issuer` configurado (`/.well-known/openid-configuration`) y al `jwks_uri` que declara el documento, sin validar esquema HTTPS, IP privada/loopback/link-local/metadata ni limitar redirecciones. El emisor lo configura el administrador del tenant en Configuración. State, nonce y PKCE están correctamente implementados; el callback valida el `redirect_uri` contra el host/`RedirectBase`.

**Impacto.** Un administrador de tenant (o una cuenta de administrador comprometida) puede apuntar el emisor a un servicio interno (p. ej. `http://169.254.169.254/…` o un panel interno) y usar al API como proxy SSRF para leer respuestas/errores, o forzar conexiones a servicios internos. Requiere rol administrador, por lo que el impacto es medio en multi-tenant hospedado y bajo en on-premise (el administrador ya es privilegiado).

**Solución recomendada (P1).**
- Validar `Issuer` en configuración: solo HTTPS (salvo allowlist de desarrollo), sin IPs privadas/loopback/link-local/metadata, resolver DNS y bloquear rangos; desactivar redirecciones automáticas en `SocketsHttpHandler`, limitar tamaño de respuesta y tiempo; validar que `metadata.Issuer` coincida con el emisor configurado.
- Documentar el requisito y añadir pruebas con un issuer interno que debe ser rechazado.

---

### S-10 · Medio · Trigger append-only de salud con GUC de bypass

**Evidencia.** La migración `20261206120000_V2HealthLogPurge.cs` permite `DELETE` en los logs de salud cuando `current_setting('app.allow_health_delete', true) = 'on'`. `docs/SECURITY.md` §3.4 dice que solo la eliminación de tenant y el reset del navegador lo activan y que “a request never sets it”; pero **cualquier sesión de BD con el rol de aplicación puede fijar ese GUC** (`SET app.allow_health_delete = 'on'`). Un SQL injection, una ruta de mantenimiento o una credencial de la app comprometida puede borrar logs de salud sin privilegios de owner. `audit_log` no tiene ese bypass (trigger incondicional).

**Impacto.** Se pierde la evidencia de acceso/atención de salud, que es un control legal/auditoría importante; el atacante necesita un vector de ejecución SQL o acceso a la BD con rol de app, pero el control está diseñado para resistir precisamente eso.

**Solución recomendada (P1).**
- Eliminar el bypass por GUC y exponer una función `SECURITY DEFINER` propiedad del owner (o un rol de mantenimiento distinto) que haga la purga, con `REVOKE EXECUTE ... FROM PUBLIC, cantera_app` y concesión solo al rol/owner que ejecuta el borrado de tenant/reset; el trigger valida `current_user`/firma de función.
- Mientras se migra: restringir el GUC con una función que verifique `session_user`/rol permitido, o separar los logs de salud a un esquema/tabla sin permiso `DELETE` para `cantera_app` y borrado vía job owner.
- Pruebas: `cantera_app` no puede hacer `SET` + `DELETE`; el owner/job sí; `audit_log` sigue incondicional.

---

### S-11 · Medio · Disponibilidad, rate limiting y capacidad

**Evidencia.**
- Límites solo en `auth` (120/min/IP) y `portal` (20/min/IP); los endpoints autenticados (reports, búsqueda, exportaciones, uploads) no tienen rate limit ni concurrencia específica.
- Perfil de capacidad 100 VUs en 4 vCPU / 8 GB: CPU saturada (idle 0–1 %), p95 553–593 ms, 262 req/s, 0 fallos; `candidates.search` hace seq scan de 50,000 filas porque RLS impide usar el índice trigram con `ILIKE`. Una variante exploratoria con `unaccent` disparó un seq scan paralelo y empeoró a p95 1.48 s/3.1 s en search.
- En una corrida de estrés se observaron 4 respuestas 500 con `53300: remaining connection slots are reserved for roles with the SUPERUSER attribute`: `max_connections=100` y el pool Npgsql por defecto (100) rozan el límite; la corrida base de 100 VUs no falló, pero el margen es mínimo.
- Argon2id consume 64 MiB por login; con 120 intentos/min por IP y muchas IPs, el coste de memoria/CPU puede ser un vector de agotamiento.
- NFR-1.1 se cumple a 50 VUs; a 100 VUs se adoptó barra de capacidad p95 ≤ 600 ms, 0 fallos, ≥ 250 req/s.

**Solución recomendada (P1).**
- Añadir rate limits/concurrency limits por usuario/IP a búsqueda, reportes, exportaciones y subidas (p. ej. 10–30 req/min por usuario en reportes, política de paginación obligatoria); límites de tamaño de cuerpo.
- Configurar `Maximum Pool Size` de Npgsql con margen bajo `max_connections` (o PgBouncer / subir `max_connections` con memoria calculada) y manejar `53300`/timeout con reintento controlado o 503; monitorear saturación.
- Si se exige 300 ms a 100 VUs, planificar proyección de búsqueda/caché (ver `PERF.md`); no es un simple índice por la restricción de RLS sobre operadores no *leakproof*.
- Revisar parámetros de Argon2 vs NFR y presupuesto de concurrencia; para hosted, WAF/rate limit en proxy (G8).

---

### S-12 · Medio · MIME de documentos confiado al cliente

**Evidencia.** Los endpoints de carga de documentos pasan `file.ContentType` a los handlers y `LocalFileStorage.SaveAsync` guarda ese MIME en `stored_file.mime`; `FileRules.Validate` valida extensión y bytes mágicos (PDF/`%PDF`, DOCX/ODT/ZIP) pero no devuelve un MIME detectado. Al descargar, se usa `Results.File(content.Content, content.Mime, content.FileName)`. Las fotos sí detectan MIME por bytes en `PhotoRules`.
Mitigaciones actuales: `X-Content-Type-Options: nosniff`, `Content-Disposition` de descarga con nombre de archivo, sin render inline en el SPA; el servidor no abre el archivo.

**Impacto.** Un archivo válido por bytes mágicos puede guardarse con un `Content-Type` arbitrario (p. ej. `text/html`) y servirse con ese encabezado; si en el futuro se sirve inline o un navegador ignora el attachment, hay riesgo de content-type confusion/XSS. Bajo en el flujo actual, pero es una validación que no debe confiar en el cliente.

**Solución recomendada (P1).**
- Hacer que `FileRules.Validate` devuelva el MIME detectado (`application/pdf`, `application/vnd.openxmlformats-officedocument.wordprocessingml.document`, `application/vnd.oasis.opendocument.text`) y guardar ese valor; ignorar el `Content-Type` del cliente.
- Forzar `Content-Disposition: attachment` para documentos y mantener `nosniff`; prueba de que un PDF subido como `text/html` se sirve como PDF.
- G1 cerrado (2026-12-15): el producto incluye escáner ClamAV opcional por INSTREAM, fail-closed, activable con `Antivirus:Enabled`; ver `MalwareScanTests`.

---

### S-13 · Bajo · CSP con estilos inline

`Content-Security-Policy` permite `style-src 'self' 'unsafe-inline'`. `script-src` queda en `default-src 'self'` (sin inline/unsafe-eval), `frame-ancestors 'none'`, `base-uri 'self'`, `form-action 'self'`, `img-src 'self' data:`; `nosniff`, HSTS, `X-Frame-Options` y `Referrer-Policy` correctos. Endurecer `style-src` con nonces/hashes requiere auditar estilos inline (React style props) y puede hacerse en P2; no es un riesgo crítico.

### S-14 · Bajo · Ticket OIDC y enlace de portal en query string

Antes, el callback OIDC redirigía a `/?oidc_ticket=...` (ticket de un solo uso, 2 min) y el enlace de portal usaba `?acceso=<GUID>` (segundo factor CURP, bloqueo, 30 días): viajaban en la query string y podían quedar en el historial del navegador o en logs de proxy. **Corregido (2026-12-15):** el callback redirige con `/#oidc_ticket=...` (y `/#oidc_error=...`) y el enlace del portal usa `/portal#acceso=...`; el fragmento no se envía al servidor, la SPA lo lee y lo borra de la barra con `replaceState`, y los enlaces legacy `?acceso=` siguen abriendo la pantalla (y también se borran). No viaja un token de sesión; el proxy no debe registrar query strings completos.

### S-15 · Bajo · DataProtection sin cifrado

Al arrancar la API en WSL/desarrollo aparece el aviso de `DataProtection` (“No XML encryptor configured…”). No se encontró uso directo de `IDataProtectionProvider` en `src/` (solo JWT propio, AES-GCM propio y cookies propias); probablemente sea inicialización del framework. Informativo: verificar que en Producción no aparezca o configurar claves persistentes/cifradas si algún componente futuro lo usa; no afecta a los secretos actuales.

### S-16 · Bajo · Vigilancia de dependencias

Al corte: 0 vulnerabilidades en NuGet (8 proyectos) y npm (web + landing). Existe lockfile y `RestorePackagesWithLockFile`. No hay una tarea programada de auditoría en CI; el paquete 1.1.0 llegó a depender de un `Microsoft.Bcl.Cryptography` 10.0.2 con aviso NU1903 que 1.2.0 ya no usa. Añadir job semanal `dotnet list --vulnerable` + `npm audit` (y alertas Dependabot/Renovate) y bloquear builds con vulnerabilidades altas/críticas.

### S-17 · Bajo · Consistencia documental de contraseñas

`docs/NFR.md` NFR-4.2 indica Argon2id 19 MiB / 2 iteraciones; `Argon2PasswordHasher` usa 64 MiB / 3 iteraciones (más seguro, mayor memoria). Alinear NFR con la implementación o ajustar parámetros con presupuesto de concurrencia y prueba de configuración. También el comentario de `SECURITY.md` debe reflejar los hallazgos S-01/S-02 si no se corrigen en código.

---

## 5. Brechas declaradas y riesgos aceptados (estado actual)

| ID | Gap | Estado | Comentario del análisis |
| :--- | :--- | :--- | :--- |
| G1 | Sin antivirus en archivos | **Cerrado (2026-12-15)** | Escáner ClamAV opcional por INSTREAM antes de escribir (`Antivirus:Enabled`), fail-closed ante infección, timeout o error; pruebas en `MalwareScanTests`. |
| G2 | Sin token binding/DPoP | Aceptado | S-06 cerrado: el access token muere al revocar su familia; sigue sin atarse a IP/cliente. |
| G3 | Sin doble control administrativo | **Cerrado con residual G3-R (2026-12-15)** | Desactivar una cuenta o borrar un candidato crea una solicitud `admin_approval`; otro administrador la reclama atómicamente y la ejecuta. El solicitante no puede aprobar, el rechazo deja intacto al objetivo y solicitud/decisión quedan auditadas. |
| G3-R | Doble control basado en cuentas, no en identidad verificada | Aceptado con fecha de revisión | Un administrador que pueda crear, resetear o cambiar roles de otra cuenta administradora puede satisfacer la segunda firma por sí mismo; el ciclo de vida de administradores no está en la cola. Mitigación actual: MFA obligatorio para administradores, auditoría y cuentas nominales; se cerrará con aprobación del ciclo de vida admin o step-up WebAuthn/IdP en hosted con >50 usuarios. |
| G4 | Auditoría append-only sin hash-chain | **Cerrado (2026-12-15)** | El worker escribe un digest diario firmado (HMAC con el key ring) y encadenado bajo `<Storage:Root>/.audit-digests`, con recuperación de días perdidos; antes de encadenar verifica firma, día/tenant y enlace con el día anterior (un digest alterado o un hueco detienen el job); `AuditDigestTests` (3). |
| G5 | Cifrado de backups depende del cliente | Evaluado / requisito del cliente | Cifrar el dump en producto se evaluó y se dejó fuera para no romper `pg_restore` ni duplicar la gestión de claves; el `pg_dump` aún lleva nombres, correos, datos de negocio y PII legacy sin reescribir, así que el destino/volumen cifrado sigue siendo requisito contractual. |
| G6 | Licencia offline burlable | Aceptado | Control comercial, no de seguridad (ADR-0005). La clave privada del vendor no está en el repo. |
| G7 | Sin cifrado de campo para teléfono | **Cerrado (2026-12-15)** | S-02 cifra salud; la ola 5 cifra `candidate.phone` y domicilio/contacto de emergencia con lectura legacy y reescritura al guardar. |
| G8 | Sin WAF/bot protection | Abierto (hosted) | Necesario en modo hospedado; guía de reverse proxy/WAF y cabeceras en `OPERATIONS.md` §2.5 y configuración base en `deploy/nginx/cantera.conf.example` (el proveedor aporta el WAF/bot en bloqueo); el on-premise LAN no tiene superficie pública. |
| G9 | Secretos SMTP/IMAP comparten host con la clave de aplicación | Aceptado | S-03 sacó la credencial de owner de la configuración del servicio; el owner sigue en el host para mantenimiento y el backup en archivo 600. |
| — | G10 (servicio como owner) | **Cerrado** | `cantera_app` en dev/e2e/Compose/instaladores; verificado en WSL y paquete win-x64. |

---

## 6. Riesgos del proyecto y del negocio

Tomados de `docs/RIESGOS.md` y re-evaluados con el estado actual:

| Riesgo | P×I | Estado actual y acción |
| :--- | :--- | :--- |
| R-01 Abandono / bus factor | A×A | La documentación está verificada por máquina y hay runbook, pero el conocimiento sigue concentrado. Mantener el informe de riesgos y el runbook actualizados; considerar segunda persona en soporte. |
| R-02 El cliente impone alcance (nómina/onboarding) | A×A | Frontera escrita en REQUIREMENTS; sostenerla en contrato. |
| R-06 Migración a multi-tenant se vuelve reescritura | M×A | Mitigado por RLS-forzado, prueba de cobertura de tablas, rol `cantera_app` y pruebas de aislamiento en CI. Resolver S-03/S-04 para que la capa RLS no sea anulable por configuración. |
| R-09 Privacidad/retención mal implementados | B×A | Consentimiento, barrido y borrado existen y están probados; los huecos de cifrado en reposo (S-01/S-02) y de backups (G5) elevan el riesgo legal. Revisión legal externa antes de la primera venta. |
| R-13 Soporte on-premise consume tiempo | A×M | Instaladores, probes, exportación de diagnóstico, rollback ensayado (8.3 s) y cobertura/ratchet ayudan. Alta elevada de servicios Windows cerrada el 2026-12-15 (17.9 s, dos servicios y tarea de respaldo). |
| R-07 Instalación falla | A×M | Instalador verificado con `-NoServices` y ensayo elevado de servicios Windows el 2026-12-15; documentar `KnownProxies`/TLS/centro de datos. |
| R-05 Formatos de CV rompen ingesta | A×M | Validación por contenido y cola visible; antivirus opcional fail-closed (G1); monitorear `unrouted`. |
| R-04 Firma electrónica legal | M×A | Puerto `IContractSignatureProvider` listo; integración es proyecto aparte. |
| R-03 Buzón exige OAuth | A×M | IMAP con contraseña de aplicación; documentar variante OAuth si el cliente la exige. |
| R-10 Documentación incompleta | M×A | Docs gates en CI; este informe añade el análisis de seguridad. |
| R-15 Librería abandonada | B×M | Argon2 aislado tras interfaz; lockfiles; seguimiento de advisories (S-16). |
| R-16 Portal antes de v1.0 | A×M | Portal ya forma parte de V2; mantener control de alcance. |

---

## 7. Respuestas concretas

> Nota de estado: las respuestas de esta sección reflejan la foto del análisis al 2026-12-14 antes de la remediación. Para S-01–S-17, ver **Estado de remediación** en la sección 4.

**¿Está listo para producción?**  
Para una instalación **on-premise en LAN controlada**, la base es sólida y los NFR están medidos; yo exigiría antes de datos reales los P0: S-01 (cifrado de archivos o corrección/aceptación formal), S-02 (salud/PII en reposo), S-03 (owner fuera de la configuración del servicio) y S-04 (prohibir secretos por defecto en Producción), más S-06/S-08 para ciclo de sesión/contraseña. Para **hosted multi-tenant en Internet**, no lo recomendaría aún: faltan S-03/S-04, WAF/proxy (G8), rate limiting en endpoints autenticados y revisión de S-09.

**¿Puede un tenant ver datos de otro?**  
Con el rol de runtime `cantera_app` y RLS forzado, no: todas las tablas tienen política, la resolución de host/slug se compara con el token y hay pruebas de aislamiento y de cobertura de RLS. Los riesgos residuales son: (1) que la API use credenciales de owner (S-03), (2) una fuga de la clave de firma JWT (S-04) que permita forjar un token de otro tenant, (3) errores de configuración de proxy/host en hospedado. El bug histórico de superusuario en desarrollo está corregido y cubierto por prueba.

**¿Qué pasa si roban un backup?**  
Tras S-01, S-02 y G7: CURP/NSS, teléfono, domicilio/contacto de emergencia, respuestas y notas de salud y el contenido de CVs/fotos/contratos viajan cifrados; las contraseñas son Argon2id y los refresh tokens son hashes SHA-256. Aún quedan legibles en el `pg_dump` nombres, correos, datos de negocio y cualquier fila legacy de PII sin reescribir, y los backups no se cifran por el producto (G5). Mitigación: volumen/destino de backup cifrado exigido en contrato e instalación y respaldo de la clave fuera del host.

**¿Qué pasa si roban un access token o un refresh token?**  
Access token: válido hasta 8 h aunque se haga logout o se resetee la contraseña; el reset y el logout revocan las sesiones de refresh, pero no invalidan el access token ya emitido hasta su expiración (S-06). Refresh token: es de un solo uso, está en cookie HttpOnly/SameSite Strict, y si se reutiliza se revoca toda la familia. Portal: el token dura 12 h y no se invalida al reemitir el enlace o bloquear la identidad (S-06).

**¿Qué pasa si comprometen la API?**  
El proceso corre como `cantera_app` sin superuser/BYPASSRLS, así que las consultas normales quedan limitadas al tenant. Pero puede leer `appsettings.Production.json` (donde hoy está la credencial de owner, S-03), los secretos descifrables con la clave de la aplicación (G9), y los archivos en claro del storage (S-01). Hay que separar la credencial de owner y cifrar archivos/claves para que el compromiso del proceso no equivalga al compromiso total.

**¿Cumple con privacidad (LFPDPPP u similar)?**  
El producto tiene bases correctas: aviso versionado y consentimiento antes de crear candidato, minimización del roster, retención de 24 meses, borrado con anonimización, bitácora de acceso y enmascarado de CURP/NSS. No sustituye asesoría legal. Brechas técnicas a cerrar: salud y PII en claro (S-02), archivos/backups sin cifrado (S-01/G5), teléfono declarado en G7, y confirmar bases legales/tiempos de conservación con el cliente.

**¿Hay vulnerabilidades en dependencias?**  
Al 2026-12-14: **0** en NuGet y **0** en npm (`web` y `landing`). El paquete 1.1.0 histórico tenía un aviso de `Microsoft.Bcl.Cryptography` que no está en 1.2.0. Falta automatizar el escaneo periódico (S-16).

**¿Qué pruebas respaldan esto?**  
447 integración, 84 unitarias, 2 contrato, 55 e2e Chromium; suites específicas de aislamiento, RLS, portal, salud, cabeceras, datos sensibles, MFA, OIDC, login y sesión; cobertura 81.5 %/80.4 % con ratchet en CI; e2e con axe y flujos de portal/MFA/OIDC real. No hay pentest externo.

**¿Qué queda pendiente del roadmap?**  
Certificado de performance en un host físico 4/8 si un cliente lo exige; el alta elevada de servicios Windows quedó cerrada el 2026-12-15 (T-145, 17.9 s). El resto de la ola y V2 está cerrado.

---

## 8. Plan de acción priorizado

### P0 — antes de datos de clientes reales o de exponer el servicio

| # | Acción | Hallazgo | Criterio de aceptación |
| :--- | :--- | :--- | :--- |
| 1 | Separar credencial de owner del runtime (migración one-shot/instalador; servicio solo con `cantera_app`; archivo/gestor protegido) | S-03 | `appsettings` del servicio no contiene `Owner`; la API arranca sin él; migración y provisión funcionan en el instalador; prueba de arranque negativo |
| 2 | Rechazar claves/credenciales conocidas en Producción; Compose con secretos obligatorios; quitar defaults de instaladores | S-04 | Arranque con clave de repo falla; `docker compose` sin secretos falla; paquete no contiene `appsettings.Development.json` |
| 3 | Cifrar archivos en reposo y backups, o corregir `SECURITY.md` y exigir disco/backup cifrado formalmente | S-01, G5 | Archivo en disco sin texto plano; backup cifrado o requisito contractual auditado |
| 4 | Cifrar/proteger datos de salud y PII sensible en BD (o decisión formal de riesgo con cifrado de disco verificado) | S-02, G7 | Columna/archivo sin texto plano o excepción firmada; exportaciones protegidas |
| 5 | Verificar vigencia de familia en access tokens y de identidad en portal | S-06 | Logout/reset/reissue cortan el acceso en la siguiente petición; pruebas |
| 6 | Endurecer ciclo de contraseña (cambio propio, `MustChangePassword`, longitud máxima) | S-08 | Usuario temporal debe cambiarla; reset revoca refresh y access; prueba |

### P1 — antes de hosted o de clientes con requisitos de seguridad

| # | Acción | Hallazgo |
| :--- | :--- | :--- |
| 7 | Hash de CURP con pepper/HMAC o Argon2id y migración versionada | S-05 |
| 8 | MFA de un solo uso: `lastStep`/jti del challenge; pruebas de replay | S-07 |
| 9 | OIDC: HTTPS obligatorio, bloqueo de IPs privadas/metadata, sin redirecciones, issuer validado | S-09 |
| 10 | Append-only de salud sin GUC de bypass; purga solo por función/rol privilegiado | S-10 |
| 11 | Rate limit/concurrencia en endpoints autenticados; ajustar pool/`max_connections`; monitorear 53300 | S-11 |
| 12 | MIME detectado por bytes en documentos y descarga forzada; prueba de Content-Type | S-12 |
| 13 | Job periódico de vulnerabilidades NuGet/npm en CI + alertas | S-16 |
| 14 | Revisar y actualizar `SECURITY.md` (S-01/S-02/S-03) y NFR-4.2 | S-17 |

### P2 — endurecimiento

- CSP sin `unsafe-inline` en estilos (S-13).
- Ticket OIDC/portal fuera de query string (S-14, corregido: fragmento y borrado de la barra con compatibilidad legacy).
- WAF/bot en hosted (G8); G1 (antivirus opcional), G3 (doble control) y G4 (digest diario firmado) cerrados.
- Validar `DataProtection` en producción (S-15).
- Certificado físico 4/8; alta de servicios Windows cerrada (T-145, ensayo elevado del 2026-12-15 en 17.9 s).

---

## 9. Seguimiento y verificación

- **CI actual:** build `warnaserror`, unit/contract, integración por lotes con cobertura y ratchet, docs gates, anti-slop, e2e. Añadir S-16 y las pruebas nuevas de cada corrección.
- **Métricas de seguridad sugeridas:** intentos fallidos/bloqueos por cuenta, 429 por ruta, errores 5xx/53300, latencia p95 de endpoints críticos, tamaño de backups, tiempo de retención/borrado, accesos a salud y exportaciones.
- **Operación:** revisar `KnownProxies`/proxy (IP real en rate limit/auditoría), `AllowedHosts`, certificado y backups cifrados; rotar `Auth:SigningKey`/`Secrets:Key` con procedimiento y probar restauración.
- **Próxima revisión:** tras implementar P0 y P1, repetir este análisis con pruebas de penetración externas si el cliente lo exige, y actualizar `docs/SECURITY.md`, `docs/OPERATIONS.md` y este informe.

---

## 10. Conclusión

Cantera demuestra un diseño de seguridad maduro y verificado por pruebas para su núcleo (aislamiento, autenticación, autorización, auditoría y validación de entradas). El mayor riesgo actual no es un bypass de autenticación, sino la **protección de datos y secretos en reposo y en el host de instalación**: archivos y salud/PII sin cifrado efectivo, backups sin cifrado, credencial de owner legible por el servicio y claves de desarrollo aceptadas si se despliega sin cuidado. Cerrar los seis P0 y los P1 principales permite sostener el discurso de “RLS real y datos protegidos”; sin ellos, la capa de aislamiento y las promesas de `SECURITY.md` quedan por debajo de lo que el producto aparenta.
