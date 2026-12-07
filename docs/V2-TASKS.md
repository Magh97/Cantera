# Plan V2 — Paridad funcional

**Estado:** `2.1.0` cerrada el 2026-12-07 con 22 tareas.

**Progreso:** V2-001 a V2-130 cerradas. 2.0.1 a 2.1.0 completas. 2.2.0 desglosada en 6 tareas; empieza V2-131, Firefox.

**Relacionados:** [`V2.md`](V2.md) · [`TASKS.md`](TASKS.md) · [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`SCHEMA.md`](SCHEMA.md) · [`API.md`](API.md)

---

## 1. Criterios del plan

- **No es un clon 1 a 1.** Se igualan capacidades, no implementaciones.
- **Corporativo primero, agencia después.** La agencia reutiliza el núcleo y agrega organizaciones cliente, usuarios, envíos y colocaciones.
- **Una organización es una entidad de negocio.** Corporativo tiene una interna; agencia tiene varias cliente. El tenant sigue siendo la instalación.
- **El import es por organización.** `Unidades`, `Puestos`, `Empleados` y `Accesos`; solo `Accesos` crea o invita usuarios.
- **El portal es del candidato, no del usuario.** GUID + CURP, sesión de 12 h, solo su expediente.
- **Los finalistas son un estado, no una etapa nueva.** Propuesto → confirmado por cliente/solicitante → validado por RH/agencia → oferta → contratado.
- **Notificaciones in-app para todo; correo para alta señal.** Sin móvil.
- **Tiempos desde eventos, no desde filas mutables.** `process_event` + `audit_log`, calendario hábil por organización.
- **Reportes primero; Excel es una salida.** No hay exportador genérico por módulo.
- **Fuera:** eNova, Tress, SSO, móvil, Blob, XLSX genérico y plantilla presupuestal separada.

**Escala:** 1 h = 1 punto, 3 h = 2 puntos, 8 h = 3 puntos; techo de 8 h por tarea. Los puntos son techo; la estimación fina se hace al abrir cada release.

## 2. Releases

| Release | Tema | Alcance | Puntos | Depende de | Criterio de salida |
| :--- | :--- | :--- | ---: | :--- | :--- |
| **2.0.1** | Fundación | Organización, membresía, alcance por organización, import, encargados, rol Gerente de RH y asignación de reclutadores | 29 | 1.2.0 | Una empresa corporativa importa su estructura y accesos, asigna solicitudes y un usuario de otra organización no ve nada |
| **2.0.2** | Portal y expediente | Acceso GUID+CURP, datos personales, foto, documentos, revisión de RH, progreso | 50 | 2.0.1 | Un candidato completa su expediente y RH aprueba o rechaza cada documento |
| **2.0.3** | Salud | Cuestionario de salud, reglas, procedimientos por atender, bitácora, tablero y exportación | 35 | 2.0.2 | RH ve respuestas, atiende procedimientos y el acceso queda registrado |
| **2.0.4** | Solicitudes y aprobación | Tipos temporal, extensión y baja; envío programado; aprobadores fijos; autoaprobación; cadena multinivel | 40 | 2.0.1 | Una solicitud temporal y una baja recorren su cadena y se envían en la fecha elegida |
| **2.0.5** | Entrevistas y finalista | Etapas por perfil, evaluador por jerarquía, negociación de fecha, propuesta/confirmación/validación del finalista | 40 | 2.0.2, 2.0.4 | El solicitante propone, el cliente confirma y RH valida antes de la oferta |
| **2.0.6** | Contrato y ciclo | Plantillas de contrato, cita de firma, estado en portal, temporales con vigencia y bajas cancelables/reprogramables | 40 | 2.0.4 | El contrato se registra desde una cita y un temporal se cierra solo al vencer |
| **2.0.7** | Notificaciones | Centro in-app, catálogo de eventos, correo de alta señal, enlaces y retención | 20 | 2.0.1, 2.0.5 | Cada evento llega a su destinatario en la app y el correo sale cuando toca |
| **2.0.8** | Tiempos y reportes | `process_event`, calendario hábil, métricas, dashboards por rol, exportación y backfill | 55 | 2.0.1, 2.0.4, 2.0.5 | El Gerente de RH ve respuesta, aging, etapa, time-to-fill y SLA por reclutador |
| **2.1.0** | Agencia | Organizaciones cliente, usuarios cliente, envíos, feedback, colocaciones, honorarios y reportes por cliente | 65 | 2.0.1, 2.0.2, 2.0.8 | Dos clientes comparten bolsa sin verse entre sí y la agencia ve colocaciones y honorarios |
| **2.2.0** | Pulido | Navegadores, accesibilidad y performance de los tableros nuevos | 15 | 2.0.8, 2.1.0 | Chromium, Chrome, Firefox y WebKit pasan; axe sin hallazgos graves |

**Total indicativo:** ~389 puntos, ±15%. La suma es techo; el cierre de cada release corrige el siguiente.

## 3. Dependencias y orden

```
2.0.1 Fundación
  ├── 2.0.2 Portal y expediente
  │     ├── 2.0.3 Salud
  │     └── 2.0.5 Entrevistas y finalista
  ├── 2.0.4 Solicitudes y aprobación
  │     └── 2.0.6 Contrato y ciclo
  ├── 2.0.7 Notificaciones
  └── 2.0.8 Tiempos y reportes
        └── 2.1.0 Agencia
              └── 2.2.0 Pulido
```

La fundación no es opcional: sin organización, alcance y membresía, el modo agencia no existe. El portal y el import pueden ir en paralelo si hay dos frentes.

## 4. 2.0.1 — Fundación, desglosada

**Criterio de done:** una organización corporativa importa unidades, puestos, empleados y accesos; el Gerente de RH asigna una solicitud a un reclutador; el reclutador la ve; el usuario de otra organización no ve nada; todo queda auditado.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-001 | Crear la entidad organización | Tabla `organization` con tipo `internal`/`client`, padre, datos legales y activo; migración y RLS por tenant | 8 | 3 | 1.2.0 | La migración aplica desde cero; dos organizaciones del mismo tenant no comparten filas |
| V2-002 | Membresía y alcance | `organization_membership` usuario-organización-rol; el personal de agencia puede tener varias; el cliente solo una; filtros por alcance | 8 | 3 | V2-001 | Un usuario de la organización A no lee ni escribe en B; el de agencia ve sus asignadas |
| V2-003 | Unidad con encargado y tipo | `org_unit` gana organización, tipo y `manager_employee_id`; el árbol muestra encargado, puestos y titulares | 8 | 3 | V2-001 | El encargado se asigna, se reemplaza y queda en auditoría; el árbol sigue funcionando |
| V2-004 | Import de estructura | Libro Excel por organización con `Unidades`, `Puestos`, `Empleados`; dry-run, validaciones, upsert y aplicación atómica | 8 | 3 | V2-003 | Un archivo con una fila mala no aplica nada; el reporte dice fila y motivo |
| V2-005 | Import de accesos | Hoja `Accesos`: correo, rol, unidad y activo; invita por correo, no importa contraseñas | 4 | 2 | V2-002, V2-004 | Un acceso nuevo recibe invitación; un correo repetido no duplica usuario |
| V2-006 | Rol Gerente de RH | Rol fijo `rh_manager`; permisos de asignar, reasignar, ver carga y tiempos del equipo | 8 | 3 | V2-002 | Solo el Gerente de RH, Dirección o Admin asignan; el reclutador no |
| V2-007 | Asignación de solicitudes | Asignación posterior a la aprobación, un responsable principal y colaboradores opcionales; reasignación con motivo; notificación y auditoría | 8 | 3 | V2-006 | La vacante hereda al reclutador; la reasignación deja historial y avisa a ambos |
| V2-008 | Cola y carga del equipo | Cola de solicitudes sin asignar, carga por reclutador, aging y vencidas; filtros por organización | 8 | 3 | V2-007 | El Gerente ve quién tiene qué y qué está vencido; el reclutador ve solo lo suyo |
| V2-009 | Aislamiento por organización | Pruebas de lectura y escritura entre dos organizaciones, incluidas vacantes, postulaciones y reportes | 8 | 3 | V2-002 | La prueba falla si una consulta cruza organizaciones; el pool no arrastra el alcance |
| V2-010 | Eventos de fundación | `process_event` para organización, import, asignación y reasignación; escritura en la misma transacción que la auditoría | 6 | 3 | V2-007 | La línea de tiempo reconstruye quién asignó, cuándo y por qué |

**Totales 2.0.1:** 74 h · 29 puntos.

## 5. 2.0.2 — Portal y expediente, desglosada

**Criterio de done:** un candidato entra con su GUID y su CURP, completa datos personales, foto y documentos desde el portal, ve su progreso y el siguiente paso; RH aprueba o rechaza cada documento con motivo; un documento obligatorio rechazado o pendiente bloquea el contrato.

**Decisiones tomadas al abrir 2.0.2:**

- **Acceso:** GUID público + CURP. La CURP se guarda con hash para verificar y cifrada para RH; nunca se muestra completa fuera del expediente autorizado y nunca viaja en el correo.
- **Sesión:** token propio del portal, 12 horas, audience separada. No es una cuenta de usuario y no alcanza rutas internas; el token interno tampoco abre el portal.
- **Documentos obligatorios:** el checklist de la plantilla de la postulación activa; si el candidato no tiene postulación, los seis tipos builtin salvo `otro`.
- **Foto:** una vigente por candidato; el reemplazo deja el archivo anterior en `stored_file` sin enlace.
- **Progreso:** datos, foto y documentos cuentan en 2.0.2; salud se muestra como pendiente de 2.0.3 y cita/contrato como pendiente de 2.0.6, sin bloquear el expediente.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-011 | Perfil del candidato | Tabla `candidate_profile` uno a uno con `candidate`: CURP, NSS, fecha de nacimiento, dirección y contacto de emergencia; CURP y NSS cifrados; validación de formato y edad; migración y RLS | 8 | 3 | V2-010 | Un candidato sin perfil lo crea; un segundo perfil no se inserta; una CURP inválida se rechaza con su campo |
| V2-012 | Identidad del portal | `candidate_portal_identity` con `access_id` público, hash y cifrado de CURP, vencimiento, intentos, bloqueo y último acceso; único por candidato; migración y RLS | 8 | 3 | V2-011 | El acceso se genera al alta o a mano; el hash verifica la CURP y solo RH descifra el valor |
| V2-013 | Sesión separada del portal | Esquema de autenticación propio con audience `candidate-portal`, token de 12 h, sin cuenta de usuario ni roles internos; el guard del portal y el interno se rechazan entre sí | 8 | 3 | V2-012 | Un token de portal no abre `/api/v1/requests`; un token interno no abre `/api/v1/portal/...`; a las 12 h responde `UNAUTHORIZED` |
| V2-014 | Acceso GUID + CURP | `POST /portal/auth` anónimo y con rate limit: compara hash en tiempo constante, responde igual para acceso o CURP inválidos, bloquea a los 5 intentos por 15 min y emite el token de 12 h | 8 | 3 | V2-013 | No se enumera la existencia del acceso; el bloqueo vence solo; un acceso expirado responde 401 |
| V2-015 | Lectura y edición del expediente | `GET` y `PUT /portal/record`: solo el candidato del token; datos, foto, documentos, progreso y siguiente paso; edición validada y auditada; cada sección completada deja evento en la misma transacción | 8 | 3 | V2-011, V2-014 | El candidato A no lee ni edita a B; guardar una sección mueve el progreso; un bloqueado o anonimizado no entra |
| V2-016 | Foto del candidato | Carga y reemplazo de foto por portal o RH: valida MIME real, tamaño máximo de 5 MB y decodificación de imagen; guarda en `stored_file` y enlaza la vigente | 4 | 2 | V2-015 | Un ejecutable o un archivo de 6 MB se rechaza; reemplazar deja una sola foto vigente; el candidato solo toca la suya |
| V2-017 | Documentos del expediente | Tabla `candidate_document`: candidato, tipo, archivo, estado (`pending`, `approved`, `rejected`), motivo, revisor, fechas y versión; un vigente por tipo; obligatorios desde la plantilla de la postulación activa | 8 | 3 | V2-011 | El checklist coincide con la plantilla; un tipo nuevo reemplaza la versión anterior y conserva historial |
| V2-018 | Carga de documentos | `POST /portal/documents` multipart: tipo y archivo con MIME real, tamaño máximo de 15 MB y tipos permitidos; deduplica por hash; crea versión pendiente; RH puede subir por el candidato | 8 | 3 | V2-014, V2-017 | Un tipo no solicitado se rechaza; el mismo archivo dos veces no duplica bytes; un aprobado no se sobrescribe sin motivo |
| V2-019 | Revisión de documentos por RH | `GET /candidates/{id}/documents` y `POST /candidates/{id}/documents/{docId}/review` con aprobar o rechazar y motivo; solo RH y Admin; auditoría y evento `document.reviewed` | 8 | 3 | V2-018 | Aprobar y rechazar cambian el estado; rechazar sin motivo falla; el candidato lee el motivo en el portal |
| V2-020 | Bloqueo por documento faltante | Regla compartida: finalista y contrato exigen todos los obligatorios aprobados; `CANDIDATE_DOCUMENTS_INCOMPLETE` con la lista; se aplica al contrato y deja el gancho para 2.0.5 | 6 | 3 | V2-019 | Con un obligatorio pendiente o rechazado el contrato se rechaza y nombra el tipo; con todo aprobado continúa |
| V2-021 | Enlace de acceso por correo | Genera el GUID y el enlace `https://host/portal?acceso=...`, correo con instrucciones sin CURP, reenvío y reexpedición con vencimiento nuevo; sin SMTP el enlace queda en la respuesta de RH | 4 | 2 | V2-014 | El correo no contiene la CURP; reexpedir invalida el enlace anterior; RH copia el enlace |
| V2-022 | Pantalla de acceso al portal | Ruta pública `/portal` fuera del shell: formulario de acceso y CURP, errores uniformes, aviso de bloqueo, token de 12 h y redirección al expediente; sin rail ni zonas internas | 4 | 2 | V2-014 | Un acceso inválido no dice qué dato falló; recargar conserva la sesión hasta vencer; no aparece el menú interno |
| V2-023 | Expediente en el portal | Pantalla con datos personales, foto, documentos con estado y motivo, progreso y siguiente paso; español de México, móvil primero; salud y cita/contrato se muestran pendientes por release | 8 | 3 | V2-015, V2-016, V2-018, V2-022 | El candidato completa datos y foto, sube documentos y ve qué falta; ningún control interno aparece |
| V2-024 | Expediente en RH | Pestaña Expediente en el detalle del candidato: perfil, foto, checklist con aprobar o rechazar y motivo, progreso y reenvío de acceso; CURP enmascarada | 8 | 3 | V2-019, V2-021 | RH revisa cada documento desde la ficha; el estado coincide con el portal; reenviar acceso muestra el enlace |
| V2-025 | Cifrado y acceso a datos sensibles | Cifrado de CURP y NSS con clave de configuración, hash de CURP para verificar, descifrado solo en el caso de uso de RH; logs y respuestas enmascaran; rotación documentada | 8 | 3 | V2-011, V2-012 | La base no guarda CURP en claro; el portal nunca recibe la CURP guardada; RH la ve solo en el expediente autorizado |
| V2-026 | Seguridad del portal y pruebas | Rate limit de `/portal/auth`, sin enumeración, cabeceras, CURP fuera de logs, token de portal sin acceso interno, aislamiento entre tenants, expiración; e2e del flujo completo en Chromium y Chrome | 8 | 3 | V2-014, V2-019, V2-025 | La suite cubre acceso, bloqueo, expiración, aislamiento y revisión; el e2e del portal pasa en ambos navegadores |
| V2-027 | Progreso y siguiente paso | Cálculo único por secciones (datos, foto, documentos, salud, cita/contrato) con porcentaje y siguiente paso; `GET /portal/progress` y el mismo cálculo en RH; salud y contrato se marcan pendientes por release | 6 | 3 | V2-015, V2-016, V2-018 | Portal y RH muestran el mismo porcentaje; completar una sección mueve el siguiente paso; un documento sin aprobar no infla el progreso |
| V2-028 | Aviso al candidato por revisión | Correo cuando un documento se aprueba o rechaza y cuando falta uno obligatorio, con enlace al portal y sin datos sensibles; plantilla en español; registro en la cola o el log de notificaciones | 4 | 2 | V2-019, V2-021 | Aprobar y rechazar disparan el correo; el enlace abre el expediente; sin SMTP queda en la cola y RH ve el estado |

**Totales 2.0.2:** 124 h · 50 puntos.

## 6. 2.0.3 — Salud, desglosada

**Criterio de done:** un candidato contesta su cuestionario de salud, las reglas por respuesta abren procedimientos que RH atiende, RH ve el tablero y exporta respuestas; solo RH y Administración leen salud y cada lectura queda registrada.

**Decisiones tomadas al abrir 2.0.3:**

- **Cuestionario versionado:** una versión publicada no se edita; un cambio crea la siguiente y las respuestas quedan atadas a la versión que contestaron.
- **Reglas iniciales:** alergia, Infonavit y Fonacot, editables; cada regla puede abrir un procedimiento con prioridad y una alerta.
- **Acceso:** solo RH y Administración leen respuestas y procedimientos. El candidato ve y contesta su propio cuestionario; no ve reglas, alertas ni procedimientos internos.
- **Lectura registrada:** cada consulta de salud deja actor, candidato, motivo y hora en la bitácora.
- **Borrador y envío:** el candidato guarda borrador; el envío cierra la captura salvo que RH la reabra.
- **Exportación:** Excel con los mismos filtros del tablero; el archivo también deja auditoría.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-029 | Modelo de salud | Tablas `health_question`, `health_option`, `health_answer`, `health_condition`, `health_rule`, `health_procedure`, `health_procedure_log` y `health_access_log`; versión del cuestionario, RLS y migración | 8 | 3 | V2-028 | La migración aplica; una respuesta por candidato, pregunta y versión; una regla solo referencia opciones existentes |
| V2-030 | Editor del cuestionario | CRUD de preguntas, opciones, orden, activo y versión; publicar una versión y retirar otra; solo RH y Admin | 8 | 3 | V2-029 | Una versión publicada no se edita; publicar la siguiente conserva las respuestas de la anterior |
| V2-031 | Reglas por respuesta | Reglas alergia, Infonavit y Fonacot sembradas y editables; cada regla abre un procedimiento con prioridad y alerta; vista previa y auditoría | 8 | 3 | V2-029 | Una respuesta que coincide abre el procedimiento; editar la regla cambia el resultado de la siguiente respuesta |
| V2-032 | Condiciones y subpreguntas | Árbol de condiciones sobre respuestas; visibilidad y obligatoriedad calculadas en el servidor; validación del envío | 8 | 3 | V2-029 | Una subpregunta aparece solo con su respuesta padre; una respuesta obligatoria oculta no bloquea el envío |
| V2-033 | Expediente de salud | `GET` y `PUT /portal/health`: borrador y envío del candidato del token; respuestas, progreso de la sección y estado; RH lee el mismo expediente | 8 | 3 | V2-032 | El candidato guarda borrador y envía; RH ve respuestas y estado; un bloqueado no entra |
| V2-034 | Procedimientos por atender | Procedimientos abiertos por regla: estado pendiente o atendido, prioridad, notas, responsable y bitácora de atención; endpoint RH | 8 | 3 | V2-031, V2-033 | Una respuesta que coincide abre un procedimiento; atenderlo deja nota y hora; el pendiente aparece en la cola |
| V2-035 | Bitácora de accesos | Cada lectura de salud registra actor, candidato, motivo y hora; solo RH y Admin; la bitácora no se edita | 4 | 2 | V2-033 | Una lectura deja una fila; el candidato y los demás roles no ven la bitácora |
| V2-036 | Tablero de salud | Progreso por candidato, filtros por estado y regla, indicadores y distribución por pregunta; consulta única | 8 | 3 | V2-033, V2-034 | El tablero cuadra con las respuestas y los procedimientos; cada filtro cambia las cifras |
| V2-037 | Exportación de salud | Excel de respuestas y procedimientos con los filtros del tablero; auditoría del archivo | 6 | 3 | V2-033, V2-034 | El archivo trae las mismas filas que el tablero; exportar deja auditoría |
| V2-038 | Cuestionario en el portal | Sección Salud en el expediente del portal: preguntas, condiciones, borrador, envío, progreso y aviso de solo lectura tras enviar; español y móvil primero | 8 | 3 | V2-033 | El candidato contesta y envía; la salud ya cuenta en el progreso; al reenviar no puede editar sin reapertura |
| V2-039 | Salud en RH | Pestaña Salud en el candidato: respuestas, procedimientos, atención con nota y bitácora; enlace al tablero y exportación | 8 | 3 | V2-034, V2-036 | RH atiende un procedimiento desde la ficha; la bitácora muestra la lectura; el tablero y el candidato coinciden |
| V2-040 | Pruebas y seguridad de salud | Restricciones por rol, aislamiento entre tenants, bitácora de lectura, borrador/envío, reglas y e2e del flujo de salud en Chromium y Chrome | 6 | 3 | V2-038, V2-039 | Un rol sin permiso recibe 403; otro tenant no lee; el e2e contesta, abre procedimiento y lo atiende |

**Totales 2.0.3:** 88 h · 35 puntos.

## 7. 2.0.4 - Solicitudes y aprobación, desglosada

**Criterio de done:** una solicitud temporal y una baja recorren su cadena y se envían en la fecha elegida.

**Decisiones tomadas al abrir 2.0.4:**

- **Tipos:** a `nuevo` y `reemplazo` se suman `temporal` (vigencia con inicio y fin), `extensión` (prorroga un temporal aprobado y nombra la nueva fecha fin) y `baja` (empleado y fecha efectiva, con el tipo de baja que ya existe). Solo nuevo, reemplazo y temporal crean vacante.
- **Cadena:** el encargado directo sigue siendo el nivel 1 cuando existe; los aprobadores fijos de la unidad, luego los de la organización y luego los del tenant ocupan los niveles siguientes; Dirección cierra. Sin configuración se conserva la cadena de dos niveles.
- **Autoaprobación:** un nivel sin persona —encargado ausente o aprobador fijo inactivo— se registra como aprobado automático con actor sistema y base `automatic`, no aparece en la bandeja y la cadena continúa; nunca deja la solicitud detenida.
- **Envío programado:** la solicitud sigue en borrador con `scheduled_at`; el job la envía en la fecha elegida y solo entonces nace el nivel 1. Cancelar la programación la devuelve a borrador simple. "Al final del día" es 18:00 de la organización.
- **Aprobadores fijos:** cuentas con rol Aprobador, administradas por RH y Administración, una por nivel y ámbito (unidad u organización), sin duplicar nivel.
- **Baja:** la baja aprobada usa la regla de baja del empleado (tipo y fecha) y no crea vacante; el empleado queda inactivo con su fecha de salida.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-041 | Modelo de solicitudes V2 | Tipos temporal, extensión y baja; fechas del temporal, solicitud extendida, empleado de la baja y fecha efectiva; programación (`scheduled_at`, `sent_at`); tabla `request_approver` por unidad u organización; RLS y migración | 8 | 3 | V2-010 | La migración aplica; cada tipo guarda sus campos y un aprobador fijo solo apunta a cuentas del tenant |
| V2-042 | Reglas por tipo de solicitud | Validación de temporal, extensión y baja; la extensión exige un temporal aprobado y una fecha mayor; la baja exige empleado activo y fecha; extensión y baja no se convierten en vacante | 8 | 3 | V2-041 | Un temporal exige fin posterior al inicio; la extensión y la baja inválidas se rechazan; nuevo y reemplazo siguen igual |
| V2-043 | Cadena de aprobación configurable | Cadena multinivel: encargado, aprobadores fijos por unidad, organización y tenant, y Dirección; el último nivel aprueba; la decisión fuera de orden responde 409; la ronda conserva sus aprobaciones | 8 | 3 | V2-041 | Tres niveles deciden en orden y el último aprueba; adelantar un nivel responde 409; sin configuración se conservan los dos niveles |
| V2-044 | Autoaprobación sin encargado | Un nivel sin persona se registra como automático con actor sistema y base `automatic`; la cadena sigue y la bandeja no lo ofrece | 6 | 3 | V2-043 | Un nivel vacante queda automático y no detiene la solicitud; la bitácora lo muestra como sistema |
| V2-045 | Aprobadores fijos, API | `GET`, `POST`, `PATCH` y `DELETE` de aprobadores por unidad u organización; solo RH y Administración; una cuenta sin rol Aprobador o un nivel duplicado responde 422; auditoría | 8 | 3 | V2-041 | RH lista, crea, edita y desactiva aprobadores; Reclutador recibe 403; el duplicado y la cuenta sin rol se rechazan |
| V2-046 | Aprobadores fijos, pantalla | Catálogo de aprobadores por ámbito en Catálogos: unidad u organización, nivel y cuenta; activar y desactivar; español y teclado | 4 | 2 | V2-045 | Agregar o desactivar un aprobador cambia la cadena de la siguiente solicitud |
| V2-047 | Envío programado, API | Enviar ahora o con `sendAt`: la solicitud queda en borrador programada; fecha pasada responde 422; cancelar la programación la devuelve a borrador; auditoría y evento | 8 | 3 | V2-041 | Programar deja la solicitud en borrador con fecha; una programada no se decide; cancelar la deja lista para editar |
| V2-048 | Job de envío programado | Job del worker con lock: las programadas vencidas pasan a `pending_approval` una sola vez, dejan evento y notifican al nivel 1; las futuras no se tocan | 6 | 3 | V2-047 | Con el reloj de prueba, la vencida se envía una vez y la futura sigue programada; el job registra su corrida |
| V2-049 | Programación en la pantalla | El borrador ofrece enviar ahora, elegir fecha y hora o "al final del día" (18:00); la solicitud programada muestra su fecha y se cancela antes del envío | 6 | 3 | V2-047 | La fecha elegida se ve en el detalle; cancelar devuelve el borrador; el envío ahora no pide fecha |
| V2-050 | Asistente por tipo | El asistente pide solo lo que el tipo necesita: vigencia del temporal, solicitud y nueva fecha de la extensión, empleado y fecha de la baja; errores en español por campo | 8 | 3 | V2-042 | Cada uno de los cinco tipos se crea con sus campos y sin los ajenos; los errores señalan el campo |
| V2-051 | Bandeja y detalle multinivel | La bandeja muestra el nivel pendiente y a quién espera; el detalle pinta los campos del tipo, la cadena completa y la programación; cada nivel decide desde la bandeja | 8 | 3 | V2-043, V2-050 | La bandeja y el detalle coinciden en nivel y estado; una solicitud de tres niveles se aprueba desde la bandeja |
| V2-052 | Baja aprobada | La baja aprobada marca al empleado como inactivo con su fecha y tipo, sin crear vacante; repetir la aprobación no duplica el efecto | 6 | 3 | V2-042, V2-051 | El empleado queda inactivo con su fecha; la baja no crea vacante; el segundo intento no cambia nada |
| V2-053 | Notificaciones de la cadena | Cada nivel recibe su aviso al enviarse y cada decisión avisa al siguiente; el envío programado avisa cuando el job dispara; sin SMTP el aviso queda en la cola | 4 | 2 | V2-043, V2-047 | El nivel 1 recibe el aviso del envío; aprobar avisa al siguiente; el programado avisa en su fecha |
| V2-054 | Pruebas y e2e de solicitudes | Restricciones por rol, aislamiento entre tenants, cadena, autoaprobación y programación; e2e de un temporal programado y una baja que recorren su cadena en Chromium y Chrome | 6 | 3 | V2-044, V2-046, V2-048, V2-049, V2-051, V2-052, V2-053 | Un rol sin permiso recibe 403; otro tenant no lee; el e2e envía en la fecha elegida y la baja deja al empleado inactivo |

**Totales 2.0.4:** 94 h · 40 puntos.

## 8. 2.0.5 - Entrevistas y finalista, desglosada

**Criterio de done:** el solicitante propone, el cliente confirma y RH valida antes de la oferta.

**Decisiones tomadas al abrir 2.0.5:**

- **Etapas por perfil:** cada perfil de puesto (plantilla) declara sus etapas de entrevista con nombre, orden y obligatoriedad; sin configuración se usan las etapas globales actuales.
- **Evaluador por jerarquía:** el evaluador de una etapa es el encargado de la posición o su superior inmediato, resuelto por la línea de mando; una etapa puede declarar el nivel de jerarquía que la evalúa. El panel manual queda como excepción auditada.
- **Negociación de fechas:** RH propone fecha y hora; el solicitante acepta, rechaza con motivo o propone otra. Cada propuesta es una fila; la entrevista queda confirmada solo con una aceptación.
- **Resultado por etapa:** cada etapa registra aprobado o rechazado con nota; la entrevista no avanza con una etapa pendiente, y la agenda del evaluador lista sus entrevistas pendientes.
- **Finalista:** propuesto por el solicitante o el cliente, confirmado por el mismo actor, validado por RH (o la agencia en modo agencia) y rechazado con motivo devuelve la postulación a la etapa anterior. Contratado lo marca el contrato de 2.0.6.
- **Lista de validación:** identidad y datos, documentos obligatorios, filtro, retroalimentación de entrevistas, banda salarial, referencias, cuestionario de salud, fecha de inicio y tipo de contrato; cada punto declara listo o bloqueado con su motivo.
- **Notificaciones:** la propuesta de fecha avisa al solicitante, la aceptación o el rechazo avisan a RH, y el finalista avisa al confirmar y al validar.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-055 | Etapas por perfil | Tabla `interview_stage` por plantilla con nombre, orden y obligatoriedad; CRUD de RH/Admin; sin configuración se usan las etapas globales | 8 | 3 | V2-054 | Una plantilla con etapas propias las ofrece en la entrevista; sin etapas propias usa las globales |
| V2-056 | Evaluador por jerarquía | Resolución del evaluador por la línea de mando y nivel declarado en la etapa; el panel manual queda como excepción auditada | 8 | 3 | V2-055 | La entrevista propone al encargado correcto; un panel manual fuera de la jerarquía queda auditado |
| V2-057 | Negociación de fechas, API | `interview_proposal`: proponer, aceptar, rechazar con motivo y reproponer; una sola propuesta vigente; avisos a la cola | 8 | 3 | V2-056 | Aceptar confirma la entrevista; rechazar exige motivo; reproponer reemplaza la vigente |
| V2-058 | Negociación de fechas, pantalla | La agenda muestra la propuesta vigente y permite aceptar, rechazar o proponer otra fecha; español y móvil primero | 6 | 3 | V2-057 | El solicitante acepta o rechaza desde la agenda y RH ve la respuesta |
| V2-059 | Resultado por etapa | Resultado aprobado o rechazado con nota por etapa; la entrevista no avanza con una etapa pendiente; pendientes por evaluador | 8 | 3 | V2-057 | Una etapa pendiente bloquea el avance; la agenda del evaluador lista sus pendientes |
| V2-060 | Estados del finalista | `finalist` con propuesto, confirmado, validado, rechazado y contratado; transiciones por actor y motivo obligatorio al rechazar | 8 | 3 | V2-054 | Proponer, confirmar y validar cambian el estado; un actor sin permiso recibe 403 |
| V2-061 | Lista de validación del finalista | Los nueve puntos con listo o bloqueado y su motivo; reutiliza documentos, salud, filtro y retroalimentación; valida solo con todo listo | 8 | 3 | V2-060 | Un documento pendiente bloquea la validación y nombra el punto; con todo listo valida |
| V2-062 | Finalista en la comparación | La pantalla de finalistas propone y muestra el estado; el rechazo devuelve la postulación a la etapa anterior con motivo | 8 | 3 | V2-060 | RH propone desde la comparación; rechazar regresa la postulación y deja el motivo |
| V2-063 | Confirmación y validación en pantalla | El solicitante o el cliente confirma desde la ficha; RH valida con la lista a la vista; el estado se lee en el portal | 6 | 3 | V2-061, V2-062 | El cliente confirma, RH valida y el portal muestra el estado |
| V2-064 | Agenda del evaluador | Vista de entrevistas pendientes por evaluador con fecha, candidato, etapa y resultado; filtros por día | 6 | 3 | V2-059 | El evaluador ve solo sus pendientes y el día filtra la agenda |
| V2-065 | Reagendar desde la agenda | Reagendar una entrevista confirmada con motivo; la propuesta anterior queda en el historial y se avisa | 4 | 2 | V2-064 | Reagendar deja la nueva fecha vigente y conserva la anterior |
| V2-066 | Rechazo del finalista | El rechazo exige motivo, devuelve la postulación a la etapa anterior y queda en la bitácora | 6 | 3 | V2-061 | Rechazar sin motivo falla; con motivo la postulación regresa y la bitácora lo muestra |
| V2-067 | Notificaciones de entrevista y finalista | Avisos de propuesta, aceptación, rechazo, cambio de fecha, finalista propuesto y validado; cola sin SMTP | 4 | 2 | V2-057, V2-061 | Cada evento deja su aviso en la cola con su destinatario |
| V2-068 | Pruebas y e2e | Roles, aislamiento, transiciones y lista; e2e de una entrevista negociada y un finalista propuesto, confirmado y validado | 6 | 3 | V2-058, V2-059, V2-063, V2-065, V2-066, V2-067 | Un rol sin permiso recibe 403; el e2e recorre la negociación y la validación |

**Totales 2.0.5:** 94 h · 40 puntos.

## 9. 2.0.6 - Contrato y ciclo, desglosada

**Criterio de done:** el contrato se registra desde una cita y un temporal se cierra solo al vencer.

**Decisiones tomadas al abrir 2.0.6:**

- **Plantillas de contrato:** el tenant mantiene un cuerpo por tipo (`permanent`, `temporary`, `internship`, `other`) con nombre único; retirar no borra ni altera los contratos ya registrados.
- **Cita de firma:** una cita vigente por postulación, con fecha y hora, modalidad y lugar; el contrato se registra desde una cita completada el día de la firma. Reagendar conserva la cita anterior en el historial.
- **Contrato:** conserva archivo, hash, fecha de firma, firmante, tipo e inicio; añade la plantilla de referencia y, en temporales, la fecha de término.
- **Temporal con vigencia:** un contrato temporal exige término posterior al inicio; el empleado nace con esa fecha y el trabajador lo cierra el día que vence.
- **Bajas programadas:** la aprobación final de una baja con fecha futura deja al empleado activo con su fecha; el trabajador la ejecuta el día. Antes de esa fecha se puede cancelar o reprogramar con motivo; después, no.
- **Portal:** la sección Cita y contrato muestra la cita, su estado y el contrato registrado; el progreso la marca disponible cuando hay cita.
- **Notificaciones:** cita programada, reprogramada o cancelada; contrato registrado; cierre de temporal; baja cancelada o reprogramada.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-069 | Plantillas de contrato, API | Tabla `contract_template` con nombre único, tipo, cuerpo, activa y autor; CRUD de RH/Admin con auditoría | 8 | 3 | V2-068 | Crear, listar y retirar una plantilla; un nombre repetido responde conflicto |
| V2-070 | Plantillas de contrato, pantalla | Catálogo bajo Catálogos: lista, alta y edición con tipo, cuerpo y activa; español y teclado | 6 | 3 | V2-069 | RH crea y edita una plantilla y la lista muestra su estado |
| V2-071 | Cita de firma, API | Tabla `signing_appointment`: programar, reprogramar y cancelar con motivo; una vigente por postulación; historial | 8 | 3 | V2-069 | Reagendar deja una cita vigente y conserva la anterior; cancelar exige motivo |
| V2-072 | Cita de firma, pantalla | La pantalla de contrato agenda y reagenda la cita, muestra su estado y el historial | 6 | 3 | V2-071 | RH agenda desde el contrato y lee la cita vigente y su historial |
| V2-073 | Registrar el contrato desde la cita | El contrato exige cita completada y plantilla del tipo; guarda plantilla, término y hash | 8 | 3 | V2-072 | Sin cita completada no se registra; con ella el contrato queda con su plantilla y término |
| V2-074 | Contrato en el portal | `GET /portal/contract`: cita vigente, estado, tipo, inicio y término; sección Cita y contrato en el portal | 6 | 3 | V2-071 | El candidato lee su cita y su contrato; el progreso deja de marcarlo pendiente |
| V2-075 | Temporal con vigencia | El contrato temporal exige término posterior al inicio; el empleado nace con esa fecha de baja | 8 | 3 | V2-073 | Un temporal sin término falla; con término el empleado queda con su fecha |
| V2-076 | Cierre automático del temporal | El trabajador cierra el contrato temporal vencido: empleado terminado, puesto liberado y aviso | 8 | 3 | V2-075 | Un temporal vencido queda cerrado el día y su puesto se libera |
| V2-077 | Ejecutar la baja programada | El trabajador termina el empleado el día de una baja aprobada con fecha futura | 6 | 3 | V2-075 | Una baja futura termina al llegar su día; una ya terminada no se toca |
| V2-078 | Cancelar la baja programada | Cancelar una baja aprobada antes de su fecha con motivo, auditoría y aviso | 3 | 2 | V2-077 | Cancelar conserva al empleado activo y deja el motivo; después de la fecha falla |
| V2-079 | Reprogramar la baja | Mover la fecha de una baja aprobada antes de su fecha, con motivo e historial | 8 | 3 | V2-077 | La nueva fecha queda vigente y la anterior en el historial |
| V2-080 | Baja cancelable en pantalla | El detalle de la solicitud permite cancelar o reprogramar la baja vigente con motivo | 6 | 3 | V2-078, V2-079 | RH cancela o mueve la fecha desde la solicitud y el estado se relee |
| V2-081 | Notificaciones del ciclo | Cita, contrato, cierre de temporal y baja cancelada o reprogramada; cola sin SMTP | 3 | 2 | V2-071, V2-076 | Cada evento deja su aviso con destinatario |
| V2-082 | Pruebas y e2e | Roles, aislamiento, vigencia y cita; e2e de cita, contrato y temporal cerrado | 6 | 3 | V2-072, V2-074, V2-076, V2-080, V2-081 | Un rol sin permiso recibe 403; el e2e recorre la cita, el contrato y el cierre |

**Totales 2.0.6:** 90 h · 40 puntos.

## 10. 2.0.7 - Notificaciones, desglosada

**Criterio de done:** cada evento llega a su destinatario en la app y el correo sale cuando toca.

**Decisiones tomadas al abrir 2.0.7:**

- **Centro in-app:** una fila por aviso y cuenta interna; el aviso guarda la clave y el sujeto, y la bandeja muestra la etiqueta y el enlace. Un candidato no tiene cuenta y sigue recibiendo solo su correo y el portal.
- **Catálogo de eventos:** cada evento declara si viaja en la app, por correo o ambos, y si está activo; un evento sin fila usa los valores por defecto, así un evento nuevo nunca se pierde.
- **Alta señal por defecto:** la propuesta de fecha y el finalista propuesto esperan en el centro; su respuesta, la entrevista, la cita, el contrato y la baja también salen por correo.
- **Enlaces:** el aviso de solicitud y de baja abre su solicitud; entrevista abre la agenda; un sujeto sin pantalla se lee sin enlace.
- **Retención:** el trabajador borra los avisos leídos y los correos entregados pasada la ventana (`Notifications:RetentionDays`, 180 días); un correo pendiente no se borra.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-083 | Avisos in-app desde la cola | Tabla `in_app_notification`; el notificador escribe la copia para el usuario destinatario y respeta el catálogo | 8 | 3 | V2-082 | Un evento con destinatario interno deja su aviso; un candidato sin cuenta no |
| V2-084 | API del centro | Listar avisos y no leídos, contar y marcar leído o todos; solo el dueño | 8 | 3 | V2-083 | Otra cuenta no lee ni marca el aviso ajeno; el contador baja |
| V2-085 | Pantalla del centro | Bandeja con etiqueta, grupo, fecha, enlace y marcar leído; indicador de no leídos en la barra | 6 | 3 | V2-084 | La cuenta lee y marca sus avisos; el contador se refleja en la barra |
| V2-086 | Catálogo de eventos | Tabla `notification_event` con canales y activo; listar y editar por RH/Admin; la cola respeta la configuración | 8 | 3 | V2-083 | Apagar el correo de un evento deja solo el aviso; retirarlo lo silencia |
| V2-087 | Alta señal y enlaces | Valores por defecto por evento y enlace al área que lo posee | 6 | 3 | V2-086 | La propuesta y el finalista propuesto quedan en la app; solicitud y baja enlazan su ficha |
| V2-088 | Retención | El trabajador borra avisos leídos y correos entregados fuera de la ventana; pendientes se quedan | 3 | 2 | V2-083 | Un aviso leído viejo se borra; un correo pendiente no |
| V2-089 | Pruebas y e2e | Roles, aislamiento, canales y retención; e2e que abre el centro y marca un aviso | 6 | 3 | V2-085, V2-086, V2-088 | Un rol sin permiso recibe 403; el e2e recorre el centro |

**Totales 2.0.7:** 45 h · 20 puntos.

## 11. 2.0.8 - Tiempos y reportes, desglosada

**Criterio de done:** el Gerente de RH ve respuesta, aging, etapa, time-to-fill y SLA por reclutador.

**Decisiones tomadas al abrir 2.0.8:**

- **Un solo flujo de eventos:** `process_event` es la fuente de los tiempos; cada acción del proceso escribe el suyo en la misma transacción que la cambia, y el backfill reconstruye lo que falte desde `stage_transition`, entrevistas, ofertas, contratos y bajas.
- **Calendario hábil por organización:** sábado y domingo no cuentan; los días feriados se capturan por organización y un calendario ausente usa solo fines de semana. Los SLA y el time-to-fill se miden en días hábiles.
- **Definiciones:** respuesta es la creación de la postulación hasta el primer movimiento o filtro; aging son los días hábiles en la etapa actual; duración de etapa es el promedio y la mediana por etapa; time-to-fill es el envío de la solicitud hasta el contrato; SLA compara la estancia con el objetivo de la etapa.
- **Dashboards por rol:** Gerencia de RH ve la organización y el equipo; el reclutador ve lo suyo; Dirección ve el tenant; un alcance fuera de la membresía no se ve.
- **Exportación:** el mismo cálculo alimenta la pantalla y el XLSX; no hay un exportador por módulo.
- **Rango y filtros:** un periodo `from`/`to`, organización y reclutador; el mismo rango alimenta todas las métricas.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-090 | Eventos del proceso completos | `process_event` en movimiento, filtro, entrevista, oferta, contrato, finalista y baja; misma transacción | 8 | 3 | V2-082 | Cada acción deja su evento; la bitácora y el evento coinciden |
| V2-091 | Calendario hábil, modelo y API | `business_calendar` y `business_holiday` por organización; leer y reemplazar feriados; RH/Admin | 8 | 3 | V2-090 | Un feriado capturado deja de contar; sin calendario solo fines de semana |
| V2-092 | Días hábiles en los cálculos | Una sola función de días hábiles para SLA, aging y time-to-fill | 6 | 3 | V2-091 | Dos fechas con un feriado cuentan un día menos en todas las métricas |
| V2-093 | Métricas de tiempo | Respuesta, aging, duración por etapa y time-to-fill por rango y organización | 8 | 3 | V2-092 | Las cifras cuadran con los eventos y el calendario |
| V2-094 | SLA por etapa y reclutador | Cumplimiento por etapa y por reclutador con el objetivo vigente | 8 | 3 | V2-093 | El SLA por reclutador cambia con el filtro y cuadra con la etapa |
| V2-095 | Dashboard de Gerencia de RH | Respuesta, aging, etapa, time-to-fill y SLA del equipo, con organización y periodo | 8 | 3 | V2-093, V2-094 | Gerencia ve el equipo y el filtro mueve las cifras |
| V2-096 | Dashboard del reclutador | Su carga, respuesta, aging, etapa y SLA en el mismo rango | 6 | 3 | V2-094 | El reclutador ve solo lo suyo y su carga coincide con la asignación |
| V2-097 | Backfill de eventos | Comando que reconstruye los eventos faltantes sin duplicar | 6 | 3 | V2-090 | Una base sin eventos queda completa y repetir el comando no duplica |
| V2-098 | Exportar los dashboards | XLSX con las mismas tablas del periodo y sus filtros | 6 | 3 | V2-095, V2-096 | El archivo repite lo de pantalla y deja auditoría |
| V2-099 | Aging y alertas | Aging por etapa contra el objetivo y avisos de vencidas | 6 | 3 | V2-093 | Una postulación vencida aparece y avisa |
| V2-100 | Respuesta por primera acción | Definición única de respuesta y primer contacto por canal | 6 | 3 | V2-093 | La respuesta usa la primera acción y no la última |
| V2-101 | Filtro por organización | Alcance por membresía en todas las métricas y dashboards | 6 | 3 | V2-095 | Una organización ajena no aparece ni en pantalla ni en export |
| V2-102 | Filtro por reclutador y periodo | Reclutador y rango compartidos por las métricas | 6 | 3 | V2-096 | Cambiar el reclutador o el rango mueve todas las tablas |
| V2-103 | Pruebas de métricas | Respuesta, aging, etapa, time-to-fill y SLA con eventos y calendario | 8 | 3 | V2-093, V2-094 | Cada cifra tiene su prueba y una base vacía no falla |
| V2-104 | Pruebas de calendario | Feriados, fin de semana y calendario ausente | 4 | 2 | V2-092 | Los tres casos cuadran en días hábiles |
| V2-105 | Pruebas de alcance y roles | Gerencia, reclutador, Dirección y organización ajena | 6 | 3 | V2-101 | Un rol sin permiso recibe 403 y el alcance no cruza |
| V2-106 | Export en pruebas | El XLSX repite pantalla y deja auditoría | 6 | 3 | V2-098 | El archivo y la pantalla coinciden |
| V2-107 | Backfill en pruebas | Base sin eventos, comando y repetición | 4 | 2 | V2-097 | Reconstruye una vez y no duplica |
| V2-108 | e2e de dashboards | Gerencia y reclutador abren su tablero y mueven filtros | 6 | 3 | V2-095, V2-096, V2-098 | El e2e recorre los dos tableros |

**Totales 2.0.8:** 124 h · 55 puntos.

## 12. 2.1.0 - Agencia, desglosada

**Criterio de done:** dos clientes comparten bolsa sin verse entre sí y la agencia ve colocaciones y honorarios.

**Decisiones tomadas al abrir 2.1.0:**

- **Modo agencia en el mismo producto:** el tenant tiene una organización interna (la agencia) y varias organizaciones cliente; la membresía decide qué ve cada cuenta.
- **Rol cliente:** una cuenta `client` pertenece a una sola organización cliente, ve solo sus solicitudes, vacantes, postulaciones y envíos, y responde el feedback; no administra catálogos ni cuentas.
- **Envío:** la agencia propone una postulación a una vacante del cliente; un envío activo por cliente y postulación, con estados enviado, aceptado, rechazado y retirado; el rechazo pide motivo.
- **Colocación:** el contrato de una postulación enviada crea la colocación con fecha de inicio, salario y honorario; una colocación por postulación.
- **Honorarios:** porcentaje configurable por organización cliente (con default del tenant), guardado como snapshot en la colocación; estado pendiente o pagado.
- **Reportes por cliente:** envíos, aceptación, colocaciones y honorarios por rango y cliente; el cliente ve solo lo suyo.
- **Aislamiento:** ninguna lectura cruza la membresía; una organización ajena responde 404.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-109 | Rol cliente | Rol fijo `client`, semilla y pantalla de roles; una cuenta cliente sin catálogos | 6 | 3 | V2-108 | Una cuenta cliente entra y no administra catálogos |
| V2-110 | Alcance del cliente | Membresía única por cuenta cliente y filtros por organización en solicitudes, vacantes y postulaciones | 8 | 3 | V2-109 | Un cliente no ve la solicitud ni la vacante de otro |
| V2-111 | Envío, modelo y API | `client_submission` con estados y un activo por cliente/postulación; enviar, aceptar, rechazar y retirar | 8 | 3 | V2-110 | Enviar crea uno; rechazar pide motivo; un segundo activo falla |
| V2-112 | Envío, pantalla | La agencia envía desde la postulación y sigue el estado; historial por cliente | 6 | 3 | V2-111 | La agencia envía y lee la respuesta |
| V2-113 | Bandeja del cliente y feedback | El cliente lista sus envíos y responde con decisión y motivo | 8 | 3 | V2-111 | El cliente ve solo sus envíos y su respuesta queda |
| V2-114 | Feedback en pantalla | Bandeja cliente con aceptar, rechazar con motivo y detalle del candidato | 6 | 3 | V2-113 | El cliente responde desde su bandeja |
| V2-115 | Colocación desde el contrato | `placement` al registrar contrato de una postulación enviada; una por postulación | 8 | 3 | V2-111 | El contrato crea la colocación con su fecha y salario |
| V2-116 | Colocación en pantalla | La agencia y el cliente leen la colocación y su estado | 6 | 3 | V2-115 | Ambos ven la misma colocación sin cruzar clientes |
| V2-117 | Honorarios, modelo y cálculo | `fee` con porcentaje por cliente, snapshot, monto y estado pendiente/pagado | 8 | 3 | V2-115 | El honorario se calcula al colocar y guarda su porcentaje |
| V2-118 | Honorarios en pantalla | Configurar el porcentaje por cliente y leer el honorario de la colocación | 6 | 3 | V2-117 | La agencia cambia el porcentaje y el nuevo cálculo lo usa |
| V2-119 | Tablero de agencia | Colocaciones y honorarios por cliente y periodo | 8 | 3 | V2-117 | La agencia ve totales por cliente |
| V2-120 | Reportes por cliente | Envíos, aceptación, colocaciones y honorarios con filtros | 8 | 3 | V2-119 | El reporte cuadra con las filas y el filtro mueve las cifras |
| V2-121 | Cuentas cliente | Alta y edición de una cuenta cliente con su organización y rol | 6 | 3 | V2-109 | La agencia crea una cuenta cliente y no ve otra organización |
| V2-122 | Configuración del cliente | Nombre, contacto y porcentaje de honorario por organización cliente | 6 | 3 | V2-117 | La agencia configura el cliente y el cálculo lo respeta |
| V2-123 | Avisos de envío | Enviado, aceptado, rechazado y retirado dejan su aviso al destinatario | 8 | 3 | V2-113 | Cada cambio deja su aviso en la cola |
| V2-124 | Avisos de colocación y honorario | Colocación y honorario avisan a agencia y cliente | 3 | 2 | V2-117 | Cada evento deja su aviso |
| V2-125 | Export del reporte cliente | XLSX con las tablas del reporte por cliente y sus filtros | 6 | 3 | V2-120 | El archivo repite la pantalla |
| V2-126 | Aislamiento de dos clientes | Prueba con dos organizaciones cliente y una bolsa compartida | 8 | 3 | V2-110 | Cada cliente ve solo lo suyo y la agencia ve ambos |
| V2-127 | Roles de agencia | Cliente, reclutador de agencia y Gerencia: permisos y 403 | 6 | 3 | V2-121 | Un rol sin permiso recibe 403 |
| V2-128 | Pruebas de honorarios | Porcentaje, snapshot y redondeo | 6 | 3 | V2-117 | El monto cuadra y el cambio no altera lo colocado |
| V2-129 | Pruebas de envío | Estados, motivo y un activo por cliente | 6 | 3 | V2-111 | Cada transición y su rechazo están probados |
| V2-130 | e2e de agencia | Un cliente recibe, acepta y ve su colocación; la agencia ve honorarios | 6 | 3 | V2-114, V2-116, V2-119, V2-125 | El e2e recorre envío, feedback, colocación y honorario |

**Totales 2.1.0:** 148 h · 65 puntos.

## 13. 2.2.0 - Pulido, desglosada

**Criterio de done:** Chromium, Chrome, Firefox y WebKit pasan; axe sin hallazgos graves.

**Decisiones tomadas al abrir 2.2.0:**

- **Cuatro motores:** la misma suite corre en Chromium, Chrome, Firefox y WebKit; una diferencia de motor es un defecto, no una excepción.
- **Accesibilidad con axe:** las pantallas nuevas de agencia y tiempos se revisan con axe; un hallazgo grave bloquea el cierre.
- **Presupuesto de peso:** el bundle inicial no crece sin una razón; el reporte queda documentado.
- **Sin funciones nuevas:** 2.2.0 corrige, mide y cierra.

| ID | Tarea | Descripción | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | ---: | ---: | :--- | :--- |
| V2-131 | Suite en Firefox | Correr la suite completa en Firefox y corregir lo que el motor destape | 8 | 3 | V2-130 | 53 casos pasan en Firefox |
| V2-132 | Suite en WebKit | Correr la suite completa en WebKit y corregir lo que el motor destape | 8 | 3 | V2-131 | 53 casos pasan en WebKit |
| V2-133 | Auditoría axe | axe sobre tableros, agencia, portal y ficha; reporte de hallazgos | 6 | 3 | V2-130 | Cada pantalla nueva tiene su revisión axe |
| V2-134 | Correcciones de accesibilidad | Corregir los hallazgos graves y repetir axe | 6 | 3 | V2-133 | axe sin hallazgos graves |
| V2-135 | Presupuesto de peso | Medir el bundle inicial y documentar el presupuesto | 3 | 2 | V2-130 | El peso queda medido y con techo |
| V2-136 | Cierre 2.x | Gates, suite y e2e de los cuatro motores; CHANGELOG y estado | 3 | 1 | V2-131, V2-132, V2-134, V2-135 | Todo en verde y 2.x cerrado |

**Totales 2.2.0:** 34 h · 15 puntos.

## 14. Decisiones abiertas de 2.3.0 en adelante

| Decisión | Default propuesto |
| :--- | :--- |
| Backfill histórico de tiempos | Desde `stage_transition`, entrevistas, ofertas y contratos; lo que falte se marca “sin dato” |
| Feriados | Calendario por organización, además de fines de semana |
| Quién valida al finalista | Gerente de RH y reclutador asignado; el cliente solo confirma |
| Momento de la asignación | Después de aprobar; preasignación permitida, reloj de respuesta arranca al aprobar |
| Import del cliente | El Admin cliente importa su organización; el Admin de agencia, cualquiera de sus clientes |
| Nombre del estado | “Finalista propuesto”, “Finalista confirmado”, “Finalista validado”, “Contratado” |

## 15. Reglas de ejecución

- Cada release se desglosa al abrirse, no antes: 2.0.1 a 2.0.4 están finas; 2.0.5 se desglosa al cerrar 2.0.4.
- Cada tarea tiene prueba de aceptación; una pantalla sin axe y teclado no se cierra.
- Los cambios de esquema actualizan `SCHEMA.md`, `API.md` y el contrato antes de implementar.
- El contrato y las rutas se comparan en el build (T-144); una operación nueva sin ruta o sin contrato falla.
- La suite de 1.x sigue verde en cada release de V2.
