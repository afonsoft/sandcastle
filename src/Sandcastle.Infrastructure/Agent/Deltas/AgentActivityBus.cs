using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

using Sandcastle.Application.Events;

namespace Sandcastle.Infrastructure.Agent.Deltas;

/// <summary>
/// SPEC-34 RF-001: in-memory activity bus — one bounded channel per
/// subscriber keyed to its conversation; frames never persisted, dropped
/// when nobody listens, and lossy under consumer backpressure because the
/// durable event stream remains the authoritative final output.
/// </summary>
public sealed class AgentActivityBus : IAgentActivityBus
{
    private readonly ConcurrentDictionary<Guid,
        ConcurrentDictionary<Guid, Channel<DeltaFrame>>> _subs = new();

    /// <inheritdoc />
    public void Publish(Guid conversationId, DeltaFrame frame)
    {
        // Faz fan-out apenas na conversa alvo em vez de varrer subscribers
        // de todas as conversas ativas a cada token streamado.
        if (!_subs.TryGetValue(conversationId, out var subscribers))
        {
            return;
        }

        foreach (var sub in subscribers.Values)
        {
            sub.Writer.TryWrite(frame);
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<DeltaFrame> SubscribeAsync(
        Guid conversationId, [EnumeratorCancellation] CancellationToken ct)
    {
        var ch = Channel.CreateBounded<DeltaFrame>(
            new BoundedChannelOptions(128)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest,
            });
        var key = Guid.NewGuid();
        var subscribers = _subs.GetOrAdd(conversationId,
            static _ => new ConcurrentDictionary<Guid, Channel<DeltaFrame>>());
        subscribers[key] = ch;
        try
        {
            await foreach (var f in ch.Reader.ReadAllAsync(ct))
            {
                yield return f;
            }
        }
        finally
        {
            subscribers.TryRemove(key, out _);
            if (subscribers.IsEmpty)
            {
                _subs.TryRemove(
                    new KeyValuePair<Guid, ConcurrentDictionary<Guid, Channel<DeltaFrame>>>(
                        conversationId, subscribers));
            }
        }
    }
}