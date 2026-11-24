# Riesgos

Matriz probabilidad × impacto, señal temprana y plan de mitigación. Un riesgo sin señal temprana es una desgracia anunciada, no un riesgo gestionado.

**Relacionados:** [`ROADMAP.md`](ROADMAP.md) · [`ACLARACIONES.md`](ACLARACIONES.md) · [`OPERATIONS.md`](OPERATIONS.md)

---

## 1. Matriz

Probabilidad (P) e impacto (I): **A** alto, **M** medio, **B** bajo.

```
        IMPACTO
        B       M       A
      +-------+-------+-------+
   A  | R-15  | R-03  | R-01  |
      |       | R-05  | R-02  |
P     |       | R-07  |       |
      |       | R-11  |       |
      |       | R-13  |       |
      +-------+-------+-------+
   M  |       | R-08  | R-04  |
      |       | R-12  | R-06  |
      |       |       | R-10  |
      |       |       | R-16  |
      +-------+-------+-------+
   B  |       | R-14  | R-09  |
      +-------+-------+-------+
```

## 2. Registro

| ID | Riesgo | P | I | Señal temprana | Mitigación | Contingencia |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| R-01 | Abandono: una persona, tiempo parcial, sin deadline | A | A | Dos semanas sin commit; la ola se re-estima al alza dos veces | Ola progresiva con cierres demostrables; el criterio de done de v0.1 incluye un caso que falla, escrito; presupuesto de horas por semana visible | Congelar alcance en lo entregado y vender solo lo que corre |
| R-02 | El cliente 1 impone onboarding, nómina o expediente | A | A | La primera reunión menciona "y también…" tres veces | Frontera escrita en REQUIREMENTS y en el contrato; el onboarding tiene precio y fecha propios | Un segundo producto, no una release de este |
| R-03 | El buzón del cliente exige OAuth moderno y no acepta contraseña de aplicación | A | M | El cliente no encuentra la opción de contraseña de aplicación | MailKit soporta OAuth; la configuración se documenta como variante de v0.2.1 | Captura manual hasta implementar OAuth; el proceso no se detiene |
| R-04 | Un cliente exige firma electrónica legal | M | A | Su área legal rechaza un PDF firmado y escaneado | Puerto `IContractSignatureProvider` desde el día uno; costo y plazo separados | Integración con proveedor como ADR y como proyecto aparte |
| R-05 | Los CV llegan en formatos y nombres que rompen la ingesta | A | M | Más de 10% de la cola queda `unrouted` sin motivo claro | Validación por contenido, deduplicación, cola visible con motivo; el rechazo nunca es silencioso | Carga manual como salida universal |
| R-06 | El modo hospedado multi-tenant se vuelve una reescritura | M | A | La prueba de aislamiento falla al agregar una tabla nueva | `tenant_id` y RLS desde la migración 1; prueba de aislamiento en cada CI | Retrasar v1.0 y vender solo on-premise |
| R-07 | La instalación en el servidor del cliente falla por permisos, TLS o puertos | A | M | El checklist de instalación se salta pasos "porque el proveedor no deja" | Runbook de 10 pasos con verificación por paso; instalación ensayada en un host limpio antes de cada venta | Instalación asistida remota, con costo |
| R-08 | La interfaz parece genérica porque no hay diseñador | M | M | El equipo pide "algo más moderno" y la respuesta es un degradado | Design system derivado del expediente, con prohibiciones verificadas por máquina | Auditoría anti-slop como puerta asesora en cada release |
| R-09 | Aviso de privacidad o retención mal implementados | B | A | Una solicitud de borrado tarda más de 30 días o no hay evidencia | Consentimiento no nulo en la base, barrido programado, borrado con auditoría | Asesoría legal externa antes de la primera venta |
| R-10 | Una sola persona sabe cómo funciona todo | M | A | El runbook tiene pasos "pregúntame" | Documentación verificada por máquina; runbook escrito para el que está cansado a las 11 p.m. | Contratar soporte de guardia solo cuando haya ingresos |
| R-11 | El cliente espera lectura automática de CV | A | M | "¿Y esto me llena los datos solo?" en la demo | Declarado fuera de v1.0 con su disparador (200 CV al mes) | Extracción asistida en v0.3, o integración con un servicio |
| R-12 | Las definiciones de los reportes se discuten después de construirlos | M | M | Dos áreas piden el mismo reporte con definiciones distintas | Cada reporte declara su definición en una línea bajo el título; `time-to-fill` está definido en el glosario | Un reporte nuevo, no un cambio silencioso |
| R-13 | El soporte de instalaciones on-premise consume todo el tiempo | A | M | Más de 5 horas semanales en soporte con un solo cliente | Runbook, probes, exportación de diagnóstico y licencia offline | Contrato de soporte con horas y tarifa |
| R-14 | El nombre colisiona con una marca existente | B | M | Búsqueda de marca con resultados en la misma categoría | Verificación antes de v0.1, documentada como en los otros proyectos de este repositorio | Renombrar antes de la primera venta; el costo crece con cada cliente |
| R-15 | Una librería se abandona (Argon2, Radix) | B | M | Sin release en 18 meses | Está aislada detrás de una interfaz: hasher y primitivas | Reemplazo con rehash al siguiente inicio de sesión |
| R-16 | El cliente pide el portal del candidato antes de v1.0 | A | M | La pregunta aparece en la primera demo | Declarado como producto siguiente y con definición reutilizable (ADR-0008) | Cotizar como producto aparte, sin tocar este diseño |

## 3. Los cinco que importan

| Riesgo | Acción concreta | Cuándo |
| :--- | :--- | :--- |
| R-01 | Publicar el avance semanal en horas, no en porcentaje; si dos semanas seguidas no hay commit, el alcance se recorta | Continuo |
| R-02 | La frontera va en el contrato: "el sistema termina en el contrato registrado; onboarding y nómina no están incluidos" | Antes de la primera firma |
| R-06 | La prueba de aislamiento corre en cada migración nueva, no solo en v0.0 | Cada CI |
| R-04 | El puerto de firma existe desde v0.3 aunque no tenga implementación | v0.3 |
| R-13 | Cada instalación deja un diagnóstico exportable; el soporte empieza por ese archivo | v0.5 |

## 4. Riesgos aceptados

| Riesgo | Por qué se acepta |
| :--- | :--- |
| La licencia offline se puede burlar | Es un control comercial, no de seguridad (ADR-0005) |
| Un DBA puede borrar la auditoría completa | El registro es append-only, no encadenado; se cierra en v1.1 |
| El respaldo depende del disco del cliente | El runbook exige cifrado; el producto no lo impone |
| No hay defensa contra un administrador malicioso | Hay evidencia de lo que hizo, no prevención |

Un riesgo aceptado se escribe para que la próxima persona no lo descubra como sorpresa.
