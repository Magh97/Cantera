# Dependencias

Inventario esperado, política de versiones y las que se decidió no usar. Una dependencia es una obligación de mantenimiento con fecha.

**Relacionados:** [`SCAFFOLD.md`](SCAFFOLD.md) · [`OPERATIONS.md`](OPERATIONS.md) · ADR [`0001`](adr/0001-stack-dotnet-react-postgres.md)

---

## 1. Servidor

| Paquete | Versión | Para qué | Riesgo |
| :--- | :--- | :--- | :--- |
| .NET | 10 LTS | Runtime y SDK | Ciclo de soporte de tres años; la fecha se revisa cada enero |
| ASP.NET Core | 10 | API y archivos estáticos | Incluido en el runtime |
| EF Core + Npgsql | 10 | Persistencia y migraciones | El proveedor marca el ritmo de EF; se actualizan juntos |
| Npgsql | 10 | Driver | Incluido en el proveedor de EF |
| Konscious.Security.Cryptography.Argon2 | última estable | Hash de contraseñas | Mantenimiento irregular; si se abandona, se migra a Argon2 nativo de .NET o a BCrypt con rehash |
| MailKit | última estable | IMAP y SMTP | Única dependencia de correo; cubre OAuth cuando el cliente lo exija |
| FluentValidation | última estable | Validación de comandos | Reemplazable por validación manual; se aísla en `Application` |
| Serilog + sink de consola y archivo | última estable | Log estructurado | El sink de archivo rota por día; sin dependencia de servicio externo |

## 2. Cliente

| Paquete | Versión | Para qué | Riesgo |
| :--- | :--- | :--- | :--- |
| React | 19 | Interfaz | — |
| Vite | 7 | Build y servidor de desarrollo | — |
| TypeScript | 5.x estricto | Tipos | — |
| React Router | 7 | Rutas | — |
| TanStack Query | 5 | Caché de servidor y estados de carga | Reemplazable por `fetch` y estado local, con más código |
| Radix Primitives | última estable | Diálogo, combobox, tabs accesibles | Solo primitivas sin estilo; el estilo es el design system |
| Zod | 4 | Validación de formularios y respuestas | Duplica la validación del servidor; es intencional, la del cliente es UX |
| IBM Plex Sans, Serif, Mono | `@fontsource` 5.x | Tipografía | Se sirven desde `node_modules` en el build y quedan como archivos en `dist`; nunca desde un CDN |
| oxlint | última estable | Análisis de estilo del cliente | Reemplaza la cadena ESLint + plugins; si se abandona, ESLint 9 con `typescript-eslint` es la salida |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | Persistencia y migraciones | Su versión de EF Core manda: el proveedor y EF se actualizan juntos |
| Konscious.Security.Cryptography.Argon2 | 1.3.1 | Hash de contraseñas | Aislado tras `IPasswordHasher`; el formato PHC guarda los parámetros con el hash, así que un rehash no obliga a resetear |
| Microsoft.IdentityModel.JsonWebTokens | 8.23.0 | Emisión del bearer JWT | Se actualiza con la familia de IdentityModel; el token es la única frontera que lo conoce |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.4 | Validación del bearer en cada petición | Incluido en el runtime compartido de ASP.NET Core; se actualiza con él |
| Testcontainers.PostgreSql | 4.x | PostgreSQL real por prueba de integración | Solo en pruebas; requiere Docker en la máquina de desarrollo |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.4 | Hospedar la API en memoria para probar el sobre de error y el status | Solo en pruebas |
| dotnet-ef | 10.0.4 | Herramienta de migraciones, fijada en `.config/dotnet-tools.json` | Se instala con `dotnet tool restore`, no global |

## 3. Pruebas

| Paquete | Versión | Para qué |
| :--- | :--- | :--- |
| xUnit | última estable | Unitarias e integración |
| Testcontainers for .NET | última estable | PostgreSQL real por prueba |
| WireMock.Net | última estable | SMTP e IMAP simulados |
| Playwright | última estable | End to end; el cliente se prueba con `@playwright/test` en `web/e2e`, chromium por defecto y los otros dos motores bajo demanda |
| axe-core | última estable | Accesibilidad en el E2E, vía `@axe-core/playwright` |
| Keycloak | 26 (imagen de compose, perfil `oidc`) | Emisor OIDC real para el e2e del directorio; reino, cliente y usuario en `deploy/keycloak/` | Solo pruebas: no forma parte del producto |
| k6 | binario | Carga y NFR de performance |

## 4. No se usa

| Descartado | Por qué |
| :--- | :--- |
| MediatR | El despacho de casos de uso es una llamada a un handler; la indirección no compra nada |
| AutoMapper | El mapeo explícito se lee y el compilador lo verifica |
| Un ORM adicional o Dapper para reportes | EF Core con SQL crudo cubre las seis consultas de reporte |
| Redis | No hay caché compartida en el objetivo de capacidad |
| Un broker de mensajes | La tabla de outbox es la cola (ADR-0006) |
| Una librería de componentes con tema propio | Competiría con el design system |
| Un CDN de tipografías | La instalación on-premise no depende de internet |
| Docker en el host del cliente | Licencia y complejidad sin beneficio (ADR-0001) |
| Un servicio de firma electrónica en v1.0 | Fuera de alcance (ADR-0003) |

## 5. Política de versiones

| Regla | Detalle |
| :--- | :--- |
| Fijar | Versión exacta en el archivo de bloqueo; el rango en el manifiesto es solo informativo |
| Actualizar | Una vez al mes, en una rama propia, con la suite completa como criterio |
| Major | Se planifica: lee las notas de ruptura, actualiza el contrato si cambia, y se prueba la migración con un dump real |
| Parche de seguridad | Inmediato, sin esperar la ventana mensual |
| Dependencia nueva | Requiere justificación escrita en el pull request: qué resuelve, qué reemplaza, qué pasa si se abandona |
| Dependencia abandonada | Se marca en esta tabla con el plan de salida |

## 6. Inventario esperado al cerrar v0.1

19 paquetes de servidor y pruebas, 8 de cliente, 2 binarios externos (k6 y PostgreSQL). Un número que se revisa en cada release; si crece sin una razón escrita, la razón falta.
