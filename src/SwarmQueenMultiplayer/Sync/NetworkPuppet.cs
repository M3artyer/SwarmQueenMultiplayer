using UnityEngine;

namespace SwarmQueenMultiplayer.Sync
{
    internal sealed class NetworkPuppet : MonoBehaviour
    {
        private UnitController.UnitData _unit;
        private QueenUnit _queen;
        private SmartBug _smartBug;
        private Animator _animator;
        private string _moveAnimation;
        private string _attackAnimation;
        private bool _attackActive;
        private Vector3 _fromPosition;
        private Vector3 _targetPosition;
        private float _interpolation;
        private bool _hasPosition;
        private Rigidbody2D _body;
        private bool _bodyWasSimulated;
        private Collider2D[] _colliders;
        private bool[] _colliderStates;

        internal int EntityId { get; private set; }
        internal bool IsDead { get; private set; }

        internal void Configure(int entityId, UnitController.UnitData unit, QueenUnit queen)
        {
            RestoreSimulation();
            EntityId = entityId;
            IsDead = false;
            _hasPosition = false;
            _smartBug = null;
            _unit = unit;
            _queen = queen;
            _animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);
            _attackActive = false;
            _attackAnimation = null;
            _moveAnimation = null;
            if (_animator != null)
            {
                _animator.enabled = true;
                _animator.speed = 1f;
            }
            if (_unit?.baseStats != null && !string.IsNullOrEmpty(_unit.baseStats.MoveAnim))
            {
                _moveAnimation = _unit.friendly ? _unit.baseStats.MoveAnim : _unit.baseStats.MoveAnim + "_E";
                PlayMoveAnimation();
            }
            _fromPosition = transform.position;
            _targetPosition = transform.position;
            _body = GetComponent<Rigidbody2D>();
            if (_body != null)
            {
                _bodyWasSimulated = _body.simulated;
                _body.simulated = false;
            }
            _colliders = GetComponents<Collider2D>();
            _colliderStates = new bool[_colliders.Length];
            for (var i = 0; i < _colliders.Length; i++)
            {
                _colliderStates[i] = _colliders[i].enabled;
                _colliders[i].enabled = false;
            }
        }

        internal void ConfigureSmartBug(int entityId, SmartBug smartBug)
        {
            Configure(entityId, null, null);
            _smartBug = smartBug;
        }

        internal void ApplyPosition(Vector3 position)
        {
            if (IsDead)
            {
                return;
            }
            if (!_hasPosition)
            {
                transform.position = position;
                _hasPosition = true;
            }
            _fromPosition = transform.position;
            _targetPosition = position;
            _interpolation = 0f;
            var delta = _targetPosition.x - _fromPosition.x;
            if (Mathf.Abs(delta) > 0.001f)
            {
                var scale = transform.localScale;
                scale.x = Mathf.Abs(scale.x) * (delta > 0 ? 1f : -1f);
                transform.localScale = scale;
            }
        }

        internal void ApplyHealth(float health)
        {
            if (IsDead)
            {
                return;
            }
            if (_unit?.state != null)
            {
                _unit.state.currentHealth = health;
            }
            if (_queen != null)
            {
                _queen.currentHealth = health;
            }
        }

        internal void PlayAttack()
        {
            if (IsDead || _unit?.attacks == null || _animator == null)
            {
                return;
            }
            var animation = _unit.baseStats.AttackAnim;
            if (!string.IsNullOrEmpty(animation))
            {
                _attackAnimation = _unit.friendly ? animation : animation + "_E";
                _attackActive = true;
                _animator.speed = 1f;
                _animator.Play(_attackAnimation);
            }
        }

        private void PlayMoveAnimation()
        {
            _attackActive = false;
            if (_animator != null && !string.IsNullOrEmpty(_moveAnimation))
            {
                _animator.speed = 1f;
                _animator.Play(_moveAnimation);
            }
        }

        internal void PlayDeath()
        {
            if (IsDead)
            {
                return;
            }
            IsDead = true;
            _attackActive = false;
            if (_animator != null)
            {
                _animator.speed = 1f;
            }
            if (_unit?.state != null)
            {
                _unit.state.isAlive = false;
                if (_animator != null && !string.IsNullOrEmpty(_unit.baseStats.DieAnim))
                {
                    _animator.Play(_unit.friendly ? _unit.baseStats.DieAnim : _unit.baseStats.DieAnim + "_E");
                }
            }
            if (_queen != null)
            {
                using (SnapshotApplicationScope.Enter())
                {
                    _queen.Die();
                }
            }
            if (_smartBug != null)
            {
                using (SnapshotApplicationScope.Enter())
                {
                    _smartBug.Die(false);
                }
            }
        }

        internal void RestoreSimulation()
        {
            if (_body != null)
            {
                _body.simulated = _bodyWasSimulated;
            }
            _body = null;
            if (_colliders != null)
            {
                for (var i = 0; i < _colliders.Length; i++)
                {
                    if (_colliders[i] != null)
                    {
                        _colliders[i].enabled = _colliderStates[i];
                    }
                }
            }
            _colliders = null;
            _colliderStates = null;
        }

        private void OnDestroy()
        {
            RestoreSimulation();
        }

        private void Update()
        {
            if (IsDead)
            {
                return;
            }
            if (_attackActive && _animator != null && !string.IsNullOrEmpty(_attackAnimation))
            {
                var state = _animator.GetCurrentAnimatorStateInfo(0);
                if (state.IsName(_attackAnimation) && state.normalizedTime >= 0.95f)
                {
                    PlayMoveAnimation();
                }
            }
            if (!_hasPosition || _interpolation >= 1f)
            {
                return;
            }
            _interpolation = Mathf.Min(1f, _interpolation + Time.unscaledDeltaTime * 20f);
            transform.position = Vector3.Lerp(_fromPosition, _targetPosition, _interpolation);
        }
    }
}
