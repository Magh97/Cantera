namespace Cantera.Domain.Common;

/// <summary>
/// Every code in API.md section 3. A code is permanent: it is never reused for another
/// condition, and an HTTP status is derived from its family here and nowhere else.
/// </summary>
public static class ErrorCodes
{
    // Authentication
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string AccountLocked = "ACCOUNT_LOCKED";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string TokenExpired = "TOKEN_EXPIRED";
    public const string TokenReused = "TOKEN_REUSED";

    // Authorization
    public const string Forbidden = "FORBIDDEN";
    public const string NotInReportingChain = "NOT_IN_REPORTING_CHAIN";
    public const string PasswordChangeRequired = "PASSWORD_CHANGE_REQUIRED";
    public const string SecondAdministratorRequired = "SECOND_ADMINISTRATOR_REQUIRED";

    // Validation
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string RequestIncomplete = "REQUEST_INCOMPLETE";
    public const string SalaryBandInvalid = "SALARY_BAND_INVALID";
    public const string PublicationTooLong = "PUBLICATION_TOO_LONG";
    public const string TemplatePlaceholderUnknown = "TEMPLATE_PLACEHOLDER_UNKNOWN";
    public const string QuestionConditionInvalid = "QUESTION_CONDITION_INVALID";
    public const string QuestionAnswerRequired = "QUESTION_ANSWER_REQUIRED";
    public const string RejectionReasonRequired = "REJECTION_REASON_REQUIRED";
    public const string OfferOutOfBand = "OFFER_OUT_OF_BAND";
    public const string HiringDocumentsMissing = "HIRING_DOCUMENTS_MISSING";
    public const string SigningAppointmentRequired = "SIGNING_APPOINTMENT_REQUIRED";
    public const string ContractTemplateRequired = "CONTRACT_TEMPLATE_REQUIRED";
    public const string TerminationInvalid = "TERMINATION_INVALID";
    public const string ReplacementEmployeeRequired = "REPLACEMENT_EMPLOYEE_REQUIRED";
    public const string CsvHeaderInvalid = "CSV_HEADER_INVALID";
    public const string ChartTooLarge = "CHART_TOO_LARGE";

    // State
    public const string OrgCycle = "ORG_CYCLE";
    public const string RequestStateInvalid = "REQUEST_STATE_INVALID";
    public const string ApprovalOutOfOrder = "APPROVAL_OUT_OF_ORDER";
    public const string RequestAlreadyConverted = "REQUEST_ALREADY_CONVERTED";
    public const string VacancyStateInvalid = "VACANCY_STATE_INVALID";
    public const string VacancyTemplateRequired = "VACANCY_TEMPLATE_REQUIRED";
    public const string StageTransitionInvalid = "STAGE_TRANSITION_INVALID";
    public const string InterviewConflict = "INTERVIEW_CONFLICT";
    public const string OfferExpired = "OFFER_EXPIRED";
    public const string ContractTampered = "CONTRACT_TAMPERED";
    public const string CandidateHasActiveApplication = "CANDIDATE_HAS_ACTIVE_APPLICATION";
    public const string PositionOccupied = "POSITION_OCCUPIED";
    public const string RetryLimitReached = "RETRY_LIMIT_REACHED";
    public const string Conflict = "CONFLICT";

    // Resource
    public const string NotFound = "NOT_FOUND";

    // Uniqueness
    public const string EmailAlreadyExists = "EMAIL_ALREADY_EXISTS";
    public const string EmployeeNumberTaken = "EMPLOYEE_NUMBER_TAKEN";

    // Upload
    public const string FileRejected = "FILE_REJECTED";
    public const string StorageQuotaExceeded = "STORAGE_QUOTA_EXCEEDED";

    // Consent and blocking
    public const string ConsentRequired = "CONSENT_REQUIRED";
    public const string CandidateBlocked = "CANDIDATE_BLOCKED";
    public const string CandidateDocumentsIncomplete = "CANDIDATE_DOCUMENTS_INCOMPLETE";

    // Licensing and operation
    public const string LicenseInvalid = "LICENSE_INVALID";
    public const string SchemaAhead = "SCHEMA_AHEAD";
    public const string DatabaseUnavailable = "DATABASE_UNAVAILABLE";

    // Second factor
    public const string MfaCodeInvalid = "MFA_CODE_INVALID";
    public const string InvitationInvalid = "INVITATION_INVALID";
    public const string MfaAlreadyEnabled = "MFA_ALREADY_ENABLED";
    public const string MfaEnrollmentRequired = "MFA_ENROLLMENT_REQUIRED";

    // Hosted operation
    public const string TenantNotFound = "TENANT_NOT_FOUND";

    // Directory sign-in
    public const string OidcNotConfigured = "OIDC_NOT_CONFIGURED";
    public const string OidcStateInvalid = "OIDC_STATE_INVALID";
    public const string OidcTicketInvalid = "OIDC_TICKET_INVALID";
    public const string OidcAccountNotFound = "OIDC_ACCOUNT_NOT_FOUND";
    public const string OidcProviderError = "OIDC_PROVIDER_ERROR";
}

