// Community landing copy. One key per string, Spanish first and English typed against it, so a
// missing translation is a compile error rather than a half-translated section. Only keys that
// the page actually renders live here: no pricing, demo, testimonials, trust logos or filler
// legal text.

const es = {
  'meta.title': 'Cantera — Reclutamiento y selección autoinstalable',
  'meta.description':
    'Sistema de reclutamiento y selección para empresas y agencias: autoinstalable, con aprobaciones multinivel, cuestionarios en árbol, auditoría y portal del candidato. Código y documentación en GitHub.',

  'skip': 'Saltar al contenido',
  'nav.label': 'Navegación principal',
  'nav.what': 'Qué es',
  'nav.principles': 'Principios',
  'nav.how': 'Cómo funciona',
  'nav.limits': 'Límites',
  'nav.install': 'Instalación',
  'nav.github': 'Código en GitHub',
  'menu.open': 'Abrir menú',
  'menu.close': 'Cerrar menú',
  'lang.label': 'Idioma',

  'cover.kicker': 'Sitio comunitario',
  'cover.version': 'Autoinstalable · En su servidor',
  'cover.descriptor': 'Reclutamiento y selección',
  'cover.tagline': 'El proceso de contratación, con evidencia en cada paso.',
  'cover.lead':
    'Cantera es un sistema de reclutamiento y selección para empresas y agencias: va de la solicitud que se aprueba a la colocación registrada. Se instala en su propio servidor, con PostgreSQL 18, y cada decisión queda registrada.',
  'cover.ctaSource': 'Ver el código fuente',
  'cover.ctaInstall': 'Cómo instalar',
  'cover.spec1Label': 'Instalación',
  'cover.spec1Value': 'Autoinstalable',
  'cover.spec2Label': 'Datos',
  'cover.spec2Value': 'En su servidor',
  'cover.spec3Label': 'Documentación',
  'cover.spec3Value': 'En el repositorio',

  'index.label': 'Índice de la página',
  'index.range': '01–05',
  'index.footLeft': 'Cantera',
  'index.footRight': 'Sitio comunitario',
  'index.1Title': 'Qué es',
  'index.1Desc': 'El recorrido completo, empresa y agencia, portal del candidato',
  'index.2Title': 'Principios y reglas',
  'index.2Desc': 'Seis decisiones que sostienen el sistema',
  'index.3Title': 'Cómo funciona',
  'index.3Desc': 'Roles, modos de uso, portal y capturas reales',
  'index.4Title': 'Alcance y límites',
  'index.4Desc': 'Lo que Cantera no hace, dicho sin rodeos',
  'index.5Title': 'Instalación y comunidad',
  'index.5Desc': 'Binario, PostgreSQL 18, instaladores y enlaces al repositorio',

  'quees.rail': 'Qué es',
  'quees.title': 'Un sistema para todo el recorrido de una contratación',
  'quees.lead':
    'Cantera conecta la solicitud de una plaza con la colocación final. Cada vacante, candidato, entrevista y decisión vive en un solo flujo estructurado, con las aprobaciones y la evidencia en el mismo lugar.',
  'quees.flowLabel': 'Recorrido de una contratación',
  'flow.s1': 'Solicitud',
  'flow.d1': 'Nueva plaza, reemplazo, temporal, extensión o baja.',
  'flow.s2': 'Aprobación',
  'flow.d2': 'Cadena multinivel según rol y nivel.',
  'flow.s3': 'Vacante',
  'flow.d3': 'Plantilla congelada a partir de la solicitud aprobada.',
  'flow.s4': 'Publicación',
  'flow.d4': 'Texto renderizado y guardado como registro.',
  'flow.s5': 'CVs',
  'flow.d5': 'Buzón dedicado para recibir candidaturas.',
  'flow.s6': 'Cuestionario',
  'flow.d6': 'Árbol de preguntas que depende de las respuestas.',
  'flow.s7': 'Entrevistas',
  'flow.d7': 'Etapas, panel y registro de cada paso.',
  'flow.s8': 'Oferta',
  'flow.d8': 'Banda salarial y decisión del candidato.',
  'flow.s9': 'Contrato registrado',
  'flow.d9': 'Se guarda con su hash y se recalcula al leerlo.',
  'flow.s10': 'Colocación',
  'flow.d10': 'Cierre del proceso; honorario en modo agencia.',
  'quees.companyT': 'Empresa',
  'quees.companyD':
    'Gestiona sus propias contrataciones: solicitudes, aprobaciones, vacantes, entrevistas, oferta y contrato registrado.',
  'quees.agencyT': 'Agencia',
  'quees.agencyD':
    'Envía candidatos a clientes, registra colocaciones y controla honorarios en el mismo sistema y con los mismos datos aislados.',
  'quees.portalT': 'Portal del candidato',
  'quees.portalD':
    'Acceso por enlace, sin crear cuenta: el candidato completa su expediente y su cuestionario desde el navegador.',
  'quees.note':
    'Empresa y agencia comparten el mismo producto y el mismo esquema. Cada organización ve solo sus propios datos, también en la misma instalación.',

  'principles.rail': 'Principios',
  'principles.title': 'Seis reglas que sostienen el sistema',
  'principles.lead':
    'No son eslóganes: cada principio es una decisión de diseño que se puede comprobar en el comportamiento del producto y en su documentación.',
  'principles.1t': 'Aprobaciones multinivel',
  'principles.1d':
    'Cada aprobación registra actor, rol, nivel, motivo y momento. La cadena depende del tipo de solicitud, no de un correo suelto.',
  'principles.2t': 'Cuestionarios en árbol',
  'principles.2d':
    'Una pregunta puede depender de una respuesta anterior. Las respuestas de descarte rechazan la candidatura; las banderas solo la marcan.',
  'principles.3t': 'Evidencia y auditoría',
  'principles.3d':
    'El registro de auditoría rechaza UPDATE y DELETE en la base de datos. Preguntar quién aprobó un reemplazo es una consulta, no un recuerdo.',
  'principles.4t': 'Contrato registrado con hash',
  'principles.4d':
    'El contrato se registra, no se firma: guarda su hash y lo recalcula al leerlo para detectar cualquier cambio.',
  'principles.5t': 'Portal sin cuenta',
  'principles.5d':
    'El candidato entra con un enlace y una verificación. Nunca crea una cuenta, contraseña ni perfil permanente.',
  'principles.6t': 'Operación on-premise',
  'principles.6d':
    'Un binario autocontenido y PostgreSQL 18 en el servidor de la organización, sin depender de servicios externos ni de Docker.',
  'principles.note':
    'El sistema registra lo que ocurrió; no pretende hacer lo que no puede. Cada límite es una decisión escrita, con la alternativa descartada en el repositorio.',

  'how.rail': 'Cómo funciona',
  'how.title': 'Roles, modos y capturas reales',
  'how.lead':
    'Un usuario tiene un rol dentro de su organización y cada acción queda asociada a él. El mismo producto sirve a una empresa que contrata para sí y a una agencia que presenta candidatos a sus clientes.',
  'how.rolesTitle': 'Roles',
  'roles.1n': 'Administración',
  'roles.1d': 'Configura la organización, catálogos y usuarios.',
  'roles.2n': 'Solicitante',
  'roles.2d': 'Pide una plaza nueva o un reemplazo con su justificación.',
  'roles.3n': 'Aprobador',
  'roles.3d': 'Aprueba o rechaza en su nivel de la cadena, con motivo.',
  'roles.4n': 'Reclutamiento',
  'roles.4d': 'Publica vacantes, recibe CVs, filtra, agenda entrevistas y gestiona ofertas.',
  'roles.5n': 'Panel de entrevista',
  'roles.5d': 'Entrevista por etapa y registra su evaluación.',
  'roles.6n': 'Candidato',
  'roles.6d': 'Accede por enlace y completa expediente y cuestionario, sin cuenta.',
  'how.modesTitle': 'Modo empresa y modo agencia',
  'how.companyT': 'Modo empresa',
  'how.companyD':
    'Solicitud interna, cadena de aprobación, vacante, publicación, CVs, entrevistas, oferta y contrato registrado hasta la colocación.',
  'how.agencyT': 'Modo agencia',
  'how.agencyD':
    'Organizaciones cliente, envío de candidatos, colocación y honorario; reportes por cliente y exportación XLSX.',
  'how.portalT': 'Portal del candidato',
  'how.portalD':
    'Un enlace por aplicación con verificación: expediente, cuestionario y estado del proceso, sin registro ni contraseña.',
  'how.shotsTitle': 'Capturas de la aplicación',
  'how.shotsLead': 'Capturas reales de la interfaz, no ilustraciones.',
  'shots.1t': 'Embudo del proceso',
  'shots.1d': 'Vacantes y candidaturas por etapa, con el estado actual de cada una.',
  'shots.2t': 'Aprobación de una solicitud',
  'shots.2d': 'Cadena multinivel con actor, rol, nivel, motivo y momento.',
  'shots.3t': 'Expediente del candidato',
  'shots.3d': 'CV, cuestionario, entrevistas y decisiones en un solo registro.',
  'shots.4t': 'Colocaciones',
  'shots.4d': 'Colocaciones registradas y honorarios en modo agencia.',

  'limits.rail': 'Alcance y límites',
  'limits.title': 'Lo que Cantera hace y lo que no',
  'limits.lead':
    'Los límites son decisiones explícitas, no carencias ocultas. Si algo no está aquí, no está en el producto.',
  'limits.1t': 'Sin firma electrónica legal',
  'limits.1d':
    'El contrato se registra con su hash; no sustituye una firma electrónica con validez legal.',
  'limits.2t': 'Sin publicación automática en bolsas de trabajo',
  'limits.2d':
    'La publicación se genera y queda registrada. No se envía por API a portales externos.',
  'limits.3t': 'Sin nómina ni onboarding',
  'limits.3d':
    'El proceso termina en la colocación y el contrato registrado. Nómina y alta laboral quedan fuera.',
  'limits.4t': 'Sin cuenta de candidato',
  'limits.4d':
    'El candidato entra con un enlace por aplicación. No hay registro, contraseña ni app de candidato.',
  'limits.5t': 'Sin aplicación nativa',
  'limits.5d': 'Es una aplicación web. No hay apps para iOS ni Android.',
  'limits.6t': 'Sin monitoreo gestionado',
  'limits.6d':
    'La instalación on-premise la opera la organización. No incluye vigilancia ni soporte gestionado.',
  'limits.note':
    'El repositorio y la documentación describen cada frontera con sus alternativas descartadas; los issues de GitHub son el lugar para discutirlas.',

  'install.rail': 'Instalación y comunidad',
  'install.title': 'Instalación en su servidor y comunidad en GitHub',
  'install.lead':
    'Cantera se publica como un binario autocontenido y usa PostgreSQL 18 en el mismo servidor. El código, la documentación y el seguimiento de issues viven en el repositorio público.',
  'install.binaryT': 'Binario autocontenido',
  'install.binaryD':
    'La aplicación se publica como un único binario autocontenido. No necesita Docker, runtime ni Node en el servidor.',
  'install.pgT': 'PostgreSQL 18',
  'install.pgD':
    'La base de datos vive en el mismo servidor. El instalador aplica las migraciones y crea un rol de ejecución restringido para el tráfico.',
  'install.installersT': 'Instaladores Windows y Linux',
  'install.installersD':
    'Scripts de instalación para Windows (PowerShell) y Linux (bash): escriben la configuración, aplican las migraciones y arrancan la API y el worker.',
  'install.communityT': 'Comunidad',
  'install.communityD':
    'El código fuente, la documentación técnica y el seguimiento de issues están en GitHub. Las propuestas, defectos y correcciones se discuten allí.',
  'install.ctaSource': 'Código fuente',
  'install.ctaDocs': 'Documentación',
  'install.ctaIssues': 'Issues',
  'install.note':
    'Esta página no vende ni aloja nada: usted instala y opera Cantera en su servidor. Los pasos y requisitos están en la documentación del repositorio.',

  'foot.tagline': 'Sistema de reclutamiento y selección, autoinstalable.',
  'foot.label': 'Enlaces del proyecto',
  'foot.source': 'Código fuente',
  'foot.docs': 'Documentación',
  'foot.issues': 'Issues',
  'foot.note': 'Cantera · Sitio comunitario',
  'foot.backTop': 'Volver arriba',
}

const en: Record<keyof typeof es, string> = {
  'meta.title': 'Cantera — Self-hosted recruiting and selection',
  'meta.description':
    'Recruitment and selection system for companies and agencies: self-hosted, with multi-level approvals, tree questionnaires, audit trail and a candidate portal. Code and documentation on GitHub.',

  'skip': 'Skip to content',
  'nav.label': 'Main navigation',
  'nav.what': 'What it is',
  'nav.principles': 'Principles',
  'nav.how': 'How it works',
  'nav.limits': 'Limits',
  'nav.install': 'Install',
  'nav.github': 'Source code on GitHub',
  'menu.open': 'Open menu',
  'menu.close': 'Close menu',
  'lang.label': 'Language',

  'cover.kicker': 'Community site',
  'cover.version': 'Self-hosted · On your server',
  'cover.descriptor': 'Recruiting and selection',
  'cover.tagline': 'The hiring process, with evidence at every step.',
  'cover.lead':
    'Cantera is a recruitment and selection system for companies and agencies: it runs from an approved request to a registered placement. It installs on your own server, with PostgreSQL 18, and every decision is recorded.',
  'cover.ctaSource': 'View the source code',
  'cover.ctaInstall': 'How to install',
  'cover.spec1Label': 'Installation',
  'cover.spec1Value': 'Self-hosted',
  'cover.spec2Label': 'Data',
  'cover.spec2Value': 'On your server',
  'cover.spec3Label': 'Documentation',
  'cover.spec3Value': 'In the repository',

  'index.label': 'Page index',
  'index.range': '01–05',
  'index.footLeft': 'Cantera',
  'index.footRight': 'Community site',
  'index.1Title': 'What it is',
  'index.1Desc': 'The full flow, company and agency, candidate portal',
  'index.2Title': 'Principles and rules',
  'index.2Desc': 'Six decisions the system rests on',
  'index.3Title': 'How it works',
  'index.3Desc': 'Roles, usage modes, portal and real captures',
  'index.4Title': 'Scope and limits',
  'index.4Desc': 'What Cantera does not do, stated plainly',
  'index.5Title': 'Installation and community',
  'index.5Desc': 'Binary, PostgreSQL 18, installers and repository links',

  'quees.rail': 'What it is',
  'quees.title': 'One system for the whole hiring flow',
  'quees.lead':
    'Cantera connects the request for a position with the final placement. Every vacancy, candidate, interview and decision lives in one structured flow, with approvals and evidence in the same place.',
  'quees.flowLabel': 'A hiring run, end to end',
  'flow.s1': 'Request',
  'flow.d1': 'New position, replacement, temporary, extension or closure.',
  'flow.s2': 'Approval',
  'flow.d2': 'Multi-level chain by role and level.',
  'flow.s3': 'Vacancy',
  'flow.d3': 'Frozen template built from the approved request.',
  'flow.s4': 'Publication',
  'flow.d4': 'Rendered text saved as a record.',
  'flow.s5': 'CVs',
  'flow.d5': 'Dedicated inbox for incoming applications.',
  'flow.s6': 'Questionnaire',
  'flow.d6': 'Question tree that depends on the answers.',
  'flow.s7': 'Interviews',
  'flow.d7': 'Stages, panel and a record of each step.',
  'flow.s8': 'Offer',
  'flow.d8': 'Salary band and the candidate decision.',
  'flow.s9': 'Registered contract',
  'flow.d9': 'Stored with its hash and recomputed on read.',
  'flow.s10': 'Placement',
  'flow.d10': 'Closes the process; fee in agency mode.',
  'quees.companyT': 'Company',
  'quees.companyD':
    'Runs its own hiring: requests, approvals, vacancies, interviews, offer and registered contract.',
  'quees.agencyT': 'Agency',
  'quees.agencyD':
    'Submits candidates to clients, records placements and tracks fees in the same system with the same isolated data.',
  'quees.portalT': 'Candidate portal',
  'quees.portalD':
    'Access by link, no account: the candidate completes their record and questionnaire from the browser.',
  'quees.note':
    'Company and agency share the same product and schema. Each organization sees only its own data, even on the same installation.',

  'principles.rail': 'Principles',
  'principles.title': 'Six rules the system rests on',
  'principles.lead':
    'They are not slogans: each principle is a design decision you can check in how the product behaves and in its documentation.',
  'principles.1t': 'Multi-level approvals',
  'principles.1d':
    'Every approval records actor, role, level, reason and timestamp. The chain depends on the request type, not on a loose email.',
  'principles.2t': 'Tree questionnaires',
  'principles.2d':
    'A question can depend on an earlier answer. Knockout answers reject the application; red-flag answers only mark it.',
  'principles.3t': 'Evidence and audit',
  'principles.3d':
    'The audit log rejects UPDATE and DELETE at the database. Asking who approved a replacement is a query, not a memory.',
  'principles.4t': 'Registered contract with hash',
  'principles.4d':
    'The contract is registered, not signed: it stores its hash and recomputes it on read to detect any change.',
  'principles.5t': 'Portal without an account',
  'principles.5d':
    'The candidate enters with a link and a verification. They never create an account, password or permanent profile.',
  'principles.6t': 'On-premise operation',
  'principles.6d':
    'One self-contained binary and PostgreSQL 18 on the organization server, with no external services and no Docker.',
  'principles.note':
    'The system records what happened; it does not pretend to do what it cannot. Every limit is a written decision, with the rejected alternative in the repository.',

  'how.rail': 'How it works',
  'how.title': 'Roles, modes and real captures',
  'how.lead':
    'A user holds one role inside their organization, and every action is tied to it. The same product serves a company hiring for itself and an agency presenting candidates to its clients.',
  'how.rolesTitle': 'Roles',
  'roles.1n': 'Administration',
  'roles.1d': 'Configures the organization, catalogues and users.',
  'roles.2n': 'Requester',
  'roles.2d': 'Requests a new position or a replacement with its justification.',
  'roles.3n': 'Approver',
  'roles.3d': 'Approves or rejects at their level of the chain, with a reason.',
  'roles.4n': 'Recruitment',
  'roles.4d': 'Publishes vacancies, receives CVs, screens, schedules interviews and manages offers.',
  'roles.5n': 'Interview panel',
  'roles.5d': 'Interviews by stage and records their evaluation.',
  'roles.6n': 'Candidate',
  'roles.6d': 'Enters by link and completes record and questionnaire, without an account.',
  'how.modesTitle': 'Company mode and agency mode',
  'how.companyT': 'Company mode',
  'how.companyD':
    'Internal request, approval chain, vacancy, publication, CVs, interviews, offer and registered contract through to placement.',
  'how.agencyT': 'Agency mode',
  'how.agencyD':
    'Client organizations, candidate submissions, placement and fee; per-client reports and XLSX export.',
  'how.portalT': 'Candidate portal',
  'how.portalD':
    'One link per application with verification: record, questionnaire and process status, with no sign-up or password.',
  'how.shotsTitle': 'Screens from the application',
  'how.shotsLead': 'Real captures of the interface, not illustrations.',
  'shots.1t': 'Process funnel',
  'shots.1d': 'Vacancies and applications by stage, with each one’s current state.',
  'shots.2t': 'Request approval',
  'shots.2d': 'Multi-level chain with actor, role, level, reason and timestamp.',
  'shots.3t': 'Candidate record',
  'shots.3d': 'CV, questionnaire, interviews and decisions in one record.',
  'shots.4t': 'Placements',
  'shots.4d': 'Registered placements and fees in agency mode.',

  'limits.rail': 'Scope and limits',
  'limits.title': 'What Cantera does and what it does not',
  'limits.lead':
    'Limits are explicit decisions, not hidden gaps. If it is not here, it is not in the product.',
  'limits.1t': 'No legally binding e-signature',
  'limits.1d':
    'The contract is registered with its hash; it does not replace a legally valid electronic signature.',
  'limits.2t': 'No automatic posting to job boards',
  'limits.2d':
    'The publication is rendered and recorded. It is not pushed by API to external job boards.',
  'limits.3t': 'No payroll or onboarding',
  'limits.3d':
    'The process ends at placement and the registered contract. Payroll and employment onboarding are out of scope.',
  'limits.4t': 'No candidate account',
  'limits.4d':
    'The candidate enters with one link per application. There is no sign-up, password or candidate app.',
  'limits.5t': 'No native application',
  'limits.5d': 'It is a web application. There are no iOS or Android apps.',
  'limits.6t': 'No managed monitoring',
  'limits.6d':
    'The on-premise installation is operated by the organization. It includes no managed monitoring or support.',
  'limits.note':
    'The repository and documentation describe each boundary with its rejected alternatives; GitHub issues are the place to discuss them.',

  'install.rail': 'Installation and community',
  'install.title': 'Install on your server, community on GitHub',
  'install.lead':
    'Cantera ships as one self-contained binary and uses PostgreSQL 18 on the same server. The code, documentation and issue tracker live in the public repository.',
  'install.binaryT': 'Self-contained binary',
  'install.binaryD':
    'The application is published as one self-contained binary. It needs no Docker, runtime or Node on the server.',
  'install.pgT': 'PostgreSQL 18',
  'install.pgD':
    'The database lives on the same server. The installer applies migrations and creates a restricted runtime role for traffic.',
  'install.installersT': 'Windows and Linux installers',
  'install.installersD':
    'Install scripts for Windows (PowerShell) and Linux (bash): they write configuration, apply migrations and start the API and worker.',
  'install.communityT': 'Community',
  'install.communityD':
    'Source code, technical documentation and the issue tracker are on GitHub. Proposals, defects and fixes are discussed there.',
  'install.ctaSource': 'Source code',
  'install.ctaDocs': 'Documentation',
  'install.ctaIssues': 'Issues',
  'install.note':
    'This page sells and hosts nothing: you install and operate Cantera on your server. Steps and requirements are in the repository documentation.',

  'foot.tagline': 'Self-hosted recruitment and selection system.',
  'foot.label': 'Project links',
  'foot.source': 'Source code',
  'foot.docs': 'Documentation',
  'foot.issues': 'Issues',
  'foot.note': 'Cantera · Community site',
  'foot.backTop': 'Back to top',
}

export const copy = { es, en }

export type CopyKey = keyof typeof es
