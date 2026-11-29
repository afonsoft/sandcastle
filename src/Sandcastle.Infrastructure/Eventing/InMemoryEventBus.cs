using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

using Sandcastle.Application.Events;
using Sandcastle.Domain.Events;

namespace Sandcastle.Infrastructure.Eventing;

/// <summary>
/// In-process event fan-out: bounded per-subscriber channels plus a small
/// pre-subscription journal. Live transport memory stays bounded while the
/// journal closes the race between backlog load and stream attach; durable
/// replay remains owned by <see cref="IEventService"/>.
/// </summary>
public sealed class InMemoryEventBus : IEventBus
{
    private const int SubscriberBufferSize = 256;
    private const int JournalBufferSize = 256;
    private const int GlobalBufferSize = 4096;
    private static readonly TimeSpan IdleCleanupDelay = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<Guid, ConversationFanout> _conversations = new();
    private readonly Channel<EventEnvelope> _global =
        System.Threading.Channels.Channel.CreateBounded<EventEnvelope>(
            new BoundedChannelOptions(GlobalBufferSize)
            {
                SingleReader = false,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.Wait,
            });

    /// <inheritdoc />
    public async ValueTask PublishAsync(Guid conversationId, EventBase e, CancellationToken ct)
    {
        PublishLocal(conversationId, e);
        await _global.Writer.WriteAsync(new EventEnvelope(conversationId, e), ct);
    }

    /// <summary>
    /// SPEC-36: injeta evento vindo de outra réplica só no fan-out da
    /// conversa — nunca no stream global (webhooks disparariam N×).
    /// </summary>
    internal ValueTask PublishLocalAsync(
        Guid conversationId, EventBase e, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        PublishLocal(conversationId, e);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<EventBase> SubscribeAsync(
        Guid conversationId, [EnumeratorCancellation] CancellationToken ct)
    {
        var registration = Register(conversationId);
        var fanout = registration.Fanout;
        var channel = registration.Channel;
        var subscriptionId = registration.SubscriptionId;
        var journal = registration.Journal;

        try
        {
            foreach (var e in journal)
            {
                yield return e;
            }

            await foreach (var e in channel.Reader.ReadAllAsync(ct))
            {
                yield return e;
            }
        }
        finally
        {
            var empty = false;
            lock (fanout.Sync)
            {
                fanout.Subscribers.Remove(subscriptionId);

                empty = fanout.Subscribers.Count == 0;
            }

            if (empty)
            {
                ScheduleIdleCleanup(conversationId, fanout);
            }
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<EventEnvelope> SubscribeAllAsync(
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var e in _global.Reader.ReadAllAsync(ct))
        {
            yield return e;
        }
    }

    private Registration Register(Guid conversationId)
    {
        while (true)
        {
            var fanout = _conversations.GetOrAdd(conversationId,
                static _ => new ConversationFanout());
            var channel = CreateSubscriberChannel();
            var subscriptionId = Guid.NewGuid();
            EventBase[] journal;
            lock (fanout.Sync)
            {
                if (!fanout.Retired)
                {
                    fanout.Subscribers[subscriptionId] = channel;
                    journal = [.. fanout.Journal];
                    fanout.Journal.Clear();
                    return new Registration(fanout, channel, subscriptionId, journal);
                }
            }
        }
    }

    private void PublishLocal(Guid conversationId, EventBase e)
    {
        while (true)
        {
            var fanout = _conversations.GetOrAdd(conversationId,
                static _ => new ConversationFanout());
            lock (fanout.Sync)
            {
                if (fanout.Retired)
                {
                    continue;
                }

                if (fanout.Subscribers.Count == 0)
                {
                    if (fanout.Journal.Count >= JournalBufferSize)
                    {
                        fanout.Journal.Dequeue();
                    }

                    fanout.Journal.Enqueue(e);
                    if (!fanout.CleanupScheduled)
                    {
                        fanout.CleanupScheduled = true;
                        ScheduleIdleCleanup(conversationId, fanout);
                    }

                    return;
                }

                foreach (var subscriber in fanout.Subscribers.Values)
                {
                    // DropOldest mantém o estado mais recente fluindo mesmo se um
                    // subscriber de UI pausar; replay durável cobre o reconnect.
                    subscriber.Writer.TryWrite(e);
                }

                return;
            }
        }
    }

    private void ScheduleIdleCleanup(Guid conversationId, ConversationFanout fanout) =>
        _ = Task.Run(async () =>
        {
            await Task.Delay(IdleCleanupDelay);
            lock (fanout.Sync)
            {
                fanout.CleanupScheduled = false;
                if (fanout.Subscribers.Count == 0)
                {
                    fanout.Retired = true;
                    _conversations.TryRemove(
                        new KeyValuePair<Guid, ConversationFanout>(conversationId, fanout));
                }
            }
        });

    private static Channel<EventBase> CreateSubscriberChannel() =>
        System.Threading.Channels.Channel.CreateBounded<EventBase>(
            new BoundedChannelOptions(SubscriberBufferSize)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest,
            });

    private sealed class ConversationFanout
    {
        public object Sync { get; } = new();
        public Dictionary<Guid, Channel<EventBase>> Subscribers { get; } = [];
        public Queue<EventBase> Journal { get; } = new();
        public bool CleanupScheduled { get; set; }
        public bool Retired { get; set; }
    }

    private sealed record Registration(
        ConversationFanout Fanout,
        Channel<EventBase> Channel,
        Guid SubscriptionId,
        EventBase[] Journal);
}