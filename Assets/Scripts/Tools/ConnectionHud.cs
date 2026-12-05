// Pong — the given HUD (Tools/). Put it on an empty "Hud" object.
// Week 5 Step 2: added Start Host / Stop Host (one process = server + client).
// Homework 3 Step 6: Host via Relay / Join via Relay and the JOIN CODE label.
// Homework 5 Step 4: Host P2P / Join P2P through FishyEOS, MY ID label and a Copy button.
// Homework 5 Step 6: [P2P] line (direct or relayed) and a Force relay toggle.
// Start Server / Start Client buttons, the address field, RTT, tick, client count and bytes per second.
// Your scripts draw through it:
//   ConnectionHud.Panels.Add(() => "text");   a panel that is redrawn every frame (score, feed, ...)
//   ConnectionHud.Flash("LEFT scored!");       a big message for two seconds
using System;
using System.Collections.Generic;
using System.Reflection;
using FishNet;
using FishNet.Managing;
using FishNet.Managing.Statistic;
using FishNet.Transporting;
using FishNet.Transporting.FishyEOSPlugin;
using FishNet.Plugins.FishyEOS.Util;
using Epic.OnlineServices.P2P;
using FishNet.Transporting.Tugboat;
using UnityEngine;

public class ConnectionHud : MonoBehaviour
{
    /// Text panels your scripts add. Each one is called every frame and drawn under the connection box.
    public static readonly List<Func<string>> Panels = new List<Func<string>>();

    private static string _flash;
    private static float _flashUntil;

    /// Shows a big message in the middle of the screen for two seconds, on THIS machine.
    public static void Flash(string message)
    {
        _flash = message;
        _flashUntil = Time.time + 2f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()             // works with "Enter Play Mode Options" too
    {
        Panels.Clear();
        _flash = null;
        _flashUntil = 0f;
    }

    private string _address = "localhost";
    private ushort _port = 7770;

    // Homework 3 Step 6: Relay
    private string _joinCode = "";      // what the guest types
    private string _relayCode = "";     // what the host shows
    private bool _relayBusy;            // true while a Relay call is running: hides the buttons (no double rooms)

    // Homework 5 Step 4: FishyEOS. The host's address is its Product User ID (32 characters).
    private string _myId = "";          // this PC's id, shown while it hosts
    private string _hostId = "";        // the id the guest pastes

    // Homework 5 Step 6: direct or relayed?
    private ulong _peerNotify;          // EOS notification handle, 0 = not watching
    private bool _forceRelay;           // HUD toggle: on = every connection goes through Epic's relay
    private NetworkManager _nm;

    // bytes per second, measured from the StatisticsManager (Step 10)
    private NetworkTrafficStatistics _stats;
    private ulong _serverIn, _serverOut, _clientIn, _clientOut;
    private ulong _serverInPs, _serverOutPs, _clientInPs, _clientOutPs;
    private float _windowStart;
    private static FieldInfo _inField, _outField, _bytesField;

    private GUIStyle _box, _flashStyle, _codeStyle;

    /// Host P2P: the same Start Host (server + client in one process), the road is FishyEOS.
    private void HostP2P()
    {
        SetRelayControl();
        _nm.ServerManager.StartConnection();
        _nm.ClientManager.StartConnection();
    }

    /// Join P2P: no IP, no join code: the guest tells FishyEOS the host's Product User ID.
    private void JoinP2P()
    {
        FishyEOS eos = _nm.TransportManager.GetTransport<FishyEOS>();
        if (eos == null) { Debug.LogError("[P2P] No FishyEOS on the NetworkManager object."); return; }
        SetRelayControl();
        eos.RemoteProductUserId = _hostId.Trim();
        _nm.ClientManager.StartConnection();
    }

    /// Our id exists only after EOS has logged us in, so it is read when the server is Started.
    private void OnServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState == LocalConnectionState.Stopped) { StopWatching(); return; }
        if (args.ConnectionState != LocalConnectionState.Started) return;
        FishyEOS eos = _nm.TransportManager.GetTransport<FishyEOS>();
        if (eos != null)
        {
            _myId = eos.LocalProductUserId;
            WatchConnections();                 // Step 6: only now is this PC logged in to EOS
        }
    }

    /// Step 6: ask EOS to tell us every time a peer connection is made, and on which road.
    private void WatchConnections()
    {
        P2PInterface p2p = EOS.GetCachedP2PInterface();
        if (p2p == null || _peerNotify != 0) return;
        var options = new AddNotifyPeerConnectionEstablishedOptions
        {
            LocalUserId = EOS.LocalProductUserId,
            SocketId = new SocketId { SocketName = "FishyEOS" }
        };
        _peerNotify = p2p.AddNotifyPeerConnectionEstablished(ref options, null, OnPeer);
    }

    /// NetworkType says DirectConnection (PC to PC) or RelayedConnection (through Epic's relay).
    private void OnPeer(ref OnPeerConnectionEstablishedInfo info)
    {
        Debug.Log($"[P2P] {info.RemoteUserId}: {info.NetworkType}");
    }

    private void StopWatching()
    {
        P2PInterface p2p = EOS.GetCachedP2PInterface();
        if (p2p != null && _peerNotify != 0) p2p.RemoveNotifyPeerConnectionEstablished(_peerNotify);
        _peerNotify = 0;
    }

    /// Step 6: Force relay on = never try a direct line; off = the default (direct if possible, else relay).
    private void SetRelayControl()
    {
        var relay = new SetRelayControlOptions { RelayControl = _forceRelay ? RelayControl.ForceRelays : RelayControl.AllowRelays };
        EOS.GetCachedP2PInterface()?.SetRelayControl(ref relay);
    }

    private async void HostViaRelay()
    {
        _relayBusy = true;
        try { _relayCode = await RelayLink.StartHostAsync(_nm); }
        catch (Exception e) { Debug.LogError($"[Relay] Host failed: {e.Message}"); }
        finally { _relayBusy = false; }
    }

    private async void JoinViaRelay()
    {
        _relayBusy = true;
        try { await RelayLink.StartClientAsync(_nm, _joinCode); }
        catch (Exception e) { Debug.LogError($"[Relay] Join failed: {e.Message}"); }
        finally { _relayBusy = false; }
    }

    private void Start()
    {
        _nm = InstanceFinder.NetworkManager;
        if (_nm == null) { Debug.LogWarning("[Hud] No NetworkManager in the scene."); return; }

        Tugboat tugboat = _nm.TransportManager.GetTransport<Tugboat>();
        if (tugboat != null)
        {
            _address = tugboat.GetClientAddress();
            _port = tugboat.GetPort();
        }

        _nm.ServerManager.OnServerConnectionState += OnServerState;

        StatisticsManager sm = _nm.StatisticsManager;
        if (sm != null && sm.TryGetNetworkTrafficStatistics(out _stats))
            _stats.OnNetworkTraffic += OnTraffic;
        _windowStart = Time.unscaledTime;
    }

    private void OnDestroy()
    {
        if (_stats != null) _stats.OnNetworkTraffic -= OnTraffic;
        if (_nm != null) _nm.ServerManager.OnServerConnectionState -= OnServerState;
    }

    private void OnTraffic(uint tick, object serverTraffic, object clientTraffic)
    {
        _serverIn  += Bytes(serverTraffic, true);
        _serverOut += Bytes(serverTraffic, false);
        _clientIn  += Bytes(clientTraffic, true);
        _clientOut += Bytes(clientTraffic, false);
    }

    // FishNet keeps the byte counters internal; read them once by reflection.
    private static ulong Bytes(object bidirectional, bool inbound)
    {
        if (bidirectional == null) return 0;
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        if (_inField == null)
        {
            Type t = bidirectional.GetType();
            _inField  = t.GetField("InboundTraffic", F);
            _outField = t.GetField("OutboundTraffic", F);
        }
        object traffic = (inbound ? _inField : _outField)?.GetValue(bidirectional);
        if (traffic == null) return 0;
        if (_bytesField == null) _bytesField = traffic.GetType().GetField("Bytes", F);
        return _bytesField != null ? (ulong)_bytesField.GetValue(traffic) : 0;
    }

    private void Update()
    {
        if (Time.unscaledTime - _windowStart < 1f) return;
        _serverInPs = _serverIn; _serverOutPs = _serverOut; _clientInPs = _clientIn; _clientOutPs = _clientOut;
        _serverIn = _serverOut = _clientIn = _clientOut = 0;
        _windowStart = Time.unscaledTime;
    }

    private void OnGUI()
    {
        if (_box == null)
        {
            _box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 12, richText = true, padding = new RectOffset(6, 6, 4, 4) };
            _flashStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 40, fontStyle = FontStyle.Bold };
            _codeStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontSize = 32, fontStyle = FontStyle.Bold };
        }

        GUILayout.BeginArea(new Rect(8, 8, 250, Screen.height - 16));

        if (_nm == null)
        {
            GUILayout.Box("No NetworkManager in the scene.", _box);
            GUILayout.EndArea();
            return;
        }

        bool server = _nm.IsServerStarted;
        bool client = _nm.IsClientStarted;

        // --- buttons ---
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(server ? "Stop Server" : "Start Server", GUILayout.Height(24)))
        {
            if (server) _nm.ServerManager.StopConnection(true);
            else        _nm.ServerManager.StartConnection();
        }
        if (GUILayout.Button(client ? "Stop Client" : "Start Client", GUILayout.Height(24)))
        {
            if (client) _nm.ClientManager.StopConnection();
            else        _nm.ClientManager.StartConnection(_address.Trim());
        }
        GUILayout.EndHorizontal();

        // Week 5 Step 2: the host = Start Server + Start Client on 127.0.0.1, in this one process.
        if (!server && !client)
        {
            if (GUILayout.Button("Start Host", GUILayout.Height(24)))
            {
                _nm.ServerManager.StartConnection();
                _nm.ClientManager.StartConnection("127.0.0.1", _port);
            }
        }
        else if (server && client)
        {
            if (GUILayout.Button("Stop Host", GUILayout.Height(24)))
            {
                _nm.ClientManager.StopConnection();          // the client half first...
                _nm.ServerManager.StopConnection(true);      // ...then the server
                _relayCode = "";
                _myId = "";
            }
        }

        // Homework 5 Step 4: host and join through FishyEOS with the host's id.
        if (!server && !client && !_relayBusy)
        {
            if (GUILayout.Button("Host P2P", GUILayout.Height(24))) HostP2P();
            GUILayout.BeginHorizontal();
            _hostId = GUILayout.TextField(_hostId, 64, GUILayout.Width(170));
            if (GUILayout.Button("Join P2P", GUILayout.Height(22))) JoinP2P();
            GUILayout.EndHorizontal();
            _forceRelay = GUILayout.Toggle(_forceRelay, " Force relay");
        }
        else if (server && !string.IsNullOrEmpty(_myId))
        {
            GUILayout.Box($"<b>MY ID:</b>\n{_myId}", _box);
            if (GUILayout.Button("Copy", GUILayout.Height(22))) GUIUtility.systemCopyBuffer = _myId;
        }

        // Homework 3 Step 6: the same host and client, through Unity Relay, with a join code instead of an IP.
        if (!server && !client && !_relayBusy)
        {
            if (GUILayout.Button("Host via Relay", GUILayout.Height(24))) HostViaRelay();
            GUILayout.BeginHorizontal();
            _joinCode = GUILayout.TextField(_joinCode, 6, GUILayout.Width(80));
            if (GUILayout.Button("Join via Relay", GUILayout.Height(22))) JoinViaRelay();
            GUILayout.EndHorizontal();
        }
        else if (_relayBusy)
            GUILayout.Box("Relay: working...", _box);

        GUILayout.BeginHorizontal();
        GUILayout.Label("Address", GUILayout.Width(55));
        GUI.enabled = !client;
        _address = GUILayout.TextField(_address);
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        // --- connection box ---
        string role = server && client ? "Server + Client" : server ? "Server" : client ? "Client" : "Offline";
        string text = $"<b>{role}</b>";
        if (server) text += $"\nClients: {_nm.ServerManager.Clients.Count}";
        if (client) text += $"\nClientId: {_nm.ClientManager.Connection.ClientId}   RTT: {_nm.TimeManager.RoundTripTime} ms";
        if (server || client) text += $"\nTick: {_nm.TimeManager.Tick}   Tick rate: {_nm.TimeManager.TickRate}";
        if (_stats == null)
            text += "\n<color=#888>bytes/s: StatisticsManager off</color>";
        else
        {
            if (server) text += $"\nServer in/out B/s: {_serverInPs} / {_serverOutPs}";
            if (client) text += $"\nClient in/out B/s: {_clientInPs} / {_clientOutPs}";
        }
        GUILayout.Box(text, _box);
        GUILayout.EndArea();

        // --- your panels, top right ---
        GUILayout.BeginArea(new Rect(Screen.width - 238, 8, 230, Screen.height - 16));
        for (int i = 0; i < Panels.Count; i++)
        {
            string s;
            try { s = Panels[i]?.Invoke(); }
            catch (Exception) { s = null; }      // a panel whose object is gone
            if (!string.IsNullOrEmpty(s)) GUILayout.Box(s, _box);
        }

        GUILayout.EndArea();

        // --- Homework 3: the join code, big, while this process hosts through Relay ---
        if (!string.IsNullOrEmpty(_relayCode) && server)
            GUI.Label(new Rect(0, 12, Screen.width, 50), $"JOIN CODE: {_relayCode}", _codeStyle);

        // --- flash ---
        if (_flash != null && Time.time < _flashUntil)
            GUI.Label(new Rect(0, Screen.height * 0.35f, Screen.width, 80), _flash, _flashStyle);
    }
}
