using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using SwarmQueenMultiplayer.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static SwarmQueenMultiplayer.UI.MultiplayerUi;

namespace SwarmQueenMultiplayer.UI
{
    internal sealed class MultiplayerLobby : MonoBehaviour
    {
        private MultiplayerRuntime _runtime;
        private GameObject _canvas;
        private Sprite _buttonSprite;
        private Image.Type _buttonImageType;
        private RectTransform _setup;
        private RectTransform _room;
        private Text _status;
        private Text _roomStatus;
        private Text _hostLabel;
        private Text _guestLabel;
        private Text _addressLabel;
        private Text _message;
        private InputField _hostPort;
        private InputField _clientAddress;
        private InputField _clientPort;
        private Button _startMatch;
        private Button _switchAddress;
        private Button _copyAddress;
        private Text _leaveLabel;
        private string _localMessage;
        private string _targetAddress;
        private string[] _hostAddresses = Array.Empty<string>();
        private int _hostAddressIndex;
        private float _nextRefresh;
        private bool _reopenAfterFailure;

        private void Awake()
        {
            _runtime = GetComponent<MultiplayerRuntime>();
        }

        private void Update()
        {
            if (_canvas == null)
            {
                return;
            }
            if (SessionContext.IsMatchActive)
            {
                if (SessionContext.Phase == MatchPhase.Playing || SessionContext.Phase == MatchPhase.Ended)
                {
                    _reopenAfterFailure = false;
                }
                _canvas.SetActive(false);
                return;
            }
            if (!_canvas.activeSelf && _reopenAfterFailure && !SessionContext.IsMultiplayer &&
                !string.IsNullOrEmpty(_runtime.LastError) && SceneManager.GetActiveScene().name == "Map")
            {
                Show();
            }
            if (_canvas.activeSelf && Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.15f;
                Refresh();
            }
        }

        internal void CreateMenuEntry(Button_Start startButton)
        {
            if (startButton == null)
            {
                return;
            }
            var source = startButton.GetComponent<RectTransform>();
            var parent = source == null ? null : source.parent as RectTransform;
            if (parent == null || parent.Find("SwarmQueenMultiplayer.DlcEntry") != null)
            {
                return;
            }
            var sourceText = startButton.GetComponentInChildren<Text>();
            UseGameFont(sourceText == null ? null : sourceText.font);
            ResolveNativeButtonStyle(startButton);
            var entry = Button("SwarmQueenMultiplayer.DlcEntry", parent, 0, 0, 258, 72, "DLC：对战", Show, true);
            var rect = entry.GetComponent<RectTransform>();
            rect.anchorMin = source.anchorMin;
            rect.anchorMax = source.anchorMax;
            rect.pivot = source.pivot;
            rect.anchoredPosition = source.anchoredPosition + new Vector2(0, -105);
            var label = entry.GetComponentInChildren<Text>();
            label.fontSize = 23;
            if (_buttonSprite != null)
            {
                var image = entry.GetComponent<Image>();
                image.sprite = _buttonSprite;
                image.type = _buttonImageType;
                image.color = Color.white;
                label.color = Color.white;
            }
            MultiplayerPlugin.Log?.LogInfo($"DLC menu entry created; nativeSprite={(_buttonSprite == null ? "none" : _buttonSprite.name)}.");
        }

        private void ResolveNativeButtonStyle(Button_Start startButton)
        {
            var canvas = startButton.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                foreach (var button in canvas.GetComponentsInChildren<Button>(true))
                {
                    var text = button.GetComponentInChildren<Text>();
                    var image = button.GetComponent<Image>();
                    if (text != null && text.text.Trim() == "设置" && image != null && image.sprite != null)
                    {
                        UseGameFont(text.font);
                        _buttonSprite = image.sprite;
                        _buttonImageType = image.type;
                        return;
                    }
                }
            }
            var fallback = startButton.GetComponent<Image>();
            if (fallback != null)
            {
                _buttonSprite = fallback.sprite;
                _buttonImageType = fallback.type;
            }
        }

        private void Show()
        {
            EnsureBuilt();
            _canvas.SetActive(true);
            _localMessage = null;
            _reopenAfterFailure = false;
            Refresh();
        }

        private void Leave()
        {
            _reopenAfterFailure = false;
            _runtime.ReturnOffline();
            _canvas.SetActive(false);
        }

        private void EnsureBuilt()
        {
            if (_canvas != null)
            {
                return;
            }
            _canvas = Canvas("SwarmQueenMultiplayer.LobbyUI", 31000);
            Backdrop(_canvas.transform);
            var panel = Center(Frame("Panel", _canvas.transform, 0, 0, 910, 542));
            Label("Title", panel, 36, 22, 560, 52, 38, Gold, "DLC：对战");
            Label("Mode", panel, 38, 78, 400, 32, 18, Muted, "双人遭遇战 · 同机或局域网");
            Button("Close", panel, 826, 30, 46, 46, "×", Leave);
            Fill(Rect("Divider", panel, 36, 128, 838, 1), Border);
            _status = Label("Status", panel, 484, 76, 388, 34, 20, Ink);
            _status.alignment = TextAnchor.MiddleRight;
            _setup = Rect("Setup", panel, 36, 152, 838, 258);
            BuildSetup();
            _room = Rect("Room", panel, 36, 152, 838, 258);
            BuildRoom();
            _message = Label("Message", panel, 38, 423, 834, 36, 17, Warning);
            _startMatch = Button("StartMatch", panel, 650, 475, 224, 44, "开始对战", StartMatch, true);
            _leaveLabel = Button("Leave", panel, 460, 475, 174, 44, "返回主菜单", LeaveOrCancelRoom).GetComponentInChildren<Text>();
        }

        private void BuildSetup()
        {
            var host = Rect("HostCard", _setup, 0, 0, 406, 255);
            Fill(host, Card);
            Label("Title", host, 22, 15, 360, 36, 25, Ink, "创建房间");
            Label("PortLabel", host, 22, 77, 360, 27, 16, Muted, "监听端口");
            _hostPort = Input("HostPort", host, 22, 108, 362, "27015", 5);
            Button("CreateHost", host, 22, 183, 362, 46, "创建房间", CreateHost, true);

            var guest = Rect("GuestCard", _setup, 424, 0, 414, 255);
            Fill(guest, Card);
            Label("Title", guest, 22, 15, 270, 36, 25, Ink, "加入房间");
            Button("PasteAddress", guest, 284, 16, 108, 34, "粘贴地址", PasteAddress);
            Label("AddressLabel", guest, 22, 77, 235, 27, 16, Muted, "房主 IPv4 地址");
            Label("PortLabel", guest, 280, 77, 112, 27, 16, Muted, "端口");
            _clientAddress = Input("ClientAddress", guest, 22, 108, 238, "127.0.0.1", 15);
            _clientPort = Input("ClientPort", guest, 280, 108, 112, "27015", 5);
            Button("Connect", guest, 22, 183, 370, 46, "加入房间", Connect, true);
        }

        private void BuildRoom()
        {
            var host = Rect("HostCard", _room, 0, 0, 406, 104);
            Fill(host, Card);
            Label("Title", host, 22, 10, 360, 32, 22, Gold, "房主 · 左方虫群");
            _hostLabel = Label("HostStatus", host, 22, 47, 360, 32, 17, Ink);

            var guest = Rect("GuestCard", _room, 424, 0, 414, 104);
            Fill(guest, Card);
            Label("Title", guest, 22, 10, 370, 32, 22, Gold, "加入方 · 右方虫群");
            _guestLabel = Label("GuestStatus", guest, 22, 47, 370, 32, 17, Ink);

            var connection = Rect("Connection", _room, 0, 122, 838, 133);
            Fill(connection, Card);
            _roomStatus = Label("RoomStatus", connection, 22, 12, 794, 37, 21, Ink);
            _addressLabel = Label("ShareAddress", connection, 22, 56, 490, 52, 18, Muted);
            _switchAddress = Button("SwitchAddress", connection, 522, 62, 138, 40, "切换地址", SwitchAddress);
            _copyAddress = Button("CopyAddress", connection, 678, 62, 138, 40, "复制地址", CopyAddress, true);
        }

        private void CreateHost()
        {
            if (!TryPort(_hostPort.text, out var port))
            {
                _localMessage = "监听端口须在 1 到 65535 之间。";
            }
            else
            {
                _localMessage = null;
                if (_runtime.StartHost(port, false))
                {
                    _reopenAfterFailure = true;
                    _hostAddressIndex = 0;
                    _hostAddresses = GetHostAddresses(port);
                }
            }
            Refresh();
        }

        private void Connect()
        {
            if (!TryAddress(_clientAddress.text, out var address))
            {
                _localMessage = "请输入有效的房主 IPv4 地址。";
            }
            else if (!TryPort(_clientPort.text, out var port))
            {
                _localMessage = "房主端口须在 1 到 65535 之间。";
            }
            else
            {
                _localMessage = null;
                _targetAddress = $"{address}:{port}";
                _reopenAfterFailure = _runtime.StartClient(address.ToString(), port, false);
            }
            Refresh();
        }

        private void PasteAddress()
        {
            if (!WindowsClipboard.TryRead(out var value))
            {
                _localMessage = "无法读取剪贴板，请重试或手动输入。";
                Refresh();
                return;
            }
            var parts = value.Split(':');
            if (parts.Length > 2 || !TryAddress(parts[0], out var address) ||
                (parts.Length == 2 && !TryPort(parts[1], out _)))
            {
                _localMessage = "剪贴板中没有有效的 IPv4 地址或 IPv4:端口。";
            }
            else
            {
                _clientAddress.text = address.ToString();
                if (parts.Length == 2)
                {
                    _clientPort.text = parts[1].Trim();
                }
                _localMessage = null;
            }
            Refresh();
        }

        private void SwitchAddress()
        {
            _hostAddressIndex = (_hostAddressIndex + 1) % _hostAddresses.Length;
            _localMessage = null;
            Refresh();
        }

        private void CopyAddress()
        {
            _localMessage = WindowsClipboard.TryWrite(_hostAddresses[_hostAddressIndex]) ? "已复制房间地址。" :
                "无法写入剪贴板，请重试或手动发送地址。";
            Refresh();
        }

        private static string[] GetHostAddresses(int port)
        {
            var addresses = new SortedSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }
                    foreach (var entry in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (entry.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(entry.Address))
                        {
                            addresses.Add($"{entry.Address}:{port}");
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                MultiplayerPlugin.Log?.LogWarning("Cannot enumerate local IPv4 addresses: " + exception.Message);
            }
            var result = new List<string>(addresses) { $"127.0.0.1:{port}" };
            return result.ToArray();
        }

        private void StartMatch()
        {
            if (_runtime.StartMultiplayerMatch())
            {
                _canvas.SetActive(false);
                return;
            }
            Refresh();
        }

        private void LeaveOrCancelRoom()
        {
            if (!RoomActive)
            {
                Leave();
                return;
            }
            _reopenAfterFailure = false;
            _runtime.ReturnOffline();
            _localMessage = "已离开房间。";
            Refresh();
        }

        private static bool RoomActive => SessionContext.IsMultiplayer && SessionContext.ConnectionState != ConnectionState.Faulted &&
            SessionContext.ConnectionState != ConnectionState.Disconnected;

        private void Refresh()
        {
            EnsureEvents();
            var connected = SessionContext.ConnectionState == ConnectionState.Connected;
            var roomActive = RoomActive;
            var hosting = roomActive && SessionContext.IsAuthority;
            var canShare = hosting && _hostAddresses.Length > 0;
            _setup.gameObject.SetActive(!roomActive);
            _room.gameObject.SetActive(roomActive);
            _status.text = connected ? "已连接" : hosting ? "等待加入" : roomActive ? "正在连接" : "未连接";
            _status.color = roomActive ? Gold : Muted;
            _hostLabel.text = hosting ? "你 · 已就绪" : connected ? "对手 · 已连接" : "等待连接房主";
            _guestLabel.text = roomActive && !hosting ? connected ? "你 · 已就绪" : "你 · 正在连接" : connected ? "对手 · 已连接" : "等待加入方";
            var rtt = _runtime.Peer?.RttMilliseconds ?? 0;
            _roomStatus.text = connected ? $"延迟 {rtt:F0} ms · {(hosting ? "可以开始对战" : "等待房主开始")}" :
                hosting ? "请将房间地址发给你的对手" : "正在等待房主响应…";
            _addressLabel.text = canShare ? $"房间地址  {_hostAddresses[_hostAddressIndex]}" : $"目标地址  {_targetAddress}";
            _switchAddress.gameObject.SetActive(canShare && _hostAddresses.Length > 1);
            _copyAddress.gameObject.SetActive(canShare);
            _startMatch.interactable = connected;
            _startMatch.gameObject.SetActive(hosting);
            _leaveLabel.text = roomActive ? "离开房间" : "返回主菜单";
            _message.text = _localMessage ?? FriendlyError(_runtime.LastError);
            _message.color = _localMessage == "已复制房间地址。" || _localMessage == "已离开房间。" ? Muted : Warning;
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
