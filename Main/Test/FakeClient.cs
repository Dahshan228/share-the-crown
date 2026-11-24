using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Steamworks;
using ThronefallMP.Components;
using ThronefallMP.Network;
using ThronefallMP.Network.Packets;
using ThronefallMP.Network.Packets.Administration;
using ThronefallMP.Network.Packets.Game;
using ThronefallMP.Network.Packets.Sync;

namespace ThronefallMP.Test;

// A scripted second player living inside the host's own process. It speaks the real wire protocol over the test link,
// completes the real approval handshake, answers pings and weapon requests like a client would, and records what the
// host sends it. Lets a single game instance check the host's side of a two-player session.
public class FakeClient
{
    public readonly CSteamID Id = new(76561197960265728UL + 1002);
    public ushort PlayerId;
    public bool GotPeerList;
    public int Victories;
    public int Resigns;
    public int Disconnects;
    public int BadHpPackets;
    public SyncLevelDataPacket LastLevelSync;
    public HostProgressPacket LastProgress;
    public readonly List<HostMatchSavePacket> MatchSaves = new();
    public int UnlockPackets;
    public readonly List<SyncLevelDataPacket> LevelSyncs = new();

    private readonly ConcurrentQueue<(byte channel, byte[] data)> _frames = new();
    private NetworkStream _stream;

    public bool Connect()
    {
        try
        {
            var client = new TcpClient { NoDelay = true };
            client.Connect(IPAddress.Loopback, LocalLink.Port);
            _stream = client.GetStream();
            LocalLink.WriteFrame(_stream, 255, System.BitConverter.GetBytes(Id.m_SteamID));
            new Thread(ReadLoop) { IsBackground = true }.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    public void Close()
    {
        try { _stream?.Close(); } catch { /* already closed */ }
    }

    private void ReadLoop()
    {
        while (LocalLink.ReadFrame(_stream, out var channel, out var data))
        {
            _frames.Enqueue((channel, data));
        }
    }

    public void Send(BasePacket packet)
    {
        var buffer = new Buffer();
        buffer.Write(packet.TypeID);
        packet.Send(buffer);
        var data = new byte[buffer.WriteHead];
        System.Array.Copy(buffer.Data, data, data.Length);
        lock (_stream)
        {
            LocalLink.WriteFrame(_stream, (byte)packet.Channel, data);
        }
    }

    // Main thread: decode everything received so far and react like a client would.
    public void Pump()
    {
        while (_frames.TryDequeue(out var frame))
        {
            var buffer = new Buffer(frame.data.Length);
            System.Array.Copy(frame.data, buffer.Data, frame.data.Length);
            Decode(buffer);
        }
    }

    private void Decode(Buffer buffer)
    {
        var packet = Plugin.Instance.Network.CreatePacket(buffer.ReadPacketId());
        if (packet == null)
        {
            return;
        }

        packet.Receive(buffer);
        if (packet is CombinedPacket combined)
        {
            foreach (var inner in combined.Packets)
            {
                React(inner);
            }

            return;
        }

        React(packet);
    }

    private void React(BasePacket packet)
    {
        switch (packet)
        {
            case SyncPingPacket ping:
                Send(SyncPongPacket.FromPing(ping));
                break;
            case WeaponRequestPacket:
                Send(new WeaponResponsePacket { Weapon = Equipment.LightSpear });
                break;
            case PeerListPacket peers:
                GotPeerList = true;
                foreach (var player in peers.Players)
                {
                    if (player.SteamId == Id)
                    {
                        PlayerId = player.Id;
                    }
                }

                break;
            case SyncLevelDataPacket level:
                LastLevelSync = level;
                LevelSyncs.Add(level);
                break;
            case HostProgressPacket progress:
                LastProgress = progress;
                break;
            case HostMatchSavePacket save:
                MatchSaves.Add(save);
                break;
            case HostUnlocksPacket:
                UnlockPackets++;
                break;
            case VictoryPacket:
                Victories++;
                break;
            case ResignPacket:
                Resigns++;
                break;
            case DisconnectPacket:
                Disconnects++;
                break;
            case SyncHpPacket hp:
                // The host must never tell a player their own pawn is destroyed or dead at level start.
                if (hp.Target.Type == IdentifierType.Player && (hp.Hp <= -1000000f || hp.KnockedOut))
                {
                    BadHpPackets++;
                }

                break;
        }
    }
}
