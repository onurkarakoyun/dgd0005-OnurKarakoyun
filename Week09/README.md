# Week 9 — Your star, on Epic's road

Onur Karakoyun · DGD0005 Multiplayer Programming · Homework 5

My Pong is a star: one host in the middle, the guests around it. The star stays; only the road between the PCs changes — from Tugboat (IP) and Unity Relay (join code) to **FishyEOS** (Epic Online Services). The guest types the host's Product User ID: no IP, no join code.

All work is on the branch `p2p`. The EOS keys live in `Assets/StreamingAssets/EOS/`, which is in `.gitignore` — never on GitHub.

---

## Step 1 — A product at Epic

- `.gitignore`: `Assets/StreamingAssets/EOS/` (and `Assets/StreamingAssets/EOS.meta`), committed before any key existed.
- Epic Developer Portal: product **Pong-OnurKarakoyun**, one client policy of type **Peer2Peer**, one client using that policy.

## Step 2 — Two packages, five keys

- Packages: **EOS Plugin for Unity** (`com.playeveryware.eos` 6.3.1, from `eos_plugin_for_unity_upm`) and **FishyEOS** (`com.etdofresh.fishyeos`).
- EOS Plugin ▸ EOS Configuration: the five values from the portal, Product Version `1.0`, saved. They live only in `Assets/StreamingAssets/EOS/` — `git status` lists no file there.
- No EOSManager object in the scene; FishyEOS makes its own.
- Problem: FishyEOS 0.0.6 did not compile with EOS Plugin 6.3.1 — `'LoginCredentialType' does not contain a definition for 'Password'` (that login type was removed from the newer EOS SDK). Fix: the package is embedded in `Packages/com.etdofresh.fishyeos/` and that one `case` line in `Util/Coroutines/AuthDataLogin.cs` is removed. We never use it: FishyEOS logs in with **DeviceCode**.

## Step 3 — Change the road

NetworkManager object: **FishyEOS** added (Socket Name `FishyEOS`, Auto Authenticate on); TransportManager ▸ Transport = FishyEOS. Tugboat and UnityTransport stay on the object, unused. Paddle, ball and score scripts untouched.

Tested: Play → old **Start Host** → about one second later:

```
[ServerPeer] Authenticated with EOS Connect. 0002…6522
[ServerPeer] Started listening for incoming connections.
[Server] server Started
[Host] This process is the server AND a client. RTT is 0 ms.
[Server] Spawned paddle #3 for client 32767: LEFT
```

(FishyEOS gives the host's own client the id 32767.)

1. **Which scripts did you change in this step?** None — only components on the NetworkManager object changed (FishyEOS added, the TransportManager pointed at it); the game code never sees the road.
2. **Start Host is slower now. What happens in those seconds?** The EOS SDK starts, logs this PC in to Epic (EOS Connect with a device id, created the first time) to get its Product User ID, and binds a P2P listener on the socket `FishyEOS` — only then is the server Started.

## Step 4 — Two buttons and an id

`ConnectionHud`: fields `_myId` and `_hostId`; `HostP2P()` (server + client in this process, through FishyEOS) and `JoinP2P()` (sets FishyEOS `RemoteProductUserId = _hostId`, then starts the client). `OnServerState` listens to `ServerManager.OnServerConnectionState` and, when the state is **Started**, fills `_myId` from FishyEOS `LocalProductUserId` — before that EOS has not logged in yet and there is no id. When nothing runs: **Host P2P**, a text field for the host's id, **Join P2P**. While the server is Started: `MY ID: …` and **Copy** (`GUIUtility.systemCopyBuffer = _myId;`). Stop Host clears `_myId`.

Tested: Host P2P → the HUD shows a 32-character id (`00022bcb…6522`); Copy put exactly the same 32 characters on the clipboard (pasted into a text file: identical).

## Step 5 — A second PC joins

I did this with **my own laptop** as the second PC, on a different internet connection than my desktop. The laptop cloned this repo (branch `p2p`); the folder `Assets/StreamingAssets/EOS/` was copied to it privately (never GitHub, never a group chat), so both PCs use the same keys.

Desktop: **Host P2P**, Copy → id `00022bcba2614c069a82d69e1b236522`. Laptop: pasted the id → **Join P2P**. We played to 3 points, then I clicked **Stop Host** in the middle of a rally.

| What I do | Host PC (desktop) | Second PC (laptop) |
|---|---|---|
| Host P2P, laptop joins | LEFT paddle, `Clients: 2`; HUD RTT 33 ms (one tick — nothing goes over a network) | RIGHT paddle, `ClientId: 1`, **RTT 133 ms** |
| Play | one ball, one score: **LEFT 3 : 2** | the same ball, the same score and feed |
| Stop Host | back to the buttons (`Offline`) | the game ended at once: paddles, ball and score gone, `Offline`, Console `[Client] client Stopped` |

Host window and laptop window, in one game:

![Host window (desktop)](step5-host-window.png)

![Guest window (laptop)](step5-guest-window.png)

After Stop Host, on the laptop:

![Guest after Stop Host](step5-guest-after-stop.png)

1. **What did the guest type instead of an IP?** The host's EOS **Product User ID** — 32 characters, copied from the host's HUD and pasted into the guest's text field.
2. **The host stopped and the guest's game ended. Star or mesh?** A **star**: the guest was connected only to the host, which is the server in the middle, so when the host left the guest had nobody left to talk to; in a mesh the other players would still be connected to each other.
3. **A third player joins as a spectator. How many connections?** The star has **2** (each guest ↔ host); a mesh of 3 players would have **3** (every pair: 3·2/2), and it grows as n(n−1)/2 instead of n−1.

## Step 6 — Direct or relayed?

`ConnectionHud`: `WatchConnections()` adds an EOS `AddNotifyPeerConnectionEstablished` on the socket `FishyEOS`; it is called in `OnServerState` when the server is Started (where `_myId` is filled). `OnPeer` logs `[P2P] <remote id>: <NetworkType>`. A HUD toggle **Force relay**: `SetRelayControl()` runs at the start of `HostP2P` and `JoinP2P` and sets `RelayControl.ForceRelays` (toggle on) or `RelayControl.AllowRelays` (toggle off).

Desktop = host on home Wi-Fi, laptop = guest on a different internet connection.

| Setting | Host Console says | Guest RTT |
|---|---|---|
| AllowRelays (default) | `[P2P] 0002…eff8: DirectConnection` | 133 ms |
| ForceRelays (toggle on, both PCs) | `[P2P] 0002…eff8: RelayedConnection` | 147 ms |

1. **Which road was faster, and why?** The direct line (133 ms vs 147 ms): the packets go straight from PC to PC, while through the relay every packet makes a detour via Epic's relay server.
2. **With a direct line your partner learns one thing about you that a relay hides. What?** My public **IP address** (and with it roughly where I am and which internet provider I use); through the relay the guest only sees Epic's server.
3. **Your game is for strangers. Which setting?** **ForceRelays** — a few milliseconds slower, but no stranger ever gets my players' IP addresses.

---

AI help: Claude (an AI assistant) wrote most of this homework with me: the Host P2P / Join P2P / MY ID / Copy code, `WatchConnections` / `OnPeer` / Force relay, the one-line FishyEOS fix and most of this README; I created the Epic product, typed the five keys myself (never shown to the AI), and ran every test on my two PCs.

Final check: `git status` lists no file under `Assets/StreamingAssets/EOS/` — the keys are only on my PCs.

