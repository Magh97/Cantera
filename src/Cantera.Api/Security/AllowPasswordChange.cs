namespace Cantera.Api.Security;

/// <summary>
/// S-08. Marks the few endpoints an account with a temporary password may still call: read the
/// profile (to learn it must change the password), sign out, change the password and finish MFA
/// enrollment. Every business endpoint answers PASSWORD_CHANGE_REQUIRED until the password changes.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowPasswordChangeAttribute : Attribute;
