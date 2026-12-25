using System;
using System.Net;
using System.Net.Sockets;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Network;
using SwarmQueenMultiplayer.Sync;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SwarmQueenMultiplayer
{
    internal sealed class MultiplayerRuntime : MonoBehaviour
    {
        private bool _debugAutoStart;
        private bool _destroying;
        private bool _returning;
        private bool _levelLoaded;
        private float _loadDeadline;
        private int? _previousLevel;

        internal ConnectionPeer Peer { get; private set; }
        internal string LastError { get; private set; }
        internal EntityRegistry Registry { get; private set; }
        internal ProductionCoordinator Production { get; private set; }
        internal RemoteEntityFactory RemoteFactory { get; private set; }
        internal SceneCoordinator Scene { get; private set; }
        internal CombatSync Combat { get; private set; }
        internal TimeControlCoordinator TimeControl { get; private set; }
        internal SkillCoordinator Skills { get; private set; }

        private void Awake()
        {
            Registry = new EntityRegistry();
            Production = new ProductionCoordinator(this);
            RemoteFactory = new RemoteEntityFactory(this);
            Scene = new SceneCoordinator(this);
            Combat = new CombatSync(this);
            TimeControl = new TimeControlCoordinator(this);
            Skills = new SkillCoordinator(this);
            MainThreadDispatcher.Error += OnDispatcherError;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Update()
        {
            MainThreadDispatcher.Drain();
            if (!SessionContext.IsMultiplayer || _returning)
            {
                return;
            }
            if (SessionContext.Phase == MatchPhase.Loading && !_debugAutoStart && Time.unscaledTime >= _loadDeadline)
            {
                LastError = "战场加载超时，请重新建立对战。";
                ReturnOffline();
                return;
            }
            try
            {
                Peer?.Tick();
                if (_returning || !SessionContext.IsMatchActive)
                {
                    return;
                }
                Registry.Update();
                Scene.WatchLevel();
                Scene.Tick();
                RemoteFactory.Tick();
                Production.Tick();
                Combat.Tick();
                TimeControl.Tick();
            }
            catch (Exception exception)
            {
                LastError = exception.Message;
                MultiplayerPlugin.Log.LogError(exception);
            }
        }

        internal bool StartHost(int port, bool debugAutoStart = true)
        {
            if (port < 1 || port > 65535)
            {
                LastError = "端口范围为 1 至 65535。";
                return false;
            }
            if (SessionContext.IsMultiplayer)
            {
                return false;
            }
            ResetSessionState();
            _debugAutoStart = debugAutoStart;
            SessionContext.BeginHost();
            if (_debugAutoStart)
            {
                SessionContext.BeginMatch(NewMatchId(), 24);
            }
            SetRunInBackground(true);
            try
            {
                Peer = new ConnectionPeer(true, PluginInfo.Version);
                AttachPeer(Peer);
                Peer.StartHost(port);
                LastError = null;
                MultiplayerPlugin.Log.LogInfo($"Host listening on UDP {port}; phase={SessionContext.Phase}; match={SessionContext.MatchId}.");
                return true;
            }
            catch (Exception exception)
            {
                LastError = exception is SocketException socket && socket.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? "端口已被占用，请更换端口。" : exception.Message;
                FinishOffline();
                return false;
            }
        }

        internal bool StartClient(string address, int port, bool debugAutoStart = true)
        {
            if (!IPAddress.TryParse(address, out var ipAddress) || ipAddress.AddressFamily != AddressFamily.InterNetwork || port < 1 || port > 65535)
            {
                LastError = "请输入有效 IPv4 地址和端口。";
                return false;
            }
            if (SessionContext.IsMultiplayer)
            {
                return false;
            }
            ResetSessionState();
            _debugAutoStart = debugAutoStart;
            SessionContext.BeginClient();
            SetRunInBackground(true);
            try
            {
                Peer = new ConnectionPeer(false, PluginInfo.Version);
                AttachPeer(Peer);
                Peer.StartClient(ipAddress, port);
                LastError = null;
                MultiplayerPlugin.Log.LogInfo($"Client connecting to {address}:{port}; phase={SessionContext.Phase}.");
                return true;
            }
            catch (Exception exception)
            {
                LastError = exception is SocketException socket && socket.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? "端口已被占用，请更换端口。" : exception.Message;
                FinishOffline();
                return false;
            }
        }

        internal bool StartMultiplayerMatch()
        {
            if (!SessionContext.IsAuthority || SessionContext.Phase != MatchPhase.Lobby || Peer == null || !Peer.IsConnected)
            {
                LastError = "Start requires a connected client in the lobby.";
                return false;
            }
            _debugAutoStart = false;
            ResetSessionState();
            SessionContext.BeginMatch(NewMatchId(), 24);
            SendMatchStart();
            LoadMultiplayerScene();
            return true;
        }

        internal void MarkLocalSceneReady()
        {
            if (!SessionContext.IsMatchActive || Peer == null || !Peer.IsConnected || SessionContext.LocalSceneReady)
            {
                return;
            }
            SessionContext.SetLocalSceneReady(true);
            Peer.SendReliable(PacketType.SceneReady, writer => writer.Write(true));
        }

        internal void BroadcastSpawn(int entityId)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive || Peer == null || !Peer.IsConnected)
            {
                return;
            }
            var data = Registry.CreateSpawnData(entityId);
            if (data != null)
            {
                Peer.SendReliable(PacketType.SpawnEntity, data.Write);
            }
        }

        internal void StopSession()
        {
            ReturnOffline();
        }

        internal void ReturnOffline()
        {
            if (!SessionContext.IsMultiplayer || (_returning && !_destroying))
            {
                return;
            }
            _returning = true;
            ClosePeer();
            if (!_destroying && SessionContext.IsMatchActive &&
                (SceneManager.GetActiveScene().name != "Map" || !_debugAutoStart))
            {
                // Keep the save patches active through the old scene's unload callbacks.
                TimeControl.Reset();
                SceneManager.LoadScene("Map");
                return;
            }
            FinishOffline();
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            if (!SessionContext.IsMatchActive || mode != LoadSceneMode.Single)
            {
                return;
            }
            if (scene.name == "Level")
            {
                _levelLoaded = true;
            }
            else if (scene.name == "Map" && (_returning || _levelLoaded))
            {
                FinishOffline();
            }
        }

        private void FinishOffline()
        {
            ClosePeer();
            ResetSessionState();
            MainThreadDispatcher.Clear();
            if (_previousLevel.HasValue)
            {
                Global.level = _previousLevel.Value;
                _previousLevel = null;
            }
            SessionContext.ReturnToOffline();
            _returning = false;
            _levelLoaded = false;
            SetRunInBackground(UnitControl.globalSetting != null && UnitControl.RunInBackground);
            MultiplayerPlugin.Log.LogInfo("Returned to offline mode; session state cleared.");
        }

        private static void SetRunInBackground(bool value)
        {
            try
            {
                var setter = typeof(Application).GetMethod("set_runInBackground", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (setter == null)
                {
                    MultiplayerPlugin.Log?.LogWarning("Application.set_runInBackground is missing from this build.");
                    return;
                }
                setter.Invoke(null, new object[] { value });
            }
            catch (Exception exception)
            {
                MultiplayerPlugin.Log?.LogWarning("Could not change Application.runInBackground: " + exception.Message);
            }
        }

        private void AttachPeer(ConnectionPeer peer)
        {
            peer.Connected += OnConnected;
            peer.Disconnected += OnDisconnected;
            peer.MessageReceived += OnMessage;
        }

        private void OnConnected(int playerId)
        {
            SessionContext.SetConnected();
            MultiplayerPlugin.Log.LogInfo($"Handshake complete. Local player {SessionContext.LocalPlayerId}, remote player {SessionContext.RemotePlayerId}.");
            if (SessionContext.IsAuthority && _debugAutoStart && SessionContext.IsMatchActive)
            {
                SendMatchStart();
            }
        }

        private void SendMatchStart()
        {
            Peer.SendReliable(PacketType.MatchStart, writer => writer.Write(SessionContext.MapId));
            MultiplayerPlugin.Log.LogInfo($"MatchStart sent: match={SessionContext.MatchId}, map={SessionContext.MapId}, debug={_debugAutoStart}.");
        }

        private void LoadMultiplayerScene()
        {
            if (!SessionContext.IsMatchActive)
            {
                return;
            }
            _loadDeadline = Time.unscaledTime + 60f;
            _previousLevel = Global.level;
            Global.level = SessionContext.MapId;
            var transition = SceneTransitionManager.Instance;
            if (transition != null)
            {
                transition.ExitSceneAndLoad("Level");
                if (transition.isTransitioning)
                {
                    return;
                }
            }
            UnityEngine.SceneManagement.SceneManager.LoadScene("Level");
        }

        private void OnDisconnected(string reason)
        {
            LastError = reason;
            SessionContext.MarkDisconnected();
            MultiplayerPlugin.Log.LogWarning($"Peer disconnected: {reason}");
            ReturnOffline();
        }

        private void OnMessage(PacketEnvelope packet)
        {
            if (packet.Type == PacketType.MatchStart)
            {
                HandleMatchStart(packet);
                return;
            }
            if (packet.MatchId == 0 || packet.MatchId != SessionContext.MatchId || !SessionContext.IsMatchActive)
            {
                MultiplayerPlugin.Log?.LogWarning($"Dropped packet {packet.Type} for match={packet.MatchId}; current={SessionContext.MatchId}.");
                return;
            }
            switch (packet.Type)
            {
                case PacketType.SceneReady:
                    using (var reader = packet.CreateReader())
                    {
                        var ready = reader.ReadBoolean();
                        PacketReader.RequireEnd(reader);
                        SessionContext.SetRemoteSceneReady(ready);
                    }
                    break;
                case PacketType.RequestSpawn:
                    Production.HandleSpawnRequest(packet);
                    break;
                case PacketType.SpawnRejected:
                    Production.HandleSpawnRejected(packet);
                    break;
                case PacketType.ProductionAccepted:
                    Production.HandleAccepted(packet);
                    break;
                case PacketType.ProductionProgress:
                    Production.HandleProgress(packet);
                    break;
                case PacketType.SpawnEntity:
                    using (var reader = packet.CreateReader())
                    {
                        var data = SpawnEntityData.Read(reader);
                        PacketReader.RequireEnd(reader);
                        Production.HandleEntitySpawned(data);
                        RemoteFactory.HandleSpawn(data);
                    }
                    break;
                case PacketType.EconomyState:
                    Production.ApplyEconomyState(packet);
                    break;
                case PacketType.TransformSnapshot:
                    Combat.HandleTransformSnapshot(packet);
                    break;
                case PacketType.HealthUpdate:
                    Combat.HandleHealthUpdate(packet);
                    break;
                case PacketType.EntityDeath:
                    Combat.HandleEntityDeath(packet);
                    break;
                case PacketType.MatchResult:
                    Combat.HandleMatchResult(packet);
                    break;
                case PacketType.PlayEffect:
                    Combat.HandlePlayEffect(packet);
                    break;
                case PacketType.RequestSkill:
                    Skills.HandleSkillRequest(packet);
                    break;
                case PacketType.SkillRejected:
                    Skills.HandleSkillRejected(packet);
                    break;
                case PacketType.TimeControlVote:
                    TimeControl.HandleVote(packet);
                    break;
                case PacketType.TimeControlResult:
                    TimeControl.HandleResult(packet);
                    break;
            }
        }

        private void HandleMatchStart(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority || SessionContext.Mode != SessionMode.Client || SessionContext.Phase != MatchPhase.Lobby || packet.MatchId == 0)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var mapId = reader.ReadInt32();
                PacketReader.RequireEnd(reader);
                if (mapId != 24)
                {
                    LastError = $"Unsupported multiplayer map {mapId}.";
                    return;
                }
                ResetSessionState();
                SessionContext.BeginMatch(packet.MatchId, mapId);
                MultiplayerPlugin.Log.LogInfo($"MatchStart accepted: match={packet.MatchId}, map={mapId}, autoLoad={!_debugAutoStart}.");
                if (!_debugAutoStart)
                {
                    LoadMultiplayerScene();
                }
            }
        }

        private void ClosePeer()
        {
            if (Peer != null)
            {
                Peer.Connected -= OnConnected;
                Peer.Disconnected -= OnDisconnected;
                Peer.MessageReceived -= OnMessage;
                Peer.Disconnect("对方已退出。");
                Peer = null;
            }
        }

        private void ResetSessionState()
        {
            RemoteFactory.DestroyAllPuppets();
            Registry.Clear();
            Production.ResetSession();
            Scene.Reset();
            Combat.Reset();
            TimeControl.Reset();
            Skills.Reset();
            SessionContext.BeginScene();
        }

        private static uint NewMatchId()
        {
            var value = (uint)Guid.NewGuid().GetHashCode();
            return value == 0 ? 1u : value;
        }

        private void OnDispatcherError(Exception exception)
        {
            LastError = exception.Message;
            MultiplayerPlugin.Log.LogError(exception);
        }

        private void OnDestroy()
        {
            _destroying = true;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            MainThreadDispatcher.Error -= OnDispatcherError;
            ReturnOffline();
        }
    }
}
