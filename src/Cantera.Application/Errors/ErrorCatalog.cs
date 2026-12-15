using Cantera.Domain.Common;

namespace Cantera.Application.Errors;

/// <summary>
/// The mapping from a code's family to an HTTP status, copied from API.md section 3.
/// The call site never chooses a status: it throws a code, and the middleware asks here.
/// </summary>
public static class ErrorCatalog
{
    private static readonly HashSet<string> Validation = new(StringComparer.Ordinal)
    {
        ErrorCodes.ValidationFailed,
        ErrorCodes.RequestIncomplete,
        ErrorCodes.SalaryBandInvalid,
        ErrorCodes.PublicationTooLong,
        ErrorCodes.TemplatePlaceholderUnknown,
        ErrorCodes.QuestionConditionInvalid,
        ErrorCodes.QuestionAnswerRequired,
        ErrorCodes.RejectionReasonRequired,
        ErrorCodes.OfferOutOfBand,
        ErrorCodes.HiringDocumentsMissing,
        ErrorCodes.SigningAppointmentRequired,
        ErrorCodes.ContractTemplateRequired,
        ErrorCodes.TerminationInvalid,
        ErrorCodes.ReplacementEmployeeRequired,
        ErrorCodes.CsvHeaderInvalid,
        ErrorCodes.ChartTooLarge,
        ErrorCodes.FileRejected,
        ErrorCodes.StorageQuotaExceeded,
        ErrorCodes.ConsentRequired,
        ErrorCodes.CandidateBlocked,
        ErrorCodes.CandidateDocumentsIncomplete,
    };

    private static readonly HashSet<string> Authentication = new(StringComparer.Ordinal)
    {
        ErrorCodes.InvalidCredentials,
        ErrorCodes.AccountLocked,
        ErrorCodes.Unauthorized,
        ErrorCodes.TokenExpired,
        ErrorCodes.TokenReused,
        ErrorCodes.MfaCodeInvalid,
        ErrorCodes.InvitationInvalid,
    };

    private static readonly HashSet<string> State = new(StringComparer.Ordinal)
    {
        ErrorCodes.OrgCycle,
        ErrorCodes.RequestStateInvalid,
        ErrorCodes.ApprovalOutOfOrder,
        ErrorCodes.RequestAlreadyConverted,
        ErrorCodes.VacancyStateInvalid,
        ErrorCodes.VacancyTemplateRequired,
        ErrorCodes.StageTransitionInvalid,
        ErrorCodes.InterviewConflict,
        ErrorCodes.OfferExpired,
        ErrorCodes.ContractTampered,
        ErrorCodes.CandidateHasActiveApplication,
        ErrorCodes.PositionOccupied,
        ErrorCodes.RetryLimitReached,
        ErrorCodes.Conflict,
        ErrorCodes.EmailAlreadyExists,
        ErrorCodes.EmployeeNumberTaken,
        ErrorCodes.MfaAlreadyEnabled,
        ErrorCodes.SecondAdministratorRequired,
    };

    public static int StatusFor(string code)
    {
        if (Authentication.Contains(code))
        {
            return 401;
        }

        if (code is ErrorCodes.Forbidden
            or ErrorCodes.NotInReportingChain
            or ErrorCodes.MfaEnrollmentRequired
            or ErrorCodes.PasswordChangeRequired)
        {
            return 403;
        }

        if (Validation.Contains(code))
        {
            return 422;
        }

        if (State.Contains(code))
        {
            return 409;
        }

        return code switch
        {
            ErrorCodes.NotFound => 404,
            ErrorCodes.TenantNotFound => 404,
            ErrorCodes.OidcNotConfigured => 404,
            ErrorCodes.OidcStateInvalid => 400,
            ErrorCodes.OidcTicketInvalid => 401,
            ErrorCodes.OidcAccountNotFound => 403,
            ErrorCodes.OidcProviderError => 502,
            ErrorCodes.LicenseInvalid => 400,
            ErrorCodes.SchemaAhead => 503,
            ErrorCodes.DatabaseUnavailable => 503,
            _ => 500,
        };
    }
}

