using System.Linq;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer
{
    internal sealed class SceneCoordinator
    {
        private readonly MultiplayerRuntime _runtime;
        private bool _baselineSent;
        private int _nextGateLogFrame;
        private int _gateLogs;

        internal static string LastGateReason { get; private set; }

        private int _lastLoggedLevel = int.MinValue;
        private string _lastLoggedScene;

        internal SceneCoordinator(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
        }

        // Runs in every mode so we can tell from the log which level the player actually loaded.
        internal void WatchLevel()
        {
            var level = Global.level;
            var sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (level == _lastLoggedLevel && sceneName == _lastLoggedScene)
            {
                return;
            }
            _lastLoggedLevel = level;
            _lastLoggedScene = sceneName;
            LogGate($"scene state changed: level={level}, scene={sceneName}, mode={SessionContext.Mode}");
        }

        internal void Reset()
        {
            _baselineSent = false;
            _nextGateLogFrame = 0;
            _gateLogs = 0;
            LastGateReason = null;
        }

        internal void Tick()
        {
            if (_baselineSent || !SessionContext.IsMatchActive)
            {
                return;
            }
            var peer = _runtime.Peer;
            if (peer == null || !peer.IsConnected)
            {
                ReportGate("peer not connected");
                return;
            }
            // The debug match selects map 24 explicitly. Scene objects alone are not sufficient:
            // an ordinary campaign scene must never become a multiplayer match by accident.
            var failure = GateFailure();
            if (failure != null)
            {
                ReportGate(failure);
                return;
            }
            if (LastGateReason != null)
            {
                LastGateReason = null;
                LogGate($"scene gate satisfied (level={Global.level}, queens={UnitController.Instance.allQueens.Count})");
            }
            if (SessionContext.IsAuthority && !SessionContext.LocalSceneReady)
            {
                RegisterExistingHostEntities();
            }
            if (!SessionContext.LocalSceneReady)
            {
                _runtime.MarkLocalSceneReady();
            }
            if (!SessionContext.IsSceneReady)
            {
                return;
            }
            LogGate($"Both scenes ready, match={SessionContext.MatchId}.");
            _baselineSent = true;
            if (SessionContext.IsAuthority)
            {
                _runtime.Production.ApplyHostDisplay();
                foreach (var record in _runtime.Registry.Records.OrderBy(item => item.EntityId).ToArray())
                {
                    if (!record.IsDead)
                    {
                        _runtime.BroadcastSpawn(record.EntityId);
                    }
                }
            }
            _runtime.Production.BroadcastEconomy();
        }

        // Throttled by frame count (Time.unscaled* is trimmed in some builds): one line every ~2s,
        // and at most a handful of lines per session so the log stays readable.
        private void ReportGate(string reason)
        {
            if (reason != LastGateReason)
            {
                LastGateReason = reason;
                _gateLogs = 0;
                _nextGateLogFrame = 0;
            }
            if (_gateLogs >= 12 || Time.frameCount < _nextGateLogFrame)
            {
                return;
            }
            _nextGateLogFrame = Time.frameCount + 300;
            _gateLogs++;
            LogGate($"waiting: {reason} (mode={SessionContext.Mode}, peer={SessionContext.ConnectionState}, localReady={SessionContext.LocalSceneReady}, remoteReady={SessionContext.RemoteSceneReady})");
        }

        private static void LogGate(string message)
        {
            MultiplayerPlugin.Log.LogInfo(message);
        }

        private static string GateFailure()
        {
            if (Global.level != SessionContext.MapId)
            {
                return $"map mismatch: expected {SessionContext.MapId}, actual {Global.level}";
            }
            var controller = UnitController.Instance;
            if (controller == null)
            {
                return "UnitController.Instance is null";
            }
            if (EggController.Instance == null)
            {
                return "EggController.Instance is null";
            }
            if (HatchedEgg.Instance == null)
            {
                return "HatchedEgg.Instance is null";
            }
            if (controller.allQueens == null)
            {
                return "UnitController.allQueens is null";
            }
            if (controller.allQueens.Count < 2)
            {
                return $"only {controller.allQueens.Count} queen(s) in scene";
            }
            if (Object.FindObjectOfType<Queen_E_AI>() == null)
            {
                return "no Queen_E_AI in scene";
            }
            return null;
        }

        private void RegisterExistingHostEntities()
        {
            var controller = UnitController.Instance;
            foreach (var queen in controller.allQueens)
            {
                if (queen != null)
                {
                    _runtime.Registry.RegisterHostQueen(queen, out _);
                }
            }
            foreach (var unit in controller.allUnits.ToArray())
            {
                if (unit != null && _runtime.Registry.RegisterHostUnit(unit, out _))
                {
                    _runtime.Production.Ledger.ForPlayer(unit.friendly ? 1 : 2).MarkProduced(unit.unitType);
                }
            }
        }
    }
}
