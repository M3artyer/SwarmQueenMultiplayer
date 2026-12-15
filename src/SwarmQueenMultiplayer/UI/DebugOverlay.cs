using System.Linq;
using SwarmQueenMultiplayer.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SwarmQueenMultiplayer.UI
{
    internal sealed class DebugOverlay : MonoBehaviour
    {
        private MultiplayerRuntime _runtime;
        private GameObject _canvasObject;
        private GameObject _eventSystemObject;
        private Text _status;
        private Text _message;
        private InputField _hostPort;
        private InputField _clientAddress;
        private InputField _clientPort;
        private Button _startHost;
        private Button _connect;
        private Button _disconnect;
        private Button _offline;
        private Button _pause;
        private Button _resume;
        private Button _speed1;
        private Button _speed2;
        private Button _speed3;
        private Button _accept;
        private Button _reject;
        private bool _visible;
        private float _nextRefresh;
        private Font _font;

        private void Awake()
        {
            _runtime = GetComponent<MultiplayerRuntime>();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                EnsureBuilt();
                _visible = !_visible;
                _canvasObject.SetActive(_visible);
            }
            if (!_visible || Time.unscaledTime < _nextRefresh)
            {
                return;
            }
            _nextRefresh = Time.unscaledTime + 0.2f;
            Refresh();
        }

        private void EnsureBuilt()
        {
            if (_canvasObject != null)
            {
                return;
            }
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _canvasObject = new GameObject("SwarmQueenMultiplayer.DebugUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(_canvasObject);
            var canvas = _canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = _canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var panel = CreateRect("Panel", _canvasObject.transform, 10, 10, 610, 700);
            var background = panel.gameObject.AddComponent<Image>();
            background.color = new Color(0.025f, 0.035f, 0.055f, 0.96f);
            _status = CreateText("Status", panel, 16, 12, 578, 260, 15, Color.white);
            _hostPort = CreateInput("HostPort", panel, 16, 280, 130, "27015");
            _startHost = CreateButton("StartHost", panel, 156, 280, 130, "Start Host", () => _runtime.StartHost(ParsePort(_hostPort.text)));
            _clientAddress = CreateInput("ClientAddress", panel, 16, 318, 180, "127.0.0.1");
            _clientPort = CreateInput("ClientPort", panel, 206, 318, 80, "27015");
            _connect = CreateButton("Connect", panel, 296, 318, 130, "Connect", () => _runtime.StartClient(_clientAddress.text, ParsePort(_clientPort.text)));
            _disconnect = CreateButton("Disconnect", panel, 436, 280, 140, "Disconnect", _runtime.StopSession);
            _offline = CreateButton("Offline", panel, 436, 318, 140, "Return Offline", _runtime.ReturnOffline);
            _pause = CreateButton("PauseVote", panel, 16, 374, 130, "Vote Pause", () => _runtime.TimeControl.RequestPause(true));
            _resume = CreateButton("ResumeVote", panel, 156, 374, 130, "Vote Resume", () => _runtime.TimeControl.RequestPause(false));
            _speed1 = CreateButton("Speed1", panel, 296, 374, 82, "1x", () => _runtime.TimeControl.RequestSpeed(0));
            _speed2 = CreateButton("Speed2", panel, 388, 374, 82, "2x", () => _runtime.TimeControl.RequestSpeed(1));
            _speed3 = CreateButton("Speed3", panel, 480, 374, 82, "3x", () => _runtime.TimeControl.RequestSpeed(2));
            _accept = CreateButton("AcceptVote", panel, 156, 420, 140, "Accept", _runtime.TimeControl.AcceptPending);
            _reject = CreateButton("RejectVote", panel, 306, 420, 140, "Reject", _runtime.TimeControl.RejectPending);
            _message = CreateText("Message", panel, 16, 470, 578, 190, 14, new Color(1f, 0.85f, 0.45f));
            CreateText("Hint", panel, 16, 664, 578, 24, 13, Color.gray).text = "F8: show/hide  |  Host = left  |  Client = right";
            if (FindObjectOfType<EventSystem>() == null)
            {
                _eventSystemObject = new GameObject("SwarmQueenMultiplayer.EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                DontDestroyOnLoad(_eventSystemObject);
            }
        }

        private void Refresh()
        {
            var peer = _runtime.Peer;
            _status.text =
                $"Mode: {SessionContext.Mode}   State: {SessionContext.ConnectionState}   Phase: {SessionContext.Phase}\n" +
                $"Match: {SessionContext.MatchId}   Map: {SessionContext.MapId}\n" +
                $"Player: {SessionContext.LocalPlayerId}   Side: {(SessionContext.LocalPlayerId == 1 ? "Left" : "Right")}\n" +
                $"Scene ready: local={SessionContext.LocalSceneReady} remote={SessionContext.RemoteSceneReady}   Level: {Global.level}\n" +
                $"Gate: {SceneCoordinator.LastGateReason ?? "ok"}\n" +
                $"Entities: {_runtime.Registry.Count}   RTT: {(peer == null ? 0 : peer.RttMilliseconds):F0} ms\n" +
                $"Reliable pending: {(peer == null ? 0 : peer.PendingReliableCount)}   Retransmit: {(peer == null ? 0 : peer.RetransmitCount)}\n" +
                $"Nectar: Host={_runtime.Production.Ledger.Host.Nectar:F0} Client={_runtime.Production.Ledger.Client.Nectar:F0}\n" +
                $"Live units: Host={_runtime.Production.Ledger.Host.LiveUnits.Values.Sum()} Client={_runtime.Production.Ledger.Client.LiveUnits.Values.Sum()}\n" +
                $"Time scale: {_runtime.TimeControl.CurrentTimeScale:F1}   Production: {_runtime.Production.LastMessage}\n" +
                $"Vote: {VoteText()}   Match winner: {(_runtime.Combat.MatchEnded ? _runtime.Combat.WinnerPlayerId.ToString() : "none")}";
            _message.text = !string.IsNullOrEmpty(_runtime.LastError) ? _runtime.LastError :
                !string.IsNullOrEmpty(_runtime.Skills.LastMessage) ? _runtime.Skills.LastMessage : _runtime.TimeControl.LastMessage;
            var offline = !SessionContext.IsMultiplayer;
            var connected = SessionContext.ConnectionState == ConnectionState.Connected;
            _startHost.gameObject.SetActive(offline);
            _hostPort.gameObject.SetActive(offline);
            _connect.gameObject.SetActive(offline);
            _clientAddress.gameObject.SetActive(offline);
            _clientPort.gameObject.SetActive(offline);
            _disconnect.gameObject.SetActive(!offline && connected);
            _offline.gameObject.SetActive(!offline);
            var canVote = connected && !_runtime.Combat.MatchEnded && _runtime.TimeControl.Pending == null;
            _pause.interactable = canVote;
            _resume.interactable = canVote;
            _speed1.interactable = canVote;
            _speed2.interactable = canVote;
            _speed3.interactable = canVote;
            _accept.interactable = connected && _runtime.TimeControl.CanAccept;
            _reject.interactable = connected && _runtime.TimeControl.Pending != null;
        }

        private string VoteText()
        {
            var vote = _runtime.TimeControl.Pending;
            return vote == null ? "none" : $"#{vote.RequestId} by P{vote.InitiatorId}, speed={vote.SpeedIndex + 1}, paused={vote.Paused}";
        }

        private static int ParsePort(string value)
        {
            return int.TryParse(value, out var port) ? port : 0;
        }

        private RectTransform CreateRect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private Text CreateText(string name, Transform parent, float x, float y, float width, float height, int size, Color color)
        {
            var rect = CreateRect(name, parent, x, y, width, height);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = size;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private InputField CreateInput(string name, Transform parent, float x, float y, float width, string value)
        {
            var rect = CreateRect(name, parent, x, y, width, 30);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.12f, 0.15f, 0.2f, 1f);
            var text = CreateText(name + "Text", rect, 6, 2, width - 12, 26, 15, Color.white);
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.textComponent = text;
            input.text = value;
            return input;
        }

        private Button CreateButton(string name, Transform parent, float x, float y, float width, string label, UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent, x, y, width, 30);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.16f, 0.28f, 0.42f, 1f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            CreateText(name + "Label", rect, 4, 4, width - 8, 24, 14, Color.white).text = label;
            return button;
        }

        private void OnDestroy()
        {
            if (_canvasObject != null)
            {
                Destroy(_canvasObject);
            }
            if (_eventSystemObject != null)
            {
                Destroy(_eventSystemObject);
            }
        }
    }
}
