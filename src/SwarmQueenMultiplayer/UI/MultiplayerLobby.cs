using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Network;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SwarmQueenMultiplayer.UI
{
    internal sealed class MultiplayerLobby : MonoBehaviour
    {
        private static readonly Color PanelColor = new Color(0.035f, 0.043f, 0.04f, 0.97f);
        private static readonly Color InputColor = new Color(0.02f, 0.025f, 0.023f, 1f);
        private static readonly Color Muted = new Color(0.66f, 0.69f, 0.66f, 1f);

        private MultiplayerRuntime _runtime;
        private GameObject _canvasObject;
        private GameObject _eventSystemObject;
        private Font _font;
        private Sprite _buttonSprite;
        private Image.Type _buttonImageType;
        private Text _status;
        private Text _message;
        private InputField _hostPort;
        private InputField _clientAddress;
        private InputField _clientPort;
        private Button _createHost;
        private Button _connect;
        private Button _startMatch;
        private float _nextRefresh;

        private void Awake()
        {
            _runtime = GetComponent<MultiplayerRuntime>();
        }

        private void Update()
        {
            if (_canvasObject == null || !_canvasObject.activeSelf)
            {
                return;
            }
            if (SessionContext.Phase == MatchPhase.Loading || SessionContext.Phase == MatchPhase.Playing || SessionContext.Phase == MatchPhase.Ended)
            {
                Hide();
                return;
            }
            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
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
            if (sourceText != null && sourceText.font != null)
            {
                _font = sourceText.font;
            }
            EnsureFont();
            ResolveNativeButtonStyle(startButton);
            var entry = new GameObject("SwarmQueenMultiplayer.DlcEntry", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = entry.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = source.anchorMin;
            rect.anchorMax = source.anchorMax;
            rect.pivot = source.pivot;
            rect.anchoredPosition = source.anchoredPosition + new Vector2(0f, -105f);
            rect.sizeDelta = new Vector2(258f, 72f);
            rect.localScale = Vector3.one;
            var image = entry.GetComponent<Image>();
            ApplyNativeButton(image);
            var button = entry.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(Show);
            var label = CreateText("Label", rect, 0f, 2f, 258f, 62f, 23, Color.white);
            label.alignment = TextAnchor.MiddleCenter;
            label.text = "DLC：对战";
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
                    if (text == null || text.text.Trim() != "设置")
                    {
                        continue;
                    }
                    var image = button.GetComponent<Image>();
                    if (image != null && image.sprite != null)
                    {
                        _buttonSprite = image.sprite;
                        _buttonImageType = image.type;
                        return;
                    }
                }
            }
            var fallback = startButton.GetComponent<Image>();
            if (fallback != null && fallback.sprite != null)
            {
                _buttonSprite = fallback.sprite;
                _buttonImageType = fallback.type;
            }
        }

        private void ApplyNativeButton(Image image)
        {
            image.color = Color.white;
            if (_buttonSprite != null)
            {
                image.sprite = _buttonSprite;
                image.type = _buttonImageType;
            }
            else
            {
                image.color = new Color(0.08f, 0.1f, 0.09f, 0.98f);
            }
        }

        private void Show()
        {
            EnsureBuilt();
            _canvasObject.SetActive(true);
            Refresh();
        }

        private void Hide()
        {
            if (_canvasObject != null)
            {
                _canvasObject.SetActive(false);
            }
        }

        private void Leave()
        {
            MultiplayerPlugin.Log?.LogInfo("Lobby leave requested.");
            Hide();
            _runtime.ReturnOffline();
        }

        private void EnsureFont()
        {
            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
        }

        private void EnsureBuilt()
        {
            if (_canvasObject != null)
            {
                return;
            }
            EnsureFont();
            _canvasObject = new GameObject("SwarmQueenMultiplayer.LobbyUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(_canvasObject);
            var canvas = _canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            var scaler = _canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var backdrop = CreateRect("Backdrop", _canvasObject.transform, 0f, 0f, 1920f, 1080f);
            Center(backdrop);
            backdrop.gameObject.AddComponent<Image>().color = new Color(0.01f, 0.015f, 0.012f, 0.58f);

            var panel = CreateRect("Panel", _canvasObject.transform, 0f, 0f, 780f, 600f);
            Center(panel);
            panel.localScale = Vector3.one;
            panel.gameObject.AddComponent<Image>().color = PanelColor;

            var title = CreateText("Title", panel, 30f, 24f, 620f, 50f, 34, Color.white);
            title.text = "DLC：对战";
            CreateButton("Close", panel, 680f, 22f, 64f, "×", Leave);
            var subtitle = CreateText("Subtitle", panel, 32f, 78f, 716f, 26f, 16, Muted);
            subtitle.text = "双人 1v1 · 固定遭遇战 · 房主权威";

            _status = CreateText("Status", panel, 32f, 126f, 716f, 86f, 18, Color.white);

            CreateText("HostTitle", panel, 32f, 232f, 220f, 30f, 21, Color.white).text = "创建对战";
            CreateText("HostHint", panel, 254f, 236f, 490f, 26f, 15, Muted).text = "设置监听端口，等待加入方连接";
            _hostPort = CreateInput("HostPort", panel, 32f, 274f, 190f, "27015");
            _createHost = CreateButton("CreateHost", panel, 450f, 274f, 250f, "创建对战", () => _runtime.StartHost(ParsePort(_hostPort.text), false));

            CreateText("ClientTitle", panel, 32f, 354f, 220f, 30f, 21, Color.white).text = "加入对战";
            CreateText("ClientHint", panel, 254f, 358f, 490f, 26f, 15, Muted).text = "输入房主 IPv4；同机使用 127.0.0.1";
            _clientAddress = CreateInput("ClientAddress", panel, 32f, 396f, 264f, "127.0.0.1");
            _clientPort = CreateInput("ClientPort", panel, 312f, 396f, 126f, "27015");
            _connect = CreateButton("Connect", panel, 454f, 396f, 250f, "加入对战", () => _runtime.StartClient(_clientAddress.text, ParsePort(_clientPort.text), false));

            _startMatch = CreateButton("StartMatch", panel, 32f, 488f, 350f, "开始对战", StartMatch);
            CreateButton("Leave", panel, 402f, 488f, 350f, "退出大厅", Leave);
            _message = CreateText("Message", panel, 32f, 552f, 716f, 30f, 15, new Color(0.95f, 0.75f, 0.48f, 1f));
            if (FindObjectOfType<EventSystem>() == null)
            {
                _eventSystemObject = new GameObject("SwarmQueenMultiplayer.LobbyEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                DontDestroyOnLoad(_eventSystemObject);
            }
        }

        private void StartMatch()
        {
            if (_runtime.StartMultiplayerMatch())
            {
                Hide();
            }
            Refresh();
        }

        private void Refresh()
        {
            if (_status == null)
            {
                return;
            }
            var peer = _runtime.Peer;
            var role = SessionContext.Mode == SessionMode.Host ? "房主" : SessionContext.Mode == SessionMode.Client ? "加入方" : "未连接";
            var connection = SessionContext.ConnectionState == ConnectionState.Connected ? "已连接" :
                SessionContext.ConnectionState == ConnectionState.Listening ? "等待加入" :
                SessionContext.ConnectionState == ConnectionState.Connecting ? "正在连接" : "离线";
            _status.text = $"身份：{role}    状态：{connection}\n" +
                (peer != null && peer.IsConnected ? $"网络延迟：{peer.RttMilliseconds:F0} ms\n连接正常，可以由房主开始对战。" : "请选择创建对战或加入对战。");
            _message.text = string.IsNullOrEmpty(_runtime.LastError) ? _runtime.Production.LastMessage : _runtime.LastError;
            var offline = !SessionContext.IsMultiplayer;
            _createHost.gameObject.SetActive(offline);
            _hostPort.gameObject.SetActive(offline);
            _connect.gameObject.SetActive(offline);
            _clientAddress.gameObject.SetActive(offline);
            _clientPort.gameObject.SetActive(offline);
            _startMatch.gameObject.SetActive(SessionContext.IsAuthority && SessionContext.Phase == MatchPhase.Lobby);
            _startMatch.interactable = peer != null && peer.IsConnected;
        }

        private static int ParsePort(string value)
        {
            return int.TryParse(value, out var port) ? port : 0;
        }

        private static void Center(RectTransform rect)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
        }

        private static RectTransform CreateRect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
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
            text.raycastTarget = false;
            return text;
        }

        private InputField CreateInput(string name, Transform parent, float x, float y, float width, string value)
        {
            var rect = CreateRect(name, parent, x, y, width, 44f);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = InputColor;
            var text = CreateText(name + "Text", rect, 10f, 3f, width - 20f, 36f, 18, Color.white);
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.textComponent = text;
            input.text = value;
            return input;
        }

        private Button CreateButton(string name, Transform parent, float x, float y, float width, string label, UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent, x, y, width, 46f);
            var image = rect.gameObject.AddComponent<Image>();
            ApplyNativeButton(image);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var text = CreateText(name + "Label", rect, 8f, 2f, width - 16f, 40f, 20, Color.white);
            text.alignment = TextAnchor.MiddleCenter;
            text.text = label;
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
