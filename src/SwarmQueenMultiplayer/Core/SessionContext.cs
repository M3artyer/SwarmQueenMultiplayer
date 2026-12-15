namespace SwarmQueenMultiplayer.Core
{
    internal enum SessionMode
    {
        Offline,
        Host,
        Client
    }

    internal enum ConnectionState
    {
        Offline,
        Listening,
        Connecting,
        Connected,
        Disconnected,
        Faulted
    }

    internal enum MatchPhase
    {
        None,
        Lobby,
        Loading,
        Playing,
        Ended
    }

    internal static class SessionContext
    {
        internal static SessionMode Mode { get; private set; }
        internal static ConnectionState ConnectionState { get; private set; }
        internal static MatchPhase Phase { get; private set; }
        internal static int LocalPlayerId { get; private set; }
        internal static int RemotePlayerId { get; private set; }
        internal static uint MatchId { get; private set; }
        internal static int MapId { get; private set; }
        internal static bool LocalSceneReady { get; private set; }
        internal static bool RemoteSceneReady { get; private set; }
        internal static bool IsMultiplayer => Mode != SessionMode.Offline;
        internal static bool IsAuthority => Mode == SessionMode.Host;
        internal static bool IsMatchActive => IsMultiplayer && MatchId != 0 &&
            (Phase == MatchPhase.Loading || Phase == MatchPhase.Playing || Phase == MatchPhase.Ended);
        internal static bool IsSceneReady => IsMatchActive && ConnectionState == ConnectionState.Connected && LocalSceneReady && RemoteSceneReady;
        internal static bool IsSimulationAllowed => !IsMatchActive || IsAuthority;

        internal static void BeginHost()
        {
            Reset(SessionMode.Host, ConnectionState.Listening, 1, 2);
        }

        internal static void BeginClient()
        {
            Reset(SessionMode.Client, ConnectionState.Connecting, 2, 1);
        }

        internal static void SetConnected()
        {
            if (IsMultiplayer)
            {
                ConnectionState = ConnectionState.Connected;
            }
        }

        internal static void BeginMatch(uint matchId, int mapId)
        {
            if (!IsMultiplayer || matchId == 0)
            {
                return;
            }
            MatchId = matchId;
            MapId = mapId;
            Phase = MatchPhase.Loading;
            BeginScene();
        }

        internal static void BeginScene()
        {
            LocalSceneReady = false;
            RemoteSceneReady = false;
        }

        internal static void SetLocalSceneReady(bool ready)
        {
            LocalSceneReady = ready;
            UpdatePhase();
        }

        internal static void SetRemoteSceneReady(bool ready)
        {
            RemoteSceneReady = ready;
            UpdatePhase();
        }

        internal static void MarkMatchEnded()
        {
            if (IsMatchActive)
            {
                Phase = MatchPhase.Ended;
            }
        }

        internal static void MarkDisconnected(bool faulted = false)
        {
            if (!IsMultiplayer)
            {
                return;
            }

            ConnectionState = faulted ? ConnectionState.Faulted : ConnectionState.Disconnected;
            LocalSceneReady = false;
            RemoteSceneReady = false;
        }

        internal static void ReturnToOffline()
        {
            Reset(SessionMode.Offline, ConnectionState.Offline, 0, 0);
        }

        private static void UpdatePhase()
        {
            if (IsSceneReady && Phase == MatchPhase.Loading)
            {
                Phase = MatchPhase.Playing;
            }
        }

        private static void Reset(SessionMode mode, ConnectionState state, int localPlayerId, int remotePlayerId)
        {
            Mode = mode;
            ConnectionState = state;
            Phase = mode == SessionMode.Offline ? MatchPhase.None : MatchPhase.Lobby;
            LocalPlayerId = localPlayerId;
            RemotePlayerId = remotePlayerId;
            MatchId = 0;
            MapId = 0;
            LocalSceneReady = false;
            RemoteSceneReady = false;
        }
    }
}
