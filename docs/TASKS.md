# Plan de tareas — Sistema de Reclutamiento

Ola progresiva. `v0.0` a `v1.2` están desglosadas y completas, con un pendiente operativo anotado. `V2` se planifica en [`V2.md`](V2.md) y [`V2-TASKS.md`](V2-TASKS.md).

**Escala:** 1 h = 1 punto · 3 h = 2 puntos · 8 h = 3 puntos. **Techo:** 8 horas por tarea. Las horas incluyen lectura, pruebas, ejecución, corrección y auto-QA.

**Relacionados:** [`REQUIREMENTS.md`](REQUIREMENTS.md) · [`ROADMAP.md`](ROADMAP.md) · [`TRACEABILITY.md`](TRACEABILITY.md) · [`SCAFFOLD.md`](SCAFFOLD.md) · [`SPEC.md`](SPEC.md)

---

## Cobertura

| Release | Requisitos | Tareas | Horas | Puntos | Estado |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 0.0.1 | 10 | 10 | 54 h | 29 | completa |
| 0.1.1 | 26 | 20 | 119 h | 59 | completa |
| 0.1.2 | 13 | 10 | 56 h | 29 | completa |
| 0.1.3 | 9 | 8 | 43 h | 23 | completa |
| 0.2.1 | 15 | 13 | 68 h | 37 | completa |
| 0.2.2 | 16 | 14 | 73 h | 39 | completa |
| 0.3.1 | 7 | 10 | 56 h | 30 | completa |
| 0.3.2 | 13 | 12 | 70 h | 35 | completa |
| 0.3.3 | 11 | 6 | 30 h | 16 | completa |
| 0.4.1 | 26 | 18 | 109 h | 53 | completa |
| 0.5.1 | 6 | 8 | 50 h | 24 | completa |
| 1.0.0 | 2 | 6 | 40 h | 18 | completa |
| 1.1.0 | 4 | 4 | 26 h | 12 | completa |
| 1.2.0 | 3 | 6 | 42 h | 18 | completa (un pendiente) |

**Totales de la ola:** 145 tareas · 836 h · 422 puntos de techo. La ola cubre 143 IDs de los 148; `1.2.0` no agrega IDs, endurece los existentes.

**Nota de calibración.** La primera medición real se toma al cerrar `0.1.3`. Si un cubo duplica su estimación dos veces seguidas, se anota aquí y se corrigen los anclajes del plan, no los puntos en silencio. Las tareas de UI incluyen la corrida de axe y la revisión de teclado, porque una pantalla sin accesibilidad no está terminada.

**Por qué estos cortes.** `0.0.1` prueba la base, el aislamiento y el respaldo antes de escribir dominio. `0.1.1` construye los catálogos sin los cuales nada aguas abajo se puede capturar. `0.1.2` es el control que el cliente compra: la aprobación. `0.1.3` cierra con un texto que el reclutador puede pegar hoy en LinkedIn. `0.2.1` abre con lo que llega de fuera — un archivo y un remitente — porque hasta que un CV entra no hay nada que filtrar; `0.2.2` es el criterio aplicado sobre eso, y el embudo donde el reclutador vive.

---

## 0.0.1 — Baseline: walking skeleton

**Criterio de done:** dos tenants en una base, una sesión del tenant A no lee una fila del B, los probes responden y un respaldo restaurado en host limpio se cronometra por debajo de 8 horas.

**Requisitos:** TEN-01 · TEN-04 · TEN-06 · IAM-01 · IAM-02 · IAM-05 · IAM-07 · SYS-01 · SYS-02 · SYS-03

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-001 | Crear la solución, el arnés de calidad y el script de publicación | Solución .NET 10 con proyectos Api, Domain, Application, Infrastructure y Worker; React con Vite y TypeScript estricto; xUnit, Playwright y análisis de estilo; `.gitattributes` con eol=lf | NFR-8.4 | 0.0.1 | 6 h | 3 | — | `dotnet build`, `npm run build` y `dotnet test` pasan en el esqueleto vacío |
| T-002 | Levantar el host con TLS y el servicio | Instalación de PostgreSQL, publicación autocontenida, unidad de systemd o servicio de Windows y proxy con certificado; sin Docker en el host del cliente | NFR-6.1 | 0.0.1 | 6 h | 3 | T-001 | Una segunda máquina abre `https://<host>/api/v1/health/live` con certificado válido |
| T-003 | Migración inicial con aislamiento por fila | Tablas tenant, tenant_setting, user_account, role, user_role, refresh_token y audit_log; `tenant_id` en todas y política RLS en cada una | TEN-01, TEN-04 | 0.0.1 | 8 h | 3 | T-002 | La migración aplica desde cero y una consulta sin filtro devuelve solo filas del tenant de la sesión |
| T-004 | Probar el aislamiento con dos tenants | Fixture de dos tenants con un candidato cada uno; la prueba emite la misma consulta sin filtro bajo ambas sesiones y compara | TEN-04, NFR-4.4 | 0.0.1 | 4 h | 3 | T-003 | La sesión A obtiene 1 fila y la B obtiene 1 fila distinta; ninguna obtiene 2 |
| T-005 | Implementar login con Argon2id y bloqueo | `POST /auth/login`, hash Argon2id con memoria e iteraciones fijadas, error uniforme, contador de intentos y ventana de 15 minutos | IAM-01, IAM-02 | 0.0.1 | 6 h | 3 | T-003 | Credencial válida devuelve token; el sexto intento devuelve `ACCOUNT_LOCKED` y el minuto 16 con clave válida entra |
| T-006 | Rotar y revocar sesiones | Refresh de un solo uso con familia, detección de reuso y revocación de toda la familia; acceso de 8 horas | IAM-07, NFR-4.3 | 0.0.1 | 5 h | 3 | T-005 | Reusar un refresh rotado devuelve `TOKEN_REUSED` y el siguiente intento de la familia queda revocado |
| T-007 | Declarar roles por endpoint e inventariar rutas | Metadatos de rol en cada operación, resolución contra la matriz y prueba que falla cuando una ruta no declara rol | IAM-05 | 0.0.1 | 4 h | 3 | T-005 | Agregar una ruta sin metadato de rol rompe el build |
| T-008 | Exponer salud y versión | `GET /health/live`, `/health/ready` con `select 1` y timeout de 2 s, `/health/version` con slug, versión y migración | SYS-01, TEN-06 | 0.0.1 | 3 h | 2 | T-003 | Con la base detenida, readiness responde 503 en menos de 5 s y liveness sigue en 200 |
| T-009 | Montar el shell React y la pantalla de login | Shell con rail, barra superior y `Login` contra la API real; errores con código y `correlationId` visibles | IAM-01 | 0.0.1 | 6 h | 3 | T-002, T-005 | El navegador inicia sesión y una credencial mala muestra `INVALID_CREDENTIALS`, no un texto genérico |
| T-010 | Programar el respaldo y ensayar la restauración | `pg_dump` diario a la hora configurada, retención de 30 copias y restauración cronometrada en host limpio con bitácora | SYS-02, SYS-03, NFR-3.1 | 0.0.1 | 6 h | 3 | T-003 | El dump aparece en el destino y la bitácora registra una restauración completa medida por debajo de 8 h |

---

## 0.1.1 — Organización, plantilla y catálogos

**Criterio de done:** un tenant tiene unidades, cargos, personal importado desde CSV y los tres catálogos completos, con auditoría en cada cambio; el organigrama se lee en tabla, árbol y grafo sobre los mismos datos.

**Requisitos:** AUD-01 · AUD-03 · IAM-03 · IAM-04 · IAM-06 · ORG-01 · ORG-02 · ORG-03 · ORG-05 · ORG-06 · ORG-07 · ORG-12 · ORG-14 · ORG-15 · ORG-16 · TEN-03 · TPL-01 · TPL-02 · TPL-03 · TPL-04 · TPL-05 · TPL-06 · TPL-07 · TPL-08 · TPL-10 · TPL-11

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-011 | Migrar unidades, cargos y personal | org_unit con padre, position con línea de reporte y `single_headcount`, employee con número, puesto, unidad, jefe y datos de baja; índices por puesto activo y por jefe | ORG-01, ORG-02, ORG-03, ORG-07 | 0.1.1 | 6 h | 3 | T-003 | La migración crea las tres tablas con sus restricciones y un empleado con jefe se lee completo |
| T-012 | Implementar unidades y cargos con guardia de ciclo | Endpoints de unidad y cargo; reparentar valida que el nuevo padre no sea descendiente; la baja lógica conserva referencias | ORG-01, ORG-02, ORG-03, ORG-05 | 0.1.1 | 8 h | 3 | T-011 | Reparentar un cargo a su propio descendiente devuelve `ORG_CYCLE` y deja la línea intacta |
| T-013 | Implementar el alta y la edición de personal | `GET/POST /employees` y `GET/PATCH /employees/{id}`; número único por tenant; el jefe opcional sobrescribe al derivado | ORG-07 | 0.1.1 | 6 h | 3 | T-011 | Dos empleados con el mismo número devuelven `EMPLOYEE_NUMBER_TAKEN` |
| T-014 | Importar el personal desde CSV | Carga con vista previa, resultado por fila y rechazo del archivo completo si falta una columna del encabezado | ORG-12 | 0.1.1 | 6 h | 3 | T-013 | Un archivo con encabezado incompleto se rechaza sin crear ninguna fila |
| T-015 | Administrar usuarios y conjuntos de rol | Listar, crear, editar, desactivar y resetear contraseña; roles fijos como conjunto reemplazable | IAM-03, IAM-04, IAM-06 | 0.1.1 | 6 h | 3 | T-005 | Un usuario con dos roles pasa ambas guardias y al quitarle uno pierde el acceso en la siguiente petición |
| T-016 | Escribir la auditoría y sellarla en la base | Escritor de auditoría dentro de la transacción del cambio y disparador que rechaza UPDATE y DELETE | AUD-01, AUD-03 | 0.1.1 | 5 h | 3 | T-003 | Un `update audit_log` levanta error de la base y el cambio de negocio se revierte |
| T-017 | Migrar la plantilla de puesto | job_template con banda, versión y autor; responsabilidades ordenadas; competencias con marca de obligatoria | TPL-01, TPL-02, TPL-03, TPL-05 | 0.1.1 | 5 h | 3 | T-011 | Una plantilla con máximo menor al mínimo no se puede insertar |
| T-018 | Implementar la plantilla con versionado y cargo de reporte | Alta, lectura y edición; la edición incrementa versión y conserva la anterior en las vacantes ya creadas; devuelve el título del cargo de reporte | TPL-01, TPL-02, TPL-03, TPL-04, TPL-05, TPL-06 | 0.1.1 | 8 h | 3 | T-017 | Editar una plantilla usada devuelve versión 2 y la vacante existente sigue mostrando la 1 |
| T-019 | Implementar canales y plantillas de publicación | Cuatro canales sembrados, alta de canal propio y plantilla por canal con patrón de título, cuerpo, límite y campos requeridos | TPL-07, TPL-08 | 0.1.1 | 6 h | 3 | T-003 | Un texto renderizado sobre el límite devuelve `PUBLICATION_TOO_LONG` sin guardar |
| T-020 | Implementar tipos de documento y el conjunto por plantilla | Seis tipos sembrados y asignación obligatoria u opcional por plantilla, sin duplicados | TPL-10, TPL-11 | 0.1.1 | 5 h | 3 | T-017 | Repetir un tipo en la misma plantilla devuelve `VALIDATION_FAILED` |
| T-021 | Implementar la configuración del tenant | Lectura y edición de nombre legal, RFC, zona, moneda, vigencia de oferta, retención, SLA y niveles de aprobación | TEN-03 | 0.1.1 | 4 h | 3 | T-003 | Cambiar los días de vigencia aplica en la siguiente oferta creada, sin reiniciar el servicio |
| T-022 | Impedir el uso de unidades y cargos dados de baja | Baja lógica que conserva el histórico y bloquea la selección en documentos nuevos | ORG-06 | 0.1.1 | 3 h | 2 | T-012 | Un cargo dado de baja no aparece al crear una vacante y sigue resolviendo en la solicitud histórica |
| T-023 | Construir la lista y el editor de plantillas de puesto | Pantalla de catálogo y editor con propósito, descripción, responsabilidades reordenables, competencias y banda | TPL-01, TPL-02, TPL-03 | 0.1.1 | 8 h | 3 | T-018 | Un editor guarda y la lista muestra la versión y la banda con cifras alineadas |
| T-024 | Construir canales, plantillas de publicación y tipos de documento | Pantallas de catálogo con contador de caracteres real y marca de tipo en uso | TPL-07, TPL-08, TPL-10 | 0.1.1 | 6 h | 3 | T-019, T-020 | El contador bloquea el guardado al pasar el límite y el mensaje nombra el límite del canal |
| T-025 | Construir el catálogo de personal y la importación | Lista con búsqueda por nombre y número, detalle con jefe y puesto, y pantalla de importación con vista previa | ORG-07, ORG-12 | 0.1.1 | 6 h | 3 | T-013, T-014 | La vista previa muestra el resultado por fila antes de confirmar la importación |
| T-026 | Construir el árbol de unidades y la lista de cargos | Árbol con reparentado y lista de cargos con ocupantes y marca de plaza única | ORG-01, ORG-02, ORG-03 | 0.1.1 | 6 h | 3 | T-012 | Reparentar a un descendiente se bloquea antes de enviar y el motivo aparece en el diálogo |
| T-045 | Implementar el endpoint del organigrama | Unidades anidadas con posiciones y ocupantes activos, filtrable por unidad, con la línea de reporte resuelta y tope de 500 posiciones | ORG-14 | 0.1.1 | 5 h | 3 | T-012, T-013 | Una unidad de tres niveles devuelve el árbol completo y con 500 posiciones responde dentro de NFR-1.7 |
| T-046 | Construir los tres modos del organigrama | Tabla, árbol y grafo sobre la misma respuesta; el modo es estado de la vista, no una recarga; nodos y aristas usan los tokens del design system | ORG-14 | 0.1.1 | 8 h | 3 | T-045 | Cambiar de modo conserva la unidad seleccionada y las tres vistas muestran el mismo número de posiciones |
| T-047 | Navegar el organigrama por unidad y línea de reporte | Selección de unidad que filtra descendientes, resaltado de la cadena hacia arriba y lista de reportes directos; operable con teclado y anunciado por lector de pantalla | ORG-15 | 0.1.1 | 6 h | 3 | T-046 | Seleccionar una unidad muestra solo sus descendientes y la cadena resaltada coincide con la del endpoint |
| T-048 | Implementar la expansión progresiva del grafo | Estado de expansión por nodo: el grafo abre solo con la empresa, cada clic revela los hijos inmediatos, el nodo muestra cuántos descendientes quedan ocultos y el conjunto expandido sobrevive al cambio de modo | ORG-16 | 0.1.1 | 6 h | 3 | T-046 | Un clic sobre un nodo colapsado revela exactamente sus hijos y ninguno de sus nietos, y el contador coincide con los nodos ocultos |

---

## 0.1.2 — Solicitud y aprobación

**Criterio de done:** un reemplazo de un empleado dado de baja se solicita, se aprueba en dos niveles y la bitácora no se puede editar.

**Requisitos:** ORG-04 · ORG-08 · ORG-09 · ORG-10 · ORG-11 · REQ-01 · REQ-02 · REQ-03 · REQ-04 · REQ-05 · REQ-06 · REQ-07 · REQ-08

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-027 | Migrar solicitud y aprobaciones | headcount_request con tipo, plantilla, presupuesto, justificación, empleado reemplazado y a favor de; request_approval por ronda y nivel con decisión y motivo | REQ-01, REQ-03, REQ-08 | 0.1.2 | 6 h | 3 | T-011 | Una solicitud de reemplazo sin empleado dado de baja no se puede insertar |
| T-028 | Implementar el alta de solicitud nueva y de reemplazo | `POST /requests` con validación de justificación, presupuesto y plantilla; el reemplazo hereda puesto y fecha del empleado terminado | REQ-01, REQ-02, REQ-03, ORG-10 | 0.1.2 | 8 h | 3 | T-027 | Un reemplazo sin baja asociada devuelve `REPLACEMENT_EMPLOYEE_REQUIRED` |
| T-029 | Implementar el registro de baja | `POST /employees/{id}/terminate` con tipo, fecha no futura y motivo; libera el puesto y audita | ORG-08 | 0.1.2 | 4 h | 3 | T-013 | Tras la baja, el puesto no cuenta ocupante y la acción aparece en la auditoría |
| T-030 | Resolver la cadena de aprobación y decidir | Nivel 1 es el jefe directo del puesto; nivel 2 es dirección; la decisión valida actor y orden y se registra | REQ-04, REQ-05, ORG-04 | 0.1.2 | 8 h | 3 | T-027, T-029 | Decidir en nivel 2 antes del 1 devuelve `APPROVAL_OUT_OF_ORDER` y no escribe fila |
| T-031 | Implementar rechazo, reenvío y cancelación | Rechazo con motivo mínimo de 10 caracteres, reenvío que abre ronda nueva y cancelación bloqueada si ya hay vacante | REQ-06, REQ-07, REQ-08 | 0.1.2 | 5 h | 3 | T-030 | Reenviar una solicitud rechazada deja la ronda 1 intacta y crea la ronda 2 |
| T-032 | Permitir solicitar a favor de un dependiente | El solicitante debe estar en la cadena de reporte del empleado objetivo; el jefe se muestra en la solicitud | ORG-09 | 0.1.2 | 4 h | 3 | T-030 | Solicitar para alguien fuera de la cadena devuelve `NOT_IN_REPORTING_CHAIN` |
| T-033 | Impedir dos ocupantes en una plaza única | La asignación y la edición validan la marca `single_headcount` del puesto | ORG-11 | 0.1.2 | 3 h | 2 | T-013 | Asignar un segundo empleado activo devuelve `POSITION_OCCUPIED` |
| T-034 | Construir el asistente de solicitud | Cuatro pasos con borrador autoguardado; al elegir reemplazo se selecciona el empleado dado de baja y se muestran puesto y fecha en solo lectura | REQ-01, REQ-02, REQ-03 | 0.1.2 | 8 h | 3 | T-028 | Salir a la mitad y volver restaura el borrador con los mismos valores |
| T-035 | Construir la bandeja de aprobaciones y el diálogo de decisión | Bandeja del aprobador con aprobar y rechazar en línea; el diálogo nombra el nivel y el aprobador esperado | REQ-05, REQ-06 | 0.1.2 | 6 h | 3 | T-030, T-031 | Aprobar desde la bandeja mueve la solicitud y el correo sale al siguiente aprobador |
| T-036 | Construir el detalle de solicitud con su bitácora | Ficha con estado, folio, solicitante y línea de aprobación con actor, rol, decisión, motivo y fecha | REQ-08 | 0.1.2 | 4 h | 3 | T-031 | La bitácora muestra los dos niveles en orden y no ofrece edición |

---

## 0.1.3 — Vacante y publicación

**Criterio de done:** la solicitud aprobada se convierte en una vacante con plantilla congelada y tres textos de publicación renderizados, listos para pegar.

**Requisitos:** JOB-01 · JOB-02 · JOB-03 · JOB-04 · JOB-05 · JOB-06 · JOB-08 · REQ-09 · TPL-09

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-037 | Migrar vacante, canales y publicaciones | vacancy con snapshot de plantilla en JSON, vacancy_channel y publication_record con URL, costo y estado | JOB-01, JOB-02, JOB-03 | 0.1.3 | 5 h | 3 | T-027 | Crear una vacante guarda la versión de plantilla y su snapshot completo |
| T-038 | Implementar la creación de vacante con plantilla congelada | `POST /vacancies` exige solicitud aprobada y plantilla activa; copia el snapshot y no vuelve a leer la plantilla | JOB-01, JOB-02, JOB-08 | 0.1.3 | 6 h | 3 | T-037, T-030 | Editar la plantilla después no cambia el snapshot de la vacante creada |
| T-039 | Implementar la selección de canales | `POST /vacancies/{id}/channels` asocia canal y plantilla de publicación, sin duplicar canal por vacante | JOB-03 | 0.1.3 | 3 h | 2 | T-037 | Agregar dos veces el mismo canal devuelve `VALIDATION_FAILED` |
| T-040 | Implementar el render y el registro de publicación | Sustituye marcadores, valida límite y obligatoriedad de URL, guarda fecha, URL y costo, y devuelve el texto | TPL-09, JOB-04 | 0.1.3 | 6 h | 3 | T-039, T-019 | Un marcador desconocido devuelve `TEMPLATE_PLACEHOLDER_UNKNOWN` y no guarda un texto parcial |
| T-041 | Implementar pausa, reanudación y cierre | Pausa bloquea nuevas rutas de CV; cierre exige cero postulaciones activas y razón si se abandona; visibilidad interna o externa | JOB-05, JOB-06 | 0.1.3 | 5 h | 3 | T-038 | Cerrar con una postulación activa devuelve `VACANCY_STATE_INVALID` y lista la postulación |
| T-042 | Implementar la conversión de solicitud a vacante | `POST /requests/{id}/vacancy` crea exactamente una vacante y bloquea la segunda conversión | REQ-09 | 0.1.3 | 4 h | 3 | T-038 | La segunda conversión devuelve `REQUEST_ALREADY_CONVERTED` y sigue habiendo una sola vacante |
| T-043 | Construir la lista y el detalle de vacante | Lista con estado y días abiertos; detalle con ficha, canales y publicaciones registradas | JOB-01, JOB-04 | 0.1.3 | 8 h | 3 | T-040, T-041 | El detalle muestra los tres canales con su URL y su fecha, sin recargar a mano |
| T-044 | Construir el renderizador de publicación por canal | Pestañas por canal con el texto renderizado, contador de caracteres, copiar y registrar publicación | TPL-09, JOB-03 | 0.1.3 | 6 h | 3 | T-040 | El botón copiar entrega el texto exacto y el contador coincide con el límite del canal |

---

## 0.2.1 — Recepción de CV y candidato

**Criterio de done:** un CV que llega al buzón se convierte en candidato con su consentimiento registrado y una postulación en la primera etapa, con el canal del que vino.

**Requisitos:** JOB-07 · CVS-01 · CVS-02 · CVS-03 · CVS-04 · CVS-05 · CVS-06 · CVS-07 · CVS-08 · CAN-01 · CAN-02 · CAN-03 · CAN-04 · CAN-08 · CAN-09

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-049 | Migrar el archivo almacenado y la recepción | `stored_file` con hash de contenido único por tenant y `intake` con remitente, asunto, fecha, identificador de mensaje único y estado con motivo de rechazo | CVS-03, CVS-08 | 0.2.1 | 5 h | 3 | T-037 | El mismo archivo dos veces crea un `stored_file` y dos `intake`, el segundo marcado `duplicate`; el mismo identificador de mensaje no se inserta dos veces |
| T-050 | Migrar candidato, consentimiento y bitácora | `candidate` con correo único por tenant entre los no anonimizados, `candidate_consent` único por versión de aviso y `candidate_event` con carga, actor y hora | CAN-02, CAN-04, CAN-08 | 0.2.1 | 4 h | 3 | T-049 | El mismo correo dos veces se rechaza; un consentimiento repetido para la misma versión no se inserta |
| T-051 | Migrar etapas y postulación, y sembrar las ocho etapas | `pipeline_stage` con orden único, `application` con una postulación por vacante y candidato, canal de origen obligatorio y etapa actual; las ocho etapas sembradas al aprovisionar | PIP-01, JOB-07 | 0.2.1 | 4 h | 3 | T-050 | Un tenant recién provisionado tiene las ocho etapas en orden; dos postulaciones del mismo candidato a la misma vacante no se insertan |
| T-052 | Implementar el almacenamiento con hash y la validación de archivos | `IStorage` con `Put`, `OpenRead` y `Delete`, adaptador local fuera del web root, hash SHA-256 como identidad y rechazo de ejecutables, archivos protegidos y mayores a 15 MB con su razón | CVS-05, CVS-06 | 0.2.1 | 6 h | 3 | T-049 | Un ejecutable y un archivo de 16 MB se rechazan con `FILE_REJECTED` y la razón; el mismo contenido dos veces produce una sola ruta |
| T-053 | Implementar la carga manual de CV | `POST /intakes/upload` escribe el archivo y crea la recepción con el cargador como origen, sin enrutar | CVS-02 | 0.2.1 | 4 h | 3 | T-052 | Un PDF de 2 MB crea una recepción `unrouted` con su archivo; subirlo otra vez marca la segunda como `duplicate` |
| T-054 | Sincronizar el buzón de CV | `POST /intake-mailbox/sync` recorre la cuenta configurada, crea una recepción por mensaje con adjunto y no modifica el buzón; el identificador de mensaje evita repetir | CVS-01, CVS-08 | 0.2.1 | 8 h | 3 | T-053 | Dos corridas sobre el mismo buzón no duplican recepciones; un mensaje sin adjunto no crea fila |
| T-055 | Enrutar y rechazar recepciones | `POST /intakes/{id}/route` asocia vacante y canal de origen; `POST /intakes/{id}/reject` exige motivo y deja la fila `rejected` | CVS-04, JOB-07 | 0.2.1 | 4 h | 3 | T-054 | Una recepción sin ruta queda `unrouted` y en la cola; enrutarla fija el canal que heredará su postulación |
| T-056 | Crear candidato desde una recepción | `POST /candidates` toma nombre y correo del remitente, exige el aviso de privacidad aceptado y abre la postulación en la primera etapa con el canal de la ruta | CAN-01, CAN-04, JOB-07 | 0.2.1 | 6 h | 3 | T-055 | Sin consentimiento responde `CONSENT_REQUIRED`; con él, la recepción queda ligada al candidato y la postulación nace en Recepción con el canal correcto |
| T-057 | Buscar, leer y fusionar candidatos | `GET /candidates` por nombre, correo, etapa y canal; `PATCH /candidates/{id}` de contacto; `POST /candidates/{id}/merge` mueve postulaciones y documentos al superviviente y anonimiza el absorbido | CAN-02, CAN-03, CAN-08 | 0.2.1 | 6 h | 3 | T-056 | Fusionar dos candidatos deja una sola fila legible, mueve sus postulaciones y escribe el evento en la bitácora del superviviente |
| T-058 | Probar que un candidato no puede autenticarse | Inventario de rutas y sesión: ningún endpoint resuelve un candidato como actor y el acceso sólo busca en `user_account` | CAN-09 | 0.2.1 | 1 h | 1 | T-056 | La prueba falla si una ruta nueva acepta un candidato como actor o si el login devuelve un perfil de candidato |
| T-059 | Construir la cola de recepciones | Lista de recepciones sin candidato, más antigua primero, con remitente, asunto, hora, archivo y distintivo de duplicado; acciones de enrutar y rechazar | CVS-07 | 0.2.1 | 6 h | 3 | T-055 | La cola muestra la recepción sembrada y desaparece al crear el candidato; vacía, dice que el buzón está al día |
| T-060 | Construir la búsqueda y la ficha del candidato | Resultados con su postulación y etapa actuales; ficha con perfil, postulaciones y bitácora cronológica con actor y hora | CAN-08 | 0.2.1 | 8 h | 3 | T-057 | La bitácora lista los eventos en orden con su actor; una búsqueda por correo devuelve una fila con su etapa |
| T-061 | Construir el alta desde la cola y el diálogo de fusión | Alta con correo y aviso aceptado desde la recepción, sin volver a pedir lo que ya trae; fusión que anuncia cuántas postulaciones y documentos se moverán antes de confirmar | CAN-01, CAN-03 | 0.2.1 | 6 h | 3 | T-060, T-056 | El alta desde la cola no pide de nuevo remitente ni archivo; el conteo del diálogo coincide con lo que se mueve |

---

## 0.2.2 — Cuestionario y embudo

**Criterio de done:** una pregunta dependiente aparece y se oculta según su condición, un knockout deja la postulación rechazada, y el embudo la muestra en su etapa con días y resultado.

**Requisitos:** SCR-01 · SCR-02 · SCR-03 · SCR-04 · SCR-05 · SCR-06 · SCR-07 · SCR-08 · SCR-09 · SCR-10 · SCR-11 · PIP-01 · PIP-02 · PIP-03 · PIP-06 · PIP-07

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-062 | Migrar cuestionarios, condiciones y decisiones de filtro | `questionnaire` con alcance y versión, preguntas con tipo y banderas, condición con operador y valor, `vacancy_questionnaire` y `screening_decision` con respuestas en jsonb | SCR-01, SCR-02, SCR-03, SCR-06 | 0.2.2 | 6 h | 3 | T-051 | Una pregunta dependiente no se inserta sin condición válida; una decisión guarda sus respuestas y su actor |
| T-063 | Implementar el catálogo de cuestionarios y su versionado | `GET/POST /questionnaires`, `PATCH` del cuestionario y sus preguntas; editar uno que ya tiene respuestas crea la versión siguiente | SCR-01, SCR-02, SCR-08 | 0.2.2 | 6 h | 3 | T-062 | Editar un cuestionario usado produce la versión 2 y la postulación anterior sigue apuntando a la 1 |
| T-064 | Resolver condiciones y entregar el cuestionario combinado | Lista general + puesto en orden, con la pregunta oculta cuando su condición no se cumple y los siete operadores | SCR-03, SCR-05 | 0.2.2 | 5 h | 3 | T-063 | Con «¿Tienes auto? = No» la pregunta de licencia no aparece; cambiar la respuesta la muestra sin cambiar de versión |
| T-065 | Adjuntar cuestionarios a la vacante | `PUT /vacancies/{id}/questionnaires` fija una versión general y una de puesto; la vacante hereda la del puesto de su plantilla | SCR-04, SCR-05 | 0.2.2 | 3 h | 2 | T-064 | Una vacante sin cuestionario propio responde el de su plantilla; adjuntar fija la versión y editarla después no la mueve |
| T-066 | Capturar respuestas y evaluar knockouts y banderas | `POST /applications/{id}/screen` guarda respuestas por versión, deja `failed` el knockout y marca revisión sin cambiar el resultado cuando es bandera roja | SCR-06, SCR-07 | 0.2.2 | 6 h | 3 | T-065 | Responder el knockout deja el resultado `failed`; una bandera roja deja el resultado intacto y la postulación marcada |
| T-067 | Decidir el filtro con motivo | Avanzar o rechazar desde el filtro con un código del catálogo sembrado, con actor y hora | SCR-09, PIP-07 | 0.2.2 | 4 h | 3 | T-066 | Rechazar sin motivo devuelve `REJECTION_REASON_REQUIRED`; con motivo, la postulación queda en Rechazado y el motivo en la transición |
| T-068 | Mover postulaciones con transiciones permitidas | `POST /applications/{id}/move` valida la tabla de transiciones y registra desde, hacia, actor y hora | PIP-02, PIP-03 | 0.2.2 | 6 h | 3 | T-067 | Mover de Recepción a Oferta sin las intermedias devuelve `STAGE_TRANSITION_INVALID` y no escribe transición |
| T-069 | Devolver el embudo de una vacante | `GET /vacancies/{id}/pipeline` agrupa por etapa con candidato, canal, días en etapa y resultado del filtro | PIP-06 | 0.2.2 | 5 h | 3 | T-068 | El conteo por etapa suma el total de postulaciones activas y cada tarjeta trae sus días en etapa |
| T-070 | Sumar resumen y notas al filtro | Resumen libre y notas con autor y hora, visibles al panel en la ficha del candidato | SCR-10 | 0.2.2 | 3 h | 2 | T-069 | Una nota guardada aparece en la ficha con su autor y no se edita sin dejar rastro |
| T-071 | Rechazar en lote con un motivo | Seleccionar varias postulaciones y rechazarlas con un código, con informe por candidato y sin detenerse por un fallo | SCR-11 | 0.2.2 | 4 h | 3 | T-070 | Tres postulaciones rechazadas en lote producen tres transiciones con el mismo motivo y un informe por fila |
| T-072 | Construir la lista y el editor de cuestionarios | Lista con versión, preguntas y condiciones; editor con orden, tipo, banderas y la condición escrita en palabras, con la dependiente indentada | SCR-01, SCR-02, SCR-03 | 0.2.2 | 8 h | 3 | T-063 | La dependiente se ve indentada con su condición en palabras y el editor rechaza una condición que se apunta a sí misma |
| T-073 | Construir la captura del filtro | Cuestionario combinado con preguntas ocultas no renderizadas, aviso inmediato del knockout y la bandera de revisión visible | SCR-06, SCR-07 | 0.2.2 | 6 h | 3 | T-066 | Responder el knockout avisa antes de enviar; al guardar, resultado y bandera se ven en la ficha |
| T-074 | Construir el embudo de la vacante | Tablero por etapa con candidato, canal, días y resultado; mover con teclado o arrastre sin ofrecer transiciones prohibidas | PIP-06 | 0.2.2 | 8 h | 3 | T-069 | Arrastrar a una etapa no permitida no se ofrece; con teclado se mueve a las permitidas y el contador cuadra con la API |
| T-075 | Enlazar cuestionario y embudo desde la vacante | El detalle de la vacante muestra su cuestionario adjunto y su embudo, y lleva a ambos | SCR-05, PIP-06 | 0.2.2 | 3 h | 2 | T-074 | Desde el detalle de la vacante se llega al cuestionario y al embudo sin escribir la URL |

---

## 0.3.1 — Entrevistas y finalistas

**Criterio de done:** tres entrevistadores califican al candidato, el promedio ponderado lo ordena frente a otro finalista, y la agenda muestra la entrevista con su conflicto antes de agendar.

**Requisitos:** ITV-01 · ITV-02 · ITV-03 · ITV-04 · ITV-05 · ITV-06 · ITV-07

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-076 | Migrar entrevistas, panel, retroalimentación y competencias | `interview` con fecha, duración, modalidad y estado; `interview_panel` con al menos un integrante; `interview_feedback` con scores jsonb, recomendación y versión; `interview_history` para la ranura anterior; las cinco competencias con pesos que suman 1 | ITV-01, ITV-03, ITV-04, ITV-06 | 0.3.1 | 6 h | 3 | T-051 | Una entrevista no existe sin panel; una retroalimentación repetida para la misma versión no se inserta; las cinco competencias suman 1 |
| T-077 | Agendar entrevistas y detectar conflictos | `POST /applications/{id}/interviews` valida modalidad, duración, ubicación o enlace, y que cada integrante exista; un integrante con otra entrevista que se traslapa devuelve `INTERVIEW_CONFLICT` con la ranura | ITV-01, ITV-02 | 0.3.1 | 7 h | 3 | T-076 | Agendar con dos integrantes crea la entrevista y su panel; mover la hora para traslapar a un integrante devuelve el conflicto y no escribe fila |
| T-078 | Reprogramar y cancelar con historia y aviso | `PATCH /interviews/{id}` reprograma o cancela; reprogramar guarda la ranura anterior en `interview_history`; cancelar exige motivo y ambos encolan el aviso al panel | ITV-06 | 0.3.1 | 6 h | 3 | T-077 | Reprogramar deja la hora anterior visible; cancelar sin motivo devuelve `REJECTION_REASON_REQUIRED`; cada integrante tiene su aviso en cola |
| T-079 | Capturar retroalimentación por entrevistador | `POST /interviews/{id}/feedback` guarda cinco calificaciones de 1 a 5, recomendación y comentario; sólo el panel califica y una segunda entrega crea la versión siguiente | ITV-03 | 0.3.1 | 6 h | 3 | T-077 | Dos integrantes califican; reenviar la del primero produce versión 2 y la versión 1 sigue legible |
| T-080 | Calcular el promedio ponderado | El resultado es la media ponderada de las calificaciones con los pesos configurados; una nueva versión de retroalimentación lo recalcula y el promedio del panel queda disponible | ITV-04 | 0.3.1 | 4 h | 3 | T-079 | Con pesos 0.30/0.25/0.20/0.15/0.10 y notas 5,4,3,2,1 el resultado es 3.50; reenviar la retroalimentación cambia el promedio sin tocar las otras |
| T-081 | Exportar la invitación de calendario | `GET /interviews/{id}/ics` devuelve un archivo válido con resumen, inicio, fin y ubicación o enlace, sin token dentro | ITV-05 | 0.3.1 | 4 h | 3 | T-078 | El archivo abre como evento con la hora correcta y la ubicación; no contiene el token de sesión |
| T-082 | Comparar finalistas | `GET /vacancies/{id}/finalists` devuelve dos o más finalistas lado a lado con resultado del filtro, promedio ponderado, días en etapa, canal y número de entrevistas | ITV-07 | 0.3.1 | 5 h | 3 | T-080 | Dos finalistas aparecen en columnas comparables y el número de entrevistas coincide con `GET /applications/{id}/interviews` |
| T-083 | Construir la agenda y el agendado | Sección de entrevistas en la ficha del candidato y agenda por día; el diálogo de agendado muestra el conflicto antes de enviar y permite reprogramar o cancelar | ITV-01, ITV-02, ITV-06 | 0.3.1 | 6 h | 3 | T-077, T-078 | Agendar desde la ficha muestra el conflicto antes de enviar; la agenda lista por día y la cancelación pide motivo |
| T-084 | Construir la captura de retroalimentación | Cinco competencias en escala 1 a 5 con texto de anclaje, recomendación y comentario; estado borrador, enviado y reenviado | ITV-03 | 0.3.1 | 6 h | 3 | T-079, T-080 | Reenviar muestra la versión 2 y el promedio ponderado se ve en la ficha sin recargar la página |
| T-085 | Construir la comparación de finalistas | Comparación lado a lado con filtro, promedio, días, canal y entrevistas; con menos de dos finalistas lo dice | ITV-07 | 0.3.1 | 6 h | 3 | T-082 | Con dos finalistas se comparan en columnas; con uno, la pantalla explica qué falta |

---

## 0.3.2 — Oferta y contrato

**Criterio de done:** una oferta fuera de banda se rechaza o se aprueba con motivo escrito; el contrato se registra con todos sus documentos, la vacante se cierra y la solicitud queda cubierta.

**Requisitos:** OFF-01 · OFF-02 · OFF-03 · OFF-04 · OFF-05 · CTR-01 · CTR-02 · CTR-03 · CTR-04 · CTR-05 · CTR-06 · CTR-07 · PIP-08

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-086 | Migrar oferta, contrato y documentos de contratación | `offer` única por postulación con salario, inicio, tipo, beneficios, motivo de override, estado y vencimiento; `contract` con archivo, hash, firma, firmante, tipo e inicio; `hiring_document` versionado por tipo; `tenant_setting.offer_letter_template` para la carta | OFF-01, OFF-03, OFF-04, CTR-01, CTR-02, CTR-04, CTR-07 | 0.3.2 | 6 h | 3 | T-051 | Una postulación tiene una sola oferta; un contrato no admite inicio anterior a la firma; un documento repite tipo y versión y no se inserta |
| T-087 | Crear la oferta desde la banda | `POST /applications/{id}/offer` toma salario, inicio, tipo y beneficios; si el salario no llega, usa el punto medio de la banda de la vacante | OFF-01 | 0.3.2 | 6 h | 3 | T-086 | Sin salario, la oferta nace con el punto medio exacto de la banda congelada; una segunda oferta para la misma postulación se rechaza |
| T-088 | Validar la banda y permitir el override con motivo | Un salario fuera de la banda devuelve `OFFER_OUT_OF_BAND`; un Aprobador puede sobrescribir con motivo escrito y el override queda auditado | OFF-02 | 0.3.2 | 6 h | 3 | T-087 | Fuera de banda sin motivo devuelve el código; con motivo de Aprobador la oferta se guarda y la auditoría nombra el override |
| T-089 | Extender la oferta con vencimiento | `POST /offers/{id}/extend` fija el vencimiento en los días hábiles configurados y la oferta pasa a `extended`; una fecha pasada se rechaza | OFF-03 | 0.3.2 | 5 h | 3 | T-087 | El vencimiento cae en el día hábil esperado; un vencimiento anterior a hoy no se escribe |
| T-090 | Registrar aceptación, rechazo o vencimiento | `POST /offers/{id}/response` guarda aceptación o rechazo con hora y evidencia; después del vencimiento la oferta pasa a `expired` y aceptar devuelve `OFFER_EXPIRED` | OFF-04 | 0.3.2 | 5 h | 3 | T-089 | Aceptar antes del vencimiento queda registrado; aceptar después devuelve `OFFER_EXPIRED` y la oferta queda vencida |
| T-091 | Generar la carta de oferta | `GET /offers/{id}/letter` genera un PDF con la plantilla del tenant y los datos de la oferta; sólo existe desde que la oferta se extendió | OFF-05 | 0.3.2 | 6 h | 3 | T-089 | El PDF abre y contiene puesto, salario, inicio y tipo; pedirlo antes de extender devuelve `VALIDATION_FAILED` |
| T-092 | Evaluar el checklist de documentos | `GET /applications/{id}/documents` arma el checklist desde los documentos de la plantilla de la vacante, con cada tipo presente, faltante u opcional y su archivo | CTR-01 | 0.3.2 | 5 h | 3 | T-086 | El checklist coincide con la plantilla; un tipo con archivo muestra el archivo y uno sin archivo queda faltante |
| T-093 | Subir documentos de contratación versionados | `POST /applications/{id}/documents` guarda el archivo con `IStorage` y las mismas reglas que un CV; cada carga del mismo tipo crea la versión siguiente | CTR-02 | 0.3.2 | 6 h | 3 | T-092 | El mismo tipo cargado dos veces produce versión 1 y versión 2; un ejecutable o un archivo de 16 MB se rechazan |
| T-094 | Registrar el contrato y cerrar la vacante | `POST /applications/{id}/contract` exige el checklist completo, guarda archivo, hash, fecha de firma, firmante, tipo e inicio, mueve la postulación a Contratado, descuenta la plaza y cierra vacante y solicitud en una transacción | CTR-03, CTR-04, CTR-06, CTR-07, PIP-08 | 0.3.2 | 8 h | 3 | T-093 | Sin un documento obligatorio devuelve `HIRING_DOCUMENTS_MISSING` con la lista; con todo, la última plaza cierra la vacante y marca la solicitud cubierta |
| T-095 | Verificar el hash del contrato | `GET /contracts/{id}/verify` recalcula el hash del archivo y devuelve `CONTRACT_TAMPERED` cuando no coincide | CTR-05 | 0.3.2 | 3 h | 2 | T-094 | El contrato intacto coincide; un archivo alterado en disco devuelve el código |
| T-096 | Construir la pantalla de la oferta | Crear, extender y responder; la banda se ve junto al salario y un valor fuera de banda ofrece el camino de override con motivo | OFF-01, OFF-02, OFF-03, OFF-04 | 0.3.2 | 6 h | 3 | T-090 | El punto medio aparece como valor inicial; fuera de banda pide motivo; el vencimiento y la respuesta se ven sin recargar |
| T-097 | Construir la pantalla del contrato | Checklist con obligatorios primero, carga de documentos, botón de registro deshabilitado con el motivo a la vista y verificación del hash | CTR-01, CTR-02, CTR-03, CTR-04, CTR-05, CTR-06, CTR-07 | 0.3.2 | 8 h | 3 | T-095 | Faltando un obligatorio el botón está deshabilitado y lista qué falta; al registrar se cierra la vacante; un hash alterado muestra la advertencia |

---

## 0.3.3 — Cierre del registro

**Criterio de done:** el contrato registrado se relee al recargar, la oferta se lee por su id, los archivos sobreviven a una reconstrucción del contenedor, y la suite de navegador cubre intake, embudo, entrevistas y el contrato reabierto.

**Requisitos:** OFF-04 · OFF-05 · CTR-04 · CTR-05 · CTR-07 · CVS-02 · CVS-04 · CVS-05 · CAN-01 · PIP-03 · ITV-03

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-098 | Releer el contrato registrado | `GET /contracts/{id}` devuelve el contrato con su hash y el estado de su vacante; la pantalla lo carga al abrir y sólo muestra el formulario de alta cuando no existe | CTR-04, CTR-05, CTR-07 | 0.3.3 | 6 h | 3 | T-097 | Recargar la pantalla muestra el contrato registrado y el botón de verificación, no el formulario de alta |
| T-099 | Leer una oferta por su id | `GET /offers/{id}` devuelve la oferta con su banda, estado, vencimiento y respuesta, y comparte la vista que ya usa la pantalla | OFF-04 | 0.3.3 | 3 h | 2 | T-087 | Leer una oferta por id devuelve lo mismo que la lectura por postulación |
| T-100 | Persistir los archivos fuera del contenedor | El compose monta `storage` en `/app/storage`; un archivo cargado antes de recrear el contenedor se sigue leyendo después | CVS-05 | 0.3.3 | 3 h | 2 | T-052 | Recrear el contenedor no borra el archivo y la verificación del contrato sigue coincidiendo |
| T-101 | Probar en navegador el intake y el alta | Un CV sube, se enruta a una vacante y se convierte en candidato con consentimiento; la cola y la ficha lo muestran | CVS-02, CVS-04, CAN-01 | 0.3.3 | 6 h | 3 | T-061 | La cola deja de listar la recepción y la ficha muestra la postulación |
| T-102 | Probar en navegador el embudo y las entrevistas | Una postulación se mueve por las etapas permitidas y una entrevista se agenda con panel y retroalimentación | PIP-03, ITV-03 | 0.3.3 | 8 h | 3 | T-069, T-083, T-084 | El embudo refleja el movimiento y la agenda muestra la entrevista con su promedio |
| T-103 | Probar en navegador el cierre | Se registra un contrato, se recarga su pantalla y se verifica el hash; la carta de la oferta se descarga | OFF-05, CTR-05, CTR-07 | 0.3.3 | 4 h | 3 | T-091, T-098 | Recargar conserva el contrato y la carta se descarga como PDF |

---

## 0.4.1 — El registro

**Criterio de done:** los cinco eventos del proceso envían correo con su plantilla y su intento queda registrado; siete reportes responden por rango; un candidato fuera de retención se anonimiza; y la auditoría, la historia del personal y el SLA se pueden consultar.

**Requisitos:** NOT-01 · NOT-02 · NOT-03 · NOT-04 · NOT-05 · RPT-01 · RPT-02 · RPT-03 · RPT-04 · RPT-05 · RPT-06 · RPT-07 · TEN-02 · AUD-02 · AUD-04 · ORG-13 · TPL-12 · CAN-05 · CAN-06 · CAN-07 · SCR-12 · SCR-13 · PIP-04 · PIP-05 · OFF-06 · SYS-08

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-104 | Administrar plantillas de notificación | `notification_template` con clave, idioma, asunto y cuerpo con variables; las plantillas de los cinco eventos y la de rechazo por etapa se siembran, y una variable faltante se ve como marcador, no como vacío | NOT-01, SCR-12 | 0.4.1 | 8 h | 3 | T-021 | Una plantilla creada se renderiza con sus variables; una variable desconocida queda visible; el rechazo elige la plantilla de su etapa |
| T-105 | Configurar SMTP y la identidad del remitente | `GET/PATCH /settings` guarda host, puerto, usuario, secreto cifrado y remitente por tenant; el envío de prueba reporta éxito o el código SMTP; el nombre, logo y reply-to salen en cada correo y en la cabecera | NOT-03, TEN-02 | 0.4.1 | 8 h | 3 | T-021 | El secreto no vuelve en la lectura; el envío de prueba distingue éxito de error; el correo lleva la identidad del tenant |
| T-106 | Enviar la cola y registrar cada intento | El worker lee `notification_log` pendientes, envía por SMTP y marca `sent`, `failed` o `skipped` con intento y detalle; el reintento incrementa el contador y se detiene en tres | NOT-02, NOT-04, NOT-05 | 0.4.1 | 8 h | 3 | T-104, T-105 | Un pendiente se envía y queda `sent` con su fecha; un fallo queda `failed` con el detalle; el cuarto intento ya no sale |
| T-107 | Notificar los cinco eventos del proceso | Recepción, rechazo, invitación, oferta y contrato encolan una notificación con su plantilla; un candidato bloqueado no recibe ninguna | NOT-02, CAN-07 | 0.4.1 | 6 h | 3 | T-106 | Cada evento deja una fila con su plantilla y destinatario; el candidato bloqueado no genera envío |
| T-108 | Vencer ofertas automáticamente | Un job marca las ofertas extendidas con vencimiento pasado como `expired` y encola una notificación por oferta, no una por corrida | OFF-06 | 0.4.1 | 4 h | 3 | T-106 | Una oferta vencida cambia a `expired` en la corrida; una segunda corrida no duplica el aviso |
| T-109 | Reportar embudo, tiempo de cobertura, costo y fuentes | Cuatro reportes por rango: embudo con conversión, días hábiles de aprobación a contrato, costo por contratación y efectividad por canal, con totales que cuadran | RPT-01, RPT-02, RPT-03, RPT-04 | 0.4.1 | 8 h | 3 | T-094 | El embudo suma las etapas; el tiempo excluye vacantes sin contrato; el costo muestra los ceros; las fuentes suman el total del embudo |
| T-110 | Aplicar SLA por etapa y marcar vencidas | `pipeline_stage.sla_days` editable; la tarjeta muestra los días hábiles excedidos y el conteo coincide con el reporte | PIP-04, PIP-05 | 0.4.1 | 6 h | 3 | T-069 | Cambiar el SLA cambia la marca; una postulación pasada muestra los días excedidos |
| T-111 | Reportar SLA, rechazos y bajas | Tres reportes por rango: cumplimiento por etapa con mediana y porcentaje, rechazos por motivo y etapa, y bajas por tipo, unidad y mes | RPT-05, RPT-06, RPT-07 | 0.4.1 | 8 h | 3 | T-110, T-094 | La mediana y el porcentaje cuadran con las postulaciones; los rechazos suman el total; las bajas suman las transiciones del periodo |
| T-112 | Construir la pantalla de reportes | Una pantalla con los siete reportes, su rango de fechas visible y su definición en una línea; tabla y exportación de lo que se ve | RPT-01, RPT-02, RPT-03, RPT-04, RPT-05, RPT-06, RPT-07 | 0.4.1 | 6 h | 3 | T-109, T-111 | Cambiar el rango recalcula; cada reporte declara su periodo y su definición |
| T-113 | Borrar y bloquear candidatos | `POST /candidates/{id}/erase` anonimiza los campos, borra sus archivos, conserva la historia con actor anónimo y escribe auditoría; `blocked` impide notificar y crear postulación (`CANDIDATE_BLOCKED`) | CAN-05, CAN-07 | 0.4.1 | 6 h | 3 | T-057 | Tras borrar, el correo y el teléfono no se leen y los archivos no están; un bloqueado no recibe aviso y el alta devuelve el código |
| T-114 | Barrer candidatos fuera de retención | Un job anonimiza a los candidatos sin interacción durante los meses de retención del tenant y reporta cuántos procesó | CAN-06 | 0.4.1 | 5 h | 3 | T-113 | El candidato fuera del periodo queda anonimizado; el reporte cuenta solo los procesados |
| T-115 | Exportar los datos del tenant | `POST /exports` entrega candidatos, postulaciones y contratos en CSV más los archivos en zip, con manifiesto de conteos | SYS-08 | 0.4.1 | 5 h | 3 | T-097 | El zip abre, el manifiesto cuadra con las filas y los archivos exportados son los del tenant |
| T-116 | Consultar e inspeccionar la auditoría | `GET /audit` filtra por actor, entidad, id y rango, más nuevo primero; `GET /audit/{id}` muestra antes, después y motivo | AUD-02, AUD-04 | 0.4.1 | 5 h | 3 | T-021 | Cada filtro devuelve exactamente sus filas; una entrada muestra los dos snapshots y el motivo |
| T-117 | Guardar la historia del personal | Los cambios de puesto y unidad de un empleado se listan con valor anterior, nuevo, actor y fecha, sin editar la fila del empleado | ORG-13 | 0.4.1 | 5 h | 3 | T-025 | Un cambio de puesto aparece en la historia con los dos valores y el actor |
| T-118 | Clonar una plantilla de puesto | `POST /job-templates/{id}/clone` crea una copia independiente en versión 1 con responsabilidades, habilidades y documentos, y cero vacantes | TPL-12 | 0.4.1 | 3 h | 2 | T-023 | La copia conserva el contenido, nace en versión 1 y editar una no toca la otra |
| T-119 | Reabrir una postulación rechazada | `POST /applications/{id}/reopen` devuelve la postulación a su etapa anterior, registra quién y por qué, y no borra el rechazo | SCR-13 | 0.4.1 | 4 h | 3 | T-068 | Reabrir deja la etapa anterior, la transición y el rechazo anteriores intactos |
| T-120 | Construir la pantalla de configuración | Una pantalla con el registro del tenant, SMTP y envío de prueba, logo y las plantillas de correo; el secreto se escribe y no se vuelve a mostrar | NOT-01, NOT-03, TEN-02 | 0.4.1 | 8 h | 3 | T-104, T-105 | El envío de prueba muestra éxito o el código; el logo aparece en la cabecera; una plantilla se edita y se guarda |
| T-121 | Construir la pantalla de auditoría | Consulta con filtros por actor, entidad, id y rango, más nuevo primero; una entrada muestra antes/después y motivo | AUD-02, AUD-04 | 0.4.1 | 6 h | 3 | T-116 | El filtro devuelve sus filas; la entrada muestra los dos snapshots y el motivo |

---

## 0.5.1 — El producto

**Criterio de done:** un host limpio instala el servicio y lo deja respondiendo por HTTPS sin Docker ni internet; una licencia firmada activa la instalación y una vencida la bloquea con `LICENSE_INVALID`; la actualización aplica migraciones y el rollback vuelve con el respaldo; y un administrador sin segundo factor no entra.

**Requisitos:** TEN-05 · IAM-09 · SYS-04 · SYS-05 · SYS-06 · SYS-07

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-122 | Validar una licencia firmada y bloquear el acceso | La licencia es un archivo JSON firmado con la clave pública de la instalación: tenant, asientos, emisión y vencimiento; la validación ocurre al leer y al entrar, sin abrir conexiones; una firma o fecha inválida responde `LICENSE_INVALID` y el ingreso se niega | TEN-05 | 0.5.1 | 8 h | 3 | T-021 | Una licencia vencida o alterada bloquea el acceso con `LICENSE_INVALID`; una válida deja entrar; la prueba corre con la red bloqueada |
| T-123 | Activar la licencia desde disco y mostrar su estado | `POST /license/activate` copia el archivo a la ruta configurada, lo valida y devuelve el estado; la pantalla `License` muestra asientos, emisión y vencimiento exactos, y el código cuando la licencia no sirve | TEN-05, SYS-07 | 0.5.1 | 6 h | 3 | T-122 | Activar un archivo válido cambia el estado sin reiniciar; uno alterado no se guarda; la pantalla enseña asientos y fecha exacta |
| T-124 | Inscribir y exigir el segundo factor de los administradores | TOTP con secreto cifrado y reto en `POST /auth/login`; la inscripción devuelve secreto y URI `otpauth` y solo lo guarda tras verificar un código; los endpoints de inscripción, confirmación y verificación se agregan al contrato con su conteo; un administrador sin factor confirmado no entra y el resto puede activarlo | IAM-09 | 0.5.1 | 8 h | 3 | T-005, T-015 | Un administrador sin factor recibe el reto y no obtiene sesión; con el código entra; el ticket de inscripción no sirve como sesión |
| T-125 | Construir el acceso con segundo factor y su inscripción | La pantalla de acceso pide el código después de la contraseña y muestra el estado del reto; la inscripción enseña el secreto y el URI `otpauth` y confirma con un código | IAM-09 | 0.5.1 | 6 h | 3 | T-009, T-124 | La contraseña sola no abre la sesión de un administrador; la inscripción confirma y el secreto se muestra una única vez |
| T-126 | Publicar un paquete versionado y guardar el esquema | El script de publicación produce el paquete autocontenido con versión, binario, worker y sumas; al arrancar aplica migraciones pendientes y se niega con `SCHEMA_AHEAD` cuando la base va adelante del binario | SYS-04 | 0.5.1 | 6 h | 3 | T-002, T-008 | El paquete declara su versión y migración; una base adelantada no arranca y registra `SCHEMA_AHEAD` |
| T-127 | Escribir y probar el rollback | El procedimiento restaura el respaldo previo, arranca el binario anterior y verifica salud y versión; los comandos quedan en `OPERATIONS.md` con la ventana de pérdida de datos declarada | SYS-05 | 0.5.1 | 4 h | 3 | T-010, T-126 | Un ensayo vuelve a la versión anterior con el respaldo y la salud responde; la guía lleva los comandos y la duración medida |
| T-128 | Instalar como servicio en Windows y Linux | Publicación autocontenida por sistema, unidad de systemd y servicio de Windows, certificado y carpetas de datos; la guía cubre un host limpio sin Docker ni internet | SYS-06 | 0.5.1 | 8 h | 3 | T-002 | El servicio arranca en un host limpio, responde por HTTPS y la guía se sigue de principio a fin en menos de 60 minutos |
| T-129 | Ensayar la instalación, la actualización y el rollback | Una corrida cronometrada en host limpio: instalar, activar la licencia sin red, actualizar con migraciones, revertir con el respaldo y anotar cada duración; los huecos vuelven a las guías | SYS-05, SYS-06, SYS-07 | 0.5.1 | 4 h | 3 | T-123, T-127, T-128 | Las tres etapas se completan en el host limpio, con duración anotada y sin conexiones salientes |

---

## 1.0.0 — La operación hospedada

**Criterio de done:** dos tenants viven en un solo despliegue, cada uno resuelto por su host sobre la misma base con RLS; el alta crea catálogos, administrador y prefijo de almacenamiento; uno se exporta y se elimina sin tocar al otro; y un tenant puede entrar por su directorio OIDC sin perder la contraseña local.

**Requisitos:** TEN-07 · IAM-08

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-130 | Resolver el tenant por host | El host de la petición se convierte en el tenant de la sesión: se quita el dominio base configurado, se busca el slug en caché y se ata la transacción; `Tenant:Slug` queda como respaldo on-premise; `/health/version` informa el tenant resuelto | TEN-07 | 1.0.0 | 8 h | 3 | T-021, T-128 | Dos hosts del mismo proceso resuelven tenants distintos; un host desconocido responde 404; el on-premise sigue funcionando con `Tenant:Slug` |
| T-131 | Provisionar un tenant hospedado | `--provision` acepta `--host` y escribe el prefijo de almacenamiento del tenant; siembra catálogos, roles y primer administrador; el almacenamiento vive bajo `tenants/<id>/`; el administrador entra en su host de inmediato y un segundo alta con el mismo slug falla sin tocar al primero | TEN-07 | 1.0.0 | 8 h | 3 | T-130, T-007 | El alta crea tenant, catálogos, administrador y prefijo; el administrador entra en su host; repetirla no modifica al tenant existente |
| T-132 | Exportar y eliminar un tenant | Un comando de plataforma reutiliza el zip de exportación y otro elimina un tenant en orden de dependencias, borra su prefijo de almacenamiento y deja el rastro de auditoría; la eliminación exige confirmación explícita y se niega si el host está siendo servido | TEN-07 | 1.0.0 | 6 h | 3 | T-131, T-115 | El zip abre con el manifiesto; tras eliminar, el host responde 404 y el otro tenant conserva filas y archivos |
| T-133 | Probar el aislamiento de dos tenants en un despliegue | Prueba con dos hosts sobre la misma base: la misma dirección existe en ambos como cuentas distintas, ninguna lectura cruza filas y el pool liga el tenant por petición sin arrastrarlo a la siguiente | TEN-07 | 1.0.0 | 6 h | 3 | T-130, T-131 | Cada host ve solo sus filas; la misma dirección en dos tenants son dos cuentas; una conexión reutilizada no filtra el tenant anterior |
| T-134 | Iniciar sesión con el directorio del tenant | Configuración OIDC por tenant (emisor, cliente y secreto cifrado), flujo de código con PKCE, validación del token de identidad y liga por `external_subject`; un tenant sin configuración conserva la contraseña; los endpoints entran al contrato con su conteo | IAM-08 | 1.0.0 | 8 h | 3 | T-130, T-005, T-021 | Un tenant con emisor entra por OIDC y liga la cuenta; uno sin configuración conserva la contraseña; un token alterado se rechaza |
| T-135 | Configurar el directorio en la pantalla | La configuración gana la sección del directorio: emisor, cliente y secreto de escritura única, prueba del emisor y el botón de acceso que solo aparece cuando hay configuración; el e2e entra por un emisor de prueba | IAM-08 | 1.0.0 | 4 h | 3 | T-134, T-009 | El secreto no vuelve en la lectura; el botón del directorio aparece solo con configuración; el e2e entra por el emisor de prueba |

---

## 1.1.0 — El cierre de operación

**Criterio de done:** un administrador con segundo factor que entra por el directorio también entrega el código; el worker espera a que el API haya migrado; el flujo OIDC se prueba contra un emisor real; y los servicios se instalan en un host limpio elevado, con duración anotada.

**Requisitos:** IAM-08 · IAM-09 · SYS-06 · SYS-07

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-136 | Exigir el segundo factor sobre el directorio | El intercambio OIDC, después de ligar la cuenta, devuelve un reto si la cuenta tiene TOTP en vez de una sesión; el acceso pide el código y lo verifica con el mismo endpoint MFA; una cuenta sin factor entra directo | IAM-09 | 1.1.0 | 8 h | 3 | T-124, T-134 | Un administrador con MFA que entra por el directorio recibe el paso del código y no obtiene sesión sin él; una cuenta sin factor entra directo |
| T-137 | Coordinar el arranque del worker con el API | El compose arranca el worker solo con el API saludable; la unidad Linux espera `/health/ready` antes de ejecutar y el servicio de Windows ya depende del API; el worker conserva su reintento como red de seguridad | SYS-06 | 1.1.0 | 4 h | 3 | T-106, T-128 | El worker no consulta el esquema antes de que el API lo haya migrado; el arranque deja de registrar el error de columna |
| T-138 | Probar el directorio contra un emisor real | Un perfil de compose levanta un emisor OIDC de verdad con su reino y cliente; el e2e configura el tenant, entra por el formulario del emisor y vuelve con la sesión; el perfil y los datos quedan documentados y limpios | IAM-08 | 1.1.0 | 8 h | 3 | T-134, T-135 | El e2e entra por un emisor real con discovery, JWKS y token; el tenant queda sin configuración al terminar |
| T-139 | Instalar los servicios en un host limpio elevado | La instalación se ejecuta con permisos de administrador en un host o sandbox limpio: alta de los dos servicios, dependencia del worker, tarea de respaldo y salud; la duración se anota en la guía | SYS-06, SYS-07 | 1.1.0 | 6 h | 3 | T-128, T-137 | Los servicios quedan registrados y corriendo, el worker espera al API y el respaldo queda programado; la duración está en la guía |

---

## 1.2.0 — Endurecimiento

**Criterio de done:** el e2e de Linux y CI corre los 40 casos; las cabeceras y los límites están activos; la cuota rechaza el exceso; los logs son JSON con correlación; el contrato se compara con las rutas; y el restore/rollback de 1.1.0 y la instalación Windows elevada quedan cronometrados.

**Requisitos:** NFR-2.4 · NFR-4.1 · NFR-5.5 · NFR-6.3 · NFR-6.5 · NFR-8.1 · NFR-8.2 · SYS-03 · SYS-05 · SYS-06

| ID | Tarea | Descripción | Traza | Release | Horas | Puntos | Depende de | Terminado cuando |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| T-140 | Alinear el e2e de Linux y CI | `scripts/e2e.sh` iguala a `e2e.ps1`: desactiva MFA para el suite, apunta la licencia de desarrollo, reinicia filas, siembra catálogos, levanta el emisor real y corre los 40 casos; el job de GitHub deja de depender de supuestos locales | NFR-8.4, SYS-06 | 1.2.0 | 4 h | 3 | T-138 | El script corre 40/40 en un runner limpio; el emisor real se levanta o el spec se omite con aviso |
| T-141 | Cabeceras de seguridad y límites | CSP, HSTS, `nosniff`, `frame-ancestors` y `referrer-policy` en todas las respuestas; rate limit en login, refresh y portal; escaneo TLS 1.2+; el proxy deja de ser el único que los aporta | NFR-4.1 | 1.2.0 | 8 h | 3 | T-128 | Una respuesta del API trae las cabeceras; el sexto intento de login queda limitado; TLS 1.0 se rechaza |
| T-142 | Cobrar la cuota de almacenamiento | La escritura suma el tamaño por tenant y rechaza el exceso con `STORAGE_QUOTA_EXCEEDED`; prueba de 10 GB y de archivo de 15 MB; `backup_hour` y `backup_destination` se conectan o se retiran | NFR-2.4, NFR-6.5 | 1.2.0 | 8 h | 3 | T-115 | Pasar la cuota devuelve el código y no escribe; no quedan ajustes muertos |
| T-143 | Logs estructurados y correlación | Consola JSON en API y worker, correlación por petición en cada línea, sin PII; escaneo de email, teléfono y nombre sobre un flujo completo | NFR-6.3, NFR-5.5 | 1.2.0 | 6 h | 3 | T-106 | Una línea de log es JSON con `correlationId`; el escaneo de PII da cero |
| T-144 | Contrato contra rutas | Inventario de `EndpointDataSource` comparado con OpenAPI: una operación sin ruta o una ruta sin operación falla. La cobertura de caminos críticos se mide y se reporta; el umbral queda como ratchet | NFR-8.1, NFR-8.2 | 1.2.0 | 8 h | 3 | T-001 | El build falla si el contrato y las rutas se separan; la cobertura se reporta (Application 75.9%, Domain 80.9%) y su umbral se cierra en 2.0.1 |
| T-145 | Ensayar restore/rollback 1.1.0 y Windows elevado | Restore y rollback cronometrados sobre 1.1.0 en host limpio; instalación Windows con servicios reales; duración y conteos anotados en la guía | SYS-03, SYS-05, SYS-06 | 1.2.0 | 8 h | 3 | T-139 | El log trae duración y filas recuperadas; los dos servicios de Windows quedan registrados y corriendo |

T-140 a T-144 están cerradas. El umbral de cobertura de T-144 quedó como ratchet: `scripts/coverage/thresholds.json` fija Application 81.0% y Domain 80.0%, `scripts/coverage/check.py` combina los Cobertura de unitarias, contrato y todos los lotes de integración y `test-integration.ps1 -Coverage` (y CI) falla si uno baja. La medición al cerrarlo fue Application 81.5% (5798/7118 líneas) y Domain 80.4% (2043/2541), por encima del 80% de NFR-8.1. El rollback de T-145 se ensayó el 2026-12-14 contra el paquete 1.1.0 en una base limpia (8.3 s total, `/health/version` 1.1.0) y dejó corregido el manejo de stderr en `rollback.ps1`; el ensayo elevado de los dos servicios de Windows quedó automatizado en `scripts/rehearse-windows-services.ps1` y está pendiente de ejecutarse con permisos de administrador. El plan de V2 está en [`V2-TASKS.md`](V2-TASKS.md).

---

## Releases declaradas

No queda ninguna del roadmap: `1.0.0` era la última y ya está completa. `1.1.0` cerró los huecos operativos de 1.0.0. `1.2.0` es el endurecimiento, liberado con un pendiente anotado: el alta de los servicios Windows con permisos elevados (ensayo automatizado en `scripts/rehearse-windows-services.ps1`). `V2` es el siguiente ciclo; su plan está en [`V2-TASKS.md`](V2-TASKS.md) y arranca en `2.0.1`.
