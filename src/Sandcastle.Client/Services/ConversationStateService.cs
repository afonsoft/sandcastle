using System.Text.Json;

namespace Sandcastle.Client.Services;

/// <summary>
/// Fonte única de verdade da página de conversa (invariant SPEC-05):
/// acumula eventos do hub/backlog, deriva estado de execução, ação
/// pendente, task list e uso de tokens. Componentes assinam
/// <see cref="Changed"/> e nunca escrevem estado diretamente.
/// </summary>
public sealed class ConversationStateService : IAsyncDisposable
{
    private readonly SandcastleApiClient _api;
    private readonly ConversationHubClient _hub;
    private readonly ToastService? _toasts;
    private readonly List<ClientEvent> _events = [];
    private readonly HashSet<string> _eventIds = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _openGate = new(1, 1);
    private const int TerminalBufferMaxChars = 128 * 1024;
    private const int MaxRetainedEvents = 1000;
    private const int MaxRetainedScreenshots = 20;
    private CancellationTokenSource? _cts;
    private string? _lastStreamEventId;
    private DateTimeOffset _lastStreamEventTimestamp = DateTimeOffset.MinValue;

    public ConversationStateService(
        SandcastleApiClient api, ConversationHubClient hub,
        ToastService? toasts = null)
    {
        _api = api;
        _hub = hub;
        _toasts = toasts;
    }

    /// <summary>Disparado após qualquer mutação de estado relevante.</summary>
    public event Action? Changed;

    /// <summary>Eventos recentes retidos para renderização, em ordem de chegada (janela limitada).</summary>
    public IReadOnlyList<ClientEvent> Events => _events;

    /// <summary>
    /// SPEC-34: deltas efêmeros por <c>item_id</c> — slot provisório que o
    /// evento durável com o mesmo item_id substitui (removido em
    /// <see cref="Apply"/>). Ordem de chegada preservada.
    /// </summary>
    public IReadOnlyDictionary<string, string> LiveDeltas => _liveDeltas;
    private readonly Dictionary<string, System.Text.StringBuilder>
        _deltas = new();
    private readonly Dictionary<string, string> _liveDeltas = new();

    /// <summary>
    /// SPEC-41 RF-001: reasoning efêmero por item_id (canal "reasoning") —
    /// mesma semântica de supersedes que <see cref="LiveDeltas"/>, mas
    /// renderizado na ThinkingSection, não no content.
    /// </summary>
    public IReadOnlyDictionary<string, string> LiveReasoning => _liveReasoning;
    private readonly Dictionary<string, System.Text.StringBuilder>
        _reasoning = new();
    private readonly Dictionary<string, string> _liveReasoning = new();

    public ConversationItem? Conversation { get; private set; }
    public string ExecutionStatus { get; private set; } = "IDLE";
    public string? ErrorMessage { get; private set; }
    public PendingActionInfo? PendingAction { get; private set; }
    public IReadOnlyList<PlanItem> Plan { get; private set; } = [];
    public long PromptTokens { get; private set; }
    public long CompletionTokens { get; private set; }
    public double CostUsd { get; private set; }
    public bool Connected { get; private set; }
    /// <summary>True while the durable-event polling fallback replaces a blocked stream.</summary>
    public bool PollingFallbackActive { get; private set; }
    /// <summary>Current run activity derived from the newest actionable events.</summary>
    public string? CurrentActivity { get; private set; }
    public bool LoadingBacklog { get; private set; } = true;

    /// <summary>SPEC-41 RF-004: instante do último evento/delta recebido.</summary>
    public DateTimeOffset LastEventAt { get; private set; } =
        DateTimeOffset.UtcNow;

    /// <summary>
    /// SPEC-41 RF-004: true quando o run está RUNNING e há &gt;45s sem
    /// evento/delta/heartbeat — sinal de stall para a UI.
    /// </summary>
    public bool Stalled { get; private set; }

    /// <summary>Buffer de saída do terminal (live + obs de bash).</summary>
    public System.Text.StringBuilder TerminalBuffer { get; } = new();

    /// <summary>Screenshots de browser (filmstrip — último no fim).</summary>
    public List<string> Screenshots { get; } = [];

    /// <summary>Ação pendente de confirmação (confirmation mode).</summary>
    public sealed record PendingActionInfo(string ActionId, string Summary);

    /// <summary>Item do planner derivado de task_tracker actions.</summary>
    public sealed record PlanItem(string Title, string Status);

    /// <summary>Carrega conversa + backlog e abre o stream live do hub.</summary>
    public async Task OpenAsync(string conversationId, CancellationToken ct = default)
    {
        await _openGate.WaitAsync(ct);
        try
        {
            var previous = _cts;
            if (previous is not null)
            {
                await previous.CancelAsync();
            }

            ResetConversationState();
            var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _cts = streamCts;
            Conversation = await _api.GetConversationAsync(conversationId, streamCts.Token);
            ExecutionStatus = Conversation?.ExecutionStatus ?? "IDLE";

            var backlog = await _api.GetEventsAsync(conversationId, limit: 100, ct: streamCts.Token);
            foreach (var e in backlog)
            {
                Apply(e);
            }

            LoadingBacklog = false;
            Changed?.Invoke();

            if (_hub.State != Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Connected)
            {
                await _hub.StartAsync(streamCts.Token);
            }

            Connected = true;
            _hub.ConnectionChanged -= OnHubConnectionChanged;
            _hub.ConnectionChanged += OnHubConnectionChanged;
            LastEventAt = DateTimeOffset.UtcNow;
            Changed?.Invoke();

            // SPEC-41 RF-004: watchdog de stall — avalia o silêncio a cada 5s;
            // heartbeats de run_progress renovam LastEventAt e mantêm Stalled=false.
            _ = Task.Run(() => StallWatchdogAsync(streamCts.Token), streamCts.Token);

            var lastId = _events.Count > 0 ? _events[^1].Id : null;
            _ = Task.Run(() => EventStreamAsync(conversationId, lastId, streamCts.Token),
                streamCts.Token);

            // SPEC-34: pump do canal de deltas — efêmero, paralelo ao stream
            // durável; falha dele nunca derruba o stream principal.
            _ = Task.Run(() => DeltaPumpAsync(conversationId, streamCts.Token), streamCts.Token);
        }
        finally
        {
            _openGate.Release();
        }
    }

    private void ResetConversationState()
    {
        _events.Clear();
        _eventIds.Clear();
        _deltas.Clear();
        _liveDeltas.Clear();
        _reasoning.Clear();
        _liveReasoning.Clear();
        TerminalBuffer.Clear();
        Screenshots.Clear();
        Conversation = null;
        ExecutionStatus = "IDLE";
        ErrorMessage = null;
        PendingAction = null;
        Plan = [];
        PromptTokens = 0;
        CompletionTokens = 0;
        CostUsd = 0;
        Connected = false;
        CurrentActivity = null;
        LoadingBacklog = true;
        Stalled = false;
        LastEventAt = DateTimeOffset.UtcNow;
        _lastStreamEventId = null;
        _lastStreamEventTimestamp = DateTimeOffset.MinValue;
        PollingFallbackActive = false;
    }

    private async Task StallWatchdogAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                var stalled = ExecutionStatus == "RUNNING"
                    && DateTimeOffset.UtcNow - LastEventAt
                        > TimeSpan.FromSeconds(45);
                if (stalled != Stalled)
                {
                    Stalled = stalled;
                    Changed?.Invoke();
                }
            }
        }
        catch (OperationCanceledException) { /* dispose */ }
    }

    private void OnHubConnectionChanged(
        Microsoft.AspNetCore.SignalR.Client.HubConnectionState state)
    {
        Connected = state == Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Connected;
        Changed?.Invoke();
    }

    private async Task EventStreamAsync(
        string conversationId, string? lastId, CancellationToken ct)
    {
        var retryDelay = TimeSpan.FromSeconds(1);
        var emptyOrBrokenAttaches = 0;
        while (!ct.IsCancellationRequested)
        {
            if (emptyOrBrokenAttaches >= 3)
            {
                await PollEventStreamFallbackAsync(conversationId, ct);
                emptyOrBrokenAttaches = 0;
                continue;
            }

            var sawEvent = false;
            using var attachCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (ExecutionStatus == "RUNNING")
            {
                // OpenWebUiCode usa um watchdog curto de primeiro evento para
                // detectar proxy bufferizando SSE; aqui o attach SignalR recebe
                // o mesmo corte antes de assumir polling HTTP curto.
                attachCts.CancelAfter(TimeSpan.FromSeconds(15));
            }

            try
            {
                lastId = _lastStreamEventId ?? lastId;
                await EnsureHubConnectedAsync(attachCts.Token);
                await foreach (var e in _hub.JoinAsync(
                    Guid.Parse(conversationId), lastId, attachCts.Token))
                {
                    sawEvent = true;
                    emptyOrBrokenAttaches = 0;
                    retryDelay = TimeSpan.FromSeconds(1);
                    attachCts.CancelAfter(TimeSpan.FromSeconds(45));
                    Apply(e);
                    lastId = e.Id;
                    Changed?.Invoke();
                }

                if (!sawEvent)
                {
                    emptyOrBrokenAttaches++;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                // Watchdog do attach: stream aparentemente aberto, mas nenhum
                // evento passou pelo proxy. Conta como attach vazio/quebrado.
                emptyOrBrokenAttaches++;
            }
            catch (Exception ex)
            {
                emptyOrBrokenAttaches++;
                ErrorMessage = $"stream error: {ex.Message}";
                Connected = false;
                Changed?.Invoke();
                await Task.Delay(retryDelay, ct);
                retryDelay = TimeSpan.FromSeconds(
                    Math.Min(10, retryDelay.TotalSeconds * 2));
            }
        }
    }

    private async Task PollEventStreamFallbackAsync(
        string conversationId, CancellationToken ct)
    {
        PollingFallbackActive = true;
        Connected = true;
        ErrorMessage = null;
        Changed?.Invoke();
        var failures = 0;
        var startedAt = DateTimeOffset.UtcNow;
        try
        {
            while (!ct.IsCancellationRequested
                && DateTimeOffset.UtcNow - startedAt < TimeSpan.FromMinutes(1))
            {
                try
                {
                    await PollEventsOnceAsync(conversationId, ct);
                    failures = 0;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception)
                {
                    failures++;
                    if (failures >= 5)
                    {
                        return;
                    }
                }

                var delay = ExecutionStatus == "RUNNING" ? 1500 : 5000;
                await Task.Delay(delay, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // cancelamento esperado ao trocar de conversa
        }
        finally
        {
            PollingFallbackActive = false;
            Changed?.Invoke();
        }
    }

    private async Task PollEventsOnceAsync(string conversationId, CancellationToken ct)
    {
        var events = await _api.GetEventsSinceAsync(
            conversationId, _lastStreamEventTimestamp, limit: 100, ct);
        var applied = false;
        foreach (var e in events)
        {
            var isNew = !_eventIds.Contains(e.Id);
            Apply(e);
            applied |= isNew;
        }

        Connected = true;
        if (applied)
        {
            Changed?.Invoke();
        }
    }

    private async Task EnsureHubConnectedAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested
            && _hub.State != Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Connected)
        {
            if (_hub.State == Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Disconnected)
            {
                try { await _hub.StartAsync(ct); }
                catch (Exception) { await Task.Delay(1000, ct); }
            }
            await Task.Delay(250, ct);
        }

        if (!Connected)
        {
            Connected = true;
            Changed?.Invoke();
        }
    }

    private async Task DeltaPumpAsync(string conversationId, CancellationToken ct)
    {
        try
        {
            await foreach (var d in _hub.DeltasAsync(
                Guid.Parse(conversationId), ct))
            {
                ApplyDelta(d);
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException) { /* dispose */ }
        catch (Exception) { /* deltas são best-effort */ }
    }

    /// <summary>Aplica um frame de delta ao slot efêmero do item_id.</summary>
    internal void ApplyDelta(ConversationHubClient.DeltaItem d)
    {
        LastEventAt = DateTimeOffset.UtcNow;
        // SPEC-41 RF-001: canal "reasoning" acumula em slot paralelo.
        var store = d.Channel == "reasoning" ? _reasoning : _deltas;
        var live = d.Channel == "reasoning" ? _liveReasoning : _liveDeltas;
        if (!store.TryGetValue(d.ItemId, out var buf))
        {
            buf = new System.Text.StringBuilder();
            store[d.ItemId] = buf;
            live[d.ItemId] = "";
        }

        buf.Append(d.Text);
        live[d.ItemId] = buf.ToString();
    }

    /// <summary>Envia mensagem de usuário via REST (aparece no stream).</summary>
    public Task SendMessageAsync(string text, CancellationToken ct = default) =>
        _api.SendMessageAsync(Conversation!.Id, text, run: true, ct);

    public Task ConfirmAsync(bool approved, string? reason = null,
        CancellationToken ct = default) =>
        PendingAction is null
            ? Task.CompletedTask
            : RunControlAsync(
                c => _hub.ConfirmActionAsync(Guid.Parse(Conversation!.Id),
                    PendingAction.ActionId, approved, reason, c),
                c => _api.ConfirmConversationAsync(Conversation!.Id,
                    PendingAction.ActionId, approved, reason, c), ct);

    public Task InterruptAsync(CancellationToken ct = default) =>
        RunControlAsync(
            c => _hub.InterruptAsync(Guid.Parse(Conversation!.Id), c),
            c => _api.InterruptConversationAsync(Conversation!.Id, c), ct);

    /// <summary>SPEC-41 RF-005: pausa (resumível) o run corrente.</summary>
    public Task PauseAsync(CancellationToken ct = default) =>
        RunControlAsync(
            c => _hub.PauseAsync(Guid.Parse(Conversation!.Id), c),
            c => _api.PauseConversationAsync(Conversation!.Id, c), ct);

    /// <summary>SPEC-41 RF-005: retoma run pausado.</summary>
    public Task ResumeAsync(CancellationToken ct = default) =>
        RunControlAsync(
            c => _hub.ResumeAsync(Guid.Parse(Conversation!.Id), c),
            c => _api.ResumeConversationAsync(Conversation!.Id, c), ct);

    private async Task RunControlAsync(
        Func<CancellationToken, Task> action,
        Func<CancellationToken, Task> postFallback,
        CancellationToken ct)
    {
        try
        {
            if (_hub.State == Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Connected)
            {
                await action(ct);
            }
            else
            {
                await postFallback(ct);
            }
        }
        catch (InvalidOperationException)
        {
            await postFallback(ct);
        }
        catch (Exception ex)
        {
            // Control failures must surface as recoverable run errors, never as
            // an unhandled Blazor circuit exception from the composer.
            ErrorMessage = ex.Message;
            _toasts?.Error(ex.Message);
            Changed?.Invoke();
        }
    }

    /// <summary>Aplica um evento ao estado derivado (único writer).</summary>
    internal void Apply(ClientEvent e)
    {
        if (!_eventIds.Add(e.Id))
        {
            return; // dedup backlog/live overlap em O(1), não O(eventos)
        }

        LastEventAt = DateTimeOffset.UtcNow;
        // SPEC-34: durável supersedes — evento com item_id descarta o
        // slot de deltas efêmeros correspondente.
        if (e.ItemId is { } itemId)
        {
            _deltas.Remove(itemId);
            _liveDeltas.Remove(itemId);
            _reasoning.Remove(itemId);
            _liveReasoning.Remove(itemId);
        }

        _events.Add(e);
        TrimRetainedEvents();
        _lastStreamEventId = e.Id;
        _lastStreamEventTimestamp = e.Timestamp;
        switch (e.Kind)
        {
            case "ConversationStateUpdateEvent":
                if (e.Str("key") is null or "execution_status")
                {
                    ApplyStateUpdate(e.Get("value"));
                }
                if (ExecutionStatus is "FINISHED" or "READY" or "ERROR" or "STOPPED")
                {
                    CurrentActivity = null;
                    _deltas.Clear();
                    _liveDeltas.Clear();
                    _reasoning.Clear();
                    _liveReasoning.Clear();
                }
                break;

            case "TokenEvent":
                ApplyToken(e);
                break;

            case "ObservationEvent":
                ApplyObservation(e.Get("observation"));
                break;

            case "UserRejectObservation":
                PendingAction = null;
                break;

            case "AgentErrorEvent":
            case "ServerErrorEvent":
                ErrorMessage = e.Str("error") ?? e.Str("message")
                    ?? e.Raw.ToString()[..Math.Min(200, e.Raw.ToString().Length)];
                // SPEC-26 RF-004: erros de run viram toast persistente.
                _toasts?.Error(ErrorMessage);
                break;

            case "agent_diagnostic":
                ApplyDiagnostic(e);
                break;

            case "ActionEvent":
                UpdatePlan(e);
                CurrentActivity = e.ToolName() ?? e.Kind;
                if (e.ToolCommand() is { } cmd)
                {
                    AppendTerminalLine($"$ {cmd}");
                }
                break;
        }
    }

    private void TrimRetainedEvents()
    {
        while (_events.Count > MaxRetainedEvents)
        {
            _eventIds.Remove(_events[0].Id);
            _events.RemoveAt(0);
        }
    }

    private void AppendTerminalLine(string? text)
    {
        TerminalBuffer.AppendLine(text);
        if (TerminalBuffer.Length > TerminalBufferMaxChars)
        {
            TerminalBuffer.Remove(0, TerminalBuffer.Length - (TerminalBufferMaxChars / 2));
        }
    }

    private void ApplyStateUpdate(JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.String)
        {
            ExecutionStatus = v.GetString()!
                .ToUpperInvariant();
            return;
        }

        if (v.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        // upstream: { execution_status, pending_action, ... }
        if (v.TryGetProperty("execution_status", out var es))
        {
            ExecutionStatus = es.GetString()!.ToUpperInvariant();
        }

        if (v.TryGetProperty("pending_action", out var pa)
            && pa.ValueKind == JsonValueKind.Object)
        {
            PendingAction = new PendingActionInfo(
                pa.TryGetProperty("action_id", out var aid)
                    ? aid.GetString() ?? "" : "",
                pa.TryGetProperty("tool", out var t)
                    ? t.ToString() : pa.ToString());
        }

        if (v.TryGetProperty("pending_action", out var pa2)
            && pa2.ValueKind is JsonValueKind.Null)
        {
            PendingAction = null;
        }
    }

    private void ApplyToken(ClientEvent e)
    {
        if (e.Get("prompt_tokens").ValueKind == JsonValueKind.Number)
        {
            PromptTokens += e.Get("prompt_tokens").GetInt64();
        }

        if (e.Get("completion_tokens").ValueKind == JsonValueKind.Number)
        {
            CompletionTokens += e.Get("completion_tokens").GetInt64();
        }

        if (e.Get("cost_usd").ValueKind == JsonValueKind.Number)
        {
            CostUsd += e.Get("cost_usd").GetDouble();
        }
    }

    private void ApplyObservation(JsonElement obs)
    {
        if (obs.ValueKind == JsonValueKind.String)
        {
            AppendTerminalLine(obs.GetString());
            return;
        }

        if (obs.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (obs.TryGetProperty("screenshot_base64", out var shot))
        {
            Screenshots.Add(shot.GetString() ?? "");
            while (Screenshots.Count > MaxRetainedScreenshots)
            {
                Screenshots.RemoveAt(0);
            }

            return;
        }

        if (obs.TryGetProperty("output", out var o)
            && o.ValueKind == JsonValueKind.String)
        {
            // bash/file obs: { exit_code, output, error, timed_out }
            AppendTerminalLine(o.GetString());
            return;
        }

        AppendTerminalLine(obs.ToString());
    }

    private void ApplyDiagnostic(ClientEvent e)
    {
        // SPEC-26 RF-004: diagnósticos ≥warn notificam.
        var sev = e.Str("severity");
        if (sev is not ("warn" or "warning" or "error"))
        {
            return;
        }
        var msg = $"{e.Str("code")}: {e.Str("message")}";
        if (sev is "error") { _toasts?.Error(msg); }
        else { _toasts?.Warn(msg); }
    }

    private void UpdatePlan(ClientEvent e)
    {
        if (e.ToolName() is not ("task_tracker" or "plan"))
        {
            return;
        }

        // task_tracker.arguments: { tasks: [{title,status}, ...] } ou
        // { command: "plan", task_list: [...] } — tolerante a formatos.
        var tool = e.Get("tool");
        if (!tool.TryGetProperty("arguments", out var args)
            || args.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var items = new List<PlanItem>();
        foreach (var item in args.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.Array)
            .SelectMany(p => p.Value.EnumerateArray()))
        {
            var title = TitleOf(item);
            var status = item.TryGetProperty("status", out var s)
                ? s.GetString() ?? "pending" : "pending";
            if (title.Length > 0)
            {
                items.Add(new PlanItem(title, status));
            }
        }

        if (items.Count > 0)
        {
            Plan = items;
        }
    }

    private static string TitleOf(JsonElement item)
    {
        if (item.TryGetProperty("title", out var t))
        {
            return t.GetString() ?? "";
        }

        if (item.TryGetProperty("task", out var t2))
        {
            return t2.GetString() ?? "";
        }

        return item.ValueKind == JsonValueKind.String
            ? item.GetString() ?? "" : "";
    }

    public async ValueTask DisposeAsync()
    {
        _hub.ConnectionChanged -= OnHubConnectionChanged;
        if (_cts is not null)
        {
            await _cts.CancelAsync();
        }

        _openGate.Dispose();
    }
}