# Registro de decisiones

Documento de trabajo. Registra qué se decidió, **qué alternativa se rechazó** y qué documentos cambiaron. No se traduce y no se edita: una decisión nueva se añade como respuesta fechada o, si contradice un ADR aceptado, se emite un ADR que supera al anterior.

**Proyecto:** Sistema de Reclutamiento. **Clave de trabajo:** Cantera. **Fecha de apertura:** 2026-11-24.

---

## 1. Auditoría de premisas

### 1.1 Las tres premisas primarias

| Premisa | Respuesta | Consecuencia |
| :--- | :--- | :--- |
| **Quién lo construye** | Una persona, tiempo parcial, con IA | El roadmap se secuencia, no se paraleliza. CRUD comprime ~2.5×; multi-tenancy, instalador y actualizaciones comprimen ~1.3×. Sin deadline, los riesgos son abandono y sobre-ingeniería |
| **Para quién es** | Producto comercial con licencia perpetua. El cliente hospeda, o lo hospedamos nosotros | El producto debe correr sin nosotros y sin internet. Un check de licencia que llama a casa es un riesgo del cliente, no una protección |
| **Dónde corre** | On-premise o nube, según el cliente | Portabilidad es requisito duro. Dos topologías son 1.5× la operación de una |

### 1.2 Premisa falsa

**"Sin deadline"** es incompatible con **"venta lifetime a clientes"**. El deadline lo pone el primero que firma. Si no se pone desde dentro, lo pone el cliente y con él el alcance.

### 1.3 La aritmética que no se sostiene

| Concepto | Horas |
| :--- | :--- |
| Núcleo del producto: 17 módulos, ~40 tablas | 550 – 650 |
| Multi-tenancy con aislamiento probado | + 60 |
| Instalador, actualizador y licenciamiento offline | + 90 |
| **Total a producto vendible** | **700 – 800** |

A 12 h por semana son 58 semanas de construcción pura y unas 70 con integración. A 20 h por semana, unas 42.

**Hallazgo:** vender "lifetime" antes de que exista el producto genérico convierte cada cliente nuevo en un proyecto a medida. La secuencia defendible es: el cliente 1 financia y acota el primer corte; el producto genérico llega con dos instalaciones funcionando. Por eso el plan es **ola progresiva**: `v0.0` y `v0.1` están desglosadas en tareas; el resto se declara y se re-descompone al abrirse.

### 1.4 Asunciones marcadas

| Suposición | Estado |
| :--- | :--- |
| Los candidatos **no** tienen cuenta ni acceso al sistema | `[ASSUMED]` confirmado por P27 |
| La firma del contrato se **registra**, no se ejecuta | `[ASSUMED]` confirmado por P04 |
| El idioma del producto es español; los documentos técnicos, inglés | `[ASSUMED]` confirmado por P13 |
| Una sola empresa por instalación single-tenant; varias en el modo hospedado | Derivado de P02 y P03 |

---

## 2. Registro

Tiers por poder de bloqueo, no por tema. El registro tiene 38 preguntas en siete tiers.

### Tier 0 — Bloquea todo

| ID | Pregunta | Recomendación | Respuesta | Estado |
| :--- | :--- | :--- | :--- | :--- |
| P01 | Stack definitivo | .NET 10 + React 19 + PostgreSQL 18 + EF Core | Aceptada | Cerrada |
| P02 | Estrategia de tenancy | Un esquema, `tenant_id` + RLS desde la migración 1 | Aceptada | Cerrada |
| P03 | Topología de v0.1 | On-premise single-tenant; SaaS desde v1.0 | Aceptada | Cerrada |
| P04 | Qué es "firma de contrato" | Registro probatorio; integración legal después | Aceptada | Cerrada |
| P05 | Canal de recepción de CV | Buzón IMAP dedicado + carga manual | Aceptada | Cerrada |
| P06 | Frontera del producto | Termina en contrato registrado; onboarding fuera | Aceptada | Cerrada |

**Respuesta P01 (2026-11-24).** ASP.NET Core publicado como servicio autocontenido, React + Vite, PostgreSQL 18, EF Core. Razón: la instalación on-premise no puede depender de Docker Desktop (licencia de pago en empresas grandes) ni de un runtime de Node en la máquina del cliente. Costo asumido: se abandona la convención NestJS del resto de este repositorio; se documenta en ADR-0001.

**Respuesta P02 (2026-11-24).** Un solo esquema con `tenant_id` en toda tabla y RLS de PostgreSQL desde la primera migración. Razón: retrofittear aislamiento es reescribir cada query; RLS convierte el aislamiento en garantía del motor. Consecuencia: una instalación single-tenant lleva exactamente un tenant y la prueba de aislamiento corre igual en ambos modos.

**Respuesta P03 (2026-11-24).** v0.1 solo on-premise. El modo hospedado multi-tenant se construye sobre las mismas piezas en v1.0. Razón: dos topologías simultáneas para una persona part-time es el modo de falla más probable.

**Respuesta P04 (2026-11-24).** Se guarda el PDF firmado, su hash, la fecha, el firmante y el origen. Consta que se firmó; no se firma dentro del sistema. Razón: la firma electrónica avanzada exige proveedor, sellado de tiempo y conservación probatoria — es un proyecto propio. Se deja el puerto `IContractSignatureProvider` para no cerrar la puerta. ADR-0003.

**Respuesta P05 (2026-11-24).** Buzón dedicado por tenant + carga manual. Razón: un formulario público añade antivirus, límite de tasa, captcha y adjuntos grandes; es una superficie de ataque completa antes de tener un cliente. El buzón conserva el flujo real de RRHH: reenviar el CV.

**Respuesta P06 (2026-11-24).** El sistema termina cuando la vacante queda llena y el contrato registrado. El alta del empleado, el expediente y el onboarding son otro dominio.

### Tier 1 — Antes de la primera migración

| ID | Pregunta | Recomendación | Estado |
| :--- | :--- | :--- | :--- |
| P07 | Identificadores | UUIDv7 en todas las tablas | Cerrada |
| P08 | Dinero | `NUMERIC(19,4)`, moneda por tenant, sueldo bruto mensual | Cerrada |
| P09 | Tiempo | `TIMESTAMPTZ` en UTC; zona del tenant para presentar y para SLA | Cerrada |
| P10 | Archivos | S3-compatible tras `IStorage`; MinIO on-prem, volumen local como respaldo | Cerrada |
| P11 | Autenticación | Local + OIDC/LDAP opcional por tenant | Cerrada |
| P12 | RBAC | 5 roles fijos + permisos por módulo | Cerrada |
| P13 | Idioma | UI español MX; documentos técnicos en inglés | Cerrada |
| P14 | Auditoría | `audit_log` append-only con actor, entidad, antes/después, IP | Cerrada |

### Tier 2 — Seguridad y operación

| ID | Pregunta | Recomendación | Estado |
| :--- | :--- | :--- | :--- |
| P15 | Retención de candidatos | 24 meses desde el último contacto; aviso de privacidad al recibir | Cerrada |
| P16 | Respaldo | RPO 24 h, RTO 8 h; restauración cronometrada antes de v0.1 | Cerrada |
| P17 | MFA | Opcional; obligatorio para administradores | Cerrada |
| P18 | Actualización on-premise | Paquete versionado, migraciones automáticas, rollback documentado | Cerrada |
| P19 | Licenciamiento | Archivo firmado, validación offline, sin llamada a casa | Cerrada |
| P20 | Cifrado en reposo | Cifrado de archivos con clave por tenant; volumen del cliente como segunda capa | Cerrada |
| P21 | Correo saliente | SMTP configurable por tenant; sin proveedor obligatorio | Cerrada |

### Tier 3 — Parámetros de negocio

| ID | Pregunta | Recomendación | Estado |
| :--- | :--- | :--- | :--- |
| P22 | Etapas del pipeline | 8 etapas por defecto, configurables; SLA en días hábiles | Cerrada |
| P23 | Cadena de aprobación | 2 niveles: jefe directo + dirección; configurable a 1 | Cerrada |
| P24 | Scorecard | 5 competencias, escala 1–5, pesos configurables, promedio ponderado | Cerrada |
| P25 | Vigencia de oferta | 5 días hábiles, configurable | Cerrada |
| P26 | Parseo de CV con LLM | Fuera de v0.1; extracción asistida en v0.3 | Cerrada |

### Tier 4 — Alcance y entrega

| ID | Pregunta | Recomendación | Estado |
| :--- | :--- | :--- | :--- |
| P27 | Portal de candidatos | Fuera de v1.0; los candidatos no tienen cuenta | Cerrada |
| P28 | Integraciones | Fuera: bolsas de trabajo, calendario, antecedentes. Solo export ICS en v0.2 | Cerrada |
| P29 | Móvil | Web responsive; sin app nativa | Cerrada |
| P30 | Reportes | 6 reportes en v1.0 | Cerrada |
| P31 | Cierre de v0.1 | Un reemplazo real completo de punta a punta, con tiempos medidos, y un segundo caso que falla y queda escrito | Cerrada |

### Tier 5 — Menor

| ID | Pregunta | Recomendación | Estado |
| :--- | :--- | :--- | :--- |
| P32 | Nombre del producto | "Cantera" como clave de trabajo; verificar colisión antes de v0.1 | Abierta con fecha |
| P33 | Política de archivo | `docs/archive/`, nada se borra | Cerrada |

### Tier 6 — Añadidas por el reframe y por los catálogos

| ID | Pregunta | Recomendación | Estado |
| :--- | :--- | :--- | :--- |
| P34 | Modo de plan | Ola progresiva: v0.0 y v0.1 con tareas; v0.2–v1.0 declaradas | Cerrada |
| P35 | Publicación en LinkedIn, Indeed, Facebook | Plantilla por canal + registro manual (fecha, URL, estado). Sin API de bolsas en v1.0 | Cerrada |
| P36 | "Cargo al que reporta" | Catálogo de cargos con línea de reporte; el jefe directo se deriva de ahí | Cerrada |
| P37 | Documentos de contratación | Catálogo de tipos + conjunto por plantilla de puesto, obligatorio u opcional; cierre bloqueado si falta un obligatorio | Cerrada |
| P38 | Quién responde el cuestionario de ingreso | v0.2: el reclutador captura las respuestas. La plataforma para el postulante queda fuera y se declara como producto siguiente | Cerrada |
| P39 | Catálogo organizacional | Registro mínimo de personal: empleado, puesto, unidad, jefe y estado. No es un maestro de RRHH ni se sincroniza con nómina | Cerrada |
| P40 | Bajas y solicitudes de reemplazo | La baja se registra con tipo voluntaria o involuntaria; la requisición de reemplazo apunta al empleado dado de baja y hereda puesto y fecha | Cerrada |

**Razón P35.** Las APIs de publicación de LinkedIn e Indeed requieren aprobación de partner y contrato; Facebook no publica empleos en su API pública. Una plantilla que genera el texto y un registro de dónde se publicó resuelve el 100% del problema de control sin depender de nadie. ADR-0004.

**Razón P36.** El jefe directo no se captura: se deriva de la línea de reporte del cargo. Eso elimina el campo que siempre se llena mal y hace que la aprobación de la requisición tenga un responsable verificable.

**Razón P37.** Un documento obligatorio faltante es la causa más común de un contrato que no se puede cerrar. El sistema lo bloquea en lugar de avisar.

**Razón P38.** Un cuestionario que el propio postulante responde exige una superficie pública con caducidad, límite de tasa, reenvío y soporte de identidad — el mismo problema que se evitó con el canal de CV (P05). El reclutador ya habla con el candidato en el filtro; capturar ahí las respuestas cuesta un formulario y no abre nada. La definición del cuestionario es reutilizable por la plataforma futura sin tocar este diseño.

**Razón P39.** Sin registro de personal, "quién solicitó el cambio de un dependiente" se responde con texto libre y "quién es el jefe directo" se captura a mano en cada requisición, que es el campo que siempre se llena mal. El registro se limita a lo que el proceso de reclutamiento necesita: identidad laboral, puesto, unidad, línea de reporte y estado. No guarda salario, expediente, incapacidades ni datos de nómina; eso pertenece a otro sistema y la frontera está escrita en la clase de datos.

**Razón P40.** Distinguir una baja voluntaria de una involuntaria cambia el reporte y la conversación con dirección, y una requisición de reemplazo que apunta a un empleado real no puede inventarse. La baja libera el puesto y dispara la posibilidad de reemplazo; no lo dispara sola, porque la decisión de reponer la plaza sigue siendo del comité.

---

## 3. Documentos afectados por cada respuesta

| Respuesta | Documentos que cambian |
| :--- | :--- |
| P01 | ARCHITECTURE, SCAFFOLD, OPERATIONS, DEPENDENCIAS, agent-docs/STACK, ADR-0001 |
| P02 | SCHEMA, ARCHITECTURE, SECURITY, ADR-0002 |
| P03 | ROADMAP, TASKS, OPERATIONS, ADR-0002 |
| P04 | REQUIREMENTS (CTR), SPEC, SECURITY, ADR-0003 |
| P05 | REQUIREMENTS (CVS), API, SECURITY, FLOWS, ADR-0004 |
| P06 | REQUIREMENTS (alcance), GLOSSARY, ROADMAP |
| P35 | REQUIREMENTS (TPL, JOB), SCHEMA, API, UI |
| P36 | REQUIREMENTS (ORG), SCHEMA, FLOWS |
| P37 | REQUIREMENTS (TPL, CTR), SCHEMA, SPEC |
| P38 | REQUIREMENTS (SCR), SCHEMA, ARCHITECTURE, UI, SPEC, ADR-0008 |

---

## 4. Estado del registro

```
Tier 0  [######]   6 de 6    cerrado
Tier 1  [######]   8 de 8    cerrado
Tier 2  [######]   7 de 7    cerrado
Tier 3  [######]   5 de 5    cerrado
Tier 4  [######]   5 de 5    cerrado
Tier 5  [######]   2 de 2    cerrado
Tier 6  [######]   7 de 7    cerrado
─────────────────────────────────────
TOTAL   [######]  40 de 40
```

### Abierto con fecha

| Tema | Dueño | Fecha límite | Por qué espera |
| :--- | :--- | :--- | :--- |
| Nombre definitivo del producto (P32) | Autor | Antes de v0.1 | Requiere búsqueda de marca y de dominio; no bloquea el diseño |
| Proveedor de firma electrónica (si algún cliente lo exige) | Autor | Al cerrar el cliente 1 | El puerto existe; la integración es un ADR nuevo |
| Objetivo de uptime del modo hospedado | Autor | Antes de v1.0 | Sin clientes hospedados no hay compromiso que medir |
