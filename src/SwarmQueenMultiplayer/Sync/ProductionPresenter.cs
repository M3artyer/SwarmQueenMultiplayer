using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SwarmQueenMultiplayer.Sync
{
    internal sealed class ProductionPresenter
    {
        private static readonly AccessTools.FieldRef<EggController, bool> InHatch = AccessTools.FieldRefAccess<EggController, bool>("inHatch");
        private static readonly AccessTools.FieldRef<EggController, GameObject> CurrentEgg = AccessTools.FieldRefAccess<EggController, GameObject>("currentHatchingEgg");
        private static readonly AccessTools.FieldRef<EggController, Image> CurrentProgress = AccessTools.FieldRefAccess<EggController, Image>("currentHatchProgress");
        private static readonly AccessTools.FieldRef<EggController, Queue<CustomUnit>> OriginalQueue = AccessTools.FieldRefAccess<EggController, Queue<CustomUnit>>("ListUnitReady");
        private static readonly MethodInfo AddPos = AccessTools.Method(typeof(EggController), "AddPos");
        private static readonly MethodInfo ReorganizeEggs = AccessTools.Method(typeof(EggController), "ReorganizeEggs");
        private static readonly MethodInfo CleanupObject = AccessTools.Method(typeof(EggController), "CleanupObject");

        private readonly MultiplayerRuntime _runtime;
        private readonly Dictionary<int, GameObject> _eggs = new Dictionary<int, GameObject>();
        private readonly HashSet<int> _activeIds = new HashSet<int>();
        private readonly List<int> _removedIds = new List<int>();
        private Image _progress;

        internal ProductionPresenter(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
        }

        internal void ApplyMirror()
        {
            if (!SessionContext.IsMatchActive)
            {
                return;
            }
            var local = _runtime.Production.Ledger.ForPlayer(SessionContext.LocalPlayerId);
            GameEconomy.NectarNum = (int)local.Nectar;
            Queen_E_AI.Nectar = _runtime.Production.Ledger.Client.Nectar;
            UnitController.allharvesters = local.GetHarvesterLiveCount();
            Queen_E_AI.enemyHarvesters = _runtime.Production.Ledger.Client.GetHarvesterLiveCount() +
                _runtime.Production.Ledger.Client.GetHarvesterPendingCount();
            var egg = EggController.Instance;
            if (egg != null)
            {
                egg._queuedHarvesters = local.GetHarvesterPendingCount();
            }
        }

        internal void SyncVisuals()
        {
            if (!SessionContext.IsMatchActive)
            {
                return;
            }
            var egg = EggController.Instance;
            if (egg == null || egg.canvas == null)
            {
                return;
            }
            ApplyMirror();
            var entries = _runtime.Production.LocalProduction;
            if (entries.Count == 0 && _eggs.Count == 0 && _progress == null)
            {
                return;
            }
            _activeIds.Clear();
            for (var i = 0; i < entries.Count; i++)
            {
                _activeIds.Add(entries[i].RequestId);
            }
            _removedIds.Clear();
            foreach (var pair in _eggs)
            {
                if (!_activeIds.Contains(pair.Key) || pair.Value == null)
                {
                    _removedIds.Add(pair.Key);
                }
            }
            foreach (var id in _removedIds)
            {
                RemoveEgg(egg, id, _eggs[id]);
            }
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (_eggs.TryGetValue(entry.RequestId, out var existing) && existing != null)
                {
                    continue;
                }
                AddPos.Invoke(egg, new object[] { entry.UnitType, _eggs.Count });
                var created = egg.inhatchingeggs.LastOrDefault();
                if (created != null)
                {
                    _eggs[entry.RequestId] = created;
                }
            }
            var current = entries.Count == 0 ? null : entries[0];
            if (current == null || !_eggs.TryGetValue(current.RequestId, out var currentEgg) || currentEgg == null)
            {
                ClearProgress(egg);
                InHatch(egg) = false;
                ReorganizeEggs.Invoke(egg, null);
                return;
            }

            InHatch(egg) = true;
            CurrentEgg(egg) = currentEgg;
            if (_progress == null && egg.eggProgressPrefab != null)
            {
                var progressObject = Object.Instantiate(egg.eggProgressPrefab, egg.canvas.transform);
                _progress = progressObject.GetComponent<Image>();
            }
            if (_progress == null)
            {
                return;
            }
            CurrentProgress(egg) = _progress;
            _progress.fillAmount = current.State == ProductionEntryState.WorldHatching || current.TotalSeconds <= 0f
                ? 1f
                : Mathf.Clamp01(1f - current.RemainingSeconds / current.TotalSeconds);
            _progress.transform.position = currentEgg.transform.position;
            _progress.transform.localScale = egg.Rounds;
        }

        internal void Clear()
        {
            var egg = EggController.Instance;
            if (egg != null)
            {
                foreach (var pair in _eggs.ToArray())
                {
                    RemoveEgg(egg, pair.Key, pair.Value);
                }
                ClearProgress(egg);
                InHatch(egg) = false;
                if (SessionContext.IsMatchActive)
                {
                    OriginalQueue(egg).Clear();
                    egg._queuedHarvesters = 0;
                }
            }
            _eggs.Clear();
            _progress = null;
        }

        private void RemoveEgg(EggController egg, int requestId, GameObject value)
        {
            if (value != null && CurrentEgg(egg) == value)
            {
                ClearProgress(egg);
            }
            if (value != null)
            {
                CleanupObject.Invoke(egg, new object[] { value });
            }
            _eggs.Remove(requestId);
        }

        private void ClearProgress(EggController egg)
        {
            if (_progress != null)
            {
                Object.Destroy(_progress.gameObject);
            }
            _progress = null;
            CurrentProgress(egg) = null;
            CurrentEgg(egg) = null;
        }
    }
}
