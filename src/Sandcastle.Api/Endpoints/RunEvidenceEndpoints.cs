using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using Sandcastle.Api.ProblemDetails;
using Sandcastle.Application.Identity;
using Sandcastle.Infrastructure.Persistence;

namespace Sandcastle.Api.Endpoints;

/// <summary>SPEC-196: durable run evidence artifacts.</summary>
public static class RunEvidenceEndpoints
{
    private const int MaxEvidenceBytes = 2 * 1024 * 1024;
    private const int MaxName = 240;
    private static readonly HashSet<string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    { "screenshot", "video", "log", "diff", "report" };

    /// <summary>Maps run evidence endpoints under conversations.</summary>
    public static IEndpointRouteBuilder MapRunEvidenceEndpoints(
        this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/app-conversations/{conversationId:guid}/evidence")
            .WithTags("Conversations").RequireAuthorization();
        g.MapGet("/", ListAsync);
        g.MapPost("/", UploadAsync);
        g.MapGet("/{id:guid}", DownloadAsync);
        return app;
    }

    private static async Task<bool> CanAccessAsync(
        Guid conversationId, ICurrentUserAccessor current,
        IEffectiveOrgResolver orgs, AppDbContext db, CancellationToken ct)
    {
        var user = current.User;
        if (user is null) return false;
        var org = await orgs.ResolveAsync(user, null, ct);
        var userId = user.UserId.ToString();
        return await db.Conversations.AsNoTracking().AnyAsync(c =>
            c.Id == conversationId
            && (c.CreatedByUserId == userId || (org != null && c.OrgId == org.OrgId)), ct);
    }

    private static object ToDto(RunEvidenceRecord e) => new
    {
        e.Id,
        e.ConversationId,
        e.Kind,
        e.Name,
        e.ContentType,
        e.SizeBytes,
        e.Provenance,
        e.Redacted,
        e.CreatedAt,
        download_url = $"/api/v1/app-conversations/{e.ConversationId}/evidence/{e.Id}",
    };

    private static async Task<IResult> ListAsync(
        Guid conversationId, ICurrentUserAccessor current,
        IEffectiveOrgResolver orgs, AppDbContext db,
        HttpContext http, CancellationToken ct)
    {
        if (!await CanAccessAsync(conversationId, current, orgs, db, ct))
            return SandcastleProblemFactory.Create(http, 404, "conversation not found");
        var rows = await db.RunEvidence.AsNoTracking()
            .Where(e => e.ConversationId == conversationId)
            .Select(e => new { e.Id, e.CreatedAt })
            .Take(500).ToListAsync(ct);
        var ids = rows.OrderByDescending(e => e.CreatedAt).Select(e => e.Id).Take(200).ToList();
        var evidence = await db.RunEvidence.AsNoTracking()
            .Where(e => ids.Contains(e.Id)).ToListAsync(ct);
        return Results.Ok(evidence
            .OrderByDescending(e => e.CreatedAt).Select(ToDto).ToArray());
    }

    private static async Task<IResult> UploadAsync(
        Guid conversationId, [FromBody] RunEvidenceUploadRequest req,
        ICurrentUserAccessor current, IEffectiveOrgResolver orgs,
        AppDbContext db, HttpContext http, CancellationToken ct)
    {
        var user = current.User;
        if (user is null)
            return SandcastleProblemFactory.Create(http, 401, "auth required");
        if (!await CanAccessAsync(conversationId, current, orgs, db, ct))
            return SandcastleProblemFactory.Create(http, 404, "conversation not found");
        var kind = req.Kind?.Trim().ToLowerInvariant() ?? "";
        if (!Kinds.Contains(kind))
            return SandcastleProblemFactory.Create(http, 422, "invalid evidence kind");
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > MaxName || name.Contains('/') || name.Contains('\\'))
            return SandcastleProblemFactory.Create(http, 422, "invalid evidence name");
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(req.ContentBase64 ?? "");
        }
        catch (FormatException)
        {
            return SandcastleProblemFactory.Create(http, 422, "invalid base64 content");
        }
        if (bytes.Length is 0 || bytes.Length > MaxEvidenceBytes)
            return SandcastleProblemFactory.Create(http, 413, "evidence exceeds 2MiB cap");
        var count = await db.RunEvidence.CountAsync(e => e.ConversationId == conversationId, ct);
        if (count >= 100)
            return SandcastleProblemFactory.Create(http, 422, "evidence limit reached");

        var evidence = new RunEvidenceRecord
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            Kind = kind,
            Name = name,
            ContentType = string.IsNullOrWhiteSpace(req.ContentType)
                ? "application/octet-stream" : req.ContentType.Trim(),
            Content = bytes,
            SizeBytes = bytes.Length,
            Provenance = req.Provenance?.Trim(),
            Redacted = req.Redacted == true,
            CreatedByUserId = user.UserId.ToString(),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.RunEvidence.Add(evidence);
        await db.SaveChangesAsync(ct);
        return Results.Created(
            $"/api/v1/app-conversations/{conversationId}/evidence/{evidence.Id}",
            ToDto(evidence));
    }

    private static async Task<IResult> DownloadAsync(
        Guid conversationId, Guid id, ICurrentUserAccessor current,
        IEffectiveOrgResolver orgs, AppDbContext db,
        HttpContext http, CancellationToken ct)
    {
        if (!await CanAccessAsync(conversationId, current, orgs, db, ct))
            return SandcastleProblemFactory.Create(http, 404, "conversation not found");
        var evidence = await db.RunEvidence.AsNoTracking()
            .FirstOrDefaultAsync(e => e.ConversationId == conversationId && e.Id == id, ct);
        return evidence is null
            ? SandcastleProblemFactory.Create(http, 404, "evidence not found")
            : Results.File(evidence.Content, evidence.ContentType, evidence.Name);
    }
}

/// <summary>SPEC-196 upload payload.</summary>
public sealed record RunEvidenceUploadRequest(
    string? Kind, string? Name, string? ContentType,
    string? ContentBase64, string? Provenance, bool? Redacted);