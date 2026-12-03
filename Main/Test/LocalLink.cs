using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using BepInEx;
using HarmonyLib;
using Steamworks;
using Thronefall.SaveServices;

namespace ThronefallMP.Test;

// Test-only transport: lets two game instances on one PC play together over 127.0.0.1 instead of Steam (one PC is one
// Steam identity, so Steam can't connect two instances to each other). Enabled only when BepInEx\tfmp-test.cfg exists,
// so a normal install never runs any of this. While enabled the game never writes saves (see NoSaves).
//
// Star topology like the real thing: the host listens, clients connect. Peers get fake but valid-looking SteamIDs.
public static class LocalLink
{
    private const ulong IndividualBase = 76561197960265728UL;

    public static bool Enabled { get; private set; }
    public static bool IsHost { get; private set; }
    public static int Port { get; private set; } = 47777;
    public static string Scenario { get; private set; } = "";
    public static CSteamID MyId { get; private set; }
    public static CSteamID HostId => new(IndividualBase + 1001);
    public static string Name { get; private set; } = "tester";

    // Negative control for the test itself: run with a fix switched off and the matching checks must fail.
    public static bool DisableCloseAllFix { get; private set; }

    public struct Message
    {
        public CSteamID Peer;
        public byte Channel;
        public byte[] Data;
    }

    private static readonly ConcurrentQueue<Message>[] Incoming = NewQueues();

    private static ConcurrentQueue<Message>[] NewQueues()
    {
        var queues = new ConcurrentQueue<Message>[256];
        for (var i = 0; i < queues.Length; ++i)
        {
            queues[i] = new ConcurrentQueue<Message>();
        }

        return queues;
    }
    private static readonly ConcurrentQueue<Action> Events = new();
    private static readonly Dictionary<CSteamID, NetworkStream> Streams = new();
    private static readonly object StreamLock = new();
    private static TcpListener _listener;

    public static void Init()
    {
        // Test mode is opt-in per launch: "-tfmp-role host|client" (and optionally -tfmp-port N). A normal launch
        // has neither, so none of this ever runs for a player.
        var args = Environment.GetCommandLineArgs();
        for (var i = 0; i < args.Length - 1; ++i)
        {
            switch (args[i])
            {
                case "-tfmp-role": IsHost = args[i + 1] == "host"; Name = args[i + 1]; Enabled = true; break;
                case "-tfmp-port": Port = int.Parse(args[i + 1]); break;
                case "-tfmp-scenario": Scenario = args[i + 1]; break;
                case "-tfmp-disable": DisableCloseAllFix = args[i + 1] == "closeall"; break;
            }
        }

        if (Enabled)
        {
            MyId = IsHost ? HostId : new CSteamID(IndividualBase + 1002);
        }
    }

    // Host: start accepting clients.
    public static void StartHost()
    {
        _listener?.Stop(); // hosting again (back to the menu and host) must not fail on a port still in use
        _listener = new TcpListener(IPAddress.Loopback, Port);
        _listener.Start();
        new Thread(AcceptLoop) { IsBackground = true }.Start();
    }

    // Client: connect to the host. Returns false if nothing is listening (yet).
    public static bool TryConnect()
    {
        try
        {
            var client = new TcpClient();
            client.NoDelay = true;
            client.Connect(IPAddress.Loopback, Port);
            var stream = client.GetStream();
            lock (StreamLock)
            {
                Streams[HostId] = stream;
            }

            WriteFrame(stream, 255, BitConverter.GetBytes(MyId.m_SteamID));
            new Thread(() => ReadLoop(stream, HostId)) { IsBackground = true }.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static void AcceptLoop()
    {
        while (true)
        {
            try
            {
                var client = _listener.AcceptTcpClient();
                client.NoDelay = true;
                var stream = client.GetStream();
                new Thread(() => HostReadLoop(stream)) { IsBackground = true }.Start();
            }
            catch
            {
                return;
            }
        }
    }

    private static void HostReadLoop(NetworkStream stream)
    {
        // First frame identifies the peer.
        if (!ReadFrame(stream, out var channel, out var hello) || channel != 255)
        {
            return;
        }

        var peer = new CSteamID(BitConverter.ToUInt64(hello, 0));
        lock (StreamLock)
        {
            Streams[peer] = stream;
        }

        Events.Enqueue(() => Plugin.Instance.Network.LocalLinkSessionRequest(peer));
        ReadLoop(stream, peer);
    }

    private static void ReadLoop(NetworkStream stream, CSteamID peer)
    {
        while (ReadFrame(stream, out var channel, out var data))
        {
            Incoming[channel].Enqueue(new Message { Peer = peer, Channel = channel, Data = data });
        }

        lock (StreamLock)
        {
            Streams.Remove(peer);
        }

        Events.Enqueue(() => Plugin.Instance.Network.LocalLinkPeerLeft(peer));
    }

    public static void Send(CSteamID peer, byte[] data, int length, byte channel)
    {
        NetworkStream stream;
        lock (StreamLock)
        {
            if (!Streams.TryGetValue(peer, out stream))
            {
                return;
            }
        }

        var copy = new byte[length];
        Array.Copy(data, copy, length);
        try
        {
            lock (stream)
            {
                WriteFrame(stream, channel, copy);
            }
        }
        catch (IOException)
        {
            // The reader thread notices the broken connection and reports the peer as left.
        }
    }

    public static void Disconnect()
    {
        lock (StreamLock)
        {
            foreach (var stream in Streams.Values)
            {
                try { stream.Close(); } catch { /* already closed */ }
            }

            Streams.Clear();
        }
    }

    // Main thread: queued session/leave events first, then every received message of one channel.
    public static void PumpEvents()
    {
        while (Events.TryDequeue(out var action))
        {
            action();
        }
    }

    public static bool TryTake(byte channel, out Message message)
    {
        return Incoming[channel].TryDequeue(out message);
    }

    internal static void WriteFrame(NetworkStream stream, byte channel, byte[] data)
    {
        var header = new byte[5];
        BitConverter.GetBytes(data.Length).CopyTo(header, 0);
        header[4] = channel;
        stream.Write(header, 0, 5);
        stream.Write(data, 0, data.Length);
    }

    internal static bool ReadFrame(NetworkStream stream, out byte channel, out byte[] data)
    {
        channel = 0;
        data = null;
        try
        {
            var header = new byte[5];
            if (!ReadExactly(stream, header, 5))
            {
                return false;
            }

            var length = BitConverter.ToInt32(header, 0);
            channel = header[4];
            data = new byte[length];
            return ReadExactly(stream, data, length);
        }
        catch (IOException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    private static bool ReadExactly(NetworkStream stream, byte[] buffer, int count)
    {
        var read = 0;
        while (read < count)
        {
            var n = stream.Read(buffer, read, count - read);
            if (n <= 0)
            {
                return false;
            }

            read += n;
        }

        return true;
    }

    // Test sessions can start any level without unlocking it first.
    [HarmonyPatch(typeof(LevelInteractor), "get_CanBePlayed")]
    private static class AnyLevel
    {
        private static void Postfix(ref bool __result)
        {
            if (Enabled)
            {
                __result = true;
            }
        }
    }

    // Test instances must never touch the player's saves: the game's cloud-save push is a no-op while testing.
    [HarmonyPatch]
    private static class NoSaves
    {
        private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            var vfs = AccessTools.TypeByName("Thronefall.SaveServices.VFS");
            var push = vfs != null ? AccessTools.Method(vfs, "Push") : null;
            if (push != null)
            {
                yield return push;
            }
        }

        private static bool Prefix()
        {
            return !Enabled;
        }
    }
}
