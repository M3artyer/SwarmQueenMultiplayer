using System;
using System.Globalization;
using System.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SwarmQueenMultiplayer.UI
{
    internal sealed class MultiplayerUi
    {
        internal static readonly Color Panel = new Color(0.047f, 0.075f, 0.065f, 0.98f);
        internal static readonly Color Card = new Color(0.078f, 0.119f, 0.10f, 1f);
        internal static readonly Color Border = new Color(0.37f, 0.33f, 0.17f, 1f);
        internal static readonly Color Gold = new Color(0.98f, 0.78f, 0.43f, 1f);
        internal static readonly Color Ink = new Color(0.94f, 0.94f, 0.85f, 1f);
        internal static readonly Color Muted = new Color(0.69f, 0.75f, 0.69f, 1f);
        internal static readonly Color Warning = new Color(1f, 0.68f, 0.56f, 1f);

        private static Font _gameFont;
        private static EventSystem _fallbackEvents;

        internal static void UseGameFont(Font font)
        {
            if (font != null)
            {
                _gameFont = font;
            }
        }

        internal static GameObject Canvas(string name, int sortingOrder)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            UnityEngine.Object.DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return root;
        }

        internal static void EnsureEvents()
        {
            var current = EventSystem.current;
            if (current == null)
            {
                if (_fallbackEvents == null)
                {
                    var root = new GameObject("SwarmQueenMultiplayer.EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                    _fallbackEvents = root.GetComponent<EventSystem>();
                }
                return;
            }
            if (_fallbackEvents == null || current != _fallbackEvents)
            {
                return;
            }
            foreach (var eventSystem in UnityEngine.Object.FindObjectsOfType<EventSystem>())
            {
                if (eventSystem != _fallbackEvents && eventSystem.isActiveAndEnabled)
                {
                    EventSystem.current = eventSystem;
                    UnityEngine.Object.Destroy(_fallbackEvents.gameObject);
                    _fallbackEvents = null;
                    break;
                }
            }
        }

        internal static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        internal static RectTransform Center(RectTransform rect)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        internal static Image Fill(RectTransform rect, Color color, bool blocksRaycasts = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = blocksRaycasts;
            return image;
        }

        internal static RectTransform Frame(string name, Transform parent, float x, float y, float width, float height)
        {
            var frame = Rect(name, parent, x, y, width, height);
            Fill(frame, Panel, true);
            Fill(Rect("TopBorder", frame, 0, 0, width, 1), Border);
            Fill(Rect("LeftBorder", frame, 0, 0, 1, height), Border);
            Fill(Rect("RightBorder", frame, width - 1, 0, 1, height), Border);
            Fill(Rect("BottomBorder", frame, 0, height - 1, width, 1), Border);
            Fill(Rect("Accent", frame, 0, 0, 64, 3), Gold);
            return frame;
        }

        internal static void Backdrop(Transform parent)
        {
            var rect = Rect("Backdrop", parent, 0, 0, 0, 0);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Fill(rect, new Color(0.015f, 0.024f, 0.02f, 0.78f), true);
        }

        internal static Text Label(string name, Transform parent, float x, float y, float width, float height, int size,
            Color color, string value = "")
        {
            var label = Rect(name, parent, x, y, width, height).gameObject.AddComponent<Text>();
            label.font = _gameFont != null ? _gameFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = size;
            label.color = color;
            label.text = value;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return label;
        }

        internal static Button Button(string name, Transform parent, float x, float y, float width, float height, string value,
            UnityAction action, bool primary = false)
        {
            var rect = Rect(name, parent, x, y, width, height);
            var image = Fill(rect, primary ? Gold : new Color(0.16f, 0.23f, 0.19f, 1f), true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            Label("Label", rect, 9, 0, width - 18, height, 17, primary ? Panel : Ink, value).alignment = TextAnchor.MiddleCenter;
            return button;
        }

        internal static InputField Input(string name, Transform parent, float x, float y, float width, string value, int maxLength)
        {
            var rect = Rect(name, parent, x, y, width, 46);
            var image = Fill(rect, new Color(0.035f, 0.056f, 0.048f, 1f), true);
            var text = Label("Text", rect, 12, 0, width - 24, 46, 18, Ink);
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.textComponent = text;
            input.characterLimit = maxLength;
            input.text = value;
            return input;
        }

        internal static bool TryPort(string value, out int port)
        {
            return int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) && port >= 1 && port <= 65535;
        }

        internal static bool TryAddress(string value, out IPAddress address)
        {
            var parts = value.Trim().Split('.');
            address = null;
            if (parts.Length != 4)
            {
                return false;
            }
            var bytes = new byte[4];
            for (var i = 0; i < bytes.Length; i++)
            {
                if (parts[i].Length > 3 || !byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out bytes[i]))
                {
                    return false;
                }
            }
            address = new IPAddress(bytes);
            return !address.Equals(IPAddress.Any) && bytes[0] < 224;
        }

        internal static string FriendlyError(string error)
        {
            if (string.IsNullOrEmpty(error))
            {
                return string.Empty;
            }
            if (error.IndexOf("version", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "插件或协议版本不一致。请双方使用同一版本。";
            }
            if (error.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                error.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "连接超时。请检查房主地址与端口后重试。";
            }
            if (error.IndexOf("already has a client", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "房间已满，请等待房主重新创建。";
            }
            return error;
        }
    }
}
