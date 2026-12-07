namespace Cantera.Application.Notifications;

/// <summary>
/// NOT-02 and SCR-12. The keys the process enqueues. A rejection first looks for the stage's own
/// key and falls back to the default, so a tenant can write one email per stage or only one.
/// </summary>
public static class NotificationKeys
{
    public const string RequestSubmitted = "request.submitted";
    public const string RequestApproved = "request.approved";
    public const string RequestRejected = "request.rejected";
    public const string RequestAssigned = "request.assigned";
    public const string IntakeReceived = "intake.received";
    public const string ApplicationRejected = "application.rejected";
    public const string InterviewScheduled = "interview.scheduled";
    public const string InterviewCancelled = "interview.cancelled";
    public const string InterviewRescheduled = "interview.rescheduled";
    public const string InterviewProposalProposed = "interview.proposal.proposed";
    public const string InterviewProposalAccepted = "interview.proposal.accepted";
    public const string InterviewProposalRejected = "interview.proposal.rejected";
    public const string FinalistProposed = "finalist.proposed";
    public const string FinalistValidated = "finalist.validated";
    public const string SigningScheduled = "signing.scheduled";
    public const string SigningRescheduled = "signing.rescheduled";
    public const string SigningCancelled = "signing.cancelled";
    public const string ContractEnded = "contract.ended";
    public const string TerminationCancelled = "termination.cancelled";
    public const string TerminationRescheduled = "termination.rescheduled";
    public const string AgingOverdue = "aging.overdue";
    public const string ClientSubmissionSent = "client.submission.sent";
    public const string ClientSubmissionAccepted = "client.submission.accepted";
    public const string ClientSubmissionRejected = "client.submission.rejected";
    public const string ClientSubmissionWithdrawn = "client.submission.withdrawn";
    public const string PlacementCreated = "placement.created";
    public const string OfferExtended = "offer.extended";
    public const string OfferExpired = "offer.expired";
    public const string ContractRegistered = "contract.registered";
    public const string CandidateDocumentApproved = "candidate.document.approved";
    public const string CandidateDocumentRejected = "candidate.document.rejected";
    public const string CandidateDocumentsMissing = "candidate.documents.missing";

    public const string DefaultLocale = "es-MX";

    public static string RejectionFor(string stageKey) => $"{ApplicationRejected}.{stageKey}";
}

/// <summary>
/// NOT-01 and SCR-12. The templates every tenant is born with. They are data: a tenant edits the
/// subject and body, retires one, or adds a locale, without a deploy.
/// </summary>
public static class NotificationCatalog
{
    public static readonly IReadOnlyList<(string Key, string Subject, string Body)> FixedTemplates =
    [
        (
            NotificationKeys.RequestSubmitted,
            "Solicitud {folio} pendiente de aprobación",
            "Hola,\n\nLa solicitud {folio} para {puesto} espera tu decisión.\n\nCantera"),
        (
            NotificationKeys.RequestApproved,
            "Solicitud {folio} aprobada",
            "La solicitud {folio} para {puesto} fue aprobada.\n\nCantera"),
        (
            NotificationKeys.RequestRejected,
            "Solicitud {folio} rechazada",
            "La solicitud {folio} fue rechazada: {motivo}.\n\nCantera"),
        (
            NotificationKeys.RequestAssigned,
            "Solicitud {folio} asignada",
            "La solicitud {folio} para {puesto} fue asignada a un reclutador.\n\nCantera"),
        (
            NotificationKeys.IntakeReceived,
            "Recibimos tu CV",
            "Hola,\n\nRecibimos tu CV. Te contactaremos si el perfil avanza.\n\nCantera"),
        (
            NotificationKeys.ApplicationRejected,
            "Tu postulación a {puesto}",
            "Hola {candidato},\n\nTu postulación a {puesto} no continuará en esta ocasión. Gracias por tu tiempo.\n\nCantera"),
        (
            NotificationKeys.RejectionFor("screening"),
            "Tu postulación a {puesto} · filtro",
            "Hola {candidato},\n\nTras el filtro inicial, tu postulación a {puesto} no continúa.\n\nCantera"),
        (
            NotificationKeys.RejectionFor("interview"),
            "Tu postulación a {puesto} · entrevista",
            "Hola {candidato},\n\nTras la entrevista, tu postulación a {puesto} no continúa.\n\nCantera"),
        (
            NotificationKeys.RejectionFor("finalist"),
            "Tu postulación a {puesto} · finalistas",
            "Hola {candidato},\n\nTras la etapa de finalistas, tu postulación a {puesto} no continúa.\n\nCantera"),
        (
            NotificationKeys.InterviewScheduled,
            "Entrevista para {puesto}",
            "Hola {candidato},\n\nTu entrevista para {puesto} quedó agendada para {fecha}.\n\nCantera"),
        (
            NotificationKeys.InterviewCancelled,
            "Entrevista cancelada",
            "La entrevista para {puesto} del {fecha} fue cancelada: {motivo}.\n\nCantera"),
        (
            NotificationKeys.InterviewRescheduled,
            "Entrevista reprogramada",
            "La entrevista para {puesto} se movió a {fecha}.\n\nCantera"),
        (
            NotificationKeys.InterviewProposalProposed,
            "Nueva fecha propuesta para {puesto}",
            "Hola,\n\nHay una fecha propuesta para tu entrevista de {puesto}: {fecha}. Responde desde la agenda.\n\nCantera"),
        (
            NotificationKeys.InterviewProposalAccepted,
            "Fecha aceptada para {puesto}",
            "La fecha propuesta para {puesto} fue aceptada: {fecha}.\n\nCantera"),
        (
            NotificationKeys.InterviewProposalRejected,
            "Fecha rechazada para {puesto}",
            "La fecha propuesta para {puesto} fue rechazada: {motivo}.\n\nCantera"),
        (
            NotificationKeys.FinalistProposed,
            "Finalista propuesto",
            "Hola,\n\n{candidato} quedó propuesto como finalista para {puesto}. Confírmalo o recházalo desde la ficha.\n\nCantera"),
        (
            NotificationKeys.FinalistValidated,
            "Tu postulación avanza",
            "Hola {candidato},\n\nTu postulación a {puesto} quedó validada como finalista.\n\nCantera"),
        (
            NotificationKeys.SigningScheduled,
            "Cita de firma para {puesto}",
            "Hola {candidato},\n\nTu cita de firma para {puesto} quedó agendada para {fecha}.\n\nCantera"),
        (
            NotificationKeys.SigningRescheduled,
            "Cita de firma reprogramada",
            "Hola {candidato},\n\nTu cita de firma para {puesto} se movió a {fecha}.\n\nCantera"),
        (
            NotificationKeys.SigningCancelled,
            "Cita de firma cancelada",
            "Hola {candidato},\n\nTu cita de firma para {puesto} fue cancelada: {motivo}.\n\nCantera"),
        (
            NotificationKeys.ContractEnded,
            "Fin de tu contrato temporal",
            "Hola {candidato},\n\nTu contrato temporal terminó el {fecha}. Gracias por tu trabajo.\n\nCantera"),
        (
            NotificationKeys.TerminationCancelled,
            "Baja cancelada",
            "La baja de la solicitud {folio} fue cancelada: {motivo}.\n\nCantera"),
        (
            NotificationKeys.TerminationRescheduled,
            "Baja reprogramada",
            "La baja de la solicitud {folio} se movió al {fecha}: {motivo}.\n\nCantera"),
        (
            NotificationKeys.ClientSubmissionSent,
            "Nuevo candidato para {puesto}",
            "Hola,\n\nLa agencia propone a {candidato} para {puesto}. Revisa la propuesta y responde.\n\nCantera"),
        (
            NotificationKeys.ClientSubmissionAccepted,
            "Propuesta aceptada",
            "El cliente aceptó a {candidato} para {puesto}.\n\nCantera"),
        (
            NotificationKeys.ClientSubmissionRejected,
            "Propuesta rechazada",
            "El cliente rechazó a {candidato} para {puesto}: {motivo}.\n\nCantera"),
        (
            NotificationKeys.ClientSubmissionWithdrawn,
            "Propuesta retirada",
            "La agencia retiró la propuesta de {candidato} para {puesto}.\n\nCantera"),
        (
            NotificationKeys.PlacementCreated,
            "Colocación de {candidato}",
            "La agencia colocó a {candidato} en {puesto}. Revisa la colocación y su honorario.\n\nCantera"),
        (
            NotificationKeys.OfferExtended,
            "Tu oferta para {puesto}",
            "Hola {candidato},\n\nTu oferta para {puesto} vence el {fecha}.\n\nCantera"),
        (
            NotificationKeys.OfferExpired,
            "Tu oferta para {puesto} venció",
            "Hola {candidato},\n\nLa oferta para {puesto} venció el {fecha}.\n\nCantera"),
        (
            NotificationKeys.ContractRegistered,
            "Contrato registrado",
            "Hola {candidato},\n\nTu contrato para {puesto} quedó registrado. Inicio: {fecha}.\n\nCantera"),
        (
            NotificationKeys.CandidateDocumentApproved,
            "Documento aprobado",
            "Hola {candidato},\n\nTu documento {documento} fue aprobado. Revisa tu expediente en {enlace}.\n\nCantera"),
        (
            NotificationKeys.CandidateDocumentRejected,
            "Documento rechazado",
            "Hola {candidato},\n\nTu documento {documento} fue rechazado: {motivo}. Corrige y vuelve a subirlo en {enlace}.\n\nCantera"),
        (
            NotificationKeys.CandidateDocumentsMissing,
            "Documentos pendientes",
            "Hola {candidato},\n\nTu expediente tiene documentos obligatorios pendientes. Revisa la lista en {enlace}.\n\nCantera"),
    ];
}
