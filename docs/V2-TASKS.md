# Plan V2 — Paridad funcional

**Estado:** `2.0.1` cerrada el 2026-12-06; `2.0.2` abierta el 2026-12-06 con 18 tareas.

**Progreso:** V2-001 a V2-010 cerradas (organización, membresía/alcance, unidad con tipo y encargado, import de estructura, accesos e invitaciones, Gerente de RH, asignación, cola y carga, aislamiento por organización, eventos de fundación). 2.0.2 en curso: V2-011 a V2-024 cerradas (perfil, identidad, sesión, acceso, expediente, foto, documentos, carga, revisión, bloqueo, enlace, acceso público, expediente en portal y expediente en RH); sigue V2-025, cifrado y acceso a datos sensibles.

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

## 6. Decisiones abiertas antes de 2.0.3

| Decisión | Default propuesto |
| :--- | :--- |
| Backfill histórico de tiempos | Desde `stage_transition`, entrevistas, ofertas y contratos; lo que falte se marca “sin dato” |
| Feriados | Calendario por organización, además de fines de semana |
| Quién valida al finalista | Gerente de RH y reclutador asignado; el cliente solo confirma |
| Momento de la asignación | Después de aprobar; preasignación permitida, reloj de respuesta arranca al aprobar |
| Import del cliente | El Admin cliente importa su organización; el Admin de agencia, cualquiera de sus clientes |
| Nombre del estado | “Finalista propuesto”, “Finalista confirmado”, “Finalista validado”, “Contratado” |

## 7. Reglas de ejecución

- Cada release se desglosa al abrirse, no antes: 2.0.1 y 2.0.2 están finas; 2.0.3 se desglosa al cerrar 2.0.2.
- Cada tarea tiene prueba de aceptación; una pantalla sin axe y teclado no se cierra.
- Los cambios de esquema actualizan `SCHEMA.md`, `API.md` y el contrato antes de implementar.
- El contrato y las rutas se comparan en el build (T-144); una operación nueva sin ruta o sin contrato falla.
- La suite de 1.x sigue verde en cada release de V2.
