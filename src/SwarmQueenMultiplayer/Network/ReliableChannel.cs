using System;
using System.Collections.Generic;

namespace SwarmQueenMultiplayer.Network
{
    internal sealed class ReliableChannel
    {
        private sealed class PendingPacket
        {
            internal byte[] Data;
            internal double LastSentAt;
            internal int Attempts;
        }

        private readonly Dictionary<uint, PendingPacket> _outgoing = new Dictionary<uint, PendingPacket>();
        private readonly SortedDictionary<uint, PacketEnvelope> _incoming = new SortedDictionary<uint, PacketEnvelope>();
        private uint _nextSequence = 1;
        private uint _expectedSequence = 1;

        internal int PendingCount => _outgoing.Count;
        internal long RetransmitCount { get; private set; }
        internal long DuplicateCount { get; private set; }

        internal uint NextSequence()
        {
            var sequence = _nextSequence++;
            if (_nextSequence == 0)
            {
                _nextSequence = 1;
            }
            return sequence;
        }

        internal void Track(uint sequence, byte[] data, double now)
        {
            if (_outgoing.Count >= 4096)
            {
                throw new InvalidOperationException("Reliable send queue is full.");
            }
            _outgoing[sequence] = new PendingPacket { Data = data, LastSentAt = now, Attempts = 1 };
        }

        internal void Acknowledge(uint sequence)
        {
            _outgoing.Remove(sequence);
        }

        internal void Accept(PacketEnvelope packet, Action<PacketEnvelope> deliver)
        {
            var sequence = packet.Sequence;
            if (sequence == 0)
            {
                return;
            }
            if (sequence < _expectedSequence)
            {
                DuplicateCount++;
                return;
            }
            if (sequence > _expectedSequence)
            {
                if (sequence - _expectedSequence <= 1024 && _incoming.Count < 2048 && !_incoming.ContainsKey(sequence))
                {
                    _incoming.Add(sequence, packet);
                }
                return;
            }

            deliver(packet);
            _expectedSequence++;
            while (_incoming.TryGetValue(_expectedSequence, out var buffered))
            {
                _incoming.Remove(_expectedSequence);
                deliver(buffered);
                _expectedSequence++;
            }
        }

        internal bool Advance(double now, double resendDelay, int maximumAttempts, Action<byte[]> resend, out uint failedSequence)
        {
            failedSequence = 0;
            foreach (var pair in _outgoing)
            {
                if (now - pair.Value.LastSentAt < resendDelay)
                {
                    continue;
                }
                if (pair.Value.Attempts >= maximumAttempts)
                {
                    failedSequence = pair.Key;
                    return false;
                }
                pair.Value.Attempts++;
                pair.Value.LastSentAt = now;
                RetransmitCount++;
                resend(pair.Value.Data);
            }
            return true;
        }

        internal void Reset()
        {
            _outgoing.Clear();
            _incoming.Clear();
            _nextSequence = 1;
            _expectedSequence = 1;
            RetransmitCount = 0;
            DuplicateCount = 0;
        }
    }
}
