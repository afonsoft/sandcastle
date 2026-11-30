using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;

using Sandcastle.Domain.Events;
using Sandcastle.Infrastructure.Conversations;
using Sandcastle.Infrastructure.Persistence;

namespace Sandcastle.IntegrationTests.Api;

/// <summary>
/// ConversationHub tests: join streams backlog + live events
/// (SPEC-04 RF-005).
/// </summary>
public sealed class SignalRConversationHubTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(), $"sc-hub-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Program> _factory;

    public SignalRConversationHubTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:Provider", "Sqlite");
            builder.UseSetting("Database:ConnectionString", $"Data Source={_dbPath};Default Timeout=10");
            builder.UseSetting("Observability:OtlpEndpoint", string.Empty);
            builder.UseSetting("Sandbox:DefaultImage", "bash:5");
            builder.UseSetting("Sandbox:InstanceOwner", $"test-{Guid.NewGuid():N}");
            builder.ConfigureServices(services =>
                services.Configure<HubOptions>(o => o.EnableDetailedErrors = true));
        });
    }

    public void Dispose()
    {
        _factory.Dispose();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    // SPEC-97: hub protegido pela FallbackPolicy — dev-login fornece o
    // cookie que o negotiate/websocket envia.
    private async Task<HubConnection> ConnectAsync()
    {
        using var http = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { HandleCookies = true });
        using var res = await http.PostAsJsonAsync(
            "/api/v1/auth/dev-login",
            new { email = "hub@local", displayName = "hub" });
        res.EnsureSuccessStatusCode();
        var cookie = res.Headers.GetValues("Set-Cookie")
            .First().Split(';')[0];

        return new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, "/hubs/conversations"),
                o =>
                {
                    o.HttpMessageHandlerFactory = _ =>
                        _factory.Server.CreateHandler();
                    o.Headers.Add("Cookie", cookie);
                })
            .Build();
    }

    [Fact]
    public async Task Join_Streams_Live_Events_In_Order()
    {
        await using var conn = await ConnectAsync();
        await conn.StartAsync();
        var convId = Guid.NewGuid();

        var received = new List<string>();
        var tcs = new TaskCompletionSource();
        var stream = conn.StreamAsync<JsonElement>(
            "JoinConversation", convId, (string?)null);
        var reader = Task.Run(async () =>
        {
            await foreach (var e in stream)
            {
                received.Add(e.GetProperty("id").GetString()!);
                if (received.Count == 2) tcs.TrySetResult();
            }
        });

        using var scope = _factory.Services.CreateScope();
        var events = scope.ServiceProvider
            .GetRequiredService<Sandcastle.Application.Events.IEventService>();
        var ids = new List<string>();
        foreach (var text in new[] { "um", "dois" })
        {
            var e = await events.AppendAsync(convId, new MessageEvent
            {
                Source = EventSource.User,
                LlmMessage = JsonSerializer.SerializeToElement(
                    new { role = "user", content = new[] { new { type = "text", text } } }),
            }, CancellationToken.None);
            ids.Add(e.Id);
        }

        var done = await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(10)));
        done.ShouldBe(tcs.Task, "hub stream timed out");
        received.ShouldBe(ids);
        await conn.StopAsync();
    }
    [Fact]
    public async Task Pause_Control_Appends_Event_Without_Hub_Error()
    {
        await using var conn = await ConnectAsync();
        await conn.StartAsync();
        var convId = Guid.NewGuid();
        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Conversations.Add(new ConversationRecord
            {
                Id = convId,
                Title = "pause test",
                ExecutionStatus = "RUNNING",
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        await conn.InvokeAsync("Pause", convId);

        using var scope = _factory.Services.CreateScope();
        var events = scope.ServiceProvider
            .GetRequiredService<Sandcastle.Application.Events.IEventService>();
        var page = await events.SearchAsync(convId,
            new Sandcastle.Application.Events.EventQuery(KindEq: "PauseEvent"),
            CancellationToken.None);
        page.Items.Count.ShouldBe(1);
        await conn.StopAsync();
    }

    [Fact]
    public async Task Pause_And_Interrupt_Have_Post_Fallbacks()
    {
        using var http = TestAuth.Login(_factory);
        var convId = Guid.NewGuid();
        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Conversations.Add(new ConversationRecord
            {
                Id = convId,
                Title = "post fallback",
                ExecutionStatus = "RUNNING",
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        (await http.PostAsync(
            $"/api/v1/app-conversations/{convId}/pause", null))
            .StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await http.PostAsync(
            $"/api/v1/app-conversations/{convId}/interrupt", null))
            .StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var scope = _factory.Services.CreateScope();
        var events = scope.ServiceProvider
            .GetRequiredService<Sandcastle.Application.Events.IEventService>();
        var page = await events.SearchAsync(convId,
            new Sandcastle.Application.Events.EventQuery(Limit: 100),
            CancellationToken.None);
        page.Items.Any(e => e is PauseEvent).ShouldBeTrue();
        page.Items.Any(e => e is InterruptEvent).ShouldBeTrue();
    }

    [Fact]
    public async Task Confirm_Post_Fallback_Validates_Action_Id_And_Conversation()
    {
        using var http = TestAuth.Login(_factory);
        var missing = Guid.NewGuid();
        (await http.PostAsJsonAsync(
                $"/api/v1/app-conversations/{missing}/confirm",
                new { action_id = "a1", approved = true }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var convId = Guid.NewGuid();
        using (var seed = _factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Conversations.Add(new ConversationRecord
            {
                Id = convId,
                Title = "confirm fallback",
                ExecutionStatus = "RUNNING",
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        (await http.PostAsJsonAsync(
                $"/api/v1/app-conversations/{convId}/confirm",
                new { action_id = "", approved = true }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

}