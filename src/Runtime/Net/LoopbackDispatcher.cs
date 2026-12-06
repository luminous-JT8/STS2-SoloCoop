using System;
using System.Collections.Generic;
using SoloCoop.Core;

namespace SoloCoop.Runtime.Net;

/// <summary>
/// Non-reentrant FIFO in-process message dispatcher with load-time buffering support (Design Doc §2.1.3).
/// Kept independent of sts2.dll types so it can be unit-tested out-of-process.
/// </summary>
internal sealed class LoopbackDispatcher
{
    private readonly Dictionary<Type, List<Delegate>> _handlers = new();
    private readonly Queue<Action> _dispatchQueue = new();
    private readonly List<Action> _buffered = new();
    private bool _isDispatching;
    private bool _isBuffering;

    public bool IsBuffering => _isBuffering;

    public void Register(Type messageType, Delegate handler)
    {
        if (!_handlers.TryGetValue(messageType, out List<Delegate>? list))
        {
            list = new List<Delegate>();
            _handlers[messageType] = list;
        }

        if (!list.Contains(handler))
        {
            list.Add(handler);
        }
    }

    public void Unregister(Type messageType, Delegate handler)
    {
        if (_handlers.TryGetValue(messageType, out List<Delegate>? list))
        {
            list.Remove(handler);
        }
    }

    public void SetBuffering(bool buffering)
    {
        if (_isBuffering == buffering)
        {
            return;
        }

        _isBuffering = buffering;
        if (!_isBuffering && _buffered.Count > 0)
        {
            Action[] pending = _buffered.ToArray();
            _buffered.Clear();
            foreach (Action item in pending)
            {
                EnqueueOrRun(item);
            }
        }
    }

    public void Dispatch<T>(T message, ulong senderId, bool shouldBuffer, Action<Delegate, T, ulong> invoker)
    {
        Action work = () => InvokeHandlers(typeof(T), message, senderId, invoker);
        if (_isBuffering && shouldBuffer)
        {
            _buffered.Add(work);
            return;
        }

        EnqueueOrRun(work);
    }

    public void Clear()
    {
        _handlers.Clear();
        _dispatchQueue.Clear();
        _buffered.Clear();
        _isDispatching = false;
        _isBuffering = false;
    }

    private void EnqueueOrRun(Action work)
    {
        _dispatchQueue.Enqueue(work);
        if (_isDispatching)
        {
            // Non-reentrant: nested dispatches wait for the outer loop to drain in FIFO order.
            return;
        }

        _isDispatching = true;
        try
        {
            while (_dispatchQueue.Count > 0)
            {
                Action next = _dispatchQueue.Dequeue();
                next();
            }
        }
        finally
        {
            _isDispatching = false;
        }
    }

    private void InvokeHandlers<T>(Type messageType, T message, ulong senderId, Action<Delegate, T, ulong> invoker)
    {
        if (!_handlers.TryGetValue(messageType, out List<Delegate>? list) || list.Count == 0)
        {
            return;
        }

        // Snapshot handler list so unregistration during dispatch does not throw.
        Delegate[] snapshot = list.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
        {
            try
            {
                invoker(snapshot[i], message, senderId);
            }
            catch (Exception ex)
            {
                SoloLog.Error($"Loopback handler failed for {messageType.Name} (sender={senderId})", ex);
            }
        }
    }
}
