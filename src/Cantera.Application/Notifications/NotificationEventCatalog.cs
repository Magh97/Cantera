namespace Cantera.Application.Notifications;

/// <summary>
/// V2-086 and V2-087. The events the product emits, their Spanish label and the channels they use.
/// The email is for the high-signal events: a proposal or a finalist proposal waits in the centre,
/// while an answer, a scheduled interview, a contract or a departure also leaves by mail. A tenant
/// edits the channels; an event without a row uses both, so a new key is never lost.
/// </summary>
public static class NotificationEventCatalog
{
    public static readonly IReadOnlyList<(string Key, string Label, string Group, bool InApp, bool Email)> FixedEvents =
    [
        (NotificationKeys.RequestSubmitted, "Solicitud enviada", "Solicitudes", true, true),
        (NotificationKeys.RequestApproved, "Solicitud aprobada", "Solicitudes", true, true),
        (NotificationKeys.RequestRejected, "Solicitud rechazada", "Solicitudes", true, true),
        (NotificationKeys.RequestAssigned, "Solicitud asignada", "Solicitudes", true, true),
        (NotificationKeys.IntakeReceived, "CV recibido", "Candidatos", true, true),
        (NotificationKeys.ApplicationRejected, "Postulación rechazada", "Candidatos", true, true),
        (NotificationKeys.CandidateDocumentApproved, "Documento aprobado", "Candidatos", true, true),
        (NotificationKeys.CandidateDocumentRejected, "Documento rechazado", "Candidatos", true, true),
        (NotificationKeys.CandidateDocumentsMissing, "Documentos pendientes", "Candidatos", true, true),
        (NotificationKeys.InterviewScheduled, "Entrevista agendada", "Entrevistas", true, true),
        (NotificationKeys.InterviewCancelled, "Entrevista cancelada", "Entrevistas", true, true),
        (NotificationKeys.InterviewRescheduled, "Entrevista reprogramada", "Entrevistas", true, true),
        (NotificationKeys.InterviewProposalProposed, "Fecha propuesta", "Entrevistas", true, false),
        (NotificationKeys.InterviewProposalAccepted, "Fecha aceptada", "Entrevistas", true, true),
        (NotificationKeys.InterviewProposalRejected, "Fecha rechazada", "Entrevistas", true, true),
        (NotificationKeys.FinalistProposed, "Finalista propuesto", "Finalista", true, false),
        (NotificationKeys.FinalistValidated, "Finalista validado", "Finalista", true, true),
        (NotificationKeys.SigningScheduled, "Cita de firma agendada", "Contrato", true, true),
        (NotificationKeys.SigningRescheduled, "Cita de firma reprogramada", "Contrato", true, true),
        (NotificationKeys.SigningCancelled, "Cita de firma cancelada", "Contrato", true, true),
        (NotificationKeys.ContractRegistered, "Contrato registrado", "Contrato", true, true),
        (NotificationKeys.ContractEnded, "Contrato temporal terminado", "Contrato", true, true),
        (NotificationKeys.OfferExtended, "Oferta extendida", "Cierre", true, true),
        (NotificationKeys.OfferExpired, "Oferta vencida", "Cierre", true, true),
        (NotificationKeys.TerminationCancelled, "Baja cancelada", "Cierre", true, true),
        (NotificationKeys.TerminationRescheduled, "Baja reprogramada", "Cierre", true, true),
        (NotificationKeys.AgingOverdue, "Postulación vencida", "Tiempos", true, false),
        (NotificationKeys.ClientSubmissionSent, "Candidato enviado al cliente", "Agencia", true, true),
        (NotificationKeys.ClientSubmissionAccepted, "Propuesta aceptada", "Agencia", true, true),
        (NotificationKeys.ClientSubmissionRejected, "Propuesta rechazada", "Agencia", true, true),
        (NotificationKeys.ClientSubmissionWithdrawn, "Propuesta retirada", "Agencia", true, true),
        (NotificationKeys.PlacementCreated, "Colocación", "Agencia", true, true),
    ];

    public static bool EmailByDefault(string key) =>
        Find(key)?.Email ?? true;

    public static bool InAppByDefault(string key) =>
        Find(key)?.InApp ?? true;

    private static (string Key, string Label, string Group, bool InApp, bool Email)? Find(string key)
    {
        foreach (var row in FixedEvents)
        {
            if (row.Key == key)
            {
                return row;
            }
        }

        return null;
    }
}
