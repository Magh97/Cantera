namespace Cantera.Api.Security;

/// <summary>
/// IAM-09. Marks the two endpoints a user without a factor may call with the enrollment ticket the
/// login issued. Every other route refuses that ticket as a session, because it is not one.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowMfaEnrollmentAttribute : Attribute;
