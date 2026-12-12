#nullable enable
using Il2CppFishNet;
using Il2CppFishNet.Broadcast;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Managing;
using Il2CppFishNet.Serializing;
using Il2CppFishNet.Transporting;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using System.Reflection;

namespace Drip;

public static class NativeBus
{
    private const int MaximumPacketLength = 65536;
    private static NetworkManager? _manager;
    private static bool _serializersReady;
    private static Il2CppSystem.Action<NetworkConnection, DripClientPacket>? _serverReceiver;
    private static Il2CppSystem.Action<DripHostPacket>? _clientReceiver;
    private static Il2CppSystem.Action<Writer, DripClientPacket>? _clientWriter;
    private static Il2CppSystem.Func<Reader, DripClientPacket>? _clientReader;
    private static Il2CppSystem.Action<Writer, DripHostPacket>? _hostWriter;
    private static Il2CppSystem.Func<Reader, DripHostPacket>? _hostReader;
    private static string? _outgoingClient;
    private static string? _outgoingHost;
    // FishNet reads a broadcast and invokes its handler in one synchronous call (LogicContainer in
    // ServerManager.CreateBroadcastDelegate and ClientManager.CreateBroadcastDelegate). So each payload
    // waits here for exactly that call, and a read whose handler never ran cannot shift later packets.
    private static string? _incomingClient;
    private static string? _incomingHost;
    private static MethodInfo? _sendToConnection;

    public static event Action<int, string>? HostReceived;
    public static event Action<string>? ClientReceived;
    public static bool IsHost => InstanceFinder.NetworkManager != null && InstanceFinder.NetworkManager.IsServer;
    // A client counts once the server has authenticated it. The server handler requires authentication and
    // kicks a sender for an exploit attempt, and ClientManager.Started is already true before that point.
    public static bool IsConnected
    {
        get
        {
            var manager = InstanceFinder.NetworkManager;
            if (manager == null) return false;
            if (manager.IsServer) return true;
            var connection = manager.ClientManager.Connection;
            return manager.IsClient && connection != null && connection.Authenticated;
        }
    }
    public static int LocalPeerId => Player.Local?.Connection?.ClientId ?? -1;
    public static string LocalPlayerId => Player.Local?.PlayerCode ?? "";

    public static string PeerPlayerId(int peerId)
    {
        var players = Player.PlayerList;
        for (int i = 0; players != null && i < players.Count; i++)
        {
            var player = players[i];
            if (player != null && player.Connection != null && player.Connection.ClientId == peerId)
                return player.PlayerCode ?? "";
        }
        return "";
    }

    public static bool Start()
    {
        var manager = InstanceFinder.NetworkManager;
        if (manager == null) return false;
        if (_manager != null && _manager.Pointer == manager.Pointer) return true;
        Stop();
        ConfigureSerializers();
        _serverReceiver ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<NetworkConnection, DripClientPacket>>(
            new Action<NetworkConnection, DripClientPacket>(ReceiveClient));
        _clientReceiver ??= DelegateSupport.ConvertDelegate<Il2CppSystem.Action<DripHostPacket>>(
            new Action<DripHostPacket>(ReceiveHost));
        manager.ServerManager.RegisterBroadcast<DripClientPacket>(_serverReceiver, requireAuthentication: true);
        try { manager.ClientManager.RegisterBroadcast<DripHostPacket>(_clientReceiver); }
        catch
        {
            manager.ServerManager.UnregisterBroadcast<DripClientPacket>(_serverReceiver);
            throw;
        }
        _manager = manager;
        MelonLogger.Msg("[Drip/Net] authenticated broadcast handlers registered.");
        return true;
    }

    public static void Stop()
    {
        if (_manager == null) return;
        var manager = _manager;
        _manager = null;
        try { manager.ServerManager.UnregisterBroadcast<DripClientPacket>(_serverReceiver); }
        catch (Exception e) { MelonLogger.Warning("[Drip/Net] server unregister failed: " + e); }
        try { manager.ClientManager.UnregisterBroadcast<DripHostPacket>(_clientReceiver); }
        catch (Exception e) { MelonLogger.Warning("[Drip/Net] client unregister failed: " + e); }
        _incomingClient = null; _incomingHost = null;
        _outgoingClient = null; _outgoingHost = null;
    }

    public static void SendToHost(string packet)
    {
        CheckPacket(packet);
        if (!Start() || !IsConnected) throw new InvalidOperationException("Drip host transport is not connected.");
        if (IsHost) { DispatchHost(LocalPeerId, packet); return; }
        if (_outgoingClient != null) throw new InvalidOperationException("Overlapping Drip client serialization.");
        _outgoingClient = packet;
        try { _manager!.ClientManager.Broadcast(new DripClientPacket(), Channel.Reliable); }
        finally { _outgoingClient = null; }
    }

    public static void SendToPeer(int peerId, string packet)
    {
        CheckPacket(packet);
        if (!Start() || !IsHost) throw new InvalidOperationException("Only the Drip host can send peer state.");
        if (peerId == LocalPeerId) { DispatchClient(packet); return; }
        if (!_manager!.ServerManager.Clients.TryGetValue(peerId, out NetworkConnection connection) || connection == null || !connection.Authenticated)
            throw new InvalidOperationException("Drip peer is absent or unauthenticated: " + peerId);
        if (_outgoingHost != null) throw new InvalidOperationException("Overlapping Drip host serialization.");
        _outgoingHost = packet;
        try
        {
            _sendToConnection ??= _manager.ServerManager.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public).Single(method =>
            {
                var parameters = method.GetParameters();
                return method.Name == "Broadcast" && method.IsGenericMethodDefinition && method.GetGenericArguments().Length == 1 &&
                    parameters.Length == 4 && parameters[0].ParameterType == typeof(NetworkConnection) &&
                    parameters[1].ParameterType.IsGenericParameter && parameters[2].ParameterType == typeof(bool) && parameters[3].ParameterType == typeof(Channel);
            });
            _sendToConnection.MakeGenericMethod(typeof(DripHostPacket)).Invoke(_manager.ServerManager,
                new object[] { connection, new DripHostPacket(), true, Channel.Reliable });
        }
        finally { _outgoingHost = null; }
    }

    private static void ConfigureSerializers()
    {
        if (_serializersReady) return;
        _clientWriter = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Writer, DripClientPacket>>(
            new Action<Writer, DripClientPacket>((writer, _) => writer.WriteString(TakeOutgoing(ref _outgoingClient))));
        _clientReader = DelegateSupport.ConvertDelegate<Il2CppSystem.Func<Reader, DripClientPacket>>(
            new Func<Reader, DripClientPacket>(reader => { _incomingClient = null; _incomingClient = ReadPacket(reader); return new DripClientPacket(); }));
        _hostWriter = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Writer, DripHostPacket>>(
            new Action<Writer, DripHostPacket>((writer, _) => writer.WriteString(TakeOutgoing(ref _outgoingHost))));
        _hostReader = DelegateSupport.ConvertDelegate<Il2CppSystem.Func<Reader, DripHostPacket>>(
            new Func<Reader, DripHostPacket>(reader => { _incomingHost = null; _incomingHost = ReadPacket(reader); return new DripHostPacket(); }));
        GenericWriter<DripClientPacket>.Write = _clientWriter;
        GenericReader<DripClientPacket>.Read = _clientReader;
        GenericWriter<DripHostPacket>.Write = _hostWriter;
        GenericReader<DripHostPacket>.Read = _hostReader;
        _serializersReady = true;
    }

    private static string TakeOutgoing(ref string? slot)
    {
        string packet = slot ?? throw new InvalidOperationException("Drip serialization has no prepared packet.");
        slot = null;
        return packet;
    }
    private static string ReadPacket(Reader reader) { string packet = reader.ReadString(); CheckPacket(packet); return packet; }
    private static void CheckPacket(string packet)
    {
        if (packet == null || packet.Length == 0 || packet.Length > MaximumPacketLength)
            throw new ArgumentException("Invalid Drip packet length.");
    }
    private static void ReceiveClient(NetworkConnection connection, DripClientPacket _)
    {
        string? packet = _incomingClient;
        _incomingClient = null;
        if (packet == null) { MelonLogger.Error("[Drip/Net] client packet has no managed payload."); return; }
        if (!IsHost) { MelonLogger.Warning("[Drip/Net] rejected client packet: this machine is not the host."); return; }
        if (connection == null || !connection.Authenticated)
        { MelonLogger.Warning("[Drip/Net] rejected unauthenticated client packet."); return; }
        DispatchHost(connection.ClientId, packet);
    }
    private static void ReceiveHost(DripHostPacket _)
    {
        string? packet = _incomingHost;
        _incomingHost = null;
        if (packet == null) { MelonLogger.Error("[Drip/Net] host packet has no managed payload."); return; }
        DispatchClient(packet);
    }
    private static void DispatchHost(int peerId, string packet)
    {
        foreach (Action<int, string> handler in HostReceived?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { handler(peerId, packet); }
            catch (Exception e) { MelonLogger.Error("[Drip/Net] host handler failed: " + e); }
    }
    private static void DispatchClient(string packet)
    {
        foreach (Action<string> handler in ClientReceived?.GetInvocationList() ?? Array.Empty<Delegate>())
            try { handler(packet); }
            catch (Exception e) { MelonLogger.Error("[Drip/Net] client handler failed: " + e); }
    }
}

[RegisterTypeInIl2Cpp]
[Il2CppImplements(typeof(IBroadcast))]
public sealed class DripClientPacket : Il2CppSystem.Object
{
    public DripClientPacket(IntPtr pointer) : base(pointer) { }
    public DripClientPacket() : base(ClassInjector.DerivedConstructorPointer<DripClientPacket>()) => ClassInjector.DerivedConstructorBody(this);
}

[RegisterTypeInIl2Cpp]
[Il2CppImplements(typeof(IBroadcast))]
public sealed class DripHostPacket : Il2CppSystem.Object
{
    public DripHostPacket(IntPtr pointer) : base(pointer) { }
    public DripHostPacket() : base(ClassInjector.DerivedConstructorPointer<DripHostPacket>()) => ClassInjector.DerivedConstructorBody(this);
}
