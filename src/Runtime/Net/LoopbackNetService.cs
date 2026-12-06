using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game.Sync;
using MegaCrit.Sts2.Core.Multiplayer.Quality;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Net;

/// <summary>
/// In-process INetHostGameService with a mutable sender NetId (Design Doc §2.1).
/// Keeps STS2's real multiplayer pipeline active (NetGameType.Host) with zero network sockets.
/// </summary>
internal sealed class LoopbackNetService : INetHostGameService, ILoopbackSessionHandle
{
    private readonly LoopbackDispatcher _dispatcher = new();
    private readonly List<NetClientData> _connectedPeers = new();
    private ulong _currentSenderId;

    public LoopbackNetService(ulong hostNetId)
    {
        HostNetId = hostNetId;
        _currentSenderId = hostNetId;
        IsConnected = true;
        LocalVersion = PeerVersionInfo.LocalDefault();
        SoloLog.Info($"LoopbackNetService created (host={hostNetId}).");
    }

    public ulong HostNetId { get; }
    public ulong CurrentSenderId => _currentSenderId;

    public ulong NetId => _currentSenderId;
    public bool IsConnected { get; private set; }
    public bool IsGameLoading { get; private set; }
    public NetGameType Type => NetGameType.Host;
    public PlatformType Platform => PlatformType.None;
    public PeerVersionInfo LocalVersion { get; }
    public NetHost? NetHost => null;
    public IReadOnlyList<NetClientData> ConnectedPeers => _connectedPeers;

    public event Action<NetErrorInfo>? Disconnected;
    public event Action<ulong>? ClientConnected;
    public event Action<ulong, NetErrorInfo>? ClientDisconnected;

#pragma warning disable CS0067
    public event Action<ulong, NetErrorInfo>? ClientConnectionFailed;
#pragma warning restore CS0067

    public void SetSender(ulong netId)
    {
        if (_currentSenderId == netId)
        {
            return;
        }

        SoloLog.Trace($"LoopbackNetService sender: {_currentSenderId} -> {netId}");
        _currentSenderId = netId;
    }

    public void AddPseudoPeer(ulong peerId)
    {
        for (int i = 0; i < _connectedPeers.Count; i++)
        {
            if (_connectedPeers[i].peerId == peerId)
            {
                return;
            }
        }

        _connectedPeers.Add(new NetClientData
        {
            peerId = peerId,
            readyForBroadcasting = false,
            versionInfo = LocalVersion,
        });

        ClientConnected?.Invoke(peerId);
    }

    public void RemovePseudoPeer(ulong peerId)
    {
        for (int i = _connectedPeers.Count - 1; i >= 0; i--)
        {
            if (_connectedPeers[i].peerId == peerId)
            {
                _connectedPeers.RemoveAt(i);
                ClientDisconnected?.Invoke(peerId, new NetErrorInfo(NetError.Quit, selfInitiated: true));
                return;
            }
        }
    }

    public void DispatchAs<T>(T message, ulong senderId) where T : INetMessage
    {
        if (message is PeerInputMessage)
        {
            return;
        }

        _dispatcher.Dispatch(
            message,
            senderId,
            message.ShouldBuffer,
            static (del, msg, sender) => ((MessageHandlerDelegate<T>)del)(msg, sender));
    }

    public void SendMessage<T>(T message, ulong playerId) where T : INetMessage
    {
        AlignSenderWithLocalContext();
        if (message is PeerInputMessage)
        {
            return;
        }

        SoloLog.Trace($"Loopback directed {typeof(T).Name} sender={_currentSenderId} target={playerId}");
    }

    public void SendMessage<T>(T message) where T : INetMessage
    {
        AlignSenderWithLocalContext();
        if (message is PeerInputMessage)
        {
            return;
        }

        SoloLog.Trace($"Loopback broadcast {typeof(T).Name} sender={_currentSenderId}");
        TryDispatchSyntheticPeerSync(message);
    }

    public void RegisterMessageHandler<T>(MessageHandlerDelegate<T> messageHandlerDelegate) where T : INetMessage
    {
        _dispatcher.Register(typeof(T), messageHandlerDelegate);
    }

    public void UnregisterMessageHandler<T>(MessageHandlerDelegate<T> messageHandlerDelegate) where T : INetMessage
    {
        _dispatcher.Unregister(typeof(T), messageHandlerDelegate);
    }

    public void Update()
    {
        // All loopback messages dispatch synchronously via FIFO queue; nothing to poll.
    }

    public void Shutdown() => Disconnect(NetError.Quit, now: true);

    public void Disconnect(NetError reason, bool now = false)
    {
        if (!IsConnected)
        {
            return;
        }

        IsConnected = false;
        _connectedPeers.Clear();
        _dispatcher.Clear();
        Disconnected?.Invoke(new NetErrorInfo(reason, selfInitiated: true));
    }

    public void DisconnectClient(ulong peerId, NetError reason, bool now = false, string? debugReason = null)
    {
        RemovePseudoPeer(peerId);
    }

    public void SetPeerReadyForBroadcasting(ulong peerId)
    {
        for (int i = 0; i < _connectedPeers.Count; i++)
        {
            if (_connectedPeers[i].peerId == peerId)
            {
                NetClientData updated = _connectedPeers[i];
                updated.readyForBroadcasting = true;
                _connectedPeers[i] = updated;
                return;
            }
        }
    }

    public PeerVersionInfo? GetVersionInfoForPeer(ulong peerId)
    {
        if (peerId == HostNetId)
        {
            return LocalVersion;
        }

        for (int i = 0; i < _connectedPeers.Count; i++)
        {
            if (_connectedPeers[i].peerId == peerId)
            {
                return _connectedPeers[i].versionInfo;
            }
        }

        return null;
    }

    public ConnectionStats? GetStatsForPeer(ulong peerId) => null;

    public void SetGameLoading(bool isLoading)
    {
        IsGameLoading = isLoading;
    }

    public void SetBufferMessages(bool bufferMessages)
    {
        _dispatcher.SetBuffering(bufferMessages);
    }

    public string? GetRawLobbyIdentifier() => IsConnected ? $"solocoop:{HostNetId}" : null;

    private void TryDispatchSyntheticPeerSync<T>(T message) where T : INetMessage
    {
        if (message is not SyncPlayerDataMessage)
        {
            return;
        }

        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null)
        {
            return;
        }

        foreach (Player player in runState.Players)
        {
            if (player.NetId == _currentSenderId)
            {
                continue;
            }

            SyncPlayerDataMessage peerSync = new()
            {
                player = player.ToSerializable(),
            };
            DispatchAs(peerSync, player.NetId);
        }
    }

    private void AlignSenderWithLocalContext()
    {
        if (LocalContext.NetId is ulong localId && localId != _currentSenderId)
        {
            SoloLog.Event("consistency-fix", $"source=LoopbackNetService.SendMessage netId={_currentSenderId}->{localId}");
            _currentSenderId = localId;
        }
    }
}
