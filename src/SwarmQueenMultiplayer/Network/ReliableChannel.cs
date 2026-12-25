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

        internal uint NextSequence => _nextSequence;

        private static uint Next(uint sequence)
        {
            return sequence == uint.MaxValue ? 1 : sequence + 1;
        }

        internal void Track(uint sequence, byte[] data, double now)
        {
            if (sequence != _nextSequence || _outgoing.Count >= 4096)
            {
                throw new InvalidOperationException("Reliable send queue is full or out of sequence.");
            }
            _outgoing.Add(sequence, new PendingPacket { Data = data, LastSentAt = now, Attempts = 1 });
            _nextSequence = Next(sequence);
        }

        internal void Acknowledge(uint sequence)
        {
            _outgoing.Remove(sequence);
        }

        // Only acknowledge messages we delivered, retained, or already delivered earlier.
        internal bool Accept(PacketEnvelope packet, Action<PacketEnvelope> deliver)
        {
            var sequence = packet.Sequence;
            if (sequence == 0)
            {
                return false;
            }
            var distance = unchecked((int)(sequence - _expectedSequence));
            if (distance < 0 || _incoming.ContainsKey(sequence))
            {
                DuplicateCount++;
                return true;
            }
            if (distance > 1024)
            {
                return false;
            }
            if (distance > 0)
            {
                _incoming.Add(sequence, packet);
                return true;
            }

            deliver(packet);
            _expectedSequence = Next(_expectedSequence);
            while (_incoming.TryGetValue(_expectedSequence, out var buffered))
            {
                deliver(buffered);
                _incoming.Remove(_expectedSequence);
                _expectedSequence = Next(_expectedSequence);
            }
            return true;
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
