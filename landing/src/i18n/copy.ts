// Community landing copy. One key per string, Spanish first and English typed against it, so a
// missing translation is a compile error rather than a half-translated section. Only keys that
// the page actually renders live here.

const es = {
  'meta.title': 'Cantera — Reclutamiento y selección en tu servidor',
  'meta.description':
    'Cantera reúne solicitud, aprobaciones, vacante, candidatos, entrevistas, oferta y contrato registrado en un flujo autoinstalable con PostgreSQL 18. Código y documentación en GitHub.',

  'skip': 'Saltar al contenido',
  'nav.label': 'Navegación principal',
  'nav.recorrido': 'Recorrido',
  'nav.porDentro': 'Por dentro',
  'nav.decisiones': 'Decisiones',
  'nav.instalacion': 'Instalación',
  'nav.comunidad': 'Comunidad',
  'nav.github': 'Código en GitHub',
  'menu.open': 'Abrir menú',
  'menu.close': 'Cerrar menú',
  'lang.label': 'Idioma',

  'hero.title': 'Cada contratación deja un expediente.',
  'hero.lead':
    'Cantera reúne la solicitud de plaza, las aprobaciones, la vacante, los candidatos, las entrevistas, la oferta y el contrato registrado en un solo flujo. Se instala en tu servidor con PostgreSQL 18.',
  'hero.ctaCode': 'Ver el código en GitHub',
  'hero.ctaInstall': 'Instalar en tu servidor',
  'hero.shotAlt': 'Interfaz de Cantera con la aprobación de una solicitud',
  'hero.shotCaption': 'Captura real · datos de demostración (tenant Acme)',
  'hero.shotLink': 'Ver la ficha completa',
  'hero.fact1Label': 'Instalación',
  'hero.fact1Value': 'Binario autocontenido, Windows o Linux.',
  'hero.fact2Label': 'Datos',
  'hero.fact2Value': 'PostgreSQL 18 en tu servidor; cada organización ve solo los suyos.',
  'hero.fact3Label': 'Código',
  'hero.fact3Value': 'Repositorio público, con la documentación al lado.',

  'recorrido.eyebrow': 'El recorrido',
  'recorrido.title': 'De la solicitud de plaza a la colocación',
  'recorrido.lead':
    'Cinco hitos encadenados. Cada uno deja registro de quién actuó, cuándo y con qué motivo.',
  'recorrido.s1': 'Solicitud',
  'recorrido.s2': 'Aprobación',
  'recorrido.s3': 'Vacante y publicación',
  'recorrido.s4': 'Candidatos, cuestionario y entrevistas',
  'recorrido.s5': 'Oferta, contrato y colocación',
  'recorrido.d1': 'Nueva plaza, reemplazo, temporal, extensión o baja, con su justificación.',
  'recorrido.d2': 'Cadena multinivel según rol y nivel; cada paso guarda actor, motivo y momento.',
  'recorrido.d3':
    'La vacante nace de la solicitud aprobada y el texto de publicación queda guardado como registro.',
  'recorrido.d4': 'Buzón de CVs, cuestionario en árbol, etapas de entrevista y evaluación del panel.',
  'recorrido.d5':
    'Banda salarial, decisión del candidato, contrato registrado con su hash y cierre del proceso.',
  'recorrido.rolesTitle': 'Roles',
  'recorrido.role1': 'Solicitante',
  'recorrido.role2': 'Aprobador',
  'recorrido.role3': 'Reclutamiento',
  'recorrido.role4': 'Panel de entrevista',
  'recorrido.role5': 'Administración',
  'recorrido.role6': 'Candidato',
  'recorrido.role1d': 'Pide una plaza nueva o un reemplazo con su justificación.',
  'recorrido.role2d': 'Aprueba o rechaza en su nivel de la cadena, con motivo.',
  'recorrido.role3d': 'Publica vacantes, recibe CVs, filtra, agenda entrevistas y gestiona ofertas.',
  'recorrido.role4d': 'Entrevista por etapa y registra su evaluación.',
  'recorrido.role5d': 'Configura la organización, los catálogos y los usuarios.',
  'recorrido.role6d': 'Entra por enlace y completa expediente y cuestionario, sin cuenta.',
  'recorrido.companyT': 'Modo empresa',
  'recorrido.companyD':
    'La organización contrata para sí: solicitud interna, aprobaciones, vacante, entrevistas, oferta y contrato registrado hasta la colocación.',
  'recorrido.agencyT': 'Modo agencia',
  'recorrido.agencyD':
    'La agencia presenta candidatos a sus clientes, registra colocaciones y controla honorarios, con los datos aislados por organización.',
  'recorrido.portalT': 'Portal del candidato',
  'recorrido.portalD':
    'Un enlace por candidatura con verificación: expediente, cuestionario y estado del proceso, sin registro ni contraseña.',

  'porDentro.eyebrow': 'Por dentro',
  'porDentro.title': 'Capturas de la aplicación',
  'porDentro.lead': 'Tres pantallas de la aplicación en marcha, con datos de demostración.',
  'porDentro.shot1Title': 'Aprobación de una solicitud',
  'porDentro.shot1Desc':
    'La cadena multinivel con actor, rol, nivel, motivo y momento en cada paso.',
  'porDentro.shot2Title': 'Embudo del proceso',
  'porDentro.shot2Desc': 'Vacantes y candidaturas por etapa, con el estado actual de cada una.',
  'porDentro.shot3Title': 'Colocaciones',
  'porDentro.shot3Desc': 'Colocaciones registradas y honorarios en modo agencia.',
  'porDentro.meta': 'Captura real · app en español · datos de demostración (tenant Acme)',
  'porDentro.open': 'Ampliar',
  'porDentro.close': 'Cerrar',
  'porDentro.dialogLabel': 'Captura ampliada',

  'decisiones.eyebrow': 'Decisiones',
  'decisiones.title': 'Qué queda registrado y qué queda fuera',
  'decisiones.lead':
    'Las decisiones que más pesan en el uso diario, con lo que cada una deja fuera.',
  'decisiones.colDecision': 'Decisión',
  'decisiones.colPractice': 'En la práctica',
  'decisiones.colLimit': 'Límite',
  'decisiones.1d': 'Aprobaciones multinivel',
  'decisiones.1p':
    'Cada aprobación guarda actor, rol, nivel, motivo y momento. La cadena depende del tipo de solicitud.',
  'decisiones.1l':
    'La cadena se define por tipo de solicitud; si cambia el tipo, la aprobación vuelve a empezar.',
  'decisiones.2d': 'Cuestionarios en árbol',
  'decisiones.2p':
    'Una pregunta puede depender de una respuesta anterior. Las respuestas de descarte rechazan la candidatura; las banderas solo la marcan.',
  'decisiones.2l':
    'El árbol se define antes de publicar la vacante; no se edita a mitad del proceso.',
  'decisiones.3d': 'Registro de auditoría',
  'decisiones.3p':
    'La tabla rechaza UPDATE y DELETE en la base de datos. Quién aprobó un reemplazo es una consulta.',
  'decisiones.3l':
    'El DBA puede borrar la tabla; el digest diario se guarda fuera de la base de datos.',
  'decisiones.4d': 'Contrato registrado',
  'decisiones.4p':
    'Guarda el contrato con su hash y lo recalcula al leerlo para detectar cualquier cambio.',
  'decisiones.4l': 'No sustituye una firma electrónica con validez legal.',
  'decisiones.5d': 'Portal sin cuenta',
  'decisiones.5p': 'El candidato entra con un enlace por candidatura y una verificación.',
  'decisiones.5l':
    'Sin registro, contraseña ni app; si pierde el enlace, reclutamiento se lo reenvía.',
  'decisiones.6d': 'Operación en tu servidor',
  'decisiones.6p':
    'Un binario autocontenido y PostgreSQL 18 en tu servidor, sin Docker ni servicios externos.',
  'decisiones.6l':
    'La instalación la opera tu organización; no hay monitoreo ni soporte gestionado.',
  'decisiones.outTitle': 'Fuera del alcance',
  'decisiones.out1': 'Firma electrónica con validez legal.',
  'decisiones.out2': 'Publicación automática por API en bolsas de trabajo.',
  'decisiones.out3': 'Nómina y alta laboral.',
  'decisiones.note':
    'Varias de estas decisiones tienen su ADR con la alternativa descartada. Si quieres discutir una, abre un issue.',

  'instalacion.eyebrow': 'Instalación',
  'instalacion.title': 'Instalación en tu servidor',
  'instalacion.lead':
    'Cuatro pasos con PostgreSQL 18 en el mismo servidor. Los comandos completos están en la guía del repositorio.',
  'instalacion.step1T': 'PostgreSQL 18',
  'instalacion.step1D':
    'PostgreSQL 18 en el mismo servidor, con una base de datos dedicada para Cantera.',
  'instalacion.step2T': 'Instalador',
  'instalacion.step2D':
    'Ejecuta el instalador de Windows o Linux. Con -ValidateOnly o CANTERA_INSTALL_CHECK=1 comprueba el entorno sin escribir nada.',
  'instalacion.step3T': 'Migraciones y rol',
  'instalacion.step3D':
    'El instalador aplica las migraciones y crea el rol cantera_app con permisos restringidos para el tráfico.',
  'instalacion.step4T': 'Arranque y copia diaria',
  'instalacion.step4D':
    'Arranca la API y el worker, comprueba /health/ready y programa una copia diaria.',
  'instalacion.psLabel': 'Windows (PowerShell)',
  'instalacion.shLabel': 'Linux (bash)',
  'instalacion.copy': 'Copiar',
  'instalacion.copied': 'Copiado',
  'instalacion.copyError': 'No se pudo copiar; selecciona el comando y cópialo.',
  'instalacion.tested':
    'Probado en un ensayo con servicios reales de Windows: 17,9 s (15 dic 2026). En Ubuntu 22.04: 5,1 s del paquete a los dos servicios activos, con 49 migraciones.',
  'instalacion.docsCta': 'Leer la guía de instalación',

  'comunidad.eyebrow': 'Comunidad',
  'comunidad.title': 'Todo está en el repositorio',
  'comunidad.lead':
    'Cantera lo mantiene hoy una sola persona, @Magh97. El código, las decisiones y los pendientes están en GitHub; usa los issues para fallos o propuestas.',
  'comunidad.maintainer': 'Mantenimiento actual: @Magh97 en GitHub.',
  'comunidad.issueT': 'Abrir un issue',
  'comunidad.issueD': 'Para fallos, propuestas o dudas de uso.',
  'comunidad.onboardingT': 'Montar el entorno',
  'comunidad.onboardingD': 'La guía de onboarding cubre requisitos, migraciones y pruebas.',
  'comunidad.adrT': 'Discutir una decisión',
  'comunidad.adrD': 'Cada ADR guarda la alternativa descartada; abre un issue si quieres cambiarla.',
  'comunidad.mapTitle': 'Mapa del repositorio',
  'comunidad.mapRoadmap': 'Roadmap',
  'comunidad.mapRoadmapD': 'Lo que viene por versión y lo que está descartado.',
  'comunidad.mapV2': 'V2',
  'comunidad.mapV2D': 'Diseño de la siguiente etapa del producto.',
  'comunidad.mapChangelog': 'Changelog',
  'comunidad.mapChangelogD': 'Cambios por versión, hasta 2.2.0.',
  'comunidad.mapReleases': 'Releases',
  'comunidad.mapReleasesD': 'Versiones publicadas; la última, 2.2.0.',
  'comunidad.mapAdr': 'ADR',
  'comunidad.mapAdrD': 'Decisiones de arquitectura con su alternativa descartada.',
  'comunidad.mapOnboarding': 'Onboarding',
  'comunidad.mapOnboardingD': 'Cómo montar el entorno y ejecutar las pruebas.',
  'comunidad.mapOperations': 'Operaciones',
  'comunidad.mapOperationsD': 'Instalación, copias, actualización y diagnóstico.',
  'comunidad.mapActions': 'Actions',
  'comunidad.mapActionsD': 'Flujos de integración continua del repositorio.',
  'comunidad.status':
    'Estado al 23 de diciembre de 2026: implementación hasta 2.2.0; issues y cambios en GitHub.',

  'footer.tagline': 'Reclutamiento y selección. Se instala en tu servidor con PostgreSQL 18.',
  'footer.source': 'Código',
  'footer.docs': 'Documentación',
  'footer.issues': 'Issues',
  'footer.changelog': 'Cambios',
  'footer.backTop': 'Volver arriba',
  'footer.note': 'Cantera · Reclutamiento y selección, autoinstalable.',
}

const en: Record<keyof typeof es, string> = {
  'meta.title': 'Cantera — Recruiting and hiring on your own server',
  'meta.description':
    'Cantera brings requests, approvals, vacancies, candidates, interviews, offers and registered contracts into one self-installable flow with PostgreSQL 18. Code and documentation on GitHub.',

  'skip': 'Skip to content',
  'nav.label': 'Main navigation',
  'nav.recorrido': 'Flow',
  'nav.porDentro': 'Inside',
  'nav.decisiones': 'Decisions',
  'nav.instalacion': 'Install',
  'nav.comunidad': 'Community',
  'nav.github': 'Code on GitHub',
  'menu.open': 'Open menu',
  'menu.close': 'Close menu',
  'lang.label': 'Language',

  'hero.title': 'Every hire leaves a record.',
  'hero.lead':
    'Cantera brings the request for a position, the approvals, the vacancy, the candidates, the interviews, the offer and the registered contract into one flow. It installs on your server with PostgreSQL 18.',
  'hero.ctaCode': 'Read the code on GitHub',
  'hero.ctaInstall': 'Install on your server',
  'hero.shotAlt': 'Cantera interface showing a request approval',
  'hero.shotCaption': 'Real screenshot · demo data (Acme tenant)',
  'hero.shotLink': 'View the full record',
  'hero.fact1Label': 'Installation',
  'hero.fact1Value': 'Self-contained binary, Windows or Linux.',
  'hero.fact2Label': 'Data',
  'hero.fact2Value': 'PostgreSQL 18 on your server; each organization sees only its own.',
  'hero.fact3Label': 'Code',
  'hero.fact3Value': 'Public repository, with the documentation right beside it.',

  'recorrido.eyebrow': 'The flow',
  'recorrido.title': 'From a request for a position to a placement',
  'recorrido.lead':
    'Five linked milestones. Each one records who acted, when and why.',
  'recorrido.s1': 'Request',
  'recorrido.s2': 'Approval',
  'recorrido.s3': 'Vacancy and publication',
  'recorrido.s4': 'Candidates, questionnaire and interviews',
  'recorrido.s5': 'Offer, contract and placement',
  'recorrido.d1': 'New position, replacement, temporary, extension or closure, with its justification.',
  'recorrido.d2':
    'Multi-level chain by role and level; each step stores actor, reason and timestamp.',
  'recorrido.d3':
    'The vacancy comes from the approved request, and the publication text is stored as a record.',
  'recorrido.d4': 'CV inbox, tree questionnaire, interview stages and panel evaluation.',
  'recorrido.d5':
    'Salary band, candidate decision, contract registered with its hash and the process closed.',
  'recorrido.rolesTitle': 'Roles',
  'recorrido.role1': 'Requester',
  'recorrido.role2': 'Approver',
  'recorrido.role3': 'Recruitment',
  'recorrido.role4': 'Interview panel',
  'recorrido.role5': 'Administration',
  'recorrido.role6': 'Candidate',
  'recorrido.role1d': 'Requests a new position or a replacement with its justification.',
  'recorrido.role2d': 'Approves or rejects at their level of the chain, with a reason.',
  'recorrido.role3d':
    'Publishes vacancies, receives CVs, screens, schedules interviews and manages offers.',
  'recorrido.role4d': 'Interviews by stage and records their evaluation.',
  'recorrido.role5d': 'Configures the organization, catalogs and users.',
  'recorrido.role6d': 'Enters by link and completes their record and questionnaire, without an account.',
  'recorrido.companyT': 'Company mode',
  'recorrido.companyD':
    'The organization hires for itself: internal request, approvals, vacancy, interviews, offer and registered contract through to placement.',
  'recorrido.agencyT': 'Agency mode',
  'recorrido.agencyD':
    'The agency submits candidates to its clients, records placements and tracks fees, with data isolated per organization.',
  'recorrido.portalT': 'Candidate portal',
  'recorrido.portalD':
    'One link per application with verification: record, questionnaire and process status, with no sign-up or password.',

  'porDentro.eyebrow': 'Inside',
  'porDentro.title': 'Screens from the application',
  'porDentro.lead': 'Three screens of the running application, with demo data.',
  'porDentro.shot1Title': 'Request approval',
  'porDentro.shot1Desc':
    'The multi-level chain with actor, role, level, reason and timestamp at each step.',
  'porDentro.shot2Title': 'Process funnel',
  'porDentro.shot2Desc': 'Vacancies and applications by stage, with each one’s current state.',
  'porDentro.shot3Title': 'Placements',
  'porDentro.shot3Desc': 'Registered placements and fees in agency mode.',
  'porDentro.meta': 'Real screenshot · app in Spanish · demo data (Acme tenant)',
  'porDentro.open': 'Enlarge',
  'porDentro.close': 'Close',
  'porDentro.dialogLabel': 'Enlarged screenshot',

  'decisiones.eyebrow': 'Decisions',
  'decisiones.title': 'What is recorded and what stays out',
  'decisiones.lead':
    'The decisions that weigh most in daily use, with what each one leaves out.',
  'decisiones.colDecision': 'Decision',
  'decisiones.colPractice': 'In practice',
  'decisiones.colLimit': 'Limit',
  'decisiones.1d': 'Multi-level approvals',
  'decisiones.1p':
    'Every approval stores actor, role, level, reason and timestamp. The chain depends on the request type.',
  'decisiones.1l':
    'The chain is set by request type; if the type changes, the approval starts over.',
  'decisiones.2d': 'Tree questionnaires',
  'decisiones.2p':
    'A question can depend on an earlier answer. Knockout answers reject the application; red-flag answers only mark it.',
  'decisiones.2l':
    'The tree is set before the vacancy is published; it is not edited mid-process.',
  'decisiones.3d': 'Audit log',
  'decisiones.3p':
    'The table rejects UPDATE and DELETE at the database. Who approved a replacement is a query.',
  'decisiones.3l':
    'The DBA can drop the table; the daily digest is stored outside the database.',
  'decisiones.4d': 'Registered contract',
  'decisiones.4p':
    'It stores the contract with its hash and recomputes it on read to detect any change.',
  'decisiones.4l': 'It does not replace a legally binding e-signature.',
  'decisiones.5d': 'Portal without an account',
  'decisiones.5p': 'The candidate enters with one link per application and a verification.',
  'decisiones.5l':
    'No sign-up, password or app; if the candidate loses the link, recruitment sends it again.',
  'decisiones.6d': 'Operation on your server',
  'decisiones.6p':
    'One self-contained binary and PostgreSQL 18 on your server, with no Docker and no external services.',
  'decisiones.6l':
    'Your organization runs the installation; there is no managed monitoring or support.',
  'decisiones.outTitle': 'Out of scope',
  'decisiones.out1': 'E-signature with legal validity.',
  'decisiones.out2': 'Automatic publishing to job boards through an API.',
  'decisiones.out3': 'Payroll and employment registration.',
  'decisiones.note':
    'Several of these decisions have an ADR with the rejected alternative. If you want to discuss one, open an issue.',

  'instalacion.eyebrow': 'Install',
  'instalacion.title': 'Install on your server',
  'instalacion.lead':
    'Four steps with PostgreSQL 18 on the same server. The full commands are in the repository guide.',
  'instalacion.step1T': 'PostgreSQL 18',
  'instalacion.step1D':
    'PostgreSQL 18 on the same server, with a dedicated database for Cantera.',
  'instalacion.step2T': 'Installer',
  'instalacion.step2D':
    'Run the Windows or Linux installer. With -ValidateOnly or CANTERA_INSTALL_CHECK=1 it checks the environment without writing anything.',
  'instalacion.step3T': 'Migrations and role',
  'instalacion.step3D':
    'The installer applies the migrations and creates the cantera_app role with restricted permissions for traffic.',
  'instalacion.step4T': 'Startup and daily backup',
  'instalacion.step4D':
    'Start the API and the worker, check /health/ready and schedule a daily backup.',
  'instalacion.psLabel': 'Windows (PowerShell)',
  'instalacion.shLabel': 'Linux (bash)',
  'instalacion.copy': 'Copy',
  'instalacion.copied': 'Copied',
  'instalacion.copyError': 'Could not copy; select the command and copy it.',
  'instalacion.tested':
    'Tested in a run against real Windows services: 17.9 s (Dec 15, 2026). On Ubuntu 22.04: 5.1 s from package to both services active, with 49 migrations.',
  'instalacion.docsCta': 'Read the install guide',

  'comunidad.eyebrow': 'Community',
  'comunidad.title': 'Everything is in the repository',
  'comunidad.lead':
    'One person maintains Cantera today, @Magh97. The code, the decisions and the open work are on GitHub; use issues for bugs or proposals.',
  'comunidad.maintainer': 'Current maintainer: @Magh97 on GitHub.',
  'comunidad.issueT': 'Open an issue',
  'comunidad.issueD': 'For bugs, proposals or usage questions.',
  'comunidad.onboardingT': 'Set up the environment',
  'comunidad.onboardingD': 'The onboarding guide covers requirements, migrations and tests.',
  'comunidad.adrT': 'Discuss a decision',
  'comunidad.adrD':
    'Each ADR keeps the rejected alternative; open an issue if you want to change it.',
  'comunidad.mapTitle': 'Repository map',
  'comunidad.mapRoadmap': 'Roadmap',
  'comunidad.mapRoadmapD': 'What is planned per version and what has been ruled out.',
  'comunidad.mapV2': 'V2',
  'comunidad.mapV2D': 'Design for the next stage of the product.',
  'comunidad.mapChangelog': 'Changelog',
  'comunidad.mapChangelogD': 'Changes by version, up to 2.2.0.',
  'comunidad.mapReleases': 'Releases',
  'comunidad.mapReleasesD': 'Published releases; latest is 2.2.0.',
  'comunidad.mapAdr': 'ADR',
  'comunidad.mapAdrD': 'Architecture decisions with their rejected alternative.',
  'comunidad.mapOnboarding': 'Onboarding',
  'comunidad.mapOnboardingD': 'How to set up the environment and run the tests.',
  'comunidad.mapOperations': 'Operations',
  'comunidad.mapOperationsD': 'Installation, backups, upgrades and troubleshooting.',
  'comunidad.mapActions': 'Actions',
  'comunidad.mapActionsD': 'Continuous integration workflows of the repository.',
  'comunidad.status':
    'Status as of December 23, 2026: implementation up to 2.2.0; issues and changes on GitHub.',

  'footer.tagline': 'Recruiting and hiring. Installs on your server with PostgreSQL 18.',
  'footer.source': 'Code',
  'footer.docs': 'Documentation',
  'footer.issues': 'Issues',
  'footer.changelog': 'Changelog',
  'footer.backTop': 'Back to top',
  'footer.note': 'Cantera · Recruiting and hiring, self-hosted.',
}

export const copy = { es, en }

export type CopyKey = keyof typeof es
