using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Sandcastle.Infrastructure.Conversations;
using Sandcastle.Infrastructure.Persistence;

using Shouldly;

namespace Sandcastle.IntegrationTests.Api;

/// <summary>SPEC-196: run evidence upload/list/download endpoints.</summary>
public sealed class Spec196RunEvidenceEndpointsTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(), $"sc-evidence-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _http;

    public Spec196RunEvidenceEndpointsTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Provider", "Sqlite");
            builder.UseSetting("Database:ConnectionString", $"Data Source={_dbPath};Default Timeout=10");
            builder.UseSetting("Observability:OtlpEndpoint", string.Empty);
        });
        _http = TestAuth.Login(_factory);
    }

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    [Fact]
    public async Task Evidence_Upload_List_Download_And_Bounds_Work()
    {
        var session = await _http.GetFromJsonAsync<JsonElement>("/api/v1/auth/session");
        var userId = session.GetProperty("user").GetProperty("id").GetGuid().ToString();
        var conversationId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Conversations.Add(new ConversationRecord
            {
                Id = conversationId,
                Title = "run",
                ExecutionStatus = "Ready",
                CreatedByUserId = userId,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        var upload = await _http.PostAsJsonAsync(
            $"/api/v1/app-conversations/{conversationId}/evidence", new
            {
                kind = "log",
                name = "terminal.log",
                content_type = "text/plain",
                content_base64 = Convert.ToBase64String("hello evidence"u8.ToArray()),
                provenance = "terminal",
                redacted = true,
            });
        upload.StatusCode.ShouldBe(HttpStatusCode.Created);
        var artifact = await upload.Content.ReadFromJsonAsync<JsonElement>();
        var id = artifact.GetProperty("id").GetGuid();
        artifact.GetProperty("size_bytes").GetInt32().ShouldBeGreaterThan(0);

        var list = await _http.GetFromJsonAsync<JsonElement[]>(
            $"/api/v1/app-conversations/{conversationId}/evidence");
        list!.ShouldContain(e => e.GetProperty("id").GetGuid() == id
            && e.GetProperty("provenance").GetString() == "terminal");

        var download = await _http.GetAsync(
            $"/api/v1/app-conversations/{conversationId}/evidence/{id}");
        download.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await download.Content.ReadAsStringAsync()).ShouldBe("hello evidence");

        (await _http.PostAsJsonAsync(
            $"/api/v1/app-conversations/{conversationId}/evidence", new
            {
                kind = "binary",
                name = "bad.bin",
                content_base64 = "eA==",
            })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }
}