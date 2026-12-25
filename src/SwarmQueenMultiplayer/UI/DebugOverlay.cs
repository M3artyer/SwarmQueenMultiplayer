using System.Linq;
using SwarmQueenMultiplayer.Core;
using UnityEngine;
using UnityEngine.UI;
using static SwarmQueenMultiplayer.UI.MultiplayerUi;

namespace SwarmQueenMultiplayer.UI
{
    internal sealed class DebugOverlay : MonoBehaviour
    {
        private MultiplayerRuntime _runtime;
        private GameObject _canvas;
        private RectTransform _connectionTools;
        private RectTransform _voteTools;
        private Text _status;
        private Text _activity;
        private Text _error;
        private InputField _hostPort;
        private InputField _clientAddress;
        private InputField _clientPort;
        private Button _disconnect;
        private Button _offline;
        private Button _pause;
        private Button _resume;
        private Button[] _speeds;
        private Button _accept;
        private Button _reject;
        private string _validation;
        private float _nextRefresh;

        private void Awake()
        {
            _runtime = GetComponent<MultiplayerRuntime>();
        }

        private void Update()
        {
            if (UnityEngine.Input.GetKeyDown(KeyCode.F8))
            {
                if (_canvas == null)
                {
                    EnsureBuilt();
                }
                else
                {
                    _canvas.SetActive(!_canvas.activeSelf);
                }
                _nextRefresh = 0f;
            }
            if (_canvas == null || !_canvas.activeSelf || Time.unscaledTime < _nextRefresh)
            {
                return;
            }
            _nextRefresh = Time.unscaledTime + 0.2f;
            Refresh();
        }

        private void EnsureBuilt()
        {
            _canvas = Canvas("SwarmQueenMultiplayer.DebugUI", 32000);
            var panel = Frame("Panel", _canvas.transform, 16, 16, 565, 560);
            Label("Title", panel, 17, 10, 385, 42, 26, Gold, "联机调试");
            Button("Close", panel, 444, 13, 102, 36, "关闭 · F8", () => _canvas.SetActive(false));
            _status = Label("Status", panel, 18, 66, 528, 184, 16, Ink);
            _status.alignment = TextAnchor.UpperLeft;
            _activity = Label("Activity", panel, 18, 252, 528, 89, 15, Muted);
            _activity.alignment = TextAnchor.UpperLeft;
            _error = Label("Error", panel, 18, 343, 528, 46, 16, Warning);

            _connectionTools = Rect("ConnectionTools", panel, 18, 396, 528, 144);
            Label("Title", _connectionTools, 0, 0, 528, 27, 16, Gold, "调试连接");
            _hostPort = Input("HostPort", _connectionTools, 0, 30, 114, "27015", 5);
            Button("StartHost", _connectionTools, 124, 30, 174, 46, "开启调试房主", StartHost);
            _clientAddress = Input("ClientAddress", _connectionTools, 0, 87, 192, "127.0.0.1", 15);
            _clientPort = Input("ClientPort", _connectionTools, 202, 87, 100, "27015", 5);
            Button("Connect", _connectionTools, 312, 87, 216, 46, "启动调试加入方", Connect);

            _voteTools = Rect("VoteTools", panel, 18, 396, 528, 72);
            Label("Title", _voteTools, 0, 0, 528, 27, 16, Gold, "时间控制");
            _pause = Button("PauseVote", _voteTools, 0, 29, 90, 35, "暂停", () => _runtime.TimeControl.RequestPause(true));
            _resume = Button("ResumeVote", _voteTools, 97, 29, 90, 35, "恢复", () => _runtime.TimeControl.RequestPause(false));
            _speeds = new Button[3];
            for (var i = 0; i < _speeds.Length; i++)
            {
                var index = i;
                _speeds[index] = Button("Speed" + (index + 1), _voteTools, 194 + index * 57, 29, 52, 35, "",
                    () => _runtime.TimeControl.RequestSpeed(index));
            }
            _accept = Button("AcceptVote", _voteTools, 365, 29, 77, 35, "同意", _runtime.TimeControl.AcceptPending);
            _reject = Button("RejectVote", _voteTools, 450, 29, 77, 35, "拒绝", _runtime.TimeControl.RejectPending);
            _disconnect = Button("Disconnect", panel, 18, 493, 154, 40, "断开连接", _runtime.StopSession);
            _offline = Button("Offline", panel, 182, 493, 154, 40, "返回单机", _runtime.ReturnOffline);
        }

        private void Refresh()
        {
            EnsureEvents();
            var peer = _runtime.Peer;
            var ledger = _runtime.Production.Ledger;
            var player = SessionContext.LocalPlayerId;
            var side = player == 1 ? "左" : player == 2 ? "右" : "—";
            var vote = _runtime.TimeControl.Pending;
            var winner = _runtime.Combat.MatchEnded ? "P" + _runtime.Combat.WinnerPlayerId : "—";
            _status.text = $"{SessionContext.Mode}  /  {SessionContext.ConnectionState}  /  {SessionContext.Phase}\n" +
                $"对局 {SessionContext.MatchId}   地图 {SessionContext.MapId}   玩家 P{player} · {side}方\n" +
                $"场景就绪   本机 {SessionContext.LocalSceneReady}   对手 {SessionContext.RemoteSceneReady}\n" +
                $"实体 {_runtime.Registry.Count}   延迟 {peer?.RttMilliseconds ?? 0:F0} ms\n" +
                $"待确认 {peer?.PendingReliableCount ?? 0}   重传 {peer?.RetransmitCount ?? 0}\n" +
                $"左方   花蜜 {ledger.Host.Nectar:F0}   单位 {ledger.Host.LiveUnits.Values.Sum()}\n" +
                $"右方   花蜜 {ledger.Client.Nectar:F0}   单位 {ledger.Client.LiveUnits.Values.Sum()}\n" +
                $"速度 {_runtime.TimeControl.CurrentTimeScale:0.##}×   投票 {(vote == null ? "—" : $"#{vote.RequestId} P{vote.InitiatorId}")}   获胜 {winner}";
            _activity.text = $"场景门控  {SceneCoordinator.LastGateReason ?? "—"}\n" +
                $"生产  {_runtime.Production.LastMessage ?? "—"}\n" +
                $"技能  {_runtime.Skills.LastMessage ?? "—"}   时间  {_runtime.TimeControl.LastMessage ?? "—"}";
            _error.text = _validation ?? FriendlyError(_runtime.LastError);
            var online = SessionContext.IsMultiplayer;
            var connected = peer != null && peer.IsConnected;
            _connectionTools.gameObject.SetActive(!online);
            _voteTools.gameObject.SetActive(SessionContext.IsMatchActive);
            _disconnect.gameObject.SetActive(online && connected);
            _offline.gameObject.SetActive(online);
            var canVote = SessionContext.IsSceneReady && !_runtime.Combat.MatchEnded && vote == null;
            _pause.interactable = _resume.interactable = canVote;
            var values = UnitControl.GameSpeedValues;
            for (var i = 0; i < _speeds.Length; i++)
            {
                var available = values != null && i < values.Count;
                _speeds[i].gameObject.SetActive(available);
                _speeds[i].interactable = canVote && available;
                if (available)
                {
                    _speeds[i].GetComponentInChildren<Text>().text = $"{values[i]:0.##}×";
                }
            }
            _accept.interactable = connected && _runtime.TimeControl.CanAccept;
            _reject.interactable = connected && vote != null;
        }

        private void StartHost()
        {
            if (!TryPort(_hostPort.text, out var port))
            {
                _validation = "监听端口须在 1 到 65535 之间。";
                return;
            }
            _validation = null;
            _runtime.StartHost(port);
        }

        private void Connect()
        {
            if (!TryAddress(_clientAddress.text, out var address) || !TryPort(_clientPort.text, out var port))
            {
                _validation = "请输入有效的 IPv4 地址与 1 到 65535 之间的端口。";
                return;
            }
            _validation = null;
            _runtime.StartClient(address.ToString(), port);
        }

        private void OnDestroy()
        {
            if (_canvas != null)
            {
                Destroy(_canvas);
            }
        }
    }
}
