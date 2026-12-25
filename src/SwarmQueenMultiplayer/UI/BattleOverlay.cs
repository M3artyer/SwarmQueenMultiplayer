using System;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Patches;
using UnityEngine;
using UnityEngine.UI;
using static SwarmQueenMultiplayer.UI.MultiplayerUi;

namespace SwarmQueenMultiplayer.UI
{
    internal sealed class BattleOverlay : MonoBehaviour
    {
        private MultiplayerRuntime _runtime;
        private GameObject _canvas;
        private RectTransform _dock;
        private RectTransform _voteMenu;
        private RectTransform _voteDialog;
        private RectTransform _exitDialog;
        private RectTransform _toast;
        private Text _battleStatus;
        private Text _battleDetail;
        private Text _pauseLabel;
        private Text _voteTitle;
        private Text _voteDetail;
        private Text _toastLabel;
        private Button _pause;
        private Button _speeds;
        private Button _accept;
        private Button _reject;
        private Button _cancel;
        private Button _closeEgg;
        private bool _closeEggRequested;
        private bool _menuOpen;
        private bool _exitOpen;
        private TimeControlCoordinator.PendingVote _answeredVote;
        private float _toastUntil;
        private float _nextRefresh;
        private string _lastVoteResult;
        private string _lastSkill;

        private void Awake()
        {
            _runtime = GetComponent<MultiplayerRuntime>();
            _runtime.Production.Rejected += OnProductionRejected;
        }

        private void OnProductionRejected(SpawnRejectionReason reason)
        {
            EnsureBuilt();
            ShowToast("生产失败 · " + RejectionText(reason), true);
        }

        private void Update()
        {
            if (!SessionContext.IsMatchActive)
            {
                if (_canvas != null && _canvas.activeSelf)
                {
                    _canvas.SetActive(false);
                    _menuOpen = _exitOpen = false;
                    _closeEggRequested = false;
                    _answeredVote = null;
                    _lastVoteResult = _lastSkill = null;
                    _toastUntil = 0;
                    _nextRefresh = 0;
                }
                return;
            }
            EnsureBuilt();
            _canvas.SetActive(true);
            UpdateEggMenu();
            RefreshFeedback();
            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.1f;
                EnsureEvents();
                Refresh();
            }
        }

        private void UpdateEggMenu()
        {
            var eggs = EggController.Instance;
            var visible = eggs != null && eggs.InOpen && !_exitOpen && !_menuOpen;
            if (_closeEgg.gameObject.activeSelf != visible) _closeEgg.gameObject.SetActive(visible);
            if (!visible)
            {
                _closeEggRequested = false;
                return;
            }
            if (UnityEngine.Input.GetKeyDown(KeyCode.Escape) || UnityEngine.Input.GetMouseButtonDown(1))
                _closeEggRequested = true;
            if (_closeEggRequested && !EggMenuMotion.IsMoving(eggs))
            {
                _closeEggRequested = false;
                EggMenuMotion.Close(eggs);
            }
        }

        private void EnsureBuilt()
        {
            if (_canvas != null)
            {
                return;
            }
            _canvas = Canvas("SwarmQueenMultiplayer.BattleUI", 31500);
            var dock = _dock = Frame("BattleControls", _canvas.transform, 0, 0, 374, 107);
            dock.anchorMin = dock.anchorMax = dock.pivot = Vector2.one;
            dock.anchoredPosition = new Vector2(-22, -20);
            _battleStatus = Label("Status", dock, 13, 7, 348, 25, 17, Gold);
            _battleDetail = Label("Detail", dock, 13, 31, 348, 22, 15, Muted);
            _pause = Button("PauseVote", dock, 13, 62, 120, 33, "请求暂停", RequestPause);
            _pauseLabel = _pause.GetComponentInChildren<Text>();
            _speeds = Button("SpeedOptions", dock, 141, 62, 100, 33, "倍速", ToggleMenu);
            Button("ExitBattle", dock, 249, 62, 112, 33, "退出对战", OpenExit);
            _closeEgg = Button("CloseEggMenu", dock, 0, 115, 374, 42, "收起虫卵菜单   ·   Esc / 右键",
                () => _closeEggRequested = true, true);
            _closeEgg.gameObject.SetActive(false);

            _voteDialog = Center(Frame("VoteDialog", _canvas.transform, 0, 0, 510, 212));
            _voteTitle = Label("VoteTitle", _voteDialog, 24, 16, 462, 43, 29, Gold);
            _voteDetail = Label("VoteDetail", _voteDialog, 26, 62, 458, 69, 19, Ink);
            _accept = Button("AcceptVote", _voteDialog, 26, 145, 222, 44, "同意", Accept, true);
            _reject = Button("RejectVote", _voteDialog, 262, 145, 222, 44, "拒绝", Reject);
            _cancel = Button("CancelVote", _voteDialog, 146, 145, 218, 44, "撤回请求", Reject);
            _voteDialog.gameObject.SetActive(false);

            _exitDialog = Center(Frame("ExitDialog", _canvas.transform, 0, 0, 510, 204));
            Label("Title", _exitDialog, 24, 16, 462, 43, 29, Gold, "退出对战？");
            Label("Detail", _exitDialog, 26, 64, 458, 55, 19, Ink, "离开后将断开连接并返回主菜单。");
            Button("ConfirmExit", _exitDialog, 26, 137, 222, 44, "确认退出", _runtime.ReturnOffline, true);
            Button("CancelExit", _exitDialog, 262, 137, 222, 44, "继续对战", () => _exitOpen = false);
            _exitDialog.gameObject.SetActive(false);

            _toast = Rect("BattleFeedback", _canvas.transform, 0, 0, 530, 48);
            _toast.anchorMin = _toast.anchorMax = _toast.pivot = new Vector2(0.5f, 1);
            _toast.anchoredPosition = new Vector2(0, -24);
            Fill(_toast, Panel);
            Fill(Rect("Accent", _toast, 0, 0, 3, 48), Gold);
            _toastLabel = Label("Message", _toast, 14, 0, 502, 48, 18, Gold);
            _toastLabel.alignment = TextAnchor.MiddleCenter;
            _toast.gameObject.SetActive(false);
        }

        private void BuildSpeedMenu()
        {
            var speeds = UnitControl.GameSpeedValues;
            if (_voteMenu != null || speeds == null || speeds.Count == 0)
            {
                return;
            }
            var speedCount = speeds.Count;
            var columns = Math.Min(speedCount, 4);
            var rows = (speedCount + columns - 1) / columns;
            _voteMenu = Frame("SpeedMenu", _dock, 0, 115, 374, 45 + rows * 40);
            Label("Title", _voteMenu, 13, 5, 348, 32, 17, Gold, "请求倍速");
            var columnsWidth = 348f / columns;
            for (var i = 0; i < speedCount; i++)
            {
                var index = i;
                Button("SpeedVote" + index, _voteMenu, 13 + index % columns * columnsWidth, 38 + index / columns * 40,
                    columnsWidth - 6, 34, $"{speeds[index]:0.##}×", () => RequestSpeed(index));
            }
        }

        private void Refresh()
        {
            var time = _runtime.TimeControl;
            var playing = SessionContext.Phase == MatchPhase.Playing;
            var finished = _runtime.Combat.MatchEnded;
            var side = SessionContext.LocalPlayerId == 1 ? "左方虫群" : "右方虫群";
            var paused = time.CurrentTimeScale == 0f;
            var vote = playing ? time.Pending : null;
            var canRequest = playing && !finished && vote == null && SessionContext.IsSceneReady;
            _battleStatus.text = finished ? (_runtime.Combat.WinnerPlayerId == SessionContext.LocalPlayerId ? "胜利" : "失败") :
                playing ? $"{side} · {(paused ? "已暂停" : $"{time.CurrentTimeScale:0.##}×")}" : $"{side} · 等待战场就绪";
            _battleDetail.text = finished ? $"{(_runtime.Combat.WinnerPlayerId == 1 ? "左方虫群" : "右方虫群")}获胜" :
                playing ? $"花蜜 {_runtime.Production.Ledger.ForPlayer(SessionContext.LocalPlayerId).Nectar:F0}   ·   延迟 {_runtime.Peer?.RttMilliseconds ?? 0:F0} ms" :
                $"本机 {ReadyText(SessionContext.LocalSceneReady)}   ·   对手 {ReadyText(SessionContext.RemoteSceneReady)}";
            _pauseLabel.text = paused ? "请求恢复" : "请求暂停";
            _pause.interactable = canRequest && !_exitOpen;
            BuildSpeedMenu();
            _speeds.interactable = _pause.interactable && _voteMenu != null;
            _menuOpen &= canRequest;
            if (_voteMenu != null)
            {
                _voteMenu.gameObject.SetActive(_menuOpen && !_exitOpen);
            }
            _exitDialog.gameObject.SetActive(_exitOpen);
            RefreshVote(vote);
        }

        private void RefreshVote(TimeControlCoordinator.PendingVote vote)
        {
            _voteDialog.gameObject.SetActive(vote != null && !_exitOpen);
            if (vote == null)
            {
                _answeredVote = null;
                return;
            }
            var own = vote.InitiatorId == SessionContext.LocalPlayerId;
            var waiting = _answeredVote == vote;
            var seconds = Math.Max(0, (int)Math.Ceiling(vote.ExpiresAt - Time.unscaledTime));
            var speed = vote.SpeedIndex >= 0 && vote.SpeedIndex < UnitControl.GameSpeedValues.Count ?
                UnitControl.GameSpeedValues[vote.SpeedIndex] : 1f;
            var action = vote.Paused ? "暂停对战" : _runtime.TimeControl.CurrentTimeScale == 0f ?
                $"恢复至 {speed:0.##}×" : $"切换为 {speed:0.##}×";
            _voteTitle.text = own ? "等待对手回应" : "对手发来时间请求";
            _voteDetail.text = $"{action}  ·  剩余 {seconds} 秒\n" + (waiting || seconds == 0 ? "正在等待房主确认。" :
                own ? "双方同意后生效。" : "同意后双方同时应用。");
            _accept.gameObject.SetActive(!own);
            _reject.gameObject.SetActive(!own);
            _cancel.gameObject.SetActive(own);
            _accept.interactable = _reject.interactable = _cancel.interactable = !waiting && seconds > 0;
        }

        private void RefreshFeedback()
        {
            var currentVoteResult = _runtime.TimeControl.LastMessage;
            var currentSkill = _runtime.Skills.LastMessage;
            if (currentVoteResult != _lastVoteResult)
            {
                switch (currentVoteResult)
                {
                    case "Applied": ShowToast("双方已确认时间变更。"); break;
                    case "Rejected": ShowToast("时间请求已取消或拒绝。", true); break;
                    case "Expired": ShowToast("时间请求已超时。", true); break;
                    case "Busy": ShowToast("另一项时间请求正在等待确认。", true); break;
                }
                _lastVoteResult = currentVoteResult;
            }
            if (currentSkill != _lastSkill && currentSkill != null)
            {
                if (currentSkill.IndexOf("rejected", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ShowToast("技能请求被拒绝。", true);
                }
            }
            _lastSkill = currentSkill;
            _toast.gameObject.SetActive(Time.unscaledTime < _toastUntil);
        }

        private void ShowToast(string message, bool warning = false)
        {
            _toastLabel.text = message;
            _toastLabel.color = warning ? Warning : Gold;
            _toastUntil = Time.unscaledTime + 4.5f;
        }

        private static string RejectionText(SpawnRejectionReason reason)
        {
            switch (reason)
            {
                case SpawnRejectionReason.NotReady: return "战场尚未就绪";
                case SpawnRejectionReason.InvalidUnit: return "该单位无法生产";
                case SpawnRejectionReason.InsufficientNectar: return "花蜜不足";
                case SpawnRejectionReason.UnitLimit: return "已达单位上限";
                case SpawnRejectionReason.ProductionQueue: return "生产队列暂不可用";
                default: return "房主未能受理请求";
            }
        }

        private static string ReadyText(bool ready) => ready ? "就绪" : "加载中";

        private void RequestPause()
        {
            _menuOpen = false;
            _runtime.TimeControl.RequestPause(_runtime.TimeControl.CurrentTimeScale != 0f);
        }

        private void RequestSpeed(int index)
        {
            _menuOpen = false;
            _runtime.TimeControl.RequestSpeed(index);
        }

        private void ToggleMenu()
        {
            _menuOpen = !_menuOpen;
        }

        private void OpenExit()
        {
            _menuOpen = false;
            _exitOpen = true;
        }

        private void Accept()
        {
            _answeredVote = _runtime.TimeControl.Pending;
            _runtime.TimeControl.AcceptPending();
        }

        private void Reject()
        {
            _answeredVote = _runtime.TimeControl.Pending;
            _runtime.TimeControl.RejectPending();
        }

        private void OnDestroy()
        {
            _runtime.Production.Rejected -= OnProductionRejected;
            if (_canvas != null)
            {
                Destroy(_canvas);
            }
        }
    }
}
