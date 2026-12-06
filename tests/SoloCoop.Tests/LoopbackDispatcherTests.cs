using System;
using System.Collections.Generic;
using SoloCoop.Core;
using SoloCoop.Runtime.Net;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class LoopbackDispatcherTests
{
    private sealed record TestMessage(string Name);

    [Fact]
    public void Dispatch_EnforcesNonReentrantFifoOrder()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            LoopbackDispatcher dispatcher = new();
            List<string> trace = new();

            Action<TestMessage, ulong>? handler = null;
            handler = (msg, sender) =>
            {
                trace.Add($"enter:{msg.Name}@{sender}");
                if (msg.Name == "first")
                {
                    dispatcher.Dispatch(
                        new TestMessage("second"),
                        2UL,
                        shouldBuffer: true,
                        static (d, m, s) => ((Action<TestMessage, ulong>)d)(m, s));
                }

                trace.Add($"exit:{msg.Name}@{sender}");
            };

            dispatcher.Register(typeof(TestMessage), handler);
            dispatcher.Dispatch(
                new TestMessage("first"),
                1UL,
                shouldBuffer: true,
                static (d, m, s) => ((Action<TestMessage, ulong>)d)(m, s));

            // Because dispatch is non-reentrant, "first" must finish completely before "second" begins.
            Assert.Equal(
                new[] { "enter:first@1", "exit:first@1", "enter:second@2", "exit:second@2" },
                trace);
        }
        finally
        {
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void SetBuffering_QueuesBufferableMessagesAndFlushesInOrder()
    {
        LoopbackDispatcher dispatcher = new();
        List<string> received = new();

        Action<TestMessage, ulong> handler = (msg, sender) => received.Add($"{msg.Name}@{sender}");
        dispatcher.Register(typeof(TestMessage), handler);

        dispatcher.SetBuffering(true);
        dispatcher.Dispatch(new TestMessage("buffered-1"), 1UL, shouldBuffer: true, static (d, m, s) => ((Action<TestMessage, ulong>)d)(m, s));
        dispatcher.Dispatch(new TestMessage("immediate"), 2UL, shouldBuffer: false, static (d, m, s) => ((Action<TestMessage, ulong>)d)(m, s));
        dispatcher.Dispatch(new TestMessage("buffered-2"), 3UL, shouldBuffer: true, static (d, m, s) => ((Action<TestMessage, ulong>)d)(m, s));

        Assert.Equal(new[] { "immediate@2" }, received);

        dispatcher.SetBuffering(false);
        Assert.Equal(new[] { "immediate@2", "buffered-1@1", "buffered-2@3" }, received);
    }

    [Fact]
    public void UnregisterDuringDispatch_DoesNotThrow()
    {
        LoopbackDispatcher dispatcher = new();
        int count = 0;

        Action<TestMessage, ulong>? selfRemoving = null;
        selfRemoving = (msg, sender) =>
        {
            count++;
            dispatcher.Unregister(typeof(TestMessage), selfRemoving!);
        };

        dispatcher.Register(typeof(TestMessage), selfRemoving);
        dispatcher.Dispatch(new TestMessage("once"), 1UL, shouldBuffer: false, static (d, m, s) => ((Action<TestMessage, ulong>)d)(m, s));
        dispatcher.Dispatch(new TestMessage("twice"), 1UL, shouldBuffer: false, static (d, m, s) => ((Action<TestMessage, ulong>)d)(m, s));

        Assert.Equal(1, count);
    }
}
