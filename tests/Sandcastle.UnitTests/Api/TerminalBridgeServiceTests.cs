using Sandcastle.Api.Hubs;

namespace Sandcastle.UnitTests.Api;

/// <summary>Terminal bridge fan-out/backpressure regression tests.</summary>
public sealed class TerminalBridgeServiceTests
{
    [Fact]
    public async Task Output_Fans_Out_To_Every_Subscriber()
    {
        var bridge = new TerminalBridgeService();
        var conv = Guid.NewGuid();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var first = new List<string>();
        var second = new List<string>();

        async Task ReadInto(List<string> target)
        {
            await foreach (var chunk in bridge.SubscribeAsync(conv, cts.Token))
            {
                target.Add(chunk);
                if (target.Count == 2) break;
            }
        }

        var readers = Task.WhenAll(ReadInto(first), ReadInto(second));
        await Task.Delay(100, cts.Token);
        await bridge.PublishAsync(conv, "one", cts.Token);
        await bridge.PublishAsync(conv, "two", cts.Token);
        await readers;

        first.ShouldBe(["one", "two"]);
        second.ShouldBe(["one", "two"]);
    }

    [Fact]
    public async Task Input_Remains_Buffered_For_Worker()
    {
        var bridge = new TerminalBridgeService();
        var conv = Guid.NewGuid();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await bridge.WriteAsync(conv, "pwd\n", cts.Token);

        await foreach (var chunk in bridge.ReadInputAsync(conv, cts.Token))
        {
            chunk.ShouldBe("pwd\n");
            return;
        }

        throw new Shouldly.ShouldAssertException("terminal input was not buffered");
    }
}