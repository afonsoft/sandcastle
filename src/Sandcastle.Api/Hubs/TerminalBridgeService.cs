using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Sandcastle.Api.Hubs;

/// <summary>
/// Terminal bridge MVP: bounded stdin buffering and per-subscriber terminal
/// output fan-out. Terminal output is a live transport; bounding it prevents
/// high-volume sessions or stalled websocket consumers from growing memory.
/// </summary>
public sealed class TerminalBridgeService
{
    private const int InputBufferSize = 256;
    private const int OutputSubscriberBufferSize = 256;

    private readonly ConcurrentDictionary<Guid,
        ConcurrentDictionary<Guid, Channel<string>>> _out = new();
    private readonly ConcurrentDictionary<Guid, Channel<string>> _in = new();

    /// <summary>Buffer terminal input for later consumption by the worker.</summary>
    public ValueTask WriteAsync(Guid conversationId, string data, CancellationToken ct) =>
        _in.GetOrAdd(conversationId, static _ => Channel.CreateBounded<string>(
            new BoundedChannelOptions(InputBufferSize)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait,
            })).Writer.WriteAsync(data, ct);

    /// <summary>Reads buffered terminal input (agent-worker side).</summary>
    public IAsyncEnumerable<string> ReadInputAsync(
        Guid conversationId, CancellationToken ct) =>
        _in.GetOrAdd(conversationId, static _ => Channel.CreateBounded<string>(
            new BoundedChannelOptions(InputBufferSize)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait,
            })).Reader.ReadAllAsync(ct);

    /// <summary>Publishes terminal output to hub subscribers.</summary>
    public ValueTask PublishAsync(Guid conversationId, string data, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_out.TryGetValue(conversationId, out var subscribers))
        {
            foreach (var subscriber in subscribers.Values)
            {
                subscriber.Writer.TryWrite(data);
            }
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Streams terminal output (hub side).</summary>
    public async IAsyncEnumerable<string> SubscribeAsync(
        Guid conversationId, [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateBounded<string>(
            new BoundedChannelOptions(OutputSubscriberBufferSize)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest,
            });
        var subscriptionId = Guid.NewGuid();
        var conversationSubs = _out.GetOrAdd(conversationId,
            static _ => new ConcurrentDictionary<Guid, Channel<string>>());
        conversationSubs[subscriptionId] = channel;
        try
        {
            await foreach (var chunk in channel.Reader.ReadAllAsync(ct))
            {
                yield return chunk;
            }
        }
        finally
        {
            conversationSubs.TryRemove(subscriptionId, out _);
            if (conversationSubs.IsEmpty)
            {
                _out.TryRemove(
                    new KeyValuePair<Guid, ConcurrentDictionary<Guid, Channel<string>>>(
                        conversationId, conversationSubs));
            }
        }
    }
}