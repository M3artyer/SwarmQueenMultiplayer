using System;
using System.Reflection;
using BepInEx;
using SwarmQueenMultiplayer;
using UnityEngine;
using UnityEngine.UI;

// Separate, opt-in test driver. Never include this assembly in the distribution.
[BepInPlugin("sqmp.test.smoke", "SQMP Smoke", "1.0.0")]
[BepInDependency("io.github.swarmqueen.multiplayer")]
public sealed class Smoke : BaseUnityPlugin
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private bool _host;
    private int _step;
    private int _round;
    private float _next;
    private float _deadline;
    private Type _session;
    private object _runtime;
    private int _rounds;
    private int _idleSeconds;
    private int _firstFrame;
    private float _started;
    private float _lastFrame;
    private float _maxFrame;
    private bool _eggMenu;
    private bool _guestOnly;
    private int _menuPass;
    private EggData _selected;

    private void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        _host = Array.IndexOf(args, "-sqmp-smoke-host") >= 0;
        if (!_host && Array.IndexOf(args, "-sqmp-smoke-client") < 0)
        {
            enabled = false;
            return;
        }
        typeof(Application).GetMethod("set_runInBackground").Invoke(null, new object[] { true });
        _rounds = Array.IndexOf(args, "-ten-rounds") >= 0 ? 10 : 1;
        _idleSeconds = Array.IndexOf(args, "-idle-five") >= 0 ? 301 : 0;
        _eggMenu = Array.IndexOf(args, "-egg-menu") >= 0;
        _guestOnly = Array.IndexOf(args, "-guest-menu-only") >= 0;
        var plugin = typeof(MultiplayerPlugin);
        _session = plugin.Assembly.GetType("SwarmQueenMultiplayer.Core.SessionContext", true);
        _runtime = Get(plugin.GetProperty("Instance", Flags).GetValue(null), "Runtime");
        _deadline = Time.unscaledTime + 90;
    }

    private static object Get(object instance, string name)
    {
        return instance.GetType().GetProperty(name, Flags).GetValue(instance);
    }

    private string State(string name) => _session.GetProperty(name, Flags).GetValue(null).ToString();

    private bool Click(string name)
    {
        var target = GameObject.Find(name);
        if (target == null) return false;
        var button = target.GetComponent<Button>();
        if (button == null || !button.interactable) return false;
        Logger.LogInfo("click " + name);
        button.onClick.Invoke();
        return true;
    }

    private void Advance(float delay = 0.5f)
    {
        _step++;
        _next = Time.unscaledTime + delay;
        _deadline = _next + 65;
    }

    private void Update()
    {
        if (_step >= 4 && _step != 11)
        {
            _maxFrame = Math.Max(_maxFrame, Time.unscaledTime - _lastFrame);
            _lastFrame = Time.unscaledTime;
        }
        if (Time.unscaledTime < _next) return;
        try
        {
            if (Time.unscaledTime > _deadline) throw new TimeoutException("step " + _step);
            Tick();
        }
        catch (Exception e)
        {
            Logger.LogError("FAIL " + e);
            enabled = false;
            Application.Quit();
        }
    }

    private void Tick()
    {
        var time = Get(_runtime, "TimeControl");
        var scale = (float)Get(time, "CurrentTimeScale");
        switch (_step)
        {
            case 0:
                if (State("Mode") == "Offline" && Click("SwarmQueenMultiplayer.DlcEntry")) Advance(1);
                break;
            case 1:
                if (_eggMenu)
                    GameObject.Find(_host ? "HostPort" : "ClientPort").GetComponent<InputField>().text = "39182";
                if (Click(_host ? "CreateHost" : "Connect")) Advance();
                break;
            case 2:
                if (State("ConnectionState") == "Connected" && (!_host || Click("StartMatch"))) Advance();
                break;
            case 3:
                if (State("Phase") != "Playing") return;
                Logger.LogInfo("PLAY " + State("MatchId"));
                _firstFrame = Time.frameCount;
                _lastFrame = _started = Time.unscaledTime;
                _maxFrame = 0;
                Advance(_round == 0 ? _idleSeconds + 1 : 1);
                if (_eggMenu && _round == 0) _step = _guestOnly && _host ? 23 : 20;
                break;
            case 23:
                // Wait for the guest's first actual production request before the vote.
                if (Get(time, "Pending") != null || EggController.Instance.InOpen)
                    throw new InvalidOperationException("Remote menu affected host.");
                var remoteLedger = Get(Get(_runtime, "Production"), "Ledger");
                var guest = remoteLedger.GetType().GetField("Client", Flags).GetValue(remoteLedger);
                if ((float)guest.GetType().GetField("Nectar", Flags).GetValue(guest) >= 100) return;
                _step = 4;
                break;
            case 20:
                var controller = EggController.Instance;
                _selected = controller.eggList.Find(e => e.Tag == (_menuPass == 2 ? "Empty" : "Harvester"));
                if (_selected == null || !CameraMove.CanMove) return;
                _selected.InHover = _selected.Hold = true;
                _selected.HoverImage.SetActive(true);
                _selected.HoverImage.GetComponent<Image>().color = Color.white;
                typeof(EggController).GetMethod("HandleDragging", Flags).Invoke(controller,
                    new object[] { controller.transform.position + Vector3.up * 8f, _selected });
                _selected.Hold = _selected.InHover = false;
                if (_selected.InMutating && _selected.Tag == "Harvester")
                {
                    if (controller.InOpen) throw new InvalidOperationException("Opened empty hatching menu.");
                    if (controller.grayOverlay.color.a > 0.01f || Button_Quick.OPEN)
                        throw new InvalidOperationException("Blocked menu still locked input.");
                    Logger.LogInfo("EGG blocked empty menu");
                    _next = Time.unscaledTime + 0.5f;
                    return;
                }
                if (!controller.InOpen) throw new InvalidOperationException("Egg did not open.");
                Advance(2);
                break;
            case 21:
                LogMenu(time);
                if (Get(time, "Pending") != null || !EggController.Instance.InOpen ||
                    _selected.EGGS.Count == 0 || GameObject.Find("CloseEggMenu") == null)
                    throw new InvalidOperationException("Missing choices or unexpected pause vote.");
                if (_menuPass == 0)
                    _selected.HoverImage.GetComponent<Button>().onClick.Invoke();
                else if (!Click("CloseEggMenu"))
                    throw new InvalidOperationException("Missing egg close control.");
                Advance(2);
                break;
            case 22:
                LogMenu(time);
                var eggs = EggController.Instance;
                if (eggs.InOpen || _selected.ITISOpen || !CameraMove.CanMove || Button_Quick.OPEN ||
                    _selected.EGGS.Count != 0 || _selected.TargetPosition.Count != 0 ||
                    eggs.grayOverlay.color.a > 0.01f || GameObject.Find("CloseEggMenu") != null ||
                    Get(time, "Pending") != null || scale != 1f)
                    throw new InvalidOperationException("Egg menu failed to restore local controls.");
                _step = ++_menuPass < 3 ? 20 : 4;
                break;
            case 4:
                if (_round == 1)
                {
                    if (!_host)
                    {
                        var skills = Get(_runtime, "Skills");
                        skills.GetType().GetMethod("RequestNeurotoxin", Flags)
                            .Invoke(skills, new object[] { new Vector2(25f, 1f) });
                    }
                    Advance(3);
                    _step = 12;
                    return;
                }
                if (_round == 2 || _round == 3)
                {
                    if (_host && !Click("PauseVote")) return;
                    Advance(1);
                    _step = 16;
                    return;
                }
                if (_round == 4)
                {
                    EggController.Instance.AddNewUnitInQueue(CustomUnit.BladeMaggot, null);
                    Advance(25);
                    _step = 9;
                    return;
                }
                if (_round == 5)
                {
                    EggController.Instance.AddNewUnitInQueue(CustomUnit.Spitter, null);
                    Advance(40);
                    _step = 9;
                    return;
                }
                if (_round == 6 || _round == 7)
                {
                    // Exercise the actual end-of-match callbacks without altering save files or stats.
                    if (_host)
                    {
                        foreach (var queen in UnitController.Instance.allQueens)
                        {
                            if (queen.isFriendly == (_round == 6))
                            {
                                queen.Die();
                                break;
                            }
                        }
                    }
                    Advance(3);
                    _step = 18;
                    return;
                }
                if (_round > 4)
                {
                    _step = 9;
                    return;
                }
                var production = Get(_runtime, "Production");
                var ledger = Get(production, "Ledger");
                foreach (var name in new[] { "Host", "Client" })
                {
                    var player = ledger.GetType().GetField(name, Flags).GetValue(ledger);
                    var nectar = (float)player.GetType().GetField("Nectar", Flags).GetValue(player);
                    Logger.LogInfo(name + " starting nectar " + nectar);
                    if (name == (_host ? "Host" : "Client") && nectar != 100) throw new InvalidOperationException("Unexpected starting balance");
                }
                for (var i = 0; i < 5; i++)
                {
                    if (_eggMenu && i == 0)
                    {
                        var harvester = EggController.Instance.eggList.Find(e => e.Tag == "Harvester");
                        var button = harvester.Egg.GetComponent<Button>();
                        if (!button.isActiveAndEnabled || !button.interactable)
                            throw new InvalidOperationException("Production button disabled after closing menu.");
                        button.onClick.Invoke();
                        Logger.LogInfo("EGG native production clicked");
                        continue;
                    }
                    EggController.Instance.AddNewUnitInQueue(CustomUnit.Harvester, null);
                }
                Advance(2);
                break;
            case 5:
                if (Click(_host ? "PauseVote" : "AcceptVote")) Advance();
                break;
            case 6:
                if (scale != 0) return;
                Logger.LogInfo("PAUSED");
                Advance(1);
                break;
            case 7:
                if (Click(_host ? "AcceptVote" : "PauseVote")) Advance();
                break;
            case 8:
                if (scale <= 0) return;
                Logger.LogInfo("RESUMED");
                Advance(31);
                break;
            case 9:
                if (_host && !Click("ExitBattle")) return;
                var elapsed = Time.unscaledTime - _started;
                Logger.LogInfo($"Frames {Time.frameCount - _firstFrame} seconds {elapsed:F2} max frame {_maxFrame:F3}");
                Advance();
                break;
            case 10:
                if (!_host || Click("ConfirmExit")) Advance();
                break;
            case 11:
                if (State("Mode") != "Offline" || State("MatchId") != "0") return;
                if (Get(_runtime, "Peer") != null || (int)Get(Get(_runtime, "Registry"), "Count") != 0)
                    throw new InvalidOperationException("Residual session state.");
                typeof(Application).GetMethod("set_runInBackground").Invoke(null, new object[] { true });
                Logger.LogInfo("PASS round " + ++_round);
                if (_round == _rounds)
                {
                    enabled = false;
                    Application.Quit();
                    return;
                }
                Advance(2);
                _step = 0;
                break;
            case 12:
                var book = Get(Get(_runtime, "Production"), "Ledger");
                var right = book.GetType().GetField("Client", Flags).GetValue(book);
                var balance = (float)right.GetType().GetField("Nectar", Flags).GetValue(right);
                Logger.LogInfo("TOXIN BALANCE " + balance);
                if (balance != 85f) throw new InvalidOperationException("Incorrect toxin charge");
                if (!_host || Click("SpeedOptions")) Advance();
                break;
            case 13:
                if (!_host || Click("SpeedVote1")) Advance();
                break;
            case 14:
                if (_host || Click("AcceptVote")) Advance(1);
                break;
            case 15:
                if (scale != UnitControl.GameSpeedValues[1]) return;
                Logger.LogInfo("SPEED " + scale);
                _step = 9;
                break;
            case 16:
                if (_round == 2 && !_host && !Click("RejectVote")) return;
                Advance(_round == 2 ? 2 : 16);
                break;
            case 18:
                var winner = (int)Get(Get(_runtime, "Combat"), "WinnerPlayerId");
                if (State("Phase") != "Ended" || winner != (_round == 6 ? 2 : 1))
                    throw new InvalidOperationException("Wrong queen result: " + winner);
                Logger.LogInfo("WINNER " + winner);
                _step = 9;
                break;
            case 17:
                var expected = _round == 2 ? "Rejected" : "Expired";
                if (scale == 0 || Get(time, "Pending") != null || (string)Get(time, "LastMessage") != expected)
                    throw new InvalidOperationException("Expected " + expected);
                Logger.LogInfo("VOTE " + expected);
                _step = 9;
                break;
        }
    }

    private void LogMenu(object time)
    {
        var eggs = EggController.Instance;
        Logger.LogInfo($"EGG {_selected.Tag} open={eggs.InOpen} options={_selected.EGGS.Count} " +
            $"overlay={eggs.grayOverlay.color.a} camera={CameraMove.CanMove} lock={Button_Quick.OPEN} " +
            $"vote={Get(time, "Pending") != null} speed={Get(time, "CurrentTimeScale")}");
    }
}
