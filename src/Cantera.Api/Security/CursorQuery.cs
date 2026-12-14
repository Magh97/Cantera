using Cantera.Domain.Common;

namespace Cantera.Api.Security;

/// <summary>
/// The seek cursor is the id of the last row of the previous page. The directory resolves its
/// sort key, so the client does not need to know the timestamp format or the ordering columns.
/// </summary>
internal static class CursorQuery
{
    public static Guid? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (Guid.TryParse(value.Trim(), out var id))
        {
            return id;
        }

        throw new DomainException(
            ErrorCodes.ValidationFailed,
            "The cursor is the id of the last row of the previous page.",
            "cursor");
    }
}
