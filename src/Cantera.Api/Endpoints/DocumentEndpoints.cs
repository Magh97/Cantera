using Cantera.Api.Security;
using Cantera.Application.Catalogs.Documents;
using Cantera.Domain.Iam;

namespace Cantera.Api.Endpoints;

/// <summary>
/// TPL-10 and TPL-11. The six seeded types, a tenant's own, and the checklist a template carries.
/// The checklist is replaced whole because a half-edited checklist is a checklist nobody trusts.
/// </summary>
public static class DocumentEndpoints
{
    private sealed record AddTypeRequest(string? Key, string? Name);

    private sealed record DocumentRequest(Guid DocumentTypeId, bool Required);

    private sealed record ReplaceDocumentsRequest(IReadOnlyCollection<DocumentRequest>? Documents);

    public static IEndpointRouteBuilder MapDocumentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var types = endpoints.MapGroup("/document-types").WithTags("Catalogs");

        types.MapGet("/", async (DocumentHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ListTypesAsync(cancellationToken)))
            .WithName("documentTypes.list")
            .WithSummary("List hiring document types")
            .RequireSignedIn();

        types.MapPost("/", async (AddTypeRequest request, DocumentHandlers handler, CancellationToken cancellationToken) =>
            {
                var type = await handler.AddTypeAsync(request.Key, request.Name, cancellationToken);
                return Results.Created($"/api/v1/document-types/{type.Id}", type);
            })
            .WithName("documentTypes.create")
            .WithSummary("Add a document type")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        endpoints.MapPut("/job-templates/{id:guid}/documents", async (
                Guid id, ReplaceDocumentsRequest request, DocumentHandlers handler, CancellationToken cancellationToken) =>
                Results.Ok(await handler.ReplaceAsync(
                    id,
                    request.Documents?.Select(document => new TemplateDocumentDraft(document.DocumentTypeId, document.Required)).ToList(),
                    cancellationToken)))
            .WithName("jobTemplates.documents")
            .WithSummary("Replace the required and optional hiring document set")
            .RequireRoles(RoleKeys.Recruiter, RoleKeys.Administrator);

        return endpoints;
    }
}
